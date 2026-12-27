using System;
using System.Globalization;

namespace FlightPerf.Core
{
    public enum UnitSystem
    {
        Metric = 0,
        Imperial = 1
    }

    public enum SpeedUnit
    {
        Knots = 0,
        Kmh = 1,
        Mps = 2
    }

    /// <summary>
    /// 显示单位方案。内核永远是 SI,本类只负责 SI &lt;-&gt; 显示值 的换算与单位文本。
    /// 换算方向:
    ///     display = si * Factor        (质量、长度、距离、速度、压力、燃油)
    ///     display = si * TempScale + TempOffset   (温度,仿射变换)
    /// 速度单位单独选择,因为航空界无论公制英制都用节。
    /// </summary>
    public sealed class UnitProfile
    {
        public UnitSystem System;
        public SpeedUnit Speed;

        public string Name;
        public bool Metric { get { return System == UnitSystem.Metric; } }

        // ---- 换算系数(SI -> 显示) ----
        public double MassFactor;       // kg  -> kg | lb
        public double LengthFactor;     // m   -> m  | ft
        public double DistanceFactor;   // m   -> km | NM
        public double AltitudeFactor;   // m   -> m  | ft
        public double SpeedFactor;      // m/s -> kt | km/h | m/s
        public double PressureFactor;   // Pa  -> hPa | inHg
        public double FuelFactor;       // kg  -> kg | lb
        public double TempScale;
        public double TempOffset;
        public double FuelVolumeFactor; // kg -> L | US gal (按密度换算,见方法)

        // ---- 单位文本 ----
        public string MassLabel;
        public string LengthLabel;
        public string DistanceLabel;
        public string AltitudeLabel;
        public string SpeedLabel;
        public string PressureLabel;
        public string FuelLabel;
        public string TempLabel;
        public string WindLabel;

        public static UnitProfile CreateMetric(SpeedUnit spd)
        {
            UnitProfile u = new UnitProfile();
            u.System = UnitSystem.Metric;
            u.Speed = spd;
            u.Name = "公制 (Metric)";
            u.MassFactor = 1.0;
            u.LengthFactor = 1.0;
            u.DistanceFactor = 0.001;              // m -> km
            u.AltitudeFactor = 1.0;
            u.PressureFactor = 0.01;               // Pa -> hPa
            u.FuelFactor = 1.0;
            u.TempScale = 1.0;
            u.TempOffset = 0.0;
            u.MassLabel = "kg";
            u.LengthLabel = "m";
            u.DistanceLabel = "km";
            u.AltitudeLabel = "m";
            u.PressureLabel = "hPa";
            u.FuelLabel = "kg";
            u.TempLabel = "°C";
            u.WindLabel = SpeedLabelFor(spd);
            u.SpeedFactor = SpeedFactorFor(spd);
            u.SpeedLabel = SpeedLabelFor(spd);
            return u;
        }

        public static UnitProfile CreateImperial(SpeedUnit spd)
        {
            UnitProfile u = new UnitProfile();
            u.System = UnitSystem.Imperial;
            u.Speed = spd;
            u.Name = "英制 (Imperial)";
            u.MassFactor = Const.KgToLb;
            u.LengthFactor = Const.MToFt;
            u.DistanceFactor = Const.MToNm;        // m -> NM
            u.AltitudeFactor = Const.MToFt;
            u.PressureFactor = Const.PaToInHg;
            u.FuelFactor = Const.KgToLb;
            u.TempScale = 1.8;
            u.TempOffset = 32.0;
            u.MassLabel = "lb";
            u.LengthLabel = "ft";
            u.DistanceLabel = "NM";
            u.AltitudeLabel = "ft";
            u.PressureLabel = "inHg";
            u.FuelLabel = "lb";
            u.TempLabel = "°F";
            u.WindLabel = SpeedLabelFor(spd);
            u.SpeedFactor = SpeedFactorFor(spd);
            u.SpeedLabel = SpeedLabelFor(spd);
            return u;
        }

        private static double SpeedFactorFor(SpeedUnit spd)
        {
            switch (spd)
            {
                case SpeedUnit.Kmh: return 3.6;
                case SpeedUnit.Mps: return 1.0;
                default: return Const.MpsToKt;
            }
        }

        private static string SpeedLabelFor(SpeedUnit spd)
        {
            switch (spd)
            {
                case SpeedUnit.Kmh: return "km/h";
                case SpeedUnit.Mps: return "m/s";
                default: return "kt";
            }
        }

        // ------------------------------------------------------------ 换算
        public double Mass(double kg) { return kg * MassFactor; }
        public double MassToSi(double v) { return v / MassFactor; }

        public double Length(double m) { return m * LengthFactor; }
        public double LengthToSi(double v) { return v / LengthFactor; }

        public double Distance(double m) { return m * DistanceFactor; }
        public double DistanceToSi(double v) { return v / DistanceFactor; }

        public double Altitude(double m) { return m * AltitudeFactor; }
        public double AltitudeToSi(double v) { return v / AltitudeFactor; }

        public double SpeedDisp(double mps) { return mps * SpeedFactor; }
        public double SpeedToSi(double v) { return v / SpeedFactor; }

        /// <summary>节 -> 显示速度单位(用于所有以节表述的 V 速度)。</summary>
        public double FromKt(double kt) { return Const.ToMps(kt) * SpeedFactor; }
        /// <summary>显示速度单位 -> 节。</summary>
        public double ToKt(double v) { return Const.ToKt(v / SpeedFactor); }

        public double Pressure(double pa) { return pa * PressureFactor; }
        public double PressureToSi(double v) { return v / PressureFactor; }

        public double Fuel(double kg) { return kg * FuelFactor; }
        public double FuelToSi(double v) { return v / FuelFactor; }

        public double Temp(double c) { return c * TempScale + TempOffset; }
        public double TempToSi(double v) { return (v - TempOffset) / TempScale; }

        /// <summary>燃油质量 -> 体积(升 或 美制加仑),需给定密度 kg/L。</summary>
        public double FuelVolume(double kg, double densityKgPerL)
        {
            if (densityKgPerL <= 0) { return 0.0; }
            double litres = kg / densityKgPerL;
            if (Metric) { return litres; }
            return litres / 3.785411784;   // 美制加仑
        }

        public string FuelVolumeLabel
        {
            get { return Metric ? "L" : "US gal"; }
        }

        public string VerticalSpeedLabel
        {
            get { return Metric ? "m/min" : "ft/min"; }
        }

        public double VerticalSpeed(double mps)
        {
            return Metric ? mps * 60.0 : mps * Const.MToFt * 60.0;
        }

        public string FuelFlowLabel
        {
            get { return Metric ? "kg/h" : "lb/h"; }
        }

        public string RangeLabel { get { return DistanceLabel; } }

        public string Describe()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0}  |  速度 {1}  |  质量 {2}  长度 {3}  距离 {4}  温度 {5}  气压 {6}",
                Name, SpeedLabel, MassLabel, LengthLabel, DistanceLabel, TempLabel, PressureLabel);
        }
    }
}
