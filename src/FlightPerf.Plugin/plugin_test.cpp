// ============================================================================
//  plugin_test.cpp —— 模拟 X-Plane 加载插件的过程,验证 FlightPerf.xpl 的行为
//
//  X-Plane 加载插件时会依次调用 XPluginStart → XPluginEnable,
//  卸载时调用 XPluginDisable → XPluginStop。这里照做一遍,
//  检查插件是否真的把本机服务拉起来、又是否关得掉。
// ============================================================================

#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <stdio.h>
#include <string.h>

typedef int  (*FN_START)(char*, char*, char*);
typedef void (*FN_STOP)(void);
typedef int  (*FN_ENABLE)(void);
typedef void (*FN_DISABLE)(void);

static int PortOpen(void)
{
    SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (s == INVALID_SOCKET) { return 0; }
    struct sockaddr_in a;
    memset(&a, 0, sizeof(a));
    a.sin_family = AF_INET;
    a.sin_port = htons(8731);
    a.sin_addr.s_addr = htonl(0x7F000001);
    int ok = (connect(s, (struct sockaddr*)&a, sizeof(a)) == 0) ? 1 : 0;
    closesocket(s);
    return ok;
}

static int ServerProcessCount(void)
{
    // 用 tasklist 数一下 FlightPerf-Server.exe 的实例
    FILE* f = _popen("tasklist /FI \"IMAGENAME eq FlightPerf-Server.exe\" /NH", "r");
    if (!f) { return -1; }
    int n = 0;
    char line[512];
    while (fgets(line, sizeof(line), f)) {
        if (strstr(line, "FlightPerf-Server.exe")) { n++; }
    }
    _pclose(f);
    return n;
}

int main(int argc, char** argv)
{
    WSADATA wsa;
    WSAStartup(MAKEWORD(2, 2), &wsa);

    const char* path = (argc > 1) ? argv[1] : "FlightPerf.xpl";
    HMODULE h = LoadLibraryA(path);
    if (!h) { printf("[FAIL] 无法加载 %s (错误 %lu)\n", path, GetLastError()); return 1; }
    printf("[OK]   已加载 %s\n", path);

    FN_START   start   = (FN_START)GetProcAddress(h, "XPluginStart");
    FN_ENABLE  enable  = (FN_ENABLE)GetProcAddress(h, "XPluginEnable");
    FN_DISABLE disable = (FN_DISABLE)GetProcAddress(h, "XPluginDisable");
    FN_STOP    stop    = (FN_STOP)GetProcAddress(h, "XPluginStop");

    if (!start || !enable || !disable || !stop) {
        printf("[FAIL] 缺少必要导出\n"); return 1;
    }

    char name[256], sig[256], desc[256];
    memset(name, 0, sizeof(name)); memset(sig, 0, sizeof(sig)); memset(desc, 0, sizeof(desc));
    int r = start(name, sig, desc);
    printf("[OK]   XPluginStart = %d\n", r);
    printf("       名称: %s\n       签名: %s\n       说明: %s\n", name, sig, desc);

    printf("       调用前: 端口%s, 服务进程 %d 个\n", PortOpen() ? "已开" : "关", ServerProcessCount());

    r = enable();
    printf("[OK]   XPluginEnable = %d\n", r);
    Sleep(3000);
    int up = PortOpen();
    int cnt = ServerProcessCount();
    printf("       调用后: 端口%s, 服务进程 %d 个\n", up ? "已开" : "关", cnt);
    if (up) { printf("[PASS] 插件成功启动了本机服务\n"); }
    else    { printf("[FAIL] 服务没有起来\n"); }

    disable();
    Sleep(1500);
    up = PortOpen();
    cnt = ServerProcessCount();
    printf("       停止后: 端口%s, 服务进程 %d 个\n", up ? "已开" : "关", cnt);
    if (!up && cnt <= 0) { printf("[PASS] 插件成功关闭了本机服务\n"); }
    else                  { printf("[WARN] 服务仍在运行\n"); }

    stop();
    FreeLibrary(h);
    WSACleanup();
    return 0;
}
