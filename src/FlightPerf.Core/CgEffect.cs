using System;

namespace FlightPerf.Core
{
    /// <summary>
    /// 重心对 V 速的影响(**工程模型**)。
    ///
    /// 物理推导(按俯仰力矩配平,取力矩关于重心):
    ///     L_尾 = [ M0 + W·(x_cg − x_ac机翼) ] / l_h        ,  l_h = x_ac平尾 − x_ac机翼
    ///     L_机翼 = W − L_尾
    ///   ⇒ dL_机翼 / dx_cg = −W / l_h
    /// 又 1g 失速速度 Vs ∝ sqrt(L_机翼 / W),一阶展开得
    ///     ΔVs / Vs = −0.5 · Δx_cg / l_h
    ///
    /// 物理含义:重心前移 → 平尾下压力增大 → 机翼必须多产生升力才能配平
    /// → 失速速度与各 V 速升高。这与飞行手册的行为方向一致。
    ///
    /// **边界**:
    ///   1. 只取一阶线性项,未计平尾失速、配平限制、机动裕度;
    ///   2. 唯一几何输入 l_h(平尾力臂)在官方公开文件里查不到,
    ///      是工程估计值,见 Aircraft.TailArmM 的说明,拿到真值直接替换即可;
    ///   3. 本模型**不是** AFM 数据,不得作为真实运行依据。
    /// </summary>
    public static class CgEffect
    {
        /// <summary>该机型是否具备重心模型(缺少力臂或 MAC 时不做修正)。</summary>
        public static bool HasModel(Aircraft ac)
        {
            return ac != null && ac.TailArmM > 1.0 && ac.MacM > 0.1;
        }

        /// <summary>
        /// 失速速度修正系数。1.0 = 重心位于基准位置(即不修正)。
        /// 重心百分比传 0 或负值时,按该机型的基准重心处理。
        /// </summary>
        public static double StallSpeedFactor(Aircraft ac, double cgPercentMac)
        {
            if (!HasModel(ac)) { return 1.0; }

            double cg = cgPercentMac;
            if (cg <= 0.0) { cg = ac.RefCgPercentMac; }

            double dx = (cg - ac.RefCgPercentMac) / 100.0 * ac.MacM;
            double f = 1.0 - 0.5 * dx / ac.TailArmM;

            // 输入异常时不让系数跑到荒谬区间(重心包线由 AFM 规定,本程序不校验)
            if (f < 0.85) { f = 0.85; }
            if (f > 1.15) { f = 1.15; }
            return f;
        }

        /// <summary>
        /// 相对基准重心的 V 速变化量(kt),用于界面上直接说明影响大小。
        /// </summary>
        public static double SpeedDeltaKt(Aircraft ac, double cgPercentMac, double referenceSpeedKt)
        {
            return (StallSpeedFactor(ac, cgPercentMac) - 1.0) * referenceSpeedKt;
        }
    }
}
