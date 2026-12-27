// ============================================================================
//  FlightPerf X-Plane 插件 —— 座舱内自绘面板
//
//  设计要点
//  1. 面板由插件自己用 XPLM 绘制,不依赖 AviTab、不依赖 avitab-browser、不依赖 CEF。
//     用户从 X-Plane 的 Plugins 菜单打开,或按快捷键。
//  2. 物理计算不在这里重写。插件通过本机 HTTP 调用 FlightPerf-Server.exe,
//     而服务用的是 FlightPerf.Core.dll —— 与桌面版同一份代码。两份实现迟早分叉,
//     座舱里和桌面上算出不一样的数是最难查的问题。
//  3. 服务由插件管理生命周期:启用时拉起,禁用/卸载时关闭。
//  4. 参数尽量从模拟器读(重量、标高、温度、气压、风),少让用户敲。
// ============================================================================

#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <string>
#include <vector>

#include "XPLMPlugin.h"
#include "XPLMDisplay.h"
#include "XPLMGraphics.h"
#include "XPLMMenus.h"
#include "XPLMUtilities.h"
#include "XPLMDataAccess.h"
#include "XPLMProcessing.h"

#define PLUGIN_NAME "FlightPerf"
#define PLUGIN_SIG  "cn.flightperf.panel"
#define PLUGIN_DESC "起降性能计算面板 (V1/VR/V2、跑道长度、VREF、燃油)"
#define SERVER_EXE  "FlightPerf-Server.exe"
#define SERVER_PORT 8731

// ---------------------------------------------------------------- 全局

static PROCESS_INFORMATION g_proc;
static int  g_serverStarted = 0;
static char g_dir[MAX_PATH] = { 0 };

static XPLMWindowID g_window = NULL;
static XPLMMenuID   g_menu = NULL;
static int          g_menuItem = 0;
static XPLMCommandRef g_cmdToggle = NULL;

static std::string g_aircraftList;          // 从服务取到的机型 ident 列表(逗号分隔)
static std::vector<std::string> g_aircrafts;
static std::vector<std::string> g_toFlaps;
static std::vector<std::string> g_ldFlaps;

static int    g_acIndex = 0;
static int    g_toFlapIndex = 0;
static int    g_ldFlapIndex = 0;
static double g_weight = 66000;
static double g_cg = 25.0;
static double g_elev = 0.0;
static double g_oat = 15.0;
static double g_rwy = 3000.0;
static double g_wind = 0.0;
static double g_qnh = 1013.25;
static int    g_useLanding = 0;              // 0=起飞结果 1=降落结果

// 结果
static std::string g_resLine[8];
static int    g_resCount = 0;
static std::string g_status = "就绪";

// ---------------------------------------------------------------- 服务

static void ResolvePluginDir(void)
{
    char path[MAX_PATH] = { 0 };
    HMODULE self = GetModuleHandleA("FlightPerf.xpl");
    if (!self) { self = GetModuleHandleA(NULL); }
    if (!GetModuleFileNameA(self, path, MAX_PATH)) { return; }
    char* p = strrchr(path, '\\'); if (!p) { return; } *p = 0;
    p = strrchr(path, '\\'); if (!p) { return; } *p = 0;
    strncpy(g_dir, path, MAX_PATH - 1); g_dir[MAX_PATH - 1] = 0;
}

static int PortInUse(void)
{
    SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (s == INVALID_SOCKET) { return 0; }
    struct sockaddr_in a; memset(&a, 0, sizeof(a));
    a.sin_family = AF_INET; a.sin_port = htons((u_short)SERVER_PORT);
    a.sin_addr.s_addr = htonl(0x7F000001);
    int ok = (connect(s, (struct sockaddr*)&a, sizeof(a)) == 0) ? 1 : 0;
    closesocket(s);
    return ok;
}

static void StartServer(void)
{
    if (g_serverStarted || PortInUse()) { return; }
    char exe[MAX_PATH + 32];
    snprintf(exe, sizeof(exe), "%s\\%s", g_dir, SERVER_EXE);
    if (GetFileAttributesA(exe) == INVALID_FILE_ATTRIBUTES) { return; }

    STARTUPINFOA si; memset(&si, 0, sizeof(si));
    si.cb = sizeof(si); si.dwFlags = STARTF_USESHOWWINDOW; si.wShowWindow = SW_HIDE;
    memset(&g_proc, 0, sizeof(g_proc));
    char cmd[MAX_PATH + 32]; snprintf(cmd, sizeof(cmd), "\"%s\"", exe);
    if (CreateProcessA(NULL, cmd, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, g_dir, &si, &g_proc))
    {
        g_serverStarted = 1;
        Sleep(1200);
    }
}

static void StopServer(void)
{
    if (!g_serverStarted) { return; }
    if (g_proc.hProcess) { TerminateProcess(g_proc.hProcess, 0); WaitForSingleObject(g_proc.hProcess, 2000); CloseHandle(g_proc.hProcess); g_proc.hProcess = NULL; }
    if (g_proc.hThread) { CloseHandle(g_proc.hThread); g_proc.hThread = NULL; }
    g_serverStarted = 0;
}

// ---------------------------------------------------------------- HTTP

static std::string HttpGet(const std::string& path)
{
    std::string result;
    SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (s == INVALID_SOCKET) { return result; }
    DWORD tv = 3000;
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, (const char*)&tv, sizeof(tv));
    setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, (const char*)&tv, sizeof(tv));

    struct sockaddr_in a; memset(&a, 0, sizeof(a));
    a.sin_family = AF_INET; a.sin_port = htons((u_short)SERVER_PORT);
    a.sin_addr.s_addr = htonl(0x7F000001);
    if (connect(s, (struct sockaddr*)&a, sizeof(a)) != 0) { closesocket(s); return result; }

    char req[1024];
    snprintf(req, sizeof(req), "GET %s HTTP/1.0\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n", path.c_str());
    send(s, req, (int)strlen(req), 0);

    char buf[4096];
    int n;
    while ((n = recv(s, buf, sizeof(buf), 0)) > 0) { result.append(buf, n); }
    closesocket(s);

    size_t hdr = result.find("\r\n\r\n");
    if (hdr != std::string::npos) { return result.substr(hdr + 4); }
    return std::string();
}

// 从 JSON 里取 "key": <number>
static double JsonNum(const std::string& js, const char* key, double defVal)
{
    if (js.empty()) { return defVal; }
    std::string pat = "\"";
    pat += key;
    pat += "\":";
    size_t p = js.find(pat);
    if (p == std::string::npos) { return defVal; }
    p += pat.size();
    while (p < js.size() && (js[p] == ' ' || js[p] == '\t')) { p++; }
    const char* s = js.c_str() + p;
    char* end = NULL;
    double v = strtod(s, &end);
    if (end == s) { return defVal; }
    return v;
}

static std::string JsonStr(const std::string& js, const char* key)
{
    std::string pat = "\"";
    pat += key;
    pat += "\":\"";
    size_t p = js.find(pat);
    if (p == std::string::npos) { return std::string(); }
    p += pat.size();
    size_t e = js.find('"', p);
    if (e == std::string::npos) { return std::string(); }
    return js.substr(p, e - p);
}

// 取 JSON 里 "key":["a","b",...] 这一层的 name 字段
static void JsonNameArray(const std::string& js, const char* key, std::vector<std::string>& out)
{
    out.clear();
    std::string pat = "\"";
    pat += key;
    pat += "\":[";
    size_t p = js.find(pat);
    if (p == std::string::npos) { return; }
    p += pat.size();
    size_t endArr = js.find(']', p);
    if (endArr == std::string::npos) { endArr = js.size(); }
    std::string body = js.substr(p, endArr - p);
    size_t q = 0;
    for (;;)
    {
        size_t np = body.find("\"name\":\"", q);
        if (np == std::string::npos) { break; }
        np += 8;
        size_t ne = body.find('"', np);
        if (ne == std::string::npos) { break; }
        out.push_back(body.substr(np, ne - np));
        q = ne;
    }
}

static void LoadAircraftList(void)
{
    std::string js = HttpGet("/api/aircraft");
    g_aircrafts.clear();
    if (js.empty()) { g_status = "取机型列表失败,检查服务是否在运行"; return; }

    // 所有 "ident":"xxx"
    size_t q = 0;
    for (;;)
    {
        size_t p = js.find("\"ident\":\"", q);
        if (p == std::string::npos) { break; }
        p += 9;
        size_t e = js.find('"', p);
        if (e == std::string::npos) { break; }
        g_aircrafts.push_back(js.substr(p, e - p));
        q = e;
    }
    if (g_aircrafts.empty()) { g_status = "机型列表为空"; return; }
    if (g_acIndex >= (int)g_aircrafts.size()) { g_acIndex = 0; }
    g_status = "已载入 " + std::to_string(g_aircrafts.size()) + " 个机型";
}

static void LoadFlaps(void)
{
    g_toFlaps.clear(); g_ldFlaps.clear();
    if (g_aircrafts.empty()) { return; }
    std::string js = HttpGet("/api/aircraftinfo?ident=" + g_aircrafts[g_acIndex]);
    JsonNameArray(js, "toFlaps", g_toFlaps);
    JsonNameArray(js, "ldFlaps", g_ldFlaps);
    if (g_toFlapIndex >= (int)g_toFlaps.size()) { g_toFlapIndex = 0; }
    if (g_ldFlapIndex >= (int)g_ldFlaps.size()) { g_ldFlapIndex = 0; }
}

static void UrlEncode(std::string& s)
{
    std::string o;
    for (size_t i = 0; i < s.size(); i++)
    {
        unsigned char c = (unsigned char)s[i];
        if (isalnum(c) || c == '-' || c == '_' || c == '.' || c == '~') { o += (char)c; }
        else { char b[8]; snprintf(b, sizeof(b), "%%%02X", c); o += b; }
    }
    s = o;
}

static void Compute(void)
{
    if (g_aircrafts.empty()) { g_status = "没有机型"; return; }

    char num[32];
    std::string ac = g_aircrafts[g_acIndex];
    UrlEncode(ac);

    if (!g_useLanding)
    {
        std::string fl = g_toFlaps.empty() ? "" : g_toFlaps[g_toFlapIndex];
        UrlEncode(fl);
        snprintf(num, sizeof(num), "%.0f", g_weight);
        std::string path = "/api/takeoff?ident=" + ac + "&weight=" + num;
        snprintf(num, sizeof(num), "%.1f", g_cg);        path += "&cg=";  path += num;
        snprintf(num, sizeof(num), "%.0f", g_elev);      path += "&elev="; path += num;
        snprintf(num, sizeof(num), "%.1f", g_oat);       path += "&oat=";  path += num;
        snprintf(num, sizeof(num), "%.2f", g_qnh);       path += "&qnh=";  path += num;
        snprintf(num, sizeof(num), "%.0f", g_rwy);       path += "&rwy=";  path += num;
        snprintf(num, sizeof(num), "%.0f", g_wind > 0 ? g_wind : 0.0); path += "&hw="; path += num;
        snprintf(num, sizeof(num), "%.0f", g_wind < 0 ? -g_wind : 0.0); path += "&tw="; path += num;
        if (!fl.empty()) { path += "&flap="; path += fl; }

        std::string js = HttpGet(path);
        if (js.empty()) { g_status = "计算失败:服务无响应"; return; }

        char line[160];
        g_resCount = 0;
        snprintf(line, sizeof(line), "V1 %.0f   VR %.0f   V2 %.0f kt",
                 JsonNum(js, "v1", 0), JsonNum(js, "vr", 0), JsonNum(js, "v2", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "TOD %.0f m    ASD %.0f m", JsonNum(js, "tod", 0), JsonNum(js, "asd", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "推重比 %.3f   第二段梯度 %.2f%%",
                 JsonNum(js, "twr", 0), JsonNum(js, "grad2", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "VMCG %.0f   VMCA %.0f   VSR %.0f kt",
                 JsonNum(js, "vmcg", 0), JsonNum(js, "vmca", 0), JsonNum(js, "vs1g", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "场地限制重量 %.0f kg", JsonNum(js, "fieldWeight", 0));
        g_resLine[g_resCount++] = line;
        g_status = JsonStr(js, "limiting");
        if (g_status.empty()) { g_status = "计算完成"; }
    }
    else
    {
        std::string fl = g_ldFlaps.empty() ? "" : g_ldFlaps[g_ldFlapIndex];
        UrlEncode(fl);
        snprintf(num, sizeof(num), "%.0f", g_weight);
        std::string path = "/api/landing?ident=" + ac + "&weight=" + num;
        snprintf(num, sizeof(num), "%.1f", g_cg);   path += "&cg=";   path += num;
        snprintf(num, sizeof(num), "%.0f", g_elev); path += "&elev="; path += num;
        snprintf(num, sizeof(num), "%.1f", g_oat);  path += "&oat=";  path += num;
        snprintf(num, sizeof(num), "%.2f", g_qnh);  path += "&qnh=";  path += num;
        snprintf(num, sizeof(num), "%.0f", g_rwy);  path += "&rwy=";  path += num;
        snprintf(num, sizeof(num), "%.0f", g_wind > 0 ? g_wind : 0.0); path += "&hw="; path += num;
        snprintf(num, sizeof(num), "%.0f", g_wind < 0 ? -g_wind : 0.0); path += "&tw="; path += num;
        if (!fl.empty()) { path += "&flap="; path += fl; }

        std::string js = HttpGet(path);
        if (js.empty()) { g_status = "计算失败:服务无响应"; return; }

        char line[160];
        g_resCount = 0;
        snprintf(line, sizeof(line), "VREF %.0f   VAPP %.0f   VSR %.0f kt",
                 JsonNum(js, "vref", 0), JsonNum(js, "vapp", 0), JsonNum(js, "vsr", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "实际 %.0f m   审定要求 %.0f m",
                 JsonNum(js, "actual", 0), JsonNum(js, "required", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "跑道裕度 %.0f m", JsonNum(js, "margin", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "刹车能量 %.0f MJ (%.0f%%)",
                 JsonNum(js, "brakeEnergy", 0) / 1e6, JsonNum(js, "brakeEnergyPct", 0));
        g_resLine[g_resCount++] = line;
        snprintf(line, sizeof(line), "跑道限制重量 %.0f kg", JsonNum(js, "maxWeight", 0));
        g_resLine[g_resCount++] = line;
        g_status = JsonStr(js, "limiting");
        if (g_status.empty()) { g_status = "计算完成"; }
    }
}

// ---------------------------------------------------------------- 读模拟器

static XPLMDataRef drWeight = NULL, drElev = NULL, drOat = NULL, drWindSpd = NULL,
                 drQnh = NULL, drIcao = NULL;

static void BindDatarefs(void)
{
    drWeight  = XPLMFindDataRef("sim/flightmodel/weight/m_total");
    drElev    = XPLMFindDataRef("sim/flightmodel/position/elevation");
    drOat     = XPLMFindDataRef("sim/cockpit2/temperature/outside_air_temp_degc");
    drWindSpd = XPLMFindDataRef("sim/cockpit2/gauges/indicators/wind_speed_kts");
    drQnh     = XPLMFindDataRef("sim/weather/barometer_sealevel_inhg");
    drIcao    = XPLMFindDataRef("sim/aircraft/view/acf_ICAO");
}

static void FillFromSim(void)
{
    if (drWeight)  { float v = XPLMGetDataf(drWeight); if (v > 1000) { g_weight = v; } }
    if (drElev)    { double v = XPLMGetDatad(drElev); if (v > -500 && v < 9000) { g_elev = v; } }
    if (drOat)     { float v = XPLMGetDataf(drOat); if (v > -80 && v < 60) { g_oat = v; } }
    if (drWindSpd) { float v = XPLMGetDataf(drWindSpd); if (v >= 0 && v < 150) { g_wind = v; } }
    if (drQnh)     { float v = XPLMGetDataf(drQnh); if (v > 25 && v < 33) { g_qnh = v * 33.8639; } }

    // 用机模的 ICAO 去匹配机型库
    if (drIcao)
    {
        char icao[64]; memset(icao, 0, sizeof(icao));
        XPLMGetDatab(drIcao, icao, 0, 40);
        if (icao[0])
        {
            std::string probe = icao;
            for (size_t i = 0; i < g_aircrafts.size(); i++)
            {
                std::string id = g_aircrafts[i];
                // FlightPerf 的 ident 形如 A320-214 / B737-800,用 ICAO 前三/四位粗匹配
                if (id.find(probe.substr(0, 3)) != std::string::npos ||
                    (probe.size() >= 4 && id.find(probe.substr(0, 4)) != std::string::npos))
                {
                    g_acIndex = (int)i;
                    LoadFlaps();
                    break;
                }
            }
        }
    }
    g_status = "已从模拟器填入";
}

// ---------------------------------------------------------------- 绘制

static void DrawLabel(float x, float y, const char* text, float r, float g, float b)
{
    float c[3] = { r, g, b };
    XPLMDrawString(c, (int)x, (int)y, (char*)text, NULL, xplmFont_Proportional);
}

static void DrawButton(XPLMWindowID inWindowID, float x, float y, float w, float h, const char* label, int pressed)
{
    XPLMDrawTranslucentDarkBox((int)x, (int)(y + h), (int)(x + w), (int)y);
    if (pressed) { XPLMDrawTranslucentDarkBox((int)x, (int)(y + h), (int)(x + w), (int)y); }
    int tw = 0, th = 0;
    XPLMGetFontDimensions(xplmFont_Proportional, &tw, &th, NULL);
    float tx = x + (w - (float)strlen(label) * tw * 0.5f) * 0.5f;
    DrawLabel(tx, y + h * 0.35f, label, 1.0f, 1.0f, 1.0f);
}

// 行定义
enum { ROW_AIRCRAFT, ROW_FLAP, ROW_WEIGHT, ROW_CG, ROW_ELEV, ROW_OAT, ROW_RWY, ROW_WIND, ROW_COUNT };

static float RowY(float top, int row) { return top - 44.0f - row * 20.0f; }

static void GetRowText(int row, char* lbl, char* val)
{
    switch (row)
    {
    case ROW_AIRCRAFT:
        strcpy(lbl, "机型");
        strcpy(val, g_aircrafts.empty() ? "(无)" : g_aircrafts[g_acIndex].c_str());
        break;
    case ROW_FLAP:
        strcpy(lbl, "襟翼");
        if (g_useLanding) { strcpy(val, g_ldFlaps.empty() ? "(默认)" : g_ldFlaps[g_ldFlapIndex].c_str()); }
        else              { strcpy(val, g_toFlaps.empty() ? "(默认)" : g_toFlaps[g_toFlapIndex].c_str()); }
        break;
    case ROW_WEIGHT: strcpy(lbl, "重量");  sprintf(val, "%.0f kg", g_weight);  break;
    case ROW_CG:     strcpy(lbl, "重心");  sprintf(val, "%.1f %%MAC", g_cg);   break;
    case ROW_ELEV:   strcpy(lbl, "标高");  sprintf(val, "%.0f m", g_elev);     break;
    case ROW_OAT:    strcpy(lbl, "温度");  sprintf(val, "%.1f C", g_oat);      break;
    case ROW_RWY:    strcpy(lbl, "跑道");  sprintf(val, "%.0f m", g_rwy);      break;
    case ROW_WIND:   strcpy(lbl, "风");
        if (g_wind >= 0) { sprintf(val, "顶风 %.0f kt", g_wind); }
        else             { sprintf(val, "顺风 %.0f kt", -g_wind); }
        break;
    default: lbl[0] = 0; val[0] = 0; break;
    }
}

static void StepRow(int row, int dir)
{
    switch (row)
    {
    case ROW_AIRCRAFT:
        if (!g_aircrafts.empty())
        {
            g_acIndex = (g_acIndex + dir + (int)g_aircrafts.size()) % (int)g_aircrafts.size();
            LoadFlaps();
        }
        break;
    case ROW_FLAP:
        if (g_useLanding) { if (!g_ldFlaps.empty()) { g_ldFlapIndex = (g_ldFlapIndex + dir + (int)g_ldFlaps.size()) % (int)g_ldFlaps.size(); } }
        else              { if (!g_toFlaps.empty()) { g_toFlapIndex = (g_toFlapIndex + dir + (int)g_toFlaps.size()) % (int)g_toFlaps.size(); } }
        break;
    case ROW_WEIGHT: g_weight += dir * 1000.0; if (g_weight < 5000) { g_weight = 5000; } if (g_weight > 600000) { g_weight = 600000; } break;
    case ROW_CG:     g_cg     += dir * 1.0;    if (g_cg < 5) { g_cg = 5; }  if (g_cg > 45) { g_cg = 45; } break;
    case ROW_ELEV:   g_elev   += dir * 100.0;  if (g_elev < -400) { g_elev = -400; } if (g_elev > 5000) { g_elev = 5000; } break;
    case ROW_OAT:    g_oat    += dir * 1.0;    if (g_oat < -60) { g_oat = -60; } if (g_oat > 55) { g_oat = 55; } break;
    case ROW_RWY:    g_rwy    += dir * 100.0;  if (g_rwy < 500) { g_rwy = 500; } if (g_rwy > 5000) { g_rwy = 5000; } break;
    case ROW_WIND:   g_wind   += dir * 5.0;    if (g_wind < -50) { g_wind = -50; } if (g_wind > 60) { g_wind = 60; } break;
    }
}

static void DrawPanelCB(XPLMWindowID inWindowID, void* inRefcon)
{
    int left = 0, top = 0, right = 0, bottom = 0;
    XPLMGetWindowGeometry(inWindowID, &left, &top, &right, &bottom);
    float x0 = (float)left + 10.0f;
    float y0 = (float)top  - 10.0f;
    char buf[256];

    XPLMDrawTranslucentDarkBox(left, top, right, bottom);

    DrawLabel(x0, y0 - 8.0f, "FlightPerf  起降性能", 0.4f, 0.75f, 1.0f);

    // 页面切换按钮
    DrawButton(inWindowID, x0 + 190.0f, y0 - 24.0f, 54.0f, 16.0f, "起飞", !g_useLanding);
    DrawButton(inWindowID, x0 + 248.0f, y0 - 24.0f, 54.0f, 16.0f, "降落", g_useLanding == 1);

    for (int r = 0; r < ROW_COUNT; r++)
    {
        char lbl[64], val[64];
        GetRowText(r, lbl, val);
        float y = RowY((float)top, r);
        DrawLabel(x0, y, lbl, 0.7f, 0.8f, 0.9f);
        snprintf(buf, sizeof(buf), "%s", val);
        DrawLabel(x0 + 52.0f, y, buf, 1.0f, 1.0f, 1.0f);
        // ◀ ▶ 按钮
        XPLMDrawTranslucentDarkBox((int)(x0 + 246.0f), (int)(y + 13.0f), (int)(x0 + 262.0f), (int)(y - 3.0f));
        DrawLabel(x0 + 249.0f, y, "<", 1.0f, 1.0f, 1.0f);
        XPLMDrawTranslucentDarkBox((int)(x0 + 266.0f), (int)(y + 13.0f), (int)(x0 + 282.0f), (int)(y - 3.0f));
        DrawLabel(x0 + 269.0f, y, ">", 1.0f, 1.0f, 1.0f);
    }

    float yb = RowY((float)top, ROW_COUNT) - 6.0f;
    DrawButton(inWindowID, x0,          yb, 70.0f, 18.0f, "计算", 0);
    DrawButton(inWindowID, x0 + 76.0f,  yb, 100.0f, 18.0f, "读模拟器", 0);

    // 分隔与结果
    float yr = yb - 22.0f;
    for (int i = 0; i < g_resCount; i++)
    {
        DrawLabel(x0, yr, g_resLine[i].c_str(), 0.6f, 1.0f, 0.7f);
        yr -= 15.0f;
    }
    DrawLabel(x0, yr - 4.0f, g_status.c_str(), 0.9f, 0.85f, 0.5f);
}

static int MouseCB(XPLMWindowID inWindowID, int x, int y, XPLMMouseStatus inMouse, void* inRefcon)
{
    if (inMouse != xplm_MouseDown) { return 1; }

    int left = 0, top = 0, right = 0, bottom = 0;
    XPLMGetWindowGeometry(inWindowID, &left, &top, &right, &bottom);
    float x0 = (float)left + 10.0f;
    float y0 = (float)top  - 10.0f;

    // 起飞 / 降落
    if (y >= y0 - 24.0f && y <= y0 - 8.0f)
    {
        if (x >= x0 + 190.0f && x <= x0 + 244.0f) { g_useLanding = 0; g_resCount = 0; return 1; }
        if (x >= x0 + 248.0f && x <= x0 + 302.0f) { g_useLanding = 1; g_resCount = 0; return 1; }
    }

    for (int r = 0; r < ROW_COUNT; r++)
    {
        float ry = RowY((float)top, r);
        if (y >= ry - 3.0f && y <= ry + 13.0f)
        {
            if (x >= x0 + 246.0f && x <= x0 + 262.0f) { StepRow(r, -1); return 1; }
            if (x >= x0 + 266.0f && x <= x0 + 282.0f) { StepRow(r, +1); return 1; }
        }
    }

    float yb = RowY((float)top, ROW_COUNT) - 6.0f;
    if (y >= yb && y <= yb + 18.0f)
    {
        if (x >= x0 && x <= x0 + 70.0f)        { Compute(); return 1; }
        if (x >= x0 + 76.0f && x <= x0 + 176.0f) { FillFromSim(); return 1; }
    }
    return 1;
}

static int CmdToggleCB(XPLMCommandRef inCommand, XPLMCommandPhase inPhase, void* inRefcon)
{
    if (inPhase != xplm_CommandBegin || !g_window) { return 1; }
    int v = XPLMGetWindowIsVisible(g_window);
    XPLMSetWindowIsVisible(g_window, v ? 0 : 1);
    return 1;
}

static void MenuCB(void* inMenuRef, void* inItemRef)
{
    if (!g_window) { return; }
    int v = XPLMGetWindowIsVisible(g_window);
    XPLMSetWindowIsVisible(g_window, v ? 0 : 1);
}

// ---------------------------------------------------------------- 创建窗口

static void CreatePanel(void)
{
    XPLMCreateWindow_t p;
    memset(&p, 0, sizeof(p));
    p.structSize = sizeof(p);
    p.left = 120; p.top = 720; p.right = 500; p.bottom = 330;
    p.visible = 0;
    p.drawWindowFunc = DrawPanelCB;
    p.handleMouseClickFunc = MouseCB;
    p.handleKeyFunc = NULL;
    p.handleCursorFunc = NULL;
    p.handleMouseWheelFunc = NULL;
    p.refcon = NULL;
    p.decorateAsFloatingWindow = xplm_WindowDecorationRoundRectangle;
    p.layer = xplm_WindowLayerFloatingWindows;
    p.handleRightClickFunc = NULL;


    g_window = XPLMCreateWindowEx(&p);
    if (g_window)
    {
        XPLMSetWindowTitle(g_window, "FlightPerf 起降性能");
        XPLMSetWindowPositioningMode(g_window, xplm_WindowPositionFree, -1);
        XPLMSetWindowResizingLimits(g_window, 400, 320, 900, 900);
    }
}

// ---------------------------------------------------------------- 入口

extern "C" __declspec(dllexport) int XPluginStart(char* outName, char* outSig, char* outDesc)
{
    strncpy(outName, PLUGIN_NAME, 255); outName[255] = 0;
    strncpy(outSig,  PLUGIN_SIG,  255); outSig[255] = 0;
    strncpy(outDesc, PLUGIN_DESC, 255); outDesc[255] = 0;

    WSADATA wsa; WSAStartup(MAKEWORD(2, 2), &wsa);
    ResolvePluginDir();
    BindDatarefs();

    CreatePanel();

    // Plugins 菜单
    g_menu = XPLMCreateMenu("FlightPerf", XPLMFindPluginsMenu(), g_menuItem, MenuCB, NULL);
    if (g_menu) { XPLMAppendMenuItem(g_menu, "打开计算面板", NULL, 1); }

    // 快捷键命令
    g_cmdToggle = XPLMCreateCommand("FlightPerf/toggle_panel", "显示/隐藏 FlightPerf 面板");
    if (g_cmdToggle) { XPLMRegisterCommandHandler(g_cmdToggle, CmdToggleCB, 1, NULL); }

    return 1;
}

extern "C" __declspec(dllexport) void XPluginStop(void)
{
    if (g_cmdToggle) { XPLMUnregisterCommandHandler(g_cmdToggle, CmdToggleCB, 1, NULL); g_cmdToggle = NULL; }
    if (g_window) { XPLMDestroyWindow(g_window); g_window = NULL; }
    StopServer();
    WSACleanup();
}

extern "C" __declspec(dllexport) int XPluginEnable(void)
{
    // 兜底:即使 XPluginStart 没跑到,也要能定位插件目录
    if (!g_dir[0]) { ResolvePluginDir(); }
    StartServer();
    LoadAircraftList();
    LoadFlaps();
    return 1;
}

extern "C" __declspec(dllexport) void XPluginDisable(void)
{
    if (g_window) { XPLMSetWindowIsVisible(g_window, 0); }
    StopServer();
}

extern "C" __declspec(dllexport) void XPluginReceiveMessage(int from, int msg, void* param)
{
    (void)from; (void)param;
    // 换飞机时重新读一遍机型与襟翼
    if (msg == XPLM_MSG_PLANE_LOADED) { LoadFlaps(); }
}
