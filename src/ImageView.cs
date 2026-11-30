using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AdlanysLook
{
    // shows a picture: fits the window, wheel to zoom, drag to move, double-click to go back to fit
    class ImageView : Control
    {
        Image img; float zoom = 1; PointF offset; bool fit = true; Point dragFrom; PointF offFrom; bool dragging;
        public bool Transparent = true;
        // a frame drawn on the picture (0..1 of its width and height), to show where a layer is
        RectangleF? mark;
        public RectangleF? Mark { get { return mark; } set { mark = value; Invalidate(); } }
        public ImageView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Bg;
        }
        public Image Image
        {
            get { return img; }
            set
            {
                if (img != null && img != value) { if (ImageAnimator.CanAnimate(img)) ImageAnimator.StopAnimate(img, OnFrame); }
                img = value; fit = true; Invalidate();
                if (img != null && ImageAnimator.CanAnimate(img)) ImageAnimator.Animate(img, OnFrame);
            }
        }
        void OnFrame(object s, EventArgs e) { if (!IsDisposed) BeginInvoke(new Action(Invalidate)); }
        public string ZoomText { get { return img == null ? "" : Math.Round(CurrentZoom() * 100) + "%"; } }
        public event EventHandler ZoomChanged;

        float CurrentZoom() { return fit ? Math.Min(1, FitZoomRaw()) : zoom; }
        float FitZoomRaw() { if (img == null) return 1; float m = 24; return Math.Max(0.01f, Math.Min((Width - m) / (float)img.Width, (Height - m) / (float)img.Height)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            if (img == null) return;
            if (ImageAnimator.CanAnimate(img)) ImageAnimator.UpdateFrames(img);
            float z = CurrentZoom();
            float w = img.Width * z, h = img.Height * z;
            float x = fit ? (Width - w) / 2 : offset.X, y = fit ? (Height - h) / 2 : offset.Y;
            var r = new RectangleF(x, y, w, h);
            if (Transparent) Theme.Checker(g, Rectangle.Round(r));
            g.InterpolationMode = z < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(img, r);
            if (mark.HasValue)
            {
                var m = mark.Value;
                var mr = new RectangleF(r.X + m.X * r.Width, r.Y + m.Y * r.Height, Math.Max(2, m.Width * r.Width), Math.Max(2, m.Height * r.Height));
                using (var dim = new SolidBrush(Color.FromArgb(110, 22, 22, 29)))
                {
                    var reg = new Region(r); reg.Exclude(mr); g.FillRegion(dim, reg); reg.Dispose();
                }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Theme.Lime, 2f)) g.DrawRectangle(pen, mr.X, mr.Y, mr.Width, mr.Height);
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (img == null) return;
            float z0 = CurrentZoom();
            float x0 = fit ? (Width - img.Width * z0) / 2 : offset.X, y0 = fit ? (Height - img.Height * z0) / 2 : offset.Y;
            float z1 = Math.Max(0.02f, Math.Min(32f, z0 * (e.Delta > 0 ? 1.2f : 1 / 1.2f)));
            // keep the point under the mouse where it is
            float px = (e.X - x0) / z0, py = (e.Y - y0) / z0;
            offset = new PointF(e.X - px * z1, e.Y - py * z1); zoom = z1; fit = false;
            Invalidate(); if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (img == null || e.Button != MouseButtons.Left) return;
            if (fit) { float z = CurrentZoom(); offset = new PointF((Width - img.Width * z) / 2, (Height - img.Height * z) / 2); zoom = z; fit = false; }
            dragging = true; dragFrom = e.Location; offFrom = offset; Cursor = Cursors.SizeAll;
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) { offset = new PointF(offFrom.X + e.X - dragFrom.X, offFrom.Y + e.Y - dragFrom.Y); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Cursor = Cursors.Default; }
        protected override void OnDoubleClick(EventArgs e) { FitNow(); }
        public void FitNow() { fit = true; Invalidate(); if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty); }
        public void Actual()
        {
            if (img == null) return; zoom = 1; fit = false; offset = new PointF((Width - img.Width) / 2f, (Height - img.Height) / 2f); Invalidate(); if (ZoomChanged != null) ZoomChanged(this, EventArgs.Empty);
        }
    }
}
