using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace AdlanysLook
{
    static class Loaders
    {
        // any picture Windows can read (PNG, JPG, GIF, BMP, TIFF, ICO, and WebP / HEIC / RAW when their codecs are installed)
        public static Bitmap Wic(string path, int maxSide, out int fullW, out int fullH)
        {
            fullW = fullH = 0;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                var f0 = dec.Frames[0]; fullW = f0.PixelWidth; fullH = f0.PixelHeight;
            }
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.UriSource = new Uri(path);
            if (Math.Max(fullW, fullH) > maxSide) { if (fullW >= fullH) bi.DecodePixelWidth = maxSide; else bi.DecodePixelHeight = maxSide; }
            bi.EndInit(); bi.Freeze();
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bi));
            using (var ms = new MemoryStream()) { enc.Save(ms); ms.Position = 0; using (var tmp = new Bitmap(ms)) return new Bitmap(tmp); }
        }

        // ---------------------------------------------------------------- the picture Explorer shows for a file
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        public static Bitmap ShellImage(string path, int size, bool iconOnly)
        {
            try
            {
                IShellItemImageFactory f;
                SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                IntPtr hbm;
                int flags = iconOnly ? 0x4 : 0x0; // SIIGBF_ICONONLY or resize-to-fit
                if (f.GetImage(new SIZE(size, size), flags, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                try { return WithAlpha(hbm); } finally { Native.DeleteObject(hbm); Marshal.ReleaseComObject(f); }
            }
            catch { return null; }
        }

        // keep the transparency of a 32-bit HBITMAP (Image.FromHbitmap drops it)
        static Bitmap WithAlpha(IntPtr hbm)
        {
            using (var b = Image.FromHbitmap(hbm))
            {
                if (Image.GetPixelFormatSize(b.PixelFormat) < 32) return new Bitmap(b);
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, b.PixelFormat);
                try
                {
                    var outp = new Bitmap(b.Width, b.Height, d.Stride, PixelFormat.Format32bppArgb, d.Scan0);
                    var copy = new Bitmap(outp); outp.Dispose();
                    // all-zero alpha means the bitmap had no alpha at all
                    bool any = false; for (int y = 0; y < copy.Height && !any; y += 4) for (int x = 0; x < copy.Width && !any; x += 4) if (copy.GetPixel(x, y).A != 0) any = true;
                    if (!any) { copy.Dispose(); return new Bitmap(b); }
                    return copy;
                }
                finally { b.UnlockBits(d); }
            }
        }
    }
}
