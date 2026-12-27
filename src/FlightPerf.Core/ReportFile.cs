using System;
using System.IO;
using System.Text;

namespace FlightPerf.Core
{
    /// <summary>
    /// 报告文件落盘。
    ///
    /// 单独抽出来的原因:导出的成败**完全取决于目标目录是否真的可写**,而这与进程的
    /// 工作目录强相关 —— SaveFileDialog 在未指定 InitialDirectory 时会落在进程工作目录上,
    /// 而工作目录取决于用户怎么启动程序:放在 Program Files、从压缩包内直接运行、
    /// 或被自动化工具拉起,默认目录都可能不可写,用户点"保存"便被告知没有权限。
    ///
    /// 这里只做两件与界面无关的事:挑一个**实测可写**的目录、把文本写进去。
    /// 与界面无关因此可以单独验证。
    /// </summary>
    public static class ReportFile
    {
        /// <summary>按优先级挑一个实测可写的目录;全都不可写时退回程序目录。</summary>
        public static string PickWritableDirectory()
        {
            string[] cands = Candidates();
            for (int i = 0; i < cands.Length; i++)
            {
                if (IsWritable(cands[i])) { return cands[i]; }
            }
            return BaseDirectory();
        }

        /// <summary>候选目录(按优先级):文档 → 桌面 → 用户目录 → 程序目录 → 工作目录。</summary>
        public static string[] Candidates()
        {
            return new string[]
            {
                SafeFolder(Environment.SpecialFolder.MyDocuments),
                SafeFolder(Environment.SpecialFolder.DesktopDirectory),
                SafeFolder(Environment.SpecialFolder.UserProfile),
                BaseDirectory(),
                SafeCurrentDirectory()
            };
        }

        /// <summary>
        /// 实测目录可写性:建一个临时文件再删掉。
        ///
        /// 只判断"目录存在"或只看权限位都不可靠 ——
        /// 受控文件夹访问(Defender 勒索防护)、只读挂载、失效的网络路径
        /// 都不会反映在权限位上。
        /// </summary>
        public static bool IsWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir)) { return false; }
            string probe = null;
            try
            {
                if (!Directory.Exists(dir)) { return false; }
                probe = Path.Combine(dir, "_fp_write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { if (probe != null && File.Exists(probe)) { File.Delete(probe); } }
                catch { }
            }
        }

        /// <summary>写入报告文本。UTF-8 带 BOM,便于记事本等正确识别中文。</summary>
        public static void Write(string path, string content)
        {
            if (string.IsNullOrEmpty(path)) { throw new ArgumentException("导出路径为空。", "path"); }
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(path, content, new UTF8Encoding(true));
        }

        /// <summary>生成带时间戳的报告文件名,避免与已有只读文件冲突。</summary>
        public static string TimestampedName(string baseName, DateTime now)
        {
            return baseName + "_" + now.ToString("yyyyMMdd_HHmmss") + ".txt";
        }

        private static string BaseDirectory()
        {
            try { return AppDomain.CurrentDomain.BaseDirectory; }
            catch { return ""; }
        }

        private static string SafeCurrentDirectory()
        {
            try { return Environment.CurrentDirectory; }
            catch { return ""; }
        }

        private static string SafeFolder(Environment.SpecialFolder f)
        {
            try { return Environment.GetFolderPath(f); }
            catch { return ""; }
        }
    }
}
