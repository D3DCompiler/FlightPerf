using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using FlightPerf.App.ViewModels;

namespace FlightPerf.App.Views
{
    public partial class FuelView : UserControl
    {
        public FuelView()
        {
            InitializeComponent();
        }

        private FuelViewModel Vm { get { return DataContext as FuelViewModel; } }

        private void Recalc_Click(object sender, RoutedEventArgs e)
        {
            if (Vm != null) { Vm.Recalc(); }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            FuelViewModel vm = Vm;
            if (vm == null) { return; }
            ReportExport.Save("导出燃油航程报告", "燃油航程报告", vm.BuildReportText());
        }
    }
}
