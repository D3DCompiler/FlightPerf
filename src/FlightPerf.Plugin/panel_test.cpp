// 验证 FlightPerf.xpl 能在 XPLM_64.dll 存在时被加载,并正确拉起/关闭本机服务。
// 不调用 XPluginStart —— 那个函数会碰 XPLM,脱离 X-Plane 进程调用不安全。
#include <winsock2.h>
#include <windows.h>
#include <stdio.h>
#include <string.h>

static int PortOpen(void)
{
    SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (s == INVALID_SOCKET) { return 0; }
    struct sockaddr_in a; memset(&a, 0, sizeof(a));
    a.sin_family = AF_INET; a.sin_port = htons(8731);
    a.sin_addr.s_addr = htonl(0x7F000001);
    int ok = (connect(s, (struct sockaddr*)&a, sizeof(a)) == 0) ? 1 : 0;
    closesocket(s);
    return ok;
}

int main(int argc, char** argv)
{
    WSADATA wsa; WSAStartup(MAKEWORD(2, 2), &wsa);

    const char* path = (argc > 1) ? argv[1] : "FlightPerf.xpl";
    HMODULE h = LoadLibraryA(path);
    if (!h)
    {
        printf("[FAIL] 加载失败 (错误 %lu)\n", GetLastError());
        return 1;
    }
    printf("[OK]   已加载 %s\n", path);

    void* pEnable  = (void*)GetProcAddress(h, "XPluginEnable");
    void* pDisable = (void*)GetProcAddress(h, "XPluginDisable");
    void* pStart   = (void*)GetProcAddress(h, "XPluginStart");
    void* pStop    = (void*)GetProcAddress(h, "XPluginStop");
    void* pMsg     = (void*)GetProcAddress(h, "XPluginReceiveMessage");

    printf("[%s] 五个入口齐全\n", (pEnable && pDisable && pStart && pStop && pMsg) ? "OK  " : "FAIL");
    if (!pEnable || !pDisable) { return 1; }

    printf("       调用前: 端口%s\n", PortOpen() ? "已开" : "关");
    ((int(*)(void))pEnable)();
    Sleep(3500);
    int up = PortOpen();
    printf("       启用后: 端口%s\n", up ? "已开" : "关");
    if (up)
    {
        printf("[PASS] 插件成功启动了本机服务\n");
        // 顺便验证服务接口可用
        SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        struct sockaddr_in a; memset(&a, 0, sizeof(a));
        a.sin_family = AF_INET; a.sin_port = htons(8731); a.sin_addr.s_addr = htonl(0x7F000001);
        if (connect(s, (struct sockaddr*)&a, sizeof(a)) == 0)
        {
            const char* req = "GET /api/aircraft HTTP/1.0\r\nHost: x\r\n\r\n";
            send(s, req, (int)strlen(req), 0);
            char buf[8192]; memset(buf, 0, sizeof(buf)); int total = 0; int n = 0;
            while ((n = recv(s, buf + total, (int)sizeof(buf) - 1 - total, 0)) > 0) { total += n; if (total >= (int)sizeof(buf) - 1) break; }
            printf("[%s] 机型接口可访问 (收到 %d 字节)\n", strstr(buf, "families") ? "PASS" : "FAIL", total);
        }
        closesocket(s);
    }
    else { printf("[FAIL] 服务没有起来\n"); }

    ((void(*)(void))pDisable)();
    Sleep(1500);
    up = PortOpen();
    printf("       停用后: 端口%s\n", up ? "已开" : "关");
    if (!up) { printf("[PASS] 插件成功关闭了本机服务\n"); }

    FreeLibrary(h);
    WSACleanup();
    return 0;
}
