using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FlightPerf.Core;

namespace FlightPerf.App.ViewModels
{
    /// <summary>主视图模型:机型库、单位方案、各模块视图模型。</summary>
    public sealed class MainViewModel : ViewModelBase
    {
        private readonly Fleet _fleet;
        private List<AircraftFamily> _families = new List<AircraftFamily>();
        private AircraftFamily _selectedFamily;
        private UnitProfile _units;
        private bool _useMetric = true;
        private int _speedUnitIndex;
        private Aircraft _selectedAircraft;
        private int _selectedTab;
        private string _status = "";
        private string _dataSourceText = "";

        public TakeoffViewModel Takeoff { get; private set; }
        public LandingViewModel Landing { get; private set; }
        public FuelViewModel Fuel { get; private set; }
        public FleetViewModel FleetVm { get; private set; }

        public MainViewModel()
        {
            _fleet = AircraftLibrary.LoadAll();
            _units = _useMetric ? UnitProfile.CreateMetric(SpeedUnit.Knots)
                                : UnitProfile.CreateImperial(SpeedUnit.Knots);

            Takeoff = new TakeoffViewModel(this, _units);
            Landing = new LandingViewModel(this, _units);
            Fuel = new FuelViewModel(this, _units);
            FleetVm = new FleetViewModel(this);

            AircraftList = new ObservableCollection<Aircraft>();
            for (int i = 0; i < _fleet.Aircraft.Count; i++) { AircraftList.Add(_fleet.Aircraft[i]); }

            // 两级选择:第一级选机型族,第二级选该族的具体发动机型号。
            // 同一族的不同子型号差别主要在发动机,放在一起选更符合实际使用习惯。
            _families = _fleet.Families();
            AircraftVariants = new ObservableCollection<Aircraft>();

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < _fleet.Sources.Count; i++)
            {
                if (i > 0) { sb.Append(" · "); }
                sb.Append(_fleet.Sources[i]);
            }
            _dataSourceText = sb.ToString();

            // 必须通过属性赋值,才能把选中机型下发到各子视图模型并触发首次计算
            SelectedFamily = _families.Count > 0 ? _families[0] : null;

            Status = "就绪 · 已加载 " + _families.Count.ToString() + " 个机型 / "
                     + AircraftList.Count.ToString() + " 种发动机配置";
        }

        public ObservableCollection<Aircraft> AircraftList { get; private set; }

        /// <summary>机型族列表(第一级下拉框)</summary>
        public ObservableCollection<AircraftFamily> AircraftFamilies
        {
            get
            {
                ObservableCollection<AircraftFamily> c = new ObservableCollection<AircraftFamily>();
                for (int i = 0; i < _families.Count; i++) { c.Add(_families[i]); }
                return c;
            }
        }

        /// <summary>当前机型族下的发动机配置列表(第二级下拉框)</summary>
        public ObservableCollection<Aircraft> AircraftVariants { get; private set; }

        public AircraftFamily SelectedFamily
        {
            get { return _selectedFamily; }
            set
            {
                if (!Set(ref _selectedFamily, value)) { return; }
                AircraftVariants.Clear();
                if (value != null)
                {
                    for (int i = 0; i < value.Variants.Count; i++) { AircraftVariants.Add(value.Variants[i]); }
                }
                Raise("AircraftVariants");
                SelectedAircraft = value != null ? value.DefaultVariant : null;
            }
        }

        /// <summary>机型族数量,用于状态栏</summary>
        public int FamilyCount { get { return _families.Count; } }

        public UnitProfile Units { get { return _units; } }

        public string DataSourceText { get { return _dataSourceText; } }

        public List<string> WarningList
        {
            get { return _fleet.Warnings; }
        }

        public Aircraft SelectedAircraft
        {
            get { return _selectedAircraft; }
            set
            {
                if (Set(ref _selectedAircraft, value))
                {
                    Takeoff.SetAircraft(value);
                    Landing.SetAircraft(value);
                    Fuel.SetAircraft(value);
                    FleetVm.SetAircraft(value);
                    Raise("AircraftSummary");
                }
            }
        }

        public string AircraftSummary
        {
            get
            {
                Aircraft a = _selectedAircraft;
                if (a == null) { return ""; }
                return a.Ident + "   " + a.EngineModel + " x" + a.EngineCount.ToString()
                     + "   MTOW " + MathUtil.F0(_units.Mass(a.MtowKg)) + " " + _units.MassLabel
                     + "   MLW " + MathUtil.F0(_units.Mass(a.MlwKg)) + " " + _units.MassLabel
                     + "   MZFW " + MathUtil.F0(_units.Mass(a.MzfwKg)) + " " + _units.MassLabel;
            }
        }

        public int SelectedTab
        {
            get { return _selectedTab; }
            set { Set(ref _selectedTab, value); }
        }

        public string Status
        {
            get { return _status; }
            set { Set(ref _status, value); }
        }

        // ------------------------------------------------------------ 单位
        public bool UseMetric
        {
            get { return _useMetric; }
            set { if (Set(ref _useMetric, value)) { RebuildUnits(); } }
        }

        public bool UseImperial
        {
            get { return !_useMetric; }
            set { if (value && _useMetric) { _useMetric = false; Raise("UseMetric"); RebuildUnits(); } }
        }

        /// <summary>0 = 节,1 = 公里/小时,2 = 米/秒</summary>
        public int SpeedUnitIndex
        {
            get { return _speedUnitIndex; }
            set { if (Set(ref _speedUnitIndex, value)) { RebuildUnits(); } }
        }

        public string UnitName { get { return _units.Name; } }
        public string SpeedUnitLabel { get { return _units.SpeedLabel; } }

        private void RebuildUnits()
        {
            SpeedUnit sp = SpeedUnit.Knots;
            if (_speedUnitIndex == 1) { sp = SpeedUnit.Kmh; }
            else if (_speedUnitIndex == 2) { sp = SpeedUnit.Mps; }

            UnitProfile nu = _useMetric ? UnitProfile.CreateMetric(sp) : UnitProfile.CreateImperial(sp);
            UnitProfile old = _units;
            _units = nu;

            Takeoff.ConvertUnits(old, nu);
            Landing.ConvertUnits(old, nu);
            Fuel.ConvertUnits(old, nu);
            FleetVm.ConvertUnits(old, nu);

            Raise("Units");
            Raise("UnitName");
            Raise("SpeedUnitLabel");
            Raise("AircraftSummary");
            Status = "单位已切换为 " + nu.Describe();
        }

        public void SetStatus(string s)
        {
            Status = s;
        }
    }
}
