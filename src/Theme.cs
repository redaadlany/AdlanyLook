using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AdlanysLook
{
    // Adlany's look: graphite, lime, coral, off-white
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(22, 22, 29);
        public static readonly Color Panel = Color.FromArgb(29, 29, 37);
        public static readonly Color Panel2 = Color.FromArgb(38, 38, 47);
        public static readonly Color Line = Color.FromArgb(44, 44, 53);
        public static readonly Color Text = Color.FromArgb(243, 241, 234);
        public static readonly Color Muted = Color.FromArgb(138, 136, 148);
        public static readonly Color Lime = Color.FromArgb(200, 245, 96);
        public static readonly Color Coral = Color.FromArgb(255, 122, 89);
        public static readonly Font UI = new Font("Segoe UI", 9.5f);
        public static readonly Font UIBold = new Font("Segoe UI Semibold", 10.5f);
        public static readonly Font Small = new Font("Segoe UI", 8.5f);
        public static readonly Font Mono = new Font("Consolas", 10f);

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            if (rad <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }

        // the app icon: a lime rounded square with an "A"
        public static Icon MakeIcon(int size)
        {
            using (var b = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    using (var p = Round(new RectangleF(0.5f, 0.5f, size - 1, size - 1), size * 0.28f)) using (var br = new SolidBrush(Lime)) g.FillPath(br, p);
                    using (var f = new Font("Segoe UI", size * 0.52f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var br2 = new SolidBrush(Bg))
                    {
                        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString("A", f, br2, new RectangleF(0, size * 0.03f, size, size), sf);
                    }
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }

        public static void Checker(Graphics g, Rectangle r)
        {
            using (var a = new SolidBrush(Color.FromArgb(42, 42, 51))) using (var b = new SolidBrush(Color.FromArgb(34, 34, 42)))
            {
                g.FillRectangle(a, r); int s = 10;
                for (int y = r.Top; y < r.Bottom; y += s)
                    for (int x = r.Left + (((y - r.Top) / s) % 2) * s; x < r.Right; x += s * 2)
                        g.FillRectangle(b, x, y, Math.Min(s, r.Right - x), Math.Min(s, r.Bottom - y));
            }
        }

        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1048576.0).ToString("0.0") + " MB";
            return (bytes / 1073741824.0).ToString("0.00") + " GB";
        }
    }

    // flat rounded button in the Adlany's style
    class FlatBtn : Control
    {
        public bool Primary;
        bool hover;
        public FlatBtn(string text, bool primary)
        {
            Text = text; Primary = primary; Font = Theme.UI; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = 30;
            using (var g = CreateGraphics()) Width = (int)g.MeasureString(text, Font).Width + 28;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var p = Theme.Round(r, 9))
            {
                if (Primary) { using (var b = new SolidBrush(hover ? Color.FromArgb(214, 250, 130) : Theme.Lime)) g.FillPath(b, p); }
                else
                {
                    using (var b = new SolidBrush(hover ? Theme.Panel2 : Theme.Panel)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
                }
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), Primary ? Theme.Bg : (Enabled ? Theme.Text : Theme.Muted), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    // check box in the Adlany's style: lime with a tick when on
    class FlatCheck : Control
    {
        bool on, hover;
        public event EventHandler CheckedChanged;
        public FlatCheck(string text, bool isOn)
        {
            Text = text; on = isOn; Font = Theme.UI; Cursor = Cursors.Hand; Height = 30;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            using (var g = CreateGraphics()) Width = (int)g.MeasureString(text, Font).Width + 40;
        }
        public bool Checked { get { return on; } set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1, (Height - 18) / 2f, 18, 18);
            using (var p = Theme.Round(r, 5))
            {
                using (var b = new SolidBrush(on ? Theme.Lime : (hover ? Theme.Panel2 : Theme.Panel))) g.FillPath(b, p);
                using (var pen = new Pen(on ? Theme.Lime : (hover ? Theme.Muted : Theme.Line), 1.5f)) g.DrawPath(pen, p);
            }
            if (on) using (var pen = new Pen(Theme.Bg, 2.2f)) g.DrawLines(pen, new[] { new PointF(r.X + 4.5f, r.Y + 9.5f), new PointF(r.X + 7.8f, r.Y + 12.8f), new PointF(r.X + 13.5f, r.Y + 5.5f) });
            TextRenderer.DrawText(g, Text, Font, new Rectangle(26, 0, Width - 26, Height), on ? Theme.Text : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine);
        }
    }

    // a row of buttons where one is chosen (like tabs)
    class Segmented : Control
    {
        string[] items; int sel; int hoverI = -1;
        public event EventHandler Changed;
        public Segmented(params string[] items)
        {
            this.items = items; Font = Theme.UI; Height = 30; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            int w = 6; using (var g = CreateGraphics()) foreach (var t in items) w += (int)g.MeasureString(t, Font).Width + 22; Width = w;
        }
        public int Selected { get { return sel; } set { if (sel == value) return; sel = value; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); } }
        Rectangle Part(int i) { int x = 3; using (var g = CreateGraphics()) for (int k = 0; k < items.Length; k++) { int w = (int)g.MeasureString(items[k], Font).Width + 22; if (k == i) return new Rectangle(x, 3, w, Height - 6); x += w; } return Rectangle.Empty; }
        int At(Point p) { for (int i = 0; i < items.Length; i++) if (Part(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hoverI) { hoverI = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverI = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { int i = At(e.Location); if (i >= 0) Selected = i; base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 9)) { using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p); using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, p); }
            for (int i = 0; i < items.Length; i++)
            {
                var r = Part(i);
                if (i == sel) using (var p = Theme.Round(r, 7)) using (var b = new SolidBrush(Theme.Bg)) g.FillPath(b, p);
                else if (i == hoverI) using (var p = Theme.Round(r, 7)) using (var b = new SolidBrush(Theme.Panel2)) g.FillPath(b, p);
                TextRenderer.DrawText(g, items[i], Font, r, i == sel ? Theme.Lime : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }
}
