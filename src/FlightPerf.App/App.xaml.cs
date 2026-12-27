using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace FlightPerf.App
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;
            ClearInternetMark();
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("程序遇到未处理的错误。");
            sb.AppendLine();
            sb.AppendLine(e.Exception.GetType().FullName);
            sb.AppendLine(e.Exception.Message);
            sb.AppendLine();
            sb.AppendLine(e.Exception.StackTrace);
            MessageBox.Show(sb.ToString(), "FlightPerf 错误", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }

        /// <summary>
        /// 清除本程序的「来自 Internet」标记(Zone.Identifier)。
        ///
        /// 为什么需要:资源管理器在**从压缩包解压**时会自动给解压出的文件打上
        /// 该标记(即使压缩包本身没有),而 SmartScreen 只对带这个标记的文件拦截,
        /// 于是每次解压后运行都会弹一次"Windows 已保护你的电脑"。
        /// 自我签名证书解决不了这个问题 —— SmartScreen 看的是证书在微软云端的信誉,
        /// 自签名证书没有信誉,本地信任存储也帮不上忙。
        ///
        /// 程序删掉自己身上的这个标记后,后续启动就不再被拦。
        /// 效果与用户右键"解除锁定"完全相同,只是不用他操心。
        /// </summary>
        private static void ClearInternetMark()
        {
            string exe;
            try { exe = System.Reflection.Assembly.GetEntryAssembly().Location; }
            catch (Exception ex) { LogError(null, "GetEntryAssembly 失败: " + ex.Message); FlushDiag(); return; }
            if (string.IsNullOrEmpty(exe)) { Log(null, "入口程序集路径为空"); return; }

            string dir = Path.GetDirectoryName(exe);
            Log(dir, "入口: " + exe);
            int cleared = 0;

            // 可执行文件、同目录动态库,以及随包附带的脚本/说明文本。
            // 脚本也要清:带标记的 .cmd 双击时同样会有安全提示,
            // 而"首次运行请先解除阻止.cmd"恰恰是给用户手动解除用的,不能自己先被拦。
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    int r = ClearOne(files[i]);
                    Log(dir, Path.GetFileName(files[i]) + " -> " + r);
                    cleared += r;
                }
            }
            catch (Exception ex) { LogError(dir, "枚举目录失败: " + ex.Message); }

            // 外部机型数据:本身不会被拦,但被标记后某些场景下会弹"打开文件"警告
            try
            {
                string dataDir = Path.Combine(dir, "data");
                if (Directory.Exists(dataDir))
                {
                    string[] xmls = Directory.GetFiles(dataDir, "*.xml", SearchOption.AllDirectories);
                    for (int i = 0; i < xmls.Length; i++) { cleared += ClearOne(xmls[i]); }
                    Log(dir, "data xml 共 " + xmls.Length + " 个");
                }
            }
            catch (Exception ex) { LogError(dir, "枚举 data 失败: " + ex.Message); }
            Log(dir, "合计清除 " + cleared);

            // 只在"确实清掉了标记"或"出错"时留日志,平时不产生文件。
            // **刻意不弹提示框**:用户刚刚才点过系统的安全提示,这时程序再自己冒一个框出来,
            // 恰恰最像可疑软件。静默处理 + 留日志即可,用户下次启动不再被拦就是最好的反馈。
            if (cleared > 0 || DiagError) { FlushDiag(); }
        }

        /// <summary>诊断记录。平时不留文件,只在"确实清掉了标记"或"出错"时才落盘。</summary>
        private static readonly System.Collections.Generic.List<string> Diag =
            new System.Collections.Generic.List<string>();
        private static string DiagDir;
        private static bool DiagError;

        /// <summary>启动诊断日志。解除动作全是静默的,没有日志就无法定位失败原因。</summary>
        private static void Log(string dir, string msg)
        {
            if (!string.IsNullOrEmpty(dir)) { DiagDir = dir; }
            Diag.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + msg);
        }

        private static void LogError(string dir, string msg)
        {
            DiagError = true;
            Log(dir, msg);
        }

        /// <summary>仅在有事发生时写日志,避免正常启动也留下文件。</summary>
        private static void FlushDiag()
        {
            if (Diag.Count == 0 || string.IsNullOrEmpty(DiagDir)) { return; }
            try
            {
                File.WriteAllLines(Path.Combine(DiagDir, "_解除阻止日志.txt"),
                                   Diag.ToArray(), new UTF8Encoding(true));
            }
            catch { }
        }

        /// <summary>
        /// 删除单个文件的 Zone.Identifier 附加数据流;返回 1 表示确实删掉了。
        ///
        /// 两个坑,都踩过:
        /// 1) 必须走 Win32 DeleteFile。.NET 的 File.Delete / FileStream **不支持**带
        ///    附加数据流的路径(形如 "x.exe:Zone.Identifier"),会抛"不支持给定路径的格式"。
        /// 2) 声明时**必须写 EntryPoint = "DeleteFile"**。若方法名叫别的(如 NativeDeleteFile),
        ///    CharSet.Unicode 会让运行时去找 "NativeDeleteFileW",kernel32 里没有这个导出,
        ///    于是抛 EntryPointNotFoundException。最初就是栽在这里,而异常被下面的
        ///    catch 吞掉,表面上"什么都没发生",极难定位。
        ///
        /// 因此这里不再静默吞异常 —— 一律写进诊断日志。
        /// 流不存在时 DeleteFile 只返回 false,不会误删文件本身。
        /// 实测对**正在运行**的 exe / 已加载的 dll 同样有效。
        /// </summary>
        private static int ClearOne(string path)
        {
            try
            {
                return NativeDeleteFile(path + ":Zone.Identifier") ? 1 : 0;
            }
            catch (Exception ex)
            {
                LogError(Path.GetDirectoryName(path),
                    "删除失败 " + Path.GetFileName(path) + " -> " + ex.GetType().Name + ": " + ex.Message);
                return 0;
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "DeleteFile",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool NativeDeleteFile(string lpFileName);
    }
}
