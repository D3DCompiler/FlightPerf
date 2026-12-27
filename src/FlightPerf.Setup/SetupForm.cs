using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace FlightPerf.Setup
{
    /// <summary>极简安装界面:选目录、勾选项、一个按钮。</summary>
    internal sealed class SetupForm : Form
    {
        private readonly TextBox _path = new TextBox();
        private readonly CheckBox _desktop = new CheckBox();
        private readonly CheckBox _run = new CheckBox();
        private readonly CheckBox _plugin = new CheckBox();
        private readonly TextBox _xplane = new TextBox();
        private readonly Button _xplaneBrowse = new Button();
        private readonly Label _xplaneNote = new Label();
        private readonly Label _status = new Label();
        private readonly Button _install = new Button();
        private readonly Button _cancel = new Button();

        internal SetupForm(string defaultDir, bool desktop, bool plugin, string xplaneDir)
        {
            Text = Program.AppTitle + "  安装";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(520, 330);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label head = new Label();
            head.Text = "将 " + Program.AppTitle + " 安装到本机。";
            head.SetBounds(16, 14, 480, 20);
            Controls.Add(head);

            Label lp = new Label();
            lp.Text = "安装位置:";
            lp.SetBounds(16, 48, 70, 20);
            Controls.Add(lp);

            _path.SetBounds(90, 45, 330, 24);
            _path.Text = defaultDir;
            Controls.Add(_path);

            Button browse = new Button();
            browse.Text = "浏览...";
            browse.SetBounds(428, 44, 76, 26);
            browse.Click += OnBrowse;
            Controls.Add(browse);

            Label note = new Label();
            note.Text = "默认装在当前用户目录下,不需要管理员权限。";
            note.ForeColor = Color.DimGray;
            note.SetBounds(90, 74, 414, 18);
            Controls.Add(note);

            _desktop.Text = "创建桌面快捷方式";
            _desktop.SetBounds(90, 98, 200, 22);
            _desktop.Checked = desktop;
            Controls.Add(_desktop);

            _run.Text = "安装完成后立即运行";
            _run.SetBounds(90, 122, 220, 22);
            _run.Checked = true;
            Controls.Add(_run);

            // ---- X-Plane 插件(可选)----
            _plugin.Text = "同时安装 X-Plane 座舱插件";
            _plugin.SetBounds(90, 150, 260, 22);
            _plugin.Checked = plugin;
            _plugin.CheckedChanged += delegate { UpdatePluginControls(); };
            Controls.Add(_plugin);

            Label lx = new Label();
            lx.Text = "X-Plane 12:";
            lx.SetBounds(16, 180, 70, 20);
            Controls.Add(lx);

            _xplane.SetBounds(90, 177, 330, 24);
            _xplane.Text = xplaneDir;
            Controls.Add(_xplane);

            _xplaneBrowse.Text = "浏览...";
            _xplaneBrowse.SetBounds(428, 176, 76, 26);
            _xplaneBrowse.Click += OnBrowseXPlane;
            Controls.Add(_xplaneBrowse);

            _xplaneNote.Text = "";
            _xplaneNote.ForeColor = Color.DimGray;
            _xplaneNote.SetBounds(90, 204, 414, 18);
            Controls.Add(_xplaneNote);

            _status.SetBounds(16, 236, 488, 18);
            _status.ForeColor = Color.DimGray;
            Controls.Add(_status);

            _install.Text = "安装";
            _install.SetBounds(326, 282, 86, 30);
            _install.Click += OnInstall;
            Controls.Add(_install);

            _cancel.Text = "取消";
            _cancel.SetBounds(418, 282, 86, 30);
            _cancel.Click += delegate { Close(); };
            Controls.Add(_cancel);

            AcceptButton = _install;
            CancelButton = _cancel;

            UpdatePluginControls();
        }

        /// <summary>没勾选插件时,路径行不可编辑,并说明原因。</summary>
        private void UpdatePluginControls()
        {
            bool on = _plugin.Checked;
            _xplane.Enabled = on;
            _xplaneBrowse.Enabled = on;
            if (!on)
            {
                _xplaneNote.Text = "不安装插件,只装桌面程序。";
            }
            else if (_xplane.Text.Trim().Length == 0)
            {
                _xplaneNote.Text = "没找到 X-Plane,请手动选择它的根目录。";
            }
            else if (Program.LooksLikeXPlane(_xplane.Text.Trim()))
            {
                _xplaneNote.Text = "将装到 " + Path.Combine(_xplane.Text.Trim(), @"Resources\plugins\FlightPerf");
            }
            else
            {
                _xplaneNote.Text = "该目录下没有 Resources,可能不是 X-Plane 根目录。";
            }
        }

        /// <summary>
        /// 以管理员身份重新拉起自己,把当前选择原样带过去。
        /// 用户选了受保护目录时,这是比"让他自己右键管理员运行"更省事的做法。
        /// </summary>
        private bool RelaunchElevated(string dir, string xplane, bool plugin, bool desktop)
        {
            try
            {
                string args = "/dir:\"" + dir + "\"";
                if (!desktop) { args += " /nodesktop"; }
                if (plugin)
                {
                    args += " /plugin";
                    if (!string.IsNullOrEmpty(xplane)) { args += " /xplane:\"" + xplane + "\""; }
                }

                ProcessStartInfo si = new ProcessStartInfo();
                si.FileName = Application.ExecutablePath;
                si.Arguments = args;
                si.UseShellExecute = true;
                si.Verb = "runas";           // 触发 UAC
                Process.Start(si);
                return true;
            }
            catch (Exception ex)
            {
                Program.LogError("提权重试失败: " + ex.Message);
                return false;
            }
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "选择安装位置";
                d.SelectedPath = _path.Text;
                if (d.ShowDialog(this) == DialogResult.OK) { _path.Text = d.SelectedPath; }
            }
        }

        private void OnBrowseXPlane(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "选择 X-Plane 12 的根目录(含 Resources 文件夹的那一层)";
                d.SelectedPath = _xplane.Text;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    _xplane.Text = d.SelectedPath;
                    UpdatePluginControls();
                }
            }
        }

        private void OnInstall(object sender, EventArgs e)
        {
            string dir = _path.Text.Trim();
            if (dir.Length == 0) { _status.Text = "请填写安装位置。"; return; }

            string xp = _xplane.Text.Trim();
            if (_plugin.Checked)
            {
                if (xp.Length == 0) { _status.Text = "请指定 X-Plane 根目录,或取消勾选插件。"; return; }
                if (!Program.LooksLikeXPlane(xp))
                {
                    if (MessageBox.Show("该目录下没有 Resources 文件夹,看起来不是 X-Plane 根目录。\n\n仍要继续吗?",
                                        "安装", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        return;
                    }
                }
            }

            _install.Enabled = false;
            _cancel.Enabled = false;
            _status.Text = "正在安装...";
            Application.DoEvents();

            string err = Installer.Install(dir, _desktop.Checked, false, _plugin.Checked, _plugin.Checked ? xp : null);
            if (err != null)
            {
                _status.Text = "安装失败。";

                // 权限类错误:问用户要不要提权重试,而不是让他自己去找管理员运行
                bool perm = err.IndexOf("拒绝", StringComparison.Ordinal) >= 0 ||
                            err.IndexOf("没有权限", StringComparison.Ordinal) >= 0 ||
                            err.IndexOf("无法创建", StringComparison.Ordinal) >= 0 ||
                            err.IndexOf("受系统保护", StringComparison.Ordinal) >= 0;

                if (perm &&
                    MessageBox.Show(err + "\n\n是否以管理员身份重试?",
                                    "安装", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    if (RelaunchElevated(dir, xp, _plugin.Checked, _desktop.Checked)) { Close(); return; }
                    MessageBox.Show("无法提权,可能你点了「否」或在 UAC 里取消。\n请手动右键安装程序 → 以管理员身份运行。",
                                    "安装", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show("安装失败:\n\n" + err, "安装", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                _install.Enabled = true;
                _cancel.Enabled = true;
                return;
            }

            _status.Text = "已安装到 " + dir + (_plugin.Checked ? "  插件已装到 X-Plane" : "");
            Application.DoEvents();

            if (!string.IsNullOrEmpty(Installer.LastWarning))
            {
                _status.Text = "已安装到 " + dir + "(插件未安装)";
                MessageBox.Show("主程序已安装完成。\n\n但插件没有装上:\n\n" + Installer.LastWarning,
                                "安装", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            if (_run.Checked)
            {
                try { Process.Start(Path.Combine(dir, "FlightPerf.exe")); }
                catch { }
            }
            Close();
        }
    }
}
