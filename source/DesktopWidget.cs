using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BatteryDock
{
    public sealed class DesktopWidget : Form
    {
        private readonly WidgetSettings settings;
        private readonly Action openPanel;
        private readonly Action refresh;
        private readonly Action hideWidget;
        private BatteryReading[] readings;
        private int LogicalHeight { get { return 84 + 68 * (readings == null ? settings.Devices.Length : readings.Length); } }
        private readonly ContextMenuStrip menu;
        private readonly Timer positionTimer;
        private readonly ToolStripMenuItem nightItem;
        private bool syncingTheme;
        public event Action<bool> NightModeChanged;

        public DesktopWidget(WidgetSettings preferences, Action open, Action read, Action hide)
        {
            settings = preferences;
            openPanel = open;
            refresh = read;
            hideWidget = hide;
            Name = "DesktopWidget";
            Text = "电量坞 · 桌面小组件";
            AccessibleName = Text;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(312, LogicalHeight);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = DockArt.Canvas;
            DoubleBuffered = true;
            TopMost = settings.TopMost;
            RestorePosition();
            positionTimer = new Timer();
            positionTimer.Interval = 300;
            positionTimer.Tick += delegate
            {
                positionTimer.Stop();
                if (WindowState != FormWindowState.Normal || ClientSize.Width < 1 || ClientSize.Height < 1) return;
                settings.X = Left;
                settings.Y = Top;
                settings.Save();
            };
            menu = new ContextMenuStrip();
            menu.Items.Add("打开面板", null, delegate { openPanel(); });
            menu.Items.Add("立即刷新", null, delegate { refresh(); });
            ToolStripMenuItem top = new ToolStripMenuItem("置顶显示");
            top.Checked = TopMost;
            top.CheckOnClick = true;
            top.CheckedChanged += delegate { TopMost = top.Checked; settings.TopMost = top.Checked; settings.Save(); };
            menu.Items.Add(top);
            nightItem = new ToolStripMenuItem("夜间模式");
            nightItem.CheckOnClick = true;
            nightItem.CheckedChanged += delegate
            {
                if (syncingTheme) return;
                if (NightModeChanged != null) NightModeChanged(nightItem.Checked);
                else
                {
                    DockArt.NightMode = settings.NightMode = nightItem.Checked;
                    settings.Save();
                    ApplyTheme();
                }
            };
            menu.Items.Add(nightItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("隐藏小组件", null, delegate { hideWidget(); });
            ContextMenuStrip = menu;
            ApplyTheme();
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    hideWidget();
                }
            };
        }

        internal void ApplyTheme()
        {
            BackColor = DockArt.Canvas;
            syncingTheme = true;
            try { nightItem.Checked = DockArt.NightMode; }
            finally { syncingTheme = false; }
            DockArt.ThemeMenu(menu);
            Invalidate();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams value = base.CreateParams; value.ExStyle |= 0x80; return value; }
        }
        private void RestorePosition()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            if (settings.X.HasValue && settings.Y.HasValue)
            {
                Rectangle saved = new Rectangle(settings.X.Value, settings.Y.Value, Width, Height);
                foreach (Screen screen in Screen.AllScreens)
                {
                    Rectangle visible = Rectangle.Intersect(screen.WorkingArea, saved);
                    if (visible.Width >= 80 && visible.Height >= 40)
                    {
                        area = screen.WorkingArea;
                        Location = new Point(Math.Max(area.Left, Math.Min(saved.X, area.Right - Width)),
                            Math.Max(area.Top, Math.Min(saved.Y, area.Bottom - Height)));
                        return;
                    }
                }
            }
            Location = new Point(Math.Max(area.Left, area.Right - Width - 24), Math.Max(area.Top, area.Bottom - Height - 24));
        }
        public void UpdateReadings(BatteryReading[] values)
        {
            readings = values;
            int desiredHeight = (int)Math.Round(LogicalHeight * ClientSize.Width / 312F);
            if (desiredHeight > 0 && ClientSize.Height != desiredHeight)
            {
                ClientSize = new Size(ClientSize.Width, desiredHeight);
                Rectangle area = Screen.FromControl(this).WorkingArea;
                if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
            }
            AccessibleDescription = String.Join("，", Array.ConvertAll(values,
                item => MonitorState.Label(item) + " " + MonitorState.Status(item)));
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(ClientSize.Width / 312F, ClientSize.Height / (float)LogicalHeight);
            DockArt.Fill(g, new RectangleF(0, 0, 312, LogicalHeight), 20, DockArt.Canvas);
            using (GraphicsPath edge = DockArt.Round(new RectangleF(0.5F, 0.5F, 311, LogicalHeight - 1), 20))
            using (Pen pen = new Pen(DockArt.Edge)) g.DrawPath(pen, edge);
            DockArt.Mark(g, new RectangleF(16, 14, 22, 22));
            DockArt.Text(g, "电量坞", new RectangleF(46, 13, 200, 25), 10, DockArt.Ink, FontStyle.Bold, false);
            DockArt.Text(g, "×", new RectangleF(278, 10, 22, 28), 12, DockArt.Muted, FontStyle.Regular, true);
            int count = readings == null ? settings.Devices.Length : readings.Length;
            for (int i = 0; i < count; i++)
            {
                string key = readings == null ? settings.Devices[i].Key : readings[i].DeviceKey;
                string name = readings == null ? settings.Devices[i].Name : MonitorState.Label(readings[i]);
                DrawRow(g, i, 54 + i * 68, name, key);
            }
            string stamp = readings == null || readings.Length == 0 ? "等待读取" : "更新于 " + readings[0].ObservedAt.ToString("HH:mm");
            DockArt.Text(g, stamp, new RectangleF(17, LogicalHeight - 25, 190, 18), 7.5F, DockArt.Muted, FontStyle.Regular, false);
            DockArt.Text(g, "打开面板", new RectangleF(222, LogicalHeight - 28, 74, 24), 8, DockArt.Green, FontStyle.Regular, true);
        }
        private void DrawRow(Graphics g, int index, int y, string name, string key)
        {
            BatteryReading item = readings != null && readings.Length > index ? readings[index] : null;
            int? level = item == null ? null : item.Level;
            Color color = item != null && item.Connected == true ?
                BatteryCard.LevelColor(level, settings.WarningPercent) : DockArt.Muted;
            DockArt.Fill(g, new RectangleF(14, y, 284, 62), 12, DockArt.Surface);
            using (Pen pen = new Pen(DockArt.Ink, 2))
            {
                if (key != "GK300" && key != "W820NB")
                {
                    GraphicsState iconState = g.Save();
                    g.TranslateTransform(13, y + 1);
                    g.ScaleTransform(0.29F, 0.29F);
                    BatteryCard.Bluetooth(g);
                    g.Restore(iconState);
                }
                else if (key == "GK300")
                {
                    using (GraphicsPath outline = DockArt.Round(new RectangleF(25, y + 15, 28, 20), 4)) g.DrawPath(pen, outline);
                    for (int row = 0; row < 2; row++) for (int col = 0; col < 4; col++)
                        DockArt.Fill(g, new RectangleF(29 + col * 5, y + 19 + row * 5, 3, 3), 0.8F, DockArt.Muted);
                    g.DrawLine(pen, 33, y + 30, 45, y + 30);
                }
                else
                {
                    g.DrawArc(pen, 28, y + 11, 22, 23, 180, 180);
                    DockArt.Fill(g, new RectangleF(25, y + 22, 7, 14), 3, DockArt.Ink);
                    DockArt.Fill(g, new RectangleF(46, y + 22, 7, 14), 3, DockArt.Ink);
                }
            }
            DockArt.Text(g, name, new RectangleF(65, y + 8, 138, 21), 9.5F, DockArt.Ink, FontStyle.Bold, false);
            string state = item == null ? "正在读取" : item.Connected == false ? "未连接" :
                item.Connected == null ? (level.HasValue ? "上次记录 · 状态未知" : "状态未知") : level.HasValue ? "已连接" : "暂无电量上报";
            DockArt.Text(g, state, new RectangleF(65, y + 30, 148, 16), 7.5F, DockArt.Muted, FontStyle.Regular, false);
            DockArt.Text(g, level.HasValue ? level.Value + "%" : "—", new RectangleF(202, y + 10, 86, 32), 17.5F, level.HasValue ? color : DockArt.Muted, FontStyle.Bold, true);
            DockArt.Fill(g, new RectangleF(65, y + 51, 219, 4), 2, DockArt.Track);
            if (level.HasValue && level.Value > 0) DockArt.Fill(g, new RectangleF(65, y + 51, Math.Max(4, 219F * level.Value / 100), 4), 2, color);
        }
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wparam, IntPtr lparam);
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            float x = e.X * 312F / ClientSize.Width;
            float y = e.Y * (float)LogicalHeight / ClientSize.Height;
            if (x >= 274 && y < 44) { hideWidget(); return; }
            if (x >= 215 && y >= LogicalHeight - 32) { openPanel(); return; }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }
        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (positionTimer == null || !Visible || WindowState != FormWindowState.Normal || ClientSize.Width < 1) return;
            positionTimer.Stop();
            positionTimer.Start();
        }
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (WindowState == FormWindowState.Minimized || ClientSize.Width < 1 || ClientSize.Height < 1) return;
            using (GraphicsPath path = DockArt.Round(new RectangleF(0, 0, Width, Height), 20 * ClientSize.Width / 312F))
            {
                Region previous = Region;
                Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (positionTimer != null) { positionTimer.Stop(); positionTimer.Dispose(); }
                if (menu != null) menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
