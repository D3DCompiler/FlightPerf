using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FlightPerf.App.ViewModels;

namespace FlightPerf.App.Views
{
    public partial class TakeoffView : UserControl
    {
        public TakeoffView()
        {
            InitializeComponent();
        }

        private TakeoffViewModel Vm { get { return DataContext as TakeoffViewModel; } }

        private void Recalc_Click(object sender, RoutedEventArgs e)
        {
            if (Vm != null) { Vm.Recalc(); }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            TakeoffViewModel vm = Vm;
            if (vm == null) { return; }
            ReportExport.Save("导出起飞性能报告", "起飞性能报告", vm.BuildReportText());
        }
    }
}
