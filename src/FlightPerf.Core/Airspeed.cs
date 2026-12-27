using System;

namespace FlightPerf.Core
{
    /// <summary>
    /// 指示空速(CAS/IAS)与真空速(TAS)的相互换算。
    ///
    /// 民航公布的 V 速度(V1 / VR / V2 / VREF / VMCG / VMBE / VFE / VMO)
    /// 都是**指示空速**,是飞行员在空速表上读到的数,也是飞行手册里的数。
    /// 而升力、阻力、推力、刹车距离这些物理量都取决于**真空速**。
    /// 海平面两者几乎相等,所以低海拔下混用不会暴露问题;
    /// 高高原机场(海拔 3000 m 以上)密度比降到 0.6~0.7,
    /// 同一指示空速对应的真空速会高出 20%~30%,必须区分。
    ///
    /// 采用标准亚音速可压流关系(γ = 1.4):
    ///     qc = p0 [ (1 + 0.2 (Vc/a0)^2)^3.5 - 1 ]        动压(由 CAS 定义)
    ///     M  = sqrt( 5 [ (qc/p + 1)^(2/7) - 1 ] )        由动压与静压反解马赫数
    ///     TAS = M · a                                    当地声速
    /// </summary>
    public static class Airspeed
    {
        /// <summary>(γ-1)/2,γ = 1.4</summary>
        private const double K = 0.2;
        /// <summary>γ/(γ-1)</summary>
        private const double Exp35 = 3.5;

        /// <summary>由指示空速求动压 qc (Pa)。</summary>
        public static double ImpactPressureFromCas(double casMps)
        {
            double r = casMps / Atmosphere.A0;
            return Atmosphere.P0 * (Math.Pow(1.0 + K * r * r, Exp35) - 1.0);
        }

        /// <summary>由动压与静压求马赫数。</summary>
        public static double MachFromImpactPressure(double qcPa, double staticPa)
        {
            if (staticPa <= 0) { return 0.0; }
            double r = qcPa / staticPa + 1.0;
            if (r < 1.0) { r = 1.0; }
            return Math.Sqrt(5.0 * (Math.Pow(r, 2.0 / 7.0) - 1.0));
        }

        /// <summary>马赫数 -> 指示空速 (m/s)。</summary>
        public static double CasFromMach(double mach, double staticPa)
        {
            if (mach < 0) { mach = 0; }
            double qc = staticPa * (Math.Pow(1.0 + K * mach * mach, Exp35) - 1.0);
            double r = Math.Pow(qc / Atmosphere.P0 + 1.0, 1.0 / Exp35) - 1.0;
            if (r < 0) { r = 0; }
            return Atmosphere.A0 * Math.Sqrt(r / K);
        }

        /// <summary>指示空速 -> 真空速 (m/s)。</summary>
        public static double CasToTas(double casMps, AtmoState atmo)
        {
            if (atmo == null) { return casMps; }
            double m = MachFromImpactPressure(ImpactPressureFromCas(casMps), atmo.PressurePa);
            return m * atmo.SpeedOfSoundMps;
        }

        /// <summary>真空速 -> 指示空速 (m/s)。</summary>
        public static double TasToCas(double tasMps, AtmoState atmo)
        {
            if (atmo == null) { return tasMps; }
            double m = tasMps / atmo.SpeedOfSoundMps;
            return CasFromMach(m, atmo.PressurePa);
        }

        /// <summary>指示空速 (kt) -> 真空速 (m/s)。</summary>
        public static double CasKtToTasMps(double casKt, AtmoState atmo)
        {
            return CasToTas(casKt * Const.KtToMps, atmo);
        }

        /// <summary>真空速 (m/s) -> 指示空速 (kt)。</summary>
        public static double TasMpsToCasKt(double tasMps, AtmoState atmo)
        {
            return TasToCas(tasMps, atmo) * Const.MpsToKt;
        }

        /// <summary>TAS/CAS 比值,用于快速判断当前位置两者差多少。</summary>
        public static double TasOverCas(AtmoState atmo)
        {
            if (atmo == null || atmo.Sigma <= 0) { return 1.0; }
            // 低速近似;高亚音速下可压性会让比值略小于 1/sqrt(sigma)
            return 1.0 / Math.Sqrt(atmo.Sigma);
        }
    }
}
