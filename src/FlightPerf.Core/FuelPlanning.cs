using System;
using System.Collections.Generic;

namespace FlightPerf.Core
{
    /// <summary>燃油规划输入。</summary>
    public sealed class FuelInput
    {
        public Aircraft Ac;

        /// <summary>零油重量 (kg)。若为 0 则由 OEW + 业载计算。</summary>
        public double ZfwKg;
        /// <summary>业载 (kg),ZfwKg 为 0 时使用。</summary>
        public double PayloadKg;

        /// <summary>起飞可用燃油 (kg)。用于校核与剩余时间计算。</summary>
        public double TakeoffFuelKg;

        /// <summary>航段地面距离 (m)。</summary>
        public double RouteDistanceM = 1500.0 * Const.NmToM;

        public double CruiseAltFt = 35000.0;
        /// <summary>巡航马赫数,小于等于 0 时使用机型默认值。</summary>
        public double CruiseMach;
        /// <summary>
        /// 成本指数 (kg/min):时间成本与燃油成本之比。
        /// 小于 0 表示不使用经济速度;0 为最大航程速度;数值越大飞得越快。
        /// 仅当 <see cref="CruiseMach"/> 未指定时才生效。
        /// </summary>
        public double CostIndex = -1.0;
        /// <summary>航路平均风分量 (kt),正值为顶风。</summary>
        public double WindComponentKt;
        public double IsaDevC;

        public double ContingencyPercent = 5.0;
        public double AlternateDistanceM = 200.0 * Const.NmToM;
        public double AlternateAltFt = 15000.0;
        public double AlternateWindKt;
        /// <summary>最后储备燃油对应的等待时间 (min)。</summary>
        public double HoldMinutes = 30.0;

        public double ExtraFuelKg;
        public double TaxiOutMinutes = 12.0;
        public double TaxiInMinutes = 6.0;
        public bool IncludeApu = true;
        /// <summary>APU 地面运行时间 (min)。</summary>
        public double ApuMinutes = 20.0;
    }

    /// <summary>燃油分段明细。</summary>
    public sealed class FuelSegment
    {
        public string Name = "";
        public double FuelKg;
        public double TimeH;
        public double DistanceM;
    }

    /// <summary>燃油规划结果。</summary>
    public sealed class FuelResult
    {
        public double ZfwKg;
        public double TowKg;
        public double LdwKg;

        public List<FuelSegment> Segments = new List<FuelSegment>();

        public double TaxiOutFuelKg;
        public double TakeoffFuelKg;
        public double ClimbFuelKg;
        public double CruiseFuelKg;
        public double DescentFuelKg;
        public double ApproachFuelKg;
        public double TaxiInFuelKg;
        public double ApuFuelKg;

        /// <summary>航程燃油(起飞至着陆,含进近)。</summary>
        public double TripFuelKg;
        /// <summary>轮挡燃油(含地面滑行)。</summary>
        public double BlockFuelKg;

        public double ContingencyFuelKg;
        public double AlternateFuelKg;
        public double FinalReserveFuelKg;
        public double ExtraFuelKg;
        public double TotalFuelRequiredKg;
        public double RemainingFuelKg;
        public bool FuelSufficient;

        public double ClimbTimeH;
        public double CruiseTimeH;
        public double DescentTimeH;
        public double TripTimeH;
        public double BlockTimeH;

        public double ClimbDistanceM;
        public double CruiseDistanceM;
        public double DescentDistanceM;
        public double AirDistanceM;

        public double CruiseTasMps;
        public double CruiseGroundSpeedMps;
        public double CruiseWeightKg;
        public double CruiseLiftToDrag;
        public double CruiseFuelFlowKgPerH;
        public double CruiseSpecificRangeKgPerNm;

        /// <summary>按等待耗油率计算的剩余续航时间 (h)。</summary>
        public double EnduranceHoldH;
        /// <summary>按巡航耗油率计算的剩余续航时间 (h)。</summary>
        public double EnduranceCruiseH;
        /// <summary>按当前燃油可飞的最大航程 (m)。</summary>
        public double MaxRangeM;
        /// <summary>最佳巡航高度 (ft)。</summary>
        public double OptimumAltFt;
        /// <summary>抖振限制的最大巡航高度 (ft)。</summary>
        public double BuffetAltFt;
        /// <summary>实际可达的最高巡航高度 (ft),受爬升能力限制。</summary>
        public double AchievableAltFt;

        public bool CruiseAltReachable = true;

        // ---- 成本指数 ----
        /// <summary>本次计算使用的成本指数 (kg/min),小于 0 表示未使用经济速度。</summary>
        public double CostIndex = -1.0;
        /// <summary>由成本指数解出的经济巡航马赫数</summary>
        public double EconMach;
        /// <summary>最大航程速度对应的马赫数 (CI = 0)</summary>
        public double MrcMach;
        /// <summary>速度包线上限对应的马赫数 (CI → ∞)</summary>
        public double MaxSpeedMach;
        /// <summary>本次计算实际使用的巡航马赫数</summary>
        public double CruiseMachUsed;
        /// <summary>巡航马赫是否由成本指数解出</summary>
        public bool EconMachSolved;

        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// 燃油、航程与续航计算。
    /// 爬升段按速度计划逐步积分剩余推力求爬升率;
    /// 巡航段用布雷盖(Breguet)公式对重量做数值积分,升阻比随重量变化;
    /// 下降段与等待段采用机型标定的耗油率。
    /// </summary>
    public static class FuelCalculator
    {
        public const double ClimbStartAltFt = 1500.0;
        public const double DescentEndAltFt = 1500.0;
        public const double ClimbStepFt = 500.0;

        // ================================================================ 大气与速度
        private static double TasFromIasKt(double iasKt, AtmoState atmo)
        {
            if (atmo.Sigma <= 0) { return 0.0; }
            return iasKt * Const.KtToMps / Math.Sqrt(atmo.Sigma);
        }

        /// <summary>爬升速度计划:低空 250 kt,其后按机型爬升表速,超过交叉高度后按马赫数。</summary>
        public static double ClimbTasMps(Aircraft ac, AtmoState atmo)
        {
            double ias = atmo.PressureAltitudeFt < 10000.0 ? Math.Min(250.0, ac.ClimbIasKt) : ac.ClimbIasKt;
            double tasIas = TasFromIasKt(ias, atmo);
            double tasMach = ac.ClimbMach * atmo.SpeedOfSoundMps;
            return Math.Min(tasIas, tasMach);
        }

        public static double CruiseTasMps(Aircraft ac, AtmoState atmo, double mach)
        {
            if (mach <= 0) { mach = ac.CruiseMach; }
            return mach * atmo.SpeedOfSoundMps;
        }

        // ================================================================ 阻力
        public static double CruiseDragN(Aircraft ac, AtmoState atmo, double tasMps, double weightN)
        {
            double q = 0.5 * atmo.DensityKgM3 * tasMps * tasMps;
            double cl = weightN / (q * ac.WingAreaM2);
            double k = Aero.InducedK(ac, ac.OswaldEClean);
            double cd = ac.Cd0Clean * ac.CruiseCd0Factor * MachDragFactor(ac, atmo, tasMps) + k * cl * cl;
            return q * ac.WingAreaM2 * cd;
        }

        /// <summary>
        /// 压缩性阻力修正:马赫数超过巡航马赫后型阻随马赫数平方增大,
        /// 到 Mmo 处增加 MachDragRiseFactor 倍。低于巡航马赫时取 1。
        /// 这一项让"经济速度"有意义 —— 否则飞得越快阻力越小,最优解永远是速度上限。
        /// </summary>
        public static double MachDragFactor(Aircraft ac, AtmoState atmo, double tasMps)
        {
            if (atmo.SpeedOfSoundMps <= 0) { return 1.0; }
            double m = tasMps / atmo.SpeedOfSoundMps;
            double m0 = ac.CruiseMach > 0 ? ac.CruiseMach : 0.78;
            double mmax = ac.Mmo > m0 + 0.02 ? ac.Mmo : m0 + 0.06;
            if (m <= m0) { return 1.0; }
            double t = (m - m0) / (mmax - m0);
            return 1.0 + ac.MachDragRiseFactor * t * t;
        }        public static double CruiseCl(Aircraft ac, AtmoState atmo, double tasMps, double weightN)
        {
            double q = 0.5 * atmo.DensityKgM3 * tasMps * tasMps;
            if (q <= 0) { return 0.0; }
            return weightN / (q * ac.WingAreaM2);
        }

        public static double CruiseLiftToDrag(Aircraft ac, AtmoState atmo, double tasMps, double weightN)
        {
            double q = 0.5 * atmo.DensityKgM3 * tasMps * tasMps;
            double cl = weightN / (q * ac.WingAreaM2);
            double k = Aero.InducedK(ac, ac.OswaldEClean);
            double cd = ac.Cd0Clean * ac.CruiseCd0Factor * MachDragFactor(ac, atmo, tasMps) + k * cl * cl;
            if (cd <= 0) { return 0.0; }
            return cl / cd;
        }

        // ================================================================ 爬升
        /// <summary>
        /// 爬升率模型:ROC(h,W) = ROC0 * (Wref / W) * (1 - h / Hceil)^exp。
        /// ROC0 与 Hceil 取自机型公开爬升数据标定。
        /// </summary>
        public static double ClimbRocFpm(Aircraft ac, double weightKg, double altFt)
        {
            double refW = ac.ClimbRocRefWeightKg > 0 ? ac.ClimbRocRefWeightKg : ac.MtowKg * 0.85;
            double wf = refW / Math.Max(1000.0, weightKg);
            double hf = 1.0 - altFt / Math.Max(1000.0, ac.ClimbCeilingFt);
            if (hf <= 0.0) { return 0.0; }
            return ac.ClimbRocSeaLevelFpm * wf * Math.Pow(hf, ac.ClimbRocExponent);
        }

        /// <summary>
        /// 爬升段积分。从起始高度按速度计划爬升到目标高度,
        /// 每段所需推力 = 阻力 + W*ROC/V,由此得到该段耗油。
        /// 返回实际可达高度(受爬升率下限与升限限制)。
        /// </summary>
        public static double ClimbProfile(Aircraft ac, double weightStartKg, double targetAltFt, double isaDevC,
                                          out double fuelKg, out double timeH, out double distanceM, out double endWeightKg)
        {
            fuelKg = 0.0; timeH = 0.0; distanceM = 0.0;
            double w = weightStartKg;
            double alt = ClimbStartAltFt;
            double reachable = ClimbStartAltFt;
            int guard = 0;
            while (alt < targetAltFt - 1.0 && guard < 400)
            {
                guard++;
                double step = Math.Min(ClimbStepFt, targetAltFt - alt);
                double altMid = alt + 0.5 * step;
                AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altMid), isaDevC);
                double tas = ClimbTasMps(ac, atmo);
                if (tas < 10.0) { break; }
                double rocFpm = ClimbRocFpm(ac, w, altMid);
                if (rocFpm < 100.0) { break; }
                double rocMps = rocFpm * Const.FtToM / 60.0;
                double dhM = Const.ToM(step);
                double dt = dhM / rocMps;
                if (dt > 3600.0) { break; }

                double wN = w * Const.G;
                double drag = CruiseDragN(ac, atmo, tas, wN);
                double thrust = drag + wN * rocMps / tas;
                double ff = ac.CruiseSfc * ac.ClimbSfcFactor * thrust;   // kg/h
                double burn = ff * dt / 3600.0;
                w -= burn;
                fuelKg += burn;
                timeH += dt / 3600.0;
                distanceM += tas * dt;
                alt += step;
                reachable = alt;
            }
            endWeightKg = w;
            return reachable;
        }

        /// <summary>判断能否爬升到给定高度,并给出该高度的爬升率。</summary>
        public static bool CanReachAltitude(Aircraft ac, double weightKg, double altFt, double isaDevC, out double rocAtTargetFpm)
        {
            rocAtTargetFpm = ClimbRocFpm(ac, weightKg, altFt);
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altFt), isaDevC);
            double tas = ClimbTasMps(ac, atmo);
            double cl = CruiseCl(ac, atmo, tas, weightKg * Const.G);
            return rocAtTargetFpm >= 100.0 && cl <= ac.ClMaxCruise * 1.05 && altFt <= ac.MaxAltFt;
        }

        // ================================================================ 等待
        /// <summary>
        /// 等待耗油率 (kg/h)。按等待速度下的配平阻力乘以耗油率计算,
        /// 若机型数据给出了参考值(holdFuelFlow &gt; 0)则优先使用参考值。
        /// </summary>
        public static double HoldFuelFlow(Aircraft ac, double weightKg, double altFt)
        {
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altFt), 0.0);
            double tas = TasFromIasKt(ac.HoldIasKt, atmo);
            if (tas < 10.0) { return 0.0; }
            double drag = CruiseDragN(ac, atmo, tas, Math.Max(1.0, weightKg) * Const.G);
            return ac.CruiseSfc * drag;
        }

        /// <summary>等待耗油率(含机型数据覆盖)。</summary>
        public static double HoldFlow(Aircraft ac, double weightKg)
        {
            if (ac.HoldFuelFlowKgPerH > 1.0) { return ac.HoldFuelFlowKgPerH; }
            return HoldFuelFlow(ac, weightKg, ac.HoldAltFt);
        }

        // ================================================================ 巡航
        /// <summary>
        /// 巡航段耗油。按恒定高度/马赫飞行给定时间,重量逐步下降。
        /// dW/dt = -g * SFC * D,其中 D = W / (L/D)。
        /// </summary>
        public static double CruiseBurn(Aircraft ac, double weightStartKg, double altFt, double mach, double isaDevC,
                                        double timeH, out double endWeightKg, out double avgLd, out double avgFlowKgPerH,
                                        out double tasMps)
        {
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altFt), isaDevC);
            tasMps = CruiseTasMps(ac, atmo, mach);
            double c = ac.CruiseSfc / 3600.0;      // kg/(N*s)
            double w = weightStartKg;
            int steps = 80;
            double dt = timeH / steps;
            double ldSum = 0.0;
            double flowSum = 0.0;
            for (int i = 0; i < steps; i++)
            {
                double ld = CruiseLiftToDrag(ac, atmo, tasMps, w * Const.G);
                if (ld < 1.0) { ld = 1.0; }
                double t = (w * Const.G) / ld;
                double dm = c * t * (dt * 3600.0);
                w -= dm;
                if (w < 1.0) { break; }
                ldSum += ld;
                flowSum += c * t * 3600.0;
            }
            endWeightKg = w;
            avgLd = ldSum / steps;
            avgFlowKgPerH = flowSum / steps;
            return weightStartKg - w;
        }

        /// <summary>求完成给定地面距离所需的巡航时间 (h)。</summary>
        public static double CruiseTimeForGroundDistance(double groundDistanceM, double tasMps, double windMps)
        {
            double gs = tasMps - windMps;
            if (gs < 30.0) { gs = 30.0; }
            return groundDistanceM / gs / 3600.0;
        }

        // ================================================================ 下降
        public static double DescentProfile(Aircraft ac, double altFromFt, double altToFt,
                                            out double timeH, out double distanceM)
        {
            double dhFt = Math.Max(0.0, altFromFt - altToFt);
            double rate = Math.Max(500.0, ac.DescentRateFpm);
            timeH = dhFt / rate / 60.0;
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(0.5 * (altFromFt + altToFt)), 0.0);
            double tas = Math.Min(TasFromIasKt(ac.DescentIasKt, atmo), ac.DescentMach * atmo.SpeedOfSoundMps);
            distanceM = tas * timeH * 3600.0;
            return ac.DescentFuelFlowKgPerH * timeH;
        }

        // ================================================================ 最佳高度
        /// <summary>最大升阻比对应的高度。</summary>
        public static double OptimumAltitudeFt(Aircraft ac, double weightKg, double mach, double isaDevC)
        {
            double best = 0.0;
            double bestLd = -1.0;
            for (double alt = 5000.0; alt <= ac.MaxAltFt; alt += 500.0)
            {
                AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(alt), isaDevC);
                double tas = CruiseTasMps(ac, atmo, mach);
                double cl = CruiseCl(ac, atmo, tas, weightKg * Const.G);
                if (cl > ac.ClMaxCruise) { continue; }
                double ld = CruiseLiftToDrag(ac, atmo, tas, weightKg * Const.G);
                if (ld > bestLd) { bestLd = ld; best = alt; }
            }
            return best;
        }

        /// <summary>抖振限制的巡航高度上限。</summary>
        public static double BuffetAltitudeFt(Aircraft ac, double weightKg, double mach, double isaDevC)
        {
            double last = 0.0;
            for (double alt = 5000.0; alt <= ac.MaxAltFt; alt += 500.0)
            {
                AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(alt), isaDevC);
                double tas = CruiseTasMps(ac, atmo, mach);
                double cl = CruiseCl(ac, atmo, tas, weightKg * Const.G);
                if (cl <= ac.ClMaxCruise) { last = alt; }
                else { break; }
            }
            return last;
        }

        // ================================================================ 主入口
        /// <summary>
        /// 由成本指数求经济巡航马赫。
        ///
        /// CI 是"时间成本 / 燃油成本",单位 kg/min。给定 CI 时,每海里的总代价为
        ///     J = 耗油/NM + CI × 时间/NM
        /// 其中 时间/NM = 60/地速 (min),耗油/NM = 油耗率/地速,于是
        ///     J = (油耗率 + 60·CI) / 地速
        /// 所以最小化 J 等价于最大化 地速 /(油耗率 + 60·CI)。
        ///
        /// 两个端点自然成立,与 767 FCOM 的说明一致:
        ///     CI = 0    → 最大化 地速/油耗率,即最大航程速度(MRC)
        ///     CI → ∞   → 最大化 地速,即速度包线上限
        /// </summary>
        public static void EconMach(Aircraft ac, double weightKg, double altFt, double isaDevC,
                                    double windKt, double costIndex,
                                    out double econMach, out double mrcMach, out double maxMach)
        {
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altFt), isaDevC);
            double weightN = Math.Max(1.0, weightKg) * Const.G;

            double lo = 0.60;
            double hi = Math.Min(0.90, ac.Mmo > 0 ? ac.Mmo - 0.01 : 0.89);
            if (hi <= lo) { hi = lo + 0.02; }

            double bestEcon = lo, bestEconScore = double.NegativeInfinity;
            double bestMrcMach = lo, bestMrcScore = double.NegativeInfinity;
            double bestGs = -1.0;

            const double step = 0.002;
            for (double m = lo; m <= hi + 1e-9; m += step)
            {
                double tas = CruiseTasMps(ac, atmo, m);
                double gsMs = tas + windKt * Const.KtToMps;
                if (gsMs < 20.0) { continue; }
                double gsKt = gsMs / Const.KtToMps;

                double drag = CruiseDragN(ac, atmo, tas, weightN);
                double ff = ac.CruiseSfc * drag;          // kg/h
                if (ff <= 1.0) { continue; }

                // 经济速度:最大化 地速(kt) /(油耗 + 60·CI)
                double denom = ff + 60.0 * Math.Max(0.0, costIndex);
                double score = gsKt / denom;
                if (score > bestEconScore) { bestEconScore = score; bestEcon = m; }

                // 最大航程速度:最大化 地速/油耗
                double mrcScore = gsKt / ff;
                if (mrcScore > bestMrcScore) { bestMrcScore = mrcScore; bestMrcMach = m; }

                if (gsKt > bestGs) { bestGs = gsKt; }
            }

            econMach = bestEcon;
            mrcMach = bestMrcMach;
            maxMach = hi;
        }

        public static FuelResult Compute(FuelInput inp)
        {
            if (inp == null) { throw new ArgumentNullException("inp"); }
            Aircraft ac = inp.Ac;
            if (ac == null) { throw new ArgumentException("未指定机型"); }

            FuelResult r = new FuelResult();
            double zfw = inp.ZfwKg > 0 ? inp.ZfwKg : ac.OewKg + Math.Max(0.0, inp.PayloadKg);
            if (zfw < ac.OewKg) { zfw = ac.OewKg; }
            r.ZfwKg = zfw;
            if (zfw > ac.MzfwKg)
            {
                r.Warnings.Add("零油重量超过最大零油重量 MZFW (" + MathUtil.F0(ac.MzfwKg) + " kg)。");
            }

            double mach = inp.CruiseMach > 0 ? inp.CruiseMach : ac.CruiseMach;
            double altFt = inp.CruiseAltFt > 0 ? inp.CruiseAltFt : ac.InitialCruiseAltFt;

            // ---- 成本指数:CI 决定经济巡航马赫 ----
            // CI 定义为"时间成本 / 燃油成本",单位 kg/min。给定 CI 时,每海里总代价为
            //     J = 耗油/NM + CI × 时间/NM = (FF + 60·CI) / 地速
            // 所以令 J 最小 ⇔ 令 地速 /(FF + 60·CI) 最大。
            // CI = 0 时退化为"最大航程",CI → ∞ 时退化为"最大速度",与 FCOM 的定义一致。
            // 只有用户显式给了马赫数时才忽略 CI。
            r.CostIndex = inp.CostIndex;
            if (inp.CruiseMach <= 0 && inp.CostIndex >= 0)
            {
                double ciMach, ciMrc, ciMax;
                EconMach(ac, zfw + r.TaxiOutFuelKg + r.TakeoffFuelKg + ac.MtowKg * 0.12,
                         altFt, inp.IsaDevC, inp.WindComponentKt, inp.CostIndex,
                         out ciMach, out ciMrc, out ciMax);
                mach = ciMach;
                r.EconMach = ciMach;
                r.MrcMach = ciMrc;
                r.MaxSpeedMach = ciMax;
                r.EconMachSolved = true;
            }

            // ---- 地面段 ----
            r.ApuFuelKg = inp.IncludeApu ? ac.ApuFuelFlowKgPerH * inp.ApuMinutes / 60.0 : 0.0;
            r.TaxiOutFuelKg = ac.TaxiFuelFlowKgPerH * inp.TaxiOutMinutes / 60.0;
            r.TaxiInFuelKg = ac.TaxiFuelFlowKgPerH * inp.TaxiInMinutes / 60.0;
            r.TakeoffFuelKg = ac.TakeoffFuelKg;
            r.ApproachFuelKg = ac.ApproachFuelKg;

            // ---- 航程燃油迭代 ----
            // 未知量:航程燃油。重量影响耗油,耗油影响重量,采用不动点迭代。
            double tripGuess = ac.MtowKg * 0.12;
            double climbFuel = 0, cruiseFuel = 0, descentFuel = 0;
            double climbTime = 0, cruiseTime = 0, descentTime = 0;
            double climbDist = 0, cruiseDist = 0, descentDist = 0;
            double tow = zfw, ldw = zfw;
            double cruiseLd = 0, cruiseFlow = 0, cruiseTas = 0, cruiseWeight = 0;
            double achievableAlt = ClimbStartAltFt;

            for (int iter = 0; iter < 40; iter++)
            {
                tow = zfw + r.TaxiOutFuelKg + r.TakeoffFuelKg + tripGuess;
                double wAfterClimb;
                achievableAlt = ClimbProfile(ac, tow, altFt, inp.IsaDevC,
                                             out climbFuel, out climbTime, out climbDist, out wAfterClimb);

                double wAfterApproach = wAfterClimb - r.ApproachFuelKg;
                double descentStart = wAfterApproach + ac.DescentFuelFlowKgPerH * 0.0;
                descentFuel = DescentProfile(ac, achievableAlt, DescentEndAltFt, out descentTime, out descentDist);

                // 巡航段:航路距离 - 爬升 - 下降
                cruiseDist = Math.Max(0.0, inp.RouteDistanceM - climbDist - descentDist);
                // 巡航真空速必须按巡航高度的声速计算,不能用中间高度
                AtmoState cruiseAtmo = Atmosphere.IsaPlus(Const.ToM(achievableAlt), inp.IsaDevC);
                cruiseTas = CruiseTasMps(ac, cruiseAtmo, mach);
                cruiseTime = CruiseTimeForGroundDistance(cruiseDist, cruiseTas, inp.WindComponentKt * Const.KtToMps);
                cruiseWeight = 0.5 * (wAfterClimb + wAfterApproach);
                double wEnd;
                cruiseFuel = CruiseBurn(ac, wAfterClimb, achievableAlt, mach, inp.IsaDevC, cruiseTime,
                                        out wEnd, out cruiseLd, out cruiseFlow, out cruiseTas);
                double trip = r.TakeoffFuelKg + climbFuel + cruiseFuel + descentFuel + r.ApproachFuelKg;
                if (Math.Abs(trip - tripGuess) < 0.5)
                {
                    tripGuess = trip;
                    break;
                }
                tripGuess = trip;
            }

            tow = zfw + r.TaxiOutFuelKg + r.TakeoffFuelKg + tripGuess;
            ldw = tow - tripGuess;
            r.TowKg = tow;
            r.LdwKg = ldw;

            r.ClimbFuelKg = climbFuel;
            r.CruiseFuelKg = cruiseFuel;
            r.DescentFuelKg = descentFuel;
            r.ClimbTimeH = climbTime;
            r.CruiseTimeH = cruiseTime;
            r.DescentTimeH = descentTime;
            r.ClimbDistanceM = climbDist;
            r.CruiseDistanceM = cruiseDist;
            r.DescentDistanceM = descentDist;
            r.AirDistanceM = climbDist + cruiseDist + descentDist;
            r.CruiseTasMps = cruiseTas;
            r.CruiseGroundSpeedMps = cruiseTas - inp.WindComponentKt * Const.KtToMps;
            r.CruiseWeightKg = cruiseWeight;
            r.CruiseLiftToDrag = cruiseLd;
            r.CruiseMachUsed = mach;
            r.CruiseFuelFlowKgPerH = cruiseFlow;
            r.AchievableAltFt = achievableAlt;
            if (achievableAlt < altFt - 100.0)
            {
                r.CruiseAltReachable = false;
                r.Warnings.Add("按该重量无法爬升到请求的巡航高度 " + MathUtil.F0(altFt) +
                               " ft,实际可达约 " + MathUtil.F0(achievableAlt) + " ft。");
            }

            r.TripFuelKg = r.TakeoffFuelKg + climbFuel + cruiseFuel + descentFuel + r.ApproachFuelKg;
            r.BlockFuelKg = r.TaxiOutFuelKg + r.TripFuelKg + r.TaxiInFuelKg;

            // ---- 储备 ----
            double holdFlow = HoldFlow(ac, ldw);
            r.ContingencyFuelKg = r.TripFuelKg * inp.ContingencyPercent / 100.0;
            r.AlternateFuelKg = AlternateFuel(ac, ldw, inp);
            r.FinalReserveFuelKg = holdFlow * inp.HoldMinutes / 60.0;
            r.ExtraFuelKg = Math.Max(0.0, inp.ExtraFuelKg);
            r.TotalFuelRequiredKg = r.BlockFuelKg + r.ContingencyFuelKg + r.AlternateFuelKg
                                    + r.FinalReserveFuelKg + r.ExtraFuelKg + r.ApuFuelKg;

            // ---- 时间 ----
            r.TripTimeH = climbTime + cruiseTime + descentTime;
            r.BlockTimeH = r.TripTimeH + (inp.TaxiOutMinutes + inp.TaxiInMinutes) / 60.0;

            // ---- 明细表 ----
            AddSeg(r, "APU 地面", r.ApuFuelKg, inp.IncludeApu ? inp.ApuMinutes / 60.0 : 0.0, 0.0);
            AddSeg(r, "滑出", r.TaxiOutFuelKg, inp.TaxiOutMinutes / 60.0, 0.0);
            AddSeg(r, "起飞", r.TakeoffFuelKg, 0.0, 0.0);
            AddSeg(r, "爬升", climbFuel, climbTime, climbDist);
            AddSeg(r, "巡航", cruiseFuel, cruiseTime, cruiseDist);
            AddSeg(r, "下降", descentFuel, descentTime, descentDist);
            AddSeg(r, "进近着陆", r.ApproachFuelKg, 0.0, 0.0);
            AddSeg(r, "滑入", r.TaxiInFuelKg, inp.TaxiInMinutes / 60.0, 0.0);
            AddSeg(r, "航路备份 (5%)", r.ContingencyFuelKg, 0.0, 0.0);
            AddSeg(r, "备降场", r.AlternateFuelKg, 0.0, inp.AlternateDistanceM);
            AddSeg(r, "最后储备", r.FinalReserveFuelKg, inp.HoldMinutes / 60.0, 0.0);
            if (r.ExtraFuelKg > 0) { AddSeg(r, "额外燃油", r.ExtraFuelKg, 0.0, 0.0); }

            // ---- 特定航程 ----
            if (cruiseDist > 1.0)
            {
                r.CruiseSpecificRangeKgPerNm = cruiseFuel / (cruiseDist * Const.MToNm);
            }

            // ---- 剩余燃油与续航 ----
            if (inp.TakeoffFuelKg > 0)
            {
                r.RemainingFuelKg = inp.TakeoffFuelKg - r.TotalFuelRequiredKg;
                r.FuelSufficient = r.RemainingFuelKg >= 0;
                if (!r.FuelSufficient)
                {
                    r.Warnings.Add("起飞油量不足:需要 " + MathUtil.F0(r.TotalFuelRequiredKg) +
                                   " kg,实际 " + MathUtil.F0(inp.TakeoffFuelKg) + " kg。");
                }
                if (inp.TakeoffFuelKg > ac.MaxFuelKg)
                {
                    r.Warnings.Add("起飞油量超过机型最大燃油容量 " + MathUtil.F0(ac.MaxFuelKg) + " kg。");
                }
                double usable = Math.Max(0.0, inp.TakeoffFuelKg - r.BlockFuelKg - r.ContingencyFuelKg);
                r.EnduranceHoldH = holdFlow > 1.0 ? usable / holdFlow : 0.0;
                double cruiseFlowNow = cruiseFlow > 1.0 ? cruiseFlow : ac.CruiseSfc * cruiseWeight * Const.G / 15.0;
                r.EnduranceCruiseH = cruiseFlowNow > 1.0 ? usable / cruiseFlowNow : 0.0;
                r.MaxRangeM = MaxRange(ac, zfw, inp.TakeoffFuelKg - r.TaxiOutFuelKg, altFt, mach,
                                       inp.IsaDevC, inp.WindComponentKt);
            }
            else
            {
                r.RemainingFuelKg = double.NaN;
                r.EnduranceHoldH = double.NaN;
                r.EnduranceCruiseH = double.NaN;
                r.MaxRangeM = double.NaN;
            }

            r.OptimumAltFt = OptimumAltitudeFt(ac, r.LdwKg > 0 ? r.LdwKg : zfw, mach, inp.IsaDevC);
            r.BuffetAltFt = BuffetAltitudeFt(ac, r.TowKg, mach, inp.IsaDevC);

            if (r.TowKg > ac.MtowKg)
            {
                r.Warnings.Add("起飞重量超过最大起飞重量 MTOW (" + MathUtil.F0(ac.MtowKg) + " kg)。");
            }
            if (r.LdwKg > ac.MlwKg)
            {
                r.Warnings.Add("着陆重量超过最大着陆重量 MLW (" + MathUtil.F0(ac.MlwKg) + " kg)。");
            }
            return r;
        }

        private static void AddSeg(FuelResult r, string name, double fuel, double timeH, double distM)
        {
            FuelSegment s = new FuelSegment();
            s.Name = name;
            s.FuelKg = fuel;
            s.TimeH = timeH;
            s.DistanceM = distM;
            r.Segments.Add(s);
        }

        /// <summary>备降燃油:从目的地爬升到备降巡航高度、飞往备降场、下降。</summary>
        public static double AlternateFuel(Aircraft ac, double weightAtDestinationKg, FuelInput inp)
        {
            if (inp.AlternateDistanceM <= 0) { return 0.0; }
            double w = weightAtDestinationKg;
            double cf, ct, cd, we;
            ClimbProfile(ac, w, inp.AlternateAltFt, inp.IsaDevC, out cf, out ct, out cd, out we);
            w = we;
            double df, dt, dd;
            df = DescentProfile(ac, inp.AlternateAltFt, DescentEndAltFt, out dt, out dd);
            double cruiseDist = Math.Max(0.0, inp.AlternateDistanceM - cd - dd);
            double mach = ac.CruiseMach * 0.92;
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(inp.AlternateAltFt), inp.IsaDevC);
            double tas = CruiseTasMps(ac, atmo, mach);
            double timeH = CruiseTimeForGroundDistance(cruiseDist, tas, inp.AlternateWindKt * Const.KtToMps);
            double wEnd, ld, flow, tasOut;
            double burn = CruiseBurn(ac, w, inp.AlternateAltFt, mach, inp.IsaDevC, timeH,
                                     out wEnd, out ld, out flow, out tasOut);
            return cf + burn + df + ac.ApproachFuelKg;
        }

        /// <summary>
        /// 给定可用燃油可飞的最大航程(地面距离)。
        /// 采用二分:航程越大耗油越多,单调。
        /// </summary>
        public static double MaxRange(Aircraft ac, double zfwKg, double availableFuelKg,
                                      double altFt, double mach, double isaDevC, double windKt)
        {
            if (availableFuelKg <= 0) { return 0.0; }
            if (altFt <= 0) { altFt = ac.InitialCruiseAltFt; }
            if (mach <= 0) { mach = ac.CruiseMach; }

            Func<double, double> used = delegate(double distM)
            {
                FuelInput fi = new FuelInput();
                fi.Ac = ac;
                fi.ZfwKg = zfwKg;
                fi.RouteDistanceM = distM;
                fi.CruiseAltFt = altFt;
                fi.CruiseMach = mach;
                fi.WindComponentKt = windKt;
                fi.IsaDevC = isaDevC;
                fi.TaxiOutMinutes = 0; fi.TaxiInMinutes = 0; fi.IncludeApu = false;
                fi.ContingencyPercent = 0; fi.AlternateDistanceM = 0; fi.HoldMinutes = 0;
                fi.ExtraFuelKg = 0;
                FuelResult rr = Compute(fi);
                return rr.TripFuelKg;
            };

            double lo = 0.0;
            double hi = 20000.0 * Const.NmToM;
            if (used(hi) < availableFuelKg) { return hi; }
            for (int i = 0; i < 40; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (used(mid) <= availableFuelKg) { lo = mid; } else { hi = mid; }
            }
            return lo;
        }

        /// <summary>
        /// 剩余燃油续航查询:给定剩余油量与当前重量,返回可继续飞行的时间与距离。
        /// </summary>
        public static void RemainingEndurance(Aircraft ac, double fuelKg, double currentWeightKg,
                                              double altFt, double mach, double isaDevC,
                                              out double holdHours, out double cruiseHours, out double rangeM)
        {
            holdHours = 0.0;
            double hf = HoldFlow(ac, currentWeightKg);
            if (hf > 1.0) { holdHours = fuelKg / hf; }
            if (altFt <= 0) { altFt = ac.InitialCruiseAltFt; }
            AtmoState atmo = Atmosphere.IsaPlus(Const.ToM(altFt), isaDevC);
            double tas = CruiseTasMps(ac, atmo, mach > 0 ? mach : ac.CruiseMach);
            double ld = CruiseLiftToDrag(ac, atmo, tas, currentWeightKg * Const.G);
            double thrust = ld > 0.5 ? currentWeightKg * Const.G / ld : currentWeightKg * Const.G;
            double flow = ac.CruiseSfc * thrust;
            cruiseHours = flow > 1.0 ? fuelKg / flow : 0.0;
            rangeM = MaxRange(ac, currentWeightKg, fuelKg, altFt, mach, isaDevC, 0.0);
        }
    }
}
