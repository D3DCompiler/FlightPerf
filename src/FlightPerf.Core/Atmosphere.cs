using System;

namespace FlightPerf.Core
{
    /// <summary>
    /// 一次大气状态求解的完整结果。所有量均为 SI 单位。
    /// </summary>
    public sealed class AtmoState
    {
        /// <summary>机场标高(米)</summary>
        public double FieldElevationM;
        /// <summary>气压高度(米)</summary>
        public double PressureAltitudeM;
        /// <summary>密度高度(米)</summary>
        public double DensityAltitudeM;
        /// <summary>场面气压(帕)</summary>
        public double PressurePa;
        /// <summary>绝对温度(开)</summary>
        public double TemperatureK;
        /// <summary>外界温度(摄氏度)</summary>
        public double TemperatureC;
        /// <summary>空气密度(千克/立方米)</summary>
        public double DensityKgM3;
        /// <summary>声速(米/秒)</summary>
        public double SpeedOfSoundMps;
        /// <summary>密度比 rho/rho0</summary>
        public double Sigma;
        /// <summary>压力比 p/p0</summary>
        public double Delta;
        /// <summary>温度比 T/T0</summary>
        public double Theta;
        /// <summary>相对 ISA 的温度偏差(摄氏度)</summary>
        public double IsaDevC;

        public double PressureAltitudeFt { get { return PressureAltitudeM * Const.MToFt; } }
        public double DensityAltitudeFt { get { return DensityAltitudeM * Const.MToFt; } }
        public double FieldElevationFt { get { return FieldElevationM * Const.MToFt; } }

        /// <summary>给定真空速(m/s)对应的马赫数。</summary>
        public double Mach(double tasMps)
        {
            if (SpeedOfSoundMps <= 0) { return 0.0; }
            return tasMps / SpeedOfSoundMps;
        }

        /// <summary>给定马赫数对应的真空速(m/s)。</summary>
        public double TasFromMach(double mach)
        {
            return mach * SpeedOfSoundMps;
        }

        /// <summary>动压 q = 0.5 * rho * V^2 (帕)。</summary>
        public double DynamicPressure(double tasMps)
        {
            return 0.5 * DensityKgM3 * tasMps * tasMps;
        }

        public override string ToString()
        {
            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "PA {0:F0} ft / DA {1:F0} ft / {2:F1} C / rho {3:F4} kg/m3 / ISA{4}{5:F0}",
                PressureAltitudeFt, DensityAltitudeFt, TemperatureC, DensityKgM3,
                IsaDevC >= 0 ? "+" : "", IsaDevC);
        }
    }

    /// <summary>
    /// 国际标准大气(ISA)与实际大气换算。
    /// 采用 ICAO 标准大气:海平面 288.15 K、101325 Pa,
    /// 对流层温度梯度 -6.5 K/km,11 km 至 20 km 等温 216.65 K。
    /// </summary>
    public static class Atmosphere
    {
        public const double T0 = 288.15;
        public const double P0 = 101325.0;
        public const double Rho0 = 1.225;
        /// <summary>
        /// 海平面标准声速。必须由 sqrt(gamma*R*T0) 导出而非硬编码:
        /// 指示空速/真空速换算依赖 a0 与大气模型完全一致,
        /// 硬编码 340.294 会在海平面引入约 3e-8 的相对偏差,
        /// 使"海平面 CAS = TAS"不再严格成立。
        /// </summary>
        public static readonly double A0 = Math.Sqrt(Gamma * R * T0);
        /// <summary>对流层温度梯度 (K/m),负值表示随高度下降</summary>
        public const double LapseRate = -0.0065;
        public const double R = 287.05287;
        public const double Gamma = 1.4;
        public const double TropopauseM = 11000.0;
        public const double Stratosphere2M = 20000.0;
        /// <summary>ISA 对流层压力指数 -g/(L*R)</summary>
        public const double TropoExp = 5.2558797;
        /// <summary>密度关系指数 (-g/(L*R) - 1)</summary>
        public const double DensityExp = 4.2558797;

        /// <summary>ISA 温度 (K)。</summary>
        public static double IsaTemperature(double altM)
        {
            if (altM <= TropopauseM) { return T0 + LapseRate * altM; }
            if (altM <= Stratosphere2M) { return 216.65; }
            return 216.65 + 0.001 * (altM - Stratosphere2M);
        }

        /// <summary>ISA 温度 (摄氏度)。</summary>
        public static double IsaTempC(double altM)
        {
            return IsaTemperature(altM) - Const.ZeroCInK;
        }

        /// <summary>ISA 压力 (Pa)。</summary>
        public static double IsaPressure(double altM)
        {
            if (altM <= TropopauseM)
            {
                double theta = IsaTemperature(altM) / T0;
                return P0 * Math.Pow(theta, TropoExp);
            }
            double p11 = IsaPressure(TropopauseM);
            if (altM <= Stratosphere2M)
            {
                return p11 * Math.Exp(-Const.G * (altM - TropopauseM) / (R * 216.65));
            }
            double p20 = IsaPressure(Stratosphere2M);
            double t = IsaTemperature(altM);
            return p20 * Math.Pow(t / 216.65, -Const.G / (0.001 * R));
        }

        /// <summary>ISA 密度 (kg/m^3)。</summary>
        public static double IsaDensity(double altM)
        {
            double t = IsaTemperature(altM);
            return IsaPressure(altM) / (R * t);
        }

        /// <summary>ISA 声速 (m/s)。</summary>
        public static double IsaSoundSpeed(double altM)
        {
            return Math.Sqrt(Gamma * R * IsaTemperature(altM));
        }

        /// <summary>由压力反解气压高度 (m)。基于 ISA 关系。</summary>
        public static double PressureAltitudeFromPressure(double pPa)
        {
            if (pPa <= 0) { throw new ArgumentOutOfRangeException("pPa"); }
            // 对流层:p = P0 * theta^TropoExp,反解得 theta,再由 T = T0 + L*h 求 h
            double p11 = IsaPressure(TropopauseM);
            if (pPa >= p11)
            {
                return (T0 / LapseRate) * (Math.Pow(pPa / P0, 1.0 / TropoExp) - 1.0);
            }
            double p20 = IsaPressure(Stratosphere2M);
            if (pPa >= p20)
            {
                return TropopauseM - (R * 216.65 / Const.G) * Math.Log(pPa / p11);
            }
            double t = 216.65 * Math.Pow(pPa / p20, -0.001 * R / Const.G);
            return Stratosphere2M + (t - 216.65) / 0.001;
        }

        /// <summary>由密度反解密度高度 (m,ISA 意义下)。</summary>
        public static double DensityAltitudeFromDensity(double rho)
        {
            if (rho <= 0) { throw new ArgumentOutOfRangeException("rho"); }
            // rho/rho0 = theta^DensityExp,反解 theta 后由温度梯度求高度
            double theta = Math.Pow(rho / Rho0, 1.0 / DensityExp);
            double t = theta * T0;
            if (t >= 216.65)
            {
                return (t - T0) / LapseRate;
            }
            double rho11 = IsaDensity(TropopauseM);
            return TropopauseM - (R * 216.65 / Const.G) * Math.Log(rho / rho11);
        }

        /// <summary>完整 ISA 状态。</summary>
        public static AtmoState Isa(double altM)
        {
            AtmoState s = new AtmoState();
            s.FieldElevationM = altM;
            s.PressureAltitudeM = altM;
            s.DensityAltitudeM = altM;
            s.PressurePa = IsaPressure(altM);
            s.TemperatureK = IsaTemperature(altM);
            s.TemperatureC = s.TemperatureK - Const.ZeroCInK;
            s.DensityKgM3 = s.PressurePa / (R * s.TemperatureK);
            s.SpeedOfSoundMps = Math.Sqrt(Gamma * R * s.TemperatureK);
            s.Sigma = s.DensityKgM3 / Rho0;
            s.Delta = s.PressurePa / P0;
            s.Theta = s.TemperatureK / T0;
            s.IsaDevC = 0.0;
            return s;
        }

        /// <summary>
        /// 由机场标高、修正海压 QNH 与实际气温求真实大气状态。
        /// 气压高度按高度表定律反解;密度用理想气体状态方程直接计算,
        /// 因此密度高度自动包含了非标准温度的影响。
        /// </summary>
        /// <param name="elevM">机场标高 (m)</param>
        /// <param name="qnhHpa">修正海压 QNH (hPa)</param>
        /// <param name="oatC">外界温度 (摄氏度)</param>
        public static AtmoState FromStation(double elevM, double qnhHpa, double oatC)
        {
            if (qnhHpa <= 0) { throw new ArgumentOutOfRangeException("qnhHpa", "QNH 必须为正"); }
            double qnhPa = qnhHpa * Const.HpaToPa;
            // 场面气压 = 海平面气压按标准气压递减律折算到机场标高
            double pField = qnhPa * (IsaPressure(elevM) / P0);
            double tK = Const.CtoK(oatC);

            AtmoState s = new AtmoState();
            s.FieldElevationM = elevM;
            s.PressurePa = pField;
            s.TemperatureK = tK;
            s.TemperatureC = oatC;
            s.DensityKgM3 = pField / (R * tK);
            s.PressureAltitudeM = PressureAltitudeFromPressure(pField);
            s.DensityAltitudeM = DensityAltitudeFromDensity(s.DensityKgM3);
            s.SpeedOfSoundMps = Math.Sqrt(Gamma * R * tK);
            s.Sigma = s.DensityKgM3 / Rho0;
            s.Delta = pField / P0;
            s.Theta = tK / T0;
            s.IsaDevC = oatC - IsaTempC(s.PressureAltitudeM);
            return s;
        }

        /// <summary>ISA + 偏差温度下的状态(常用于巡航段)。</summary>
        public static AtmoState IsaPlus(double altM, double isaDevC)
        {
            AtmoState s = Isa(altM);
            s.TemperatureK = s.TemperatureK + isaDevC;
            s.TemperatureC = s.TemperatureK - Const.ZeroCInK;
            s.DensityKgM3 = s.PressurePa / (R * s.TemperatureK);
            s.SpeedOfSoundMps = Math.Sqrt(Gamma * R * s.TemperatureK);
            s.Sigma = s.DensityKgM3 / Rho0;
            s.Theta = s.TemperatureK / T0;
            s.IsaDevC = isaDevC;
            return s;
        }
    }
}
