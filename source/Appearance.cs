using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BatteryDock
{
    internal static class DockArt
    {
        internal static bool NightMode;
        internal static Color Ink { get { return NightMode ? Color.FromArgb(231, 239, 231) : Color.FromArgb(34, 54, 47); } }
        internal static Color Muted { get { return NightMode ? Color.FromArgb(151, 169, 158) : Color.FromArgb(90, 109, 100); } }
        internal static Color Canvas { get { return NightMode ? Color.FromArgb(18, 25, 21) : Color.FromArgb(245, 247, 244); } }
        internal static Color Green { get { return NightMode ? Color.FromArgb(174, 215, 145) : Color.FromArgb(46, 124, 88); } }
        internal static Color Surface { get { return NightMode ? Color.FromArgb(28, 38, 31) : Color.White; } }
        internal static Color Edge { get { return NightMode ? Color.FromArgb(52, 68, 55) : Color.FromArgb(219, 226, 215); } }
        internal static Color Wash { get { return NightMode ? Color.FromArgb(37, 53, 40) : Color.FromArgb(239, 244, 234); } }
        internal static Color Track { get { return NightMode ? Color.FromArgb(49, 65, 52) : Color.FromArgb(234, 240, 231); } }
        internal static Color Divider { get { return NightMode ? Color.FromArgb(43, 57, 46) : Color.FromArgb(237, 241, 235); } }
        internal static Color Positive { get { return NightMode ? Color.FromArgb(38, 58, 40) : Color.FromArgb(236, 245, 233); } }
        internal static Color ToggleOff { get { return NightMode ? Color.FromArgb(74, 89, 78) : Color.FromArgb(215, 223, 216); } }

        internal static void ThemeMenu(ContextMenuStrip menu)
        {
            menu.Renderer = new DockMenuRenderer();
            menu.BackColor = Surface;
            menu.ForeColor = Ink;
            foreach (ToolStripItem item in menu.Items) item.ForeColor = Ink;
        }

        internal static GraphicsPath Round(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
        internal static void Fill(Graphics g, RectangleF bounds, float radius, Color color)
        { using (GraphicsPath shape = Round(bounds, radius)) using (Brush brush = new SolidBrush(color)) g.FillPath(brush, shape); }

        internal static void Text(Graphics g, string text, RectangleF rect, float size, Color color, FontStyle style, bool centered)
        {
            using (Font font = new Font("Microsoft YaHei UI", size * 96F / 72F, style, GraphicsUnit.Pixel))
            using (Brush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = centered ? StringAlignment.Center : StringAlignment.Near;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, font, brush, rect, format);
            }
        }
        internal static void Mark(Graphics g, RectangleF rect)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(rect.X, rect.Y);
            g.ScaleTransform(rect.Width / 48F, rect.Height / 48F);
            Fill(g, new RectangleF(0, 0, 48, 48), 15, Color.FromArgb(34, 54, 47));
            Color lime = Color.FromArgb(210, 239, 160);
            Fill(g, new RectangleF(11, 25, 6, 12), 3, lime);
            Fill(g, new RectangleF(21, 18, 6, 19), 3, lime);
            Fill(g, new RectangleF(31, 11, 6, 26), 3, lime);
            g.Restore(state);
        }
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        internal static Icon BrandIcon()
        {
            using (Bitmap bitmap = new Bitmap(64, 64))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Mark(graphics, new RectangleF(1, 1, 62, 62));
                IntPtr handle = bitmap.GetHicon();
                try { using (Icon icon = Icon.FromHandle(handle)) return (Icon)icon.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }

    internal sealed class DockMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return DockArt.Surface; } }
        public override Color ImageMarginGradientBegin { get { return DockArt.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return DockArt.Surface; } }
        public override Color ImageMarginGradientEnd { get { return DockArt.Surface; } }
        public override Color MenuBorder { get { return DockArt.Edge; } }
        public override Color MenuItemSelected { get { return DockArt.Wash; } }
        public override Color MenuItemBorder { get { return DockArt.Edge; } }
        public override Color MenuItemSelectedGradientBegin { get { return DockArt.Wash; } }
        public override Color MenuItemSelectedGradientEnd { get { return DockArt.Wash; } }
        public override Color MenuItemPressedGradientBegin { get { return DockArt.Wash; } }
        public override Color MenuItemPressedGradientMiddle { get { return DockArt.Wash; } }
        public override Color MenuItemPressedGradientEnd { get { return DockArt.Wash; } }
        public override Color CheckBackground { get { return DockArt.Wash; } }
        public override Color CheckSelectedBackground { get { return DockArt.Wash; } }
        public override Color CheckPressedBackground { get { return DockArt.Wash; } }
        public override Color SeparatorDark { get { return DockArt.Divider; } }
        public override Color SeparatorLight { get { return DockArt.Divider; } }
    }
    internal sealed class DockMenuRenderer : ToolStripProfessionalRenderer
    {
        internal DockMenuRenderer() : base(new DockMenuColors()) { }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using (Pen pen = new Pen(DockArt.Green, 2))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle box = e.ImageRectangle;
                e.Graphics.DrawLines(pen, new Point[] { new Point(box.Left + 3, box.Top + 8), new Point(box.Left + 6, box.Top + 11), new Point(box.Left + 13, box.Top + 4) });
            }
        }
    }

    internal sealed class DockLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (Brush brush = new SolidBrush(ForeColor))
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.EllipsisWord;
                e.Graphics.DrawString(Text, Font, brush, ClientRectangle, format);
            }
        }
    }

    internal class DockButton : Button
    {
        internal Color FillColor = DockArt.Surface;
        internal Color HoverColor = Color.FromArgb(233, 239, 233);
        internal Color TextColor = DockArt.Ink;
        internal bool DrawBorder;
        private bool hovered;
        private bool pressed;
        internal DockButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(BackColor);
            RectangleF box = new RectangleF(1, 1, Width - 2, Height - 2);
            Color fill = hovered || pressed ? HoverColor : FillColor;
            DockArt.Fill(g, box, Height * 0.28F, fill);
            if (DrawBorder || (Focused && ShowFocusCues))
            {
                using (GraphicsPath path = DockArt.Round(box, Height * 0.28F))
                using (Pen pen = new Pen(Focused && ShowFocusCues ? DockArt.Green : DockArt.Edge)) g.DrawPath(pen, path);
            }
            using (Brush brush = new SolidBrush(Enabled ? TextColor : Color.FromArgb(149, 160, 153)))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, Font, brush, box, format);
            }
        }
    }

    internal sealed class ChoicePicker : DockButton
    {
        private int selectedIndex;
        internal event EventHandler SelectedIndexChanged;
        private readonly ContextMenuStrip options = new ContextMenuStrip();
        private readonly string[] captions;
        internal int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (value < 0 || value >= captions.Length) return;
                if (selectedIndex == value && Text.Length > 0) return;
                selectedIndex = value;
                for (int i = 0; i < options.Items.Count; i++)
                    ((ToolStripMenuItem)options.Items[i]).Checked = i == value;
                Text = captions[value] + "   ⌄";
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }
        internal ChoicePicker(string[] labels)
        {
            captions = labels;
            DrawBorder = true;
            FillColor = Color.White;
            BackColor = Color.White;
            options.ShowImageMargin = true;
            options.Font = new Font("Microsoft YaHei UI", 9F);
            for (int i = 0; i < captions.Length; i++)
            {
                int index = i;
                options.Items.Add(captions[i], null, delegate { SelectedIndex = index; });
            }
            Click += delegate { options.Show(this, new Point(0, Height + 3)); };
            SelectedIndex = 0;
        }
        internal void ApplyTheme()
        {
            BackColor = FillColor = DockArt.Surface;
            HoverColor = DockArt.Wash;
            TextColor = DockArt.Ink;
            DockArt.ThemeMenu(options);
            Invalidate();
        }
        protected override void Dispose(bool disposing) { if (disposing) options.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class DockToggle : CheckBox
    {
        internal DockToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            AccessibleName = "开机自启";
            BackColor = Color.White;
        }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF track = new RectangleF(1, 2, Width - 2, Height - 4);
            DockArt.Fill(g, track, track.Height / 2, Checked ? DockArt.Green : DockArt.ToggleOff);
            float diameter = track.Height - 6;
            using (Brush brush = new SolidBrush(Checked && DockArt.NightMode ? Color.FromArgb(23, 35, 24) : Color.White))
                g.FillEllipse(brush, Checked ? track.Right - diameter - 3 : track.Left + 3, track.Y + 3, diameter, diameter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    internal sealed class SurfacePanel : Panel
    {
        internal int[] Dividers = new int[] { 74 };
        internal SurfacePanel() { DoubleBuffered = true; BackColor = Color.White; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            DockArt.Fill(g, new RectangleF(0, 0, Width, Height), 20F * Width / 524F, DockArt.Surface);
            float scale = Width / 524F;
            using (Pen line = new Pen(DockArt.Divider))
            {
                foreach (int y in Dividers) g.DrawLine(line, 20 * scale, y * scale, Width - 20 * scale, y * scale);
                g.DrawLine(line, Width / 2F, 16 * scale, Width / 2F, Height - 16 * scale);
            }
        }
    }

    internal sealed class BatteryCard : Control
    {
        private BatteryReading current;
        private int threshold;
        internal BatteryCard()
        {
            DoubleBuffered = true;
            BackColor = DockArt.Canvas;
            AccessibleName = "设备电量";
            AccessibleRole = AccessibleRole.Graphic;
        }
        internal void UpdateReading(BatteryReading reading, int warningPercent)
        {
            threshold = warningPercent;
            current = reading;
            AccessibleDescription = MonitorState.Label(reading) + "，" + MonitorState.Status(reading);
            Invalidate();
        }
        internal static Color LevelColor(int? level, int warningPercent)
        {
            return !level.HasValue ? DockArt.Muted : MonitorState.IsLow(level.Value, warningPercent) ?
                (DockArt.NightMode ? Color.FromArgb(255, 149, 136) : Color.FromArgb(204, 87, 76)) :
                level.Value < 60 ? (DockArt.NightMode ? Color.FromArgb(232, 193, 107) : Color.FromArgb(182, 132, 41)) : DockArt.Green;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(Width / 524F, Height / 144F);
            DockArt.Fill(g, new RectangleF(0, 2, 524, 142), 22, DockArt.Edge);
            DockArt.Fill(g, new RectangleF(0, 0, 524, 141), 22, DockArt.Surface);
            GraphicsState illustration = g.Save();
            g.TranslateTransform(14, -2);
            g.ScaleTransform(0.82F, 0.82F);
            using (Brush wash = new SolidBrush(DockArt.Wash)) g.FillEllipse(wash, 23, 17, 138, 138);
            bool keyboard = current != null && current.DeviceKey == "GK300";
            bool generic = current != null && current.DeviceKey != "W820NB" && !keyboard;
            if (generic) Bluetooth(g);
            else if (keyboard) Keyboard(g);
            else
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(15, 6);
                g.ScaleTransform(0.63F, 0.63F);
                Headphones(g);
                g.Restore(state);
            }

            g.Restore(illustration);
            int? level = current == null ? null : current.Level;
            bool online = current != null && current.Connected == true;
            Color tint = online ? LevelColor(level, threshold) : DockArt.Muted;
            DockArt.Text(g, generic ? "B L U E T O O T H" : keyboard ? "A O C" : "E D I F I E R", new RectangleF(158, 12, 320, 18), 7.5F, DockArt.Muted, FontStyle.Regular, false);
            DockArt.Text(g, current == null ? "读取中" : MonitorState.Label(current), new RectangleF(155, 30, 209, 34), generic ? 13 : 19, DockArt.Ink, FontStyle.Bold, false);
            DockArt.Fill(g, new RectangleF(158, 70, online ? 72 : 94, 23), 11.5F, online ? DockArt.Positive : DockArt.Wash);
            using (Brush dot = new SolidBrush(online ? DockArt.Green : DockArt.Muted)) g.FillEllipse(dot, 169, 79, 5, 5);
            string status = current == null ? "读取中" : online ? "已连接" : current.Connected == false ? "未连接" : "状态待确认";
            DockArt.Text(g, status, new RectangleF(180, 70, 84, 23), 8, online ? DockArt.Green : DockArt.Muted, FontStyle.Regular, false);
            using (Font number = new Font("Segoe UI", 43, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush ink = new SolidBrush(level.HasValue ? DockArt.Ink : DockArt.Muted))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Far;
                format.LineAlignment = StringAlignment.Center;
                g.DrawString(level.HasValue ? level.Value + "%" : "—", number, ink, new RectangleF(362, 24, 133, 64), format);
            }
            string caption = current != null && current.Connected == false ? "请开机并连接这台电脑" :
                current != null && current.Connected == null ? (level.HasValue ? "连接状态待确认，电量可能为旧记录" : current.Message) :
                !level.HasValue ? "等待设备上报电量" : MonitorState.IsLow(level.Value, threshold) ? "电量偏低，记得充电" : level.Value < 60 ? "电量尚可" : "电量充足，安心使用";
            DockArt.Text(g, caption, new RectangleF(158, 113, 335, 21), 8, DockArt.Muted, FontStyle.Regular, false);
            DockArt.Fill(g, new RectangleF(158, 103, 332, 5), 2.5F, DockArt.Track);
            if (level.HasValue && level.Value > 0)
                DockArt.Fill(g, new RectangleF(158, 103, Math.Max(5, 332F * level.Value / 100), 5), 2.5F, tint);
        }
        internal static void Bluetooth(Graphics g)
        {
            using (Pen stroke = new Pen(DockArt.Ink, 7))
            {
                stroke.StartCap = stroke.EndCap = LineCap.Round;
                stroke.LineJoin = LineJoin.Round;
                g.DrawLines(stroke, new[] { new Point(69, 64), new Point(114, 106), new Point(91, 128),
                    new Point(91, 45), new Point(114, 67), new Point(69, 110) });
            }
        }
        private static void Keyboard(Graphics g)
        {
            DockArt.Fill(g, new RectangleF(28, 58, 128, 68), 10, DockArt.Ink);
            for (int row = 0; row < 3; row++) for (int col = 0; col < 8; col++)
                DockArt.Fill(g, new RectangleF(36 + col * 14, 67 + row * 12, 10, 8), 2, row == 0 ? Color.FromArgb(206, 231, 165) : Color.FromArgb(132, 154, 130));
            DockArt.Fill(g, new RectangleF(36, 103, 18, 8), 2, Color.FromArgb(132, 154, 130));
            DockArt.Fill(g, new RectangleF(59, 103, 65, 8), 2, Color.FromArgb(206, 231, 165));
            DockArt.Fill(g, new RectangleF(129, 103, 18, 8), 2, Color.FromArgb(132, 154, 130));
        }
        private static void Headphones(Graphics g)
        {
            using (Brush shadow = new SolidBrush(Color.FromArgb(24, 43, 67, 43))) g.FillEllipse(shadow, 71, 211, 110, 10);
            using (Pen band = new Pen(DockArt.Ink, 16))
            {
                band.StartCap = band.EndCap = LineCap.Round;
                g.DrawArc(band, 71, 71, 108, 124, 180, 180);
            }
            using (Pen lining = new Pen(Color.FromArgb(129, 151, 128), 5)) g.DrawArc(lining, 77, 77, 96, 112, 185, 170);
            DockArt.Fill(g, new RectangleF(58, 133, 38, 71), 16, Color.FromArgb(58, 82, 66));
            DockArt.Fill(g, new RectangleF(157, 133, 38, 71), 16, Color.FromArgb(58, 82, 66));
            DockArt.Fill(g, new RectangleF(68, 139, 26, 59), 11, DockArt.Ink);
            DockArt.Fill(g, new RectangleF(159, 139, 26, 59), 11, DockArt.Ink);
            DockArt.Fill(g, new RectangleF(61, 151, 3, 33), 1.5F, Color.FromArgb(202, 229, 158));
            DockArt.Fill(g, new RectangleF(188, 151, 3, 33), 1.5F, Color.FromArgb(202, 229, 158));
        }
    }
}
