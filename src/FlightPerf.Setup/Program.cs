using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FlightPerf.Setup
{
    /// <summary>
    /// FlightPerf 安装程序。
    ///
    /// 按用户目录安装(%LOCALAPPDATA%),不需要管理员权限,不弹 UAC。
    /// 可选同时安装 X-Plane 座舱插件(装到 &lt;X-Plane&gt;\Resources\plugins\FlightPerf\)。
    ///
    /// 命令行:
    ///   /silent            静默安装到默认目录
    ///   /dir:"路径"        指定安装目录
    ///   /nodesktop         不创建桌面快捷方式
    ///   /plugin            同时安装 X-Plane 插件
    ///   /xplane:"路径"     指定 X-Plane 根目录(配合 /plugin)
    ///   /uninstall         卸载
    /// </summary>
    internal static class Program
    {
        internal const string AppName = "FlightPerf";
        internal const string AppTitle = "FlightPerf 起降性能计算";
        internal const string PayloadPrefix = "payload/";
        /// <summary>X-Plane 座舱插件载荷的前缀(与主程序分开打包,可选安装)。</summary>
        internal const string PluginPrefix = "plugin/";
        /// <summary>记录插件装到哪了,卸载时用。</summary>
        internal const string PluginPathFile = "plugin_path.txt";

        /// <summary>日志目录。安装时设为安装目录,便于事后查证。</summary>
        internal static string LogDir;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool uninstall = false, silent = false, desktop = true;
            bool installPlugin = false;
            string dir = DefaultDir();
            string xplane = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string lo = a.ToLowerInvariant();
                if (lo == "/uninstall" || lo == "-uninstall" || lo == "/u") { uninstall = true; }
                else if (lo == "/silent" || lo == "-silent" || lo == "/s") { silent = true; }
                else if (lo == "/nodesktop") { desktop = false; }
                else if (lo == "/plugin") { installPlugin = true; }
                else if (lo.StartsWith("/xplane:") || lo.StartsWith("-xplane:")) { xplane = a.Substring(8).Trim('"'); }
                else if (lo.StartsWith("/dir:") || lo.StartsWith("-dir:")) { dir = a.Substring(5).Trim('"'); }
            }

            if (uninstall) { Installer.Uninstall(dir, silent); return; }

            if (silent)
            {
                // 刻意不在这里写日志:此时日志目录尚未确定,写下去会落在安装程序
                // 自己所在的目录(通常就是 dist),留下一份没人要的日志文件。
                // 真正有意义的记录都由 Installer.Install 写到安装目录里。
                if (installPlugin && string.IsNullOrEmpty(xplane)) { xplane = DetectXPlane(); }
                string err = Installer.Install(dir, desktop, true, installPlugin, xplane);
                if (err == null) { Log("静默安装成功"); } else { LogError("静默安装失败: " + err); FlushLog(); }
                Environment.ExitCode = (err == null) ? 0 : 1;
                return;
            }

            Application.Run(new SetupForm(dir, desktop, installPlugin, xplane));
        }

        /// <summary>
        /// 诊断记录。**只在出错时才落盘** —— 正常安装不该在安装目录里留下日志文件。
        ///
        /// 但也不能完全不留:安装涉及写开始菜单、写注册表,这些在受限环境下会失败,
        /// 失败若无声就彻底无从查起(这个坑踩过多次)。所以攒在内存里,
        /// 一旦有 LogError 就在结束时写一份出来。
        /// </summary>
        private static readonly System.Collections.Generic.List<string> LogLines =
            new System.Collections.Generic.List<string>();
        private static bool LogHasError;

        internal static void Log(string msg)
        {
            LogLines.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg);
        }

        internal static void LogError(string msg)
        {
            LogHasError = true;
            Log(msg);
        }

        /// <summary>仅当发生过错误时写出日志文件。</summary>
        internal static void FlushLog()
        {
            if (!LogHasError || LogLines.Count == 0) { return; }

            string selfDir = null;
            try { selfDir = Path.GetDirectoryName(Application.ExecutablePath); }
            catch { }
            // 刻意**不写安装目录**:用户要求装出来的目录保持干净。
            // 诊断信息写到临时目录;临时目录也不可写时,退到安装程序自己所在的目录。
            string[] cands = new string[] { Path.GetTempPath(), selfDir };
            for (int i = 0; i < cands.Length; i++)
            {
                if (string.IsNullOrEmpty(cands[i])) { continue; }
                try
                {
                    File.WriteAllLines(Path.Combine(cands[i], "FlightPerf-安装日志.txt"),
                        LogLines.ToArray(), new System.Text.UTF8Encoding(true));
                    return;
                }
                catch { }
            }
        }

        internal static string DefaultDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
        }

        /// <summary>
        /// 猜一个 X-Plane 12 的安装位置。找不到就返回空串,让用户自己选。
        /// 依次尝试:保存过的路径 → Steam 库 → 常见路径。
        /// </summary>
        internal static string DetectXPlane()
        {
            // 1) 之前装插件时记下的路径
            try
            {
                string probe = Path.Combine(DefaultDir(), PluginPathFile);
                if (File.Exists(probe))
                {
                    string p = File.ReadAllText(probe).Trim();
                    int k = p.IndexOf(@"\Resources\plugins\", StringComparison.OrdinalIgnoreCase);
                    if (k > 0) { p = p.Substring(0, k); }
                    if (Directory.Exists(p)) { return p; }
                }
            }
            catch { }

            // 2) Steam 库(注册表里只有库路径,没有具体游戏目录)
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("SteamPath");
                        if (v != null)
                        {
                            string steam = v.ToString().Replace('/', '\\');
                            string p = Path.Combine(steam, @"steamapps\common\X-Plane 12");
                            if (Directory.Exists(p)) { return p; }
                        }
                    }
                }
            }
            catch { }

            // 3) 常见路径
            string[] guesses = new string[]
            {
                @"D:\steam\steamapps\common\X-Plane 12",
                @"C:\steam\steamapps\common\X-Plane 12",
                @"E:\steam\steamapps\common\X-Plane 12",
                @"D:\X-Plane 12",
                @"C:\X-Plane 12",
                @"E:\X-Plane 12"
            };
            for (int i = 0; i < guesses.Length; i++)
            {
                if (Directory.Exists(guesses[i])) { return guesses[i]; }
            }
            return "";
        }

        /// <summary>判断一个目录看起来像不像 X-Plane 根目录。</summary>
        internal static bool LooksLikeXPlane(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { return false; }
            return Directory.Exists(Path.Combine(dir, "Resources")) ||
                   Directory.Exists(Path.Combine(dir, "Aircraft"));
        }
    }

    /// <summary>安装 / 卸载的实际动作。与界面无关,便于单测与静默调用。</summary>
    internal static class Installer
    {
        /// <summary>
        /// 主程序装成功、但附加项(插件)没装成时的说明。
        /// 界面在安装成功后读它,弹一个不打断流程的提示。
        /// </summary>
        internal static string LastWarning;
        /// <summary>返回 null 表示成功,否则返回错误说明。</summary>
        internal static string Install(string dir, bool desktopShortcut, bool silent)
        {
            return Install(dir, desktopShortcut, silent, false, null);
        }

        /// <summary>
        /// 安装主程序;installPlugin 为真时再把座舱插件装到 xplaneDir 下。
        /// </summary>
        internal static string Install(string dir, bool desktopShortcut, bool silent,
                                       bool installPlugin, string xplaneDir)
        {
            // 先看安装目录能不能写。不要等到写了一堆文件才发现权限不够。
            string probeErr = ProbeWritable(dir);
            if (probeErr != null) { return probeErr; }

            // 目标程序若正在运行,文件会被锁住 —— 这种情况最难自查,提前点出来
            string running = DetectRunning(dir);
            if (running != null) { return running; }

            try
            {
                if (string.IsNullOrEmpty(dir)) { return "安装路径为空。"; }
                Directory.CreateDirectory(dir);
                Program.LogDir = dir;

                // 诊断:写开始菜单/注册表失败时,先要能分辨是"权限环境"还是"代码问题"
                try
                {
                    System.Security.Principal.WindowsIdentity id =
                        System.Security.Principal.WindowsIdentity.GetCurrent();
                    Program.Log("进程身份: " + id.Name + "  令牌类型: " + id.Token);
                    System.Security.Principal.WindowsPrincipal wp =
                        new System.Security.Principal.WindowsPrincipal(id);
                    Program.Log("管理员: " + wp.IsInRole(
                        System.Security.Principal.WindowsBuiltInRole.Administrator));
                }
                catch (Exception ex) { Program.Log("身份查询失败: " + ex.Message); }

                Assembly asm = Assembly.GetExecutingAssembly();
                string[] names = asm.GetManifestResourceNames();
                Program.Log("安装包内资源数: " + names.Length);

                int n = ExtractPayload(Program.PayloadPrefix, dir);
                if (n == 0) { return "安装包内容为空,文件可能已损坏。"; }
                Program.Log("已写出 " + n + " 个文件");

                // 把自己复制进安装目录,卸载时用它(见 Uninstall 里的自我搬迁)
                string self = Application.ExecutablePath;
                string selfCopy = Path.Combine(dir, Path.GetFileName(self));
                if (!string.Equals(self, selfCopy, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Copy(self, selfCopy, true); Mark.Clear(selfCopy); }
                    catch { }
                }

                string exe = Path.Combine(dir, "FlightPerf.exe");
                Shortcut.Create(StartMenuLink(), exe, dir, Program.AppTitle);
                if (desktopShortcut) { Shortcut.Create(DesktopLink(), exe, dir, Program.AppTitle); }
                Shortcut.Create(StartMenuUninstallLink(), selfCopy, dir, "卸载 " + Program.AppTitle, "/uninstall");

                RegisterUninstall(dir, selfCopy);

                // X-Plane 座舱插件(可选)。插件失败不应让主程序也算失败,
                // 但要如实告诉用户 —— 存进 LastWarning 由界面弹出。
                LastWarning = null;
                if (installPlugin)
                {
                    string perr = InstallPlugin(dir, xplaneDir);
                    if (perr != null) { LastWarning = perr; }
                }

                Program.FlushLog();   // 只有出过错才会真的写文件
                return null;
            }
            catch (Exception ex)
            {
                Program.LogError("安装异常: " + ex);
                Program.FlushLog();
                return ex.GetType().Name + ": " + ex.Message;
            }
        }

        /// <summary>试写一个临时文件,确认安装目录可写。返回 null 表示可以写。</summary>
        private static string ProbeWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir)) { return "安装路径为空。"; }

            // 分两步做,好分辨是"建不了目录"还是"目录建好了但写不进文件"
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                Program.LogError("创建安装目录失败: " + dir + " : " + ex.Message);
                return BuildDirHint("无法创建安装目录", dir, ex);
            }

            try
            {
                string probe = Path.Combine(dir, ".fp_write_test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return null;
            }
            catch (Exception ex)
            {
                Program.LogError("安装目录不可写: " + dir + " : " + ex.Message);
                return BuildDirHint("目录存在,但没有权限写入", dir, ex);
            }
        }

        /// <summary>把"目录不可用"翻译成用户能照做的说明。</summary>
        private static string BuildDirHint(string head, string dir, Exception ex)
        {
            string msg = head + ":\n" + dir + "\n\n" + ex.Message;

            string lower = dir.ToLowerInvariant();
            bool protectedPath =
                lower.IndexOf(@"\program files", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf(@"\windows", StringComparison.Ordinal) >= 0 ||
                lower.TrimEnd('\\').Length <= 3;          // 形如 D:\ 的盘符根目录

            msg += "\n\n";
            if (protectedPath)
            {
                msg += "该位置受系统保护,需要以管理员身份运行安装程序。\n"
                     + "也可以点「确定」后再次点「安装」,程序会询问是否提权重试。";
            }
            else
            {
                msg += "可以改用用户目录(默认位置),或换一个你确定能新建文件的文件夹。";
            }
            return msg;
        }

        /// <summary>目标目录里的程序/服务是否正在运行(运行中会被占住)。</summary>
        private static string DetectRunning(string dir)
        {
            string[] names = new string[] { "FlightPerf", "FlightPerf-Server" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[i]);
                    if (ps != null && ps.Length > 0)
                    {
                        return names[i] + " 正在运行,文件被占用,无法覆盖。\n\n请先退出该程序(以及 X-Plane)"
                             + "后再安装。";
                    }
                }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// 把 plugin/ 前缀的资源写到 &lt;X-Plane&gt;\Resources\plugins\FlightPerf\,
        /// 并在安装目录里记下这个路径供卸载使用。返回 null 表示成功。
        /// </summary>
        internal static string InstallPlugin(string appDir, string xplaneDir)
        {
            if (string.IsNullOrEmpty(xplaneDir)) { return "已选择安装插件,但没有指定 X-Plane 目录。"; }
            if (!Directory.Exists(xplaneDir)) { return "X-Plane 目录不存在:\n" + xplaneDir; }

            string res = Path.Combine(xplaneDir, "Resources");
            if (!Directory.Exists(res)) { return "该目录下没有 Resources,看起来不是 X-Plane 根目录:\n" + xplaneDir; }

            // X-Plane 运行时插件 .xpl 被进程占住,覆盖必然"拒绝访问"
            try
            {
                Process[] xp = Process.GetProcessesByName("X-Plane");
                if (xp != null && xp.Length > 0)
                {
                    return "X-Plane 正在运行,插件文件被占用。\n\n请先退出 X-Plane,再重新安装插件。"
                         + "\n(主程序不受影响)";
                }
            }
            catch { }

            string dest = Path.Combine(res, @"plugins\FlightPerf");
            try
            {
                Directory.CreateDirectory(dest);
                int n = ExtractPayload(Program.PluginPrefix, dest);
                if (n == 0) { return "安装包里没有插件文件,文件可能已损坏。"; }

                File.WriteAllText(Path.Combine(dest, "xplane_path.txt"), xplaneDir,
                                  new System.Text.UTF8Encoding(false));

                Program.Log("插件已装到 " + dest + "(" + n + " 个文件)");
                try
                {
                    File.WriteAllText(Path.Combine(appDir, Program.PluginPathFile), dest,
                                      new System.Text.UTF8Encoding(false));
                }
                catch { }
                return null;
            }
            catch (Exception ex)
            {
                Program.LogError("安装插件失败: " + ex);
                // 插件装不上不应让主程序也算失败,但要如实告诉用户
                return "主程序已安装,但插件安装失败:\n" + ex.Message;
            }
        }

        /// <summary>把某个前缀下的嵌入资源写到目标目录,返回写出的文件数。</summary>
        private static int ExtractPayload(string prefix, string targetDir)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string[] names = asm.GetManifestResourceNames();
            int n = 0;

            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) { continue; }

                // LogicalName 里可能混有反斜杠,统一成正斜杠再拼路径
                string rel = name.Substring(prefix.Length).Replace('\\', '/');
                if (rel.Length == 0) { continue; }
                string target = Path.Combine(targetDir, rel.Replace('/', Path.DirectorySeparatorChar));

                string sub = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(sub) && !Directory.Exists(sub)) { Directory.CreateDirectory(sub); }

                WriteOne(asm, name, target);
                Mark.Clear(target);   // 防御:确保装出来的文件不带标记
                n++;
            }
            return n;
        }

        /// <summary>
        /// 写一个文件,失败时抛出带**完整路径**和可操作提示的异常。
        /// 裸的 UnauthorizedAccessException 只说明"拒绝访问",看不出是哪个文件、为什么。
        /// </summary>
        private static void WriteOne(Assembly asm, string resourceName, string target)
        {
            try
            {
                using (Stream src = asm.GetManifestResourceStream(resourceName))
                {
                    if (src == null) { throw new IOException("安装包内缺少该资源。"); }
                    using (FileStream dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[81920];
                        int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, r); }
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new IOException(BuildHint(target, ex), ex);
            }
            catch (IOException ex)
            {
                throw new IOException(BuildHint(target, ex), ex);
            }
        }

        /// <summary>把"拒绝访问"翻译成用户能照做的说明。</summary>
        private static string BuildHint(string target, Exception ex)
        {
            string msg = "写入失败:\n" + target + "\n\n" + ex.Message;

            if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                msg += "\n\n如果 FlightPerf 或 FlightPerf-Server 正在运行,请先退出再安装。";
            }
            string lower = target.ToLowerInvariant();
            if (lower.IndexOf(@"\program files", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf(@"\windows\", StringComparison.Ordinal) >= 0)
            {
                msg += "\n\n该位置受系统保护,需要以管理员身份运行安装程序,"
                     + "或改装到当前用户目录(默认位置)。";
            }
            try
            {
                FileAttributes at = File.GetAttributes(target);
                if ((at & FileAttributes.ReadOnly) != 0)
                {
                    msg += "\n\n该文件是只读的,取消只读属性后重试。";
                }
            }
            catch { }
            return msg;
        }

        internal static void Uninstall(string dir, bool silent)
        {
            string self = Application.ExecutablePath;

            Program.Log("开始卸载 -> " + dir);

            // 1) 快捷方式与注册项
            try
            {
                Shortcut.Delete(StartMenuLink());
                Shortcut.Delete(DesktopLink());
                Shortcut.Delete(StartMenuUninstallLink());
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(
                        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Program.AppName, false);
                }
                catch { }
                Program.Log("快捷方式与注册项已清理");
            }
            catch (Exception ex) { Program.LogError("清理快捷方式/注册项出错: " + ex.Message); }

            // 1.5) 如果安装时同时装了 X-Plane 插件,一并移除
            try
            {
                string rec = Path.Combine(dir, Program.PluginPathFile);
                if (File.Exists(rec))
                {
                    string pluginDir = File.ReadAllText(rec).Trim();
                    if (pluginDir.Length > 0 && Directory.Exists(pluginDir))
                    {
                        Directory.Delete(pluginDir, true);
                        Program.Log("已移除插件目录 " + pluginDir);
                    }
                }
            }
            catch (Exception ex) { Program.LogError("移除插件目录出错: " + ex.Message); }

            // 2) 先把除自身以外的内容删掉(自身正在运行,删不掉)
            int failed = 0;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    if (string.Equals(files[i], self, StringComparison.OrdinalIgnoreCase)) { continue; }
                    try { File.Delete(files[i]); } catch { failed++; }
                }
                string[] dirs = Directory.GetDirectories(dir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    try { Directory.Delete(dirs[i], true); } catch { failed++; }
                }
            }
            catch (Exception ex) { Program.LogError("删除文件出错: " + ex.Message); }

            // 3) 剩余部分(含正在运行的自身)交给一个脱离的 cmd,等本进程退出后再删。
            //
            //    早期版本是"把自己复制到 %TEMP% 再从那里执行卸载",但那条路依赖
            //    %TEMP% 可写 —— 受限环境下会直接失败并弹一个用户无能为力的错误框。
            //    改用 cmd 延迟删除:不依赖任何可写位置,也不需要重启。
            bool scheduled = false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    "cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
                scheduled = true;
                Program.Log("已安排在本进程退出后删除安装目录");
            }
            catch (Exception ex) { Program.LogError("安排删除失败: " + ex.Message); }

            Program.Log("卸载完成,剩余未删项 " + failed + " 个");
            Program.FlushLog();

            if (!silent)
            {
                string msg = "已卸载 " + Program.AppTitle + "。";
                if (!scheduled && failed > 0)
                {
                    msg += "\n\n有 " + failed + " 个文件未能删除(可能正在使用)。\n"
                         + "请关闭程序后手动删除:\n" + dir;
                }
                MessageBox.Show(msg, "卸载完成",
                                MessageBoxButtons.OK,
                                scheduled ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        private static void RegisterUninstall(string dir, string setupExe)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Program.AppName))
                {
                    if (k == null) { return; }
                    k.SetValue("DisplayName", Program.AppTitle);
                    k.SetValue("DisplayVersion", "1.0.0");
                    k.SetValue("Publisher", Program.AppName);
                    k.SetValue("InstallLocation", dir);
                    k.SetValue("DisplayIcon", Path.Combine(dir, "FlightPerf.exe"));
                    k.SetValue("UninstallString", "\"" + setupExe + "\" /uninstall");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", 1, RegistryValueKind.DWord);
                }
                Program.Log("已在控制面板注册卸载项");
            }
            catch (Exception ex) { Program.LogError("注册卸载项失败 -> " + ex); }
        }

        internal static string StartMenuLink()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                                Program.AppName + ".lnk");
        }

        internal static string StartMenuUninstallLink()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                                "卸载 " + Program.AppName + ".lnk");
        }

        internal static string DesktopLink()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                                Program.AppName + ".lnk");
        }
    }

    /// <summary>快捷方式创建/删除。用 WScript.Shell 后期绑定,避免额外引用。</summary>
    internal static class Shortcut
    {
        private static object Shell()
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) { return null; }
            return Activator.CreateInstance(t);
        }

        internal static void Create(string lnkPath, string target, string workDir, string desc)
        {
            Create(lnkPath, target, workDir, desc, null);
        }

        internal static void Create(string lnkPath, string target, string workDir, string desc, string arguments)
        {
            try
            {
                object sh = Shell();
                if (sh == null) { return; }
                BindingFlags inv = BindingFlags.InvokeMethod;
                BindingFlags set = BindingFlags.SetProperty;
                object lnk = sh.GetType().InvokeMember("CreateShortcut", inv, null, sh, new object[] { lnkPath });
                if (lnk == null) { return; }
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", set, null, lnk, new object[] { target });
                lt.InvokeMember("WorkingDirectory", set, null, lnk, new object[] { workDir });
                lt.InvokeMember("Description", set, null, lnk, new object[] { desc });
                lt.InvokeMember("IconLocation", set, null, lnk, new object[] { target + ",0" });
                if (!string.IsNullOrEmpty(arguments))
                {
                    lt.InvokeMember("Arguments", set, null, lnk, new object[] { arguments });
                }
                lt.InvokeMember("Save", inv, null, lnk, null);
                Program.Log("已创建快捷方式: " + lnkPath);
            }
            catch (Exception ex) { Program.LogError("创建快捷方式失败 " + lnkPath + " -> " + ex); }
        }

        internal static void Delete(string lnkPath)
        {
            try { if (File.Exists(lnkPath)) { File.Delete(lnkPath); } }
            catch { }
        }
    }

    /// <summary>清除「来自 Internet」标记。与主程序同一套做法。</summary>
    internal static class Mark
    {
        [DllImport("kernel32.dll", EntryPoint = "DeleteFile",
            CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool NativeDeleteFile(string lpFileName);

        /// <summary>
        /// 必须显式写 EntryPoint = "DeleteFile":方法名若不同,CharSet.Unicode 会让运行时
        /// 去找 "xxxW" 这个不存在的导出,抛 EntryPointNotFoundException。
        /// .NET 的 File.Delete 也不支持带附加数据流的路径。
        /// </summary>
        internal static void Clear(string path)
        {
            try { NativeDeleteFile(path + ":Zone.Identifier"); }
            catch { }
        }
    }
}
