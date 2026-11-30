using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdlanysLook
{
    // The preview window: opens with Space in File Explorer.
    class PreviewForm : Form
    {
        static readonly HashSet<string> ImgExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".webp", ".heic", ".heif", ".avif", ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".jxr", ".wdp" };
        static readonly HashSet<string> TextExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".markdown", ".json", ".xml", ".csv", ".tsv", ".log", ".ini", ".cfg", ".conf", ".js", ".jsx", ".ts", ".tsx", ".css", ".scss", ".html", ".htm", ".py", ".cs", ".java", ".c", ".cpp", ".h", ".php", ".rb", ".go", ".rs", ".sh", ".bat", ".cmd", ".ps1", ".yml", ".yaml", ".toml", ".sql", ".srt", ".vtt", ".jsonl", ".env", ".gitignore", ".lua", ".kt", ".swift", ".vue", ".svelte" };
        static readonly HashSet<string> MediaExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".m4v", ".mov", ".webm", ".mp3", ".m4a", ".wav", ".aac", ".ogg", ".wma", ".wmv", ".avi", ".mkv", ".flac" };
        static readonly HashSet<string> PdfExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf", ".ai" };

        Panel top, body; Label title, meta; FlatBtn btnOpen, btnLayers, btnPrev, btnNext, btnClose;
        ImageView view; RichTextBox text; PreviewHost host; WebBrowser web; Panel info; PictureBox infoPic; Label infoText;
        Label loading;
        string file; List<string> siblings = new List<string>(); int version; int page, pages;
        public IntPtr ExplorerHwnd;
        public bool Standalone;   // opened from the right-click menu: closing it ends the program
        bool closingForGood;
        public string CurrentFile { get { return file; } }

        public PreviewForm()
        {
            Text = "Adlany's Look"; FormBorderStyle = FormBorderStyle.None; BackColor = Theme.Bg; ForeColor = Theme.Text;
            StartPosition = FormStartPosition.Manual; TopMost = true; KeyPreview = true; ShowInTaskbar = false; Icon = Theme.MakeIcon(32);
            DoubleBuffered = true; Padding = new Padding(1);
            MinimumSize = new Size(420, 300);

            top = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Bg, Padding = new Padding(16, 10, 10, 10) };
            body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(body); Controls.Add(top);

            title = new Label { AutoSize = false, Font = Theme.UIBold, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Color.Transparent };
            meta = new Label { AutoSize = false, Font = Theme.Small, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Color.Transparent };
            btnClose = new FlatBtn("✕", false); btnClose.Width = 34;
            btnOpen = new FlatBtn("Open", true);
            btnLayers = new FlatBtn("Layers", false);
            btnPrev = new FlatBtn("‹", false); btnPrev.Width = 30; btnNext = new FlatBtn("›", false); btnNext.Width = 30;
            foreach (Control c in new Control[] { title, meta, btnClose, btnOpen, btnLayers, btnPrev, btnNext }) top.Controls.Add(c);
            top.Resize += delegate { LayoutTop(); };
            top.MouseDown += DragWindow; title.MouseDown += DragWindow; meta.MouseDown += DragWindow;
            top.Paint += delegate (object s, PaintEventArgs e) { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1); };
            btnClose.Click += delegate { HidePreview(); };
            btnOpen.Click += delegate { OpenFile(); };
            btnLayers.Click += delegate { OpenLayers(); };
            btnPrev.Click += delegate { Page(-1); };
            btnNext.Click += delegate { Page(1); };

            view = new ImageView { Dock = DockStyle.Fill };
            view.ZoomChanged += delegate { UpdateMeta(); };
            text = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Mono, WordWrap = false, DetectUrls = false };
            host = new PreviewHost { Dock = DockStyle.Fill };
            info = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            infoPic = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(192, 192), BackColor = Color.Transparent };
            infoText = new Label { AutoSize = false, ForeColor = Theme.Text, Font = Theme.UI, TextAlign = ContentAlignment.TopCenter, BackColor = Color.Transparent };
            info.Controls.Add(infoPic); info.Controls.Add(infoText);
            info.Resize += delegate { infoPic.Location = new Point((info.Width - infoPic.Width) / 2, Math.Max(20, info.Height / 2 - 170)); infoText.Bounds = new Rectangle(20, infoPic.Bottom + 16, info.Width - 40, 140); };
            loading = new Label { Text = "Loading…", ForeColor = Theme.Muted, Font = Theme.UI, AutoSize = true, BackColor = Theme.Bg, Visible = false };
            body.Controls.Add(loading);
            body.Resize += delegate { loading.Location = new Point((body.Width - loading.Width) / 2, (body.Height - loading.Height) / 2); };

            Size = Settings.PreviewSize;
        }

        protected override bool ShowWithoutActivation { get { return !Standalone; } }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; /* drop shadow */ return cp; } }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using (var p = new Pen(Theme.Line)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }

        // resize from the edges, move from the top bar
        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                var p = PointToClient(new Point(m.LParam.ToInt32() & 0xffff, m.LParam.ToInt32() >> 16)); int g = 8;
                bool l = p.X < g, r = p.X > Width - g, t = p.Y < g, b = p.Y > Height - g;
                if (t && l) m.Result = (IntPtr)13; else if (t && r) m.Result = (IntPtr)14; else if (b && l) m.Result = (IntPtr)16; else if (b && r) m.Result = (IntPtr)17;
                else if (l) m.Result = (IntPtr)10; else if (r) m.Result = (IntPtr)11; else if (t) m.Result = (IntPtr)12; else if (b) m.Result = (IntPtr)15;
                return;
            }
            base.WndProc(ref m);
        }
        void DragWindow(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } }
        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); if (WindowState == FormWindowState.Normal) Settings.PreviewSize = Size; }

        void LayoutTop()
        {
            int x = top.Width - 10; int y = (top.Height - 30) / 2;
            btnClose.Location = new Point(x - btnClose.Width, y); x = btnClose.Left - 8;
            btnOpen.Location = new Point(x - btnOpen.Width, y); x = btnOpen.Left - 8;
            if (btnLayers.Visible) { btnLayers.Location = new Point(x - btnLayers.Width, y); x = btnLayers.Left - 8; }
            if (btnNext.Visible) { btnNext.Location = new Point(x - btnNext.Width, y); x = btnNext.Left - 4; btnPrev.Location = new Point(x - btnPrev.Width, y); x = btnPrev.Left - 8; }
            int w = Math.Max(60, x - 16);
            title.Bounds = new Rectangle(16, 5, w, 22); meta.Bounds = new Rectangle(16, 26, w, 18);
        }

        // ---------------------------------------------------------------- showing
        public void ShowFile(string path, IntPtr explorer)
        {
            ExplorerHwnd = explorer;
            if (!Visible) PlaceOver(explorer);
            siblings = Explorer.Siblings(path);
            ShowPath(path);
            if (!Visible) Show();
        }
        void PlaceOver(IntPtr hwnd)
        {
            Screen sc = hwnd != IntPtr.Zero ? Screen.FromHandle(hwnd) : Screen.PrimaryScreen;
            var wa = sc.WorkingArea; var sz = Settings.PreviewSize;
            sz = new Size(Math.Min(sz.Width, wa.Width - 40), Math.Min(sz.Height, wa.Height - 40)); Size = sz;
            Location = new Point(wa.Left + (wa.Width - sz.Width) / 2, wa.Top + (wa.Height - sz.Height) / 2);
        }
        public void HidePreview()
        {
            if (Standalone) { closingForGood = true; Close(); return; }
            version++; Hide(); ClearBody();
            if (ExplorerHwnd != IntPtr.Zero) Native.SetForegroundWindow(ExplorerHwnd);
        }
        void ClearBody()
        {
            host.Close();
            if (view.Image != null) { var i = view.Image; view.Image = null; i.Dispose(); }
            if (web != null) { try { web.Navigate("about:blank"); } catch { } }
            text.Clear();
            foreach (Control c in new Control[] { view, text, host, info }) if (body.Controls.Contains(c)) body.Controls.Remove(c);
            if (web != null && body.Controls.Contains(web)) body.Controls.Remove(web);
        }
        void Put(Control c) { ClearBodyKeepImage(c); if (!body.Controls.Contains(c)) body.Controls.Add(c); c.BringToFront(); loading.Visible = false; }
        void ClearBodyKeepImage(Control keep) { foreach (Control c in new Control[] { view, text, host, info }) if (c != keep && body.Controls.Contains(c)) body.Controls.Remove(c); if (web != null && web != keep && body.Controls.Contains(web)) body.Controls.Remove(web); }

        string ext; string metaBase = "";
        public void ShowPath(string path)
        {
            int my = ++version; file = path; page = 0; pages = 0;
            ext = Path.GetExtension(path) ?? "";
            title.Text = Path.GetFileName(path);
            bool isDir = Directory.Exists(path);
            long size = 0;
            try { if (!isDir) size = new FileInfo(path).Length; } catch { }
            metaBase = isDir ? "Folder" : (ext.TrimStart('.').ToUpperInvariant() + " · " + Theme.Size(size));
            string lx = ext.ToLowerInvariant();
            btnLayers.Visible = lx == ".psd" || lx == ".psb" || lx == ".ai" || lx == ".pdf";
            btnLayers.Text = lx == ".ai" || lx == ".pdf" ? "Pictures inside" : "Layers";
            using (var g0 = CreateGraphics()) btnLayers.Width = (int)g0.MeasureString(btnLayers.Text, btnLayers.Font).Width + 28;
            btnPrev.Visible = btnNext.Visible = false;
            btnOpen.Text = isDir ? "Open folder" : "Open"; using (var g = CreateGraphics()) btnOpen.Width = (int)g.MeasureString(btnOpen.Text, btnOpen.Font).Width + 28;
            LayoutTop(); UpdateMeta();
            host.Close(); if (view.Image != null) { var old = view.Image; view.Image = null; old.Dispose(); }
            loading.Visible = true; loading.BringToFront();

            if (isDir) { ShowFolder(path); return; }
            string e = ext.ToLowerInvariant();
            if (e == ".psd" || e == ".psb") { LoadAsync(my, delegate { return LoadPsd(path); }); return; }
            if (PdfExt.Contains(e) && Pdf.Available) { LoadPdf(my, 0); return; }
            if (e == ".svg") { ShowWeb(path, true); return; }
            if (ImgExt.Contains(e)) { LoadAsync(my, delegate { return LoadImage(path); }); return; }
            if (TextExt.Contains(e)) { ShowText(path); return; }
            if (MediaExt.Contains(e)) { ShowWeb(path, false); return; }
            if (e == ".zip") { ShowZip(path); return; }
            if (PreviewHost.HandlerFor(path) != null) { Put(host); if (host.Open(path)) return; }
            ShowInfo(path, null);
        }

        class Loaded { public Bitmap Img; public string Note; public int W, H; public string Error; }

        void LoadAsync(int my, Func<Loaded> work)
        {
            Task.Factory.StartNew(delegate
            {
                Loaded r; try { r = work(); } catch (Exception ex) { r = new Loaded { Error = ex.Message }; }
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (my != version) { if (r.Img != null) r.Img.Dispose(); return; }
                        if (r.Img == null) { ShowInfo(file, r.Error); return; }
                        Put(view); view.Image = r.Img; view.Focus();
                        if (r.W > 0) metaBase = ext.TrimStart('.').ToUpperInvariant() + " · " + r.W + " × " + r.H + " px · " + Theme.Size(SafeLen(file)) + (string.IsNullOrEmpty(r.Note) ? "" : " · " + r.Note);
                        UpdateMeta();
                    }));
                }
                catch { if (r.Img != null) r.Img.Dispose(); }
            });
        }
        static long SafeLen(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }
        int MaxSide { get { return Math.Max(1600, Math.Max(Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height)); } }

        Loaded LoadImage(string path)
        {
            if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                // keep the animation
                var bytes = File.ReadAllBytes(path); var ms = new MemoryStream(bytes); var gif = Image.FromStream(ms);
                return new Loaded { Img = (Bitmap)gif, W = gif.Width, H = gif.Height };
            }
            int w, h;
            try { var b = Loaders.Wic(path, MaxSide, out w, out h); return new Loaded { Img = b, W = w, H = h }; }
            catch
            {
                var t = Loaders.ShellImage(path, 1024, false);
                return new Loaded { Img = t, Note = t != null ? "preview only" : null, Error = "Windows can't read this picture." };
            }
        }

        Loaded LoadPsd(string path)
        {
            var psd = PsdFile.Open(path);
            Bitmap b = null; string note = null;
            try { b = psd.Composite(MaxSide); } catch { b = null; }
            if (b != null && PsdFile.LooksEmpty(b))
            {
                psd.ReadLayers();
                if (psd.Layers.Count > 0) { b.Dispose(); b = null; try { b = psd.DrawLayers(MaxSide); note = "drawn from its layers"; } catch { b = null; } }
            }
            if (b == null) { b = psd.ThumbnailImage(); if (b != null) note = "small preview saved by Photoshop"; }
            if (b == null) b = Loaders.ShellImage(path, 1024, false);
            string mode = psd.Mode == 3 ? "RGB" : psd.Mode == 4 ? "CMYK" : psd.Mode == 1 ? "Grayscale" : "Mode " + psd.Mode;
            return new Loaded { Img = b, W = psd.Width, H = psd.Height, Note = mode + " · " + psd.Depth + "-bit" + (note != null ? " · " + note : ""), Error = "Can't read this Photoshop file." };
        }

        void LoadPdf(int my, int pg)
        {
            string path = file;
            LoadAsync(my, delegate
            {
                int count = 0; Bitmap b = null; string err = null;
                try { b = Pdf.Render(path, pg, MaxSide, out count); } catch (Exception ex) { err = ex.InnerException != null ? ex.InnerException.Message : ex.Message; }
                if (b == null) { var t = Loaders.ShellImage(path, 1024, false); return new Loaded { Img = t, Note = t != null ? "preview only" : null, Error = "Windows can't draw this file" + (err != null ? " (" + err + ")" : "") + ". For .ai files, save them with “Create PDF Compatible File” on." }; }
                BeginInvoke(new Action(delegate { if (my != version) return; pages = count; page = pg; btnPrev.Visible = btnNext.Visible = count > 1; LayoutTop(); UpdateMeta(); }));
                return new Loaded { Img = b, Note = count > 0 ? (count + " page" + (count == 1 ? "" : "s")) : null };
            });
        }
        void Page(int d)
        {
            if (pages <= 1) return; int p = Math.Max(0, Math.Min(pages - 1, page + d)); if (p == page) return;
            int my = ++version; loading.Visible = true; loading.BringToFront(); LoadPdf(my, p);
        }

        void ShowText(string path)
        {
            try
            {
                string s;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    var buf = new char[400000]; int n = sr.ReadBlock(buf, 0, buf.Length); s = new string(buf, 0, n);
                    if (!sr.EndOfStream) s += "\n\n… (the rest of the file is not shown)";
                }
                if (s.IndexOf('\0') >= 0) { ShowInfo(path, null); return; }
                if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && s.Length < 200000) s = PrettyJson(s);
                text.Text = s; text.SelectionStart = 0; Put(text);
                int lines = text.Lines.Length; metaBase = ext.TrimStart('.').ToUpperInvariant() + " · " + lines + " line" + (lines == 1 ? "" : "s") + " · " + Theme.Size(SafeLen(path)); UpdateMeta();
            }
            catch (Exception ex) { ShowInfo(path, ex.Message); }
        }
        static string PrettyJson(string s)
        {
            var o = new StringBuilder(); int ind = 0; bool q = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (q) { o.Append(c); if (c == '\\' && i + 1 < s.Length) o.Append(s[++i]); else if (c == '"') q = false; continue; }
                if (c == '"') { q = true; o.Append(c); }
                else if (c == '{' || c == '[') { o.Append(c).Append('\n').Append(' ', ++ind * 2); }
                else if (c == '}' || c == ']') { o.Append('\n').Append(' ', Math.Max(0, --ind) * 2).Append(c); }
                else if (c == ',') { o.Append(c).Append('\n').Append(' ', ind * 2); }
                else if (c == ':') o.Append(": ");
                else if (!char.IsWhiteSpace(c)) o.Append(c);
            }
            return o.ToString();
        }

        void ShowZip(string path)
        {
            try
            {
                var sb = new StringBuilder(); int n = 0; long total = 0;
                using (var z = ZipFile.OpenRead(path))
                {
                    foreach (var e in z.Entries.OrderBy(x => x.FullName))
                    {
                        n++; total += e.Length;
                        if (n <= 3000) sb.AppendLine((e.Length > 0 || !e.FullName.EndsWith("/") ? Theme.Size(e.Length).PadLeft(10) : "    folder") + "   " + e.FullName);
                    }
                }
                text.Text = sb.ToString(); Put(text);
                metaBase = "ZIP · " + n + " items · " + Theme.Size(total) + " unpacked · " + Theme.Size(SafeLen(path)); UpdateMeta();
            }
            catch (Exception ex) { ShowInfo(path, ex.Message); }
        }

        void ShowFolder(string path)
        {
            try
            {
                int files = 0, dirs = 0; long size = 0;
                foreach (var d in Directory.EnumerateDirectories(path)) dirs++;
                foreach (var f in Directory.EnumerateFiles(path)) { files++; try { size += new FileInfo(f).Length; } catch { } }
                metaBase = "Folder · " + files + " file" + (files == 1 ? "" : "s") + ", " + dirs + " folder" + (dirs == 1 ? "" : "s") + " · " + Theme.Size(size);
            }
            catch { }
            UpdateMeta(); ShowInfo(path, null);
        }

        void ShowWeb(string path, bool svg)
        {
            if (web == null)
            {
                web = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true, IsWebBrowserContextMenuEnabled = false, AllowWebBrowserDrop = false, WebBrowserShortcutsEnabled = false };
                web.PreviewKeyDown += delegate (object s, PreviewKeyDownEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Space) HidePreview(); };
            }
            string url = new Uri(path).AbsoluteUri;
            string inner = svg ? "<img src=\"" + url + "\" style=\"max-width:96%;max-height:96%\">"
                : (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".aac", StringComparison.OrdinalIgnoreCase)
                    ? "<audio src=\"" + url + "\" controls autoplay style=\"width:80%\"></audio>"
                    : "<video src=\"" + url + "\" controls autoplay style=\"max-width:100%;max-height:100%\"></video>");
            string html = "<!DOCTYPE html><html><head><meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\"><style>html,body{margin:0;height:100%;background:#16161d;overflow:hidden}body{display:flex;align-items:center;justify-content:center}</style></head><body>" + inner + "</body></html>";
            Put(web); web.DocumentText = html;
        }

        void ShowInfo(string path, string error)
        {
            var pic = Loaders.ShellImage(path, 256, false) ?? Loaders.ShellImage(path, 256, true);
            if (infoPic.Image != null) { var o = infoPic.Image; infoPic.Image = null; o.Dispose(); }
            infoPic.Image = pic;
            var sb = new StringBuilder();
            sb.AppendLine(Path.GetFileName(path));
            try { if (File.Exists(path)) sb.AppendLine(Theme.Size(new FileInfo(path).Length) + " · changed " + new FileInfo(path).LastWriteTime.ToString("d MMM yyyy, HH:mm")); } catch { }
            if (!string.IsNullOrEmpty(error)) sb.AppendLine().AppendLine(error);
            sb.AppendLine().Append(Directory.Exists(path) ? "Enter = open the folder" : "No preview for this kind of file yet. Enter = open it.");
            infoText.Text = sb.ToString();
            Put(info);
        }

        void UpdateMeta()
        {
            string m = metaBase;
            if (pages > 1) m += " · page " + (page + 1) + " / " + pages;
            if (view.Image != null && body.Controls.Contains(view)) m += " · " + view.ZoomText;
            meta.Text = m;
        }

        // ---------------------------------------------------------------- actions
        public void OpenFile()
        {
            if (file == null) return;
            try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Adlany's Look"); return; }
            HidePreview();
        }
        void OpenLayers()
        {
            if (file == null) return;
            string f0 = file;
            if (Standalone) { try { Process.Start(Application.ExecutablePath, "--layers \"" + f0 + "\""); } catch { } closingForGood = true; Close(); return; }
            version++; Hide(); ClearBody();          // close the preview without giving Explorer the focus back
            var f = new ExtractForm(f0);
            f.TopMost = true;
            f.Shown += delegate { f.Activate(); Native.SetForegroundWindow(f.Handle); var t = new Timer { Interval = 600 }; t.Tick += delegate { t.Stop(); t.Dispose(); f.TopMost = false; }; t.Start(); };
            f.Show();
        }
        public void Step(int d)
        {
            if (file == null || siblings.Count == 0) return;
            int i = siblings.FindIndex(x => string.Equals(x, file, StringComparison.OrdinalIgnoreCase));
            int j = i < 0 ? 0 : (i + d + siblings.Count) % siblings.Count;
            ShowPath(siblings[j]);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool inText = text.Focused && body.Controls.Contains(text);
            switch (keyData)
            {
                case Keys.Escape: HidePreview(); return true;
                case Keys.Space: if (!inText) { HidePreview(); return true; } break;
                case Keys.Enter: OpenFile(); return true;
                case Keys.Right: Step(1); return true;
                case Keys.Left: Step(-1); return true;
                case Keys.Down: if (!inText) { Step(1); return true; } break;
                case Keys.Up: if (!inText) { Step(-1); return true; } break;
                case Keys.PageDown: if (pages > 1) { Page(1); return true; } break;
                case Keys.PageUp: if (pages > 1) { Page(-1); return true; } break;
                case Keys.L: if (btnLayers.Visible) { OpenLayers(); return true; } break;
                case Keys.Control | Keys.D0: view.FitNow(); return true;
                case Keys.Control | Keys.D1: view.Actual(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !closingForGood) { e.Cancel = true; HidePreview(); return; }
            base.OnFormClosing(e);
        }
    }
}
