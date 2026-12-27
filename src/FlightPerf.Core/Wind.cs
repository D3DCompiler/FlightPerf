using System;

namespace FlightPerf.Core
{
    /// <summary>风分量解算结果。</summary>
    public sealed class WindComponents
    {
        /// <summary>风向与跑道磁航向的夹角,(−180, 180]。0 表示纯顶风。</summary>
        public double AngleOffDeg;
        /// <summary>顶风分量为正,尾风分量为负。</summary>
        public double Headwind;
        /// <summary>侧风分量,右侧风为正、左侧风为负。</summary>
        public double Crosswind;
        /// <summary>输入的風速(用于校验与显示)。</summary>
        public double WindSpeed;
        /// <summary>侧风来向:"左" / "右" / "无"。</summary>
        public string SideLabel = "无";

        public bool IsTailwind { get { return Headwind < 0.0; } }

        /// <summary>顶风分量的绝对值。</summary>
        public double HeadwindMagnitude { get { return Math.Abs(Headwind); } }

        /// <summary>侧风分量的绝对值。</summary>
        public double CrosswindMagnitude { get { return Math.Abs(Crosswind); } }
    }

    /// <summary>
    /// 风三角解算:由跑道磁航向、风向、风速求顶风/尾风与侧风分量。
    ///
    /// 约定:
    ///   · 风向采用气象习惯,表示风**来自**的方位;
    ///   · 风向与跑道航向都用**磁方位**(与实际运行中 ATIS / 塔台报的风一致,
    ///     跑道编号本身也是磁方位);
    ///   · 夹角 Δ = 风向 − 跑道航向,规整到 (−180, 180];
    ///   · 顶风 = V·cosΔ(负值为尾风),侧风 = V·sinΔ(正值为右侧风)。
    /// </summary>
    public static class WindTriangle
    {
        /// <summary>纯顶风/尾风的判定阈值 (kt),小于该值认为无侧风。</summary>
        public const double CalmTolerance = 0.05;

        /// <summary>求风向相对跑道航向的夹角,(−180, 180]。</summary>
        public static double AngleOff(double runwayHeadingDeg, double windDirectionDeg)
        {
            return MathUtil.NormalizeDeg(windDirectionDeg - runwayHeadingDeg);
        }

        /// <summary>完整解算风分量。</summary>
        public static WindComponents Solve(double runwayHeadingDeg, double windDirectionDeg, double windSpeed)
        {
            WindComponents w = new WindComponents();
            w.WindSpeed = windSpeed;
            w.AngleOffDeg = AngleOff(runwayHeadingDeg, windDirectionDeg);
            double rad = MathUtil.DegToRad(w.AngleOffDeg);
            w.Headwind = windSpeed * Math.Cos(rad);
            w.Crosswind = windSpeed * Math.Sin(rad);
            if (Math.Abs(w.Crosswind) < CalmTolerance) { w.SideLabel = "无"; }
            else { w.SideLabel = w.Crosswind > 0 ? "右" : "左"; }
            return w;
        }

        /// <summary>顶风分量(正值为顶风,负值为尾风)。</summary>
        public static double HeadwindComponent(double runwayHeadingDeg, double windDirectionDeg, double windSpeed)
        {
            return windSpeed * Math.Cos(MathUtil.DegToRad(AngleOff(runwayHeadingDeg, windDirectionDeg)));
        }

        /// <summary>侧风分量(正值为右侧风)。</summary>
        public static double CrosswindComponent(double runwayHeadingDeg, double windDirectionDeg, double windSpeed)
        {
            return windSpeed * Math.Sin(MathUtil.DegToRad(AngleOff(runwayHeadingDeg, windDirectionDeg)));
        }

        /// <summary>
        /// 由跑道编号求磁航向,例如 27 → 270、09 → 090、36 → 360。
        /// </summary>
        public static double HeadingFromDesignator(int designator)
        {
            int d = designator % 36;
            if (d <= 0) { d += 36; }
            return d * 10.0;
        }

        /// <summary>由磁航向求最接近的跑道编号(1..36)。</summary>
        public static int DesignatorFromHeading(double headingDeg)
        {
            double h = MathUtil.NormalizeDeg(headingDeg);
            if (h <= 0) { h += 360.0; }
            int d = (int)Math.Round(h / 10.0);
            if (d == 0) { d = 36; }
            if (d > 36) { d = 36; }
            return d;
        }
    }
}
