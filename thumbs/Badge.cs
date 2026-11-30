using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace AdlanysThumbs
{
    // Draws the icon of the app that opens this kind of file (Ps, Ai, Id, Photos...)
    // in the bottom-right corner of the thumbnail, like Windows does on .ai files.
    static class Badge
    {
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static readonly object gate = new object();

        public static void Draw(Bitmap pic, string ext)
        {
            if (string.IsNullOrEmpty(ext)) return;
            int big = Math.Max(pic.Width, pic.Height);
            if (big < 48) return; // small icons (Details, List): no badge, like Windows
            Bitmap ic = Icon(ext);
            if (ic == null) return;

            int b = Math.Max(14, Math.Min(256, (int)Math.Round(big * 0.30)));
            using (var g = Graphics.FromImage(pic))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                // keep the icon's proportions inside a b x b square, aligned bottom-right
                double k = Math.Min(b / (double)ic.Width, b / (double)ic.Height);
                int w = Math.Max(1, (int)Math.Round(ic.Width * k)), h = Math.Max(1, (int)Math.Round(ic.Height * k));
                lock (gate) g.DrawImage(ic, new Rectangle(pic.Width - w, pic.Height - h, w, h), 0, 0, ic.Width, ic.Height, GraphicsUnit.Pixel);
            }
        }

        static Bitmap Icon(string ext)
        {
            lock (gate)
            {
                Bitmap b;
                if (cache.TryGetValue(ext, out b)) return b;
                b = null;
                try { b = Load(ext); } catch { b = null; }
                cache[ext] = b;
                return b;
            }
        }

        // ------------------------------------------------------------------ the icon Windows shows for this extension
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        const uint SHGFI_SYSICONINDEX = 0x4000, SHGFI_USEFILEATTRIBUTES = 0x10;
        const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        const int SHIL_EXTRALARGE = 2, SHIL_JUMBO = 4;
        const int ILD_TRANSPARENT = 1;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);

        [DllImport("shell32.dll", EntryPoint = "#727")]
        static extern int SHGetImageList(int list, ref Guid riid, out IntPtr ppv);

        [DllImport("comctl32.dll")]
        static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, int flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        static Bitmap Load(string ext)
        {
            var info = new SHFILEINFO();
            IntPtr r = SHGetFileInfo("file" + ext, FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_SYSICONINDEX | SHGFI_USEFILEATTRIBUTES);
            if (r == IntPtr.Zero) return null;

            // the 256 px icon first (sharp on Extra large icons), then the 48 px one
            foreach (int list in new[] { SHIL_JUMBO, SHIL_EXTRALARGE })
            {
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"); // IImageList
                IntPtr il;
                if (SHGetImageList(list, ref iid, out il) != 0 || il == IntPtr.Zero) continue;
                try
                {
                    IntPtr hi = ImageList_GetIcon(il, info.iIcon, ILD_TRANSPARENT);
                    if (hi == IntPtr.Zero) continue;
                    try
                    {
                        Bitmap full;
                        using (var ico = System.Drawing.Icon.FromHandle(hi)) full = ico.ToBitmap();
                        Bitmap t = Trim(full);
                        if (t != null) return t;
                    }
                    finally { DestroyIcon(hi); }
                }
                finally { Marshal.Release(il); }
            }
            return null;
        }

        // cut the empty border around the icon (big icons are often small inside a 256 px square)
        static Bitmap Trim(Bitmap b)
        {
            int w = b.Width, h = b.Height, minX = w, minY = h, maxX = -1, maxY = -1;
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                    for (int x = 0; x < w; x++)
                        if (row[x * 4 + 3] > 8)
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                }
            }
            finally { b.UnlockBits(d); }
            if (maxX < 0) { b.Dispose(); return null; }
            // a jumbo icon that is really a 32/48 px icon in a corner looks blurry: use the next size
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            if (w >= 256 && Math.Max(cw, ch) < 96) { b.Dispose(); return null; }
            var o = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(o))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(b, new Rectangle(0, 0, cw, ch), minX, minY, cw, ch, GraphicsUnit.Pixel);
            }
            b.Dispose();
            return o;
        }
    }
}
