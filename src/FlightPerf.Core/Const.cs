using System;

namespace FlightPerf.Core
{
    /// <summary>
    /// 全局物理常数与单位换算常数。
    /// 约定:内核一律使用 SI 单位(kg / m / s / Pa / K),
    /// 只有在 <see cref="UnitProfile"/> 与界面层才做单位换算。
    /// </summary>
    public static class Const
    {
        /// <summary>标准重力加速度 (m/s^2)</summary>
        public const double G = 9.80665;

        /// <summary>1 英尺 = 0.3048 米(精确值)</summary>
        public const double FtToM = 0.3048;
        public const double MToFt = 1.0 / 0.3048;

        /// <summary>1 磅 = 0.45359237 千克(精确值)</summary>
        public const double LbToKg = 0.45359237;
        public const double KgToLb = 1.0 / 0.45359237;

        /// <summary>1 海里 = 1852 米(精确值)</summary>
        public const double NmToM = 1852.0;
        public const double MToNm = 1.0 / 1852.0;

        /// <summary>1 节 = 1 海里/小时</summary>
        public const double KtToMps = 1852.0 / 3600.0;
        public const double MpsToKt = 3600.0 / 1852.0;

        /// <summary>1 标准大气压 = 1013.25 hPa = 29.9213 inHg</summary>
        public const double HpaToPa = 100.0;
        public const double PaToHpa = 0.01;
        public const double InHgToPa = 3386.388640341;
        public const double PaToInHg = 1.0 / 3386.388640341;

        /// <summary>千克力 -> 牛顿</summary>
        public const double KgfToN = 9.80665;

        /// <summary>0 摄氏度对应的绝对温度</summary>
        public const double ZeroCInK = 273.15;

        public static double CtoK(double c) { return c + ZeroCInK; }
        public static double KtoC(double k) { return k - ZeroCInK; }

        /// <summary>米 -> 英尺</summary>
        public static double ToFt(double m) { return m * MToFt; }
        /// <summary>英尺 -> 米</summary>
        public static double ToM(double ft) { return ft * FtToM; }
        /// <summary>米/秒 -> 节</summary>
        public static double ToKt(double mps) { return mps * MpsToKt; }
        /// <summary>节 -> 米/秒</summary>
        public static double ToMps(double kt) { return kt * KtToMps; }
        /// <summary>千克 -> 磅</summary>
        public static double ToLb(double kg) { return kg * KgToLb; }
        /// <summary>磅 -> 千克</summary>
        public static double ToKg(double lb) { return lb * LbToKg; }
        /// <summary>帕 -> 百帕</summary>
        public static double ToHpa(double pa) { return pa * PaToHpa; }
    }
}
