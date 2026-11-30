﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdlanysLook
{
    // See every layer of a PSD as a picture, pick the ones you need, save them as PNG. No Photoshop needed.
    class ExtractForm : Form
    {
        PsdFile psd; PdfImages pdf; string path;
        ImageView design; Label designTitle; FlatBtn btnSaveDesign; SplitContainer split; Bitmap designFull;
        FlowLayoutPanel grid; TextBox search; FlatCheck onlyVisible, onlyBig, trim; Segmented sort; Label status; FlatBtn btnSel, btnAll, btnOpen, btnPick, btnNone;
        List<Card> cards = new List<Card>();
        int loadVersion; Action layoutBottom; Label layersTitle; string report;

        public ExtractForm(string file)
        {
            Text = "Adlany's Look · Layers"; Icon = Theme.MakeIcon(32); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.UI;
            Size = new Size(1100, 760); StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(640, 420); KeyPreview = true; AllowDrop = true;

            var bar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg, Padding = new Padding(14, 12, 14, 10) };
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Theme.Bg, Padding = new Padding(14, 12, 14, 12) };
            grid = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(12) };
            split = new SplitContainer { Dock = DockStyle.Fill, BackColor = Theme.Line, SplitterWidth = 4, FixedPanel = FixedPanel.None };
            split.Panel1.BackColor = Theme.Bg; split.Panel2.BackColor = Theme.Bg;
            var dhead = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, Padding = new Padding(14, 8, 10, 6) };
            designTitle = new Label { Text = "Design", Font = Theme.UIBold, ForeColor = Theme.Text, AutoSize = true, Location = new Point(14, 12), BackColor = Color.Transparent };
            btnSaveDesign = new FlatBtn("Save as PNG", false);
            dhead.Controls.Add(designTitle); dhead.Controls.Add(btnSaveDesign);
            dhead.Resize += delegate { btnSaveDesign.Location = new Point(dhead.Width - btnSaveDesign.Width - 10, 7); };
            design = new ImageView { Dock = DockStyle.Fill };
            split.Panel1.Controls.Add(design); split.Panel1.Controls.Add(dhead);
            var lhead = new Label { Text = "Layers", Font = Theme.UIBold, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 44, Padding = new Padding(18, 12, 0, 0), BackColor = Theme.Bg };
            layersTitle = lhead;
            var rep = new ContextMenuStrip(); rep.Items.Add("Copy the layer list (to send to Claude)", null, delegate { if (!string.IsNullOrEmpty(report)) { Clipboard.SetText(report); status.Text = "Layer list copied. Paste it in the chat."; } });
            lhead.ContextMenuStrip = rep;
            split.Panel2.Controls.Add(grid); split.Panel2.Controls.Add(lhead);
            Controls.Add(split); Controls.Add(bottom); Controls.Add(bar);
            Shown += delegate { try { split.SplitterDistance = (int)(split.Width * 0.46); } catch { } };
            btnSaveDesign.Click += delegate { SaveDesign(); };
            bar.Paint += delegate (object s, PaintEventArgs e) { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, bar.Height - 1, bar.Width, bar.Height - 1); };
            bottom.Paint += delegate (object s, PaintEventArgs e) { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0); };

            btnOpen = new FlatBtn("Open file…", false);
            search = new TextBox { BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Width = 220, Font = Theme.UI };
            var hint = new Label { Text = "Search", ForeColor = Theme.Muted, AutoSize = true, BackColor = Color.Transparent };
            onlyVisible = Check("Visible only", false); onlyBig = Check("Big only (≥ 0.5 MP)", false);
            sort = new Segmented("Biggest first", "Layer order");
            Flow(bar, btnOpen, hint, search, onlyVisible, onlyBig, sort);

            status = new Label { AutoSize = true, ForeColor = Theme.Muted, BackColor = Color.Transparent };
            trim = Check("Cut transparent edges", true);
            btnPick = new FlatBtn("Select all", false); btnNone = new FlatBtn("None", false);
            btnAll = new FlatBtn("Extract all shown", false);
            btnSel = new FlatBtn("Extract selected", true);
            Flow(bottom, status);
            bottom.Controls.Add(btnSel); bottom.Controls.Add(btnAll); bottom.Controls.Add(btnNone); bottom.Controls.Add(btnPick); bottom.Controls.Add(trim);
            layoutBottom = delegate
            {
                int x = bottom.Width - 14, y = 14;
                foreach (Control c in new Control[] { btnSel, btnAll, btnNone, btnPick, trim }) { x -= c.Width; c.Location = new Point(x, y); x -= 10; }
                status.Location = new Point(14, y + 6);
            };
            bottom.Resize += delegate { layoutBottom(); };

            btnOpen.Click += delegate { using (var d = new OpenFileDialog { Filter = "Photoshop, Illustrator or PDF|*.psd;*.psb;*.ai;*.pdf" }) if (d.ShowDialog(this) == DialogResult.OK) LoadFile(d.FileName); };
            search.TextChanged += delegate { Filter(); };
            onlyVisible.CheckedChanged += delegate { Filter(); }; onlyBig.CheckedChanged += delegate { Filter(); }; sort.Changed += delegate { Filter(); };
            btnPick.Click += delegate { foreach (var c in ShownCards()) c.Selected = true; Count(); };
            btnNone.Click += delegate { foreach (var c in cards) c.Selected = false; Count(); };
            btnSel.Click += delegate { Extract(cards.Where(c => c.Selected && c.Visible).ToList()); };
            btnAll.Click += delegate { Extract(ShownCards().ToList()); };
            DragEnter += delegate (object s, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += delegate (object s, DragEventArgs e) { var f = (string[])e.Data.GetData(DataFormats.FileDrop); if (f != null && f.Length > 0) LoadFile(f[0]); };

            if (!string.IsNullOrEmpty(file)) LoadFile(file); else status.Text = "Open a PSD, AI or PDF, or drop it here.";
        }

        static FlatCheck Check(string t, bool on) { return new FlatCheck(t, on); }
        static void Flow(Panel p, params Control[] cs)
        {
            int x = p.Padding.Left;
            foreach (var c in cs) { p.Controls.Add(c); c.Location = new Point(x, c is Label ? p.Padding.Top + 6 : p.Padding.Top + (c is TextBox ? 4 : 0)); x += c.Width + 12; }
        }

        IEnumerable<Card> ShownCards() { return cards.Where(c => c.Visible); }
        void Count()
        {
            int shown = ShownCards().Count(), sel = cards.Count(c => c.Selected && c.Visible);
            status.Text = (psd == null && pdf == null ? "" : Path.GetFileName(path) + " · ") + shown + " picture" + (shown == 1 ? "" : "s") + (sel > 0 ? " · " + sel + " selected" : "");
            btnSel.Text = sel > 0 ? "Extract selected (" + sel + ")" : "Extract selected";
            using (var g = CreateGraphics()) btnSel.Width = (int)g.MeasureString(btnSel.Text, btnSel.Font).Width + 28;
            if (layoutBottom != null) layoutBottom();
        }

        bool IsPdf(string f) { string e = Path.GetExtension(f).ToLowerInvariant(); return e == ".ai" || e == ".pdf"; }

        void LoadFile(string f)
        {
            int my = ++loadVersion; path = f; psd = null; pdf = null;
            Text = "Adlany's Look · " + Path.GetFileName(f);
            grid.SuspendLayout(); foreach (var c in cards) c.Dispose(); cards.Clear(); grid.Controls.Clear(); grid.ResumeLayout();
            if (design.Image != null) { var o = design.Image; design.Image = null; o.Dispose(); }
            design.Mark = null;
            bool isPdf = IsPdf(f);
            layersTitle.Text = isPdf ? "Pictures inside" : "Layers";
            designTitle.Text = "Design";
            status.Text = "Reading " + Path.GetFileName(f) + "…";
            Task.Factory.StartNew(delegate
            {
                PsdFile p = null; PdfImages q = null; string err = null;
                try { if (isPdf) q = PdfImages.Open(f); else { p = PsdFile.Open(f); p.ReadLayers(); } } catch (Exception ex) { err = ex.Message; }
                BeginInvoke(new Action(delegate
                {
                    if (my != loadVersion) return;
                    if (p == null && q == null) { status.Text = "Can't read this file: " + err; return; }
                    psd = p; pdf = q;
                    if (p != null)
                    {
                        designTitle.Text = "Design · " + p.Width + " × " + p.Height;
                        foreach (var L in p.Layers.Where(x => x.HasPixels && x.Kind != "end" && x.Kind != "adjustment"))
                        {
                            var LL = L; var pp = p;
                            var c = new Card(L, string.IsNullOrEmpty(L.Name) ? "Layer" : L.Name, L.Width, L.Height, L.Kind, L.Path, L.Hidden);
                            c.Make = delegate (int max) { return pp.LayerImage(LL, max); };
                            if (p.Width > 0 && p.Height > 0) c.Where = new RectangleF(LL.Left / (float)p.Width, LL.Top / (float)p.Height, LL.Width / (float)p.Width, LL.Height / (float)p.Height);
                            cards.Add(c);
                        }
                    }
                    else
                    {
                        foreach (var im in q.Images)
                        {
                            var ii = im; var qq = q;
                            var c = new Card(null, im.Name, im.W, im.H, im.Filter == "DCTDecode" ? "jpeg" : "image", "", false);
                            c.Make = delegate (int max) { return qq.Render(ii, max); };
                            cards.Add(c);
                        }
                    }
                    foreach (var c in cards) Wire(c);
                    Filter();
                    report = p != null ? LayerReport(p) : null;
                    if (cards.Count == 0) status.Text = isPdf ? "No pictures inside this file (only shapes and text)." : "No layers with pixels in this file.";
                    if (p != null) layersTitle.Text = "Layers · " + Summary(p);
                    LoadDesign(my, f, p);
                    LoadThumbs(my);
                }));
            });
        }

        void Wire(Card c)
        {
            var cc = c;
            c.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { cc.Selected = !cc.Selected; Count(); } };
            c.DoubleClick += delegate { Big(cc); };
            c.KeyDown += delegate (object s2, KeyEventArgs e2) { if (e2.KeyCode == Keys.Space) { Big(cc); e2.Handled = true; } };
            c.MouseEnter += delegate { RectangleF? w = cc.Where; if (w.HasValue) design.Mark = w; };
            c.MouseLeave += delegate { design.Mark = null; };
            c.DragOut += delegate { DragOut(cc); };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Copy", null, delegate { CopyCard(cc); });
            menu.Items.Add("Save as PNG…", null, delegate { SaveOne(cc); });
            menu.Items.Add("See it big (Space)", null, delegate { Big(cc); });
            c.ContextMenuStrip = menu;
        }

        // what is in the file, to understand why a layer is not in the list
        static string Summary(PsdFile p)
        {
            int all = 0, groups = 0, adj = 0, empty = 0;
            foreach (var L in p.Layers)
            {
                if (L.Kind == "end") continue; all++;
                if (L.Kind == "group") groups++; else if (L.Kind == "adjustment") adj++; else if (L.Width <= 0 || L.Height <= 0) empty++;
            }
            string s = all + " in the file";
            if (groups > 0) s += " · " + groups + " group" + (groups == 1 ? "" : "s");
            if (adj > 0) s += " · " + adj + " adjustment" + (adj == 1 ? "" : "s");
            if (empty > 0) s += " · " + empty + " empty";
            return s;
        }
        static string LayerReport(PsdFile p)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Path.GetFileName(p.FilePath) + " · " + p.Width + "x" + p.Height + " · mode " + p.Mode + " · " + p.Depth + "-bit · " + (p.IsPsb ? "PSB" : "PSD") + " · " + p.Layers.Count + " records");
            for (int i = p.Layers.Count - 1; i >= 0; i--)
            {
                var L = p.Layers[i];
                sb.AppendLine(i + "\t" + L.Kind + "\t" + L.Width + "x" + L.Height + "\t" + (L.Hidden ? "hidden\t" : "\t") + L.Path + (L.Path.Length > 0 ? " / " : "") + L.Name + "\t[" + string.Join(",", L.Keys.ToArray()) + "]");
            }
            return sb.ToString();
        }

        // the whole design, on the left
        void LoadDesign(int my, string f, PsdFile p)
        {
            Task.Factory.StartNew(delegate
            {
                Bitmap b = null; string note = null;
                try
                {
                    if (p != null) b = FullPicture(p, 2000);
                    else { int pages; b = Pdf.Render(f, 0, 2000, out pages); if (pages > 1) note = "page 1 of " + pages; }
                }
                catch (Exception ex) { b = null; var ie = ex.InnerException ?? ex; note = "Windows couldn't draw it: " + ie.Message; }
                if (b == null) b = Loaders.ShellImage(f, 1024, false);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (my != loadVersion) { if (b != null) b.Dispose(); return; }
                        design.Image = b; designFull = b;
                        if (p == null) designTitle.Text = "Design" + (note != null ? " · " + note : "");
                    }));
                }
                catch { if (b != null) b.Dispose(); }
            });
        }

        void LoadThumbs(int my)
        {
            var list = cards.ToList();
            Task.Factory.StartNew(delegate
            {
                foreach (var c in list)
                {
                    if (my != loadVersion) return;
                    Bitmap b = null;
                    try { b = c.Make(360); } catch { b = null; }
                    var cc = c; var bb = b;
                    try { BeginInvoke(new Action(delegate { if (my != loadVersion || cc.IsDisposed) { if (bb != null) bb.Dispose(); return; } cc.Thumb = bb; })); } catch { if (b != null) b.Dispose(); return; }
                }
            });
        }
        static Bitmap FullPicture(PsdFile p, int max)
        {
            Bitmap b = null;
            try { b = p.Composite(max); } catch { b = null; }
            if (b != null && PsdFile.LooksEmpty(b) && p.Layers.Count > 0) { b.Dispose(); b = p.DrawLayers(max); }
            if (b == null) b = p.ThumbnailImage();
            return b;
        }

        // full-size picture of a card, edges cut if asked
        Bitmap Final(Card c)
        {
            Bitmap b = c.Make(0); if (b == null) return null;
            if (trim.Checked)
            {
                var r = PsdFile.OpaqueBounds(b);
                if (!r.IsEmpty && (r.Width != b.Width || r.Height != b.Height)) { var t = b.Clone(r, PixelFormat.Format32bppArgb); b.Dispose(); b = t; }
            }
            return b;
        }
        string TempPng(Card c)
        {
            string dir = Path.Combine(Path.GetTempPath(), "Adlanys Look"); Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, Safe(c.Title) + ".png");
            using (var b = Final(c)) { if (b == null) return null; b.Save(f, ImageFormat.Png); }
            return f;
        }
        // drag a layer straight into Photoshop, Illustrator, Canva, a folder…
        void DragOut(Card c)
        {
            Cursor = Cursors.WaitCursor; string f = null;
            try { f = TempPng(c); } catch { } finally { Cursor = Cursors.Default; }
            if (f == null) return;
            var data = new DataObject(); data.SetFileDropList(new System.Collections.Specialized.StringCollection { f });
            c.DoDragDrop(data, DragDropEffects.Copy);
        }
        void CopyCard(Card c)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                string f = TempPng(c); if (f == null) return;
                var data = new DataObject();
                using (var b = new Bitmap(f))
                {
                    data.SetImage(new Bitmap(b));
                    var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); data.SetData("PNG", false, ms); // keeps transparency in apps that read PNG
                }
                data.SetFileDropList(new System.Collections.Specialized.StringCollection { f });
                Clipboard.SetDataObject(data, true);
                status.Text = "Copied “" + c.Title + "”. Paste it with Ctrl+V.";
            }
            catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
            finally { Cursor = Cursors.Default; }
        }
        void SaveOne(Card c)
        {
            using (var d = new SaveFileDialog { Filter = "PNG|*.png", FileName = Safe(c.Title) + ".png", InitialDirectory = Path.GetDirectoryName(path) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { using (var b = Final(c)) b.Save(d.FileName, ImageFormat.Png); status.Text = "Saved " + Path.GetFileName(d.FileName); }
                catch (Exception ex) { status.Text = "Could not save: " + ex.Message; }
            }
        }
        void SaveDesign()
        {
            if (psd == null && pdf == null) return;
            using (var d = new SaveFileDialog { Filter = "PNG|*.png", FileName = Path.GetFileNameWithoutExtension(path) + ".png", InitialDirectory = Path.GetDirectoryName(path) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Bitmap b;
                    if (psd != null) b = FullPicture(psd, 0x7fffffff);
                    else { int pages; b = Pdf.Render(path, 0, 6000, out pages); }
                    if (b == null) throw new Exception("no picture");
                    using (b) b.Save(d.FileName, ImageFormat.Png);
                    status.Text = "Saved " + Path.GetFileName(d.FileName);
                }
                catch (Exception ex) { status.Text = "Could not save: " + ex.Message; }
            }
        }

        void Filter()
        {
            if (psd == null && pdf == null) return;
            string q = search.Text.Trim().ToLowerInvariant();
            IEnumerable<Card> order = cards;
            if (sort.Selected == 0) order = cards.OrderByDescending(c => (long)c.W * c.H);
            else if (psd != null) order = cards.OrderBy(c => c.Layer == null ? -1 : psd.Layers.Count - c.Layer.Index);
            grid.SuspendLayout(); grid.Controls.Clear();
            foreach (var c in order)
            {
                bool show = (q.Length == 0 || (c.Title + " " + c.Group).ToLowerInvariant().Contains(q))
                    && (!onlyVisible.Checked || !c.HiddenLayer)
                    && (!onlyBig.Checked || (long)c.W * c.H >= 500000);
                c.Visible = show; if (show) grid.Controls.Add(c);
            }
            grid.ResumeLayout(); Count();
        }

        void Big(Card c)
        {
            var f = new Form { Text = c.Title + " · " + c.W + " × " + c.H, Icon = Theme.MakeIcon(32), BackColor = Theme.Bg, Size = new Size(900, 700), StartPosition = FormStartPosition.CenterParent, KeyPreview = true };
            var v = new ImageView { Dock = DockStyle.Fill }; f.Controls.Add(v);
            f.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Escape) f.Close(); };
            f.FormClosed += delegate { if (v.Image != null) v.Image.Dispose(); };
            f.Shown += delegate
            {
                Task.Factory.StartNew(delegate
                {
                    Bitmap b = null; try { b = c.Make(2400); } catch { }
                    try { f.BeginInvoke(new Action(delegate { if (f.IsDisposed) { if (b != null) b.Dispose(); return; } v.Image = b; })); } catch { if (b != null) b.Dispose(); }
                });
            };
            f.Show(this);
        }

        void Extract(List<Card> list)
        {
            if ((psd == null && pdf == null) || list.Count == 0) { MessageBox.Show(this, "Select the pictures to extract first (click them).", "Adlany's Look"); return; }
            string start = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + " - layers");
            using (var d = new FolderBrowserDialog { Description = "Where should the PNG files go?", SelectedPath = Path.GetDirectoryName(path), ShowNewFolderButton = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string dir = d.SelectedPath;
                if (string.Equals(dir, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)) { dir = start; Directory.CreateDirectory(dir); }
                bool doTrim = trim.Checked; int done = 0, total = list.Count;
                Enabled = false; status.Text = "Saving 0 / " + total + "…";
                Task.Factory.StartNew(delegate
                {
                    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var errors = new List<string>();
                    foreach (var c in list)
                    {
                        try
                        {
                            using (var b = c.Make(0))
                            {
                                if (b == null) throw new Exception("no picture");
                                Bitmap outp = b; bool own = false;
                                if (doTrim) { var r = PsdFile.OpaqueBounds(b); if (r.IsEmpty) throw new Exception("empty layer"); if (r.Width != b.Width || r.Height != b.Height) { outp = b.Clone(r, PixelFormat.Format32bppArgb); own = true; } }
                                string name = Safe(c.Title); string fn = name; int n = 2; while (used.Contains(fn)) fn = name + " (" + (n++) + ")"; used.Add(fn);
                                string target = Path.Combine(dir, fn + ".png"); n = 2; while (File.Exists(target)) target = Path.Combine(dir, fn + " (" + (n++) + ").png");
                                outp.Save(target, ImageFormat.Png); if (own) outp.Dispose();
                            }
                        }
                        catch (Exception ex) { errors.Add(c.Title + ": " + ex.Message); }
                        done++; int dd = done;
                        BeginInvoke(new Action(delegate { status.Text = "Saving " + dd + " / " + total + "…"; }));
                    }
                    BeginInvoke(new Action(delegate
                    {
                        Enabled = true; Count();
                        status.Text = (total - errors.Count) + " PNG saved in " + Path.GetFileName(dir) + (errors.Count > 0 ? " · " + errors.Count + " skipped" : "");
                        try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch { }
                    }));
                });
            }
        }
        static string Safe(string s) { foreach (char ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_'); s = s.Trim(); return s.Length == 0 ? "layer" : (s.Length > 80 ? s.Substring(0, 80) : s); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.A) && !search.Focused) { foreach (var c in ShownCards()) c.Selected = true; Count(); return true; }
            if (keyData == (Keys.Control | Keys.F)) { search.Focus(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { loadVersion++; foreach (var c in cards) c.Dispose(); base.OnFormClosed(e); }

        // one picture in the grid
        class Card : Control
        {
            public PsdLayer Layer; public string Title, Kind, Group; public int W, H; public bool HiddenLayer;
            public Func<int, Bitmap> Make; public RectangleF? Where; public event EventHandler DragOut;
            Bitmap thumb; bool sel, hover; Point down; bool pressed;
            public Card(PsdLayer l, string title, int w, int h, string kind, string group, bool hidden)
            {
                Layer = l; Title = title; W = w; H = h; Kind = kind; Group = group; HiddenLayer = hidden;
                Size = new Size(176, 214); Margin = new Padding(6); Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
                BackColor = Theme.Bg;
            }
            public Bitmap Thumb { get { return thumb; } set { if (thumb != null) thumb.Dispose(); thumb = value; Invalidate(); } }
            public bool Selected { get { return sel; } set { sel = value; Invalidate(); } }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) { pressed = true; down = e.Location; } base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (pressed && (Math.Abs(e.X - down.X) > 8 || Math.Abs(e.Y - down.Y) > 8)) { pressed = false; if (DragOut != null) DragOut(this, EventArgs.Empty); }
            }
            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Bg);
                var box = new Rectangle(0, 0, Width - 1, 150);
                using (var p = Theme.Round(box, 10)) { g.SetClip(p); Theme.Checker(g, box); g.ResetClip(); }
                if (thumb != null)
                {
                    float s = Math.Min((box.Width - 12f) / thumb.Width, (box.Height - 12f) / thumb.Height); if (s > 4) s = 4;
                    float w = thumb.Width * s, h = thumb.Height * s;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(thumb, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
                }
                else TextRenderer.DrawText(g, "…", Theme.UI, box, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2, 150), 10))
                using (var pen = new Pen(sel ? Theme.Lime : (hover || Focused ? Theme.Muted : Theme.Line), sel ? 2.5f : 1f)) g.DrawPath(pen, p);
                // check mark
                var cb = new Rectangle(8, 8, 20, 20);
                using (var p = Theme.Round(cb, 6)) { using (var b = new SolidBrush(sel ? Theme.Lime : Color.FromArgb(180, 22, 22, 29))) g.FillPath(b, p); using (var pen = new Pen(sel ? Theme.Lime : Theme.Muted)) g.DrawPath(pen, p); }
                if (sel) using (var pen = new Pen(Theme.Bg, 2.2f)) g.DrawLines(pen, new[] { new Point(13, 18), new Point(17, 22), new Point(24, 13) });
                if (Kind != "pixel" && Kind != "image") TextRenderer.DrawText(g, Kind, Theme.Small, new Rectangle(Width - 80, 10, 72, 16), Theme.Lime, TextFormatFlags.Right);
                if (HiddenLayer) TextRenderer.DrawText(g, "hidden", Theme.Small, new Rectangle(Width - 80, 126, 72, 16), Theme.Coral, TextFormatFlags.Right);
                TextRenderer.DrawText(g, Title, Theme.UI, new Rectangle(2, 156, Width - 4, 20), Theme.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                string sub = W + " × " + H + " · " + ((long)W * H / 1000000.0).ToString("0.0") + " MP" + (string.IsNullOrEmpty(Group) ? "" : " · " + Group);
                TextRenderer.DrawText(g, sub, Theme.Small, new Rectangle(2, 178, Width - 4, 18), Theme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
            protected override void Dispose(bool disposing) { if (disposing && thumb != null) { thumb.Dispose(); thumb = null; } base.Dispose(disposing); }
        }
    }
}
