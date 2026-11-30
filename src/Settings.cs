using System;
using System.Drawing;
using Microsoft.Win32;

namespace AdlanysLook
{
    static class Settings
    {
        const string Key = @"Software\AdlanysLook";
        static object Get(string name, object def) { try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) { return k == null ? def : (k.GetValue(name) ?? def); } } catch { return def; } }
        static void Set(string name, object v) { try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, v); } catch { } }

        public static Size PreviewSize
        {
            get { int w = Convert.ToInt32(Get("PreviewW", 1100)), h = Convert.ToInt32(Get("PreviewH", 760)); return new Size(Math.Max(420, w), Math.Max(300, h)); }
            set { Set("PreviewW", value.Width); Set("PreviewH", value.Height); }
        }
        public static bool FirstRunDone { get { return Convert.ToInt32(Get("FirstRunDone", 0)) == 1; } set { Set("FirstRunDone", value ? 1 : 0); } }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartWithWindows
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("AdlanysLook") != null; } catch { return false; } }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue("AdlanysLook", "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                        else if (k.GetValue("AdlanysLook") != null) k.DeleteValue("AdlanysLook");
                    }
                }
                catch { }
            }
        }

        // right-click menu: "Preview with Adlany's Look" on every file, "Layers with Adlany's Look" on PSD, AI and PDF
        public static void RegisterMenu()
        {
            try
            {
                string exe = System.Windows.Forms.Application.ExecutablePath;
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\*\shell\AdlanysLook"))
                {
                    k.SetValue("", "Preview with Adlany's Look"); k.SetValue("Icon", "\"" + exe + "\"");
                    using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + exe + "\" \"%1\"");
                }
                foreach (var ext in new[] { ".psd", ".psb", ".ai", ".pdf" })
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\SystemFileAssociations\" + ext + @"\shell\AdlanysLayers"))
                    {
                        k.SetValue("", ext == ".psd" || ext == ".psb" ? "Layers with Adlany's Look" : "Pictures inside (Adlany's Look)"); k.SetValue("Icon", "\"" + exe + "\"");
                        using (var c = k.CreateSubKey("command")) c.SetValue("", "\"" + exe + "\" --layers \"%1\"");
                    }
            }
            catch { }
        }

        // let the built-in web view play videos and show SVG (modern mode instead of IE7)
        public static void ModernWebView()
        {
            try
            {
                string exe = System.IO.Path.GetFileName(System.Windows.Forms.Application.ExecutablePath);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION")) k.SetValue(exe, 11001, RegistryValueKind.DWord);
            }
            catch { }
        }
    }
}
