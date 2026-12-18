using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BatteryDock
{
    public sealed partial class BatteryWindow
    {
        private readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        private Button updateButton;
        private ToolStripMenuItem updateMenu, autoMenu;
        private UpdateWindow updateWindow;
        private bool checkingUpdates;
        private string notifiedVersion;

        private void ConfigureUpdates(ContextMenuStrip menu)
        {
            updateButton = MakeButton("检查更新", "CheckUpdates", 306, 639, 156, false);
            updateButton.Height = 32;
            updateButton.Click += delegate { OpenUpdates(); };
            updateMenu = new ToolStripMenuItem("检查更新…");
            updateMenu.Click += delegate { OpenUpdates(); };
            menu.Items.Add(updateMenu);
            autoMenu = new ToolStripMenuItem("自动检查更新");
            autoMenu.Checked = widgetSettings.CheckUpdates;
            autoMenu.CheckOnClick = true;
            autoMenu.CheckedChanged += delegate { SetAutoUpdates(autoMenu.Checked); };
            menu.Items.Add(autoMenu);
            menu.Items.Add(new ToolStripSeparator());
            updateTimer.Tick += delegate
            {
                ScheduleUpdateCheck(24 * 60 * 60 * 1000);
                if (updateWindow == null) CheckForUpdates();
            };
        }

        private void SetAutoUpdates(bool value)
        {
            if (widgetSettings.CheckUpdates == value) return;
            widgetSettings.CheckUpdates = autoMenu.Checked = value;
            if (updateWindow != null) updateWindow.SetAuto(value);
            SaveSettings();
            ScheduleUpdateCheck(24 * 60 * 60 * 1000);
        }

        private void ScheduleUpdateCheck(int delay)
        {
            updateTimer.Stop();
            if (quitting || !widgetSettings.CheckUpdates) return;
            updateTimer.Interval = delay;
            updateTimer.Start();
        }

        private void OpenUpdates()
        {
            if (quitting) return;
            if (updateWindow != null) { updateWindow.Activate(); return; }
            using (var dialog = new UpdateWindow(widgetSettings.CheckUpdates, SetAutoUpdates, CheckForUpdates))
            {
                updateWindow = dialog;
                try
                {
                    dialog.Shown += delegate { CheckForUpdates(); };
                    if (Visible && WindowState == FormWindowState.Normal) dialog.ShowDialog(this);
                    else dialog.ShowDialog();
                    if (dialog.Installed) Quit();
                }
                finally { updateWindow = null; }
            }
        }

        private async void CheckForUpdates()
        {
            if (checkingUpdates || quitting || IsDisposed) return;
            checkingUpdates = true;
            if (updateWindow != null) updateWindow.Checking();
            try
            {
                ReleaseInfo release = await Task.Run(() => GitHubUpdates.Check());
                if (quitting || IsDisposed) return;
                updateMenu.Text = updateButton.Text = release == null ? "检查更新" : "更新至 v" + release.Version;
                if (updateWindow != null) updateWindow.ShowRelease(release);
                else if (release != null && widgetSettings.CheckUpdates && notifiedVersion != release.Version.ToString())
                {
                    notifiedVersion = release.Version.ToString();
                    tray.ShowBalloonTip(8000, "电量坞 · 发现新版 v" + release.Version,
                        "打开面板或右键托盘图标，选择「更新至 v" + release.Version + "」查看详情。", ToolTipIcon.Info);
                }
                ScheduleUpdateCheck(24 * 60 * 60 * 1000);
            }
            catch (Exception error)
            {
                if (quitting || IsDisposed) return;
                if (updateWindow != null) updateWindow.CheckFailed(error);
                ScheduleUpdateCheck(60 * 60 * 1000);
            }
            finally { checkingUpdates = false; }
        }
    }

    internal sealed class UpdateWindow : Form
    {
        private readonly Label heading, status;
        private readonly TextBox notes;
        private readonly DockButton primary, dismiss;
        private readonly Action check;
        private readonly DockToggle toggle;
        private ReleaseInfo release;
        private CancellationTokenSource downloading;
        private bool installing;
        internal bool Installed { get; private set; }

        internal UpdateWindow(bool auto, Action<bool> setAuto, Action checkUpdates)
        {
            check = checkUpdates;
            Text = "电量坞 · 软件更新";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(462, 358);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MaximizeBox = MinimizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            BackColor = DockArt.Canvas;
            ForeColor = DockArt.Ink;
            Font = new Font("Microsoft YaHei UI", 9F);
            heading = new Label { Font = new Font(Font.FontFamily, 15F, FontStyle.Bold), AutoEllipsis = true };
            heading.SetBounds(22, 17, 420, 36);
            Controls.Add(heading);
            status = new Label { ForeColor = DockArt.Muted, AutoEllipsis = true };
            status.SetBounds(24, 57, 418, 25);
            Controls.Add(status);
            var surface = new Panel { BackColor = DockArt.Surface };
            surface.SetBounds(24, 88, 414, 148);
            Controls.Add(surface);
            notes = new TextBox {
                ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, TabStop = false,
                BackColor = DockArt.Surface, ForeColor = DockArt.Ink, BorderStyle = BorderStyle.None
            };
            notes.SetBounds(13, 12, 390, 124);
            surface.Controls.Add(notes);
            toggle = new DockToggle { Checked = auto, Name = "AutoUpdates", AccessibleName = "自动检查更新", BackColor = DockArt.Canvas };
            toggle.SetBounds(26, 251, 44, 25);
            toggle.CheckedChanged += delegate { setAuto(toggle.Checked); };
            Controls.Add(toggle);
            var autoLabel = new Label { Text = "启动后和每 24 小时自动检查", ForeColor = DockArt.Muted };
            autoLabel.SetBounds(79, 255, 352, 24);
            Controls.Add(autoLabel);
            var github = ButtonAt("GitHub 发布页", 20, 121, false);
            github.Click += delegate
            {
                try { Process.Start(GitHubUpdates.Releases + "/latest"); }
                catch (Exception) { notes.Text = "请在浏览器中打开 " + GitHubUpdates.Releases + "/latest"; }
            };
            dismiss = ButtonAt("关闭", 200, 90, false);
            dismiss.Click += delegate { Close(); };
            primary = ButtonAt("检查更新", 298, 140, true);
            primary.Click += delegate { if (release == null) check(); else DownloadAndInstall(); };
            CancelButton = dismiss;
            Checking();
        }

        private DockButton ButtonAt(string caption, int x, int width, bool accent)
        {
            var button = new DockButton {
                Text = caption, BackColor = BackColor, FillColor = accent ? DockArt.Green : BackColor,
                HoverColor = accent ? DockArt.Ink : DockArt.Wash,
                TextColor = accent ? DockArt.Canvas : DockArt.Ink
            };
            button.SetBounds(x, 297, width, 38);
            Controls.Add(button);
            return button;
        }

        internal void SetAuto(bool value) { toggle.Checked = value; }

        internal void Checking()
        {
            release = null;
            heading.Text = "正在检查更新…";
            status.Text = "当前版本 v" + GitHubUpdates.Current;
            notes.Text = "正在连接 GitHub，获取最新正式版信息。";
            primary.Text = "检查中…";
            primary.Enabled = false;
        }

        internal void ShowRelease(ReleaseInfo value)
        {
            if (downloading != null) return;
            release = value;
            heading.Text = value == null ? "已是最新版本" : "发现新版 v" + value.Version;
            status.Text = "当前版本 v" + GitHubUpdates.Current + (value == null ? "" : "    ·    安装后自动重启电量坞");
            notes.Text = value == null ? "目前没有可用的新版本。自动检查只会在发现新版时提醒你，下载和安装由你决定。" :
                String.IsNullOrWhiteSpace(value.Notes) ? "此版本没有附加说明。" :
                value.Notes.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            primary.Text = value == null ? "再次检查" : "下载并安装";
            dismiss.Text = value == null ? "关闭" : "稍后";
            primary.Enabled = true;
        }

        internal void CheckFailed(Exception error)
        {
            heading.Text = "暂时无法检查更新";
            notes.Text = error is InvalidDataException ? error.Message :
                "无法获取 GitHub 发布信息，请检查网络后重试，也可以打开发布页查看。";
            primary.Text = "重试";
            primary.Enabled = true;
        }

        private async void DownloadAndInstall()
        {
            if (downloading != null || release == null) return;
            primary.Enabled = false;
            dismiss.Text = "取消";
            heading.Text = "正在下载 v" + release.Version;
            primary.Text = "下载中…";
            using (var cancel = new CancellationTokenSource())
            {
                downloading = cancel;
                try
                {
                    var progress = new Progress<int>(percent =>
                    {
                        if (!IsDisposed && !installing && downloading == cancel)
                            primary.Text = percent < 100 ? "已下载 " + percent + "%" : "校验中…";
                    });
                    byte[] bytes = await Task.Run(() => GitHubUpdates.Download(release, cancel.Token, progress));
                    if (cancel.IsCancellationRequested || IsDisposed) return;
                    installing = true;
                    dismiss.Enabled = false;
                    heading.Text = "正在安装 v" + release.Version;
                    primary.Text = "正在重启…";
                    status.Text = "将保留设备和界面设置。";
                    await Task.Run(() => UpdateInstaller.Install(bytes, release.Version, false));
                    Installed = true;
                }
                catch (Exception error)
                {
                    if (IsDisposed || cancel.IsCancellationRequested) return;
                    heading.Text = installing ? "安装未完成" : "下载未完成";
                    status.Text = "当前版本 v" + GitHubUpdates.Current;
                    notes.Text = error is InvalidDataException ? error.Message :
                        installing ? "请确认程序所在文件夹可写，或从 GitHub 发布页手动更新。\r\n\r\n" + error.Message :
                        "请检查网络后重试，或打开 GitHub 发布页手动下载。";
                    release = null;
                    dismiss.Enabled = primary.Enabled = true;
                    dismiss.Text = "关闭";
                    primary.Text = "重新检查";
                }
                finally { downloading = null; installing = false; }
                if (Installed) Close();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (installing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            else if (downloading != null) downloading.Cancel();
            base.OnFormClosing(e);
        }
    }
}
