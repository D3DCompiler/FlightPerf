using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml.Linq;

namespace FlightPerf.Core
{
    /// <summary>
    /// 机型族:界面第一级下拉框的内容。
    /// 同一族的不同子型号只在发动机(及少量重量)上不同,因此界面上
    /// "选机型"只到族这一级,具体发动机由第二级下拉框选择。
    /// </summary>
    public sealed class AircraftFamily
    {
        /// <summary>
        /// 机型族名称。
        ///
        /// **必须是属性而不是字段** —— WPF 的数据绑定(含 DisplayMemberPath)只能绑定属性,
        /// 绑定到字段会静默失败:下拉列表的每一行都渲染成空白。
        /// 这里踩过一次:启动时因为"外部选择"回退到 ToString() 看着正常,
        /// 一旦用户真的去点选,文字就全没了。
        /// </summary>
        public string Name { get; set; }

        public List<Aircraft> Variants { get; private set; }

        public AircraftFamily()
        {
            Name = "";
            Variants = new List<Aircraft>();
        }

        /// <summary>该族第一个子型号(用作默认选择)</summary>
        public Aircraft DefaultVariant
        {
            get { return Variants.Count > 0 ? Variants[0] : null; }
        }

        public override string ToString() { return Name; }
    }

    /// <summary>机型库加载结果。</summary>
    public sealed class Fleet
    {
        public List<Aircraft> Aircraft = new List<Aircraft>();
        public List<string> Warnings = new List<string>();
        public List<string> Sources = new List<string>();

        public Aircraft Find(string ident)
        {
            for (int i = 0; i < Aircraft.Count; i++)
            {
                if (string.Equals(Aircraft[i].Ident, ident, StringComparison.OrdinalIgnoreCase))
                {
                    return Aircraft[i];
                }
            }
            return null;
        }

        public Aircraft ByIndex(int i)
        {
            if (i < 0 || i >= Aircraft.Count) { return null; }
            return Aircraft[i];
        }

        /// <summary>按机型族分组,保持机型库里的原有顺序。</summary>
        public List<AircraftFamily> Families()
        {
            List<AircraftFamily> list = new List<AircraftFamily>();
            Dictionary<string, AircraftFamily> map =
                new Dictionary<string, AircraftFamily>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < Aircraft.Count; i++)
            {
                Aircraft a = Aircraft[i];
                string key = a.FamilyName;
                AircraftFamily f;
                if (!map.TryGetValue(key, out f))
                {
                    f = new AircraftFamily();
                    f.Name = key;
                    map[key] = f;
                    list.Add(f);
                }
                f.Variants.Add(a);
            }
            return list;
        }
    }

    /// <summary>
    /// 机型数据加载器。
    /// 数据优先级:程序目录下 data\aircraft\*.xml 覆盖 &gt; 程序集内嵌资源。
    /// 内嵌资源保证即使 data 目录缺失,程序依然有完整机型数据可用。
    /// </summary>
    public static class AircraftLibrary
    {
        public const string DataFolderName = "aircraft";

        /// <summary>从内嵌资源 + 外部目录装配机型库,按 Ident 去重,外部数据覆盖内嵌数据。</summary>
        public static Fleet LoadAll()
        {
            Fleet fleet = new Fleet();
            Dictionary<string, Aircraft> map = new Dictionary<string, Aircraft>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();

            // 1) 内嵌资源
            List<string> embedded = new List<string>();
            Assembly asm = typeof(AircraftLibrary).Assembly;
            string[] names = asm.GetManifestResourceNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    embedded.Add(names[i]);
                }
            }
            embedded.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < embedded.Count; i++)
            {
                try
                {
                    using (Stream s = asm.GetManifestResourceStream(embedded[i]))
                    {
                        if (s == null) { continue; }
                        LoadStream(s, "内嵌:" + ShortName(embedded[i]), fleet, map, order);
                    }
                }
                catch (Exception ex)
                {
                    fleet.Warnings.Add("内嵌资源 " + embedded[i] + " 解析失败: " + ex.Message);
                }
            }
            if (embedded.Count > 0)
            {
                fleet.Sources.Add("程序集内嵌机型数据 (" + embedded.Count.ToString(CultureInfo.InvariantCulture) + " 个文件)");
            }

            // 2) 外部目录覆盖
            List<string> dirs = CandidateDataDirectories();
            for (int i = 0; i < dirs.Count; i++)
            {
                string dir = dirs[i];
                if (!Directory.Exists(dir)) { continue; }
                string[] files = Directory.GetFiles(dir, "*.xml");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                if (files.Length == 0) { continue; }
                for (int k = 0; k < files.Length; k++)
                {
                    try
                    {
                        using (FileStream fs = new FileStream(files[k], FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            LoadStream(fs, files[k], fleet, map, order);
                        }
                    }
                    catch (Exception ex)
                    {
                        fleet.Warnings.Add("文件 " + files[k] + " 解析失败: " + ex.Message);
                    }
                }
                fleet.Sources.Add("外部数据目录: " + dir);
                break;   // 只取第一个存在的外部目录,避免重复
            }

            for (int i = 0; i < order.Count; i++)
            {
                fleet.Aircraft.Add(map[order[i]]);
            }

            if (fleet.Aircraft.Count == 0)
            {
                throw new InvalidOperationException(
                    "未能加载任何机型数据。请确认 data\\aircraft\\*.xml 存在,或重新构建以打包内嵌数据。");
            }
            return fleet;
        }

        private static string ShortName(string resourceName)
        {
            int p = resourceName.LastIndexOf('.');
            int q = resourceName.LastIndexOf('.', p > 0 ? p - 1 : 0);
            if (q >= 0 && p > q) { return resourceName.Substring(q + 1); }
            return resourceName;
        }

        /// <summary>可能的数据目录(按优先级)。</summary>
        public static List<string> CandidateDataDirectories()
        {
            List<string> list = new List<string>();
            string baseDir = null;
            try { baseDir = AppDomain.CurrentDomain.BaseDirectory; }
            catch { }
            if (string.IsNullOrEmpty(baseDir))
            {
                try
                {
                    Assembly a = typeof(AircraftLibrary).Assembly;
                    if (a != null && !string.IsNullOrEmpty(a.Location))
                    {
                        baseDir = Path.GetDirectoryName(a.Location);
                    }
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(baseDir))
            {
                list.Add(Path.Combine(baseDir, Path.Combine("data", DataFolderName)));
                // build\app\  ->  ../../data/aircraft  (源码树)
                try
                {
                    DirectoryInfo up2 = Directory.GetParent(baseDir);
                    if (up2 != null && up2.Parent != null)
                    {
                        list.Add(Path.Combine(up2.Parent.FullName, Path.Combine("data", DataFolderName)));
                    }
                }
                catch { }
                try
                {
                    DirectoryInfo up3 = Directory.GetParent(baseDir);
                    if (up3 != null)
                    {
                        list.Add(Path.Combine(up3.FullName, Path.Combine("data", DataFolderName)));
                    }
                }
                catch { }
            }
            try
            {
                list.Add(Path.Combine(Environment.CurrentDirectory, Path.Combine("data", DataFolderName)));
            }
            catch { }
            return list;
        }

        private static void LoadStream(Stream s, string source, Fleet fleet,
                                       Dictionary<string, Aircraft> map, List<string> order)
        {
            XDocument doc = XDocument.Load(s);
            XElement root = doc.Root;
            if (root == null) { throw new InvalidDataException("空 XML"); }
            if (root.Name.LocalName == "Aircraft")
            {
                AddAircraft(ParseAircraft(root, source), map, order);
            }
            else
            {
                bool any = false;
                foreach (XElement e in root.Elements("Aircraft"))
                {
                    AddAircraft(ParseAircraft(e, source), map, order);
                    any = true;
                }
                if (!any) { throw new InvalidDataException("未找到 <Aircraft> 节点"); }
            }
        }

        private static void AddAircraft(Aircraft ac, Dictionary<string, Aircraft> map, List<string> order)
        {
            if (ac == null) { return; }
            if (!map.ContainsKey(ac.Ident))
            {
                order.Add(ac.Ident);
                map[ac.Ident] = ac;
            }
            else
            {
                // 后加载者(外部目录)覆盖内嵌数据
                map[ac.Ident] = ac;
            }
        }

        // ------------------------------------------------------------ 解析
        private static string S(XElement e, string attr, string dflt)
        {
            if (e == null) { return dflt; }
            XAttribute a = e.Attribute(attr);
            if (a == null || string.IsNullOrEmpty(a.Value)) { return dflt; }
            return a.Value.Trim();
        }

        private static double D(XElement e, string attr, double dflt)
        {
            if (e == null) { return dflt; }
            XAttribute a = e.Attribute(attr);
            if (a == null || string.IsNullOrEmpty(a.Value)) { return dflt; }
            double v;
            if (!double.TryParse(a.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                throw new FormatException("属性 " + attr + " 不是合法数值: '" + a.Value + "'");
            }
            return v;
        }

        private static int I(XElement e, string attr, int dflt)
        {
            return (int)Math.Round(D(e, attr, dflt));
        }

        private static bool B(XElement e, string attr, bool dflt)
        {
            string v = S(e, attr, null);
            if (v == null) { return dflt; }
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }

        public static Aircraft ParseAircraft(XElement e, string source)
        {
            Aircraft a = new Aircraft();

            a.Ident = S(e, "ident", "");
            a.Name = S(e, "name", a.Ident);
            a.Manufacturer = S(e, "manufacturer", "");
            a.IcaoType = S(e, "icao", "");
            a.Category = S(e, "category", "");
            a.EngineModel = S(e, "engine", "");
            a.EngineCount = I(e, "engines", 2);
            a.DataSource = S(e, "dataSource", "");
            a.Family = S(e, "family", "");
            if (string.IsNullOrEmpty(a.Ident))
            {
                throw new InvalidDataException("<Aircraft> 缺少 ident 属性 (" + source + ")");
            }

            XElement mass = e.Element("Mass");
            a.OewKg = D(mass, "oew", a.OewKg);
            a.MtowKg = D(mass, "mtow", a.MtowKg);
            a.MlwKg = D(mass, "mlw", a.MlwKg);
            a.MzfwKg = D(mass, "mzfw", a.MzfwKg);
            a.MaxFuelKg = D(mass, "maxFuel", a.MaxFuelKg);
            a.FuelDensityKgPerL = D(mass, "fuelDensity", a.FuelDensityKgPerL);

            XElement geo = e.Element("Geometry");
            a.WingAreaM2 = D(geo, "wingArea", a.WingAreaM2);
            a.WingSpanM = D(geo, "wingSpan", a.WingSpanM);

            XElement aero = e.Element("Aero");
            a.Cd0Clean = D(aero, "cd0Clean", a.Cd0Clean);
            a.OswaldEClean = D(aero, "oswaldE", a.OswaldEClean);
            a.ClMaxClean = D(aero, "clMaxClean", a.ClMaxClean);
            a.ClMaxCruise = D(aero, "clMaxCruise", a.ClMaxCruise);

            // 重心几何:平尾力臂是重心模型的唯一几何输入,详见 Aircraft.TailArmM 的说明
            XElement cg = e.Element("Cg");
            a.MacM = D(cg, "macM", a.MacM);
            a.TailArmM = D(cg, "tailArmM", a.TailArmM);
            a.RefCgPercentMac = D(cg, "refPercent", a.RefCgPercentMac);

            XElement eng = e.Element("Engine");
            a.ThrustPerEngineN = D(eng, "thrustSLS", a.ThrustPerEngineN);
            a.ThrustLapseSlope = D(eng, "lapseSlope", a.ThrustLapseSlope);
            a.FlatRatingTempC = D(eng, "flatRatingC", a.FlatRatingTempC);
            a.HotDayThrustSlope = D(eng, "hotDaySlope", a.HotDayThrustSlope);
            a.BleedThrustPenaltyPct = D(eng, "bleedPenaltyPct", a.BleedThrustPenaltyPct);
            a.AntiIceThrustPenaltyPct = D(eng, "antiIcePenaltyPct", a.AntiIceThrustPenaltyPct);
            a.ApuBleedThrustPenaltyPct = D(eng, "apuBleedPenaltyPct", a.ApuBleedThrustPenaltyPct);
            a.MinTakeoffThrustFraction = D(eng, "minThrustFraction", a.MinTakeoffThrustFraction);
            a.MaxFlexTempC = D(eng, "maxFlexTempC", a.MaxFlexTempC);
            // 自动刹车档位:<Autobrakes><Autobrake name="LO" decel="1.7" />...</Autobrakes>
            XElement rev = e.Element("Reverse");
            a.ReverseFullKt = D(rev, "fullKt", a.ReverseFullKt);
            a.ReverseZeroKt = D(rev, "zeroKt", a.ReverseZeroKt);

            XElement ab = e.Element("Autobrakes");
            if (ab != null)
            {
                foreach (XElement s in ab.Elements("Autobrake"))
                {
                    a.LandingAutobrakes.Add(new AutobrakeSetting(S(s, "name", "?"), D(s, "decel", 0.0)));
                }
            }
            a.EnsureAutobrakeDefaults();

            XElement lim = e.Element("Limits");
            a.VmoKt = D(lim, "vmo", a.VmoKt);            a.Mmo = D(lim, "mmo", a.Mmo);
            a.VmcgKt = D(lim, "vmcg", a.VmcgKt);
            a.VmcaKt = D(lim, "vmca", a.VmcaKt);
            a.MaxBrakeEnergyJ = D(lim, "maxBrakeEnergyJ", a.MaxBrakeEnergyJ);
            a.MaxAltFt = D(lim, "maxAltFt", a.MaxAltFt);
            a.MaxDemonstratedCrosswindKt = D(lim, "maxCrosswind", a.MaxDemonstratedCrosswindKt);

            XElement to = e.Element("Takeoff");
            if (to != null)
            {
                a.RotationTimeS = D(to, "rotationTime", a.RotationTimeS);
                a.VlofOverVr = D(to, "vlofOverVr", a.VlofOverVr);
                a.GroundRollFactor = D(to, "groundRollFactor", a.GroundRollFactor);
                a.AirDistanceFactor = D(to, "airDistanceFactor", a.AirDistanceFactor);
                a.SpoolDownTimeS = D(to, "spoolDownTime", a.SpoolDownTimeS);
                a.BrakeMuDry = D(to, "brakeMuDry", a.BrakeMuDry);
                a.BrakeMuWet = D(to, "brakeMuWet", a.BrakeMuWet);
                a.BrakeMuContaminated = D(to, "brakeMuContaminated", a.BrakeMuContaminated);
                a.V1MarginOverVmcgKt = D(to, "v1MarginOverVmcg", a.V1MarginOverVmcgKt);
                foreach (XElement f in to.Elements("Flaps"))
                {
                    a.TakeoffFlaps.Add(ParseFlap(f, FlapKind.Takeoff));
                }
            }

            XElement ldg = e.Element("Landing");
            if (ldg != null)
            {
                a.VrefOverVsr = D(ldg, "vrefOverVsr", a.VrefOverVsr);
                a.LandingAirFactor = D(ldg, "airDistanceFactor", a.LandingAirFactor);
                a.LandingGroundFactor = D(ldg, "groundRollFactor", a.LandingGroundFactor);
                a.TouchdownOverVref = D(ldg, "touchdownOverVref", a.TouchdownOverVref);
                a.BrakeTransitionTimeS = D(ldg, "brakeTransition", a.BrakeTransitionTimeS);
                a.SpoilerLiftDump = D(ldg, "spoilerLiftDump", a.SpoilerLiftDump);
                foreach (XElement f in ldg.Elements("Flaps"))
                {
                    a.LandingFlaps.Add(ParseFlap(f, FlapKind.Landing));
                }
            }

            XElement cr = e.Element("Cruise");
            if (cr != null)
            {
                a.CruiseMach = D(cr, "mach", a.CruiseMach);
                a.InitialCruiseAltFt = D(cr, "initialAltFt", a.InitialCruiseAltFt);
                a.CruiseCd0Factor = D(cr, "cd0Factor", a.CruiseCd0Factor);
                a.CruiseSfc = D(cr, "sfc", a.CruiseSfc);
                a.ClimbIasKt = D(cr, "climbIas", a.ClimbIasKt);
                a.ClimbMach = D(cr, "climbMach", a.ClimbMach);
                a.ClimbThrustFactor = D(cr, "climbThrustFactor", a.ClimbThrustFactor);
                a.ClimbSfcFactor = D(cr, "climbSfcFactor", a.ClimbSfcFactor);
                a.ClimbRocSeaLevelFpm = D(cr, "climbRocSL", a.ClimbRocSeaLevelFpm);
                a.ClimbRocRefWeightKg = D(cr, "climbRocRefWeight", a.ClimbRocRefWeightKg);
                a.ClimbCeilingFt = D(cr, "climbCeilingFt", a.ClimbCeilingFt);
                a.ClimbRocExponent = D(cr, "climbRocExp", a.ClimbRocExponent);
                a.HoldIasKt = D(cr, "holdIas", a.HoldIasKt);
                a.DescentIasKt = D(cr, "descentIas", a.DescentIasKt);
                a.DescentMach = D(cr, "descentMach", a.DescentMach);
                a.DescentRateFpm = D(cr, "descentRate", a.DescentRateFpm);
                a.DescentFuelFlowKgPerH = D(cr, "descentFuelFlow", a.DescentFuelFlowKgPerH);
                a.HoldFuelFlowKgPerH = D(cr, "holdFuelFlow", a.HoldFuelFlowKgPerH);
                a.HoldAltFt = D(cr, "holdAltFt", a.HoldAltFt);
                a.TaxiFuelFlowKgPerH = D(cr, "taxiFuelFlow", a.TaxiFuelFlowKgPerH);
                a.ApuFuelFlowKgPerH = D(cr, "apuFuelFlow", a.ApuFuelFlowKgPerH);
                a.ApproachFuelKg = D(cr, "approachFuel", a.ApproachFuelKg);
                a.TakeoffFuelKg = D(cr, "takeoffFuel", a.TakeoffFuelKg);
                a.MaxAltFt = D(cr, "maxAltFt", a.MaxAltFt);
            }

            XElement notes = e.Element("Notes");
            if (notes != null) { a.Notes = notes.Value.Trim(); }

            if (a.TakeoffFlaps.Count == 0)
            {
                throw new InvalidDataException(a.Ident + " 未定义任何起飞襟翼构型");
            }
            if (a.LandingFlaps.Count == 0)
            {
                throw new InvalidDataException(a.Ident + " 未定义任何降落襟翼构型");
            }
            return a;
        }

        private static XElement[] BuildAutobrakeElements(Aircraft a)
        {
            a.EnsureAutobrakeDefaults();
            List<XElement> list = new List<XElement>();
            for (int i = 0; i < a.LandingAutobrakes.Count; i++)
            {
                AutobrakeSetting s = a.LandingAutobrakes[i];
                list.Add(new XElement("Autobrake",
                    new XAttribute("name", s.Name),
                    new XAttribute("decel", s.DecelMps2)));
            }
            return list.ToArray();
        }

        private static FlapConfig ParseFlap(XElement f, FlapKind kind)
        {
            FlapConfig c = new FlapConfig();
            c.Kind = kind;
            c.Name = S(f, "name", kind == FlapKind.Takeoff ? "TO" : "LDG");
            c.ClMax = D(f, "clMax", c.ClMax);
            c.Cd0 = D(f, "cd0", c.Cd0);
            c.ClGround = D(f, "clGround", c.ClGround);
            c.OswaldE = D(f, "oswaldE", c.OswaldE);
            c.VfeKt = D(f, "vfe", c.VfeKt);
            c.IsDefault = B(f, "default", false);
            c.Note = S(f, "note", "");
            if (c.ClMax <= 0.2)
            {
                throw new InvalidDataException("构型 " + c.Name + " 的 clMax 不合理: " + c.ClMax.ToString(CultureInfo.InvariantCulture));
            }
            return c;
        }

        /// <summary>把机型库写出为 XML 文本(用于界面上的"查看数据"与导出)。</summary>
        public static string ToXml(Aircraft a)
        {
            XElement e = new XElement("Aircraft",
                new XAttribute("ident", a.Ident),
                new XAttribute("name", a.Name),
                new XAttribute("manufacturer", a.Manufacturer),
                new XAttribute("icao", a.IcaoType),
                new XAttribute("category", a.Category),
                new XAttribute("family", a.Family),
                new XAttribute("engine", a.EngineModel),
                new XAttribute("engines", a.EngineCount),
                new XElement("Mass",
                    new XAttribute("oew", a.OewKg),
                    new XAttribute("mtow", a.MtowKg),
                    new XAttribute("mlw", a.MlwKg),
                    new XAttribute("mzfw", a.MzfwKg),
                    new XAttribute("maxFuel", a.MaxFuelKg),
                    new XAttribute("fuelDensity", a.FuelDensityKgPerL)),
                new XElement("Geometry",
                    new XAttribute("wingArea", a.WingAreaM2),
                    new XAttribute("wingSpan", a.WingSpanM)),
                new XElement("Aero",
                    new XAttribute("cd0Clean", a.Cd0Clean),
                    new XAttribute("oswaldE", a.OswaldEClean),
                    new XAttribute("clMaxClean", a.ClMaxClean),
                    new XAttribute("clMaxCruise", a.ClMaxCruise)),
                new XElement("Engine",
                    new XAttribute("count", a.EngineCount),
                    new XAttribute("model", a.EngineModel),
                    new XAttribute("thrustSLS", a.ThrustPerEngineN),
                    new XAttribute("lapseSlope", a.ThrustLapseSlope),
                    new XAttribute("flatRatingC", a.FlatRatingTempC),
                    new XAttribute("hotDaySlope", a.HotDayThrustSlope),
                    new XAttribute("minThrustFraction", a.MinTakeoffThrustFraction),
                    new XAttribute("maxFlexTempC", a.MaxFlexTempC)),

                new XElement("Autobrakes",
                    BuildAutobrakeElements(a)),
                new XElement("Reverse",
                    new XAttribute("fullKt", a.ReverseFullKt),
                    new XAttribute("zeroKt", a.ReverseZeroKt)),
                new XElement("Limits",
                    new XAttribute("vmo", a.VmoKt),
                    new XAttribute("mmo", a.Mmo),
                    new XAttribute("vmcg", a.VmcgKt),
                    new XAttribute("vmca", a.VmcaKt),
                    new XAttribute("maxBrakeEnergyJ", a.MaxBrakeEnergyJ),
                    new XAttribute("maxAltFt", a.MaxAltFt),
                    new XAttribute("maxCrosswind", a.MaxDemonstratedCrosswindKt)),
                new XElement("Takeoff",
                    new XAttribute("rotationTime", a.RotationTimeS),
                    new XAttribute("groundRollFactor", a.GroundRollFactor),
                    new XAttribute("airDistanceFactor", a.AirDistanceFactor),
                    FlapsXml(a.TakeoffFlaps)),
                new XElement("Landing",
                    new XAttribute("vrefOverVsr", a.VrefOverVsr),
                    new XAttribute("airDistanceFactor", a.LandingAirFactor),
                    new XAttribute("groundRollFactor", a.LandingGroundFactor),
                    FlapsXml(a.LandingFlaps)),
                new XElement("Cruise",
                    new XAttribute("mach", a.CruiseMach),
                    new XAttribute("initialAltFt", a.InitialCruiseAltFt),
                    new XAttribute("cd0Factor", a.CruiseCd0Factor),
                    new XAttribute("sfc", a.CruiseSfc),
                    new XAttribute("climbIas", a.ClimbIasKt),
                    new XAttribute("climbMach", a.ClimbMach),
                    new XAttribute("climbRocSL", a.ClimbRocSeaLevelFpm),
                    new XAttribute("climbCeilingFt", a.ClimbCeilingFt),
                    new XAttribute("holdIas", a.HoldIasKt),
                    new XAttribute("descentIas", a.DescentIasKt),
                    new XAttribute("descentMach", a.DescentMach),
                    new XAttribute("holdFuelFlow", a.HoldFuelFlowKgPerH),
                    new XAttribute("taxiFuelFlow", a.TaxiFuelFlowKgPerH)));
            return e.ToString();
        }

        private static object[] FlapsXml(List<FlapConfig> flaps)
        {
            object[] arr = new object[flaps.Count];
            for (int i = 0; i < flaps.Count; i++)
            {
                FlapConfig c = flaps[i];
                arr[i] = new XElement("Flaps",
                    new XAttribute("name", c.Name),
                    new XAttribute("clMax", c.ClMax),
                    new XAttribute("cd0", c.Cd0),
                    new XAttribute("clGround", c.ClGround),
                    new XAttribute("oswaldE", c.OswaldE),
                    new XAttribute("vfe", c.VfeKt),
                    c.IsDefault ? new XAttribute("default", "true") : null);
            }
            return arr;
        }
    }
}
