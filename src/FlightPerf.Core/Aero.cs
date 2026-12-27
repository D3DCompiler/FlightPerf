using System;

namespace FlightPerf.Core
{
    /// <summary>地面段受力模型:给定真空速返回升力与阻力。</summary>
    public delegate void ForceModel(double vMps, out double liftN, out double dragN);

    /// <summary>跑道道面状态。</summary>
    public enum RunwayCondition
    {
        Dry = 0,
        Wet = 1,
        Contaminated = 2
    }

    /// <summary>
    /// 共用气动与推力模型。
    /// 推力采用一阶工程模型:T = T_SLS * delta * lapse(M) * 温度修正 * 引气修正 * 减推力。
    /// </summary>
    public static class Aero
    {
        /// <summary>单台发动机可用推力 (N)。</summary>
        /// <param name="ac">机型</param>
        /// <param name="atmo">大气状态</param>
        /// <param name="tasMps">真空速</param>
        /// <param name="derateFraction">减推力比例 0..0.25</param>
        /// <param name="bleedOn">空调引气开启</param>
        /// <param name="antiIceOn">防冰开启</param>
        /// <param name="apuBleed">APU 引气</param>
        /// <param name="ratingTempC">
        /// 用于发动机平坦额定判定的温度 (摄氏度)。
        /// 传 NaN(默认)即使用实际外界温度,等价于全推力 TOGA;
        /// 传灵活温度则得到 FLEX 灵活推力 —— 这正是假定温度法的物理含义:
        /// 让发动机按"假定温度"限定的涡轮温度工作,从而降低可用推力。
        /// 注意压力比 δ 仍取真实大气,只有温度限制这一项被替换。
        /// </param>
        public static double ThrustPerEngine(Aircraft ac, AtmoState atmo, double tasMps,
                                             double derateFraction, bool bleedOn, bool antiIceOn, bool apuBleed,
                                             double ratingTempC = double.NaN)
        {
            double mach = atmo.Mach(Math.Abs(tasMps));
            double delta = atmo.PressurePa / Atmosphere.P0;
            double lapse = 1.0 - ac.ThrustLapseSlope * mach;
            if (lapse < 0.10) { lapse = 0.10; }
            double t = ac.ThrustPerEngineN * delta * lapse;

            double tFlatK = Const.CtoK(ac.FlatRatingTempC);
            double rateK = double.IsNaN(ratingTempC) ? atmo.TemperatureK : Const.CtoK(ratingTempC);
            if (rateK > tFlatK)
            {
                double f = 1.0 - ac.HotDayThrustSlope * (rateK - tFlatK);
                if (f < 0.70) { f = 0.70; }
                t *= f;
            }
            if (bleedOn) { t *= (1.0 - ac.BleedThrustPenaltyPct); }
            if (antiIceOn) { t *= (1.0 - ac.AntiIceThrustPenaltyPct); }
            if (apuBleed) { t *= (1.0 - ac.ApuBleedThrustPenaltyPct); }
            t *= (1.0 - derateFraction);
            return t;
        }

        /// <summary>
        /// 反推有效系数 0..1。
        ///
        /// 真实反推在低速段会逐步收回:约 80 kt 以下开始减小,60~70 kt 收至慢车反推,
        /// 更低时完全收起(FOD 风险且低速效率极低)。
        /// 若不建模这一段,反推会一直作用到飞机停止,在低自动刹车档位下
        /// 甚至超过目标减速率,把刹车与自动刹车完全盖住 —— 表现为
        /// "刹车吸收能量 0 MJ、刹车减速度为 0"。
        /// </summary>
        public static double ReverseEffectiveness(Aircraft ac, double tasMps)
        {
            double kt = tasMps * Const.MpsToKt;
            double full = ac.ReverseFullKt;
            double zero = ac.ReverseZeroKt;
            if (full <= zero) { return kt >= zero ? 1.0 : 0.0; }
            if (kt >= full) { return 1.0; }
            if (kt <= zero) { return 0.0; }
            return (kt - zero) / (full - zero);
        }

        /// <summary>
        /// 灵活推力能取到的最高假定温度 (摄氏度)。
        /// 受两个条件约束:发动机最小推力限制,以及机型规定的最大灵活温度。
        /// </summary>
        public static double MaxFlexTemperature(Aircraft ac)
        {
            double byThrust = ac.FlatRatingTempC;
            if (ac.HotDayThrustSlope > 1e-9 && ac.MinTakeoffThrustFraction > 0.0 && ac.MinTakeoffThrustFraction < 1.0)
            {
                byThrust = ac.FlatRatingTempC + (1.0 - ac.MinTakeoffThrustFraction) / ac.HotDayThrustSlope;
            }
            return Math.Min(byThrust, ac.MaxFlexTempC);
        }

        /// <summary>某构型某重量下的 1g 失速速度 (m/s)。</summary>
        public static double StallSpeedMps(double massKg, double rho, double wingAreaM2, double clMax)
        {
            if (rho <= 0 || wingAreaM2 <= 0 || clMax <= 0) { return 0.0; }
            return Math.Sqrt(2.0 * massKg * Const.G / (rho * wingAreaM2 * clMax));
        }

        /// <summary>零升阻力系数(含起落架/襟翼构型),可附加风车阻力与扰流板增量。</summary>
        public static double ZeroLiftDrag(double cd0Base, bool engineFailed, double windmillDelta,
                                          bool spoilers, double spoilerDelta)
        {
            double cd0 = cd0Base;
            if (engineFailed) { cd0 += windmillDelta; }
            if (spoilers) { cd0 += spoilerDelta; }
            return cd0;
        }

        /// <summary>升致阻力因子 K。</summary>
        public static double InducedK(Aircraft ac, double oswaldE)
        {
            return 1.0 / (Math.PI * ac.AspectRatio * oswaldE);
        }

        /// <summary>
        /// 地面滑跑/刹车段积分。以真空速为自变量,输出地面滑跑距离 (m)。
        /// dV/dt = [T - D - mu*(W - L)] / m - g*sin(slope)
        /// ds_ground = (V - Vwind) * dV / a
        /// </summary>
        /// <param name="vFrom">起始真空速</param>
        /// <param name="vTo">终止真空速</param>
        /// <param name="headwindMps">顶风分量(正值表示顶风)</param>
        /// <param name="slopePercent">跑道坡度,正值为上坡</param>
        /// <param name="massKg">质量</param>
        /// <param name="mu">滚动/刹车摩擦系数</param>
        /// <param name="thrustTotalN">总推力函数</param>
        /// <param name="forces">升力/阻力函数</param>
        public static double IntegrateGround(double vFrom, double vTo, double headwindMps, double slopePercent,
                                             double massKg, double mu,
                                             Func<double, double> thrustTotalN, ForceModel forces)
        {
            if (vTo <= vFrom) { return 0.0; }
            double w = massKg * Const.G;
            double sinSlope = Math.Sin(Math.Atan(slopePercent / 100.0));
            int steps = 240;
            double dv = (vTo - vFrom) / steps;
            double s = 0.0;
            for (int i = 0; i < steps; i++)
            {
                double v0 = vFrom + dv * i;
                double v1 = v0 + dv;
                double a0 = Acceleration(v0, w, massKg, mu, sinSlope, thrustTotalN, forces);
                double vm = 0.5 * (v0 + v1);
                double am = Acceleration(vm, w, massKg, mu, sinSlope, thrustTotalN, forces);
                double a1 = Acceleration(v1, w, massKg, mu, sinSlope, thrustTotalN, forces);
                // 辛普森式平均加速度
                double a = (a0 + 4.0 * am + a1) / 6.0;
                if (a <= 1e-6)
                {
                    // 无法继续加速:返回一个很大的距离,由调用者判定为不可行
                    return double.PositiveInfinity;
                }
                double vg = v1 - headwindMps;
                if (vg < 0) { vg = 0; }
                s += vg * dv / a;
            }
            return s;
        }

        private static double Acceleration(double v, double w, double massKg, double mu, double sinSlope,
                                           Func<double, double> thrustTotalN, ForceModel forces)
        {
            double lift, drag;
            forces(v, out lift, out drag);
            double normal = w - lift;
            if (normal < 0) { normal = 0; }
            double t = thrustTotalN(v);
            double a = (t - drag - mu * normal) / massKg - Const.G * sinSlope;
            return a;
        }

        /// <summary>
        /// 起飞空中段距离(能量法闭合解)。
        /// s = [V2^2 - Vlof^2 + 2*g*h] / (2*g*(T-D)/W)
        /// 物理含义:动能与位能增量之和除以平均单位重量剩余推力。
        /// </summary>
        /// <param name="vLofMps">离地速度</param>
        /// <param name="v2Mps">安全起飞速度</param>
        /// <param name="obstacleM">障碍物高度</param>
        /// <param name="thrustAvgN">空中段平均总推力</param>
        /// <param name="dragAvgN">空中段平均总阻力</param>
        /// <param name="weightN">重量</param>
        public static double AirDistanceEnergy(double vLofMps, double v2Mps, double obstacleM,
                                               double thrustAvgN, double dragAvgN, double weightN)
        {
            double excess = (thrustAvgN - dragAvgN) / weightN;
            if (excess <= 1e-6) { return double.PositiveInfinity; }
            double num = v2Mps * v2Mps - vLofMps * vLofMps + 2.0 * Const.G * obstacleM;
            if (num < 0) { num = 0; }
            return num / (2.0 * Const.G * excess);
        }

        /// <summary>
        /// 爬升梯度(正弦值),正值表示爬升。
        /// gradient = (T - D) / W
        /// </summary>
        public static double ClimbGradient(Aircraft ac, FlapConfig flap, double massKg, AtmoState atmo,
                                           double tasMps, bool gearDown, bool engineFailed,
                                           double derateFraction, bool bleedOn, bool antiIce,
                                           double cd0Extra, double ratingTempC)
        {
            double w = massKg * Const.G;
            int running = ac.EngineCount - (engineFailed ? 1 : 0);
            double tPer = ThrustPerEngine(ac, atmo, tasMps, derateFraction, bleedOn, antiIce, false, ratingTempC);
            double t = tPer * running;

            double q = 0.5 * atmo.DensityKgM3 * tasMps * tasMps;
            double cl = w / (q * ac.WingAreaM2);
            double cd0 = flap.Cd0 + cd0Extra;
            if (engineFailed) { cd0 += 0.0045; }          // 风车阻力
            if (!gearDown) { cd0 -= 0.0150; }             // 收起落架
            if (cd0 < 0.010) { cd0 = 0.010; }
            double k = InducedK(ac, flap.OswaldE);
            double cd = cd0 + k * cl * cl;
            double d = q * ac.WingAreaM2 * cd;
            return (t - d) / w;
        }

        /// <summary>把爬升梯度换算为百分比。</summary>
        public static double GradientPercent(double sinGamma)
        {
            double g = sinGamma;
            if (g > 0.5) { g = 0.5; }
            return 100.0 * g / Math.Sqrt(1.0 - g * g);
        }

        /// <summary>按跑道状态返回刹车摩擦系数。</summary>
        public static double BrakeMu(Aircraft ac, RunwayCondition cond)
        {
            switch (cond)
            {
                case RunwayCondition.Wet: return ac.BrakeMuWet;
                case RunwayCondition.Contaminated: return ac.BrakeMuContaminated;
                default: return ac.BrakeMuDry;
            }
        }

        public static string ConditionName(RunwayCondition c)
        {
            switch (c)
            {
                case RunwayCondition.Wet: return "湿跑道";
                case RunwayCondition.Contaminated: return "污染跑道";
                default: return "干跑道";
            }
        }
    }
}
