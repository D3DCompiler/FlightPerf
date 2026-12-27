using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FlightPerf.Core
{
    /// <summary>数值工具:插值、求根、积分、格式化。</summary>
    public static class MathUtil
    {
        public static double Clamp(double v, double lo, double hi)
        {
            if (v < lo) { return lo; }
            if (v > hi) { return hi; }
            return v;
        }

        public static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        /// <summary>线性插值查表。xs 必须严格升序。</summary>
        public static double Interp(double[] xs, double[] ys, double x)
        {
            if (xs == null || ys == null || xs.Length == 0 || xs.Length != ys.Length)
            {
                throw new ArgumentException("插值表无效");
            }
            if (xs.Length == 1) { return ys[0]; }
            if (x <= xs[0]) { return ys[0]; }
            if (x >= xs[xs.Length - 1]) { return ys[ys.Length - 1]; }
            int lo = 0;
            int hi = xs.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (xs[mid] <= x) { lo = mid; } else { hi = mid; }
            }
            double t = (x - xs[lo]) / (xs[hi] - xs[lo]);
            return ys[lo] + t * (ys[hi] - ys[lo]);
        }

        /// <summary>二分法求根,要求 f(lo) 与 f(hi) 异号。</summary>
        public static double Bisect(Func<double, double> f, double lo, double hi, double tol, int maxIter)
        {
            if (tol <= 0) { tol = 1e-9; }
            if (maxIter <= 0) { maxIter = 200; }
            double flo = f(lo);
            double fhi = f(hi);
            if (flo == 0) { return lo; }
            if (fhi == 0) { return hi; }
            if (flo * fhi > 0)
            {
                throw new InvalidOperationException("二分法区间端点同号,无法求根");
            }
            double a = lo;
            double b = hi;
            for (int i = 0; i < maxIter; i++)
            {
                double m = 0.5 * (a + b);
                double fm = f(m);
                if (Math.Abs(fm) < tol || (b - a) < tol)
                {
                    return m;
                }
                if (flo * fm <= 0) { b = m; fhi = fm; }
                else { a = m; flo = fm; }
            }
            return 0.5 * (a + b);
        }

        /// <summary>
        /// 在 [lo,hi] 上寻找使 f 取最小值的自变量(黄金分割搜索)。
        /// f 需为单峰函数。
        /// </summary>
        public static double GoldenMin(Func<double, double> f, double lo, double hi, double tol, int maxIter)
        {
            if (tol <= 0) { tol = 1e-6; }
            if (maxIter <= 0) { maxIter = 200; }
            const double phi = 0.6180339887498949;
            double a = lo;
            double b = hi;
            double c = b - phi * (b - a);
            double d = a + phi * (b - a);
            double fc = f(c);
            double fd = f(d);
            for (int i = 0; i < maxIter && (b - a) > tol; i++)
            {
                if (fc < fd)
                {
                    b = d; d = c; fd = fc;
                    c = b - phi * (b - a); fc = f(c);
                }
                else
                {
                    a = c; c = d; fc = fd;
                    d = a + phi * (b - a); fd = f(d);
                }
            }
            return 0.5 * (a + b);
        }

        /// <summary>
        /// 四阶龙格-库塔积分一步。dydx(x, y) 返回导数。
        /// </summary>
        public static double Rk4(Func<double, double, double> dydx, double x, double y, double h)
        {
            double k1 = dydx(x, y);
            double k2 = dydx(x + 0.5 * h, y + 0.5 * h * k1);
            double k3 = dydx(x + 0.5 * h, y + 0.5 * h * k2);
            double k4 = dydx(x + h, y + h * k3);
            return y + (h / 6.0) * (k1 + 2.0 * k2 + 2.0 * k3 + k4);
        }

        public static double DegToRad(double deg) { return deg * Math.PI / 180.0; }
        public static double RadToDeg(double rad) { return rad * 180.0 / Math.PI; }

        /// <summary>把角度规整到 [-180,180)。</summary>
        public static double NormalizeDeg(double deg)
        {
            double d = deg % 360.0;
            if (d >= 180.0) { d -= 360.0; }
            if (d < -180.0) { d += 360.0; }
            return d;
        }

        /// <summary>保留小数位格式化,消除 -0。</summary>
        public static string F(double v, int digits)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { return "—"; }
            if (Math.Abs(v) < Math.Pow(10, -digits) * 0.5) { v = 0.0; }
            return v.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public static string F0(double v) { return F(v, 0); }
        public static string F1(double v) { return F(v, 1); }
        public static string F2(double v) { return F(v, 2); }
        public static string F3(double v) { return F(v, 3); }
        public static string F4(double v) { return F(v, 4); }
        public static string F5(double v) { return F(v, 5); }
    }
}
