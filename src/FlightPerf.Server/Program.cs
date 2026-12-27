using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using FlightPerf.Core;

namespace FlightPerf.Server
{
    /// <summary>
    /// FlightPerf 本机服务:为 AviTab 内嵌浏览器提供网页与计算接口。
    ///
    /// 为什么做成"网页 + 本机服务"而不是原生插件:
    ///   1. 这台机器**没有 C++ 编译器**,无法编译 X-Plane 的 .xpl 插件;
    ///   2. AviTab 自带 avitab-browser(CEF 内核),config.ini 里的 homepage 可指向本机地址;
    ///   3. 计算全部走已验证的 FlightPerf.Core,物理模型**不分叉**,与桌面版结果一致。
    ///
    /// 用 TcpListener 自己实现极简 HTTP,而不是 HttpListener —— 后者监听
    /// http://127.0.0.1:port/ 需要管理员权限或 urlacl 保留,普通用户跑不起来。
    /// </summary>
    internal static class Program
    {
        internal const int Port = 8731;
        private static string _webRoot;
        private static Fleet _fleet;
        private static readonly object Gate = new object();

        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            _webRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web");

            LoadFleet();

            TcpListener listener;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, Port);
                listener.Start();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("端口 " + Port + " 无法监听:" + ex.Message);
                return 1;
            }

            Console.WriteLine("FlightPerf 服务已启动:  http://127.0.0.1:" + Port + "/");
            Console.WriteLine("网页目录: " + _webRoot);
            Console.WriteLine("在 AviTab 内使用时,把 avitab-browser 的 homepage 设为上面的地址。");
            Console.WriteLine("按 Ctrl+C 结束。");

            while (true)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(delegate(object o) { Handle((TcpClient)o); }, client);
            }
            return 0;
        }

        // ------------------------------------------------------------ 机型库

        private static void LoadFleet()
        {
            Fleet baseFleet = AircraftLibrary.LoadAll();
            _fleet = baseFleet;

            // 自动识别并解析 X-Plane 机模
            string xp = FindXPlaneRoot();
            if (xp == null) { return; }
            string acDir = Path.Combine(xp, "Aircraft");
            if (!Directory.Exists(acDir)) { return; }

            int added = 0, failed = 0, specHit = 0;
            List<string> errors = new List<string>();
            string[] acfs;
            try { acfs = Directory.GetFiles(acDir, "*.acf", SearchOption.AllDirectories); }
            catch { return; }

            for (int i = 0; i < acfs.Length; i++)
            {
                string f = acfs[i];
                if (f.EndsWith("~", StringComparison.Ordinal)) { continue; }
                if (f.IndexOf("\\objects\\", StringComparison.OrdinalIgnoreCase) >= 0) { continue; }

                string err;
                Aircraft a = XPlaneAcf.Parse(f, out err);
                if (a == null) { failed++; if (errors.Count < 5 && err != null) { errors.Add(Path.GetFileName(f) + ": " + err); } continue; }

                // 同名(ident)优先用已核对过的内置数据,避免机模覆盖真机数据
                if (baseFleet.Find(a.Ident) != null) { continue; }

                a.Ident = "XP:" + a.Ident;
                // 手册规格优先:acf 的部分参数(如推力)与机模手册矛盾,以手册为准并标定距离
                SimSpec.Entry ov = SimSpec.Apply(a);
                if (ov != null) { specHit++; }
                a.Name = a.Name + "（X-Plane 机模）";
                a.Family = "X-Plane 机模";
                _fleet.Aircraft.Add(a);
                added++;
            }
            Console.WriteLine("机模自动解析: 新增 " + added + " 个,跳过/失败 " + failed + " 个,按手册规格修正 " + specHit + " 个  (" + acDir + ")");
            for (int i = 0; i < errors.Count; i++) { Console.WriteLine("    " + errors[i]); }
        }

        /// <summary>定位 X-Plane 根目录:先看程序目录下的 config.txt,再试常见 Steam 路径。</summary>
        private static string FindXPlaneRoot()
        {
            try
            {
                string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "xplane_path.txt");
                if (File.Exists(cfg))
                {
                    string p = File.ReadAllText(cfg).Trim();
                    if (p.Length > 0 && Directory.Exists(p)) { return p; }
                }
            }
            catch { }

            string[] guesses = new string[]
            {
                @"D:\steam\steamapps\common\X-Plane 12",
                @"C:\steam\steamapps\common\X-Plane 12",
                @"D:\X-Plane 12",
                @"C:\X-Plane 12",
                @"E:\X-Plane 12"
            };
            for (int i = 0; i < guesses.Length; i++) { if (Directory.Exists(guesses[i])) { return guesses[i]; } }
            return null;
        }

        // ------------------------------------------------------------ HTTP

        private static void Handle(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    ns.ReadTimeout = 5000;
                    string requestLine = ReadLine(ns);
                    if (string.IsNullOrEmpty(requestLine)) { return; }
                    // 读掉请求头
                    while (true)
                    {
                        string h = ReadLine(ns);
                        if (h == null || h.Length == 0) { break; }
                    }

                    string[] parts = requestLine.Split(' ');
                    if (parts.Length < 2) { WriteText(ns, 400, "text/plain", "bad request"); return; }
                    string url = parts[1];
                    string path = url;
                    string query = "";
                    int q = url.IndexOf('?');
                    if (q >= 0) { path = url.Substring(0, q); query = url.Substring(q + 1); }

                    Dictionary<string, string> qs = ParseQuery(query);

                    if (path == "/api/aircraft") { WriteText(ns, 200, "application/json; charset=utf-8", AircraftJson()); return; }
                    if (path == "/api/takeoff") { WriteText(ns, 200, "application/json; charset=utf-8", TakeoffJson(qs)); return; }
                    if (path == "/api/landing") { WriteText(ns, 200, "application/json; charset=utf-8", LandingJson(qs)); return; }
                    if (path == "/api/fuel") { WriteText(ns, 200, "application/json; charset=utf-8", FuelJson(qs)); return; }
                    if (path == "/api/aircraftinfo") { WriteText(ns, 200, "application/json; charset=utf-8", AircraftInfoJson(qs)); return; }

                    // 静态文件
                    string rel = path.TrimStart('/');
                    if (rel.Length == 0) { rel = "index.html"; }
                    rel = rel.Replace('/', Path.DirectorySeparatorChar);
                    string file = Path.Combine(_webRoot, rel);
                    if (!File.Exists(file)) { WriteText(ns, 404, "text/plain; charset=utf-8", "not found"); return; }
                    byte[] body = File.ReadAllBytes(file);
                    WriteRaw(ns, 200, MimeOf(file), body);
                }
            }
            catch { }
        }

        private static string ReadLine(NetworkStream ns)
        {
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                int b = ns.ReadByte();
                if (b < 0) { return sb.Length > 0 ? sb.ToString() : null; }
                if (b == 10) { break; }
                if (b == 13) { continue; }
                sb.Append((char)b);
                if (sb.Length > 8192) { break; }
            }
            return sb.ToString();
        }

        private static void WriteText(NetworkStream ns, int code, string mime, string body)
        {
            WriteRaw(ns, code, mime, Encoding.UTF8.GetBytes(body));
        }

        private static void WriteRaw(NetworkStream ns, int code, string mime, byte[] body)
        {
            string status = code == 200 ? "200 OK" : (code == 404 ? "404 Not Found" : "400 Bad Request");
            StringBuilder h = new StringBuilder();
            h.Append("HTTP/1.1 ").Append(status).Append("\r\n");
            h.Append("Content-Type: ").Append(mime).Append("\r\n");
            h.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            h.Append("Cache-Control: no-store\r\n");
            h.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.ASCII.GetBytes(h.ToString());
            ns.Write(head, 0, head.Length);
            ns.Write(body, 0, body.Length);
        }

        private static string MimeOf(string file)
        {
            string e = Path.GetExtension(file).ToLowerInvariant();
            if (e == ".html" || e == ".htm") { return "text/html; charset=utf-8"; }
            if (e == ".css") { return "text/css; charset=utf-8"; }
            if (e == ".js") { return "application/javascript; charset=utf-8"; }
            if (e == ".json") { return "application/json; charset=utf-8"; }
            if (e == ".png") { return "image/png"; }
            if (e == ".svg") { return "image/svg+xml"; }
            return "application/octet-stream";
        }

        private static Dictionary<string, string> ParseQuery(string q)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(q)) { return d; }
            string[] parts = q.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Length == 0) { continue; }
                int eq = p.IndexOf('=');
                string k = eq < 0 ? p : p.Substring(0, eq);
                string v = eq < 0 ? "" : p.Substring(eq + 1);
                d[Uri.UnescapeDataString(k)] = Uri.UnescapeDataString(v).Replace('+', ' ');
            }
            return d;
        }

        // ------------------------------------------------------------ JSON

        private static double D(Dictionary<string, string> q, string k, double def)
        {
            string s;
            if (!q.TryGetValue(k, out s)) { return def; }
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { return v; }
            return def;
        }

        private static string S(Dictionary<string, string> q, string k, string def)
        {
            string s;
            if (q.TryGetValue(k, out s) && s.Length > 0) { return s; }
            return def;
        }

        private static string N(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { return "null"; }
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string Q(string s)
        {
            if (s == null) { return "null"; }
            StringBuilder sb = new StringBuilder("\"");
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"' || c == '\\') { sb.Append('\\').Append(c); }
                else if (c == '\n') { sb.Append("\\n"); }
                else if (c == '\r') { sb.Append("\\r"); }
                else if (c < ' ') { sb.Append(' '); }
                else { sb.Append(c); }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static Aircraft Find(string ident)
        {
            if (string.IsNullOrEmpty(ident)) { return null; }
            lock (Gate)
            {
                return _fleet.Find(ident);
            }
        }

        private static string AircraftJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"families\":[");
            lock (Gate)
            {
                List<AircraftFamily> fams = _fleet.Families();
                for (int i = 0; i < fams.Count; i++)
                {
                    if (i > 0) { sb.Append(','); }
                    sb.Append("{\"name\":").Append(Q(fams[i].Name)).Append(",\"variants\":[");
                    for (int j = 0; j < fams[i].Variants.Count; j++)
                    {
                        if (j > 0) { sb.Append(','); }
                        Aircraft a = fams[i].Variants[j];
                        sb.Append("{\"ident\":").Append(Q(a.Ident))
                          .Append(",\"name\":").Append(Q(a.Name))
                          .Append(",\"engine\":").Append(Q(a.EngineModel))
                          .Append(",\"mtow\":").Append(N(a.MtowKg))
                          .Append(",\"mlw\":").Append(N(a.MlwKg))
                          .Append(",\"mzfw\":").Append(N(a.MzfwKg))
                          .Append(",\"fuel\":").Append(N(a.MaxFuelKg))
                          .Append(",\"source\":").Append(Q(a.DataSource))
                          .Append("}");
                    }
                    sb.Append("]}");
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string AircraftInfoJson(Dictionary<string, string> q)
        {
            Aircraft a = Find(S(q, "ident", ""));
            if (a == null) { return "{\"error\":\"unknown aircraft\"}"; }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ident\":").Append(Q(a.Ident))
              .Append(",\"name\":").Append(Q(a.Name))
              .Append(",\"engine\":").Append(Q(a.EngineModel))
              .Append(",\"engines\":").Append(a.EngineCount)
              .Append(",\"mtow\":").Append(N(a.MtowKg))
              .Append(",\"mlw\":").Append(N(a.MlwKg))
              .Append(",\"mzfw\":").Append(N(a.MzfwKg))
              .Append(",\"fuel\":").Append(N(a.MaxFuelKg))
              .Append(",\"wing\":").Append(N(a.WingAreaM2))
              .Append(",\"span\":").Append(N(a.WingSpanM))
              .Append(",\"mac\":").Append(N(a.MacM))
              .Append(",\"tailArm\":").Append(N(a.TailArmM))
              .Append(",\"vmo\":").Append(N(a.VmoKt))
              .Append(",\"mmo\":").Append(N(a.Mmo))
              .Append(",\"vrefCg\":").Append(N(a.RefCgPercentMac))
              .Append(",\"source\":").Append(Q(a.DataSource))
              .Append(",\"toFlaps\":[");
            for (int i = 0; i < a.TakeoffFlaps.Count; i++)
            {
                if (i > 0) { sb.Append(','); }
                sb.Append("{\"name\":").Append(Q(a.TakeoffFlaps[i].Name))
                  .Append(",\"vfe\":").Append(N(a.TakeoffFlaps[i].VfeKt))
                  .Append(",\"def\":").Append(a.TakeoffFlaps[i].IsDefault ? "true" : "false").Append("}");
            }
            sb.Append("],\"ldFlaps\":[");
            for (int i = 0; i < a.LandingFlaps.Count; i++)
            {
                if (i > 0) { sb.Append(','); }
                sb.Append("{\"name\":").Append(Q(a.LandingFlaps[i].Name))
                  .Append(",\"vfe\":").Append(N(a.LandingFlaps[i].VfeKt))
                  .Append(",\"def\":").Append(a.LandingFlaps[i].IsDefault ? "true" : "false").Append("}");
            }
            sb.Append("],\"autobrakes\":[");
            for (int i = 0; i < a.LandingAutobrakes.Count; i++)
            {
                if (i > 0) { sb.Append(','); }
                sb.Append("{\"name\":").Append(Q(a.LandingAutobrakes[i].Name)).Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static FlapConfig PickFlap(List<FlapConfig> list, string name)
        {
            if (list.Count == 0) { return null; }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase)) { return list[i]; }
            }
            for (int i = 0; i < list.Count; i++) { if (list[i].IsDefault) { return list[i]; } }
            return list[0];
        }

        private static int PickAutobrake(Aircraft a, string name)
        {
            for (int i = 0; i < a.LandingAutobrakes.Count; i++)
            {
                if (string.Equals(a.LandingAutobrakes[i].Name, name, StringComparison.OrdinalIgnoreCase)) { return i; }
            }
            return 0;
        }

        private static RunwayCondition Cond(string s)
        {
            if (string.Equals(s, "wet", StringComparison.OrdinalIgnoreCase)) { return RunwayCondition.Wet; }
            if (string.Equals(s, "contaminated", StringComparison.OrdinalIgnoreCase)) { return RunwayCondition.Contaminated; }
            return RunwayCondition.Dry;
        }

        private static string TakeoffJson(Dictionary<string, string> q)
        {
            Aircraft a = Find(S(q, "ident", ""));
            if (a == null) { return "{\"error\":\"unknown aircraft\"}"; }

            TakeoffInput i = new TakeoffInput();
            i.Ac = a;
            i.Flap = PickFlap(a.TakeoffFlaps, S(q, "flap", ""));
            i.WeightKg = D(q, "weight", a.MtowKg * 0.88);
            i.CgPercentMac = D(q, "cg", a.RefCgPercentMac);
            i.ElevationM = D(q, "elev", 0);
            i.QnhHpa = D(q, "qnh", 1013.25);
            i.OatC = D(q, "oat", 15);
            double hw = D(q, "hw", 0), tw = D(q, "tw", 0);
            i.HeadwindKt = hw; i.TailwindKt = tw;
            i.RunwayLengthM = D(q, "rwy", 3000);
            i.ClearwayM = D(q, "clearway", 0);
            i.StopwayM = D(q, "stopway", 0);
            i.SlopePercent = D(q, "slope", 0);
            i.Condition = Cond(S(q, "cond", "dry"));
            i.DerateFraction = D(q, "derate", 0);
            i.BleedOn = D(q, "bleed", 1) > 0.5;
            i.AntiIceOn = D(q, "antiice", 0) > 0.5;
            i.ApuBleed = D(q, "apu", 0) > 0.5;
            i.FlexTempC = D(q, "flex", 0);

            TakeoffResult r = TakeoffCalculator.Compute(i);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"v1\":").Append(N(r.V1Kt))
              .Append(",\"vr\":").Append(N(r.VrKt))
              .Append(",\"v2\":").Append(N(r.V2Kt))
              .Append(",\"vs1g\":").Append(N(r.Vs1gKt))
              .Append(",\"vmcg\":").Append(N(r.VmcgKt))
              .Append(",\"vmca\":").Append(N(r.VmcaKt))
              .Append(",\"v1min\":").Append(N(r.V1MinKt))
              .Append(",\"v1max\":").Append(N(r.V1MaxKt))
              .Append(",\"tod\":").Append(N(r.TodAeoM))
              .Append(",\"asd\":").Append(N(r.AsdM))
              .Append(",\"groundRoll\":").Append(N(r.GroundRollAeoM))
              .Append(",\"air\":").Append(N(r.AirM))
              .Append(",\"grad2\":").Append(N(r.Grad2ndSegPct))
              .Append(",\"grad2req\":").Append(N(r.Grad2ndSegRequiredPct))
              .Append(",\"fieldWeight\":").Append(N(r.FieldLengthLimitedWeightKg))
              .Append(",\"todMargin\":").Append(N(r.TodMarginM))
              .Append(",\"asdMargin\":").Append(N(r.AsdMarginM))
              .Append(",\"thrustPerEng\":").Append(N(r.ThrustPerEngineN))
              .Append(",\"thrustTotal\":").Append(N(r.ThrustTotalN))
              .Append(",\"twr\":").Append(N(r.ThrustToWeight))
              .Append(",\"stallMargin\":").Append(N(r.StallMarginV2Pct))
              .Append(",\"limiting\":").Append(Q(r.LimitingFactor))
              .Append(",\"feasible\":").Append(r.Feasible ? "true" : "false")
              .Append(",\"climbLimited\":").Append(r.ClimbLimited ? "true" : "false")
              .Append(",\"assumedTemp\":").Append(N(r.AssumedTempC))
              .Append(",\"thrustReduction\":").Append(N(r.ThrustReductionPct))
              .Append("}");
            return sb.ToString();
        }

        private static string LandingJson(Dictionary<string, string> q)
        {
            Aircraft a = Find(S(q, "ident", ""));
            if (a == null) { return "{\"error\":\"unknown aircraft\"}"; }

            LandingInput i = new LandingInput();
            i.Ac = a;
            i.Flap = PickFlap(a.LandingFlaps, S(q, "flap", ""));
            i.WeightKg = D(q, "weight", a.MlwKg * 0.85);
            i.CgPercentMac = D(q, "cg", a.RefCgPercentMac);
            i.ElevationM = D(q, "elev", 0);
            i.QnhHpa = D(q, "qnh", 1013.25);
            i.OatC = D(q, "oat", 15);
            i.HeadwindKt = D(q, "hw", 0);
            i.TailwindKt = D(q, "tw", 0);
            i.RunwayLengthM = D(q, "rwy", 3000);
            i.SlopePercent = D(q, "slope", 0);
            i.Condition = Cond(S(q, "cond", "dry"));
            i.AutobrakeIndex = PickAutobrake(a, S(q, "autobrake", ""));
            i.UseReverse = D(q, "reverse", 1) > 0.5;

            LandingResult r = LandingCalculator.Compute(i);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"vref\":").Append(N(r.VrefKt))
              .Append(",\"vls\":").Append(N(r.VlsKt))
              .Append(",\"vapp\":").Append(N(r.VappKt))
              .Append(",\"vtd\":").Append(N(r.VtdKt))
              .Append(",\"vsr\":").Append(N(r.VsrKt))
              .Append(",\"actual\":").Append(N(r.UnfactoredM))
              .Append(",\"required\":").Append(N(r.RequiredM))
              .Append(",\"factor\":").Append(N(r.Factor))
              .Append(",\"groundRoll\":").Append(N(r.GroundRollM))
              .Append(",\"air\":").Append(N(r.AirDistM))
              .Append(",\"margin\":").Append(N(r.MarginM))
              .Append(",\"decel\":").Append(N(r.DecelMps2))
              .Append(",\"brakeMu\":").Append(N(r.BrakeMu))
              .Append(",\"autobrake\":").Append(Q(r.AutobrakeName))
              .Append(",\"brakeDecel\":").Append(N(r.BrakeDecelMps2))
              .Append(",\"antiSkid\":").Append(r.AntiSkidLimited ? "true" : "false")
              .Append(",\"brakeEnergy\":").Append(N(r.BrakeEnergyJ))
              .Append(",\"brakeEnergyPct\":").Append(N(r.BrakeEnergyPct))
              .Append(",\"brakeEnergyExceeded\":").Append(r.BrakeEnergyExceeded ? "true" : "false")
              .Append(",\"maxWeight\":").Append(N(r.MaxLandingWeightKg))
              .Append(",\"limiting\":").Append(Q(r.LimitingFactor))
              .Append(",\"feasible\":").Append(r.Feasible ? "true" : "false")
              .Append("}");
            return sb.ToString();
        }

        private static string FuelJson(Dictionary<string, string> q)
        {
            Aircraft a = Find(S(q, "ident", ""));
            if (a == null) { return "{\"error\":\"unknown aircraft\"}"; }

            FuelInput i = new FuelInput();
            i.Ac = a;
            i.PayloadKg = D(q, "payload", 0);
            i.ZfwKg = D(q, "zfw", a.MzfwKg * 0.90);
            i.TakeoffFuelKg = D(q, "fuel", a.MaxFuelKg * 0.55);
            i.RouteDistanceM = D(q, "dist", 800) * Const.NmToM;
            i.CruiseAltFt = D(q, "alt", 35000);
            i.WindComponentKt = D(q, "wind", 0);
            i.ContingencyPercent = D(q, "cont", 5);
            i.AlternateDistanceM = D(q, "altDist", 200) * Const.NmToM;
            i.HoldMinutes = D(q, "hold", 30);
            i.CostIndex = D(q, "ci", -1);

            FuelResult r = FuelCalculator.Compute(i);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"tow\":").Append(N(r.TowKg))
              .Append(",\"ldw\":").Append(N(r.LdwKg))
              .Append(",\"tripFuel\":").Append(N(r.TripFuelKg))
              .Append(",\"blockFuel\":").Append(N(r.BlockFuelKg))
              .Append(",\"totalRequired\":").Append(N(r.TotalFuelRequiredKg))
              .Append(",\"remaining\":").Append(N(r.RemainingFuelKg))
              .Append(",\"sufficient\":").Append(r.FuelSufficient ? "true" : "false")
              .Append(",\"tripTime\":").Append(N(r.TripTimeH))
              .Append(",\"blockTime\":").Append(N(r.BlockTimeH))
              .Append(",\"climbFuel\":").Append(N(r.ClimbFuelKg))
              .Append(",\"cruiseFuel\":").Append(N(r.CruiseFuelKg))
              .Append(",\"descentFuel\":").Append(N(r.DescentFuelKg))
              .Append(",\"reserve\":").Append(N(r.FinalReserveFuelKg))
              .Append(",\"alternate\":").Append(N(r.AlternateFuelKg))
              .Append(",\"contingency\":").Append(N(r.ContingencyFuelKg))
              .Append(",\"enduranceHold\":").Append(N(r.EnduranceHoldH))
              .Append(",\"enduranceCruise\":").Append(N(r.EnduranceCruiseH))
              .Append(",\"maxRange\":").Append(N(r.MaxRangeM / Const.NmToM))
              .Append(",\"ldRatio\":").Append(N(r.CruiseLiftToDrag))
              .Append(",\"flow\":").Append(N(r.CruiseFuelFlowKgPerH))
              .Append(",\"specificRange\":").Append(N(r.CruiseSpecificRangeKgPerNm))
              .Append(",\"costIndex\":").Append(N(r.CostIndex))
              .Append(",\"econMach\":").Append(N(r.EconMach))
              .Append(",\"mrcMach\":").Append(N(r.MrcMach))
              .Append(",\"maxSpeedMach\":").Append(N(r.MaxSpeedMach))
              .Append(",\"econSolved\":").Append(r.EconMachSolved ? "true" : "false")
              .Append("}");
            return sb.ToString();
        }
    }
}
