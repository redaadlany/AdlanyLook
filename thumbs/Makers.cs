using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AdlanysThumbs
{
    // Finds what kind of file it is (by its first bytes, then by its name) and makes the picture.
    static class Makers
    {
        const long MaxPdfBytes = 300L * 1024 * 1024;

        public static Bitmap Make(Stream s, string name, int size)
        {
            string ext = "";
            try { ext = Path.GetExtension(name ?? "").ToLowerInvariant(); } catch { }
            s.Position = 0;
            var head = new byte[64];
            int n = ReadFull(s, head, 0, head.Length);
            s.Position = 0;
            string start = Encoding.ASCII.GetString(head, 0, Math.Min(n, 16));

            // Photoshop
            if (start.StartsWith("8BPS")) return Psd(s, size);

            // photos and pictures: JPG / JFIF, PNG, GIF, BMP, TIFF
            bool jpg = n >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF;
            bool png = n >= 4 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47;
            bool tif = n >= 4 && ((head[0] == 0x49 && head[1] == 0x49 && head[2] == 0x2A && head[3] == 0) || (head[0] == 0x4D && head[1] == 0x4D && head[2] == 0 && head[3] == 0x2A));
            if (jpg || png || tif || start.StartsWith("GIF8") || (start.StartsWith("BM") && (ext == ".bmp" || ext == ".dib")))
                return Photo(s, size);

            // PDF, and Illustrator saved with "Create PDF Compatible File"
            if (start.StartsWith("%PDF"))
            {
                Bitmap b = null;
                if (s.Length <= MaxPdfBytes) b = Pdf(s, size);
                if (b == null) b = Xmp(s);
                return b;
            }

            // EPS with a preview inside (the binary kind)
            if (n >= 4 && head[0] == 0xC5 && head[1] == 0xD0 && head[2] == 0xD3 && head[3] == 0xC6) return EpsBinary(s, size);

            // PostScript EPS / old Illustrator: the small picture Adobe keeps in the file
            if (start.StartsWith("%!PS")) return Xmp(s);

            // InDesign
            if (n >= 16 && head[0] == 0x06 && head[1] == 0x06 && head[2] == 0xED && head[3] == 0xF5) return Xmp(s);

            // SVGZ (gzip) or SVG
            if (n >= 2 && head[0] == 0x1F && head[1] == 0x8B)
            {
                using (var gz = new GZipStream(s, CompressionMode.Decompress, true))
                using (var ms = new MemoryStream())
                {
                    CopyMax(gz, ms, 64L * 1024 * 1024);
                    return Svg.Render(ms.ToArray(), size);
                }
            }
            if (ext == ".svg" || LooksLikeSvg(head, n))
            {
                if (s.Length > 64L * 1024 * 1024) return null;
                return Svg.Render(ReadAll(s), size);
            }

            if (ext == ".indd" || ext == ".eps" || ext == ".ai") return Xmp(s);
            if (ext == ".tga" || ext == ".icb" || ext == ".vda" || ext == ".vst") return Tga.Read(s);

            // unknown name: TGA has no signature, try it last
            try { return Tga.Read(s); } catch { return null; }
        }

        static bool LooksLikeSvg(byte[] head, int n)
        {
            string t = Encoding.UTF8.GetString(head, 0, n).TrimStart('﻿', ' ', '\r', '\n', '\t');
            return t.StartsWith("<?xml") || t.StartsWith("<svg") || t.StartsWith("<!--") || t.StartsWith("<!DOCTYPE svg");
        }

        // ------------------------------------------------------------------ helpers
        public static int ReadFull(Stream s, byte[] b, int off, int count)
        {
            int r = 0;
            while (r < count) { int k = s.Read(b, off + r, count - r); if (k <= 0) break; r += k; }
            return r;
        }
        public static byte[] ReadAll(Stream s)
        {
            s.Position = 0;
            using (var ms = new MemoryStream()) { CopyMax(s, ms, long.MaxValue); return ms.ToArray(); }
        }
        static void CopyMax(Stream from, Stream to, long max)
        {
            var buf = new byte[1 << 16]; long total = 0; int k;
            while ((k = from.Read(buf, 0, buf.Length)) > 0) { to.Write(buf, 0, k); total += k; if (total > max) throw new Exception("too big"); }
        }
        static Bitmap FromBytes(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var im = Image.FromStream(ms))
            {
                var b = new Bitmap(im.Width, im.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(b)) g.DrawImage(im, 0, 0, im.Width, im.Height);
                return b;
            }
        }

        // ------------------------------------------------------------------ photos (turned the right way)
        static Bitmap Photo(Stream s, int size)
        {
            if (s.Length > 400L * 1024 * 1024) return null;
            using (var ms = new MemoryStream(ReadAll(s)))
            using (var im = Image.FromStream(ms, false, false))
            {
                RotateFlipType turn = RotateFlipType.RotateNoneFlipNone;
                try
                {
                    foreach (int id in im.PropertyIdList)
                    {
                        if (id != 0x0112) continue;
                        switch (BitConverter.ToUInt16(im.GetPropertyItem(id).Value, 0))
                        {
                            case 2: turn = RotateFlipType.RotateNoneFlipX; break;
                            case 3: turn = RotateFlipType.Rotate180FlipNone; break;
                            case 4: turn = RotateFlipType.Rotate180FlipX; break;
                            case 5: turn = RotateFlipType.Rotate90FlipX; break;
                            case 6: turn = RotateFlipType.Rotate90FlipNone; break;
                            case 7: turn = RotateFlipType.Rotate270FlipX; break;
                            case 8: turn = RotateFlipType.Rotate270FlipNone; break;
                        }
                    }
                }
                catch { }
                // make it small right away (a 6000 px photo does not need to stay big)
                int w = im.Width, h = im.Height;
                double k = Math.Min(1.0, (size * 2.0) / Math.Max(w, h));
                int nw = Math.Max(1, (int)Math.Round(w * k)), nh = Math.Max(1, (int)Math.Round(h * k));
                var b = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(im, new Rectangle(0, 0, nw, nh), 0, 0, w, h, GraphicsUnit.Pixel);
                }
                if (turn != RotateFlipType.RotateNoneFlipNone) b.RotateFlip(turn);
                return b;
            }
        }

        // ------------------------------------------------------------------ the little picture Adobe stores in XMP (AI, INDD, EPS)
        static readonly byte[] XmpMark = Encoding.ASCII.GetBytes("xmpGImg:image");

        public static Bitmap Xmp(Stream s)
        {
            s.Position = 0;
            long found = Find(s, XmpMark);
            if (found < 0) return null;
            s.Position = found + XmpMark.Length;
            var buf = new byte[4 * 1024 * 1024];
            int n = ReadFull(s, buf, 0, buf.Length);
            // either  xmpGImg:image>BASE64</xmpGImg:image>   or   xmpGImg:image="BASE64"
            int i = 0;
            while (i < n && (buf[i] == ' ' || buf[i] == '\r' || buf[i] == '\n' || buf[i] == '\t')) i++;
            if (i < n && buf[i] == '=') { i++; while (i < n && buf[i] != '"' && buf[i] != '\'') i++; i++; }
            else if (i < n && buf[i] == '>') i++;
            else return null;
            var sb = new StringBuilder();
            for (; i < n; i++)
            {
                byte c = buf[i];
                if (c == '<' || c == '"' || c == '\'') break;
                if (c == '&')
                {
                    // &#xA; and friends: line breaks inside the base64
                    while (i < n && buf[i] != ';') i++;
                    continue;
                }
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=') sb.Append((char)c);
            }
            if (sb.Length < 100) return null;
            string b64 = sb.ToString();
            int pad = b64.IndexOf('='); if (pad > 0) b64 = b64.Substring(0, pad);
            while (b64.Length % 4 != 0) b64 += "=";
            try { return FromBytes(Convert.FromBase64String(b64)); } catch { return null; }
        }

        // position of the first match, reading the file piece by piece
        static long Find(Stream s, byte[] mark)
        {
            var buf = new byte[1 << 20];
            long basePos = s.Position;
            int keep = 0;
            while (true)
            {
                int n = s.Read(buf, keep, buf.Length - keep);
                if (n <= 0) return -1;
                int total = keep + n;
                for (int i = 0; i + mark.Length <= total; i++)
                {
                    if (buf[i] != mark[0]) continue;
                    int j = 1; while (j < mark.Length && buf[i + j] == mark[j]) j++;
                    if (j == mark.Length) return basePos + i;
                }
                keep = Math.Min(mark.Length - 1, total);
                Buffer.BlockCopy(buf, total - keep, buf, 0, keep);
                basePos += total - keep;
            }
        }

        // ------------------------------------------------------------------ EPS with a TIFF or WMF preview
        static Bitmap EpsBinary(Stream s, int size)
        {
            var h = new byte[30];
            ReadFull(s, h, 0, 30);
            long psOff = BitConverter.ToUInt32(h, 4), psLen = BitConverter.ToUInt32(h, 8);
            long wmfOff = BitConverter.ToUInt32(h, 12), wmfLen = BitConverter.ToUInt32(h, 16);
            long tifOff = BitConverter.ToUInt32(h, 20), tifLen = BitConverter.ToUInt32(h, 24);
            if (tifLen > 0 && tifLen < 200L * 1024 * 1024)
            {
                try { s.Position = tifOff; var d = new byte[tifLen]; ReadFull(s, d, 0, d.Length); return FromBytes(d); } catch { }
            }
            if (wmfLen > 0 && wmfLen < 100L * 1024 * 1024)
            {
                try
                {
                    s.Position = wmfOff; var d = new byte[wmfLen]; ReadFull(s, d, 0, d.Length);
                    using (var ms = new MemoryStream(d))
                    using (var mf = new Metafile(ms))
                    {
                        int w = mf.Width, hh = mf.Height;
                        double k = size / (double)Math.Max(1, Math.Max(w, hh));
                        int ow = Math.Max(1, (int)(w * k)), oh = Math.Max(1, (int)(hh * k));
                        var b = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawImage(mf, 0, 0, ow, oh); }
                        return b;
                    }
                }
                catch { }
            }
            s.Position = psOff;
            return Xmp(s);
        }

        // ------------------------------------------------------------------ PDF / AI pages, with Windows' own PDF engine
#if PDF
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            done.WaitOne(30000);
            return op.GetResults();
        }
        static void WaitAction(Windows.Foundation.IAsyncAction op)
        {
            var done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            done.WaitOne(30000);
            op.GetResults();
        }

        static Bitmap Pdf(Stream s, int size)
        {
            try
            {
                byte[] data = ReadAll(s);
                var ras = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                var w = new Windows.Storage.Streams.DataWriter(ras);
                w.WriteBytes(data);
                Wait(w.StoreAsync());
                Wait(w.FlushAsync());
                w.DetachStream();
                ras.Seek(0);
                var doc = Wait(Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(ras));
                if (doc.PageCount == 0) return null;
                var p = doc.GetPage(0);
                var opt = new Windows.Data.Pdf.PdfPageRenderOptions();
                opt.DestinationWidth = (uint)Math.Max(32, size);
                var outS = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                WaitAction(p.RenderToStreamAsync(outS, opt));
                ulong len = outS.Size;
                var reader = new Windows.Storage.Streams.DataReader(outS.GetInputStreamAt(0));
                Wait(reader.LoadAsync((uint)len));
                var bytes = new byte[len];
                reader.ReadBytes(bytes);
                return FromBytes(bytes);
            }
            catch { return null; }
        }
#else
        static Bitmap Pdf(Stream s, int size) { return null; }
#endif

        // ------------------------------------------------------------------ Photoshop (PSD / PSB): the full picture
        static Bitmap Psd(Stream s, int size)
        {
            var r = new BE(s);
            r.Pos = 4;
            int ver = r.U16(); bool psb = ver == 2; r.Skip(6);
            int channels = r.U16(); int height = r.I32(); int width = r.I32(); int depth = r.U16(); int mode = r.U16();
            r.Skip(r.U32());
            long resLen = r.U32(), resEnd = r.Pos + resLen;
            byte[] thumb = null;
            while (r.Pos + 12 <= resEnd)
            {
                if (r.Sig() != "8BIM") break;
                int id = r.U16(); int nl = r.U8(); r.Skip(nl + ((nl + 1) % 2 == 1 ? 1 : 0));
                long sz = r.U32(); long st = r.Pos;
                if ((id == 1036 || id == 1033) && sz > 28)
                {
                    int fmt = r.I32(); r.Skip(24);
                    if (fmt == 1) thumb = r.Bytes(sz - 28);
                }
                r.Pos = st + sz + (sz % 2);
            }
            r.Pos = resEnd;
            long lmLen = psb ? r.I64() : r.U32();
            long lmStart = r.Pos;
            bool mergedAlpha = false;
            if (lmLen > 0)
            {
                long liLen = psb ? r.I64() : r.U32();
                if (liLen > 0) { short count = r.I16(); mergedAlpha = count < 0; }
            }
            long merged = lmStart + lmLen;
            try
            {
                var b = PsdComposite(r, merged, psb, channels, width, height, depth, mode, mergedAlpha, size);
                if (b != null) return b;
            }
            catch { }
            if (thumb != null) { try { return FromBytes(thumb); } catch { } }
            return null;
        }

        static Bitmap PsdComposite(BE r, long merged, bool psb, int channels, int width, int height, int depth, int mode, bool mergedAlpha, int size)
        {
            if (depth != 8 && depth != 16) return null;
            if (mode != 1 && mode != 3 && mode != 4 && mode != 8) return null;
            r.Pos = merged;
            int comp = r.U16();
            if (comp != 0 && comp != 1) return null;
            int bpc = depth / 8;
            int rowBytes = width * bpc;
            int colorCh = mode == 4 ? 4 : (mode == 3 ? 3 : 1);
            bool alpha = mergedAlpha && channels > colorCh;
            int need = Math.Min(channels, colorCh + (alpha ? 1 : 0));
            if (need < colorCh) return null;
            int k = Math.Max(1, (int)Math.Ceiling(Math.Max(width, height) / (double)Math.Max(64, size)));
            int ow = (width + k - 1) / k, oh = (height + k - 1) / k;
            var planes = new byte[need][];
            for (int c = 0; c < need; c++) planes[c] = new byte[ow * oh];
            long[] counts = null;
            if (comp == 1)
            {
                int cnt = height * need; counts = new long[height * channels];
                for (int i = 0; i < cnt; i++) counts[i] = psb ? r.U32() : r.U16();
                // skip the rest of the row lengths
                long one = psb ? 4 : 2;
                r.Pos = r.Pos + (long)(height * channels - cnt) * one;
            }
            long pos = r.Pos;
            var row = new byte[rowBytes];
            for (int c = 0; c < need; c++)
            {
                for (int y = 0; y < height; y++)
                {
                    long len = comp == 1 ? counts[c * height + y] : rowBytes;
                    if (y % k == 0)
                    {
                        r.Pos = pos;
                        if (comp == 1) PackBits(r.Bytes(len), row);
                        else { var src = r.Bytes(rowBytes); Buffer.BlockCopy(src, 0, row, 0, rowBytes); }
                        int oy = y / k; var pl = planes[c];
                        for (int x = 0, ox = 0; x < width; x += k, ox++) pl[oy * ow + ox] = row[x * bpc];
                    }
                    pos += len;
                }
            }
            var bmp = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
            var d = bmp.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var px = new byte[ow * 4];
            for (int y = 0; y < oh; y++)
            {
                for (int x = 0; x < ow; x++)
                {
                    int i = y * ow + x;
                    byte R, G, B, A = 255;
                    if (mode == 3) { R = planes[0][i]; G = planes[1][i]; B = planes[2][i]; if (alpha) A = planes[3][i]; }
                    else if (mode == 4) { int cc = planes[0][i], m = planes[1][i], yy = planes[2][i], kk = planes[3][i]; R = (byte)(cc * kk / 255); G = (byte)(m * kk / 255); B = (byte)(yy * kk / 255); }
                    else { R = G = B = planes[0][i]; if (alpha) A = planes[1][i]; }
                    px[x * 4] = B; px[x * 4 + 1] = G; px[x * 4 + 2] = R; px[x * 4 + 3] = A;
                }
                Marshal.Copy(px, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px.Length);
            }
            bmp.UnlockBits(d);
            return bmp;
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

        // big-endian reader
        class BE
        {
            Stream S; byte[] b = new byte[8];
            public BE(Stream s) { S = s; }
            public long Pos { get { return S.Position; } set { S.Position = value; } }
            void Fill(int n) { if (ReadFull(S, b, 0, n) < n) throw new EndOfStreamException(); }
            public byte U8() { Fill(1); return b[0]; }
            public short I16() { Fill(2); return (short)((b[0] << 8) | b[1]); }
            public ushort U16() { Fill(2); return (ushort)((b[0] << 8) | b[1]); }
            public int I32() { Fill(4); return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]; }
            public uint U32() { Fill(4); return (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]); }
            public long I64() { Fill(8); long v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[i]; return v; }
            public string Sig() { Fill(4); return Encoding.ASCII.GetString(b, 0, 4); }
            public byte[] Bytes(long n) { var o = new byte[n]; if (ReadFull(S, o, 0, (int)n) < n) throw new EndOfStreamException(); return o; }
            public void Skip(long n) { S.Position += n; }
        }
    }

    // ------------------------------------------------------------------ TGA (Targa)
    static class Tga
    {
        public static Bitmap Read(Stream s)
        {
            s.Position = 0;
            var h = new byte[18];
            if (Makers.ReadFull(s, h, 0, 18) < 18) return null;
            int idLen = h[0], cmapType = h[1], type = h[2];
            int cmapStart = h[3] | (h[4] << 8), cmapLen = h[5] | (h[6] << 8), cmapDepth = h[7];
            int w = h[12] | (h[13] << 8), ht = h[14] | (h[15] << 8), bpp = h[16], desc = h[17];
            bool rle = type >= 9;
            int baseType = rle ? type - 8 : type;
            if (baseType < 1 || baseType > 3 || w <= 0 || ht <= 0 || w > 32768 || ht > 32768) return null;
            if (cmapType > 1) return null;
            if (bpp != 8 && bpp != 15 && bpp != 16 && bpp != 24 && bpp != 32) return null;
            if (baseType == 1 && cmapType != 1) return null;
            if ((long)w * ht > 100L * 1000 * 1000) return null;
            s.Position = 18 + idLen;
            int[] pal = null;
            if (cmapType == 1)
            {
                int eb = (cmapDepth + 7) / 8;
                var cm = new byte[cmapLen * eb];
                Makers.ReadFull(s, cm, 0, cm.Length);
                pal = new int[cmapStart + cmapLen];
                for (int i = 0; i < cmapLen; i++) pal[cmapStart + i] = Color32(cm, i * eb, cmapDepth, true);
            }
            int pb = (bpp + 7) / 8;
            int count = w * ht;
            var outp = new int[count];
            var px = new byte[4];
            int idx = 0;
            bool attrAlpha = (desc & 0x0F) > 0;
            Func<byte[], int> conv = delegate (byte[] p)
            {
                if (baseType == 1) { int ix = p[0] | (pb > 1 ? p[1] << 8 : 0); return pal != null && ix < pal.Length ? pal[ix] : unchecked((int)0xFF000000); }
                if (baseType == 3) { int g = p[0]; return unchecked((int)0xFF000000) | (g << 16) | (g << 8) | g; }
                return Color32(p, 0, bpp, attrAlpha);
            };
            while (idx < count)
            {
                if (rle)
                {
                    int ph = s.ReadByte(); if (ph < 0) break;
                    int n = (ph & 0x7F) + 1;
                    if ((ph & 0x80) != 0)
                    {
                        if (Makers.ReadFull(s, px, 0, pb) < pb) break;
                        int c = conv(px);
                        for (int j = 0; j < n && idx < count; j++) outp[idx++] = c;
                    }
                    else
                    {
                        for (int j = 0; j < n && idx < count; j++) { if (Makers.ReadFull(s, px, 0, pb) < pb) { idx = count; break; } outp[idx++] = conv(px); }
                    }
                }
                else
                {
                    if (Makers.ReadFull(s, px, 0, pb) < pb) break;
                    outp[idx++] = conv(px);
                }
            }
            // 32-bit files where every alpha is 0 are really opaque
            if (bpp == 32)
            {
                bool any = false;
                for (int i = 0; i < count && !any; i++) if ((outp[i] >> 24) != 0) any = true;
                if (!any) for (int i = 0; i < count; i++) outp[i] |= unchecked((int)0xFF000000);
            }
            bool topDown = (desc & 0x20) != 0, rightLeft = (desc & 0x10) != 0;
            var bmp = new Bitmap(w, ht, PixelFormat.Format32bppArgb);
            var d = bmp.LockBits(new Rectangle(0, 0, w, ht), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var row = new int[w];
            for (int y = 0; y < ht; y++)
            {
                int sy = topDown ? y : ht - 1 - y;
                for (int x = 0; x < w; x++) row[x] = outp[sy * w + (rightLeft ? w - 1 - x : x)];
                Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w);
            }
            bmp.UnlockBits(d);
            return bmp;
        }

        static int Color32(byte[] p, int o, int depth, bool useAlpha)
        {
            if (depth == 24) return unchecked((int)0xFF000000) | (p[o + 2] << 16) | (p[o + 1] << 8) | p[o];
            if (depth == 32) return ((useAlpha ? p[o + 3] : 255) << 24) | (p[o + 2] << 16) | (p[o + 1] << 8) | p[o];
            if (depth == 15 || depth == 16)
            {
                int v = p[o] | (p[o + 1] << 8);
                int r = (v >> 10) & 31, g = (v >> 5) & 31, b = v & 31;
                return unchecked((int)0xFF000000) | ((r * 255 / 31) << 16) | ((g * 255 / 31) << 8) | (b * 255 / 31);
            }
            int gr = p[o];
            return unchecked((int)0xFF000000) | (gr << 16) | (gr << 8) | gr;
        }
    }
}
