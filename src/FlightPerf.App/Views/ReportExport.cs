using System;
using System.IO;
using System.Windows;
using FlightPerf.Core;
using Microsoft.Win32;

namespace FlightPerf.App.Views
{
    /// <summary>
    /// 报告导出(界面部分)。
    ///
    /// 关键的路径选择与落盘逻辑在 <see cref="ReportFile"/> 里,这里只负责
    /// 弹对话框、给出提示、以及在写失败时自动改存。
    ///
    /// 为什么必须显式指定 InitialDirectory:不指定时 SaveFileDialog 落在
    /// **进程当前目录**上,而当前目录取决于用户怎么启动程序 —— 放在 Program Files、
    /// 从压缩包内直接运行、或被自动化工具拉起时都可能不可写,
    /// 用户点"保存"就会被提示没有权限。
    /// </summary>
    internal static class ReportExport
    {
        public static void Save(string dialogTitle, string baseName, string content)
        {
            string initial = ReportFile.PickWritableDirectory();

            SaveFileDialog dlg = new SaveFileDialog();
            dlg.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
            dlg.Title = dialogTitle;
            dlg.InitialDirectory = initial;
            dlg.FileName = ReportFile.TimestampedName(baseName, DateTime.Now);
            dlg.OverwritePrompt = true;
            dlg.AddExtension = true;

            bool? ok = dlg.ShowDialog();
            if (ok != true) { return; }

            string target = dlg.FileName;
            Exception firstError;
            if (TryWrite(target, content, out firstError))
            {
                MessageBox.Show("报告已导出到:\n" + target, "导出成功",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 目标位置写不了就自动改存到前面已确认可写的目录,不让用户白忙一趟
            string fallback = Path.Combine(initial, Path.GetFileName(target));
            Exception secondError;
            if (!string.Equals(fallback, target, StringComparison.OrdinalIgnoreCase)
                && TryWrite(fallback, content, out secondError))
            {
                MessageBox.Show(
                    "无法写入所选位置:\n" + target
                    + "\n\n原因:" + firstError.Message
                    + "\n\n报告已改存到:\n" + fallback,
                    "已改存到可写目录", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            MessageBox.Show(
                "导出失败。\n\n目标位置:\n" + target
                + "\n\n原因:" + firstError.Message
                + "\n\n建议:改存到「文档」目录等您有写入权限的位置;"
                + "若程序位于 Program Files 等系统目录,请先移到普通目录再运行。",
                "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private static bool TryWrite(string path, string content, out Exception error)
        {
            try
            {
                ReportFile.Write(path, content);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }
    }
}
