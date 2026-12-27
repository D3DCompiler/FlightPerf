using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FlightPerf.App.ViewModels;

namespace FlightPerf.App.Views
{
    public partial class LandingView : UserControl
    {
        public LandingView()
        {
            InitializeComponent();
        }

        private LandingViewModel Vm { get { return DataContext as LandingViewModel; } }

        private void Recalc_Click(object sender, RoutedEventArgs e)
        {
            if (Vm != null) { Vm.Recalc(); }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            LandingViewModel vm = Vm;
            if (vm == null) { return; }
            ReportExport.Save("导出降落性能报告", "降落性能报告", vm.BuildReportText());
        }
    }
}
