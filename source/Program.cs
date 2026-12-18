using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BatteryDock
{
    internal static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wparam, IntPtr lparam);
        internal static readonly uint ShowMessage = RegisterWindowMessage("BatteryDock.ShowPanel.2026");

        [STAThread]
        private static int Main(string[] args)
        {
            // A one-shot file export also allows verification without changing a device.
            if (args.Length == 2 && args[0] == "--diagnose")
            {
                try
                {
                    BatteryReading[] result = BatteryReader.ReadAll();
                    File.WriteAllText(args[1], new JavaScriptSerializer().Serialize(result), new UTF8Encoding(false));
                    return 0;
                }
                catch { return 1; }
            }
            bool background = Array.IndexOf(args, "--background") >= 0;
            bool first;
            using (Mutex mutex = new Mutex(true, @"Local\BatteryDock.2026", out first))
            {
                if (!first)
                {
                    if (!background) PostMessage(new IntPtr(0xffff), ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new BatteryWindow(background));
            }
            return 0;
        }
    }

    public sealed class BatteryWindow : Form
    {
        private static Color Background { get { return DockArt.Canvas; } }
        private static Color Foreground { get { return DockArt.Ink; } }
        private static Color Muted { get { return DockArt.Muted; } }
        private readonly BatteryCard card;
        private readonly BatteryCard keyboardCard;
        private readonly DesktopWidget desktopWidget;
        private readonly WidgetSettings widgetSettings;
        private readonly CheckBox widgetSwitch;
        private readonly ToolStripMenuItem widgetMenu;
        private readonly CheckBox nightSwitch;
        private readonly ToolStripMenuItem nightMenu;
        private readonly Label connection;
        private readonly Label stamp;
        private readonly Label note;
        private readonly Button refresh;
        private readonly IntervalPicker interval;
        private readonly CheckBox startup;
        private readonly Label startupHint;
        private readonly NotifyIcon tray;
        private readonly System.Windows.Forms.Timer timer;
        private readonly System.Windows.Forms.Timer deviceRefreshTimer;
        private DeviceConnectionWatcher connectionWatcher;
        private bool connectionEventsAvailable;
        private Icon trayIcon;
        private bool reading;
        private bool quitting;
        private bool resourcesDisposed;
        private bool syncingWidget;
        private bool syncingStartup;
        private bool syncingNight;
        private bool monitoringStarted;
        private bool backgroundLaunchHandled;
        private readonly bool startInBackground;
        private readonly Dictionary<string, DateTime> lastWarnings = new Dictionary<string, DateTime>();

        public BatteryWindow() : this(false) { }

        public BatteryWindow(bool background)
        {
            startInBackground = background;
            widgetSettings = WidgetSettings.Load();
            DockArt.NightMode = widgetSettings.NightMode;
            Text = "电量坞";
            Name = "BatteryWindow";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(580, 862);
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Background;
            ForeColor = Foreground;
            Font = new Font("Microsoft YaHei UI", 9F);
            DoubleBuffered = true;

            Label title = AddLabel("电量坞", 82, 27, 320, 39, 22, Foreground, FontStyle.Bold);
            Label subtitle = AddLabel("你的无线设备，一眼掌握。", 84, 69, 320, 23, 9, Muted, FontStyle.Regular);
            title.MouseDown += DragHeader;
            subtitle.MouseDown += DragHeader;
            Button minimize = MakeButton("−", "MinimizeButton", 490, 18, 30, false);
            minimize.Height = 30;
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            Button close = MakeButton("×", "CloseButton", 530, 18, 30, false);
            close.Height = 30;
            close.Click += delegate { Close(); };
            AddLabel("夜间模式", 420, 68, 78, 22, 8.5F, Muted, FontStyle.Regular);
            nightSwitch = new DockToggle();
            nightSwitch.Name = "NightModeCheckBox";
            nightSwitch.AccessibleName = "夜间模式";
            nightSwitch.SetBounds(506, 65, 46, 26);
            nightSwitch.Checked = widgetSettings.NightMode;
            Controls.Add(nightSwitch);
            nightSwitch.CheckedChanged += delegate { if (!syncingNight) SetNightMode(nightSwitch.Checked, true); };
            AddLabel("我的设备", 28, 120, 240, 26, 11, Foreground, FontStyle.Bold);
            refresh = MakeButton("立即刷新", "RefreshButton", 424, 110, 128, true);
            refresh.Click += delegate { RefreshReading(); };

            card = new BatteryCard();
            card.Name = "BatteryCard";
            card.SetBounds(28, 158, 524, 184);
            Controls.Add(card);
            keyboardCard = new BatteryCard(true);
            keyboardCard.Name = "KeyboardCard";
            keyboardCard.SetBounds(28, 356, 524, 184);
            Controls.Add(keyboardCard);
            connection = AddLabel("正在读取设备…", 30, 828, 390, 22, 8.5F, Muted, FontStyle.Regular);
            connection.Name = "ConnectionStatus";
            stamp = AddLabel("等待首次读取", 30, 553, 524, 22, 8.5F, Muted, FontStyle.Regular);
            stamp.Name = "ReadTime";
            note = AddLabel("电量由设备上报，更新可能略有延迟。", 30, 579, 524, 26, 8.5F, Muted, FontStyle.Regular);
            note.Name = "ReadingDetail";

            SurfacePanel settings = new SurfacePanel();
            settings.Name = "SettingsPanel";
            settings.SetBounds(28, 615, 524, 188);
            Controls.Add(settings);
            Label refreshLabel = AddLabel("刷新频率", 20, 146, 220, 26, 10, Foreground, FontStyle.Regular);
            refreshLabel.BackColor = Color.White;
            settings.Controls.Add(refreshLabel);
            interval = new IntervalPicker();
            interval.Name = "RefreshInterval";
            interval.SetBounds(380, 137, 124, 34);
            interval.SelectedIndex = 1;
            settings.Controls.Add(interval);

            Button exit = MakeButton("退出", "ExitButton", 466, 818, 88, false);
            exit.Height = 30;
            exit.Click += delegate { Quit(); };
            Label startupLabel = AddLabel("开机自启", 20, 10, 260, 27, 10, Foreground, FontStyle.Bold);
            startupLabel.BackColor = Color.White;
            settings.Controls.Add(startupLabel);
            startup = new DockToggle();
            startup.Name = "StartupCheckBox";
            startup.SetBounds(450, 17, 48, 28);
            startup.ForeColor = Foreground;
            startup.Cursor = Cursors.Hand;
            settings.Controls.Add(startup);
            startupHint = AddLabel("", 20, 36, 410, 23, 8.3F, Muted, FontStyle.Regular);
            startupHint.BackColor = Color.White;
            settings.Controls.Add(startupHint);
            startupHint.Name = "StartupStatus";
            startup.CheckedChanged += delegate
            {
                if (syncingStartup) return;
                try { StartupManager.SetEnabled(startup.Checked); }
                catch (Exception)
                {
                    MessageBox.Show(this, "无法更改开机自启，请检查当前用户的启动文件夹是否可写。", "电量坞", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                SyncStartup();
            };
            Activated += delegate { SyncStartup(); };
            SyncStartup();

            Label widgetLabel = AddLabel("桌面小组件", 20, 73, 260, 27, 10, Foreground, FontStyle.Bold);
            widgetLabel.BackColor = Color.White;
            settings.Controls.Add(widgetLabel);
            Label widgetHint = AddLabel("可拖动，右键可置顶", 20, 99, 410, 23, 8.3F, Muted, FontStyle.Regular);
            widgetHint.BackColor = Color.White;
            settings.Controls.Add(widgetHint);
            widgetSwitch = new DockToggle();
            widgetSwitch.Name = "WidgetCheckBox";
            widgetSwitch.AccessibleName = "桌面小组件";
            widgetSwitch.SetBounds(450, 81, 48, 28);
            widgetSwitch.Checked = widgetSettings.Visible;
            settings.Controls.Add(widgetSwitch);
            widgetSwitch.CheckedChanged += delegate
            {
                if (!syncingWidget) SetWidgetVisible(widgetSwitch.Checked, true);
            };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示面板", null, delegate { ShowPanel(); });
            menu.Items.Add("立即刷新", null, delegate { RefreshReading(); });
            widgetMenu = new ToolStripMenuItem("桌面小组件");
            widgetMenu.Checked = widgetSettings.Visible;
            widgetMenu.CheckOnClick = true;
            widgetMenu.CheckedChanged += delegate { if (!syncingWidget) SetWidgetVisible(widgetMenu.Checked, true); };
            menu.Items.Add(widgetMenu);
            nightMenu = new ToolStripMenuItem("夜间模式");
            nightMenu.CheckOnClick = true;
            nightMenu.Checked = widgetSettings.NightMode;
            nightMenu.CheckedChanged += delegate { if (!syncingNight) SetNightMode(nightMenu.Checked, true); };
            menu.Items.Add(nightMenu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Quit(); });
            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.Text = "电量坞 · 正在读取设备";
            trayIcon = NumberIcon("--", Muted);
            tray.Icon = trayIcon;
            Icon = DockArt.BrandIcon();
            tray.Visible = true;
            tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowPanel();
            };
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 60000;
            timer.Tick += delegate { RefreshReading(); };
            deviceRefreshTimer = new System.Windows.Forms.Timer();
            deviceRefreshTimer.Interval = 3000;
            deviceRefreshTimer.Tick += delegate
            {
                // Keep the request pending if another read is still in progress.
                if (reading) return;
                deviceRefreshTimer.Stop();
                RefreshReading();
            };
            interval.SelectedIndexChanged += delegate
            {
                timer.Interval = new int[] { 30000, 60000, 300000 }[interval.SelectedIndex];
            };
            desktopWidget = new DesktopWidget(widgetSettings, ShowPanel, RefreshReading, delegate { SetWidgetVisible(false, true); });
            desktopWidget.NightModeChanged += delegate(bool value) { SetNightMode(value, true); };
            SetNightMode(widgetSettings.NightMode, false);
            Shown += delegate { StartMonitoring(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!quitting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }

        private void SetNightMode(bool value, bool persist)
        {
            syncingNight = true;
            try
            {
                DockArt.NightMode = widgetSettings.NightMode = value;
                nightSwitch.Checked = value;
                nightMenu.Checked = value;
                SuspendLayout();
                ApplyControlTheme(this, false);
                ResumeLayout(false);
                DockArt.ThemeMenu(tray.ContextMenuStrip);
                desktopWidget.ApplyTheme();
                Invalidate(true);
                if (persist) widgetSettings.Save();
            }
            finally { syncingNight = false; }
        }

        private static void ApplyControlTheme(Control control, bool inSurface)
        {
            if (control is SurfacePanel) inSurface = true;
            control.BackColor = inSurface ? DockArt.Surface : DockArt.Canvas;
            control.ForeColor = control is Label && control.Font.Size < 10 ? DockArt.Muted : DockArt.Ink;
            IntervalPicker picker = control as IntervalPicker;
            DockButton button = control as DockButton;
            if (picker != null) picker.ApplyTheme();
            else if (button != null)
            {
                bool primary = button.Name == "RefreshButton";
                button.FillColor = primary ? (DockArt.NightMode ? Color.FromArgb(198, 225, 159) : DockArt.Ink) : DockArt.Canvas;
                button.HoverColor = primary ? (DockArt.NightMode ? Color.FromArgb(212, 237, 176) : Color.FromArgb(57, 81, 67)) : DockArt.Wash;
                button.TextColor = primary ? (DockArt.NightMode ? Color.FromArgb(23, 35, 24) : Color.White) : DockArt.Muted;
            }
            foreach (Control child in control.Controls) ApplyControlTheme(child, inSurface);
            control.Invalidate();
        }

        private void SyncStartup()
        {
            syncingStartup = true;
            try
            {
                startup.Checked = StartupManager.IsEnabled();
                startupHint.Text = startup.Checked ? "已开启，登录后自动驻留托盘" :
                    (StartupManager.IsDisabledByWindows() ? "已在 Windows 启动应用中禁用" : "登录后在托盘安静运行");
            }
            catch
            {
                startup.Checked = false;
                startupHint.Text = "暂时无法读取自启状态";
            }
            finally { syncingStartup = false; }
        }

        private void StartMonitoring()
        {
            if (monitoringStarted || quitting) return;
            monitoringStarted = true;
            try
            {
                connectionWatcher = new DeviceConnectionWatcher();
                connectionWatcher.Changed += OnDeviceConnectionChanged;
                connectionWatcher.Start();
                connectionEventsAvailable = true;
            }
            catch (Exception)
            {
                if (connectionWatcher != null) connectionWatcher.Dispose();
                connectionWatcher = null;
            }
            timer.Start();
            SetWidgetVisible(widgetSettings.Visible, false);
            RefreshReading();
        }

        private void OnDeviceConnectionChanged()
        {
            if (quitting || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(QueueDeviceRefresh)); }
            catch (InvalidOperationException) { } // The window may be closing.
        }

        private void QueueDeviceRefresh()
        {
            if (!monitoringStarted || quitting || IsDisposed) return;
            // A connection can create several profiles and device notifications.
            // Wait for the burst to settle and for Windows to update its record.
            deviceRefreshTimer.Stop();
            deviceRefreshTimer.Start();
        }

        private void SetWidgetVisible(bool value, bool persist)
        {
            syncingWidget = true;
            try
            {
                widgetSettings.Visible = value;
                widgetSwitch.Checked = value;
                widgetMenu.Checked = value;
                if (value)
                {
                    desktopWidget.WindowState = FormWindowState.Normal;
                    desktopWidget.Show();
                }
                else desktopWidget.Hide();
                if (persist) widgetSettings.Save();
            }
            finally { syncingWidget = false; }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && startInBackground && !backgroundLaunchHandled)
            {
                backgroundLaunchHandled = true;
                if (!IsHandleCreated) CreateHandle();
                BeginInvoke(new Action(StartMonitoring));
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        private Label AddLabel(string text, int x, int y, int width, int height, float size, Color color, FontStyle style)
        {
            Label label = new DockLabel();
            label.Text = text;
            label.SetBounds(x, y, width, height);
            label.Font = new Font("Microsoft YaHei UI", size, style);
            label.ForeColor = color;
            Controls.Add(label);
            return label;
        }

        private Button MakeButton(string text, string name, int x, int y, int width, bool primary)
        {
            DockButton button = new DockButton();
            button.Name = name;
            button.Text = text;
            button.SetBounds(x, y, width, 36);
            button.BackColor = Background;
            button.FillColor = primary ? Foreground : Background;
            button.HoverColor = primary ? Color.FromArgb(57, 81, 67) : Color.FromArgb(230, 236, 226);
            button.TextColor = primary ? Color.White : Muted;
            Controls.Add(button);
            return button;
        }

        private async void RefreshReading()
        {
            if (reading || quitting || IsDisposed) return;
            reading = true;
            refresh.Enabled = false;
            refresh.Text = "读取中…";
            try
            {
                BatteryReading[] results = await Task.Run(delegate { return BatteryReader.ReadAll(); });
                if (quitting || IsDisposed) return;
                card.UpdateReading(results[0]);
                keyboardCard.UpdateReading(results[1]);
                desktopWidget.UpdateReadings(results);
                connection.Text = connectionEventsAvailable ? "后台监测中 · 连接变化时自动刷新" : "定时监测中 · 蓝牙连接通知暂不可用";
                stamp.Text = "更新于 " + results[0].ObservedAt.ToString("HH:mm:ss");
                note.Text = "电量来自 Windows 记录，更新可能有延迟；断开时隐藏旧电量。";
                int? lowest = null;
                foreach (BatteryReading item in results)
                    if (item.Connected == true && item.Level.HasValue)
                        lowest = lowest.HasValue ? Math.Min(lowest.Value, item.Level.Value) : item.Level;
                string number = lowest.HasValue ? lowest.Value.ToString() : "--";
                Color tint = !lowest.HasValue ? Color.FromArgb(151, 169, 191) : lowest.Value <= 20 ? Color.FromArgb(255, 124, 133) : lowest.Value < 60 ? Color.FromArgb(255, 207, 111) : Color.FromArgb(110, 231, 191);
                Icon next = NumberIcon(number, tint);
                tray.Icon = next;
                Icon previous = trayIcon;
                trayIcon = next;
                previous.Dispose();
                tray.Text = "电量坞 · 耳机：" + ShortValue(results[0]) + " · 键盘：" + ShortValue(results[1]);

                List<string> lowDevices = new List<string>();
                foreach (BatteryReading item in results)
                {
                    if (item.Level.HasValue && item.Level.Value > 20) lastWarnings.Remove(item.DeviceKey);
                    if (item.Connected != true || !item.Level.HasValue || item.Level.Value > 20) continue;
                    DateTime previousWarning;
                    if (!lastWarnings.TryGetValue(item.DeviceKey, out previousWarning) || DateTime.Now - previousWarning >= TimeSpan.FromMinutes(30))
                    {
                        lowDevices.Add((item.DeviceKey == "GK300" ? "GK300/93" : "W820NB") + " " + item.Level.Value + "%");
                        lastWarnings[item.DeviceKey] = DateTime.Now;
                    }
                }
                if (lowDevices.Count > 0)
                    tray.ShowBalloonTip(6000, "电量坞 · 电量偏低", String.Join("、", lowDevices.ToArray()) + "，请及时充电。", ToolTipIcon.Warning);
            }
            catch (Exception)
            {
                if (!IsDisposed && !quitting)
                {
                    BatteryReading[] unavailable = new BatteryReading[]
                    {
                        new BatteryReading { DeviceKey = "W820NB", DeviceName = "EDIFIER W820NB", ObservedAt = DateTime.Now },
                        new BatteryReading { DeviceKey = "GK300", DeviceName = "AOC GK300/93", ObservedAt = DateTime.Now }
                    };
                    card.UpdateReading(unavailable[0]);
                    keyboardCard.UpdateReading(unavailable[1]);
                    desktopWidget.UpdateReadings(unavailable);
                    connection.Text = "读取暂时失败";
                    note.Text = "可稍后点击刷新。";
                    tray.Text = "电量坞：读取失败";
                    Icon next = NumberIcon("--", Muted);
                    tray.Icon = next;
                    trayIcon.Dispose();
                    trayIcon = next;
                }
            }
            finally
            {
                reading = false;
                if (!IsDisposed && !quitting)
                {
                    refresh.Enabled = true;
                    refresh.Text = "立即刷新";
                }
            }
        }

        private static string ShortValue(BatteryReading item)
        {
            if (item.Connected == false) return "未连接";
            return item.Level.HasValue ? item.Level.Value + "%" + (item.Connected == null ? "(记录)" : "") : "暂无电量";
        }


        private void ShowPanel()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
        private void DragHeader(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Y < 100 * DeviceScale) DragHeader(this, e);
            base.OnMouseDown(e);
        }
        private float DeviceScale { get { return ClientSize.Width / 580F; } }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            // Minimized windows can retain an outer size while their client area
            // is zero. Keep the existing region until normal geometry returns.
            if (WindowState == FormWindowState.Minimized || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            using (GraphicsPath path = DockArt.Round(new RectangleF(0, 0, Width, Height), 22 * DeviceScale))
            {
                Region previous = Region;
                Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DockArt.Mark(g, new RectangleF(28 * DeviceScale, 30 * DeviceScale, 42 * DeviceScale, 42 * DeviceScale));
            using (GraphicsPath edge = DockArt.Round(new RectangleF(0.5F, 0.5F, Width - 1, Height - 1), 22 * DeviceScale))
            using (Pen pen = new Pen(DockArt.Edge)) g.DrawPath(pen, edge);
        }

        private void Quit()
        {
            quitting = true;
            Close();
        }

        protected override void WndProc(ref Message message)
        {
            if ((uint)message.Msg == Program.ShowMessage) ShowPanel();
            // Windows broadcasts DBT_DEVNODES_CHANGED to top-level windows,
            // including this window while it is hidden in the tray.
            if (message.Msg == 0x0219 && message.WParam.ToInt64() == 0x0007)
                QueueDeviceRefresh();
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !resourcesDisposed)
            {
                resourcesDisposed = true;
                quitting = true;
                if (timer != null) { timer.Stop(); timer.Dispose(); }
                if (deviceRefreshTimer != null) { deviceRefreshTimer.Stop(); deviceRefreshTimer.Dispose(); }
                if (connectionWatcher != null)
                {
                    connectionWatcher.Changed -= OnDeviceConnectionChanged;
                    connectionWatcher.Dispose();
                }
                if (desktopWidget != null) desktopWidget.Dispose();
                if (tray != null) { tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
                if (trayIcon != null) trayIcon.Dispose();
                if (Icon != null) Icon.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
        private static Icon NumberIcon(string number, Color color)
        {
            using (Bitmap bitmap = new Bitmap(32, 32))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font font = new Font("Arial", number.Length > 2 ? 17 : 22, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString(number, font, brush, new RectangleF(-1, 0, 34, 32), format);
                IntPtr handle = bitmap.GetHicon();
                try { using (Icon raw = Icon.FromHandle(handle)) return (Icon)raw.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }

}
