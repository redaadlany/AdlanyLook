using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AdlanysLook
{
    // Talks to File Explorer: which file is selected in a given Explorer window.
    static class Explorer
    {
        public static bool IsExplorer(IntPtr top)
        {
            string c = Native.ClassOf(top);
            return c == "CabinetWClass" || c == "ExploreWClass";
        }
        // the desktop (its icons live in a list inside "Progman" or "WorkerW")
        public static bool IsDesktop(IntPtr top)
        {
            string c = Native.ClassOf(top);
            return c == "Progman" || c == "WorkerW";
        }
        // the file list has the focus (not the address bar, the search box or a file being renamed)
        public static bool FileListHasFocus(IntPtr top)
        {
            IntPtr f = Native.FocusOf(top);
            string c = Native.ClassOf(f);
            return c == "DirectUIHWND" || c == "SysListView32";
        }
        public static bool CanPreview(IntPtr top)
        {
            return (IsExplorer(top) || IsDesktop(top)) && FileListHasFocus(top);
        }

        public static string SelectedPath(IntPtr top)
        {
            List<string> all = SelectedPaths(top);
            return all.Count > 0 ? all[0] : null;
        }

        public static List<string> SelectedPaths(IntPtr top)
        {
            var result = new List<string>();
            if (IsDesktop(top)) return DesktopSelection();
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(t);
                dynamic windows = shell.Windows();
                int n = windows.Count;
                List<string> fallback = null;
                for (int i = 0; i < n; i++)
                {
                    dynamic w = null;
                    try { w = windows.Item(i); } catch { }
                    if (w == null) continue;
                    long hwnd = 0;
                    try { hwnd = (long)w.HWND; } catch { continue; }
                    if (new IntPtr(hwnd) != top) continue;
                    var paths = new List<string>();
                    try
                    {
                        dynamic items = w.Document.SelectedItems();
                        int c = items.Count;
                        for (int k = 0; k < c; k++) { dynamic it = items.Item(k); string p = it.Path; if (!string.IsNullOrEmpty(p)) paths.Add(p); }
                    }
                    catch { }
                    if (paths.Count == 0) continue;
                    // Windows 11 tabs share one window: prefer the tab whose folder is visible (its view has focus)
                    if (IsVisibleTab(w)) return paths;
                    if (fallback == null) fallback = paths;
                }
                if (fallback != null) return fallback;
            }
            catch { }
            return result;
        }

        // files selected on the desktop
        static List<string> DesktopSelection()
        {
            var paths = new List<string>();
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(t);
                dynamic windows = shell.Windows();
                object loc = 0, root = null; int hwnd;
                dynamic desk = windows.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out hwnd, 1 /* SWFO_NEEDDISPATCH */);
                dynamic items = desk.Document.SelectedItems();
                int c = items.Count;
                for (int k = 0; k < c; k++) { dynamic it = items.Item(k); string p = it.Path; if (!string.IsNullOrEmpty(p)) paths.Add(p); }
            }
            catch { }
            return paths;
        }

        static bool IsVisibleTab(dynamic w)
        {
            try
            {
                // a background tab reports Visible = false on Windows 11
                bool v = w.Visible;
                return v;
            }
            catch { return false; }
        }

        static readonly StringComparer Cmp = StringComparer.CurrentCultureIgnoreCase;

        // files next to this one, in name order (for the arrows in the preview)
        public static List<string> Siblings(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                return Directory.GetFiles(dir).Where(f => (File.GetAttributes(f) & FileAttributes.Hidden) == 0).OrderBy(f => Path.GetFileName(f), new NaturalComparer()).ToList();
            }
            catch { return new List<string> { path }; }
        }
    }

    // "file2" before "file10", like Explorer
    class NaturalComparer : IComparer<string>
    {
        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int StrCmpLogicalW(string a, string b);
        public int Compare(string a, string b) { return StrCmpLogicalW(a, b); }
    }
}
