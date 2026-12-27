using System;
using System.Collections.Generic;

namespace FlightPerf.Core
{
    /// <summary>襟翼构型类别。</summary>
    public enum FlapKind
    {
        Takeoff = 0,
        Landing = 1
    }

    /// <summary>
    /// 单个襟翼/缝翼构型的气动数据。
    /// 起飞与降落构型的含义不同:起飞构型决定 V1/VR/V2 与起飞距离,
    /// 降落构型决定 VREF 与着陆距离。
    /// </summary>
    public sealed class FlapConfig
    {
        /// <summary>构型名称,如 "CONF 1+F" / "FLAPS 5"</summary>
        public string Name = "";
        public FlapKind Kind = FlapKind.Takeoff;
        /// <summary>该构型最大升力系数(决定失速速度)</summary>
        public double ClMax = 2.0;
        /// <summary>该构型零升阻力系数(起飞构型已含起落架与襟翼阻力)</summary>
        public double Cd0 = 0.05;
        /// <summary>地面滑跑阶段(未抬前轮)的升力系数</summary>
        public double ClGround = 0.25;
        /// <summary>奥斯瓦尔德效率因子</summary>
        public double OswaldE = 0.78;
        /// <summary>该构型最大使用速度 (kt)</summary>
        public double VfeKt = 250.0;
        /// <summary>是否为该机型的默认构型</summary>
        public bool IsDefault;
        /// <summary>备注</summary>
        public string Note = "";

        public FlapConfig() { }

        public FlapConfig(string name, FlapKind kind, double clMax, double cd0, double clGround, double oswaldE, double vfeKt)
        {
            Name = name;
            Kind = kind;
            ClMax = clMax;
            Cd0 = cd0;
            ClGround = clGround;
            OswaldE = oswaldE;
            VfeKt = vfeKt;
        }
    }

    /// <summary>
    /// 机型性能数据库的一条记录。
    /// 数据来源为公开资料(厂家公开手册、适航审定数据、公开性能图表)的工程近似,
    /// 用于飞行模拟,不作为真实运行依据。
    /// </summary>
    public sealed class Aircraft
    {
        // ---------------------------------------------------------- 标识
        public string Ident = "";           // A320-214
        public string Name = "";            // Airbus A320-214
        public string Manufacturer = "";
        public string IcaoType = "";        // A320
        public string Category = "";        // 窄体干线 / 宽体干线
        public string EngineModel = "";
        public int EngineCount = 2;
        public string DataSource = "";
        public string Notes = "";

        /// <summary>
        /// 机型族,如 "Airbus A320"。同族的不同子型号只在发动机(及少量重量)上不同。
        /// 界面据此把"选机型"和"选发动机"分成两级。
        /// </summary>
        public string Family = "";

        /// <summary>界面显示用名称。WPF 数据绑定只能绑定属性,不能绑定字段。</summary>
        public string DisplayName { get { return Name; } }

        /// <summary>
        /// 发动机下拉框的显示文本。带发行编号,便于同族内区分不同发动机推力等级。
        /// </summary>
        public string EngineDisplay
        {
            get
            {
                if (string.IsNullOrEmpty(EngineModel)) { return Ident; }
                if (string.IsNullOrEmpty(Ident)) { return EngineModel; }
                return EngineModel + "   (" + Ident + ")";
            }
        }

        /// <summary>机型族名称。未显式给出时退回 Name,再退回 Ident。</summary>
        public string FamilyName
        {
            get
            {
                if (!string.IsNullOrEmpty(Family)) { return Family; }
                if (!string.IsNullOrEmpty(Name)) { return Name; }
                return Ident;
            }
        }

        // ---------------------------------------------------------- 重量 (kg)
        public double OewKg;
        public double MtowKg;
        public double MlwKg;
        public double MzfwKg;
        public double MaxFuelKg;
        /// <summary>燃油密度 kg/L</summary>
        public double FuelDensityKgPerL = 0.785;

        /// <summary>最大结构业载 = MZFW - OEW</summary>
        public double MaxPayloadKg { get { return MzfwKg - OewKg; } }
        /// <summary>最大可用燃油重量(受 MTOW 与 MZFW 共同限制,不含业载)</summary>
        public double MaxFuelAtMtowKg { get { return MtowKg - OewKg; } }

        // ---------------------------------------------------------- 几何与气动
        public double WingAreaM2 = 122.6;
        public double WingSpanM = 34.1;

        // ---------------------------------------------------------- 重心几何
        /// <summary>
        /// 平均气动弦长 (m)。用于把"重心 %MAC"换算成实际位移。
        /// A320 系列取自 EASA TCDS 第 16 节(4.1935 m);其余机型见 dataSource 说明。
        /// </summary>
        public double MacM;

        /// <summary>
        /// 平尾力臂 l_h (m):**机翼气动中心到平尾气动中心**的距离。
        ///
        /// 重心对失速速度的影响只取决于这一个几何量:
        ///   配平 ⇒ ΔVs/Vs = −0.5 · Δx_cg / l_h
        /// 所以本字段是重心模型的唯一几何输入。
        ///
        /// **注意:该值在公开的官方文件(TCDS / ACAP)里查不到** ——
        /// TCDS 把重心包线推给了 AFM,ACAP 只有顶升用的重心位置与地面间隙图。
        /// 因此这里按 0.50 × 机身长度 估算(干线客机该比例约 0.45~0.55),
        /// 属工程估计,拿到真实力臂后直接改这一处即可。
        /// </summary>
        public double TailArmM;

        /// <summary>
        /// 基准重心位置 (%MAC):即"仅按重量与构型算出的 VSR"所对应的重心。
        /// 重心相对该位置前移 → 失速速度升高,后移 → 降低。
        /// </summary>
        public double RefCgPercentMac;

        /// <summary>
        /// 压缩性阻力上升系数:马赫数超过巡航马赫后,零升阻力按
        ///     Cd0(M) = Cd0 × [1 + f·((M − Mcruise)/(Mmo − Mcruise))²]
        /// 增大,在 Mmo 处增加 f 倍。没有这一项,阻力与马赫数无关,
        /// 经济速度会永远退化到速度上限(成本指数就失去意义)。
        /// 取 f = 0.35 时 Mmo 处型阻上升 35 %,量级与运输类飞机的阻力发散相符。
        /// </summary>
        public double MachDragRiseFactor = 0.35;
        /// <summary>光洁构型零升阻力系数</summary>
        public double Cd0Clean = 0.0205;
        public double OswaldEClean = 0.80;
        /// <summary>光洁构型最大升力系数(用于光洁失速速度)</summary>
        public double ClMaxClean = 1.50;
        /// <summary>巡航抖振限制升力系数(决定可用巡航高度)</summary>
        public double ClMaxCruise = 0.72;

        /// <summary>展弦比 AR = b^2 / S</summary>
        public double AspectRatio { get { return WingSpanM * WingSpanM / WingAreaM2; } }

        /// <summary>给定构型的诱导阻力因子 K = 1 / (pi * AR * e)</summary>
        public double InducedK(FlapConfig f)
        {
            double e = f != null ? f.OswaldE : OswaldEClean;
            return 1.0 / (Math.PI * AspectRatio * e);
        }

        // ---------------------------------------------------------- 构型
        public List<FlapConfig> TakeoffFlaps = new List<FlapConfig>();
        public List<FlapConfig> LandingFlaps = new List<FlapConfig>();

        // ---------------------------------------------------------- 使用限制
        public double VmoKt = 350.0;
        public double Mmo = 0.82;
        /// <summary>地面最小操纵速度 (kt, 海平面 ISA)</summary>
        public double VmcgKt = 105.0;
        /// <summary>空中最小操纵速度 (kt)</summary>
        public double VmcaKt = 110.0;
        /// <summary>刹车最大吸收能量 (J),用于计算 VMBE</summary>
        public double MaxBrakeEnergyJ = 2.5e8;
        public double MaxAltFt = 39800.0;
        /// <summary>最大验证侧风 (kt)。公开资料典型值,可按营运人规定修改。</summary>
        public double MaxDemonstratedCrosswindKt = 35.0;

        // ---------------------------------------------------------- 发动机
        /// <summary>单发海平面静止标准天气推力 (N)</summary>
        public double ThrustPerEngineN = 117900.0;
        /// <summary>推力随马赫数衰减斜率: lapse = 1 - slope * M</summary>
        public double ThrustLapseSlope = 0.55;
        /// <summary>发动机平坦额定温度 (摄氏度),超过该温度推力按斜率下降</summary>
        public double FlatRatingTempC = 30.0;
        /// <summary>超过平坦额定温度后每升高 1 K 的推力损失比例</summary>
        public double HotDayThrustSlope = 0.010;
        /// <summary>防冰开启的推力损失比例</summary>
        public double AntiIceThrustPenaltyPct = 0.010;
        /// <summary>双发引气开启的推力损失比例(每台)</summary>
        public double BleedThrustPenaltyPct = 0.030;
        /// <summary>APU 引气用于发动机起动的推力损失比例</summary>
        public double ApuBleedThrustPenaltyPct = 0.010;

        // ---- 灵活推力(FLEX / 假定温度法) ----
        /// <summary>最小起飞推力占额定推力的比例,限制灵活温度上限</summary>
        public double MinTakeoffThrustFraction = 0.75;
        /// <summary>机型允许的最大灵活温度 (摄氏度)</summary>
        public double MaxFlexTempC = 65.0;

        // ---- 自动刹车 ----
        /// <summary>
        /// 着陆自动刹车档位表。**第 0 项固定为不使用自动刹车**(人工最大刹车 = 防滞极限),
        /// 这是审定着陆距离的基准工况,也是默认值。
        /// </summary>
        public List<AutobrakeSetting> LandingAutobrakes = new List<AutobrakeSetting>();
        /// <summary>中止起飞自动刹车的显示名称</summary>
        public string RtoAutobrakeName = "RTO 自动刹车 (MAX)";

        /// <summary>
        /// 人工最大刹车相对 RTO 自动刹车多出的操纵反应时间 (s)。
        /// RTO 在推力手柄收回时即自动施加最大刹车;人工刹车则要等飞行员踩下踏板。
        /// </summary>
        public double ManualBrakeReactionS = 1.0;
        // ---- 反推低速收回 ----
        /// <summary>反推全额有效的速度下限 (kt)</summary>
        public double ReverseFullKt = 80.0;
        /// <summary>反推完全收回的速度 (kt)</summary>
        public double ReverseZeroKt = 40.0;
        /// <summary>
        /// 保证自动刹车档位表可用:为空则填默认档,并确保**第 0 项是不使用自动刹车**
        /// (人工最大刹车),因为那是审定着陆距离的基准工况与程序默认值。
        /// </summary>
        public void EnsureAutobrakeDefaults()
        {
            if (LandingAutobrakes.Count == 0)
            {
                LandingAutobrakes.Add(new AutobrakeSetting("OFF", 0.0));
                LandingAutobrakes.Add(new AutobrakeSetting("1", 1.3));
                LandingAutobrakes.Add(new AutobrakeSetting("2", 1.8));
                LandingAutobrakes.Add(new AutobrakeSetting("3", 2.5));
                LandingAutobrakes.Add(new AutobrakeSetting("MAX", 3.0));
                return;
            }
            if (LandingAutobrakes[0].DecelMps2 > 1e-9)
            {
                LandingAutobrakes.Insert(0, new AutobrakeSetting("OFF", 0.0));
            }
        }

        /// <summary>按序号取着陆自动刹车档位,越界时回落到第 0 档。</summary>
        public AutobrakeSetting AutobrakeAt(int index)
        {
            EnsureAutobrakeDefaults();
            if (index < 0 || index >= LandingAutobrakes.Count) { return LandingAutobrakes[0]; }
            return LandingAutobrakes[index];
        }

        // ---------------------------------------------------------- 起飞建模
        public double RotationTimeS = 3.0;
        /// <summary>抬前轮后到离地的速度比 VLOF / VR</summary>
        public double VlofOverVr = 1.05;
        /// <summary>地面滑跑距离校准系数</summary>
        public double GroundRollFactor = 1.0;
        /// <summary>空中段距离校准系数</summary>
        public double AirDistanceFactor = 1.0;
        /// <summary>加速停止距离中飞行员识别+刹车建立时间 (s)</summary>
        public double SpoolDownTimeS = 2.0;
        /// <summary>干跑道刹车摩擦系数</summary>
        public double BrakeMuDry = 0.40;
        /// <summary>湿跑道刹车摩擦系数</summary>
        public double BrakeMuWet = 0.25;
        /// <summary>污染跑道刹车摩擦系数(雪/冰/积水)</summary>
        public double BrakeMuContaminated = 0.12;
        /// <summary>V1 下限相对 VMCG 的裕度 (kt)</summary>
        public double V1MarginOverVmcgKt = 1.0;

        // ---------------------------------------------------------- 降落建模
        /// <summary>VREF / VSR(基准失速速度)比值:喷气机 1.23,螺旋桨 1.30</summary>
        public double VrefOverVsr = 1.23;
        /// <summary>着陆空中段校准系数</summary>
        public double LandingAirFactor = 1.0;
        /// <summary>着陆地面段校准系数</summary>
        public double LandingGroundFactor = 1.0;
        /// <summary>接地速度 / VREF</summary>
        public double TouchdownOverVref = 0.99;
        /// <summary>接地到刹车完全建立的时间 (s)</summary>
        public double BrakeTransitionTimeS = 2.0;
        /// <summary>着陆时扰流板使升力损失的比例(0-1)</summary>
        public double SpoilerLiftDump = 0.85;

        // ---------------------------------------------------------- 巡航与燃油
        public double CruiseMach = 0.78;
        public double InitialCruiseAltFt = 35000.0;
        /// <summary>巡航零升阻力相对光洁构型的放大系数(含配平、抖振裕度等)</summary>
        public double CruiseCd0Factor = 1.10;
        /// <summary>巡航耗油率 TSFC (kg / (N * h))</summary>
        public double CruiseSfc = 0.0605;
        public double ClimbIasKt = 290.0;
        public double ClimbMach = 0.78;
        /// <summary>最大爬升推力相对起飞推力的比例(仅在需要推力口径时使用)</summary>
        public double ClimbThrustFactor = 0.85;
        /// <summary>爬升段耗油率放大系数</summary>
        public double ClimbSfcFactor = 1.06;
        // ---- 爬升率模型:ROC(h,W) = ROC0 * (Wref/W) * (1 - h/Hceil)^exp ----
        /// <summary>参考重量下的海平面爬升率 (ft/min)</summary>
        public double ClimbRocSeaLevelFpm = 2600.0;
        /// <summary>爬升率参考重量 (kg)。为 0 时取 0.85 * MTOW。</summary>
        public double ClimbRocRefWeightKg;
        /// <summary>绝对升限 (ft)</summary>
        public double ClimbCeilingFt = 43000.0;
        /// <summary>爬升率随高度衰减的指数</summary>
        public double ClimbRocExponent = 0.75;
        /// <summary>等待速度 (kt IAS)</summary>
        public double HoldIasKt = 220.0;
        public double DescentIasKt = 290.0;
        public double DescentMach = 0.78;
        /// <summary>下降段平均下降率 (ft/min)</summary>
        public double DescentRateFpm = 2200.0;
        /// <summary>下降段耗油率 (kg/h)</summary>
        public double DescentFuelFlowKgPerH = 1200.0;
        /// <summary>等待耗油率参考值 (kg/h)。为 0 或负时按气动模型自动计算。</summary>
        public double HoldFuelFlowKgPerH;
        public double HoldAltFt = 1500.0;
        /// <summary>地面滑行耗油率 (kg/h, 全部发动机)</summary>
        public double TaxiFuelFlowKgPerH = 700.0;
        /// <summary>APU 耗油率 (kg/h)</summary>
        public double ApuFuelFlowKgPerH = 110.0;
        /// <summary>进近着陆段燃油 (kg)</summary>
        public double ApproachFuelKg = 180.0;
        /// <summary>起飞段燃油 (kg),含起飞与初始爬升</summary>
        public double TakeoffFuelKg = 120.0;

        // ---------------------------------------------------------- 派生
        /// <summary>V2 相对 VSR 的审定最小系数(依发动机数量)。</summary>
        public double RegulatoryV2OverVsr
        {
            get
            {
                if (EngineCount <= 2) { return 1.13; }
                if (EngineCount == 3) { return 1.08; }
                return 1.10;
            }
        }

        /// <summary>默认起飞构型(未标记时取第一个)。</summary>
        public FlapConfig DefaultTakeoffFlap
        {
            get
            {
                for (int i = 0; i < TakeoffFlaps.Count; i++)
                {
                    if (TakeoffFlaps[i].IsDefault) { return TakeoffFlaps[i]; }
                }
                return TakeoffFlaps.Count > 0 ? TakeoffFlaps[0] : null;
            }
        }

        /// <summary>默认着陆构型(未标记时取最后一个,通常为全襟翼)。</summary>
        public FlapConfig DefaultLandingFlap
        {
            get
            {
                for (int i = 0; i < LandingFlaps.Count; i++)
                {
                    if (LandingFlaps[i].IsDefault) { return LandingFlaps[i]; }
                }
                return LandingFlaps.Count > 0 ? LandingFlaps[LandingFlaps.Count - 1] : null;
            }
        }

        public FlapConfig FindTakeoffFlap(string name)        {
            for (int i = 0; i < TakeoffFlaps.Count; i++)
            {
                if (string.Equals(TakeoffFlaps[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return TakeoffFlaps[i];
                }
            }
            return null;
        }

        public FlapConfig FindLandingFlap(string name)
        {
            for (int i = 0; i < LandingFlaps.Count; i++)
            {
                if (string.Equals(LandingFlaps[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return LandingFlaps[i];
                }
            }
            return null;
        }

        /// <summary>
        /// 简短的标识文本。WPF 在下拉框的 SelectedItem 早于 ItemsSource 绑定时会退回用
        /// ToString() 显示,因此这里也保持成适合下拉框阅读的形式(不带重量等冗长内容)。
        /// </summary>
        public override string ToString()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}  |  {1}", Ident, EngineModel);
        }
    }
}
