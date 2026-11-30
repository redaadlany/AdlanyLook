using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdlanysLook
{
    // Looks on GitHub (redaadlany/AdlanyLook) for a newer version and installs it by itself.
    static class Updater
    {
        const string Repo = "redaadlany/AdlanyLook";
        const string Branch = "main";
        const string Key = @"Software\AdlanysLook";

        static int busy;

        public static int LocalVersion
        {
            get
            {
                try { return int.Parse(File.ReadAllText(Path.Combine(Application.StartupPath, "VERSION.txt")).Trim()); }
                catch { return 0; }
            }
        }

        static object Get(string n) { try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue(n); } catch { return null; } }
        static void Set(string n, object v) { try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(n, v); } catch { } }
        static void Del(string n) { try { using (var k = Registry.CurrentUser.OpenSubKey(Key, true)) if (k != null) k.DeleteValue(n, false); } catch { } }

        // after an update the new version starts: say it once
        public static string JustUpdated()
        {
            var v = Get("JustUpdated");
            if (v == null) return null;
            Del("JustUpdated");
            return "Adlany's Look is up to date (version " + LocalVersion + ").";
        }

        // automatic: 1 minute after start, then every 6 hours
        public static void StartAuto(Action<string> say)
        {
            var t = new Thread(delegate ()
            {
                Thread.Sleep(TimeSpan.FromMinutes(1));
                while (true)
                {
                    Check(false, say);
                    Thread.Sleep(TimeSpan.FromHours(6));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // from the menu: tells the result even when there is nothing new
        public static void CheckNow(Action<string> say)
        {
            var t = new Thread(delegate () { Check(true, say); });
            t.IsBackground = true;
            t.Start();
        }

        static WebClient Web()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2 for GitHub
            var w = new WebClient();
            w.Headers[HttpRequestHeader.UserAgent] = "AdlanysLook-Updater";
            w.Headers[HttpRequestHeader.CacheControl] = "no-cache";
            return w;
        }

        static void Check(bool manual, Action<string> say)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                int remote;
                using (var w = Web())
                {
                    string txt = w.DownloadString("https://raw.githubusercontent.com/" + Repo + "/" + Branch + "/VERSION.txt?t=" + DateTime.UtcNow.Ticks);
                    remote = int.Parse(txt.Trim());
                }
                int local = LocalVersion;
                if (remote <= local)
                {
                    if (manual) say("Adlany's Look is up to date (version " + local + ").");
                    return;
                }
                // an update that already failed is not retried automatically (only from the menu)
                if (!manual && Convert.ToInt32(Get("TriedVersion") ?? 0) == remote) return;
                Set("TriedVersion", remote);

                say("Updating Adlany's Look to version " + remote + "…");

                string dir = Path.Combine(Path.GetTempPath(), "AdlanysLookUpdate");
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                Directory.CreateDirectory(dir);
                string zip = Path.Combine(dir, "update.zip");
                using (var w = Web())
                    w.DownloadFile("https://codeload.github.com/" + Repo + "/zip/refs/heads/" + Branch, zip);
                string files = Path.Combine(dir, "files");
                ZipFile.ExtractToDirectory(zip, files);

                string install = Directory.GetFiles(files, "INSTALL.bat", SearchOption.AllDirectories)
                    .OrderBy(p => p.Length).FirstOrDefault();
                if (install == null) { if (manual) say("Update failed: INSTALL.bat not found."); return; }

                Set("JustUpdated", 1);
                // INSTALL.bat closes this program, builds the new one and starts it
                var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + install + "\" /silent\"");
                psi.WorkingDirectory = Path.GetDirectoryName(install);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                if (manual) say("Could not check for updates: " + ex.Message);
            }
            finally { Interlocked.Exchange(ref busy, 0); }
        }
    }
}
