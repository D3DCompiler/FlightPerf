using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Media;
using FlightPerf.Core;

namespace FlightPerf.App.ViewModels
{
    /// <summary>起飞性能视图模型。输入量以显示单位保存,计算前换算为 SI。</summary>
    public sealed class TakeoffViewModel : ViewModelBase
    {
        private readonly MainViewModel _main;
        private UnitProfile _u;
        private Aircraft _ac;
        private bool _loading;

        // ---- 输入(显示单位) ----
        private double _weightKg;
        private double _cgPercentMac = 25;
        private double _elevM;
        private double _qnhHpa = 1013;
        private double _oatC = 15;
        private double _headwind;
        private double _tailwind;
        private double _runway = 3000;    // TORA
        private double _toda = 3000;      // 可用起飞距离,默认等于 TORA
        private double _asda = 3000;      // 可用加速停止距离,默认等于 TORA
        private double _slope;
        private double _deratePct;
        private double _obstacle = 35;
        private bool _bleed = true;
        private bool _antiIce;
        private bool _apuBleed;
        private bool _includeReverse;
        private int _conditionIndex;
        private string _flapName = "";
        private string _aircraftName = "";
        private bool _advancedOpen;

        // ---- 风:默认由跑道磁航向 + 风向风速自动解算,也可切回手工输入分量 ----
        private int _windModeIndex = 1;
        private double _runwayHeading = 270;
        private double _windDirection = 270;
        private double _windSpeed;
        private double _crosswind;
        private string _windSummary = "";
        private string _windAngleText = "";

        // ---- 起飞推力模式:TOGA 全推力 / FLEX 指定灵活温度 / 自动灵活温度 ----
        private int _thrustModeIndex;
        private int _stopBrakeIndex;          // 0 = RTO 自动刹车,1 = 人工最大,2 = 减额
        private double _stopBrakeDecel = 2.0; // m/s²,仅减额刹车使用
        private double _flexTempC = 50;

        // ---- 结果 ----
        private string _v1 = "—", _vr = "—", _v2 = "—";
        private Brush _statusBrush = Brushes.Gray;
        private string _limitText = "";
        private string _warningText = "";
        private string _fieldWeight = "—";
        private string _thrustText = "";

        public TakeoffViewModel(MainViewModel main, UnitProfile u)
        {
            _main = main;
            _u = u;
            FlapNames = new ObservableCollection<string>();
            SpeedRows = new ObservableCollection<KV>();
            DistanceRows = new ObservableCollection<KV>();
            ClimbRows = new ObservableCollection<KV>();
            Conditions = new ObservableCollection<string>();
            Conditions.Add("干跑道 (Dry)");
            Conditions.Add("湿跑道 (Wet)");
            Conditions.Add("污染跑道 (雪/冰/积水)");
            WindModes = new ObservableCollection<string>();
            WindModes.Add("直接输入分量");
            WindModes.Add("跑道航向 + 风向风速");
            ThrustModes = new ObservableCollection<string>();
            ThrustModes.Add("全推力 TOGA");
            ThrustModes.Add("灵活推力 FLEX(指定温度)");
            ThrustModes.Add("自动灵活温度");
            StopBrakeModes = new ObservableCollection<string>();
            StopBrakeModes.Add("RTO 自动刹车(MAX)");
            StopBrakeModes.Add("人工最大刹车");
            StopBrakeModes.Add("减额刹车");
            ThrustRows = new ObservableCollection<KV>();
        }

        public ObservableCollection<string> FlapNames { get; private set; }
        public ObservableCollection<string> Conditions { get; private set; }
        public ObservableCollection<string> WindModes { get; private set; }
        public ObservableCollection<KV> SpeedRows { get; private set; }
        public ObservableCollection<KV> DistanceRows { get; private set; }
        public ObservableCollection<KV> ClimbRows { get; private set; }
        public ObservableCollection<KV> ThrustRows { get; private set; }
        public ObservableCollection<string> ThrustModes { get; private set; }
        public ObservableCollection<string> StopBrakeModes { get; private set; }

        // ================================================================ 中止起飞刹车
        /// <summary>0 = RTO 自动刹车(审定基准),1 = 人工最大刹车,2 = 减额刹车</summary>
        public int StopBrakeIndex
        {
            get { return _stopBrakeIndex; }
            set
            {
                if (Set(ref _stopBrakeIndex, value))
                {
                    Raise("IsReducedStopBrake");
                    if (!_loading) { Recalc(); }
                }
            }
        }

        /// <summary>只有减额刹车才需要填目标减速率</summary>
        public bool IsReducedStopBrake { get { return _stopBrakeIndex == 2; } }

        /// <summary>减额刹车目标减速率 (m/s²)</summary>
        public double StopBrakeDecel
        {
            get { return _stopBrakeDecel; }
            set { if (Set(ref _stopBrakeDecel, value) && !_loading) { Recalc(); } }
        }

        public string StopBrakeHint
        {
            get
            {
                if (_stopBrakeIndex == 0) { return "推力手柄收回即施加最大刹车,系统反应最快;审定加速停止距离的基准工况"; }
                if (_stopBrakeIndex == 1) { return "同样到达防滑极限,但比自动刹车多约 1 s 的操纵反应时间"; }
                return "按指定减速率刹车(非审定工况,用于对比研究)";
            }
        }

        // ================================================================ 单位标签
        public string MassLabel { get { return _u.MassLabel; } }
        public string AltLabel { get { return _u.AltitudeLabel; } }
        public string LenLabel { get { return _u.LengthLabel; } }
        public string SpeedLabel { get { return _u.SpeedLabel; } }
        public string TempLabel { get { return _u.TempLabel; } }
        public string PressLabel { get { return _u.PressureLabel; } }
        public string FuelLabel { get { return _u.FuelLabel; } }

        public string AircraftName
        {
            get { return _aircraftName; }
        }

        public string FlapName
        {
            get { return _flapName; }
            set
            {
                if (Set(ref _flapName, value))
                {
                    FlapInfo = DescribeFlap();
                    if (!_loading) { Recalc(); }
                }
            }
        }

        private string _flapInfo = "";
        public string FlapInfo
        {
            get { return _flapInfo; }
            private set { Set(ref _flapInfo, value); }
        }

        public bool AdvancedOpen
        {
            get { return _advancedOpen; }
            set { Set(ref _advancedOpen, value); }
        }

        // ================================================================ 输入属性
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
        }
        public double ElevM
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

        public double Runway
        {
            get { return _runway; }
            set
            {
                double old = _runway;
                if (!Set(ref _runway, value)) { return; }
                // 绝大多数跑道 TODA = ASDA = TORA。
                // 若这两个值此前跟着 TORA(未被单独修改过),就让它继续跟随,
                // 用户改了跑道长度不必再去改另外两格。
                if (!_loading && Math.Abs(_toda - old) < 0.5) { _toda = value; Raise("Toda"); }
                if (!_loading && Math.Abs(_asda - old) < 0.5) { _asda = value; Raise("Asda"); }
                if (!_loading) { Raise("ClearwayText"); Raise("StopwayText"); Recalc(); }
            }
        }

        /// <summary>可用起飞距离 TODA(航图公布值)。净空道 = TODA − TORA。</summary>
        public double Toda
        {
            get { return _toda; }
            set
            {
                if (Set(ref _toda, value))
                {
                    Raise("ClearwayText");
                    if (!_loading) { Recalc(); }
                }
            }
        }

        /// <summary>可用加速停止距离 ASDA(航图公布值)。停止道 = ASDA − TORA。</summary>
        public double Asda
        {
            get { return _asda; }
            set
            {
                if (Set(ref _asda, value))
                {
                    Raise("StopwayText");
                    if (!_loading) { Recalc(); }
                }
            }
        }

        /// <summary>由 TODA − TORA 推出的净空道长度(只读显示)</summary>
        public string ClearwayText
        {
            get { return FmtLen(Math.Max(0.0, _toda - _runway)); }
        }

        /// <summary>由 ASDA − TORA 推出的停止道长度(只读显示)</summary>
        public string StopwayText
        {
            get { return FmtLen(Math.Max(0.0, _asda - _runway)); }
        }

        /// <summary>TODA 或 ASDA 小于 TORA 时给出提示</summary>
        public bool HasRunwayDistanceWarning
        {
            get { return _toda < _runway - 0.5 || _asda < _runway - 0.5; }
        }

        public double Slope
        {
            get { return _slope; }
            set { if (Set(ref _slope, value) && !_loading) { Recalc(); } }
        }

        public double DeratePct
        {
            get { return _deratePct; }
            set { if (Set(ref _deratePct, value) && !_loading) { Recalc(); } }
        }

        public double Obstacle
        {
            get { return _obstacle; }
            set { if (Set(ref _obstacle, value) && !_loading) { Recalc(); } }
        }

        public bool BleedOn
        {
            get { return _bleed; }
            set { if (Set(ref _bleed, value) && !_loading) { Recalc(); } }
        }

        public bool AntiIceOn
        {
            get { return _antiIce; }
            set { if (Set(ref _antiIce, value) && !_loading) { Recalc(); } }
        }

        public bool ApuBleed
        {
            get { return _apuBleed; }
            set { if (Set(ref _apuBleed, value) && !_loading) { Recalc(); } }
        }

        public bool IncludeReverse
        {
            get { return _includeReverse; }
            set { if (Set(ref _includeReverse, value) && !_loading) { Recalc(); } }
        }

        public int ConditionIndex
        {
            get { return _conditionIndex; }
            set { if (Set(ref _conditionIndex, value) && !_loading) { Recalc(); } }
        }

        // ================================================================ 推力模式
        /// <summary>0 = 全推力 TOGA,1 = FLEX 指定温度,2 = 自动灵活温度</summary>
        public int ThrustModeIndex
        {
            get { return _thrustModeIndex; }
            set
            {
                if (Set(ref _thrustModeIndex, value))
                {
                    Raise("IsFlexMode");
                    Raise("IsFlexTempEditable");
                    if (!_loading) { Recalc(); }
                }
            }
        }

        /// <summary>是否使用灵活推力(FLEX 或自动)</summary>
        public bool IsFlexMode { get { return _thrustModeIndex != 0; } }

        /// <summary>只有"指定温度"模式才允许手工填温度;自动模式由程序求解</summary>
        public bool IsFlexTempEditable { get { return _thrustModeIndex == 1; } }

        /// <summary>灵活温度(显示单位)</summary>
        public double FlexTempC
        {
            get { return _flexTempC; }
            set { if (Set(ref _flexTempC, value) && !_loading) { Recalc(); } }
        }

        public string FlexTempLabel { get { return _u.TempLabel; } }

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

        /// <summary>自动模式下分量由系统给出,禁止手工修改。</summary>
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

        /// <summary>自动模式下由跑道航向与风向风速解算顶风 / 尾风 / 侧风分量。</summary>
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
                _windSummary = "顶风 " + MathUtil.F1(w.HeadwindMagnitude) + " " + SpeedLabel
                             + "   侧风 " + MathUtil.F1(w.CrosswindMagnitude) + " " + SpeedLabel
                             + " (" + w.SideLabel + "侧)";
                if (w.IsTailwind)
                {
                    _windSummary = "尾风 " + MathUtil.F1(w.HeadwindMagnitude) + " " + SpeedLabel
                                 + "   侧风 " + MathUtil.F1(w.CrosswindMagnitude) + " " + SpeedLabel
                                 + " (" + w.SideLabel + "侧)";
                }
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

        // ================================================================ 结果属性
        public string V1Text { get { return _v1; } }
        public string VrText { get { return _vr; } }
        public string V2Text { get { return _v2; } }
        public string LimitText { get { return _limitText; } }
        public Brush StatusBrush { get { return _statusBrush; } }
        public string WarningText { get { return _warningText; } }
        public bool HasWarning { get { return !string.IsNullOrEmpty(_warningText); } }
        public string FieldWeightText { get { return _fieldWeight; } }
        public string ThrustText { get { return _thrustText; } }

        public string ThrustLabel { get { return _u.Metric ? "kN" : "lbf"; } }

        private double ThrustDisp(double newton)
        {
            return _u.Metric ? newton / 1000.0 : newton * 0.2248089431;
        }

        // ================================================================ 机型 / 单位
        public void SetAircraft(Aircraft ac)
        {
            _ac = ac;
            _loading = true;
            try
            {
                FlapNames.Clear();
                if (ac != null)
                {
                    for (int i = 0; i < ac.TakeoffFlaps.Count; i++) { FlapNames.Add(ac.TakeoffFlaps[i].Name); }
                    FlapConfig def = ac.DefaultTakeoffFlap;
                    _flapName = def != null ? def.Name : (FlapNames.Count > 0 ? FlapNames[0] : "");
                    _weightKg = _u.Mass(ac.MtowKg * 0.88);
                    _elevM = 0;
                    _qnhHpa = _u.Pressure(101325.0);
                    // 默认值必须经单位方案换算,否则英制下 15 会被当成 15 °F
                    _oatC = _u.Temp(15.0);
                    _runway = _u.Length(3000.0);
                    _toda =                     _runway;
                    _asda = _runway;
                    _obstacle = _u.Length(Const.ToM(35.0));   // 标准 35 ft 障碍物
                    _aircraftName = ac.Name + "   " + ac.Category;
                }
                else
                {
                    _flapName = "";
                    _aircraftName = "";
                }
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
                _runway = to.Length(from.LengthToSi(_runway));
                _toda = to.Length(from.LengthToSi(_toda));
                _asda = to.Length(from.LengthToSi(_asda));
                _obstacle = to.Length(from.LengthToSi(_obstacle));
                _windSpeed = to.SpeedDisp(from.SpeedToSi(_windSpeed));
                _crosswind = to.SpeedDisp(from.SpeedToSi(_crosswind));
                _flexTempC = to.Temp(from.TempToSi(_flexTempC));
                _u = to;
            }
            finally { _loading = false; }
            RaiseAll();
            if (_windModeIndex == 1) { UpdateWind(); } else { Recalc(); }
        }

        private string DescribeFlap()
        {
            if (_ac == null) { return ""; }
            FlapConfig f = _ac.FindTakeoffFlap(_flapName);
            if (f == null) { return ""; }
            return "CLmax " + MathUtil.F2(f.ClMax) + "   CD0 " + MathUtil.F3(f.Cd0)
                 + "   VFE " + MathUtil.F0(f.VfeKt) + " kt";
        }

        // ================================================================ 计算
        public void Recalc()
        {
            if (_ac == null) { return; }
            FlapConfig flap = _ac.FindTakeoffFlap(_flapName);
            if (flap == null) { flap = _ac.DefaultTakeoffFlap; }
            if (flap == null) { return; }

            TakeoffInput inp = new TakeoffInput();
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
            inp.CrosswindKt = _u.ToKt(_crosswind);
            inp.RunwayLengthM = _u.LengthToSi(_runway);
            // 内核以净空道/停止道表达;界面按航图公布的 TORA/TODA/ASDA 输入,这里做差得出
            inp.ClearwayM = Math.Max(0.0, _u.LengthToSi(_toda) - inp.RunwayLengthM);
            inp.StopwayM = Math.Max(0.0, _u.LengthToSi(_asda) - inp.RunwayLengthM);
            inp.SlopePercent = _slope;
            inp.Condition = (RunwayCondition)_conditionIndex;
            inp.DerateFraction = _deratePct / 100.0;
            inp.BleedOn = _bleed;
            inp.AntiIceOn = _antiIce;
            inp.ApuBleed = _apuBleed;
            inp.ObstacleHeightFt = _u.LengthToSi(_obstacle) * Const.MToFt;
            inp.IncludeReverseInStop = _includeReverse;
            inp.ThrustMode = (ThrustMode)_thrustModeIndex;
            inp.FlexTempC = _u.TempToSi(_flexTempC);
            inp.StopBrake = (StopBrakeMode)_stopBrakeIndex;
            inp.StopBrakeDecelMps2 = _stopBrakeDecel;

            TakeoffResult r;
            try
            {
                r = TakeoffCalculator.Compute(inp);
            }
            catch (Exception ex)
            {
                _limitText = "计算失败: " + ex.Message;
                _statusBrush = Brushes.OrangeRed;
                RaiseAll();
                return;
            }

            _v1 = Fmt(r.V1Kt);
            _vr = Fmt(r.VrKt);
            _v2 = Fmt(r.V2Kt);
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

            _fieldWeight = FmtMass(r.FieldLengthLimitedWeightKg);
            _thrustText = "单发 " + MathUtil.F1(ThrustDisp(r.ThrustPerEngineN)) + " " + ThrustLabel
                        + "   总推力 " + MathUtil.F1(ThrustDisp(r.ThrustTotalN)) + " " + ThrustLabel
                        + "   起飞推重比 " + MathUtil.F3(r.ThrustToWeight);

            SpeedRows.Clear();
            AddKV(SpeedRows, "1g 失速速度 VSR", Fmt(r.Vs1gKt), "起飞构型");
            AddKV(SpeedRows, "地面最小操纵速度 VMCG", Fmt(r.VmcgKt), "密度修正后");
            AddKV(SpeedRows, "空中最小操纵速度 VMCA", Fmt(r.VmcaKt), "机型限值");
            AddKV(SpeedRows, "最大刹车能量速度 VMBE", Fmt(r.VmbeKt), "刹车能量限制");
            AddKV(SpeedRows, "离地速度 VLOF", Fmt(r.VlofKt), "抬前轮结束");
            AddKV(SpeedRows, "V1 下限 / 上限", Fmt(r.V1MinKt) + " / " + Fmt(r.V1MaxKt), "受 VMCG 与 VR/VMBE 约束");
            AddKV(SpeedRows, "V2 审定下限", Fmt(r.V2MinKt), "1.13 VSR 与 1.10 VMCA 取大");

            DistanceRows.Clear();
            AddKV(DistanceRows, "全发地面滑跑", FmtLen(r.GroundRollAeoM), "松刹车至抬前轮");
            AddKV(DistanceRows, "抬前轮段", FmtLen(r.RotationM), "约 " + MathUtil.F1(_ac.RotationTimeS) + " s");
            AddKV(DistanceRows, "空中段", FmtLen(r.AirM), "离地至障碍物高度");
            AddKV(DistanceRows, "全发起飞距离", FmtLen(r.TodAeoM), "至 " + MathUtil.F0(_obstacle) + " " + LenLabel);
            AddKV(DistanceRows, "单发继续起飞距离", FmtLen(r.TodOeiM), "自 V1 决断");
            AddKV(DistanceRows, "加速停止距离 ASD", FmtLen(r.AsdM), r.AsdInfeasible ? "不可行" : "自 V1 全停");
            AddKV(DistanceRows, "中止起飞刹车",
                  string.IsNullOrEmpty(r.StopBrakeName) ? "—" : r.StopBrakeName,
                  r.BrakeDecelMps2 > 0.05 ? "刹车提供平均减速 " + MathUtil.F2(r.BrakeDecelMps2) + " m/s²" : "阻力与反推已提供主要减速,刹车介入很少");
            AddKV(DistanceRows, "刹车吸收能量",
                  MathUtil.F1(r.BrakeEnergyJ / 1e6) + " MJ",
                  r.BrakeEnergyPct > 0
                      ? "占上限 " + MathUtil.F1(r.BrakeEnergyPct) + " %"
                        + (r.BrakeEnergyExceeded ? " · 超过刹车能量上限,需检查刹车温度" : "")
                      : "");
            AddKV(DistanceRows, "可用起飞距离 TODA", FmtLen(r.TodaAvailM), "TORA + 净空道");
            AddKV(DistanceRows, "可用加速停止距离 ASDA", FmtLen(r.AsdaAvailM), "TORA + 停止道");
            AddKV(DistanceRows, "起飞距离裕度", FmtLen(r.TodMarginM), r.TodMarginM >= 0 ? "满足" : "不足");
            AddKV(DistanceRows, "停止距离裕度", r.AsdInfeasible ? "不可行" : FmtLen(r.AsdMarginM),
                  r.AsdInfeasible ? "该条件下无法停住" : (r.AsdMarginM >= 0 ? "满足" : "不足"));

            ClimbRows.Clear();
            AddKV(ClimbRows, "第一段爬升梯度", MathUtil.F2(r.Grad1stSegPct) + " %", "单发 · 起落架放下 · 要求 ≥ 0");
            AddKV(ClimbRows, "第二段爬升梯度", MathUtil.F2(r.Grad2ndSegPct) + " %",
                  "单发 · 起落架收起 · 审定要求 ≥ " + MathUtil.F2(r.Grad2ndSegRequiredPct) + " %");
            AddKV(ClimbRows, "场地与爬升限制最大起飞重量", FmtMass(r.FieldLengthLimitedWeightKg),
                  r.WeightLimitedByField ? "低于 MTOW,受跑道长度或第二段爬升梯度限制(按全推力计)" : "等于 MTOW,均不受限制");
            AddKV(ClimbRows, "密度高度", MathUtil.F0(_u.Altitude(r.Atmo.DensityAltitudeM)) + " " + AltLabel,
                  "ISA 偏差 " + (r.Atmo.IsaDevC >= 0 ? "+" : "") + MathUtil.F1(r.Atmo.IsaDevC) + " °C");

            // ---- 推力与灵活温度 ----
            string modeName = r.Mode == ThrustMode.Toga ? "全推力 TOGA"
                            : (r.Mode == ThrustMode.Flex ? "灵活推力 FLEX" : "自动灵活温度");
            ThrustRows.Clear();
            AddKV(ThrustRows, "推力模式", modeName,
                  r.Mode == ThrustMode.Toga ? "按外界温度取额定推力" : "假定温度法(降低发动机额定温度)");
            AddKV(ThrustRows, "外界温度 / 假定温度",
                  MathUtil.F1(_u.Temp(r.OatC)) + " / " + MathUtil.F1(_u.Temp(r.AssumedTempC)) + " " + FlexTempLabel,
                  r.Mode == ThrustMode.Toga ? "两者相同" : "假定温度高于外界温度才有推力削减");
            AddKV(ThrustRows, "单发可用推力", MathUtil.F1(ThrustDisp(r.ThrustPerEngineN)) + " " + ThrustLabel,
                  "全推力时 " + MathUtil.F1(ThrustDisp(r.ThrustPerEngineTogaN)) + " " + ThrustLabel);
            AddKV(ThrustRows, "推力削减", MathUtil.F1(r.ThrustReductionPct) + " %",
                  r.Mode == ThrustMode.Toga ? "无削减" : "相对全推力");
            AddKV(ThrustRows, "可用灵活温度上限",
                  MathUtil.F1(_u.Temp(r.MaxAllowableFlexTempC)) + " " + FlexTempLabel,
                  "受最小推力 " + MathUtil.F0(_ac.MinTakeoffThrustFraction * 100) + " % 与机型上限约束");
            if (r.Mode != ThrustMode.Toga)
            {
                AddKV(ThrustRows, "灵活温度限制因素",
                      string.IsNullOrEmpty(r.FlexLimit) ? "—" : r.FlexLimit,
                      r.FlexLimited ? "未能取到温度上限,受该限制约束" : "已取到温度上限");
            }

            RaiseAll();
            _main.SetStatus("起飞性能已更新 · " + _ac.Ident + " · " + flap.Name);
        }

        private static void AddKV(ObservableCollection<KV> list, string k, string v, string hint)
        {
            list.Add(new KV(k, v, hint));
        }

        private string Fmt(double kt)
        {
            return MathUtil.F0(_u.FromKt(kt));
        }

        private string FmtLen(double m)
        {
            return MathUtil.F0(_u.Length(m));
        }

        private string FmtMass(double kg)
        {
            if (double.IsNaN(kg)) { return "—"; }
            return MathUtil.F0(_u.Mass(kg));
        }

        // ================================================================ 报告
        public string BuildReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==================================================================");
            sb.AppendLine("  FlightPerf 起飞性能计算报告");
            sb.AppendLine("  生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("==================================================================");
            sb.AppendLine();
            sb.AppendLine("机型          : " + (_ac != null ? _ac.Name : "-"));
            sb.AppendLine("起飞构型      : " + _flapName);
            sb.AppendLine("重心位置      : " + MathUtil.F0(_cgPercentMac) + " %MAC");
            sb.AppendLine("起飞重量      : " + MathUtil.F0(_weightKg) + " " + MassLabel);
            sb.AppendLine("机场标高      : " + MathUtil.F0(_elevM) + " " + AltLabel);
            sb.AppendLine("QNH           : " + MathUtil.F1(_qnhHpa) + " " + PressLabel);
            sb.AppendLine("外界温度      : " + MathUtil.F1(_oatC) + " " + TempLabel);
            sb.AppendLine("风            : 顶风 " + MathUtil.F0(_headwind) + " / 尾风 " + MathUtil.F0(_tailwind) + " " + SpeedLabel);
            sb.AppendLine("跑道 TORA     : " + MathUtil.F0(_runway) + " " + LenLabel
                          + "   TODA " + MathUtil.F0(_toda) + "   ASDA " + MathUtil.F0(_asda));
            sb.AppendLine("净空道 / 停止道: " + ClearwayText + " / " + StopwayText + " " + LenLabel + "(由 TODA/ASDA 与 TORA 之差得出)");
            sb.AppendLine("坡度 / 道面   : " + MathUtil.F2(_slope) + " %   " + Conditions[_conditionIndex]);
            sb.AppendLine("减推力        : " + MathUtil.F1(_deratePct) + " %   引气 " + (_bleed ? "开" : "关")
                          + "   防冰 " + (_antiIce ? "开" : "关"));
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine(string.Format("  {0,-14} {1,-8} {2,10} {3,10} {4,10}", "速度", "V1", "VR", "V2", "单位"));
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine(string.Format("  {0,-14} {1,10} {2,10} {3,10} {4,10}", "数值", _v1, _vr, _v2, SpeedLabel));
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  速度明细");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < SpeedRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-26} {1,12}   {2}", SpeedRows[i].K, SpeedRows[i].V, SpeedRows[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  距离明细 (" + LenLabel + ")");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < DistanceRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-26} {1,12}   {2}", DistanceRows[i].K, DistanceRows[i].V, DistanceRows[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  推力与灵活温度");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < ThrustRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-26} {1,14}   {2}", ThrustRows[i].K, ThrustRows[i].V, ThrustRows[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  爬升与限制");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < ClimbRows.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-26} {1,12}   {2}", ClimbRows[i].K, ClimbRows[i].V, ClimbRows[i].Hint));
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
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("本结果由工程近似模型 + 公开数据标定得出,用于飞行模拟,");
            sb.AppendLine("不得作为真实飞行运行依据。");
            return sb.ToString();
        }
    }
}
