using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace AdlanysLook
{
    // Reads Photoshop files (PSD and PSB) on its own, without Photoshop:
    // the full picture, the small preview Photoshop stores, and every layer as its own picture.
    class PsdLayer
    {
        public string Name = "";
        public string Path = "";       // groups it is in, like "Header / Logo"
        public int Top, Left, Bottom, Right;
        public bool Hidden;
        public byte Opacity = 255;
        public string Blend = "norm";
        public string Kind = "pixel";  // pixel, text, smart, shape, adjustment, group
        public List<string> Keys = new List<string>();
        public List<short> ChannelIds = new List<short>();
        public List<long> ChannelLengths = new List<long>();
        public List<long> ChannelOffsets = new List<long>();
        public int Index;
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public bool HasPixels { get { return Width > 0 && Height > 0 && Kind != "group"; } }
    }

    class PsdFile
    {
        public string FilePath;
        public bool IsPsb;
        public int Channels, Width, Height, Depth, Mode;
        public byte[] Thumbnail;          // JPEG
        public bool MergedHasAlpha;
        public long LayerSectionStart, LayerSectionEnd, MergedStart;
        public List<PsdLayer> Layers = new List<PsdLayer>();
        public bool LayersRead;

        // ---------------------------------------------------------------- big-endian reading
        class Reader
        {
            public Stream S;
            byte[] b = new byte[8];
            public Reader(Stream s) { S = s; }
            public long Pos { get { return S.Position; } set { S.Position = value; } }
            void Fill(int n) { int r = 0; while (r < n) { int k = S.Read(b, r, n - r); if (k <= 0) throw new EndOfStreamException(); r += k; } }
            public byte U8() { Fill(1); return b[0]; }
            public short I16() { Fill(2); return (short)((b[0] << 8) | b[1]); }
            public ushort U16() { Fill(2); return (ushort)((b[0] << 8) | b[1]); }
            public int I32() { Fill(4); return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]; }
            public uint U32() { Fill(4); return (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]); }
            public long I64() { Fill(8); long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[i]; return v; }
            public string Sig() { Fill(4); return Encoding.ASCII.GetString(b, 0, 4); }
            public byte[] Bytes(long n) { var o = new byte[n]; int r = 0; while (r < n) { int k = S.Read(o, r, (int)(n - r)); if (k <= 0) throw new EndOfStreamException(); r += k; } return o; }
            public void Skip(long n) { S.Position += n; }
        }

        public static PsdFile Open(string path)
        {
            var p = new PsdFile { FilePath = path };
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
            {
                var r = new Reader(fs);
                if (r.Sig() != "8BPS") throw new Exception("This is not a Photoshop file.");
                int ver = r.U16(); p.IsPsb = ver == 2; r.Skip(6);
                p.Channels = r.U16(); p.Height = r.I32(); p.Width = r.I32(); p.Depth = r.U16(); p.Mode = r.U16();
                r.Skip(r.U32());                     // color mode data
                long resLen = r.U32(), resEnd = r.Pos + resLen;
                while (r.Pos + 12 <= resEnd)
                {
                    string sig = r.Sig(); if (sig != "8BIM") break;
                    int id = r.U16(); int nl = r.U8(); r.Skip(nl + ((nl + 1) % 2 == 1 ? 1 : 0));
                    long sz = r.U32(); long start = r.Pos;
                    if ((id == 1036 || id == 1033) && sz > 28)
                    {
                        int fmt = r.I32(); r.Skip(24);
                        if (fmt == 1) p.Thumbnail = r.Bytes(sz - 28);
                    }
                    r.Pos = start + sz + (sz % 2);
                }
                r.Pos = resEnd;
                long lmLen = p.IsPsb ? r.I64() : r.U32();
                p.LayerSectionStart = r.Pos; p.LayerSectionEnd = r.Pos + lmLen;
                if (lmLen > 0)
                {
                    long liLen = p.IsPsb ? r.I64() : r.U32();
                    if (liLen > 0) { short count = r.I16(); p.MergedHasAlpha = count < 0; }
                }
                p.MergedStart = p.LayerSectionEnd;
            }
            return p;
        }

        // ---------------------------------------------------------------- the flattened picture
        public Bitmap Composite(int maxSide)
        {
            using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
            {
                var r = new Reader(fs); r.Pos = MergedStart;
                int comp = r.U16();
                int bpc = Depth / 8; if (Depth != 8 && Depth != 16) throw new Exception("Unsupported depth");
                int rowBytes = Width * bpc;
                int colorCh = Mode == 4 ? 4 : (Mode == 3 ? 3 : 1);
                bool alpha = (Mode == 3 && Channels > 3 && MergedHasAlpha) || (Mode == 1 && Channels > 1 && MergedHasAlpha);
                int need = Math.Min(Channels, colorCh + (alpha ? 1 : 0));
                // keep only every k-th row/column for big files (fast preview)
                int k = Math.Max(1, (int)Math.Ceiling(Math.Max(Width, Height) / (double)Math.Max(64, maxSide)));
                int ow = (Width + k - 1) / k, oh = (Height + k - 1) / k;
                var planes = new byte[need][];
                for (int c = 0; c < need; c++) planes[c] = new byte[ow * oh];
                long[] counts = null; long countsEnd = r.Pos;
                if (comp == 1)
                {
                    int n = Height * Channels; counts = new long[n];
                    for (int i = 0; i < n; i++) counts[i] = IsPsb ? r.U32() : r.U16();
                    countsEnd = r.Pos;
                }
                byte[] row = new byte[rowBytes];
                long pos = countsEnd;
                for (int c = 0; c < Channels; c++)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        long len = comp == 1 ? counts[c * Height + y] : rowBytes;
                        bool want = c < need && y % k == 0;
                        if (want)
                        {
                            r.Pos = pos;
                            if (comp == 1) { byte[] src = r.Bytes(len); PackBits(src, row); }
                            else if (comp == 0) { byte[] src = r.Bytes(rowBytes); Buffer.BlockCopy(src, 0, row, 0, rowBytes); }
                            else throw new Exception("Compressed composite");
                            int oy = y / k; byte[] pl = planes[c];
                            for (int x = 0, ox = 0; x < Width; x += k, ox++) pl[oy * ow + ox] = row[x * bpc];
                        }
                        pos += len;
                    }
                    if (c == need - 1) break;
                }
                return ToBitmap(planes, ow, oh, colorCh, alpha);
            }
        }

        Bitmap ToBitmap(byte[][] planes, int w, int h, int colorCh, bool alpha)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                byte R, G, B, A = 255;
                if (Mode == 3) { R = planes[0][i]; G = planes[1][i]; B = planes[2][i]; if (alpha) A = planes[3][i]; }
                else if (Mode == 4) { int c = planes[0][i], m = planes[1][i], yy = planes[2][i], kk = planes[3][i]; R = (byte)(c * kk / 255); G = (byte)(m * kk / 255); B = (byte)(yy * kk / 255); }
                else { R = G = B = planes[0][i]; if (alpha && planes.Length > 1) A = planes[1][i]; }
                px[i * 4] = B; px[i * 4 + 1] = G; px[i * 4 + 2] = R; px[i * 4 + 3] = A;
            }
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            return bmp;
        }

        public Bitmap ThumbnailImage()
        {
            if (Thumbnail == null) return null;
            try { using (var ms = new MemoryStream(Thumbnail)) return new Bitmap(Image.FromStream(ms)); } catch { return null; }
        }

        static void PackBits(byte[] src, byte[] dst)
        {
            int i = 0, o = 0;
            while (i < src.Length && o < dst.Length)
            {
                int n = (sbyte)src[i++];
                if (n >= 0) { int c = n + 1; for (int j = 0; j < c && i < src.Length && o < dst.Length; j++) dst[o++] = src[i++]; }
                else if (n != -128) { int c = 1 - n; byte v = i < src.Length ? src[i++] : (byte)0; for (int j = 0; j < c && o < dst.Length; j++) dst[o++] = v; }
            }
        }

        // ---------------------------------------------------------------- layers
        static readonly HashSet<string> LongKeys = new HashSet<string> { "LMsk", "Lr16", "Lr32", "Layr", "Mt16", "Mt32", "Mtrn", "Alph", "FMsk", "lnk2", "FEid", "FXid", "PxSD" };

        public void ReadLayers()
        {
            if (LayersRead) return; LayersRead = true;
            if (LayerSectionEnd <= LayerSectionStart) return;
            using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
            {
                var r = new Reader(fs); r.Pos = LayerSectionStart;
                long liLen = IsPsb ? r.I64() : r.U32();
                long liEnd = r.Pos + liLen;
                if (liLen == 0)
                {
                    // 16/32-bit files keep their layers in an "Lr16"/"Lr32" block further on
                    r.Pos = liEnd; long gm = r.U32(); r.Skip(gm);
                    while (r.Pos + 12 < LayerSectionEnd)
                    {
                        string sig = r.Sig(); if (sig != "8BIM" && sig != "8B64") break;
                        string key = r.Sig(); long len = (IsPsb && LongKeys.Contains(key)) ? r.I64() : r.U32();
                        long st = r.Pos;
                        if (key == "Lr16" || key == "Lr32" || key == "Layr") { ReadLayerInfo(r, st + len); return; }
                        r.Pos = st + len + (len % 2);
                    }
                    return;
                }
                ReadLayerInfo(r, liEnd);
            }
        }

        void ReadLayerInfo(Reader r, long end)
        {
            int count = Math.Abs((int)r.I16());
            var list = new List<PsdLayer>();
            for (int i = 0; i < count; i++)
            {
                var L = new PsdLayer { Index = i };
                L.Top = r.I32(); L.Left = r.I32(); L.Bottom = r.I32(); L.Right = r.I32();
                int ch = r.U16();
                for (int c = 0; c < ch; c++) { L.ChannelIds.Add(r.I16()); L.ChannelLengths.Add(IsPsb ? r.I64() : r.U32()); }
                r.Sig(); L.Blend = r.Sig(); L.Opacity = r.U8(); r.U8(); byte flags = r.U8(); r.U8();
                L.Hidden = (flags & 2) != 0;
                long extra = r.U32(), extraEnd = r.Pos + extra;
                long mk = r.U32(); r.Skip(mk);
                long br = r.U32(); r.Skip(br);
                int nl = r.U8(); L.Name = Encoding.Default.GetString(r.Bytes(nl)); int pad = (nl + 1) % 4; if (pad != 0) r.Skip(4 - pad);
                while (r.Pos + 12 <= extraEnd)
                {
                    string sig = r.Sig();
                    if (sig != "8BIM" && sig != "8B64") break;
                    string key = r.Sig(); long len = (IsPsb && LongKeys.Contains(key)) ? r.I64() : r.U32();
                    long st = r.Pos; L.Keys.Add(key);
                    try
                    {
                        if (key == "luni" && len >= 4) { int n = r.I32(); var nb = r.Bytes(Math.Min(n * 2, (int)len - 4)); L.Name = Encoding.BigEndianUnicode.GetString(nb).TrimEnd('\0'); }
                        else if (key == "lsct" || key == "lsdk") { int t = r.I32(); if (t == 1 || t == 2) L.Kind = "group"; else if (t == 3) L.Kind = "end"; }
                        else if (key == "TySh" || key == "tySh") L.Kind = "text";
                        else if (key == "SoLd" || key == "PlLd" || key == "SoLE") L.Kind = "smart";
                        else if (key == "vmsk" || key == "vsms" || key == "vscg" || key == "SoCo" || key == "GdFl" || key == "PtFl") { if (L.Kind == "pixel") L.Kind = (key == "vmsk" || key == "vsms" || key == "vscg") ? "shape" : "fill"; }
                        else if (key == "levl" || key == "curv" || key == "hue2" || key == "blnc" || key == "brit" || key == "expA" || key == "vibA" || key == "mixr" || key == "selc" || key == "phfl" || key == "grdm" || key == "post" || key == "thrs" || key == "nvrt" || key == "clrL") L.Kind = "adjustment";
                    }
                    catch { }
                    long next = st + len; if (next <= st) break;
                    r.Pos = next;
                    // some writers pad the block to an even or 4-byte length
                    for (int a = 0; a < 3 && r.Pos + 4 <= extraEnd; a++) { long here = r.Pos; string s = r.Sig(); r.Pos = here; if (s == "8BIM" || s == "8B64") break; r.Pos = here + 1; }
                }
                r.Pos = extraEnd;
                list.Add(L);
            }
            // channel data offsets
            long pos = r.Pos;
            foreach (var L in list) { foreach (long len in L.ChannelLengths) { L.ChannelOffsets.Add(pos); pos += len; } }
            Layers = list;
            FixPaths();
        }

        // rebuild group names: walk top to bottom (end of list first)
        void FixPaths()
        {
            var stack = new List<string>();
            for (int i = Layers.Count - 1; i >= 0; i--)
            {
                var L = Layers[i];
                if (L.Kind == "group") { L.Path = string.Join(" / ", stack.ToArray()); stack.Add(L.Name); continue; }
                if (L.Kind == "end") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); continue; }
                L.Path = string.Join(" / ", stack.ToArray());
            }
        }

        // one layer as its own picture (with its transparency)
        public Bitmap LayerImage(PsdLayer L, int maxSide)
        {
            int w = L.Width, h = L.Height; if (w <= 0 || h <= 0) return null;
            if (Depth != 8 && Depth != 16) return null;
            int bpc = Depth / 8;
            int k = maxSide > 0 ? Math.Max(1, (int)Math.Ceiling(Math.Max(w, h) / (double)maxSide)) : 1;
            int ow = (w + k - 1) / k, oh = (h + k - 1) / k;
            int colorCh = Mode == 4 ? 4 : (Mode == 3 ? 3 : 1);
            var planes = new byte[colorCh + 1][];
            for (int c = 0; c <= colorCh; c++) { planes[c] = new byte[ow * oh]; if (c == colorCh) for (int i = 0; i < planes[c].Length; i++) planes[c][i] = 255; }
            using (var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
            {
                var r = new Reader(fs);
                for (int ci = 0; ci < L.ChannelIds.Count; ci++)
                {
                    int id = L.ChannelIds[ci]; int target = id == -1 ? colorCh : id;
                    if (target < 0 || target > colorCh) continue;
                    r.Pos = L.ChannelOffsets[ci];
                    long len = L.ChannelLengths[ci]; if (len < 2) continue;
                    int comp = r.U16();
                    byte[] full = DecodeChannel(r, comp, w, h, bpc, len - 2);
                    if (full == null) continue;
                    byte[] pl = planes[target];
                    for (int y = 0, oy = 0; y < h; y += k, oy++)
                        for (int x = 0, ox = 0; x < w; x += k, ox++)
                            pl[oy * ow + ox] = full[(y * w + x) * bpc];
                }
            }
            return ToBitmap(planes, ow, oh, colorCh, true);
        }

        byte[] DecodeChannel(Reader r, int comp, int w, int h, int bpc, long len)
        {
            int rowBytes = w * bpc; var outp = new byte[rowBytes * h];
            if (comp == 0) { var b = r.Bytes(Math.Min(len, outp.Length)); Buffer.BlockCopy(b, 0, outp, 0, b.Length); return outp; }
            if (comp == 1)
            {
                var counts = new long[h]; for (int y = 0; y < h; y++) counts[y] = IsPsb ? r.U32() : r.U16();
                var row = new byte[rowBytes];
                for (int y = 0; y < h; y++) { var src = r.Bytes(counts[y]); PackBits(src, row); Buffer.BlockCopy(row, 0, outp, y * rowBytes, rowBytes); }
                return outp;
            }
            if (comp == 2 || comp == 3)
            {
                var z = r.Bytes(len); if (z.Length < 3) return null;
                using (var ms = new MemoryStream(z, 2, z.Length - 2)) using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                {
                    int got = 0; while (got < outp.Length) { int n = ds.Read(outp, got, outp.Length - got); if (n <= 0) break; got += n; }
                }
                if (comp == 3)
                {
                    if (bpc == 1) { for (int y = 0; y < h; y++) for (int x = 1; x < w; x++) outp[y * rowBytes + x] += outp[y * rowBytes + x - 1]; }
                    else if (bpc == 2) { for (int y = 0; y < h; y++) for (int x = 1; x < w; x++) { int i = y * rowBytes + x * 2, p = i - 2; int v = ((outp[i] << 8) | outp[i + 1]) + ((outp[p] << 8) | outp[p + 1]); outp[i] = (byte)(v >> 8); outp[i + 1] = (byte)v; } }
                }
                return outp;
            }
            return null;
        }

        // when the file was saved without "maximize compatibility" the flat picture is empty: draw the visible layers ourselves
        public Bitmap DrawLayers(int maxSide)
        {
            ReadLayers();
            int k = Math.Max(1, (int)Math.Ceiling(Math.Max(Width, Height) / (double)Math.Max(64, maxSide)));
            int ow = (Width + k - 1) / k, oh = (Height + k - 1) / k;
            var bmp = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                for (int i = 0; i < Layers.Count; i++)
                {
                    var L = Layers[i];
                    if (L.Hidden || !L.HasPixels || L.Kind == "end" || L.Kind == "adjustment") continue;
                    using (var im = LayerImage(L, Math.Max(16, Math.Max(L.Width, L.Height) / k)))
                    {
                        if (im == null) continue;
                        var cm = new ColorMatrix { Matrix33 = L.Opacity / 255f };
                        using (var ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(im, new Rectangle(L.Left / k, L.Top / k, Math.Max(1, L.Width / k), Math.Max(1, L.Height / k)), 0, 0, im.Width, im.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                }
            }
            return bmp;
        }

        // is this picture all one color? (a sign the flat picture wasn't saved)
        public static bool LooksEmpty(Bitmap b)
        {
            if (b == null) return true;
            Color first = b.GetPixel(0, 0); int step = Math.Max(1, Math.Min(b.Width, b.Height) / 24);
            for (int y = 0; y < b.Height; y += step) for (int x = 0; x < b.Width; x += step) { var c = b.GetPixel(x, y); if (Math.Abs(c.R - first.R) + Math.Abs(c.G - first.G) + Math.Abs(c.B - first.B) + Math.Abs(c.A - first.A) > 12) return false; }
            return true;
        }

        public static Rectangle OpaqueBounds(Bitmap b)
        {
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[data.Stride * b.Height]; Marshal.Copy(data.Scan0, px, 0, px.Length); b.UnlockBits(data);
            int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (px[y * data.Stride + x * 4 + 3] > 0) { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; }
            if (maxX < 0) return Rectangle.Empty;
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }
    }
}
