using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AdlanysLook
{
    // The pictures placed inside a PDF or an Illustrator file (photos, textures, PNGs…), read straight from the file.
    class PdfImage
    {
        public int Obj, W, H, Bpc, Comps; public string Filter = "", Space = ""; public long DataStart, DataLen;
        public int Predictor = 1, Colors = 1, Columns; public int SMask; public string Name;
    }

    class PdfImages
    {
        public string FilePath; public List<PdfImage> Images = new List<PdfImage>();
        string txt; Dictionary<int, int> objPos = new Dictionary<int, int>();
        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        public static PdfImages Open(string path)
        {
            var p = new PdfImages { FilePath = path };
            p.txt = Latin1.GetString(File.ReadAllBytes(path));
            foreach (Match m in Regex.Matches(p.txt, @"(?<![0-9])(\d{1,7})\s+(\d{1,5})\s+obj\b")) p.objPos[int.Parse(m.Groups[1].Value)] = m.Index;
            var masks = new HashSet<int>();
            foreach (var kv in p.objPos)
            {
                string dict = p.DictAt(kv.Value);
                if (dict == null || !Regex.IsMatch(dict, @"/Subtype\s*/Image\b")) continue;
                var im = p.Parse(kv.Key, kv.Value, dict); if (im == null) continue;
                if (im.SMask > 0) masks.Add(im.SMask);
                p.Images.Add(im);
            }
            p.Images.RemoveAll(i => masks.Contains(i.Obj) || i.W < 8 || i.H < 8);
            // the same picture is often stored twice (PDF part + Illustrator part): keep one
            var seen = new HashSet<string>(); var keep = new List<PdfImage>();
            foreach (var i in p.Images) { string key = i.W + "x" + i.H + ":" + i.DataLen; if (seen.Add(key)) keep.Add(i); }
            p.Images = keep;
            int n = 1; foreach (var i in p.Images) i.Name = "Image " + (n++);
            return p;
        }

        // the "<< ... >>" dictionary of an object
        string DictAt(int pos)
        {
            int a = txt.IndexOf("<<", pos, Math.Min(400, txt.Length - pos), StringComparison.Ordinal); if (a < 0) return null;
            int depth = 0, i = a;
            for (; i < txt.Length - 1 && i < a + 20000; i++)
            {
                if (txt[i] == '<' && txt[i + 1] == '<') { depth++; i++; }
                else if (txt[i] == '>' && txt[i + 1] == '>') { depth--; i++; if (depth == 0) return txt.Substring(a, i - a + 1); }
            }
            return null;
        }
        static int Int(string d, string key) { var m = Regex.Match(d, "/" + key + @"\s+(\d+)(?!\s+\d+\s+R)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }
        static int Ref(string d, string key) { var m = Regex.Match(d, "/" + key + @"\s+(\d+)\s+\d+\s+R"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }
        int Num(string d, string key) { int v = Int(d, key); if (v > 0) return v; int r = Ref(d, key); if (r > 0 && objPos.ContainsKey(r)) { var m = Regex.Match(txt.Substring(objPos[r], Math.Min(80, txt.Length - objPos[r])), @"obj\s+(\d+)"); if (m.Success) return int.Parse(m.Groups[1].Value); } return 0; }

        PdfImage Parse(int obj, int pos, string d)
        {
            var im = new PdfImage { Obj = obj };
            im.W = Num(d, "Width"); im.H = Num(d, "Height"); im.Bpc = Math.Max(1, Num(d, "BitsPerComponent"));
            if (im.W <= 0 || im.H <= 0) return null;
            // "/Filter/FlateDecode" or "/Filter [/FlateDecode]"; two filters in a row is something else
            var fl = Regex.Match(d, @"/Filter\s*\[([^\]]*)\]");
            if (fl.Success) { var names = Regex.Matches(fl.Groups[1].Value, @"/(\w+)"); im.Filter = names.Count == 1 ? names[0].Groups[1].Value : (names.Count == 0 ? "" : "chain"); }
            else { var f1 = Regex.Match(d, @"/Filter\s*/(\w+)"); im.Filter = f1.Success ? f1.Groups[1].Value : ""; }
            var cs = Regex.Match(d, @"/ColorSpace\s*(\[\s*/(\w+)\s*(\d+\s+\d+\s+R|/\w+)?|/(\w+)|(\d+)\s+\d+\s+R)");
            if (cs.Success)
            {
                if (cs.Groups[2].Success) { im.Space = cs.Groups[2].Value; if (im.Space == "ICCBased") { var rr = Regex.Match(cs.Groups[3].Value, @"(\d+)"); int ico = rr.Success ? int.Parse(rr.Groups[1].Value) : 0; string id = ico > 0 && objPos.ContainsKey(ico) ? DictAt(objPos[ico]) : null; int nn = id != null ? Int(id, "N") : 3; im.Space = nn == 1 ? "DeviceGray" : nn == 4 ? "DeviceCMYK" : "DeviceRGB"; } }
                else if (cs.Groups[4].Success) im.Space = cs.Groups[4].Value;
                else if (cs.Groups[5].Success)
                {
                    int ro = int.Parse(cs.Groups[5].Value);
                    if (objPos.ContainsKey(ro)) { string body = txt.Substring(objPos[ro], Math.Min(300, txt.Length - objPos[ro])); var m2 = Regex.Match(body, @"\[\s*/ICCBased\s+(\d+)"); if (m2.Success) { int ico = int.Parse(m2.Groups[1].Value); string id = objPos.ContainsKey(ico) ? DictAt(objPos[ico]) : null; int nn = id != null ? Int(id, "N") : 3; im.Space = nn == 1 ? "DeviceGray" : nn == 4 ? "DeviceCMYK" : "DeviceRGB"; } else { var m3 = Regex.Match(body, @"/(DeviceRGB|DeviceGray|DeviceCMYK|Indexed)"); im.Space = m3.Success ? m3.Groups[1].Value : "DeviceRGB"; } }
                }
            }
            if (Regex.IsMatch(d, @"/ImageMask\s+true")) return null;
            im.Comps = im.Space == "DeviceGray" ? 1 : im.Space == "DeviceCMYK" ? 4 : 3;
            var dp = Regex.Match(d, @"/DecodeParms\s*\[?\s*<<(.*?)>>", RegexOptions.Singleline);
            if (dp.Success) { im.Predictor = Math.Max(1, Int(dp.Groups[1].Value, "Predictor")); im.Colors = Math.Max(1, Int(dp.Groups[1].Value, "Colors")); im.Columns = Int(dp.Groups[1].Value, "Columns"); }
            im.SMask = Ref(d, "SMask");
            int len = Num(d, "Length");
            int dictEnd = txt.IndexOf(d, pos, StringComparison.Ordinal) + d.Length;
            int st = txt.IndexOf("stream", dictEnd, StringComparison.Ordinal); if (st < 0 || st - dictEnd > 50) return null;
            st += 6; if (st < txt.Length && txt[st] == '\r') st++; if (st < txt.Length && txt[st] == '\n') st++;
            if (len <= 0 || st + len > txt.Length) { int e = txt.IndexOf("endstream", st, StringComparison.Ordinal); if (e < 0) return null; len = e - st; }
            im.DataStart = st; im.DataLen = len;
            if (im.Filter != "DCTDecode" && im.Filter != "FlateDecode" && im.Filter != "") return null;
            if (im.Space == "Indexed" || (im.Filter != "DCTDecode" && im.Bpc != 8)) return null;
            return im;
        }

        byte[] Raw(PdfImage im) { var b = new byte[im.DataLen]; for (long i = 0; i < im.DataLen; i++) b[i] = (byte)txt[(int)(im.DataStart + i)]; return b; }
        static byte[] Inflate(byte[] z)
        {
            using (var ms = new MemoryStream(z, 2, z.Length - 2)) using (var ds = new DeflateStream(ms, CompressionMode.Decompress)) using (var o = new MemoryStream()) { ds.CopyTo(o); return o.ToArray(); }
        }
        static byte[] UnPredict(byte[] d, int colors, int bpc, int columns)
        {
            int bpp = Math.Max(1, colors * bpc / 8), row = (columns * colors * bpc + 7) / 8;
            int rows = d.Length / (row + 1); var o = new byte[rows * row]; var prev = new byte[row];
            for (int y = 0; y < rows; y++)
            {
                int t = d[y * (row + 1)]; int s = y * (row + 1) + 1;
                for (int x = 0; x < row; x++)
                {
                    int a = x >= bpp ? o[y * row + x - bpp] : 0, b = prev[x], c = x >= bpp ? prev[x - bpp] : 0, v = d[s + x];
                    switch (t) { case 1: v += a; break; case 2: v += b; break; case 3: v += (a + b) / 2; break; case 4: { int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c); v += (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c); } break; }
                    o[y * row + x] = (byte)v;
                }
                Buffer.BlockCopy(o, y * row, prev, 0, row);
            }
            return o;
        }
        byte[] Pixels(PdfImage im)
        {
            var raw = Raw(im); byte[] d = im.Filter == "FlateDecode" ? Inflate(raw) : raw;
            if (im.Predictor >= 10) d = UnPredict(d, im.Colors > 1 ? im.Colors : im.Comps, 8, im.Columns > 0 ? im.Columns : im.W);
            return d;
        }

        public Bitmap Render(PdfImage im, int maxSide)
        {
            Bitmap full;
            if (im.Filter == "DCTDecode")
            {
                using (var ms = new MemoryStream(Raw(im))) using (var j = Image.FromStream(ms)) full = new Bitmap(j);
                if (im.Space == "DeviceCMYK") { /* Windows decodes CMYK JPEGs itself */ }
            }
            else
            {
                var d = Pixels(im); int w = im.W, h = im.H, c = im.Comps;
                full = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                var px = new byte[w * h * 4];
                for (int i = 0; i < w * h && (i + 1) * c <= d.Length; i++)
                {
                    byte r, g, b;
                    if (c == 1) r = g = b = d[i];
                    else if (c == 4) { int k = 255 - d[i * 4 + 3]; r = (byte)((255 - d[i * 4]) * k / 255); g = (byte)((255 - d[i * 4 + 1]) * k / 255); b = (byte)((255 - d[i * 4 + 2]) * k / 255); }
                    else { r = d[i * 3]; g = d[i * 3 + 1]; b = d[i * 3 + 2]; }
                    px[i * 4] = b; px[i * 4 + 1] = g; px[i * 4 + 2] = r; px[i * 4 + 3] = 255;
                }
                var bd = full.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb); Marshal.Copy(px, 0, bd.Scan0, px.Length); full.UnlockBits(bd);
            }
            // transparency kept in a separate grey picture
            if (im.SMask > 0 && objPos.ContainsKey(im.SMask))
            {
                try
                {
                    string md = DictAt(objPos[im.SMask]); var m = Parse(im.SMask, objPos[im.SMask], md);
                    if (m != null && m.W > 0)
                    {
                        byte[] a;
                        if (m.Filter == "DCTDecode") { using (var ms = new MemoryStream(Raw(m))) using (var j = new Bitmap(Image.FromStream(ms))) { a = new byte[m.W * m.H]; for (int y = 0; y < m.H; y++) for (int x = 0; x < m.W; x++) a[y * m.W + x] = j.GetPixel(x, y).R; } }
                        else a = Pixels(m);
                        var b32 = full.Clone(new Rectangle(0, 0, full.Width, full.Height), PixelFormat.Format32bppArgb); full.Dispose(); full = b32;
                        var bd = full.LockBits(new Rectangle(0, 0, full.Width, full.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                        var px = new byte[bd.Stride * full.Height]; Marshal.Copy(bd.Scan0, px, 0, px.Length);
                        for (int y = 0; y < full.Height; y++) for (int x = 0; x < full.Width; x++)
                        {
                            int mx = x * m.W / full.Width, my = y * m.H / full.Height, ai = my * m.W + mx;
                            if (ai < a.Length) px[y * bd.Stride + x * 4 + 3] = a[ai];
                        }
                        Marshal.Copy(px, 0, bd.Scan0, px.Length); full.UnlockBits(bd);
                    }
                }
                catch { }
            }
            if (maxSide > 0 && Math.Max(full.Width, full.Height) > maxSide)
            {
                double s = maxSide / (double)Math.Max(full.Width, full.Height);
                var small = new Bitmap(full, Math.Max(1, (int)(full.Width * s)), Math.Max(1, (int)(full.Height * s))); full.Dispose(); return small;
            }
            return full;
        }
    }
}
