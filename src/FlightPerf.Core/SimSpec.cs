using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FlightPerf.Core
{
    /// <summary>
    /// 机模规格覆盖表。
    ///
    /// 为什么需要它:`.acf` 里的参数来自模拟器,部分**与机模自己的手册矛盾**。
    /// 已确认的例子:Laminar 的 A330-300,`.acf` 写单发推力 102 900 lbf(458 kN),
    /// 而它的官方手册写 2 × Trent 700、70 000 lbf(311 kN/台)—— 差 47%。
    /// 用被放大的推力算起飞,距离会短得离谱(200 t 时只有 1 133 m,手册是 2 500 m)。
    ///
    /// 所以:凡是手册给了规格的机型,一律以**手册**为准覆盖 acf,
    /// 并按手册的起飞/着陆距离反解结构系数,使算出的距离落在手册值上。
    /// </summary>
    public static class SimSpec
    {
        public sealed class Entry
        {
            public string Match = "";        // ident 包含此子串即匹配(不区分大小写)
            public double MtowKg;
            public double MlwKg;
            public double MzfwKg;
            public double OewKg;
            public double ThrustN;           // 单发
            public double TodM;              // 手册起飞距离(海平面 ISA 最大重量)
            public double LdgM;              // 手册着陆距离
            public string Source = "";
        }

        private static List<Entry> _cache;

        /// <summary>读取与程序同目录(或 Core 目录)下的 data\simspec.csv。</summary>
        public static List<Entry> Load()
        {
            if (_cache != null) { return _cache; }
            _cache = new List<Entry>();

            string[] cands = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "simspec.csv"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "simspec.csv")
            };
            string path = null;
            for (int i = 0; i < cands.Length; i++) { if (File.Exists(cands[i])) { path = cands[i]; break; } }
            if (path == null) { return _cache; }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0 || ln[0] == '#') { continue; }
                    string[] p = ln.Split(',');
                    if (p.Length < 9) { continue; }
                    Entry e = new Entry();
                    e.Match = p[0].Trim();
                    e.MtowKg = Num(p[1]); e.MlwKg = Num(p[2]); e.MzfwKg = Num(p[3]); e.OewKg = Num(p[4]);
                    e.ThrustN = Num(p[5]); e.TodM = Num(p[6]); e.LdgM = Num(p[7]);
                    e.Source = p[8].Trim();
                    if (e.Match.Length > 0) { _cache.Add(e); }
                }
            }
            catch { }
            return _cache;
        }

        private static double Num(string s)
        {
            double v;
            if (double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { return v; }
            return 0.0;
        }

        /// <summary>
        /// 用手册规格覆盖机型,并按手册距离反解结构系数。
        /// 返回命中的规格条目(未命中返回 null)。
        /// </summary>
        public static Entry Apply(Aircraft a)
        {
            if (a == null) { return null; }
            List<Entry> all = Load();
            Entry hit = null;
            for (int i = 0; i < all.Count; i++)
            {
                if (a.Ident.IndexOf(all[i].Match, StringComparison.OrdinalIgnoreCase) >= 0) { hit = all[i]; break; }
            }
            if (hit == null) { return null; }

            if (hit.MtowKg > 0) { a.MtowKg = hit.MtowKg; }
            if (hit.MlwKg > 0) { a.MlwKg = Math.Min(hit.MlwKg, a.MtowKg); }
            if (hit.MzfwKg > 0) { a.MzfwKg = Math.Min(hit.MzfwKg, a.MlwKg); }
            if (hit.OewKg > 0) { a.OewKg = hit.OewKg; }
            if (hit.ThrustN > 0) { a.ThrustPerEngineN = hit.ThrustN; }
            a.DataSource = (a.DataSource + " + " + hit.Source).Trim(' ', '+', ' ');
            a.Notes = "参数以机模手册为准(acf 的推力等参数与手册不一致),起飞/着陆距离已按手册值标定。" + a.Notes;

            Calibrate(a, hit);
            return hit;
        }

        /// <summary>反复调整结构系数,使海平面 ISA 最大重量下的距离落在手册值上。</summary>
        private static void Calibrate(Aircraft a, Entry e)
        {
            if (e.TodM > 0)
            {
                for (int k = 0; k < 8; k++)
                {
                    TakeoffInput i = new TakeoffInput();
                    i.Ac = a;
                    i.Flap = a.TakeoffFlaps.Count > 0 ? a.TakeoffFlaps[0] : null;
                    i.WeightKg = a.MtowKg;
                    i.CgPercentMac = a.RefCgPercentMac;
                    i.ElevationM = 0; i.QnhHpa = 1013.25; i.OatC = 15;
                    i.RunwayLengthM = 4000;
                    TakeoffResult r = TakeoffCalculator.Compute(i);
                    double cur = r.TodAeoM;
                    if (cur <= 0) { break; }
                    double ratio = e.TodM / cur;
                    if (Math.Abs(ratio - 1.0) < 0.002) { break; }
                    // 只调地面段系数:空中段系数一起放大会把空中段撑大,
                    // TOD 虽然凑上了,但平衡场长的 V1 速度带会被压死(V1min=V1max)。
                    double step = Math.Pow(ratio, 0.8);
                    a.GroundRollFactor *= step;
                    if (a.GroundRollFactor < 0.3) { a.GroundRollFactor = 0.3; }
                    if (a.GroundRollFactor > 6.0) { a.GroundRollFactor = 6.0; }
                    if (a.AirDistanceFactor < 0.3) { a.AirDistanceFactor = 0.3; }
                    if (a.AirDistanceFactor > 6.0) { a.AirDistanceFactor = 6.0; }
                }
            }
            if (e.LdgM > 0)
            {
                for (int k = 0; k < 8; k++)
                {
                    LandingInput i = new LandingInput();
                    i.Ac = a;
                    i.Flap = a.LandingFlaps.Count > 0 ? a.LandingFlaps[0] : null;
                    i.WeightKg = a.MlwKg;
                    i.CgPercentMac = a.RefCgPercentMac;
                    i.ElevationM = 0; i.QnhHpa = 1013.25; i.OatC = 15;
                    i.RunwayLengthM = 4000;
                    a.EnsureAutobrakeDefaults();
                    i.AutobrakeIndex = 0;          // OFF = 人工最大刹车,与手册基准一致
                    i.UseReverse = true;
                    LandingResult r = LandingCalculator.Compute(i);
                    double cur = r.UnfactoredM;
                    if (cur <= 0) { break; }
                    double ratio = e.LdgM / cur;
                    if (Math.Abs(ratio - 1.0) < 0.002) { break; }
                    a.LandingGroundFactor *= Math.Pow(ratio, 0.8);
                    if (a.LandingGroundFactor < 0.3) { a.LandingGroundFactor = 0.3; }
                    if (a.LandingGroundFactor > 6.0) { a.LandingGroundFactor = 6.0; }
                }
            }
        }
    }
}
