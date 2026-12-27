using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FlightPerf.Core
{
    /// <summary>
    /// 从 X-Plane 的 .acf 文件自动解析机型数据。
    ///
    /// .acf 是**文本格式**,形如:
    ///     P acf/_m_empty 8.5E4
    ///     P _wing/0/_Croot 22.45
    ///     P _engn/0/_thrust_max_limit 3.298E4
    /// 长度单位为英尺、质量与推力单位为磅,本类统一换算成 SI。
    ///
    /// 能可靠取到的:最大/空重、燃油、Vne/Mmo/Vso、发动机推力与数量、油耗 SFC、
    ///               机翼分段几何(面积/展长/MAC/平尾力臂)。
    /// 取不到的:MLW / MZFW(X-Plane 不强制,acf 里没有)、襟翼各档 CLmax、刹车能量。
    ///          其中 MLW/MZFW 按 **MTOW** 处理 —— 因为模拟器本身只限制最大重量,
    ///          这样得到的结果与机模在模拟器里的行为一致(用户要求"以机模为准")。
    /// </summary>
    public static class XPlaneAcf
    {
        private const double Ft = 0.3048;
        private const double LbToKg = 0.45359237;
        private const double LbfToN = 4.4482216;

        /// <summary>解析一个 .acf,失败返回 null(并写入 error)。</summary>
        public static Aircraft Parse(string acfPath, out string error)
        {
            error = null;
            try
            {
                if (!File.Exists(acfPath)) { error = "文件不存在"; return null; }
                Dictionary<string, string> kv = ReadKeys(acfPath);
                if (kv.Count == 0) { error = "无法解析(非 X-Plane 12 文本格式)"; return null; }

                Aircraft a = new Aircraft();
                string stem = Path.GetFileNameWithoutExtension(acfPath);
                a.Ident = stem;
                a.Name = stem;
                a.Family = stem;
                a.Manufacturer = "";
                a.IcaoType = stem.Length <= 4 ? stem.ToUpperInvariant() : stem.Substring(0, 4).ToUpperInvariant();
                a.Category = "X-Plane 机模";
                a.DataSource = "X-Plane 机模 .acf 自动解析";
                a.Notes = "由机模 .acf 自动解析生成。模拟器只限制最大重量,故 MLW/MZFW 取 MTOW;襟翼 CLmax 为估计值。";

                double mEmpty = Num(kv, "acf/_m_empty");
                double mMax = Num(kv, "acf/_m_max");
                double fuel = Num(kv, "acf/_m_fuel_max_tot");
                if (mMax <= 0) { error = "缺少最大重量(acf/_m_max)"; return null; }

                a.OewKg = mEmpty > 0 ? mEmpty * LbToKg : mMax * LbToKg * 0.52;
                a.MtowKg = mMax * LbToKg;
                // 模拟器不强制 MLW/MZFW,按 MTOW 处理才与机模行为一致
                a.MlwKg = a.MtowKg;
                a.MzfwKg = a.MtowKg;
                a.MaxFuelKg = fuel > 0 ? fuel * LbToKg : a.MtowKg * 0.30;
                a.FuelDensityKgPerL = 0.785;

                // ---- 几何:把机翼分段面元拼起来 ----
                double areaFt2, semiFt, macFt, macLeFt, acFt;
                bool ok = ComputeWing(kv, out areaFt2, out semiFt, out macFt, out macLeFt, out acFt);
                if (!ok) { error = "缺少机翼几何(_wing/N/_Croot)"; return null; }

                // 分段面元包含翼身融合段,面积略大于官方值;按 0.93 折算到净机翼面积
                a.WingAreaM2 = areaFt2 * Ft * Ft * 0.93;   // 段面积含翼身融合段,乘 0.93 折回净机翼
                // 段 0/1、2/3、4/5、6/7 是左右镜像,各段半段长之和正好等于翼展
                a.WingSpanM = semiFt * Ft;
                a.MacM = macFt * Ft;
                double tailAc = ComputeTailAc(kv);
                a.TailArmM = tailAc > 0 ? (tailAc - acFt) * Ft : 0.50 * a.WingSpanM;
                if (a.TailArmM <= 1.0) { a.TailArmM = 0.50 * a.WingSpanM; }
                a.RefCgPercentMac = 25.0;

                // ---- 限制 ----
                a.VmoKt = Num(kv, "acf/_Vne_kts");
                if (a.VmoKt <= 0) { a.VmoKt = 340; }
                a.Mmo = Num(kv, "acf/_Mmo");
                if (a.Mmo <= 0) { a.Mmo = 0.80; }
                a.MaxAltFt = Num(kv, "acf/_max_atc_alt_ft");
                if (a.MaxAltFt <= 0) { a.MaxAltFt = 41000; }
                a.MaxDemonstratedCrosswindKt = 30;

                // ---- 发动机 ----
                a.EngineCount = (int)Num(kv, "acf/_num_engn");
                if (a.EngineCount <= 0) { a.EngineCount = 2; }
                double thrLbf = Num(kv, "_engn/0/_thrust_max_limit");
                a.ThrustPerEngineN = thrLbf * LbfToN;
                if (a.ThrustPerEngineN <= 0) { error = "缺少发动机推力"; return null; }
                a.EngineModel = "X-Plane 机模";
                a.ThrustLapseSlope = 0.55;
                a.FlatRatingTempC = 30.0;
                a.HotDayThrustSlope = 0.010;
                a.BleedThrustPenaltyPct = 0.030;
                a.AntiIceThrustPenaltyPct = 0.010;
                a.ApuBleedThrustPenaltyPct = 0.010;
                a.MinTakeoffThrustFraction = 0.75;
                a.MaxFlexTempC = 65.0;

                // ---- 气动(缺项按经验值,并标注) ----
                double vso = Num(kv, "acf/_Vso_kts");
                a.ClMaxClean = 1.50;
                a.OswaldEClean = 0.84;
                a.ClMaxCruise = 0.62;
                a.Cd0Clean = 0.0195;

                // ---- 油耗:SFC 用机模值(lb/(lbf*h) → kg/(N*h)) ----
                double sfc = Num(kv, "acf/_jet_SFC_locrz");
                if (sfc <= 0) { sfc = Num(kv, "acf/_jet_SFC_hicrz"); }
                double sfcKgNth = sfc > 0 ? sfc * 0.1019716 : 0.0585;
                if (sfcKgNth < 0.035 || sfcKgNth > 0.09) { sfcKgNth = 0.0585; }

                // ---- 襟翼:按机型常见档位给两组,CLmax 为估计 ----
                a.TakeoffFlaps.Add(new FlapConfig("FLAPS 5", FlapKind.Takeoff, 2.05, 0.047, 0.35, 0.78, 250));
                a.TakeoffFlaps.Add(new FlapConfig("FLAPS 15", FlapKind.Takeoff, 2.22, 0.058, 0.45, 0.76, 210));
                a.TakeoffFlaps[0].IsDefault = true;
                a.LandingFlaps.Add(new FlapConfig("FLAPS 25", FlapKind.Landing, 2.32, 0.085, 0.52, 0.74, 195));
                a.LandingFlaps.Add(new FlapConfig("FLAPS 30", FlapKind.Landing, 2.48, 0.103, 0.58, 0.72, 175));
                a.LandingFlaps[0].IsDefault = true;

                // VMCG / VMCA 随尺度增长(与重量的平方根近似成正比),基准取 70 t 级客机
                double scale = Math.Sqrt(a.MtowKg / 70000.0);
                a.VmcgKt = MathUtil.Clamp(112.0 * scale, 85.0, 150.0);
                a.VmcaKt = MathUtil.Clamp(118.0 * scale, 90.0, 155.0);

                // 刹车能量上限:按最大着陆重量、约 140 kt 的动能再留 35% 余量。
                // 早先这里填成 MTOW×1000(只有 0.2 MJ,而实机是数百 MJ),
                // 导致 VMBE 被算成 100 kt,V1 的上下界被锁在同一个值上。
                double vRef = 140.0 * 0.514444;
                a.MaxBrakeEnergyJ = 0.5 * a.MlwKg * vRef * vRef * 1.35;
                a.VrefOverVsr = 1.23; a.TouchdownOverVref = 0.99;

                // ---- 巡航 ----
                a.CruiseMach = a.Mmo > 0.82 ? 0.82 : a.Mmo - 0.04;
                a.CruiseSfc = sfcKgNth;
                
                a.CruiseCd0Factor = 1.10;

                // ---- 起飞/着陆的结构系数(本程序简化模型的固有系数,非拟合) ----
                a.GroundRollFactor = 1.25; a.AirDistanceFactor = 1.25;
                a.LandingGroundFactor = 1.30; a.LandingAirFactor = 1.00;

                return a;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
        }

        // ---------------------------------------------------------------- 内部

        private static Dictionary<string, string> ReadKeys(string path)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.Ordinal);
            using (StreamReader r = new StreamReader(path, Encoding.UTF8, true))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Length < 3 || line[0] != 'P' || line[1] != ' ') { continue; }
                    int sp = line.IndexOf(' ', 2);
                    if (sp < 0) { continue; }
                    string key = line.Substring(2, sp - 2);
                    string val = line.Substring(sp + 1).Trim();
                    if (!kv.ContainsKey(key)) { kv[key] = val; }
                }
            }
            return kv;
        }

        private static double Num(Dictionary<string, string> kv, string key)
        {
            string s;
            if (!kv.TryGetValue(key, out s)) { return 0.0; }
            double v;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { return v; }
            return 0.0;
        }

        /// <summary>把主翼各分段(上反角 &lt; 45°、索引 &lt; 8)合成一副翼,返回面积/展长/MAC/气动中心站位。</summary>
        private static bool ComputeWing(Dictionary<string, string> kv, out double areaFt2,
                                        out double semiFt, out double macFt, out double macLeFt, out double acFt)
        {
            areaFt2 = 0; semiFt = 0; macFt = 0; macLeFt = 0; acFt = 0;

            double wArea = 0, wMac = 0, wMacLe = 0, span = 0;
            int found = 0;

            for (int i = 0; i < 8; i++)
            {
                double cr = Num(kv, "_wing/" + i + "/_Croot");
                double ct = Num(kv, "_wing/" + i + "/_Ctip");
                double semi = Num(kv, "_wing/" + i + "/_semilen_SEG");
                double dih = Num(kv, "_wing/" + i + "/_dihed_design");
                double swp = Num(kv, "_wing/" + i + "/_sweep_design");
                double z0 = Num(kv, "_wing/" + i + "/_geo_xyz/0,0,2");
                if (cr <= 0 || ct <= 0 || semi <= 0 || dih >= 45) { continue; }

                double lam = ct / cr;
                double area = (cr + ct) / 2.0 * semi;
                double mac = (2.0 / 3.0) * cr * (1 + lam + lam * lam) / (1 + lam);
                double yMac = semi * ((1 + 2 * lam) / (3 * (1 + lam)));
                double macLe = z0 + yMac * Math.Tan(swp * Math.PI / 180.0);

                wArea += area; wMac += mac * area; wMacLe += macLe * area; span += semi;
                found++;
            }
            if (found == 0) { return false; }

            areaFt2 = wArea;
            semiFt = span;
            macFt = wMac / wArea;
            macLeFt = wMacLe / wArea;
            acFt = macLeFt + 0.25 * macFt;
            return true;
        }

        /// <summary>平尾气动中心站位:非垂直面、面积 &gt; 50 ft²、且站位最靠后的那一段。</summary>
        private static double ComputeTailAc(Dictionary<string, string> kv)
        {
            double bestZ = -1e9, bestAc = 0;
            for (int i = 0; i < 20; i++)
            {
                double cr = Num(kv, "_wing/" + i + "/_Croot");
                double ct = Num(kv, "_wing/" + i + "/_Ctip");
                double semi = Num(kv, "_wing/" + i + "/_semilen_SEG");
                double dih = Num(kv, "_wing/" + i + "/_dihed_design");
                double swp = Num(kv, "_wing/" + i + "/_sweep_design");
                double z0 = Num(kv, "_wing/" + i + "/_geo_xyz/0,0,2");
                if (cr <= 0 || ct <= 0 || semi <= 0 || dih >= 45) { continue; }
                double area = (cr + ct) / 2.0 * semi;
                if (area < 50) { continue; }
                if (z0 <= bestZ) { continue; }
                double lam = ct / cr;
                double mac = (2.0 / 3.0) * cr * (1 + lam + lam * lam) / (1 + lam);
                double yMac = semi * ((1 + 2 * lam) / (3 * (1 + lam)));
                double macLe = z0 + yMac * Math.Tan(swp * Math.PI / 180.0);
                bestZ = z0;
                bestAc = macLe + 0.25 * mac;
            }
            return bestAc;
        }
    }
}
