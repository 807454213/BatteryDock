using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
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
                    string data = new JavaScriptSerializer().Serialize(result);
                    using (FileStream file = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (StreamWriter writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(data);
                    return 0;
                }
                catch { return 1; }
            }
            bool background = Array.IndexOf(args, "--background") >= 0;
            Action handoff = UpdateInstaller.GetHandoff(args);
            bool first;
            using (Mutex mutex = new Mutex(false, @"Local\BatteryDock.2026", out first))
            {
                if (!first && handoff == null)
                {
                    if (!background) PostMessage(new IntPtr(0xffff), ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var window = new BatteryWindow(background);
                if (handoff != null)
                {
                    EventHandler initialized = null;
                    initialized = delegate { Application.Idle -= initialized; handoff(); };
                    Application.Idle += initialized;
                }
                Application.Run(window);
            }
            return 0;
        }
    }

    public sealed partial class BatteryWindow : Form
    {
        private static Color Background { get { return DockArt.Canvas; } }
        private static Color Foreground { get { return DockArt.Ink; } }
        private static Color Muted { get { return DockArt.Muted; } }
        private readonly BatteryCard card;
        private readonly BatteryCard secondCard;
        private readonly Button manage, prevPage, nextPage, emptyHint;
        private readonly Label heading;
        private readonly ChoicePicker warning;
        private readonly ContextMenuStrip deviceMenu = new ContextMenuStrip();
        private readonly MonitorState monitor = new MonitorState();
        private Snapshot snapshot = new Snapshot();
        private BatteryReading[] selected;
        private int page;
        private int? lastNumber;
        private bool iconReady;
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
        private readonly ChoicePicker interval;
        private readonly CheckBox startup;
        private readonly Label startupHint;
        private readonly NotifyIcon tray;
        private readonly System.Windows.Forms.Timer timer;
        private readonly System.Windows.Forms.Timer deviceRefreshTimer;
        private DeviceConnectionWatcher connectionWatcher;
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
            ClientSize = new Size(580, 684);
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Background;
            ForeColor = Foreground;
            Font = new Font("Microsoft YaHei UI", 9F);
            DoubleBuffered = true;

            Label title = AddLabel("电量坞", 82, 22, 250, 38, 21, Foreground, FontStyle.Bold);
            Label subtitle = AddLabel("蓝牙设备电量", 84, 61, 185, 22, 9, Muted, FontStyle.Regular);
            title.MouseDown += DragHeader;
            subtitle.MouseDown += DragHeader;
            Button minimize = MakeButton("−", "MinimizeButton", 484, 14, 32, false);
            minimize.Height = 30;
            minimize.AccessibleName = "最小化";
            minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            Button close = MakeButton("×", "CloseButton", 524, 14, 32, false);
            close.Height = 30;
            close.AccessibleName = "收起到托盘";
            close.Click += delegate { Close(); };
            AddLabel("夜间模式", 424, 59, 78, 22, 9, Muted, FontStyle.Regular);
            nightSwitch = new DockToggle();
            nightSwitch.Name = "NightModeCheckBox";
            nightSwitch.AccessibleName = "夜间模式";
            nightSwitch.SetBounds(506, 55, 46, 26);
            nightSwitch.Checked = widgetSettings.NightMode;
            Controls.Add(nightSwitch);
            nightSwitch.CheckedChanged += delegate { if (!syncingNight) SetNightMode(nightSwitch.Checked, true); };
            heading = AddLabel("我的设备", 28, 103, 152, 27, 11, Foreground, FontStyle.Bold);
            prevPage = MakeButton("‹", "PreviousPage", 177, 96, 33, false);
            prevPage.AccessibleName = "上一页";
            prevPage.Click += delegate { ChangePage(-1); };
            nextPage = MakeButton("›", "NextPage", 213, 96, 33, false);
            nextPage.AccessibleName = "下一页";
            nextPage.Click += delegate { ChangePage(1); };
            prevPage.Visible = nextPage.Visible = false;
            manage = MakeButton("管理设备", "ManageDevices", 316, 96, 106, false);
            manage.Click += delegate { ShowDevices(); };
            refresh = MakeButton("立即刷新", "RefreshButton", 432, 96, 120, true);
            refresh.Click += delegate { RefreshReading(); };
            card = new BatteryCard();
            card.Name = "FirstDevice";
            card.SetBounds(28, 144, 524, 144);
            Controls.Add(card);
            secondCard = new BatteryCard();
            secondCard.Name = "SecondDevice";
            secondCard.SetBounds(28, 300, 524, 144);
            Controls.Add(secondCard);
            emptyHint = MakeButton("＋  选择其他蓝牙设备", "AddDevice", 28, 315, 524, false);
            emptyHint.Height = 106;
            emptyHint.Visible = false;
            emptyHint.Click += delegate { ShowDevices(); };
            connection = AddLabel("正在读取设备…", 30, 648, 275, 22, 9, Muted, FontStyle.Regular);
            connection.Name = "ConnectionStatus";
            stamp = AddLabel("等待首次读取", 30, 455, 172, 22, 8.5F, Muted, FontStyle.Regular);
            stamp.Name = "ReadTime";
            note = AddLabel("电量由设备上报，更新可能略有延迟。", 212, 455, 340, 22, 8.5F, Muted, FontStyle.Regular);
            note.Name = "ReadingDetail";

            SurfacePanel settings = new SurfacePanel();
            settings.Name = "SettingsPanel";
            settings.SetBounds(28, 487, 524, 144);
            Controls.Add(settings);
            settings.Controls.Add(AddLabel("刷新频率", 19, 100, 96, 25, 9.5F, Foreground, FontStyle.Regular));
            interval = new ChoicePicker(new[] { "30 秒", "1 分钟", "5 分钟" });
            interval.Name = "RefreshInterval";
            interval.AccessibleName = "刷新频率";
            interval.SetBounds(131, 92, 110, 36);
            interval.SelectedIndex = Array.IndexOf(MonitorState.Intervals, widgetSettings.IntervalSeconds);
            settings.Controls.Add(interval);
            settings.Controls.Add(AddLabel("低电量提醒", 282, 100, 108, 25, 9.5F, Foreground, FontStyle.Regular));
            warning = new ChoicePicker(new[] { "关闭", "10%", "20%", "30%", "40%" });
            warning.Name = "WarningThreshold";
            warning.AccessibleName = "低电量提醒";
            warning.SetBounds(393, 92, 110, 36);
            warning.SelectedIndex = Array.IndexOf(MonitorState.Thresholds, widgetSettings.WarningPercent);
            settings.Controls.Add(warning);
            warning.SelectedIndexChanged += delegate
            {
                widgetSettings.WarningPercent = MonitorState.Thresholds[warning.SelectedIndex];
                iconReady = false;
                if (selected != null) Present();
                SaveSettings();
                RefreshReading();
            };
            Button exit = MakeButton("退出", "ExitButton", 470, 639, 82, false);
            exit.Height = 32;
            exit.Click += delegate { Quit(); };
            settings.Controls.Add(AddLabel("开机自启", 19, 14, 160, 25, 10, Foreground, FontStyle.Bold));
            startup = new DockToggle();
            startup.Name = "StartupCheckBox";
            startup.SetBounds(193, 21, 48, 28);
            settings.Controls.Add(startup);
            startupHint = AddLabel("", 19, 41, 172, 24, 8.3F, Muted, FontStyle.Regular);
            settings.Controls.Add(startupHint);
            startupHint.Name = "StartupStatus";
            startup.CheckedChanged += delegate
            {
                if (syncingStartup) return;
                try { StartupManager.SetEnabled(startup.Checked); }
                catch (InvalidOperationException conflict)
                {
                    MessageBox.Show(this, conflict.Message, "电量坞", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception)
                {
                    MessageBox.Show(this, "无法更改开机自启，请检查当前用户的启动文件夹是否可写。", "电量坞", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                SyncStartup();
            };
            Activated += delegate { SyncStartup(); };
            SyncStartup();

            settings.Controls.Add(AddLabel("桌面小组件", 282, 14, 164, 25, 10, Foreground, FontStyle.Bold));
            settings.Controls.Add(AddLabel("可拖动，右键可置顶", 282, 41, 168, 24, 8.3F, Muted, FontStyle.Regular));
            widgetSwitch = new DockToggle();
            widgetSwitch.Name = "WidgetCheckBox";
            widgetSwitch.AccessibleName = "桌面小组件";
            widgetSwitch.SetBounds(455, 21, 48, 28);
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
            ConfigureUpdates(menu);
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
            timer.Interval = widgetSettings.IntervalSeconds * 1000;
            timer.Tick += delegate { EnsureConnectionWatcher(); RefreshReading(); };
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
                widgetSettings.IntervalSeconds = MonitorState.Intervals[interval.SelectedIndex];
                timer.Interval = widgetSettings.IntervalSeconds * 1000;
                SaveSettings();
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
                if (persist) SaveSettings();
            }
            finally { syncingNight = false; }
        }

        private static void ApplyControlTheme(Control control, bool inSurface)
        {
            if (control is SurfacePanel) inSurface = true;
            control.BackColor = inSurface ? DockArt.Surface : DockArt.Canvas;
            control.ForeColor = control is Label && control.Font.Size < 10 ? DockArt.Muted : DockArt.Ink;
            ChoicePicker picker = control as ChoicePicker;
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
                startupHint.Text = startup.Checked ? "登录后驻留托盘" :
                    (StartupManager.IsDisabledByWindows() ? "已被 Windows 禁用" : "当前未开启");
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
            EnsureConnectionWatcher();
            timer.Start();
            ScheduleUpdateCheck(12000);
            SetWidgetVisible(widgetSettings.Visible, false);
            RefreshReading();
        }

        private void EnsureConnectionWatcher()
        {
            if (quitting) return;
            try
            {
                if (connectionWatcher != null)
                {
                    if (connectionWatcher.IsRunning) return;
                    connectionWatcher.Dispose();
                }
                connectionWatcher = new DeviceConnectionWatcher();
                connectionWatcher.Changed += OnDeviceConnectionChanged;
                connectionWatcher.Start();
            }
            catch (Exception)
            {
                if (connectionWatcher != null) connectionWatcher.Dispose();
                connectionWatcher = null;
            }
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
                if (persist) SaveSettings();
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

        private void SaveSettings()
        {
            if (!widgetSettings.Save()) note.Text = "设置未保存，请检查本地文件夹的写入权限。";
        }

        private void ChangePage(int delta)
        {
            page = Math.Max(0, Math.Min((widgetSettings.Devices.Length - 1) / 2, page + delta));
            DisplayPage();
        }

        private void DisplayPage()
        {
            int pages = (selected.Length + 1) / 2;
            page = Math.Min(page, pages - 1);
            int first = 2 * page;
            heading.Text = "我的设备" + (pages > 1 ? "   " + (page + 1) + " / " + pages : "");
            prevPage.Visible = nextPage.Visible = pages > 1;
            prevPage.Enabled = page > 0;
            nextPage.Enabled = page + 1 < pages;
            card.UpdateReading(selected[first], widgetSettings.WarningPercent);
            secondCard.Visible = first + 1 < selected.Length;
            emptyHint.Visible = first + 1 >= selected.Length;
            if (first + 1 < selected.Length) secondCard.UpdateReading(selected[first + 1], widgetSettings.WarningPercent);
        }

        private void ShowDevices()
        {
            PopulateDeviceMenu();
            deviceMenu.Show(manage, new Point(0, manage.Height + 3));
        }

        private void PopulateDeviceMenu()
        {
            while (deviceMenu.Items.Count > 0)
            {
                ToolStripItem old = deviceMenu.Items[0];
                deviceMenu.Items.RemoveAt(0);
                old.Dispose();
            }
            var choices = new List<DeviceChoice>(widgetSettings.Devices);
            foreach (DeviceChoice preset in MonitorState.Defaults())
                if (!choices.Any(d => d.Key == preset.Key)) choices.Add(preset);
            foreach (BatteryReading found in snapshot.Available)
                if (!choices.Any(d => d.Key == found.DeviceKey))
                    choices.Add(new DeviceChoice { Key = found.DeviceKey, Name = MonitorState.Label(found) });

            var title = deviceMenu.Items.Add("选择 1 至 " + MonitorState.MaxDevices + " 台设备");
            title.Enabled = false;
            deviceMenu.Items.Add(new ToolStripSeparator());
            foreach (DeviceChoice device in choices)
            {
                bool active = widgetSettings.Devices.Any(d => d.Key == device.Key);
                BatteryReading reading = snapshot.Available.Find(r => r.DeviceKey == device.Key);
                string state = reading == null ? "未找到" : MonitorState.Status(reading);
                string name = device.Name;
                if (name.Length > 32) name = name.Substring(0, 30) + "…";
                if (choices.Count(d => d.Name == device.Name) > 1 && device.Key.Length >= 4)
                    name += " · " + device.Key.Substring(device.Key.Length - 4);
                var option = new ToolStripMenuItem(name.Replace("&", "&&") + "     " + state);
                option.Checked = active;
                option.Enabled = active ? widgetSettings.Devices.Length > 1 : widgetSettings.Devices.Length < MonitorState.MaxDevices;
                option.Click += delegate
                {
                    var updated = new List<DeviceChoice>(widgetSettings.Devices);
                    if (active) updated.RemoveAll(d => d.Key == device.Key);
                    else updated.Add(device);
                    widgetSettings.Devices = updated.ToArray();
                    if (!active) page = (updated.Count - 1) / 2;
                    Present();
                    SaveSettings();
                };
                deviceMenu.Items.Add(option);
            }
            deviceMenu.Items.Add(new ToolStripSeparator());
            deviceMenu.Items.Add("重新检测设备", null, delegate { RefreshReading(); });
            deviceMenu.Items.Add("恢复默认设备", null, delegate
            {
                widgetSettings.Devices = MonitorState.Defaults();
                Present();
                SaveSettings();
            });
            DockArt.ThemeMenu(deviceMenu);
        }

        private void Present()
        {
            selected = snapshot.Selected(widgetSettings.Devices);
            DisplayPage();
            desktopWidget.UpdateReadings(selected);
            connection.Text = connectionWatcher != null ? "后台监测中 · 连接变化时自动刷新" : "定时监测中 · 蓝牙连接通知暂不可用";
            stamp.Text = (snapshot.Failed ? "读取失败 " : "更新于 ") + snapshot.Time.ToString("HH:mm:ss");
            note.Text = snapshot.Failed ? "暂时无法读取设备，请稍后刷新。" : "电量由 Windows 提供，设备上报可能有延迟。";
            int? lowest = MonitorState.Lowest(selected);
            if (!iconReady || lastNumber != lowest)
            {
                Color tint = !lowest.HasValue ? Color.FromArgb(151, 169, 191) :
                    MonitorState.IsLow(lowest.Value, widgetSettings.WarningPercent) ? Color.FromArgb(255, 124, 133) :
                    lowest.Value < 60 ? Color.FromArgb(255, 207, 111) : Color.FromArgb(110, 231, 191);
                Icon next = NumberIcon(lowest.HasValue ? lowest.Value.ToString() : "--", tint);
                tray.Icon = next;
                trayIcon.Dispose();
                trayIcon = next;
                lastNumber = lowest;
                iconReady = true;
            }
            tray.Text = snapshot.Failed ? "电量坞 · 读取失败" : MonitorState.TrayText(selected);
        }

        private async void RefreshReading()
        {
            if (reading || quitting || IsDisposed) return;
            reading = true;
            refresh.Enabled = false;
            refresh.Text = "读取中…";
            try
            {
                try { snapshot = await Task.Run(() => BatteryReader.Scan()); }
                catch (Exception) { snapshot = new Snapshot { Failed = true }; }
                if (quitting || IsDisposed) return;
                Present();
                string[] low = monitor.Warnings(selected, widgetSettings.WarningPercent, DateTime.UtcNow);
                if (low.Length > 0)
                {
                    string message = String.Join("、", low);
                    if (message.Length > 220) message = low.Length + " 台设备电量偏低";
                    tray.ShowBalloonTip(6000, "电量坞 · 电量偏低", message + "，请及时充电。", ToolTipIcon.Warning);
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
            if (e.Y < 90 * DeviceScale) DragHeader(this, e);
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
            DockArt.Mark(g, new RectangleF(28 * DeviceScale, 25 * DeviceScale, 42 * DeviceScale, 42 * DeviceScale));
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
            if (monitoringStarted && message.Msg == 0x0218 && message.WParam.ToInt64() == 0x0012)
            {
                EnsureConnectionWatcher();
                QueueDeviceRefresh();
            }
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !resourcesDisposed)
            {
                resourcesDisposed = true;
                quitting = true;
                if (timer != null) { timer.Stop(); timer.Dispose(); }
                updateTimer.Dispose();
                if (deviceRefreshTimer != null) { deviceRefreshTimer.Stop(); deviceRefreshTimer.Dispose(); }
                if (connectionWatcher != null)
                {
                    connectionWatcher.Changed -= OnDeviceConnectionChanged;
                    connectionWatcher.Dispose();
                }
                deviceMenu.Dispose();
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
