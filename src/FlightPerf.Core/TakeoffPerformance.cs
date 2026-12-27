using System;
using System.Collections.Generic;

namespace FlightPerf.Core
{
    /// <summary>起飞推力模式。</summary>
    public enum ThrustMode
    {
        /// <summary>全推力起飞(TOGA)。</summary>
        Toga = 0,
        /// <summary>灵活推力(FLEX),由用户指定假定温度。</summary>
        Flex = 1,
        /// <summary>自动灵活温度:在各项限制内求解可用的最高假定温度。</summary>
        AutoFlex = 2
    }

    /// <summary>起飞性能计算输入。</summary>
    public sealed class TakeoffInput
    {
        public Aircraft Ac;
        public FlapConfig Flap;              // 为空时取该机型第一个起飞构型
        public double WeightKg;

        /// <summary>
        /// 重心位置 (%MAC)。0 或负值表示使用该机型的基准重心(即不做重心修正)。
        /// 影响见 CgEffect:重心前移使各 V 速升高。
        /// </summary>
        public double CgPercentMac;

        // 机场与气象
        public double ElevationM;
        public double QnhHpa = 1013.25;
        public double OatC = 15.0;
        public double HeadwindKt;
        public double TailwindKt;
        /// <summary>侧风分量 (kt),右侧风为正。仅用于超限校验,不参与距离计算。</summary>
        public double CrosswindKt;

        // 跑道
        public double RunwayLengthM = 3000.0;   // TORA
        public double ClearwayM;
        public double StopwayM;
        public double SlopePercent;
        public RunwayCondition Condition = RunwayCondition.Dry;

        // 运行
        public double DerateFraction;           // 0..0.25
        public bool BleedOn = true;
        public bool AntiIceOn;
        public bool ApuBleed;
        public double ObstacleHeightFt = 35.0;
        public bool IncludeReverseInStop;
        public double ReverseThrustFraction = 0.40;

        // ---- 灵活推力 ----
        /// <summary>推力模式:TOGA 全推力 / FLEX 指定灵活温度 / AutoFlex 自动求解</summary>
        public ThrustMode ThrustMode = ThrustMode.Toga;
        /// <summary>FLEX 模式下的假定温度 (摄氏度)。实际使用的温度不会低于外界温度。</summary>
        public double FlexTempC;
        /// <summary>允许的最高灵活温度覆盖值。小于等于 0 表示使用机型上限。</summary>
        public double MaxFlexTempOverrideC = -1.0;

        // ---- 中止起飞刹车 ----
        /// <summary>中止起飞的刹车方式。默认 RTO 自动刹车(审定基准)。</summary>
        public StopBrakeMode StopBrake = StopBrakeMode.RtoAutobrake;
        /// <summary>减额刹车模式下的目标减速率 (m/s²)。仅在 StopBrake = Reduced 时生效。</summary>
        public double StopBrakeDecelMps2 = 2.0;

        // 解算质量控制(内部与标定工具使用)
        /// <summary>平衡 V1 搜索迭代次数</summary>
        public int V1SearchIterations = 60;
        /// <summary>是否求解场地限重。标定或批量计算时可关闭以提高速度。</summary>
        public bool SolveFieldLengthWeight = true;

        /// <summary>净顶风分量 (kt),正值为顶风。</summary>
        public double NetWindKt { get { return HeadwindKt - TailwindKt; } }

        public TakeoffInput Clone()
        {
            return (TakeoffInput)MemberwiseClone();
        }
    }

    /// <summary>起飞性能计算结果。距离单位为米,速度单位为节。</summary>
    public sealed class TakeoffResult
    {
        public AtmoState Atmo;

        // ---- 速度 ----
        public double Vs1gKt;          // 1g 失速速度
        public double VmcgKt;
        public double VmcaKt;
        public double VmbeKt;
        public double V1Kt;
        public double VrKt;
        public double V2Kt;
        public double VlofKt;
        public double V1MinKt;
        public double V1MaxKt;
        public double V2MinKt;

        // ---- 距离 ----
        public double GroundRollAeoM;
        public double RotationM;
        public double AirM;
        public double TodAeoM;         // 全发起飞距离(至障碍物高度)
        public double GroundRollOeiM;  // 含单发段的地面滑跑
        public double TodOeiM;         // 单发失效继续起飞距离
        public double AsdM;            // 加速停止距离
        public bool AsdInfeasible;

        // ---- 场地 ----
        public double ToraAvailM;
        public double TodaAvailM;
        public double AsdaAvailM;
        public double TodRequiredM;
        public double AsdRequiredM;
        public double TodMarginM;
        public double AsdMarginM;
        public double FieldLengthLimitedWeightKg;
        public bool WeightLimitedByField;

        // ---- 爬升 ----
        public double Grad1stSegPct;
        public double Grad2ndSegPct;
        public double Grad2ndSegRequiredPct;
        public bool ClimbLimited;

        // ---- 其它 ----
        public double ThrustPerEngineN;
        public double ThrustTotalN;
        public double ThrustToWeight;
        public double StallMarginV2Pct;
        public string LimitingFactor = "";
        public bool Feasible = true;
        public List<string> Warnings = new List<string>();

        // ---- 灵活推力 ----
        /// <summary>实际采用的推力模式</summary>
        public ThrustMode Mode;
        /// <summary>实际使用的假定温度 (摄氏度)。TOGA 时等于外界温度。</summary>
        public double AssumedTempC;
        /// <summary>外界温度 (摄氏度)</summary>
        public double OatC;
        /// <summary>相对全推力的可用推力削减百分比</summary>
        public double ThrustReductionPct;
        /// <summary>全推力时的单发可用推力 (N),用于对比</summary>
        public double ThrustPerEngineTogaN;
        /// <summary>当前条件下允许的最高灵活温度 (摄氏度)</summary>
        public double MaxAllowableFlexTempC;
        /// <summary>自动求解是否受某项限制而未能取到温度上限</summary>
        public bool FlexLimited;
        /// <summary>灵活温度的限制因素</summary>
        public string FlexLimit = "";

        // ---- 中止起飞刹车 ----
        /// <summary>中止起飞所用刹车方式名称</summary>
        public string StopBrakeName = "";
        /// <summary>刹车减速段实际提供的平均减速度 (m/s²)</summary>
        public double BrakeDecelMps2;
        /// <summary>中止起飞过程中刹车吸收的能量 (J)</summary>
        public double BrakeEnergyJ;
        /// <summary>刹车能量占该机型刹车能量上限的百分比</summary>
        public double BrakeEnergyPct;
        /// <summary>刹车能量是否超过上限(需检查刹车温度)</summary>
        public bool BrakeEnergyExceeded;
    }

    /// <summary>
    /// 起飞性能计算。
    /// 采用经典的两段式工程模型:
    ///   1) 地面段:数值积分 dV/dt = [T - D - mu(W - L)]/m - g*sin(slope)
    ///   2) 空中段:能量法闭合解 s = [V2^2 - Vlof^2 + 2gh] / (2g(T-D)/W)
    /// 平衡 V1 通过在场长与停止距离之间求极小极大得到(标准平衡场长法)。
    /// </summary>
    public static class TakeoffCalculator
    {
        internal const double WindmillDragDelta = 0.0045;
        internal const double SpoilerDragDelta = 0.030;
        internal const double RollingMu = 0.02;

        internal sealed class Ctx
        {
            public Aircraft Ac;
            public FlapConfig Flap;
            public AtmoState Atmo;
            public double MassKg;
            public double WeightN;
            public double CgPercentMac;
            public double WindMps;        // 正值为顶风
            public double SlopePercent;
            public double Mu;
            /// <summary>刹车摩擦系数(按道面状态),与滑跑滚动摩擦系数不同</summary>
            public double BrakeMu;
            public double Derate;
            public bool Bleed;
            public bool AntiIce;
            public bool Apu;
            public double K;
            public double ClGround;
            public double Cd0Ground;
            public double ReverseFraction;
            /// <summary>用于发动机平坦额定判定的温度 (摄氏度);等于外界温度即全推力</summary>
            public double RatingTempC;
            /// <summary>中止起飞的刹车方式</summary>
            public StopBrakeMode StopBrake;
            /// <summary>减额刹车目标减速率 (m/s²);0 表示直接到防滞极限</summary>
            public double StopBrakeDecelMps2;
            /// <summary>刹车吸收的能量 (J),由 StoppingDistance 累加</summary>
            public double BrakeEnergyJ;
            /// <summary>最近一次 StoppingDistance 求得的减速段距离 (m)</summary>
            public double LastStopDistM;
        }

        // ================================================================ 主入口
        /// <summary>
        /// 起飞性能计算。若为 AutoFlex 模式,先求解可用的最高假定温度,再按该温度计算。
        /// </summary>
        public static TakeoffResult Compute(TakeoffInput inp)
        {
            if (inp == null) { throw new ArgumentNullException("inp"); }
            double ratingTemp = ResolveRatingTemperature(inp);
            TakeoffResult r = ComputeCore(inp, inp.SolveFieldLengthWeight, ratingTemp);
            // 限制因素必须在 ComputeCore 之外判定:
            // BindingConstraint 需要再算一次,若放在 ComputeCore 内部会与其互相递归。
            if (inp.ThrustMode != ThrustMode.Toga && r.AssumedTempC > inp.OatC + 0.5)
            {
                r.FlexLimited = r.AssumedTempC < r.MaxAllowableFlexTempC - 0.9;
                r.FlexLimit = r.FlexLimited ? BindingConstraint(inp, r.AssumedTempC) : "机型最大灵活温度";
            }
            return r;
        }

        /// <summary>
        /// 决定用于发动机平坦额定判定的温度。
        /// TOGA → 外界温度(即全推力);FLEX → 用户给定温度;AutoFlex → 二分求解。
        /// </summary>
        private static double ResolveRatingTemperature(TakeoffInput inp)
        {
            double oat = inp.OatC;
            if (inp.ThrustMode == ThrustMode.Toga) { return oat; }

            double maxT = Aero.MaxFlexTemperature(inp.Ac);
            if (inp.MaxFlexTempOverrideC > 0) { maxT = Math.Min(maxT, inp.MaxFlexTempOverrideC); }

            if (inp.ThrustMode == ThrustMode.Flex)
            {
                // 假定温度不得低于实际温度,也不得超过机型上限
                return MathUtil.Clamp(inp.FlexTempC, oat, Math.Max(oat, maxT));
            }
            return SolveFlexTemperature(inp, maxT);
        }

        /// <summary>
        /// 求解可用的最高灵活温度。温度越高推力越小、约束越紧,故可行性随温度单调下降,
        /// 用二分法即可。全程不可行则退回外界温度(即全推力)。
        /// </summary>
        private static double SolveFlexTemperature(TakeoffInput inp, double maxT)
        {
            double oat = inp.OatC;
            if (maxT <= oat + 0.5) { return oat; }              // 无可用灵活温度
            if (IsFeasibleAtTemp(inp, maxT)) { return maxT; }   // 上限内均可行
            if (!IsFeasibleAtTemp(inp, oat)) { return oat; }    // 全推力都不行,退回 TOGA

            double lo = oat;
            double hi = maxT;
            for (int i = 0; i < 14; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (IsFeasibleAtTemp(inp, mid)) { lo = mid; } else { hi = mid; }
            }
            return Math.Floor(lo);                              // 保守取整到 1 ℃
        }

        /// <summary>给定假定温度下,是否满足跑道长度、加速停止、爬升梯度与 V1 窗口四项约束。</summary>
        private static bool IsFeasibleAtTemp(TakeoffInput inp, double tempC)
        {
            TakeoffInput probe = inp.Clone();
            probe.SolveFieldLengthWeight = false;
            probe.V1SearchIterations = 16;
            TakeoffResult r = ComputeCore(probe, false, tempC);
            if (double.IsPositiveInfinity(r.TodOeiM) || double.IsPositiveInfinity(r.AsdM)) { return false; }
            if (r.TodOeiM > r.TodaAvailM) { return false; }
            if (r.AsdM > r.AsdaAvailM) { return false; }
            if (r.Grad2ndSegPct + 1e-9 < r.Grad2ndSegRequiredPct) { return false; }
            if (r.V1MinKt > r.V1MaxKt + 1e-9) { return false; }
            return true;
        }

        /// <summary>
        /// 判断限制灵活温度的是哪一项约束。
        /// 做法:在已解出的温度上再加 1 ℃,第一个被违反的约束就是限制因素。
        /// 这比"看哪个比值最接近 1"的启发式精确 —— 二分法落点必然带一点余量,
        /// 用阈值判断会把"跑道限制"误判成"机型上限"。
        /// </summary>
        private static string BindingConstraint(TakeoffInput inp, double tempC)
        {
            TakeoffInput probe = inp.Clone();
            probe.SolveFieldLengthWeight = false;
            probe.V1SearchIterations = 16;
            TakeoffResult r = ComputeCore(probe, false, tempC + 1.0);
            if (double.IsPositiveInfinity(r.TodOeiM) || r.TodOeiM > r.TodaAvailM) { return "起飞距离 TODA"; }
            if (double.IsPositiveInfinity(r.AsdM) || r.AsdM > r.AsdaAvailM) { return "加速停止距离 ASDA"; }
            if (r.Grad2ndSegPct + 1e-9 < r.Grad2ndSegRequiredPct) { return "第二段爬升梯度"; }
            if (r.V1MinKt > r.V1MaxKt + 1e-9) { return "V1 窗口(VMCG / VMBE)"; }
            return "机型最大灵活温度";
        }

        private static TakeoffResult ComputeCore(TakeoffInput inp, bool solveWeight, double ratingTempC)
        {
            if (inp == null) { throw new ArgumentNullException("inp"); }
            if (inp.Ac == null) { throw new ArgumentException("未指定机型"); }
            Aircraft ac = inp.Ac;

            FlapConfig flap = inp.Flap;
            if (flap == null)
            {
                if (ac.TakeoffFlaps.Count == 0) { throw new InvalidOperationException("机型未定义起飞构型"); }
                flap = ac.TakeoffFlaps[0];
            }

            TakeoffResult r = new TakeoffResult();
            r.Atmo = Atmosphere.FromStation(inp.ElevationM, inp.QnhHpa, inp.OatC);
            AtmoState atmo = r.Atmo;

            double mass = inp.WeightKg;
            if (mass <= 0) { throw new ArgumentException("起飞重量必须为正"); }

            Ctx c = BuildContext(inp, flap, ratingTempC);

            // ---------------------------------------------------------- 限制速度
            // V 速度是**指示空速**:1g 失速速度按海平面密度基准计算,
            // 因此 VSR/V2/VR 随高度基本不变 —— 这正是飞行手册上的行为。
            // 需要参与物理计算的场合,再用 Airspeed.CasKtToTasMps 换成真空速。
            r.Vs1gKt = Aero.StallSpeedMps(mass, Atmosphere.Rho0, ac.WingAreaM2, flap.ClMax) * Const.MpsToKt
                       * CgEffect.StallSpeedFactor(ac, c.CgPercentMac);
            r.VmcaKt = ac.VmcaKt;
            r.VmcgKt = ComputeVmcg(ac, atmo, c.Derate, c.Bleed, c.AntiIce, c.Apu, c.RatingTempC);
            r.VmbeKt = ComputeVmbe(ac, mass, atmo, inp.SlopePercent);

            // ---------------------------------------------------------- V2 / VR
            double v2Reg = ac.RegulatoryV2OverVsr * r.Vs1gKt;
            double v2Min = Math.Max(v2Reg, 1.10 * ac.VmcaKt);
            r.V2MinKt = v2Min;

            double requiredGrad = RequiredSecondSegmentGradient(ac.EngineCount);
            r.Grad2ndSegRequiredPct = requiredGrad * 100.0;
            double v2 = v2Min;
            // V2 的上限:该构型 VFE,以及 1.30 VSR。
            // 早期版本用 1.45 VSR,在高原会把 V2 顶到毫无意义的数值,
            // 掩盖"应当减重而不是提速"这一事实。
            double v2Cap = Math.Min(flap.VfeKt, 1.30 * r.Vs1gKt);
            double grad2 = SecondSegmentGradient(c, CasKtToTasMps(c, v2));
            if (grad2 < requiredGrad)
            {
                bool found = false;
                for (double v = v2Min + 1.0; v <= v2Cap; v += 1.0)
                {
                    double g = SecondSegmentGradient(c, CasKtToTasMps(c, v));
                    if (g >= requiredGrad)
                    {
                        v2 = v;
                        grad2 = g;
                        found = true;
                        break;
                    }
                }
                r.ClimbLimited = true;
                if (!found)
                {
                    v2 = v2Cap;
                    grad2 = SecondSegmentGradient(c, CasKtToTasMps(c, v2));
                    r.Warnings.Add("第二段爬升梯度无法满足审定要求:必须减小起飞重量或降低温度/标高。");
                }
            }
            r.V2Kt = v2;
            r.Grad2ndSegPct = grad2 * 100.0;

            double vr = Math.Max(Math.Max(1.05 * ac.VmcaKt, 1.10 * r.Vs1gKt), v2 - 4.0);
            r.VrKt = vr;
            // 离地速度必须落在 [VR, V2) 区间内:抬前轮后仍会继续加速,
            // 但不得高于 V2,否则空中段动能增量为负,能量法失效。
            double vlofKt = Math.Min(vr * ac.VlofOverVr, 0.985 * r.V2Kt);
            if (vlofKt < vr) { vlofKt = vr; }
            r.VlofKt = vlofKt;
            r.Grad1stSegPct = FirstSegmentGradient(c, CasKtToTasMps(c, r.VlofKt)) * 100.0;

            // ---------------------------------------------------------- V1 区间
            double v1Min = r.VmcgKt + ac.V1MarginOverVmcgKt;
            double v1Max = Math.Min(vr, r.VmbeKt);
            if (v1Min > v1Max)
            {
                r.Warnings.Add("V1 下限(VMCG)超过上限(VR / VMBE),该条件下无法确定合法 V1。");
                v1Min = v1Max;
                r.Feasible = false;
            }
            r.V1MinKt = v1Min;
            r.V1MaxKt = v1Max;

            // ---------------------------------------------------------- 平衡 V1
            double v1Bal = v1Min;
            if (v1Max > v1Min + 0.5)
            {
                int iters = inp.V1SearchIterations;
                v1Bal = MathUtil.GoldenMin(delegate(double v1)
                {
                    double asd = AccelerateStopDistance(c, CasKtToTasMps(c, v1));
                    double tod = TakeoffDistanceOei(c, CasKtToTasMps(c, v1), CasKtToTasMps(c, vr),
                                                    CasKtToTasMps(c, v2), Const.ToM(inp.ObstacleHeightFt));
                    double a = double.IsPositiveInfinity(asd) ? 1e9 : asd;
                    double t = double.IsPositiveInfinity(tod) ? 1e9 : tod;
                    return Math.Max(a, t);
                }, v1Min, v1Max, 0.05, iters);
            }
            r.V1Kt = MathUtil.Clamp(v1Bal, v1Min, v1Max);

            // V 速度是指示空速,进入物理计算前统一换算为真空速
            double v1Mps = CasKtToTasMps(c, r.V1Kt);
            double vrMps = CasKtToTasMps(c, r.VrKt);
            double v2Mps = CasKtToTasMps(c, r.V2Kt);
            double vlofMps = CasKtToTasMps(c, r.VlofKt);
            double obstacleM = Const.ToM(inp.ObstacleHeightFt);

            // ---------------------------------------------------------- 距离
            double vStart = Math.Max(0.0, c.WindMps);
            r.GroundRollAeoM = GroundRoll(c, vStart, vrMps, false);
            // 抬前轮段属于地面段,与地面滑跑使用同一校准系数
            r.RotationM = ac.GroundRollFactor * ac.RotationTimeS * Math.Max(0.0, 0.5 * (vrMps + vlofMps) - c.WindMps);
            r.AirM = AirDistance(c, vlofMps, v2Mps, false, obstacleM);
            r.TodAeoM = SafeSum(r.GroundRollAeoM + r.RotationM, r.AirM);

            double grOei = GroundRoll(c, vStart, v1Mps, false) + GroundRoll(c, v1Mps, vrMps, true);
            r.GroundRollOeiM = grOei;
            r.TodOeiM = SafeSum(grOei + r.RotationM, AirDistance(c, vlofMps, v2Mps, true, obstacleM));

            r.AsdM = AccelerateStopDistance(c, v1Mps);
            r.AsdInfeasible = double.IsPositiveInfinity(r.AsdM);
            r.StopBrakeName = inp.StopBrake == StopBrakeMode.RtoAutobrake
                ? ac.RtoAutobrakeName
                : (inp.StopBrake == StopBrakeMode.ManualMax
                    ? "人工最大刹车"
                    : "减额刹车 " + MathUtil.F1(inp.StopBrakeDecelMps2) + " m/s²");
            if (!r.AsdInfeasible)
            {
                r.BrakeEnergyJ = c.BrakeEnergyJ;
                r.BrakeDecelMps2 = c.LastStopDistM > 1.0
                    ? r.BrakeEnergyJ / (inp.WeightKg * c.LastStopDistM) : 0.0;
                if (ac.MaxBrakeEnergyJ > 0)
                {
                    r.BrakeEnergyPct = r.BrakeEnergyJ / ac.MaxBrakeEnergyJ * 100.0;
                    r.BrakeEnergyExceeded = r.BrakeEnergyJ > ac.MaxBrakeEnergyJ;
                }
            }

            // ---------------------------------------------------------- 场地
            r.ToraAvailM = inp.RunwayLengthM;
            r.TodaAvailM = inp.RunwayLengthM + Math.Max(0.0, inp.ClearwayM);
            r.AsdaAvailM = inp.RunwayLengthM + Math.Max(0.0, inp.StopwayM);

            // 距离上限不设固定值,而是相对本条跑道的可用距离:超过可用距离的三倍
            // (并以 6 km 兜底,避免短跑道把正常结果误判)即说明净加速度已接近零、
            // 积分按 v²/2a 发散,此时不给出距离,判为不可行。
            double ceiling = Math.Max(MaxTodOverAvailable * r.TodaAvailM, MinPlausibleTodM);
            r.TodAeoM = PlausibleDistance(r.TodAeoM, ceiling);
            r.TodOeiM = PlausibleDistance(r.TodOeiM, ceiling);
            r.AsdM = PlausibleDistance(r.AsdM, ceiling);
            r.AsdInfeasible = double.IsPositiveInfinity(r.AsdM);

            r.TodRequiredM = r.TodOeiM;
            r.AsdRequiredM = r.AsdM;
            r.TodMarginM = r.TodaAvailM - r.TodOeiM;
            r.AsdMarginM = r.AsdInfeasible ? double.NegativeInfinity : r.AsdaAvailM - r.AsdM;
            r.Feasible = r.Feasible && r.TodMarginM >= 0 && !r.AsdInfeasible && r.AsdMarginM >= 0;

            // ---------------------------------------------------------- 限制因素
            if (!r.Feasible)
            {
                if (r.TodMarginM < 0) { r.LimitingFactor = "起飞距离不足 (TODA)"; }
                else if (r.AsdInfeasible || r.AsdMarginM < 0) { r.LimitingFactor = "加速停止距离不足 (ASDA)"; }
                else { r.LimitingFactor = "V1 窗口不合法"; }
            }
            else if (r.ClimbLimited) { r.LimitingFactor = "第二段爬升梯度"; }
            else { r.LimitingFactor = "场地长度有余量"; }

            // ---------------------------------------------------------- 场地限重
            if (solveWeight)
            {
                r.FieldLengthLimitedWeightKg = SolveFieldLengthWeight(inp, flap);
                r.WeightLimitedByField = r.FieldLengthLimitedWeightKg < ac.MtowKg - 1.0;
            }
            else
            {
                r.FieldLengthLimitedWeightKg = double.NaN;
            }

            // ---------------------------------------------------------- 推力与灵活推力
            r.Mode = inp.ThrustMode;
            r.OatC = inp.OatC;
            r.AssumedTempC = ratingTempC;
            r.MaxAllowableFlexTempC = Aero.MaxFlexTemperature(ac);
            if (inp.MaxFlexTempOverrideC > 0) { r.MaxAllowableFlexTempC = Math.Min(r.MaxAllowableFlexTempC, inp.MaxFlexTempOverrideC); }

            r.ThrustPerEngineN = Aero.ThrustPerEngine(ac, atmo, v2Mps, c.Derate, c.Bleed, c.AntiIce, c.Apu, ratingTempC);
            r.ThrustTotalN = r.ThrustPerEngineN * ac.EngineCount;
            r.ThrustPerEngineTogaN = Aero.ThrustPerEngine(ac, atmo, v2Mps, c.Derate, c.Bleed, c.AntiIce, c.Apu);
            r.ThrustToWeight = r.ThrustTotalN / c.WeightN;
            r.ThrustReductionPct = r.ThrustPerEngineTogaN > 1.0
                ? (1.0 - r.ThrustPerEngineN / r.ThrustPerEngineTogaN) * 100.0
                : 0.0;
            r.StallMarginV2Pct = r.Vs1gKt > 0 ? (r.V2Kt / r.Vs1gKt - 1.0) * 100.0 : 0.0;
            if (inp.ThrustMode != ThrustMode.Toga && r.AssumedTempC <= inp.OatC + 0.5)
            {
                r.FlexLimited = true;
                r.FlexLimit = "当前条件下无可用的灵活温度(全推力已是最优)";
                if (inp.ThrustMode == ThrustMode.Flex)
                {
                    r.Warnings.Add("指定的灵活温度低于或等于外界温度,已按全推力 TOGA 计算。");
                }
            }

            if (r.V2Kt > flap.VfeKt + 0.5)
            {
                r.Warnings.Add("V2 超过该构型最大襟翼速度 VFE (" + MathUtil.F0(flap.VfeKt) + " kt)。");
            }
            if (inp.TailwindKt > 15.0)
            {
                r.Warnings.Add("尾风超过 15 kt,多数运行规范不允许。");
            }
            double xw = Math.Abs(inp.CrosswindKt);
            if (xw > ac.MaxDemonstratedCrosswindKt + 0.5)
            {
                r.Warnings.Add("侧风 " + MathUtil.F0(xw) + " kt 超过该机型最大验证侧风 "
                               + MathUtil.F0(ac.MaxDemonstratedCrosswindKt) + " kt。");
            }
            return r;
        }

        internal static Ctx BuildContext(TakeoffInput inp, FlapConfig flap, double ratingTempC)
        {
            Aircraft ac = inp.Ac;
            Ctx c = new Ctx();
            c.Ac = ac;
            c.Flap = flap;
            c.RatingTempC = ratingTempC;
            c.Atmo = Atmosphere.FromStation(inp.ElevationM, inp.QnhHpa, inp.OatC);
            c.MassKg = inp.WeightKg;
            c.WeightN = inp.WeightKg * Const.G;
            c.CgPercentMac = inp.CgPercentMac;
            c.WindMps = inp.NetWindKt * Const.KtToMps;
            c.SlopePercent = inp.SlopePercent;
            c.Mu = RollingMu;
            c.BrakeMu = Aero.BrakeMu(ac, inp.Condition);
            c.Derate = MathUtil.Clamp(inp.DerateFraction, 0.0, 0.30);
            c.Bleed = inp.BleedOn;
            c.AntiIce = inp.AntiIceOn;
            c.Apu = inp.ApuBleed;
            c.K = Aero.InducedK(ac, flap.OswaldE);
            c.ClGround = flap.ClGround;
            c.Cd0Ground = flap.Cd0;
            c.ReverseFraction = inp.IncludeReverseInStop ? inp.ReverseThrustFraction : 0.0;
            c.StopBrake = inp.StopBrake;
            // RTO 与人工最大刹车都直接到防滞极限(0 表示不设自动刹车目标);
            // 只有减额刹车才按指定减速率控制。
            c.StopBrakeDecelMps2 = inp.StopBrake == StopBrakeMode.Reduced
                ? Math.Max(0.5, inp.StopBrakeDecelMps2) : 0.0;
            return c;
        }

        /// <summary>
        /// 指示空速(kt) → 真空速(m/s)。
        /// V 速度是飞行员在空速表上读到的指示空速,而升力/阻力/推力/滑跑距离
        /// 都取决于真空速。海平面两者几乎相等,高高原相差 20%~30%,必须换算。
        /// </summary>
        internal static double CasKtToTasMps(Ctx c, double casKt)
        {
            return Airspeed.CasKtToTasMps(casKt, c.Atmo);
        }

        // ================================================================ 速度限制
        private static double ComputeVmcg(Aircraft ac, AtmoState atmo, double derate, bool bleed, bool antiIce, bool apu, double ratingTempC)
        {
            double refMps = ac.VmcgKt * Const.KtToMps;
            AtmoState sl = Atmosphere.Isa(0.0);
            double tRef = Aero.ThrustPerEngine(ac, sl, refMps, derate, bleed, antiIce, apu, ratingTempC);
            double tNow = Aero.ThrustPerEngine(ac, atmo, refMps, derate, bleed, antiIce, apu, ratingTempC);
            double ratio = (tNow / atmo.DensityKgM3) / (tRef / Atmosphere.Rho0);
            if (ratio < 0) { ratio = 0; }
            return ac.VmcgKt * Math.Sqrt(ratio);
        }

        /// <summary>
        /// 最大刹车能量速度 VMBE,以**指示空速**返回。
        /// 刹车能量限制针对的是滑跑**地速**,因此先在真空速域解出 sqrt(2E/m),
        /// 再折算为指示空速,才能与同为指示空速的 V1 正确比较。
        /// </summary>
        private static double ComputeVmbe(Aircraft ac, double massKg, AtmoState atmo, double slopePercent)
        {
            if (massKg <= 0) { return 0.0; }
            double vmbeTasMps = Math.Sqrt(2.0 * ac.MaxBrakeEnergyJ / massKg);
            double vmbeBase = Airspeed.TasMpsToCasKt(vmbeTasMps, atmo);
            vmbeBase += 6.0 * slopePercent;                 // 上坡提高,下坡降低
            vmbeBase -= 0.9 * Math.Max(0.0, atmo.IsaDevC);  // 高温降低刹车能量裕度
            return Math.Max(100.0, vmbeBase);
        }

        internal static double RequiredSecondSegmentGradient(int engines)
        {
            if (engines <= 2) { return 0.024; }
            if (engines == 3) { return 0.027; }
            return 0.030;
        }

        internal static double SecondSegmentGradient(Ctx c, double v2Mps)
        {
            return Aero.ClimbGradient(c.Ac, c.Flap, c.MassKg, c.Atmo, v2Mps, false, true,
                                      c.Derate, c.Bleed, c.AntiIce, 0.0, c.RatingTempC);
        }

        internal static double FirstSegmentGradient(Ctx c, double vlofMps)
        {
            return Aero.ClimbGradient(c.Ac, c.Flap, c.MassKg, c.Atmo, vlofMps, true, true,
                                      c.Derate, c.Bleed, c.AntiIce, 0.0, c.RatingTempC);
        }

        // ================================================================ 距离
        internal static double SafeSum(double a, double b)
        {
            if (double.IsPositiveInfinity(a) || double.IsPositiveInfinity(b))
            {
                return double.PositiveInfinity;
            }
            return a + b;
        }

        internal static double GroundRoll(Ctx c, double vFrom, double vTo, bool oei)
        {
            if (vTo <= vFrom) { return 0.0; }
            int running = c.Ac.EngineCount - (oei ? 1 : 0);
            double cd0 = c.Cd0Ground + (oei ? WindmillDragDelta : 0.0);
            Func<double, double> thrust = delegate(double v)
            {
                return Aero.ThrustPerEngine(c.Ac, c.Atmo, v, c.Derate, c.Bleed, c.AntiIce, c.Apu, c.RatingTempC) * running;
            };
            ForceModel forces = delegate(double v, out double lift, out double drag)
            {
                double q = 0.5 * c.Atmo.DensityKgM3 * v * v;
                double cl = c.ClGround;
                lift = q * c.Ac.WingAreaM2 * cl;
                drag = q * c.Ac.WingAreaM2 * (cd0 + c.K * cl * cl);
            };
            double raw = Aero.IntegrateGround(vFrom, vTo, c.WindMps, c.SlopePercent, c.MassKg, c.Mu, thrust, forces);
            if (double.IsPositiveInfinity(raw)) { return raw; }
            return raw * c.Ac.GroundRollFactor;
        }

        /// <summary>
        /// 起飞距离相对可用距离的上限倍数。超过该倍数的计算值只可能来自
        /// "净加速度趋零、距离按 v²/2a 发散",不是真实性能。
        /// </summary>
        private const double MaxTodOverAvailable = 3.0;

        /// <summary>上限的兜底值(m),用于极短跑道,避免把正常结果误判为发散。</summary>
        private const double MinPlausibleTodM = 6000.0;

        private static double PlausibleDistance(double d, double ceiling)
        {
            if (double.IsPositiveInfinity(d)) { return d; }
            return d > ceiling ? double.PositiveInfinity : d;
        }

        internal static double AirDistance(Ctx c, double vLofMps, double v2Mps, bool oei, double obstacleM)
        {
            int running = c.Ac.EngineCount - (oei ? 1 : 0);
            double vAvg = 0.5 * (vLofMps + v2Mps);
            if (vAvg <= 1.0) { return double.PositiveInfinity; }
            double q = 0.5 * c.Atmo.DensityKgM3 * vAvg * vAvg;
            double cl = c.WeightN / (q * c.Ac.WingAreaM2);
            double cd0 = c.Cd0Ground + (oei ? WindmillDragDelta : 0.0);
            double cd = cd0 + c.K * cl * cl;
            double drag = q * c.Ac.WingAreaM2 * cd;
            double t = Aero.ThrustPerEngine(c.Ac, c.Atmo, vAvg, c.Derate, c.Bleed, c.AntiIce, c.Apu, c.RatingTempC) * running;
            double s = Aero.AirDistanceEnergy(vLofMps, v2Mps, obstacleM, t, drag, c.WeightN);
            if (double.IsPositiveInfinity(s)) { return s; }
            return s * c.Ac.AirDistanceFactor;
        }

        /// <summary>加速停止距离:全发加速到 V1 + 识别时间 + 刹车减速。</summary>
        internal static double AccelerateStopDistance(Ctx c, double v1Mps)
        {
            double vStart = Math.Max(0.0, c.WindMps);
            double roll = GroundRoll(c, vStart, v1Mps, false);
            if (double.IsPositiveInfinity(roll)) { return double.PositiveInfinity; }
            double vg = Math.Max(0.0, v1Mps - c.WindMps);
            // RTO 自动刹车在推力手柄收回时即动作;人工/减额刹车要多一段操纵反应时间
            double transitionS = c.Ac.SpoolDownTimeS;
            if (c.StopBrake != StopBrakeMode.RtoAutobrake) { transitionS += c.Ac.ManualBrakeReactionS; }
            double recog = transitionS * vg;
            double stop = StoppingDistance(c, v1Mps);
            if (double.IsPositiveInfinity(stop)) { return double.PositiveInfinity; }
            return roll + recog + stop;
        }

        internal static double StoppingDistance(Ctx c, double vFromMps)
        {
            c.BrakeEnergyJ = 0.0;
            c.LastStopDistM = 0.0;
            int steps = 240;
            double dv = vFromMps / steps;
            double s = 0.0;
            for (int i = 0; i < steps; i++)
            {
                double v0 = vFromMps - i * dv;
                double v1 = Math.Max(0.0, v0 - dv);
                double vm = 0.5 * (v0 + v1);
                double a = (BrakeAccel(c, v0) + 4.0 * BrakeAccel(c, vm) + BrakeAccel(c, v1)) / 6.0;
                if (a >= -1e-6)
                {
                    return double.PositiveInfinity;
                }
                double vg = Math.Max(0.0, vm - c.WindMps);
                double ds = vg * dv / (-a);
                s += ds;
                // 刹车吸收的能量 = ∫ m · a_brake ds(阻力与反推的减速不经刹车)
                double abr = (BrakeDecel(c, v0) + 4.0 * BrakeDecel(c, vm) + BrakeDecel(c, v1)) / 6.0;
                c.BrakeEnergyJ += c.MassKg * abr * ds;
            }
            c.LastStopDistM = s;
            return s;
        }

        /// <summary>
        /// 刹车提供的减速度 (m/s²,正值)。RTO 与人工最大刹车直接到防滞极限 μ·N/m;
        /// 减额刹车则以整机减速度为控制目标,先扣除阻力与反推已贡献的部分。
        /// </summary>
        private static double BrakeDecel(Ctx c, double v)
        {
            double q = 0.5 * c.Atmo.DensityKgM3 * v * v;
            double cl = c.ClGround * (1.0 - c.Ac.SpoilerLiftDump);
            double lift = q * c.Ac.WingAreaM2 * cl;
            double normal = c.WeightN - lift;
            if (normal < 0) { normal = 0; }
            double aBrakeMax = c.BrakeMu * normal / c.MassKg;

            if (c.StopBrakeDecelMps2 <= 1e-9) { return aBrakeMax; }
            double need = c.StopBrakeDecelMps2 - OtherBrakeDecel(c, v);
            if (need < 0) { need = 0; }
            return Math.Min(need, aBrakeMax);
        }

        /// <summary>气动阻力、反推与坡度提供的减速度 (m/s²,正值表示减速)。</summary>
        private static double OtherBrakeDecel(Ctx c, double v)
        {
            double q = 0.5 * c.Atmo.DensityKgM3 * v * v;
            double cl = c.ClGround * (1.0 - c.Ac.SpoilerLiftDump);
            double cd = c.Cd0Ground + SpoilerDragDelta + WindmillDragDelta + c.K * cl * cl;
            double drag = q * c.Ac.WingAreaM2 * cd;
            double reverse = 0.0;
            if (c.ReverseFraction > 0)
            {
                double eff = Aero.ReverseEffectiveness(c.Ac, v);
                if (eff > 0)
                {
                    int running = Math.Max(1, c.Ac.EngineCount - 1);   // 一台失效
                    reverse = Aero.ThrustPerEngine(c.Ac, c.Atmo, v, 0.0, c.Bleed, c.AntiIce, false)
                              * running * c.ReverseFraction * eff;
                }
            }
            double sinSlope = Math.Sin(Math.Atan(c.SlopePercent / 100.0));
            return (drag + reverse) / c.MassKg + Const.G * sinSlope;
        }

        private static double BrakeAccel(Ctx c, double v)
        {
            return -(BrakeDecel(c, v) + OtherBrakeDecel(c, v));
        }

        /// <summary>单发失效后继续起飞距离(自 V1 决断)。</summary>
        internal static double TakeoffDistanceOei(Ctx c, double v1Mps, double vrMps, double v2Mps, double obstacleM)
        {
            double vStart = Math.Max(0.0, c.WindMps);
            double vlof = Math.Min(vrMps * c.Ac.VlofOverVr, 0.985 * v2Mps);
            if (vlof < vrMps) { vlof = vrMps; }
            double g1 = GroundRoll(c, vStart, v1Mps, false);
            double g2 = GroundRoll(c, v1Mps, vrMps, true);
            double rot = c.Ac.GroundRollFactor * c.Ac.RotationTimeS * Math.Max(0.0, 0.5 * (vrMps + vlof) - c.WindMps);
            double air = AirDistance(c, vlof, v2Mps, true, obstacleM);
            return SafeSum(g1 + g2, rot + air);
        }

        // ================================================================ 场地限重
        /// <summary>
        /// 最大起飞重量:同时满足
        ///   TOD ≤ TODA、ASD ≤ ASDA、第二段爬升梯度 ≥ 审定要求。
        /// 第三个约束在高原机场往往是真正起作用的那一个 —— 只按跑道长度算限重会明显偏乐观。
        /// 求解过程中关闭限重本身以避免递归,并降低 V1 搜索精度以控制耗时。
        /// </summary>
        private static double SolveFieldLengthWeight(TakeoffInput inp, FlapConfig flap)
        {
            Aircraft ac = inp.Ac;
            double toda = inp.RunwayLengthM + Math.Max(0.0, inp.ClearwayM);
            double asda = inp.RunwayLengthM + Math.Max(0.0, inp.StopwayM);
            if (toda <= 0 || asda <= 0) { return 0.0; }

            TakeoffInput probe = inp.Clone();
            probe.SolveFieldLengthWeight = false;
            probe.V1SearchIterations = 18;

            Func<double, double> ratio = delegate(double w)
            {
                probe.WeightKg = w;
                TakeoffResult rr = ComputeCore(probe, false, probe.OatC);   // 限重一律按全推力 TOGA 求解
                double rt = double.IsPositiveInfinity(rr.TodOeiM) ? 1e6 : rr.TodOeiM / toda;
                double ra = double.IsPositiveInfinity(rr.AsdM) ? 1e6 : rr.AsdM / asda;

                // 爬升梯度约束:梯度不足时给出 > 1 的比值,由二分法一并约束
                double req = rr.Grad2ndSegRequiredPct / 100.0;
                double got = rr.Grad2ndSegPct / 100.0;
                double rg = 1.0;
                if (req > 0 && got < req)
                {
                    rg = got > 1e-6 ? (req / got) : 1e6;
                }
                return Math.Max(Math.Max(rt, ra), rg);
            };

            double lo = ac.OewKg;
            double hi = ac.MtowKg;
            if (ratio(hi) <= 1.0) { return hi; }
            if (ratio(lo) > 1.0) { return lo; }

            double best = lo;
            for (int i = 0; i < 22; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (ratio(mid) <= 1.0) { best = mid; lo = mid; }
                else { hi = mid; }
            }
            return best;
        }
    }
}
