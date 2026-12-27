using System;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Media;
using FlightPerf.Core;

namespace FlightPerf.App.ViewModels
{
    /// <summary>燃油 / 航程 / 续航视图模型。</summary>
    public sealed class FuelViewModel : ViewModelBase
    {
        private readonly MainViewModel _main;
        private UnitProfile _u;
        private Aircraft _ac;
        private bool _loading;

        private double _payloadKg;
        private double _takeoffFuelKg;
        private double _routeDist = 800;
        private double _cruiseAlt = 35000;
        private double _cruiseMach = 0.78;
        private double _costIndex = 30;
        private bool _useCostIndex = true;
        private double _wind;
        private double _isaDev;
        private double _contingencyPct = 5;
        private double _altDist = 200;
        private double _altAlt = 15000;
        private double _holdMin = 30;
        private double _extraFuelKg;
        private double _taxiOut = 12;
        private double _taxiIn = 6;
        private bool _includeApu = true;
        private double _apuMin = 20;
        private string _aircraftName = "";
        private FullMode _mode = FullMode.Route;

        public enum FullMode { Route = 0, Endurance = 1 }

        private string _tripFuel = "—", _blockFuel = "—", _totalFuel = "—", _remaining = "—";
        private string _tripTime = "—", _blockTime = "—";
        private string _enduranceHold = "—", _enduranceCruise = "—", _maxRange = "—";
        private string _optAlt = "—", _buffetAlt = "—", _cruiseLd = "—", _specificRange = "—";
        private string _zfw = "—", _tow = "—", _ldw = "—";
        private string _cruiseFlow = "—", _cruiseTas = "—", _cruiseGs = "—";
        private string _econMach = "—", _econDetail = "";
        private Brush _statusBrush = Brushes.Gray;
        private string _statusText = "";
        private string _warningText = "";

        public FuelViewModel(MainViewModel main, UnitProfile u)
        {
            _main = main;
            _u = u;
            Segments = new ObservableCollection<Row>();
            Totals = new ObservableCollection<KV>();
        }

        public ObservableCollection<Row> Segments { get; private set; }
        public ObservableCollection<KV> Totals { get; private set; }

        public string MassLabel { get { return _u.MassLabel; } }
        public string DistLabel { get { return _u.DistanceLabel; } }
        public string AltLabel { get { return _u.AltitudeLabel; } }
        public string SpeedLabel { get { return _u.SpeedLabel; } }
        public string FuelLabel { get { return _u.FuelLabel; } }
        public string AircraftName { get { return _aircraftName; } }

        public double PayloadKg
        {
            get { return _payloadKg; }
            set { if (Set(ref _payloadKg, value) && !_loading) { Recalc(); } }
        }
        public double TakeoffFuelKg
        {
            get { return _takeoffFuelKg; }
            set { if (Set(ref _takeoffFuelKg, value) && !_loading) { Recalc(); } }
        }
        public double RouteDist
        {
            get { return _routeDist; }
            set { if (Set(ref _routeDist, value) && !_loading) { Recalc(); } }
        }
        public double CruiseAlt
        {
            get { return _cruiseAlt; }
            set { if (Set(ref _cruiseAlt, value) && !_loading) { Recalc(); } }
        }
        public double CruiseMach
        {
            get { return _cruiseMach; }
            set { if (Set(ref _cruiseMach, value) && !_loading) { Recalc(); } }
        }
        /// <summary>
        /// 成本指数 (kg/min):时间成本与燃油成本之比。0 为最大航程速度,
        /// 数值越大经济巡航马赫越高。小于 0 表示不用经济速度、直接按马赫数飞。
/// </summary>
        public double CostIndex
        {
            get { return _costIndex; }
            set { if (Set(ref _costIndex, value) && !_loading) { Recalc(); } }
        }
        public bool UseCostIndex
        {
            get { return _useCostIndex; }
            set { if (Set(ref _useCostIndex, value) && !_loading) { Recalc(); } }
        }
        public double Wind
        {
            get { return _wind; }
            set { if (Set(ref _wind, value) && !_loading) { Recalc(); } }
        }
        public double IsaDev
        {
            get { return _isaDev; }
            set { if (Set(ref _isaDev, value) && !_loading) { Recalc(); } }
        }
        public double ContingencyPct
        {
            get { return _contingencyPct; }
            set { if (Set(ref _contingencyPct, value) && !_loading) { Recalc(); } }
        }
        public double AltDist
        {
            get { return _altDist; }
            set { if (Set(ref _altDist, value) && !_loading) { Recalc(); } }
        }
        public double AltAlt
        {
            get { return _altAlt; }
            set { if (Set(ref _altAlt, value) && !_loading) { Recalc(); } }
        }
        public double HoldMin
        {
            get { return _holdMin; }
            set { if (Set(ref _holdMin, value) && !_loading) { Recalc(); } }
        }
        public double ExtraFuelKg
        {
            get { return _extraFuelKg; }
            set { if (Set(ref _extraFuelKg, value) && !_loading) { Recalc(); } }
        }
        public double TaxiOut
        {
            get { return _taxiOut; }
            set { if (Set(ref _taxiOut, value) && !_loading) { Recalc(); } }
        }
        public double TaxiIn
        {
            get { return _taxiIn; }
            set { if (Set(ref _taxiIn, value) && !_loading) { Recalc(); } }
        }
        public bool IncludeApu
        {
            get { return _includeApu; }
            set { if (Set(ref _includeApu, value) && !_loading) { Recalc(); } }
        }
        public double ApuMin
        {
            get { return _apuMin; }
            set { if (Set(ref _apuMin, value) && !_loading) { Recalc(); } }
        }

        public string TripFuelText { get { return _tripFuel; } }
        public string BlockFuelText { get { return _blockFuel; } }
        public string TotalFuelText { get { return _totalFuel; } }
        public string RemainingText { get { return _remaining; } }
        public string TripTimeText { get { return _tripTime; } }
        public string BlockTimeText { get { return _blockTime; } }
        public string EnduranceHoldText { get { return _enduranceHold; } }
        public string EnduranceCruiseText { get { return _enduranceCruise; } }
        public string MaxRangeText { get { return _maxRange; } }
        public string OptAltText { get { return _optAlt; } }
        public string BuffetAltText { get { return _buffetAlt; } }
        public string CruiseLdText { get { return _cruiseLd; } }
        public string SpecificRangeText { get { return _specificRange; } }
        public string ZfwText { get { return _zfw; } }
        public string TowText { get { return _tow; } }
        public string LdwText { get { return _ldw; } }
        public string CruiseFlowText { get { return _cruiseFlow; } }
        public string CruiseTasText { get { return _cruiseTas; } }
        /// <summary>经济巡航马赫(由成本指数解出)</summary>
        public string EconMachText { get { return _econMach; } }
        /// <summary>成本指数与两个端点马赫</summary>
        public string EconDetailText { get { return _econDetail; } }
        public string CruiseGsText { get { return _cruiseGs; } }
        public string StatusText { get { return _statusText; } }
        public Brush StatusBrush { get { return _statusBrush; } }
        public string WarningText { get { return _warningText; } }
        public bool HasWarning { get { return !string.IsNullOrEmpty(_warningText); } }

        public void SetAircraft(Aircraft ac)
        {
            _ac = ac;
            _loading = true;
            try
            {
                if (ac != null)
                {
                    _payloadKg = _u.Mass((ac.MzfwKg - ac.OewKg) * 0.75);
                    _cruiseMach = ac.CruiseMach;
                    _cruiseAlt = _u.Altitude(Const.ToM(ac.InitialCruiseAltFt));
                    _altAlt = _u.Altitude(Const.ToM(15000));
                    double zfw = ac.OewKg + (ac.MzfwKg - ac.OewKg) * 0.75;
                    double fuel = Math.Min(ac.MaxFuelKg, Math.Max(2000.0, ac.MtowKg - zfw - 800.0));
                    _takeoffFuelKg = _u.Mass(fuel);
                    _aircraftName = ac.Name;
                }
                else { _aircraftName = ""; }
            }
            finally { _loading = false; }
            RaiseAll();
            if (!_loading) { Recalc(); }
        }

        public void ConvertUnits(UnitProfile from, UnitProfile to)
        {
            _loading = true;
            try
            {
                _payloadKg = to.Mass(from.MassToSi(_payloadKg));
                _takeoffFuelKg = to.Mass(from.MassToSi(_takeoffFuelKg));
                _extraFuelKg = to.Mass(from.MassToSi(_extraFuelKg));
                _routeDist = to.Distance(from.DistanceToSi(_routeDist));
                _altDist = to.Distance(from.DistanceToSi(_altDist));
                _cruiseAlt = to.Altitude(from.AltitudeToSi(_cruiseAlt));
                _altAlt = to.Altitude(from.AltitudeToSi(_altAlt));
                _wind = to.SpeedDisp(from.SpeedToSi(_wind));
                _u = to;
                // ISA 偏差始终以摄氏度表示,不随单位制变化
            }
            finally { _loading = false; }
            RaiseAll();
            Recalc();
        }

        public void Recalc()
        {
            if (_ac == null) { return; }

            FuelInput fi = new FuelInput();
            fi.Ac = _ac;
            fi.PayloadKg = _u.MassToSi(_payloadKg);
            fi.TakeoffFuelKg = _u.MassToSi(_takeoffFuelKg);
            fi.RouteDistanceM = _u.DistanceToSi(_routeDist);
            fi.CruiseAltFt = _u.AltitudeToSi(_cruiseAlt) * Const.MToFt;
            fi.CruiseMach = _useCostIndex ? 0 : _cruiseMach;
            fi.CostIndex = _useCostIndex ? _costIndex : -1;
            fi.WindComponentKt = _u.ToKt(_wind);
            fi.IsaDevC = _isaDev;
            fi.ContingencyPercent = _contingencyPct;
            fi.AlternateDistanceM = _u.DistanceToSi(_altDist);
            fi.AlternateAltFt = _u.AltitudeToSi(_altAlt) * Const.MToFt;
            fi.AlternateWindKt = _u.ToKt(_wind);
            fi.HoldMinutes = _holdMin;
            fi.ExtraFuelKg = _u.MassToSi(_extraFuelKg);
            fi.TaxiOutMinutes = _taxiOut;
            fi.TaxiInMinutes = _taxiIn;
            fi.IncludeApu = _includeApu;
            fi.ApuMinutes = _apuMin;

            FuelResult r;
            try
            {
                r = FuelCalculator.Compute(fi);
            }
            catch (Exception ex)
            {
                _statusText = "计算失败: " + ex.Message;
                _statusBrush = Brushes.OrangeRed;
                RaiseAll();
                return;
            }

            _zfw = MathUtil.F0(_u.Mass(r.ZfwKg));
            _tow = MathUtil.F0(_u.Mass(r.TowKg));
            _ldw = MathUtil.F0(_u.Mass(r.LdwKg));
            _tripFuel = MathUtil.F0(_u.Fuel(r.TripFuelKg));
            _blockFuel = MathUtil.F0(_u.Fuel(r.BlockFuelKg));
            _totalFuel = MathUtil.F0(_u.Fuel(r.TotalFuelRequiredKg));
            _remaining = double.IsNaN(r.RemainingFuelKg) ? "—" : MathUtil.F0(_u.Fuel(r.RemainingFuelKg));
            _tripTime = MathUtil.F2(r.TripTimeH) + " h";
            _blockTime = MathUtil.F2(r.BlockTimeH) + " h";
            _enduranceHold = double.IsNaN(r.EnduranceHoldH) ? "—" : FormatDuration(r.EnduranceHoldH);
            _enduranceCruise = double.IsNaN(r.EnduranceCruiseH) ? "—" : FormatDuration(r.EnduranceCruiseH);
            _maxRange = double.IsNaN(r.MaxRangeM) ? "—" : MathUtil.F0(_u.Distance(r.MaxRangeM));
            _optAlt = MathUtil.F0(_u.Altitude(Const.ToM(r.OptimumAltFt)));
            _buffetAlt = MathUtil.F0(_u.Altitude(Const.ToM(r.BuffetAltFt)));
            _cruiseLd = MathUtil.F2(r.CruiseLiftToDrag);
            _specificRange = r.CruiseSpecificRangeKgPerNm > 0
                ? MathUtil.F2(_u.Metric ? r.CruiseSpecificRangeKgPerNm / Const.NmToM * 1000.0 : r.CruiseSpecificRangeKgPerNm)
                  + " " + FuelLabel + "/" + (DistLabel)
                : "—";
            _cruiseFlow = MathUtil.F0(_u.Fuel(r.CruiseFuelFlowKgPerH)) + " " + FuelLabel + "/h";
            _cruiseTas = MathUtil.F0(_u.FromKt(Const.ToKt(r.CruiseTasMps))) + " " + SpeedLabel;
            _cruiseGs = MathUtil.F0(_u.FromKt(Const.ToKt(r.CruiseGroundSpeedMps))) + " " + SpeedLabel;

            // 成本指数解出的经济巡航马赫
            if (r.EconMachSolved)
            {
                _econMach = "M " + r.EconMach.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                _econDetail = "CI " + r.CostIndex.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                            + " · 最大航程 M " + r.MrcMach.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                            + " · 上限 M " + r.MaxSpeedMach.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                _econMach = "M " + (r.CruiseMachUsed > 0 ? r.CruiseMachUsed : _cruiseMach)
                                  .ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                _econDetail = "未使用成本指数,按指定马赫数计算";
            }


            if (double.IsNaN(r.RemainingFuelKg))
            {
                _statusText = "未输入起飞油量,无法校核油量充足性";
                _statusBrush = Brushes.Gray;
            }
            else if (r.FuelSufficient)
            {
                _statusText = "油量充足";
                _statusBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
            }
            else
            {
                _statusText = "油量不足";
                _statusBrush = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < r.Warnings.Count; i++)
            {
                if (sb.Length > 0) { sb.AppendLine(); }
                sb.Append("· " + r.Warnings[i]);
            }
            _warningText = sb.ToString();

            Segments.Clear();
            for (int i = 0; i < r.Segments.Count; i++)
            {
                FuelSegment s = r.Segments[i];
                string t = s.TimeH > 0.001 ? FormatDuration(s.TimeH) : "—";
                string d = s.DistanceM > 1 ? MathUtil.F0(_u.Distance(s.DistanceM)) : "—";
                Segments.Add(new Row(s.Name, MathUtil.F0(_u.Fuel(s.FuelKg)), t, d, ""));
            }

            Totals.Clear();
            Totals.Add(new KV("零油重量 ZFW", MathUtil.F0(_u.Mass(r.ZfwKg)) + " " + MassLabel));
            Totals.Add(new KV("起飞重量 TOW", MathUtil.F0(_u.Mass(r.TowKg)) + " " + MassLabel));
            Totals.Add(new KV("着陆重量 LDW", MathUtil.F0(_u.Mass(r.LdwKg)) + " " + MassLabel));
            Totals.Add(new KV("航程燃油", MathUtil.F0(_u.Fuel(r.TripFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("轮挡燃油", MathUtil.F0(_u.Fuel(r.BlockFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("航路备份 " + MathUtil.F0(_contingencyPct) + "%", MathUtil.F0(_u.Fuel(r.ContingencyFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("备降燃油", MathUtil.F0(_u.Fuel(r.AlternateFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("最后储备", MathUtil.F0(_u.Fuel(r.FinalReserveFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("额外燃油", MathUtil.F0(_u.Fuel(r.ExtraFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("总需油量", MathUtil.F0(_u.Fuel(r.TotalFuelRequiredKg)) + " " + FuelLabel));
            Totals.Add(new KV("起飞可用油量", MathUtil.F0(_u.Fuel(fi.TakeoffFuelKg)) + " " + FuelLabel));
            Totals.Add(new KV("剩余油量", _remaining + " " + FuelLabel));
            Totals.Add(new KV("航段时间", _tripTime));
            Totals.Add(new KV("轮挡时间", _blockTime));
            Totals.Add(new KV("等待续航时间", _enduranceHold, "按等待耗油率"));
            Totals.Add(new KV("巡航续航时间", _enduranceCruise, "按巡航耗油率"));
            Totals.Add(new KV("最大航程", _maxRange + " " + DistLabel, "不含储备"));
            Totals.Add(new KV("最佳巡航高度", _optAlt + " " + AltLabel, "最大升阻比"));
            Totals.Add(new KV("抖振限制高度", _buffetAlt + " " + AltLabel, "CL 限制"));

            RaiseAll();
            _main.SetStatus("燃油规划已更新 · " + _ac.Ident + " · " + MathUtil.F0(_routeDist) + " " + DistLabel);
        }

        private static string FormatDuration(double hours)
        {
            if (hours <= 0) { return "0 min"; }
            int totalMin = (int)Math.Round(hours * 60.0);
            int h = totalMin / 60;
            int m = totalMin % 60;
            if (h <= 0) { return m.ToString() + " min"; }
            return h.ToString() + " h " + m.ToString("00") + " min";
        }

        public string BuildReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==================================================================");
            sb.AppendLine("  FlightPerf 燃油与航程计算报告");
            sb.AppendLine("  生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("==================================================================");
            sb.AppendLine();
            sb.AppendLine("机型          : " + (_ac != null ? _ac.Name : "-"));
            sb.AppendLine("业载          : " + MathUtil.F0(_payloadKg) + " " + MassLabel);
            sb.AppendLine("航段距离      : " + MathUtil.F0(_routeDist) + " " + DistLabel);
            sb.AppendLine("巡航高度/马赫 : " + MathUtil.F0(_cruiseAlt) + " " + AltLabel + " / M" + MathUtil.F3(_cruiseMach));
            sb.AppendLine("航路风       : " + MathUtil.F0(_wind) + " " + SpeedLabel + "(正为顶风)   ISA 偏差 " + MathUtil.F1(_isaDev) + " °C");
            sb.AppendLine("起飞油量      : " + MathUtil.F0(_takeoffFuelKg) + " " + FuelLabel);
            sb.AppendLine("备降          : " + MathUtil.F0(_altDist) + " " + DistLabel + " / " + MathUtil.F0(_altAlt) + " " + AltLabel);
            sb.AppendLine("最后储备     : " + MathUtil.F0(_holdMin) + " min");
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine(string.Format("  {0,-18} {1,12} {2,12} {3,12}", "分段", "燃油(" + FuelLabel + ")", "时间", "距离(" + DistLabel + ")"));
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < Segments.Count; i++)
            {
                Row w = Segments[i];
                sb.AppendLine(string.Format("  {0,-18} {1,12} {2,12} {3,12}", w.A, w.B, w.C, w.D));
            }
            sb.AppendLine();
            sb.AppendLine("------------------------------------------------------------------");
            sb.AppendLine("  汇总");
            sb.AppendLine("------------------------------------------------------------------");
            for (int i = 0; i < Totals.Count; i++)
            {
                sb.AppendLine(string.Format("  {0,-22} {1,16}   {2}", Totals[i].K, Totals[i].V, Totals[i].Hint));
            }
            sb.AppendLine();
            sb.AppendLine("状态: " + _statusText);
            if (!string.IsNullOrEmpty(_warningText))
            {
                sb.AppendLine();
                sb.AppendLine("提示:");
                sb.AppendLine(_warningText);
            }
            sb.AppendLine();
            sb.AppendLine("本结果由工程近似模型 + 公开数据标定得出,用于飞行模拟,不得作为真实飞行运行依据。");
            return sb.ToString();
        }
    }
}

