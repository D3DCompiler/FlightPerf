using System;
using System.Collections.Generic;

namespace FlightPerf.Core
{
    /// <summary>某构型在某重量下的 VREF 结果。</summary>
    public sealed class VrefEntry
    {
        public string ConfigName = "";
        public double ClMax;
        public double VsrKt;
        public double VrefKt;
        public double VlsKt;
        public double VfeKt;
    }

    /// <summary>降落性能计算输入。</summary>
    public sealed class LandingInput
    {
        public Aircraft Ac;
        public FlapConfig Flap;
        public double WeightKg;

        /// <summary>
        /// 重心位置 (%MAC)。0 或负值表示使用该机型的基准重心(即不做重心修正)。
        /// 影响见 CgEffect:重心前移使各 V 速升高。
        /// </summary>
        public double CgPercentMac;

        public double ElevationM;
        public double QnhHpa = 1013.25;
        public double OatC = 15.0;
        public double HeadwindKt;
        public double TailwindKt;
        public double GustKt;
        /// <summary>侧风分量 (kt),右侧风为正。仅用于超限校验,不参与距离计算。</summary>
        public double CrosswindKt;

        public double RunwayLengthM = 3000.0;    // LDA
        public double SlopePercent;
        public RunwayCondition Condition = RunwayCondition.Dry;

        /// <summary>进近速度增量。小于 0 表示按风自动计算。</summary>
        public double ApproachSpeedAdder = -1.0;
        /// <summary>着陆自动刹车档位序号。0 = 不使用自动刹车(人工最大刹车),为审定基准与默认值。</summary>
        public int AutobrakeIndex;
        public bool UseReverse;
        public double ReverseThrustFraction = 0.40;
        public double GlideSlopeDeg = 3.0;
        public double ObstacleHeightFt = 50.0;
        /// <summary>刹车摩擦系数覆盖值。小于 0 表示按道面状态自动选取。</summary>
        public double BrakeMuOverride = -1.0;

        /// <summary>是否求解跑道限重。标定或批量计算时可关闭以提高速度。</summary>
        public bool SolveRunwayWeight = true;

        public double NetWindKt { get { return HeadwindKt - TailwindKt; } }

        public LandingInput Clone()
        {
            return (LandingInput)MemberwiseClone();
        }
    }

    /// <summary>降落性能计算结果。</summary>
    public sealed class LandingResult
    {
        public AtmoState Atmo;

        public double VsrKt;
        public double VrefKt;
        public double VlsKt;
        public double VappKt;
        public double VtdKt;
        public double ApproachAdderKt;

        public double GlideDistM;      // 50 ft 至接地几何下滑段
        public double FlareDistM;      // 拉平 / 过渡段
        public double AirDistM;        // 空中段合计
        public double TransitionM;     // 接地后刹车建立段
        public double BrakeDistM;      // 刹车段
        public double GroundRollM;     // 地面段合计

        public double UnfactoredM;     // 当前道面条件下的实际着陆距离
        public double DryUnfactoredM;  // 干跑道实际着陆距离(审定基准)
        public double RequiredM;       // 按运行规章要求的着陆距离
        public double Factor;          // 所用审定系数

        public double LdaAvailM;
        public double MarginM;
        public double DecelMps2;
        public double BrakeMu;

        // ---- 自动刹车与刹车能量 ----
        /// <summary>所用自动刹车档位名称</summary>
        public string AutobrakeName = "";
        /// <summary>档位目标减速率 (m/s²);0 表示不使用自动刹车</summary>
        public double AutobrakeTargetMps2;
        /// <summary>刹车实际提供的平均减速度 (m/s²)</summary>
        public double BrakeDecelMps2;
        /// <summary>自动刹车是否因防滞限制而未能达到目标减速率</summary>
        public bool AntiSkidLimited;
        /// <summary>刹车吸收的能量 (J)</summary>
        public double BrakeEnergyJ;
        /// <summary>刹车能量占该机型刹车能量上限的百分比</summary>
        public double BrakeEnergyPct;
        /// <summary>刹车能量是否超过上限</summary>
        public bool BrakeEnergyExceeded;

        public double MaxLandingWeightKg;   // 受跑道长度限制的最大着陆重量
        public bool WeightLimitedByRunway;
        public string LimitingFactor = "";
        public bool Feasible = true;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// 降落性能计算。
    /// VREF = 1.23 * VSR(喷气机,CS/FAR 25);空中段按 3 度下滑 + 拉平过渡建模;
    /// 地面段数值积分刹车减速。审定系数:干跑道 1.67,湿跑道 1.92(=1.67 x 1.15),
    /// 污染跑道不放大但必须用污染道面摩擦系数实算。
    /// </summary>
    public static class LandingCalculator
    {
        /// <summary>拉平与过渡段等效时间 (s),用于估算空中段非几何部分。</summary>
        public const double FlareTimeS = 2.5;
        /// <summary>干跑道审定系数。</summary>
        public const double FactorDry = 1.67;
        /// <summary>湿跑道审定系数。</summary>
        public const double FactorWet = 1.92;

        private sealed class Ctx
        {
            public Aircraft Ac;
            public FlapConfig Flap;
            public AtmoState Atmo;
            public double MassKg;
            public double WeightN;
            public double WindMps;
            public double SlopePercent;
            public double Mu;
            public double K;
            public double Cd0;
            public double ClGround;
            public double ReverseFraction;
            public double TransitionTimeS;
            /// <summary>自动刹车目标减速率 (m/s²);0 表示不使用自动刹车</summary>
            public double AutobrakeDecelMps2;
            /// <summary>刹车吸收的能量 (J),由 BrakeDistance 累加</summary>
            public double BrakeEnergyJ;
        }

        // ================================================================ 主入口
        public static LandingResult Compute(LandingInput inp)
        {
            return ComputeInternal(inp, inp != null && inp.SolveRunwayWeight);
        }

        private static LandingResult ComputeInternal(LandingInput inp, bool solveWeight)
        {
            if (inp == null) { throw new ArgumentNullException("inp"); }
            if (inp.Ac == null) { throw new ArgumentException("未指定机型"); }
            Aircraft ac = inp.Ac;

            FlapConfig flap = inp.Flap;
            if (flap == null)
            {
                if (ac.LandingFlaps.Count == 0) { throw new InvalidOperationException("机型未定义着陆构型"); }
                flap = ac.LandingFlaps[0];
            }
            if (inp.WeightKg <= 0) { throw new ArgumentException("着陆重量必须为正"); }

            LandingResult r = new LandingResult();
            r.Atmo = Atmosphere.FromStation(inp.ElevationM, inp.QnhHpa, inp.OatC);
            AtmoState atmo = r.Atmo;

            double mu = inp.BrakeMuOverride >= 0 ? inp.BrakeMuOverride : Aero.BrakeMu(ac, inp.Condition);
            r.BrakeMu = mu;
            AutobrakeSetting ab = ac.AutobrakeAt(inp.AutobrakeIndex);
            r.AutobrakeName = ab.Name;
            r.AutobrakeTargetMps2 = ab.DecelMps2;

            // ---------------------------------------------------------- 速度
            // VREF / VLS / VAPP / 接地速度均为**指示空速**:按海平面密度基准算 1g 失速速度,
            // 因此随高度基本不变(与飞行手册一致)。进入物理计算前再换算为真空速。
            r.VsrKt = Aero.StallSpeedMps(inp.WeightKg, Atmosphere.Rho0, ac.WingAreaM2, flap.ClMax) * Const.MpsToKt
                      * CgEffect.StallSpeedFactor(ac, inp.CgPercentMac);
            r.VrefKt = ac.VrefOverVsr * r.VsrKt;
            r.VlsKt = 1.13 * r.VsrKt;

            double adder = inp.ApproachSpeedAdder;
            if (adder < 0)
            {
                // 标准做法:不小于 5 kt,取顶风分量的一半(上限 20 kt),再叠加阵风增量
                double half = Math.Max(0.0, inp.HeadwindKt) * 0.5;
                adder = Math.Max(5.0, half) + Math.Max(0.0, inp.GustKt);
                adder = MathUtil.Clamp(adder, 5.0, 20.0);
            }
            r.ApproachAdderKt = adder;
            r.VappKt = r.VrefKt + adder;
            r.VtdKt = r.VrefKt * ac.TouchdownOverVref;

            Ctx c = new Ctx();
            c.Ac = ac;
            c.Flap = flap;
            c.Atmo = atmo;
            c.MassKg = inp.WeightKg;
            c.WeightN = inp.WeightKg * Const.G;
            c.WindMps = inp.NetWindKt * Const.KtToMps;
            c.SlopePercent = inp.SlopePercent;
            c.Mu = mu;
            c.K = Aero.InducedK(ac, flap.OswaldE);
            c.Cd0 = flap.Cd0;
            c.ClGround = flap.ClGround;
            c.ReverseFraction = inp.UseReverse ? inp.ReverseThrustFraction : 0.0;
            c.AutobrakeDecelMps2 = ab.DecelMps2;
            // 审定着陆距离已包含接地到全刹车的过渡时间,与是否使用自动刹车无关,
            // 因此这里不因刹车方式追加人的反应时间(否则会破坏标定)。
            c.TransitionTimeS = ac.BrakeTransitionTimeS;

            // ---------------------------------------------------------- 空中段
            double gammaRad = MathUtil.DegToRad(Math.Max(1.0, inp.GlideSlopeDeg));
            double obstacleM = Const.ToM(inp.ObstacleHeightFt);
            r.GlideDistM = obstacleM / Math.Tan(gammaRad);
            // 空中段距离与刹车距离都取决于**真空速/地速**,必须先由指示空速换算
            double vappMps = Airspeed.CasKtToTasMps(r.VappKt, atmo);
            r.FlareDistM = FlareTimeS * Math.Max(0.0, vappMps - c.WindMps);
            r.AirDistM = (r.GlideDistM + r.FlareDistM) * ac.LandingAirFactor;

            // ---------------------------------------------------------- 地面段
            double vtdMps = Airspeed.CasKtToTasMps(r.VtdKt, atmo);
            r.TransitionM = c.TransitionTimeS * Math.Max(0.0, vtdMps - c.WindMps);
            double rawBrakeM = BrakeDistance(c, vtdMps);
            r.BrakeEnergyJ = c.BrakeEnergyJ;
            r.BrakeDistM = rawBrakeM * ac.LandingGroundFactor;
            if (double.IsPositiveInfinity(r.BrakeDistM)) { r.BrakeDistM = 1e9; }
            r.GroundRollM = r.TransitionM + r.BrakeDistM;
            r.UnfactoredM = r.AirDistM + r.GroundRollM;

            // 平均减速度用**未乘审定系数**的原始刹车距离算,才是物理量
            double aAvg = (vtdMps * vtdMps) / (2.0 * Math.Max(1.0, rawBrakeM));
            r.DecelMps2 = aAvg;
            r.BrakeDecelMps2 = rawBrakeM > 1.0 ? r.BrakeEnergyJ / (inp.WeightKg * rawBrakeM) : 0.0;
            // 自动刹车按目标减速率控制整机减速;若实际总减速度明显低于目标,
            // 说明刹车已被防滞系统限制,给不出更大减速力。
            r.AntiSkidLimited = ab.IsAuto && (aAvg < ab.DecelMps2 - 0.15);
            if (ac.MaxBrakeEnergyJ > 0)
            {
                r.BrakeEnergyPct = r.BrakeEnergyJ / ac.MaxBrakeEnergyJ * 100.0;
                r.BrakeEnergyExceeded = r.BrakeEnergyJ > ac.MaxBrakeEnergyJ;
            }

            // ---------------------------------------------------------- 审定系数
            if (inp.Condition == RunwayCondition.Dry)
            {
                r.DryUnfactoredM = r.UnfactoredM;
                r.Factor = FactorDry;
                r.RequiredM = r.UnfactoredM * FactorDry;
            }
            else if (inp.Condition == RunwayCondition.Wet)
            {
                Ctx dry = CloneWithMu(c, ac.BrakeMuDry);
                r.DryUnfactoredM = r.AirDistM + dry.TransitionTimeS * Math.Max(0.0, vtdMps - c.WindMps)
                                   + BrakeDistance(dry, vtdMps) * ac.LandingGroundFactor;
                r.Factor = FactorWet;
                r.RequiredM = r.DryUnfactoredM * FactorWet;
            }
            else
            {
                Ctx dry = CloneWithMu(c, ac.BrakeMuDry);
                r.DryUnfactoredM = r.AirDistM + dry.TransitionTimeS * Math.Max(0.0, vtdMps - c.WindMps)
                                   + BrakeDistance(dry, vtdMps) * ac.LandingGroundFactor;
                r.Factor = 1.0;
                r.RequiredM = r.UnfactoredM;
            }

            // ---------------------------------------------------------- 场地
            r.LdaAvailM = inp.RunwayLengthM;
            r.MarginM = r.LdaAvailM - r.RequiredM;
            r.Feasible = r.MarginM >= 0;
            r.LimitingFactor = r.Feasible ? "着陆距离有余量" : "着陆距离不足 (LDA)";

            if (!r.Feasible && inp.Condition == RunwayCondition.Contaminated)
            {
                r.Warnings.Add("污染跑道着陆距离不可用审定系数折算,必须按实算距离核对。");
            }
            if (inp.TailwindKt > 10.0)
            {
                r.Warnings.Add("尾风超过 10 kt,多数运行规范要求额外修正或禁止。");
            }
            if (inp.WeightKg > ac.MlwKg + 1.0)
            {
                r.Warnings.Add("着陆重量超过最大着陆重量 MLW (" + MathUtil.F0(ac.MlwKg) + " kg)。");
            }
            double xw = Math.Abs(inp.CrosswindKt);
            if (xw > ac.MaxDemonstratedCrosswindKt + 0.5)
            {
                r.Warnings.Add("侧风 " + MathUtil.F0(xw) + " kt 超过该机型最大验证侧风 "
                               + MathUtil.F0(ac.MaxDemonstratedCrosswindKt) + " kt。");
            }

            // ---------------------------------------------------------- 跑道限重
            if (solveWeight)
            {
                r.MaxLandingWeightKg = SolveRunwayLimitedWeight(inp, flap);
                r.WeightLimitedByRunway = r.MaxLandingWeightKg < ac.MlwKg - 1.0;
            }
            else
            {
                r.MaxLandingWeightKg = double.NaN;
            }
            return r;
        }

        private static Ctx CloneWithMu(Ctx c, double mu)
        {
            Ctx d = new Ctx();
            d.Ac = c.Ac; d.Flap = c.Flap; d.Atmo = c.Atmo; d.MassKg = c.MassKg;
            d.WeightN = c.WeightN; d.WindMps = c.WindMps; d.SlopePercent = c.SlopePercent;
            d.Mu = mu; d.K = c.K; d.Cd0 = c.Cd0; d.ClGround = c.ClGround;
            d.ReverseFraction = c.ReverseFraction; d.TransitionTimeS = c.TransitionTimeS;
            d.AutobrakeDecelMps2 = c.AutobrakeDecelMps2;
            return d;
        }

        /// <summary>减速段距离:从接地速度积分到停止。</summary>
        private static double BrakeDistance(Ctx c, double vFromMps)
        {
            c.BrakeEnergyJ = 0.0;
            if (vFromMps <= 0.01) { return 0.0; }
            int steps = 240;
            double dv = vFromMps / steps;
            double s = 0.0;
            for (int i = 0; i < steps; i++)
            {
                double v0 = vFromMps - i * dv;
                double v1 = Math.Max(0.0, v0 - dv);
                double vm = 0.5 * (v0 + v1);
                double a = (Accel(c, v0) + 4.0 * Accel(c, vm) + Accel(c, v1)) / 6.0;
                if (a >= -1e-6) { return double.PositiveInfinity; }
                double vg = Math.Max(0.0, vm - c.WindMps);
                double ds = vg * dv / (-a);
                s += ds;
                // 刹车吸收的能量 = ∫ m · a_brake ds(其余减速来自阻力/反推,不经刹车)
                double abr = (BrakeDecel(c, v0) + 4.0 * BrakeDecel(c, vm) + BrakeDecel(c, v1)) / 6.0;
                c.BrakeEnergyJ += c.MassKg * abr * ds;
            }
            return s;
        }

        /// <summary>
        /// 刹车提供的减速度 (m/s²,正值)。
        ///
        /// 人工最大刹车直接到防滞极限 μ·g;
        /// 自动刹车以**整机减速率**为控制目标,因此要先把气动阻力与反推已经贡献的
        /// 减速度扣掉,剩下的才由刹车补足 —— 高速段阻力大,刹车压力小,速度降下来才逐渐加大。
        /// 两者都受防滞限制 μ·N/m 封顶。
        /// </summary>
        private static double BrakeDecel(Ctx c, double v)
        {
            double q = 0.5 * c.Atmo.DensityKgM3 * v * v;
            double cl = c.ClGround * (1.0 - c.Ac.SpoilerLiftDump);
            double lift = q * c.Ac.WingAreaM2 * cl;
            double normal = c.WeightN - lift;
            if (normal < 0) { normal = 0; }
            double aBrakeMax = c.Mu * normal / c.MassKg;

            if (c.AutobrakeDecelMps2 <= 1e-9) { return aBrakeMax; }

            double need = c.AutobrakeDecelMps2 - OtherDecel(c, v);
            if (need < 0) { need = 0; }
            return Math.Min(need, aBrakeMax);
        }

        /// <summary>气动阻力、反推与坡度提供的减速度 (m/s²,正值表示减速)。</summary>
        private static double OtherDecel(Ctx c, double v)
        {
            double q = 0.5 * c.Atmo.DensityKgM3 * v * v;
            double cl = c.ClGround * (1.0 - c.Ac.SpoilerLiftDump);
            double cd = c.Cd0 + TakeoffCalculator.SpoilerDragDelta + c.K * cl * cl;
            double drag = q * c.Ac.WingAreaM2 * cd;
            double reverse = 0.0;
            if (c.ReverseFraction > 0)
            {
                double eff = Aero.ReverseEffectiveness(c.Ac, v);
                if (eff > 0)
                {
                    reverse = Aero.ThrustPerEngine(c.Ac, c.Atmo, v, 0.0, false, false, false)
                              * c.Ac.EngineCount * c.ReverseFraction * eff;
                }
            }
            double sinSlope = Math.Sin(Math.Atan(c.SlopePercent / 100.0));
            return (drag + reverse) / c.MassKg + Const.G * sinSlope;
        }

        private static double Accel(Ctx c, double v)
        {
            return -(BrakeDecel(c, v) + OtherDecel(c, v));
        }

        /// <summary>跑道长度限制的最大着陆重量。</summary>
        private static double SolveRunwayLimitedWeight(LandingInput inp, FlapConfig flap)
        {
            Aircraft ac = inp.Ac;
            LandingInput probe = inp.Clone();
            probe.Ac = ac;
            probe.Flap = flap;

            Func<double, double> ratio = delegate(double w)
            {
                probe.WeightKg = w;
                LandingResult rr = ComputeInternal(probe, false);
                if (double.IsPositiveInfinity(rr.RequiredM)) { return 1e6; }
                return rr.RequiredM / Math.Max(1.0, inp.RunwayLengthM);
            };

            double lo = ac.OewKg;
            double hi = ac.MlwKg;
            if (ratio(hi) <= 1.0) { return hi; }
            if (ratio(lo) > 1.0) { return lo; }

            double best = lo;
            for (int i = 0; i < 24; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (ratio(mid) <= 1.0) { best = mid; lo = mid; }
                else { hi = mid; }
            }
            return best;
        }

        // ================================================================ VREF 表
        /// <summary>
        /// 计算某机型在给定重量下,所有着陆构型的 VREF / VSR / VLS。
        /// 三者都是**指示空速**,按海平面密度基准计算,与机场标高无关
        /// (这一点与飞行手册一致:VREF 表通常只给重量,不给标高)。
        /// </summary>
        public static List<VrefEntry> VrefTable(Aircraft ac, double weightKg, AtmoState atmo)
        {
            List<VrefEntry> list = new List<VrefEntry>();
            for (int i = 0; i < ac.LandingFlaps.Count; i++)
            {
                FlapConfig f = ac.LandingFlaps[i];
                VrefEntry e = new VrefEntry();
                e.ConfigName = f.Name;
                e.ClMax = f.ClMax;
                e.VfeKt = f.VfeKt;
                e.VsrKt = Aero.StallSpeedMps(weightKg, Atmosphere.Rho0, ac.WingAreaM2, f.ClMax) * Const.MpsToKt;
                e.VrefKt = ac.VrefOverVsr * e.VsrKt;
                e.VlsKt = 1.13 * e.VsrKt;
                list.Add(e);
            }
            return list;
        }

        /// <summary>VREF 随重量变化表(用于绘制速度-重量曲线)。同样是指示空速。</summary>
        public static List<VrefEntry> VrefTableAtWeights(Aircraft ac, FlapConfig flap, double rho,
                                                        double weightFromKg, double weightToKg, int steps)
        {
            List<VrefEntry> list = new List<VrefEntry>();
            if (steps < 2) { steps = 2; }
            for (int i = 0; i < steps; i++)
            {
                double t = (double)i / (steps - 1);
                double w = weightFromKg + (weightToKg - weightFromKg) * t;
                VrefEntry e = new VrefEntry();
                e.ConfigName = flap.Name;
                e.ClMax = flap.ClMax;
                e.VfeKt = flap.VfeKt;
                e.VsrKt = Aero.StallSpeedMps(w, Atmosphere.Rho0, ac.WingAreaM2, flap.ClMax) * Const.MpsToKt;
                e.VrefKt = ac.VrefOverVsr * e.VsrKt;
                e.VlsKt = 1.13 * e.VsrKt;
                list.Add(e);
            }
            return list;
        }
    }
}
