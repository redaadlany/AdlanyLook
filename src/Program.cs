using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AdlanysLook
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Settings.ModernWebView();
            if (args.Length > 0)
            {
                bool layers = args[0] == "--layers";
                string f = layers ? (args.Length > 1 ? args[1] : null) : args[0];
                if (f != null && (System.IO.File.Exists(f) || System.IO.Directory.Exists(f)))
                {
                    if (layers) Application.Run(new ExtractForm(f));
                    else { var pf = new PreviewForm(); pf.Standalone = true; pf.ShowFile(f, IntPtr.Zero); Application.Run(pf); }
                    return;
                }
            }
            using (var m = new Mutex(true, "AdlanysLook.SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("Adlany's Look is already running.\n\nSelect a file in File Explorer and press Space.", "Adlany's Look");
                    return;
                }
                Settings.RegisterMenu();
                Application.Run(new Tray());
            }
        }
    }

    // lives in the notification area and listens for Space in File Explorer
    class Tray : ApplicationContext
    {
        NotifyIcon icon; PreviewForm preview; Control ui; IntPtr hook = IntPtr.Zero;
        Native.LowLevelKeyboardProc proc; System.Windows.Forms.Timer follow; string lastSel;

        public Tray()
        {
            ui = new Control(); ui.CreateControl(); var h = ui.Handle;
            preview = new PreviewForm(); var ph = preview.Handle;

            var menu = new ContextMenuStrip();
            menu.Items.Add("Layers of a PSD / pictures of an AI…", null, delegate { new ExtractForm(null).Show(); });
            var start = new ToolStripMenuItem("Start with Windows") { Checked = Settings.StartWithWindows };
            start.Click += delegate { Settings.StartWithWindows = !start.Checked; start.Checked = Settings.StartWithWindows; };
            menu.Items.Add(start);
            menu.Items.Add("How to use", null, delegate { Help(); });
            menu.Items.Add("Check for updates (version " + Updater.LocalVersion + ")", null, delegate { Updater.CheckNow(Say); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit Adlany's Look", null, delegate { Quit(); });

            icon = new NotifyIcon { Icon = Theme.MakeIcon(32), Text = "Adlany's Look — select a file, press Space", ContextMenuStrip = menu, Visible = true };
            icon.DoubleClick += delegate { Help(); };

            proc = HookProc;
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) MessageBox.Show("Adlany's Look could not listen to the keyboard (error " + Marshal.GetLastWin32Error() + ").", "Adlany's Look");

            // while the preview is open, follow the selection in Explorer (arrow keys)
            follow = new System.Windows.Forms.Timer { Interval = 250 };
            follow.Tick += delegate { Follow(); };
            follow.Start();

            string updated = Updater.JustUpdated();
            if (updated != null) icon.ShowBalloonTip(5000, "Adlany's Look", updated, ToolTipIcon.Info);
            Updater.StartAuto(Say);

            if (!Settings.FirstRunDone)
            {
                Settings.FirstRunDone = true; Settings.StartWithWindows = true;
                icon.ShowBalloonTip(6000, "Adlany's Look is on", "Select a file in File Explorer and press Space to see what's inside. Space again (or Esc) closes it.", ToolTipIcon.Info);
            }
        }

        // messages from the updater (it works in the background)
        void Say(string text)
        {
            try { ui.BeginInvoke(new Action(delegate { icon.ShowBalloonTip(5000, "Adlany's Look", text, ToolTipIcon.Info); })); } catch { }
        }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && (wParam == (IntPtr)Native.WM_KEYDOWN))
                {
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    if ((k.vkCode == Native.VK_SPACE || k.vkCode == Native.VK_ESCAPE) && !Native.KeyDown(Native.VK_CONTROL) && !Native.KeyDown(Native.VK_MENU) && !Native.KeyDown(Native.VK_LWIN) && !Native.KeyDown(Native.VK_RWIN) && !Native.KeyDown(Native.VK_SHIFT))
                    {
                        IntPtr fg = Native.GetForegroundWindow();
                        if (Explorer.CanPreview(fg))
                        {
                            if (k.vkCode == Native.VK_SPACE) { ui.BeginInvoke(new Action(delegate { Toggle(fg); })); return (IntPtr)1; }
                            if (k.vkCode == Native.VK_ESCAPE && preview.Visible) { ui.BeginInvoke(new Action(delegate { preview.HidePreview(); })); return (IntPtr)1; }
                        }
                    }
                    if (k.vkCode == Native.VK_RETURN && preview.Visible)
                    {
                        // Explorer opens the file itself; just close the preview
                        IntPtr fg = Native.GetForegroundWindow();
                        if (Explorer.IsExplorer(fg) || Explorer.IsDesktop(fg)) ui.BeginInvoke(new Action(delegate { preview.HidePreview(); }));
                    }
                }
            }
            catch { }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void Toggle(IntPtr explorer)
        {
            if (preview.Visible) { preview.HidePreview(); return; }
            string p = Explorer.SelectedPath(explorer);
            if (string.IsNullOrEmpty(p)) return;
            lastSel = p;
            try { preview.ShowFile(p, explorer); } catch (Exception ex) { icon.ShowBalloonTip(4000, "Adlany's Look", ex.Message, ToolTipIcon.Warning); }
        }

        void Follow()
        {
            if (!preview.Visible) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != preview.ExplorerHwnd || !(Explorer.IsExplorer(fg) || Explorer.IsDesktop(fg))) return;
            string p = Explorer.SelectedPath(fg);
            if (!string.IsNullOrEmpty(p) && !string.Equals(p, lastSel, StringComparison.OrdinalIgnoreCase)) { lastSel = p; preview.ShowFile(p, fg); }
        }

        void Help()
        {
            MessageBox.Show(
                "Adlany's Look\n\n" +
                "• In File Explorer or on the Desktop, select a file and press Space: a preview opens.\n" +
                "• Anywhere: right-click a file › Preview with Adlany's Look (Windows 11: Show more options).\n" +
                "• Space or Esc closes it. Enter opens the file.\n" +
                "• Arrow keys (in Explorer or in the preview) go to the next file.\n" +
                "• Mouse wheel zooms pictures, drag to move, double-click to fit.\n" +
                "• PDF / AI with several pages: Page Up / Page Down.\n" +
                "• PSD: press L (or Layers): the design on the left, every layer on the right. Pick them and save as PNG, drag one into any app, or right-click › Copy.\n" +
                "• AI / PDF: press L (or Pictures inside) to get the photos placed in the file.\n\n" +
                "Right-click the Adlany's icon near the clock for more.", "Adlany's Look");
        }

        void Quit()
        {
            if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            follow.Stop(); icon.Visible = false; icon.Dispose();
            preview.Dispose();
            ExitThread();
        }
    }
}
