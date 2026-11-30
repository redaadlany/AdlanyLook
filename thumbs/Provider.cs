using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

[assembly: AssemblyTitle("Adlany's Look thumbnails")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: ComVisible(false)]

namespace AdlanysThumbs
{
    // ------------------------------------------------------------------ what Windows asks a thumbnail maker for
    [ComVisible(true), ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IThumbnailProvider
    {
        void GetThumbnail(uint cx, out IntPtr phbmp, out uint pdwAlpha);
    }

    [ComVisible(true), ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInitializeWithStream
    {
        void Initialize(IStream pstream, uint grfMode);
    }

    // File Explorer gives the file (as a stream) and a size; we give back a picture.
    [ComVisible(true), Guid("80ec6ee3-8fbe-4745-9de8-5af9994f56ac"), ClassInterface(ClassInterfaceType.None)]
    public class ThumbProvider : IThumbnailProvider, IInitializeWithStream
    {
        IStream stream;

        public void Initialize(IStream pstream, uint grfMode)
        {
            stream = pstream;
        }

        public void GetThumbnail(uint cx, out IntPtr phbmp, out uint pdwAlpha)
        {
            phbmp = IntPtr.Zero;
            pdwAlpha = 2; // WTSAT_ARGB
            Bitmap pic = null;
            try
            {
                string name = "";
                try
                {
                    System.Runtime.InteropServices.ComTypes.STATSTG st;
                    stream.Stat(out st, 0);
                    if (st.pwcsName != null) name = st.pwcsName;
                }
                catch { }
                using (var raw = new ComStream(stream))
                using (var s = new BufferedStream(raw, 1 << 16))
                {
                    int size = (int)Math.Max(32, Math.Min(cx, 2048));
                    pic = Makers.Make(s, name, size);
                    if (pic != null)
                    {
                        using (var fit = Fit(pic, size))
                        {
                            string ext = "";
                            try { ext = Path.GetExtension(name).ToLowerInvariant(); } catch { }
                            try { Badge.Draw(fit, ext); } catch { }
                            phbmp = ToHBitmap(fit);
                        }
                    }
                }
            }
            catch { phbmp = IntPtr.Zero; }
            finally
            {
                if (pic != null) pic.Dispose();
                try { if (stream != null) Marshal.ReleaseComObject(stream); } catch { }
                stream = null;
            }
            if (phbmp == IntPtr.Zero) throw new COMException("No thumbnail", unchecked((int)0x80004005));
        }

        // make it fit in size x size, keep the proportions, never bigger than it is
        static Bitmap Fit(Bitmap b, int size)
        {
            int w = b.Width, h = b.Height;
            double k = Math.Min(1.0, size / (double)Math.Max(w, h));
            int nw = Math.Max(1, (int)Math.Round(w * k)), nh = Math.Max(1, (int)Math.Round(h * k));
            var o = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(o))
            using (var ia = new ImageAttributes())
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(b, new Rectangle(0, 0, nw, nh), 0, 0, w, h, GraphicsUnit.Pixel, ia);
            }
            return o;
        }

        // ------------------------------------------------------------------ 32-bit picture with transparency for Windows
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        static IntPtr ToHBitmap(Bitmap b)
        {
            int w = b.Width, h = b.Height;
            var bi = new BITMAPINFOHEADER();
            bi.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32; bi.biCompression = 0;
            IntPtr bits;
            IntPtr hbm = CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (hbm == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                    Marshal.Copy(row, 0, new IntPtr(bits.ToInt64() + (long)y * w * 4), row.Length);
                }
            }
            finally { b.UnlockBits(d); }
            return hbm;
        }
    }

    // ------------------------------------------------------------------ the Windows stream as a normal .NET stream
    class ComStream : Stream
    {
        IStream s;
        IntPtr num = Marshal.AllocCoTaskMem(8);
        public ComStream(IStream stream) { s = stream; }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override bool CanWrite { get { return false; } }
        public override long Length
        {
            get { System.Runtime.InteropServices.ComTypes.STATSTG st; s.Stat(out st, 1); return st.cbSize; }
        }
        public override long Position
        {
            get { return Seek(0, SeekOrigin.Current); }
            set { Seek(value, SeekOrigin.Begin); }
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return 0;
            if (offset != 0)
            {
                var tmp = new byte[count];
                int n0 = Read(tmp, 0, count);
                Buffer.BlockCopy(tmp, 0, buffer, offset, n0);
                return n0;
            }
            Marshal.WriteInt32(num, 0);
            s.Read(buffer, count, num);
            return Marshal.ReadInt32(num);
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            s.Seek(offset, (int)origin, num);
            return Marshal.ReadInt64(num);
        }
        public override void Flush() { }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        protected override void Dispose(bool disposing)
        {
            if (num != IntPtr.Zero) { Marshal.FreeCoTaskMem(num); num = IntPtr.Zero; }
            base.Dispose(disposing);
        }
    }
}
