using System;
using System.Collections.Generic;

namespace FlightPerf.Core
{
    /// <summary>
    /// 自动刹车档位。
    ///
    /// 自动刹车并不直接"给刹车压力",而是以**整机减速率**为控制目标:
    /// 系统根据当前减速率调节刹车压力,恰好把总减速度维持在目标值上,
    /// 同时受防滞系统限制(上界为 μ·g)。
    /// 因此气动阻力与反推已经提供的减速度会被自动扣除 —— 高速段刹车压力小,速度低下来才逐渐加大。
    /// </summary>
    public class AutobrakeSetting
    {
        /// <summary>档位名称,如 OFF / LO / MED / MAX / 1 / 2 / 3 / 4 / RTO</summary>
        public string Name = "";
        /// <summary>
        /// 目标减速率 (m/s²)。
        /// 0 表示**不使用自动刹车**,刹车直接到防滞极限(即人工最大刹车),
        /// 这也是审定着陆距离的基准工况。
        /// </summary>
        public double DecelMps2;

        public AutobrakeSetting() { }

        public AutobrakeSetting(string name, double decel)
        {
            Name = name;
            DecelMps2 = decel;
        }

        /// <summary>是否使用自动刹车(目标减速率大于 0)</summary>
        public bool IsAuto { get { return DecelMps2 > 1e-9; } }

        /// <summary>
        /// 显示名称。不使用自动刹车时档位名就叫 "OFF",这里补上说明,
        /// 避免出现 "OFF(人工最大刹车)(人工最大刹车)" 这种重复。
        /// </summary>
        public override string ToString()
        {
            if (IsAuto) { return Name + " · " + MathUtil.F1(DecelMps2) + " m/s²"; }
            return Name + " · 人工最大刹车";
        }
    }

    /// <summary>中止起飞的刹车方式。</summary>
    public enum StopBrakeMode
    {
        /// <summary>RTO 自动刹车:推力手柄收回到慢车即触发最大刹车,系统反应最快。审定基准。</summary>
        RtoAutobrake = 0,
        /// <summary>人工最大刹车:飞行员踩满刹车,同样到达防滞极限,但多一段人的反应时间。</summary>
        ManualMax = 1,
        /// <summary>减额刹车:按指定减速率刹车(非审定工况,用于对比研究)。</summary>
        Reduced = 2
    }
}
