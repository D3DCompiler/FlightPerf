using System;
using System.Collections.ObjectModel;
using System.Text;
using FlightPerf.Core;

namespace FlightPerf.App.ViewModels
{
    /// <summary>机型数据视图模型:展示机型规格、构型参数与原始 XML。</summary>
    public sealed class FleetViewModel : ViewModelBase
    {
        private readonly MainViewModel _main;
        private UnitProfile _u;
        private Aircraft _ac;

        private string _xml = "";
        private string _notes = "";
        private string _dataSource = "";

        public FleetViewModel(MainViewModel main)
        {
            _u = main.Units;
            SpecRows = new ObservableCollection<KV>();
            FlapRows = new ObservableCollection<Row>();
            LimitRows = new ObservableCollection<KV>();
        }

        public ObservableCollection<KV> SpecRows { get; private set; }
        public ObservableCollection<Row> FlapRows { get; private set; }
        public ObservableCollection<KV> LimitRows { get; private set; }

        public string MassLabel { get { return _u.MassLabel; } }
        public string AltLabel { get { return _u.AltitudeLabel; } }
        public string LenLabel { get { return _u.LengthLabel; } }
        public string SpeedLabel { get { return _u.SpeedLabel; } }
        public string XmlText { get { return _xml; } }
        public string NotesText { get { return _notes; } }
        public string DataSourceText { get { return _dataSource; } }

        public void SetAircraft(Aircraft ac)
        {
            _ac = ac;
            Refresh();
        }

        public void ConvertUnits(UnitProfile from, UnitProfile to)
        {
            _u = to;
            Refresh();
        }

        private void Refresh()
        {
            SpecRows.Clear();
            FlapRows.Clear();
            LimitRows.Clear();
            if (_ac == null)
            {
                _xml = "";
                _notes = "";
                _dataSource = "";
                RaiseAll();
                return;
            }
            Aircraft a = _ac;

            Add(SpecRows, "机型标识", a.Ident);
            Add(SpecRows, "机型名称", a.Name);
            Add(SpecRows, "制造商", a.Manufacturer);
            Add(SpecRows, "ICAO 代码", a.IcaoType);
            Add(SpecRows, "类别", a.Category);
            Add(SpecRows, "发动机", a.EngineModel + " x" + a.EngineCount);
            Add(SpecRows, "单发海平面推力", MathUtil.F1(a.ThrustPerEngineN / 1000.0) + " kN");
            Add(SpecRows, "最大起飞重量 MTOW", MathUtil.F0(_u.Mass(a.MtowKg)) + " " + MassLabel);
            Add(SpecRows, "最大着陆重量 MLW", MathUtil.F0(_u.Mass(a.MlwKg)) + " " + MassLabel);
            Add(SpecRows, "最大零油重量 MZFW", MathUtil.F0(_u.Mass(a.MzfwKg)) + " " + MassLabel);
            Add(SpecRows, "使用空重 OEW", MathUtil.F0(_u.Mass(a.OewKg)) + " " + MassLabel);
            Add(SpecRows, "最大业载", MathUtil.F0(_u.Mass(a.MaxPayloadKg)) + " " + MassLabel);
            Add(SpecRows, "最大燃油", MathUtil.F0(_u.Mass(a.MaxFuelKg)) + " " + MassLabel);
            Add(SpecRows, "燃油密度", MathUtil.F3(a.FuelDensityKgPerL) + " kg/L");
            Add(SpecRows, "机翼面积", MathUtil.F1(a.WingAreaM2) + " m²");
            Add(SpecRows, "翼展", MathUtil.F2(a.WingSpanM) + " m");
            Add(SpecRows, "展弦比", MathUtil.F2(a.AspectRatio));
            Add(SpecRows, "光洁构型 CD0", MathUtil.F4(a.Cd0Clean));
            Add(SpecRows, "奥斯瓦尔德效率因子", MathUtil.F2(a.OswaldEClean));
            Add(SpecRows, "巡航马赫 / 初始高度",
                "M" + MathUtil.F3(a.CruiseMach) + " / " + MathUtil.F0(_u.Altitude(Const.ToM(a.InitialCruiseAltFt))) + " " + AltLabel);
            Add(SpecRows, "巡航耗油率 SFC", MathUtil.F4(a.CruiseSfc) + " kg/(N·h)");
            Add(SpecRows, "海平面爬升率", MathUtil.F0(a.ClimbRocSeaLevelFpm) + " ft/min");
            Add(SpecRows, "绝对升限", MathUtil.F0(_u.Altitude(Const.ToM(a.ClimbCeilingFt))) + " " + AltLabel);
            Add(SpecRows, "最大使用高度", MathUtil.F0(_u.Altitude(Const.ToM(a.MaxAltFt))) + " " + AltLabel);
            Add(SpecRows, "起飞地面段校准系数", MathUtil.F3(a.GroundRollFactor));
            Add(SpecRows, "起飞空中段校准系数", MathUtil.F3(a.AirDistanceFactor));
            Add(SpecRows, "着陆地面段校准系数", MathUtil.F3(a.LandingGroundFactor));

            Add(LimitRows, "最大使用速度 VMO", MathUtil.F0(_u.FromKt(a.VmoKt)) + " " + SpeedLabel);
            Add(LimitRows, "最大马赫数 MMO", "M" + MathUtil.F2(a.Mmo));
            Add(LimitRows, "地面最小操纵速度 VMCG", MathUtil.F0(_u.FromKt(a.VmcgKt)) + " " + SpeedLabel);
            Add(LimitRows, "空中最小操纵速度 VMCA", MathUtil.F0(_u.FromKt(a.VmcaKt)) + " " + SpeedLabel);
            Add(LimitRows, "最大刹车能量", MathUtil.F0(a.MaxBrakeEnergyJ / 1e6) + " MJ");
            Add(LimitRows, "VREF / VSR", MathUtil.F2(a.VrefOverVsr));
            Add(LimitRows, "审定 V2 / VSR", MathUtil.F2(a.RegulatoryV2OverVsr) + "  (" + a.EngineCount + " 发)");
            Add(LimitRows, "干 / 湿 / 污染刹车摩擦系数",
                MathUtil.F2(a.BrakeMuDry) + " / " + MathUtil.F2(a.BrakeMuWet) + " / " + MathUtil.F2(a.BrakeMuContaminated));

            for (int i = 0; i < a.TakeoffFlaps.Count; i++)
            {
                FlapConfig f = a.TakeoffFlaps[i];
                FlapRows.Add(new Row("起飞 " + f.Name + (f.IsDefault ? " ★" : ""),
                    MathUtil.F2(f.ClMax), MathUtil.F4(f.Cd0), MathUtil.F2(f.ClGround),
                    MathUtil.F0(_u.FromKt(f.VfeKt)) + " " + SpeedLabel));
            }
            for (int i = 0; i < a.LandingFlaps.Count; i++)
            {
                FlapConfig f = a.LandingFlaps[i];
                FlapRows.Add(new Row("着陆 " + f.Name + (f.IsDefault ? " ★" : ""),
                    MathUtil.F2(f.ClMax), MathUtil.F4(f.Cd0), MathUtil.F2(f.ClGround),
                    MathUtil.F0(_u.FromKt(f.VfeKt)) + " " + SpeedLabel));
            }

            _xml = AircraftLibrary.ToXml(a);
            _notes = a.Notes;
            _dataSource = a.DataSource;
            RaiseAll();
        }

        private static void Add(ObservableCollection<KV> list, string k, string v)
        {
            list.Add(new KV(k, v));
        }
    }
}
