using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Media;
using FlightPerf.Core;

namespace FlightPerf.App.ViewModels
{
    /// <summary>降落性能视图模型。</summary>
    public sealed class LandingViewModel : ViewModelBase
    {
        private readonly MainViewModel _main;
        private UnitProfile _u;
        private Aircraft _ac;
        private bool _loading;

        private double _weightKg;
        private double _cgPercentMac = 25;
        private double _elevM;
        private double _qnhHpa = 1013;
        private double _oatC = 15;
        private double _headwind;
        private double _tailwind;
        private double _gust;
        private double _runway = 3000;
        private double _slope;
        private int _conditionIndex;
        private double _approachAdder;      // 0 表示自动
        private int _autobrakeIndex;
        private bool _useReverse;
        private string _flapName = "";
        private string _aircraftName = "";

        // ---- 风:默认由跑道磁航向 + 风向风速自动解算,也可切回手工输入分量 ----
        private int _windModeIndex = 1;
        private double _runwayHeading = 270;
        private double _windDirection = 270;
        private double _windSpeed;
        private double _crosswind;
        private string _windSummary = "";
        private string _windAngleText = "";

        private string _vref = "—", _vapp = "—", _vls = "—", _vtd = "—", _vsr = "—";
        private string _required = "—", _unfactored = "—", _margin = "—", _factor = "—";
        private string _maxWeight = "—";
        private Brush _statusBrush = Brushes.Gray;
        private string _limitText = "";
        private string _warningText = "";

        public LandingViewModel(MainViewModel main, UnitProfile u)
        {
            _main = main;
            _u = u;
            FlapNames = new ObservableCollection<string>();
            Conditions = new ObservableCollection<string>();
            Conditions.Add("干跑道 (Dry)");
            Conditions.Add("湿跑道 (Wet)");
            Conditions.Add("污染跑道 (雪/冰/积水)");
            AutobrakeOptions = new ObservableCollection<string>();
            WindModes = new ObservableCollection<string>();
            WindModes.Add("直接输入分量");
            WindModes.Add("跑道航向 + 风向风速");
            DistanceRows = new ObservableCollection<KV>();
            SpeedRows = new ObservableCollection<KV>();
            VrefRows = new ObservableCollection<Row>();
        }

        public ObservableCollection<string> FlapNames { get; private set; }
        public ObservableCollection<string> Conditions { get; private set; }
        public ObservableCollection<string> WindModes { get; private set; }
        public ObservableCollection<KV> DistanceRows { get; private set; }
        public ObservableCollection<KV> SpeedRows { get; private set; }
        public ObservableCollection<Row> VrefRows { get; private set; }

        public string MassLabel { get { return _u.MassLabel; } }
        public string AltLabel { get { return _u.AltitudeLabel; } }
        public string LenLabel { get { return _u.LengthLabel; } }
        public string SpeedLabel { get { return _u.SpeedLabel; } }
        public string TempLabel { get { return _u.TempLabel; } }
        public string PressLabel { get { return _u.PressureLabel; } }

        public string AircraftName { get { return _aircraftName; } }

        public string FlapName
        {
            get { return _flapName; }
            set { if (Set(ref _flapName, value)) { FlapInfo = DescribeFlap(); if (!_loading) { Recalc(); } } }
        }

        private string _flapInfo = "";
        public string FlapInfo { get { return _flapInfo; } private set { Set(ref _flapInfo, value); } }

        public double WeightKg
        {
            get { return _weightKg; }
            set { if (Set(ref _weightKg, value) && !_loading) { Recalc(); } }
        }
        /// <summary>
        /// 重心位置 (%MAC)。全机队统一输入,影响 1g 失速速度
        /// (前重心 → 平尾下压力增大 → V 速升高),见 CgEffect。
        /// </summary>
        public double CgPercentMac
        {
            get { return _cgPercentMac; }
            set { if (Set(ref _cgPercentMac, value) && !_loading) { Raise("CgHint"); Recalc(); } }
        }

        /// <summary>
        /// 重心输入下方的提示:直接说明当前重心让 V 速变了多少,
        /// 并点明平尾力臂是工程估计值 —— 不让人误以为这是手册数据。
        /// </summary>
        public string CgHint
        {
            get
            {
                if (_ac == null) { return ""; }
                if (!CgEffect.HasModel(_ac)) { return "该机型缺少重心几何数据,未做重心修正。"; }
                double f = CgEffect.StallSpeedFactor(_ac, _cgPercentMac);
                string d = (f >= 1.0 ? "+" : "") + ((f - 1.0) * 100.0).ToString("F1",
                    System.Globalization.CultureInfo.InvariantCulture) + "%";
                return "基准 " + _ac.RefCgPercentMac.ToString("F0",
                    System.Globalization.CultureInfo.InvariantCulture)
                    + " %MAC;当前重心使各 V 速 " + d
                    + "。前重心 → 平尾下压力增大 → V 速升高。"
                    + "平尾力臂 l_h 为工程估计值(官方公开文件未给出),非手册数据。";
            }
        }        public double ElevM
        {
            get { return _elevM; }
            set { if (Set(ref _elevM, value) && !_loading) { Recalc(); } }
        }
        public double QnhHpa
        {
            get { return _qnhHpa; }
            set { if (Set(ref _qnhHpa, value) && !_loading) { Recalc(); } }
        }
        public double OatC
        {
            get { return _oatC; }
            set { if (Set(ref _oatC, value) && !_loading) { Recalc(); } }
        }
        public double Headwind
        {
            get { return _headwind; }
            set { if (Set(ref _headwind, value) && !_loading) { Recalc(); } }
        }
        public double Tailwind
        {
            get { return _tailwind; }
            set { if (Set(ref _tailwind, value) && !_loading) { Recalc(); } }
        }
        public double Gust
        {
            get { return _gust; }
            set { if (Set(ref _gust, value) && !_loading) { Recalc(); } }
        }
        public double Runway
        {
            get { return _runway; }
            set { if (Set(ref _runway, value) && !_loading) { Recalc(); } }
        }
        public double Slope
        {
            get { return _slope; }
            set { if (Set(ref _slope, value) && !_loading) { Recalc(); } }
        }
        public int ConditionIndex
        {
            get { return _conditionIndex; }
            set { if (Set(ref _conditionIndex, value) && !_loading) { Recalc(); } }
        }
        public double ApproachAdder
        {
            get { return _approachAdder; }
            set { if (Set(ref _approachAdder, value) && !_loading) { Recalc(); } }
        }
        public ObservableCollection<string> AutobrakeOptions { get; private set; }

        /// <summary>
        /// 着陆自动刹车档位序号。第 0 档是"不使用自动刹车"(人工最大刹车),
        /// 即审定着陆距离的基准工况,也是默认值。
        /// </summary>
        public int AutobrakeIndex
        {
            get { return _autobrakeIndex; }
            set
            {
                if (Set(ref _autobrakeIndex, value) && !_loading) { Recalc(); }
            }
        }

        /// <summary>当前档位的说明文字</summary>
        public string AutobrakeHint
        {
            get
            {
                if (_ac == null) { return ""; }
                AutobrakeSetting s = _ac.AutobrakeAt(_autobrakeIndex);
                if (!s.IsAuto) { return "人工最大刹车,直接到防滑极限(审定着陆距离基准)"; }
                return "以整机减速度 " + MathUtil.F1(s.DecelMps2) + " m/s² 为目标控制刹车压力,受防滑限制";
            }
        }
        public bool UseReverse
        {
            get { return _useReverse; }
            set { if (Set(ref _useReverse, value) && !_loading) { Recalc(); } }
        }

        // ================================================================ 风输入
        /// <summary>0 = 直接输入分量,1 = 跑道航向 + 风向风速</summary>
        public int WindModeIndex
        {
            get { return _windModeIndex; }
            set
            {
                if (Set(ref _windModeIndex, value))
                {
                    Raise("IsAutoWind");
                    Raise("ComponentsReadOnly");
                    if (_windModeIndex == 1) { UpdateWind(); }
                    RaiseAll();
                }
            }
        }

        public bool IsAutoWind { get { return _windModeIndex == 1; } }
        public bool ComponentsReadOnly { get { return _windModeIndex == 1; } }

        /// <summary>跑道磁航向 (度)。</summary>
        public double RunwayHeading
        {
            get { return _runwayHeading; }
            set { if (Set(ref _runwayHeading, value)) { UpdateWind(); } }
        }

        /// <summary>风向 (度,磁方位,表示风来自的方位)。</summary>
        public double WindDirection
        {
            get { return _windDirection; }
            set { if (Set(ref _windDirection, value)) { UpdateWind(); } }
        }

        /// <summary>风速(单位为当前速度单位)。</summary>
        public double WindSpeed
        {
            get { return _windSpeed; }
            set { if (Set(ref _windSpeed, value)) { UpdateWind(); } }
        }

        public string WindSummary { get { return _windSummary; } }
        public string WindAngleText { get { return _windAngleText; } }

        public bool HasCrosswind { get { return _windModeIndex == 1 && Math.Abs(_crosswind) > 0.05; } }

        public string CrosswindText
        {
            get
            {
                if (_windModeIndex != 1) { return "—"; }
                double x = Math.Abs(_crosswind);
                string side = x < 0.05 ? "无" : (_crosswind > 0 ? "右" : "左");
                return MathUtil.F1(x) + " " + SpeedLabel + " (" + side + "侧)";
            }
        }

        private void UpdateWind()
        {
            if (_windModeIndex != 1) { return; }
            _loading = true;
            try
            {
                WindComponents w = WindTriangle.Solve(_runwayHeading, _windDirection, _windSpeed);
                _headwind = w.Headwind > 0 ? w.Headwind : 0.0;
                _tailwind = w.Headwind < 0 ? -w.Headwind : 0.0;
                _crosswind = w.Crosswind;
                _windAngleText = "风向与跑道夹角 " + MathUtil.F1(Math.Abs(w.AngleOffDeg)) + "°"
                               + (Math.Abs(w.AngleOffDeg) < 0.05 ? "(正对跑道)" : "");
                string label = w.Headwind < 0 ? "尾风" : "顶风";
                _windSummary = label + " " + MathUtil.F1(w.HeadwindMagnitude) + " " + SpeedLabel
                             + "   侧风 " + MathUtil.F1(w.CrosswindMagnitude) + " " + SpeedLabel
                             + " (" + w.SideLabel + "侧)";
            }
            finally { _loading = false; }
            Raise("Headwind");
            Raise("Tailwind");
            Raise("WindSummary");
            Raise("WindAngleText");
            Raise("CrosswindText");
            Raise("HasCrosswind");
            Recalc();
        }

        public string VrefText { get { return _vref; } }
        public string VappText { get { return _vapp; } }
        public string VlsText { get { return _vls; } }
        public string VtdText { get { return _vtd; } }
        public string VsrText { get { return _vsr; } }
        public string RequiredText { get { return _required; } }
        public string UnfactoredText { get { return _unfactored; } }
        public string MarginText { get { return _margin; } }
        public string FactorText { get { return _factor; } }
        public string MaxWeightText { get { return _maxWeight; } }
        public string LimitText { get { return _limitText; } }
        public Brush StatusBrush { get { return _statusBrush; } }
        public string WarningText { get { return _warningText; } }
        public bool HasWarning { get { return !string.IsNullOrEmpty(_warningText); } }

        public void SetAircraft(Aircraft ac)
        {
            _ac = ac;
            _loading = true;
            try
            {
                FlapNames.Clear();
                AutobrakeOptions.Clear();
                _autobrakeIndex = 0;
                if (ac != null)
                {
                    for (int i = 0; i < ac.LandingFlaps.Count; i++) { FlapNames.Add(ac.LandingFlaps[i].Name); }
                    ac.EnsureAutobrakeDefaults();
                    for (int i = 0; i < ac.LandingAutobrakes.Count; i++)
                    {
                        AutobrakeOptions.Add(ac.LandingAutobrakes[i].ToString());
                    }
                    FlapConfig def = ac.DefaultLandingFlap;
                    _flapName = def != null ? def.Name : (FlapNames.Count > 0 ? FlapNames[0] : "");
                    _weightKg = _u.Mass(ac.MlwKg * 0.85);
                    _elevM = 0;
                    _qnhHpa = _u.Pressure(101325.0);
                    // 默认值必须经单位方案换算,否则英制下 15 会被当成 15 °F
                    _oatC = _u.Temp(15.0);
                    _runway = _u.Length(3000.0);
                    _aircraftName = ac.Name + "   " + ac.Category;
                }
                else { _flapName = ""; _aircraftName = ""; }
                FlapInfo = DescribeFlap();
            }
            finally { _loading = false; }
            RaiseAll();
            if (_windModeIndex == 1) { UpdateWind(); } else { Recalc(); }
        }

        public void ConvertUnits(UnitProfile from, UnitProfile to)
        {
            _loading = true;
            try
            {
                _weightKg = to.Mass(from.MassToSi(_weightKg));
                _elevM = to.Altitude(from.AltitudeToSi(_elevM));
                _qnhHpa = to.Pressure(from.PressureToSi(_qnhHpa));
                _oatC = to.Temp(from.TempToSi(_oatC));
                _headwind = to.SpeedDisp(from.SpeedToSi(_headwind));
                _tailwind = to.SpeedDisp(from.SpeedToSi(_tailwind));
                _gust = to.SpeedDisp(from.SpeedToSi(_gust));
                _runway = to.Length(from.LengthToSi(_runway));
                _windSpeed = to.SpeedDisp(from.SpeedToSi(_windSpeed));
                _crosswind = to.SpeedDisp(from.SpeedToSi(_crosswind));
                _u = to;
            }
            finally { _loading = false; }
            RaiseAll();
            if (_windModeIndex == 1) { UpdateWind(); } else { Recalc(); }
        }

        private string DescribeFlap()
        {
            if (_ac == null) { return ""; }
            FlapConfig f = _ac.FindLandingFlap(_flapName);
            if (f == null) { return ""; }
            return "CLmax " + MathUtil.F2(f.ClMax) + "   CD0 " + MathUtil.F3(f.Cd0)
                 + "   VFE " + MathUtil.F0(f.VfeKt) + " kt";
        }

        public void Recalc()
        {
            if (_ac == null) { return; }
            FlapConfig flap = _ac.FindLandingFlap(_flapName);
            if (flap == null) { flap = _ac.DefaultLandingFlap; }
            if (flap == null) { return; }

            LandingInput inp = new LandingInput();
            inp.Ac = _ac;
            inp.Flap = flap;
            inp.WeightKg = _u.MassToSi(_weightKg);
                inp.CgPercentMac = _cgPercentMac;
            inp.ElevationM = _u.AltitudeToSi(_elevM);
            // 内核的 QNH 以 hPa 为单位,而单位方案给出的是 Pa,必须显式折算
            inp.QnhHpa = _u.PressureToSi(_qnhHpa) * Const.PaToHpa;
            inp.OatC = _u.TempToSi(_oatC);
            inp.HeadwindKt = _u.ToKt(_headwind);
            inp.TailwindKt = _u.ToKt(_tailwind);
            inp.GustKt = _u.ToKt(_gust);
            inp.CrosswindKt = _u.ToKt(_crosswind);
            inp.RunwayLengthM = _u.LengthToSi(_runway);
            inp.SlopePercent = _slope;
            inp.Condition = (RunwayCondition)_conditionIndex;
            inp.ApproachSpeedAdder = _approachAdder > 0 ? _u.ToKt(_approachAdder) : -1.0;
            inp.AutobrakeIndex = _autobrakeIndex;
            inp.UseReverse = _useReverse;

            LandingResult r;
            try
            {
                r = LandingCalculator.Compute(inp);
            }
            catch (Exception ex)
            {
                _limitText = "计算失败: " + ex.Message;
                _statusBrush = Brushes.OrangeRed;
                RaiseAll();
                return;
            }

            _vref = Fmt(r.VrefKt);
            _vapp = Fmt(r.VappKt);
            _vls = Fmt(r.VlsKt);
            _vtd = Fmt(r.VtdKt);
            _vsr = Fmt(r.VsrKt);
            _required = FmtLen(r.RequiredM);
            _unfactored = FmtLen(r.UnfactoredM);
            _margin = FmtLen(r.MarginM);
            _factor = MathUtil.F2(r.Factor);
            _maxWeight = double.IsNaN(r.MaxLandingWeightKg) ? "—" : MathUtil.F0(_u.Mass(r.MaxLandingWeightKg));
            _limitText = r.LimitingFactor;
            _statusBrush = r.Feasible ? new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80))
                                      : new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < r.Warnings.Count; i++)
            {
                if (sb.Length > 0) { sb.AppendLine(); }
                sb.Append("· " + r.Warnings[i]);
            }
            _warningText = sb.ToString();

            SpeedRows.Clear();
            Add(SpeedRows, "基准失速速度 VSR", Fmt(r.VsrKt), flap.Name + " 构型");
            Add(SpeedRows, "基准着陆速度 VREF", Fmt(r.VrefKt), "1.23 x VSR");
            Add(SpeedRows, "最低可选速度 VLS", Fmt(r.VlsKt), "1.13 x VSR");
            Add(SpeedRows, "进近速度 VAPP", Fmt(r.VappKt), "VREF + " + Fmt(r.ApproachAdderKt));
            Add(SpeedRows, "接地速度", Fmt(r.VtdKt), "约 " + MathUtil.F2(_ac.TouchdownOverVref) + " x VREF");
            Add(SpeedRows, "该构型 VFE", MathUtil.F0(flap.VfeKt), "最大襟翼速度");

            DistanceRows.Clear();
            Add(DistanceRows, "空中段", FmtLen(r.AirDistM),
                "下滑 " + FmtLen(r.GlideDistM) + " + 拉平 " + FmtLen(r.FlareDistM));
            Add(DistanceRows, "刹车建立段", FmtLen(r.TransitionM), MathUtil.F1(_ac.BrakeTransitionTimeS) + " s 过渡");
            Add(DistanceRows, "刹车减速段", FmtLen(r.BrakeDistM), "摩擦系数 " + MathUtil.F2(r.BrakeMu));
            Add(DistanceRows, "自动刹车档位",
                string.IsNullOrEmpty(r.AutobrakeName) ? "—" : r.AutobrakeName,
                r.AutobrakeTargetMps2 > 1e-9
                    ? "目标减速率 " + MathUtil.F1(r.AutobrakeTargetMps2) + " m/s²"
                      + (r.AntiSkidLimited ? " · 受防滑限制未达到" : " · 已达到")
                    : "人工最大刹车,直接到防滑极限");
            Add(DistanceRows, "刹车吸收能量",
                MathUtil.F1(r.BrakeEnergyJ / 1e6) + " MJ",
                r.BrakeEnergyPct > 0
                    ? "占上限 " + MathUtil.F1(r.BrakeEnergyPct) + " %"
                      + (r.BrakeEnergyExceeded ? " · 超过刹车能量上限" : "")
                    : "");
            Add(DistanceRows, "地面段合计", FmtLen(r.GroundRollM), "");
            Add(DistanceRows, "实际着陆距离", FmtLen(r.UnfactoredM), "未放大");
            Add(DistanceRows, "干跑道基准距离", FmtLen(r.DryUnfactoredM), "审定基准");
            Add(DistanceRows, "审定要求距离", FmtLen(r.RequiredM), "系数 " + MathUtil.F2(r.Factor));
            Add(DistanceRows, "可用着陆距离 LDA", FmtLen(r.LdaAvailM), "");
            Add(DistanceRows, "裕度", FmtLen(r.MarginM), r.MarginM >= 0 ? "满足" : "不足");
            Add(DistanceRows, "平均减速率", MathUtil.F2(r.DecelMps2) + " m/s²",
                BrakeSplitHint(r));
            Add(DistanceRows, "跑道限制最大着陆重量",
                double.IsNaN(r.MaxLandingWeightKg) ? "—" : MathUtil.F0(_u.Mass(r.MaxLandingWeightKg)) + " " + MassLabel,
                r.WeightLimitedByRunway ? "低于 MLW,受跑道限制" : "等于 MLW");

            // 各构型 VREF 表
            VrefRows.Clear();
            AtmoState atmo = r.Atmo;
            List<VrefEntry> table = LandingCalculator.VrefTable(_ac, _u.MassToSi(_weightKg), atmo);
            for (int i = 0; i < table.Count; i++)
            {
                VrefEntry e = table[i];
                string mark = (e.ConfigName == flap.Name) ? "  ◀ 当前" : "";
                VrefRows.Add(new Row(e.ConfigName + mark, Fmt(e.VsrKt), Fmt(e.VrefKt), Fmt(e.VlsKt),
                                     MathUtil.F0(e.VfeKt)));
            }

            RaiseAll();
            _main.SetStatus("降落性能已更新 · " + _ac.Ident + " · " + flap.Name);
        }

        /// <summary>
        /// 平均减速率的构成说明。刹车贡献可能为 0(例如低自动刹车档位下
        /// 阻力与反推已足以达到目标减速率),此时也要给出解释而不是留空。
        /// </summary>
        private static string BrakeSplitHint(LandingResult r)
        {
            if (r.BrakeDecelMps2 > 0.05)
            {
                return "其中刹车提供 " + MathUtil.F2(r.BrakeDecelMps2) + " m/s²"
                       + (r.AutobrakeTargetMps2 > 1e-9 ? "(目标 " + MathUtil.F1(r.AutobrakeTargetMps2) + " m/s²)" : "");
            }
            if (r.AutobrakeTargetMps2 > 1e-9)
            {
                return "阻力与反推已足以达到目标减速率,刹车基本无需介入";
            }
            return "";
        }

        private static void Add(ObservableCollection<KV> list, string k, string v, string hint)
        {
            list.Add(new KV(k, v, hint));
        }

        private string Fmt(double kt) { return MathUtil.F0(_u.FromKt(kt)); }
        private string FmtLen(double m) { return MathUtil.F0(_u.Length(m)); }

        public string BuildReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==================================================================");
            sb.AppendLine("  FlightPerf 降落性能计算报告");
            sb.AppendLine("  生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("==================================================================");
            sb.AppendLine();
            sb.AppendLine("机型        : " + (_ac != null ? _ac.Name : "-"));
            sb.AppendLine("着陆构型    : " + _flapName);
            sb.AppendLine("着陆重量    : " + MathUtil.F0(_weightKg) + " " + MassLabel);
            sb.AppendLine("机场标高    : " + MathUtil.F0(_elevM) + " " + AltLabel);
            sb.AppendLine("QNH / 温度  : " + MathUtil.F1(_qnhHpa) + " " + PressLabel + " / " + MathUtil.F1(_oatC) + " " + TempLabel);
            sb.AppendLine("风          : 顶风 " + MathUtil.F0(_headwind) + " / 尾风 " + MathUtil.F0(_tailwind)
                          + " / 阵风 " + MathUtil.F0(_gust) + " " + SpeedLabel);
            sb.AppendLine("可用着陆距离: " + MathUtil.F0(_runway) + " " + LenLabel + "   坡度 " + MathUtil.F2(_slope) + " %");
            sb.AppendLine("道面        : " + Conditions[_conditionIndex]);
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  速度 (" + SpeedLabel + ")");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < SpeedRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-22} {1,10}   {2}", SpeedRows[i].K, SpeedRows[i].V, SpeedRows[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  距离 (" + LenLabel + ")");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < DistanceRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-22} {1,10}   {2}", DistanceRows[i].K, DistanceRows[i].V, DistanceRows[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  各构型 VREF 对照 (" + SpeedLabel + ")");
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine(string.Format("  {0,-16} {1,10} {2,10} {3,10} {4,10}", "构型", "VSR", "VREF", "VLS", "VFE"));
            for (int i = 0; i < VrefRows.Count; i++)
            {
                Row w = VrefRows[i];
                sb.AppendLine(string.Format("  {0,-16} {1,10} {2,10} {3,10} {4,10}", w.A, w.B, w.C, w.D, w.E));
            }
            sb.AppendLine();
            sb.AppendLine("限制因素: " + _limitText);
            if (!string.IsNullOrEmpty(_warningText))
            {
                sb.AppendLine();
                sb.AppendLine("提示:");
                sb.AppendLine(_warningText);
            }
            sb.AppendLine();
            sb.AppendLine("本结果由工程近似模型 + 公开数据标定得出,用于飞行模拟,不得作为真实飞行运行依据。");
            return sb.ToString();
        }
    }
}
