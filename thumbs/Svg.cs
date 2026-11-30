using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AdlanysThumbs
{
    // A small SVG painter: shapes, paths, groups, transforms, colors, gradients, CSS classes and simple text.
    // Enough for logos, icons and illustrations exported from Illustrator, Figma, Inkscape…
    class Svg
    {
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        Graphics g;
        float vbW = 100, vbH = 100;
        Dictionary<string, XmlElement> ids = new Dictionary<string, XmlElement>();
        Dictionary<string, Dictionary<string, string>> css = new Dictionary<string, Dictionary<string, string>>();
        int depth;

        static readonly HashSet<string> Inherited = new HashSet<string> {
            "fill", "stroke", "stroke-width", "fill-opacity", "stroke-opacity", "fill-rule", "visibility", "color",
            "font-size", "font-family", "font-weight", "font-style", "text-anchor", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit" };
        static readonly HashSet<string> Known = new HashSet<string> {
            "fill", "stroke", "stroke-width", "fill-opacity", "stroke-opacity", "fill-rule", "visibility", "color", "opacity", "display",
            "font-size", "font-family", "font-weight", "font-style", "text-anchor", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit" };

        public static Bitmap Render(byte[] data, int size)
        {
            var doc = new XmlDocument();
            doc.XmlResolver = null;
            var set = new XmlReaderSettings();
            set.DtdProcessing = DtdProcessing.Ignore;
            set.XmlResolver = null;
            using (var ms = new MemoryStream(data))
            using (var xr = XmlReader.Create(ms, set)) doc.Load(xr);
            var root = doc.DocumentElement;
            if (root == null || root.LocalName != "svg") return null;
            return new Svg().Draw(root, size);
        }

        Bitmap Draw(XmlElement root, int size)
        {
            float vx = 0, vy = 0;
            float w = Len(root.GetAttribute("width"), 0, 0), h = Len(root.GetAttribute("height"), 0, 0);
            var vb = Nums(root.GetAttribute("viewBox"));
            if (vb.Count == 4 && vb[2] > 0 && vb[3] > 0) { vx = vb[0]; vy = vb[1]; vbW = vb[2]; vbH = vb[3]; }
            else
            {
                vbW = w > 0 ? w : (h > 0 ? h : 100); vbH = h > 0 ? h : (w > 0 ? w : 100);
            }
            Collect(root);

            float k = size / Math.Max(vbW, vbH);
            int ow = Math.Max(1, (int)Math.Round(vbW * k)), oh = Math.Max(1, (int)Math.Round(vbH * k));
            var bmp = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
            using (g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.ScaleTransform(k, k);
                g.TranslateTransform(-vx, -vy);
                var st = new Dictionary<string, string>();
                st["fill"] = "black";
                Children(root, st, 1f);
            }
            g = null;
            return bmp;
        }

        // ------------------------------------------------------------------ ids and <style> classes
        void Collect(XmlElement e)
        {
            string id = e.GetAttribute("id");
            if (id.Length > 0 && !ids.ContainsKey(id)) ids[id] = e;
            if (e.LocalName == "style") ParseCss(e.InnerText);
            foreach (XmlNode n in e.ChildNodes) { var c = n as XmlElement; if (c != null) Collect(c); }
        }

        void ParseCss(string text)
        {
            text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(text, @"([^{}]+)\{([^}]*)\}"))
            {
                var decl = Decls(m.Groups[2].Value);
                foreach (var selRaw in m.Groups[1].Value.Split(','))
                {
                    string sel = selRaw.Trim();
                    if (sel.Length == 0) continue;
                    Dictionary<string, string> d;
                    if (!css.TryGetValue(sel, out d)) { d = new Dictionary<string, string>(); css[sel] = d; }
                    foreach (var kv in decl) d[kv.Key] = kv.Value;
                }
            }
        }

        static Dictionary<string, string> Decls(string s)
        {
            var d = new Dictionary<string, string>();
            foreach (var part in s.Split(';'))
            {
                int i = part.IndexOf(':'); if (i <= 0) continue;
                string k = part.Substring(0, i).Trim().ToLowerInvariant(), v = part.Substring(i + 1).Trim();
                v = v.Replace("!important", "").Trim();
                if (k.Length > 0 && v.Length > 0) d[k] = v;
            }
            return d;
        }

        // the style of one element: inherited + attributes + CSS (tag, .class, #id) + style=""
        Dictionary<string, string> StyleOf(XmlElement e, Dictionary<string, string> parent)
        {
            var st = new Dictionary<string, string>();
            foreach (var kv in parent) if (Inherited.Contains(kv.Key)) st[kv.Key] = kv.Value;
            foreach (XmlAttribute a in e.Attributes) { string n = a.LocalName.ToLowerInvariant(); if (Known.Contains(n)) st[n] = a.Value.Trim(); }
            Dictionary<string, string> d;
            if (css.TryGetValue(e.LocalName, out d)) foreach (var kv in d) st[kv.Key] = kv.Value;
            foreach (var cls in e.GetAttribute("class").Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (css.TryGetValue("." + cls, out d)) foreach (var kv in d) st[kv.Key] = kv.Value;
                if (css.TryGetValue(e.LocalName + "." + cls, out d)) foreach (var kv in d) st[kv.Key] = kv.Value;
            }
            string id = e.GetAttribute("id");
            if (id.Length > 0 && css.TryGetValue("#" + id, out d)) foreach (var kv in d) st[kv.Key] = kv.Value;
            string style = e.GetAttribute("style");
            if (style.Length > 0) foreach (var kv in Decls(style)) st[kv.Key] = kv.Value;
            // "inherit" means: keep the parent's value
            var keys = new List<string>(st.Keys);
            foreach (var k in keys) if (st[k] == "inherit") { string pv; if (parent.TryGetValue(k, out pv)) st[k] = pv; else st.Remove(k); }
            return st;
        }

        static string Get(Dictionary<string, string> st, string k, string def) { string v; return st.TryGetValue(k, out v) ? v : def; }

        // ------------------------------------------------------------------ walking the tree
        void Children(XmlElement e, Dictionary<string, string> st, float opacity)
        {
            foreach (XmlNode n in e.ChildNodes) { var c = n as XmlElement; if (c != null) Element(c, st, opacity); }
        }

        void Element(XmlElement e, Dictionary<string, string> parent, float opacity)
        {
            if (depth > 60) return;
            string tag = e.LocalName;
            switch (tag)
            {
                case "defs": case "symbol": case "clipPath": case "mask": case "linearGradient": case "radialGradient":
                case "title": case "desc": case "metadata": case "style": case "pattern": case "filter": case "marker":
                case "script": case "foreignObject": case "font": case "font-face":
                    return;
            }
            var st = StyleOf(e, parent);
            if (Get(st, "display", "") == "none") return;
            float op = opacity * Clamp01(Num(Get(st, "opacity", "1"), 1));
            if (op <= 0.003f) return;

            var saved = g.Save();
            depth++;
            try
            {
                var tr = e.GetAttribute("transform");
                if (tr.Length > 0) { var m = Transform(tr); if (m != null) { g.MultiplyTransform(m); m.Dispose(); } }

                switch (tag)
                {
                    case "g": case "a": case "switch":
                        Children(e, st, op); break;
                    case "svg":
                        {
                            float x = Len(e.GetAttribute("x"), 0, vbW), y = Len(e.GetAttribute("y"), 0, vbH);
                            float w = Len(e.GetAttribute("width"), 0, vbW), h = Len(e.GetAttribute("height"), 0, vbH);
                            g.TranslateTransform(x, y);
                            var vb = Nums(e.GetAttribute("viewBox"));
                            if (vb.Count == 4 && vb[2] > 0 && vb[3] > 0 && w > 0 && h > 0)
                            {
                                float k = Math.Min(w / vb[2], h / vb[3]);
                                g.TranslateTransform((w - vb[2] * k) / 2, (h - vb[3] * k) / 2);
                                g.ScaleTransform(k, k); g.TranslateTransform(-vb[0], -vb[1]);
                            }
                            Children(e, st, op); break;
                        }
                    case "use":
                        {
                            string href = e.GetAttribute("href");
                            if (href.Length == 0) href = e.GetAttribute("href", "http://www.w3.org/1999/xlink");
                            XmlElement target;
                            if (href.StartsWith("#") && ids.TryGetValue(href.Substring(1), out target) && target != e)
                            {
                                g.TranslateTransform(Len(e.GetAttribute("x"), 0, vbW), Len(e.GetAttribute("y"), 0, vbH));
                                if (target.LocalName == "symbol")
                                {
                                    var vb = Nums(target.GetAttribute("viewBox"));
                                    float w = Len(e.GetAttribute("width"), 0, vbW), h = Len(e.GetAttribute("height"), 0, vbH);
                                    if (vb.Count == 4 && vb[2] > 0 && vb[3] > 0 && w > 0 && h > 0)
                                    {
                                        float k = Math.Min(w / vb[2], h / vb[3]);
                                        g.ScaleTransform(k, k); g.TranslateTransform(-vb[0], -vb[1]);
                                    }
                                    Children(target, StyleOf(target, st), op);
                                }
                                else Element(target, st, op);
                            }
                            break;
                        }
                    case "text":
                        Text(e, st, op); break;
                    default:
                        {
                            var path = Shape(e);
                            if (path != null) using (path) Paint(path, st, op);
                            break;
                        }
                }
            }
            catch { }
            finally { depth--; g.Restore(saved); }
        }

        // ------------------------------------------------------------------ shapes
        GraphicsPath Shape(XmlElement e)
        {
            var p = new GraphicsPath(FillMode.Winding);
            switch (e.LocalName)
            {
                case "path":
                    PathData.Build(p, e.GetAttribute("d"));
                    break;
                case "rect":
                    {
                        float x = Len(e.GetAttribute("x"), 0, vbW), y = Len(e.GetAttribute("y"), 0, vbH);
                        float w = Len(e.GetAttribute("width"), 0, vbW), h = Len(e.GetAttribute("height"), 0, vbH);
                        if (w <= 0 || h <= 0) { p.Dispose(); return null; }
                        string rxs = e.GetAttribute("rx"), rys = e.GetAttribute("ry");
                        float rx = Len(rxs, -1, vbW), ry = Len(rys, -1, vbH);
                        if (rx < 0 && ry < 0) { rx = ry = 0; } else if (rx < 0) rx = ry; else if (ry < 0) ry = rx;
                        rx = Math.Min(rx, w / 2); ry = Math.Min(ry, h / 2);
                        if (rx <= 0 || ry <= 0) p.AddRectangle(new RectangleF(x, y, w, h));
                        else
                        {
                            p.AddArc(x, y, rx * 2, ry * 2, 180, 90);
                            p.AddArc(x + w - rx * 2, y, rx * 2, ry * 2, 270, 90);
                            p.AddArc(x + w - rx * 2, y + h - ry * 2, rx * 2, ry * 2, 0, 90);
                            p.AddArc(x, y + h - ry * 2, rx * 2, ry * 2, 90, 90);
                            p.CloseFigure();
                        }
                        break;
                    }
                case "circle":
                    {
                        float cx = Len(e.GetAttribute("cx"), 0, vbW), cy = Len(e.GetAttribute("cy"), 0, vbH), r = Len(e.GetAttribute("r"), 0, vbW);
                        if (r <= 0) { p.Dispose(); return null; }
                        p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                        break;
                    }
                case "ellipse":
                    {
                        float cx = Len(e.GetAttribute("cx"), 0, vbW), cy = Len(e.GetAttribute("cy"), 0, vbH);
                        float rx = Len(e.GetAttribute("rx"), 0, vbW), ry = Len(e.GetAttribute("ry"), 0, vbH);
                        if (rx <= 0 || ry <= 0) { p.Dispose(); return null; }
                        p.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                        break;
                    }
                case "line":
                    p.AddLine(Len(e.GetAttribute("x1"), 0, vbW), Len(e.GetAttribute("y1"), 0, vbH), Len(e.GetAttribute("x2"), 0, vbW), Len(e.GetAttribute("y2"), 0, vbH));
                    break;
                case "polyline":
                case "polygon":
                    {
                        var n = Nums(e.GetAttribute("points"));
                        if (n.Count < 4) { p.Dispose(); return null; }
                        var pts = new PointF[n.Count / 2];
                        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(n[i * 2], n[i * 2 + 1]);
                        p.AddLines(pts);
                        if (e.LocalName == "polygon") p.CloseFigure();
                        break;
                    }
                default:
                    p.Dispose(); return null;
            }
            return p;
        }

        void Paint(GraphicsPath path, Dictionary<string, string> st, float op)
        {
            if (Get(st, "visibility", "visible") == "hidden") return;
            path.FillMode = Get(st, "fill-rule", "nonzero") == "evenodd" ? FillMode.Alternate : FillMode.Winding;
            RectangleF bounds = path.GetBounds();

            string fill = Get(st, "fill", "black");
            float fo = op * Clamp01(Num(Get(st, "fill-opacity", "1"), 1));
            if (fill != "none" && fo > 0) FillWith(path, fill, fo, st, bounds);

            string stroke = Get(st, "stroke", "none");
            float so = op * Clamp01(Num(Get(st, "stroke-opacity", "1"), 1));
            float sw = Len(Get(st, "stroke-width", "1"), 1, vbW);
            if (stroke != "none" && so > 0 && sw > 0)
            {
                Brush b = BrushFor(stroke, so, st, bounds);
                if (b == null) return;
                using (b)
                using (var pen = new Pen(b, sw))
                {
                    string cap = Get(st, "stroke-linecap", "butt");
                    var lc = cap == "round" ? LineCap.Round : cap == "square" ? LineCap.Square : LineCap.Flat;
                    pen.StartCap = lc; pen.EndCap = lc;
                    string join = Get(st, "stroke-linejoin", "miter");
                    pen.LineJoin = join == "round" ? LineJoin.Round : join == "bevel" ? LineJoin.Bevel : LineJoin.MiterClipped;
                    pen.MiterLimit = Math.Max(1, Num(Get(st, "stroke-miterlimit", "4"), 4));
                    g.DrawPath(pen, path);
                }
            }
        }

        void FillWith(GraphicsPath path, string paint, float alpha, Dictionary<string, string> st, RectangleF bounds)
        {
            XmlElement grad = GradientFor(paint);
            if (grad != null && grad.LocalName == "radialGradient")
            {
                RadialFill(path, grad, alpha, bounds);
                return;
            }
            Brush b = BrushFor(paint, alpha, st, bounds);
            if (b != null) using (b) g.FillPath(b, path);
        }

        XmlElement GradientFor(string paint)
        {
            var m = Regex.Match(paint, @"url\(\s*['""]?#([^)'""]+)['""]?\s*\)");
            if (!m.Success) return null;
            XmlElement e;
            return ids.TryGetValue(m.Groups[1].Value, out e) ? e : null;
        }

        Brush BrushFor(string paint, float alpha, Dictionary<string, string> st, RectangleF bounds)
        {
            if (paint.StartsWith("url("))
            {
                XmlElement grad = GradientFor(paint);
                if (grad != null && grad.LocalName == "linearGradient") return LinearBrush(grad, alpha, bounds);
                if (grad != null && grad.LocalName == "radialGradient")
                {
                    var stops = Stops(grad);
                    if (stops.Count > 0) return new SolidBrush(WithAlpha(stops[stops.Count - 1].Value, alpha));
                }
                // fallback color after url(#x) or nothing
                int sp = paint.IndexOf(')');
                string rest = sp >= 0 ? paint.Substring(sp + 1).Trim() : "";
                if (rest.Length == 0) return null;
                paint = rest;
            }
            Color? c = ParseColor(paint, st);
            if (c == null) return null;
            return new SolidBrush(WithAlpha(c.Value, alpha));
        }

        // gradient attributes may come from the gradient it points to (href)
        string GradAttr(XmlElement grad, string name)
        {
            var e = grad;
            for (int i = 0; i < 10 && e != null; i++)
            {
                if (e.HasAttribute(name)) return e.GetAttribute(name);
                e = GradHref(e);
            }
            return "";
        }
        XmlElement GradHref(XmlElement e)
        {
            string href = e.GetAttribute("href");
            if (href.Length == 0) href = e.GetAttribute("href", "http://www.w3.org/1999/xlink");
            XmlElement t;
            if (href.StartsWith("#") && ids.TryGetValue(href.Substring(1), out t) && t != e) return t;
            return null;
        }

        List<KeyValuePair<float, Color>> Stops(XmlElement grad)
        {
            var e = grad;
            var list = new List<KeyValuePair<float, Color>>();
            for (int i = 0; i < 10 && e != null; i++)
            {
                foreach (XmlNode n in e.ChildNodes)
                {
                    var s = n as XmlElement;
                    if (s == null || s.LocalName != "stop") continue;
                    var sst = StyleOf(s, new Dictionary<string, string>());
                    string off = s.GetAttribute("offset").Trim();
                    float o = off.EndsWith("%") ? Num(off.TrimEnd('%'), 0) / 100f : Num(off, 0);
                    string sc = s.GetAttribute("stop-color"), so = s.GetAttribute("stop-opacity");
                    var sd = Decls(s.GetAttribute("style"));
                    string v;
                    if (sd.TryGetValue("stop-color", out v)) sc = v;
                    if (sd.TryGetValue("stop-opacity", out v)) so = v;
                    foreach (var cls in s.GetAttribute("class").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        Dictionary<string, string> d;
                        if (css.TryGetValue("." + cls, out d)) { if (d.TryGetValue("stop-color", out v)) sc = v; if (d.TryGetValue("stop-opacity", out v)) so = v; }
                    }
                    Color? c = ParseColor(sc.Length == 0 ? "black" : sc, sst);
                    float a = so.Length == 0 ? 1 : Clamp01(Num(so, 1));
                    Color col = c ?? Color.Black;
                    col = Color.FromArgb((int)Math.Round(col.A * a), col.R, col.G, col.B);
                    o = Clamp01(o);
                    if (list.Count > 0 && o < list[list.Count - 1].Key) o = list[list.Count - 1].Key;
                    list.Add(new KeyValuePair<float, Color>(o, col));
                }
                if (list.Count > 0) break;
                e = GradHref(e);
            }
            return list;
        }

        Matrix GradMatrix(XmlElement grad, RectangleF bounds, out bool bbox)
        {
            bbox = GradAttr(grad, "gradientUnits") != "userSpaceOnUse";
            var m = new Matrix();
            string gt = GradAttr(grad, "gradientTransform");
            if (gt.Length > 0) { var t = Transform(gt); if (t != null) { m.Multiply(t, MatrixOrder.Append); t.Dispose(); } }
            if (bbox)
            {
                var bm = new Matrix(Math.Max(bounds.Width, 0.0001f), 0, 0, Math.Max(bounds.Height, 0.0001f), bounds.X, bounds.Y);
                m.Multiply(bm, MatrixOrder.Append); bm.Dispose();
            }
            return m;
        }

        float GradLen(XmlElement grad, string name, float def, bool bbox, float ref0)
        {
            string v = GradAttr(grad, name).Trim();
            if (v.Length == 0) return def;
            if (v.EndsWith("%")) { float p = Num(v.TrimEnd('%'), 0) / 100f; return bbox ? p : p * ref0; }
            return Len(v, def, ref0);
        }

        Brush LinearBrush(XmlElement grad, float alpha, RectangleF bounds)
        {
            var stops = Stops(grad);
            if (stops.Count == 0) return null;
            if (stops.Count == 1) return new SolidBrush(WithAlpha(stops[0].Value, alpha));
            bool bbox;
            using (var m = GradMatrix(grad, bounds, out bbox))
            {
                var pts = new[] {
                    new PointF(GradLen(grad, "x1", 0, bbox, vbW), GradLen(grad, "y1", 0, bbox, vbH)),
                    new PointF(GradLen(grad, "x2", bbox ? 1 : vbW, bbox, vbW), GradLen(grad, "y2", 0, bbox, vbH)) };
                m.TransformPoints(pts);
                PointF p1 = pts[0], p2 = pts[1];
                float dx = p2.X - p1.X, dy = p2.Y - p1.Y, l2 = dx * dx + dy * dy;
                if (l2 < 1e-8f) return new SolidBrush(WithAlpha(stops[stops.Count - 1].Value, alpha));
                // stretch the line so the end colors cover the whole shape (SVG "pad")
                float tmin = 0, tmax = 1;
                var corners = new[] { new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Top), new PointF(bounds.Left, bounds.Bottom), new PointF(bounds.Right, bounds.Bottom) };
                foreach (var c in corners) { float t = ((c.X - p1.X) * dx + (c.Y - p1.Y) * dy) / l2; tmin = Math.Min(tmin, t); tmax = Math.Max(tmax, t); }
                tmin -= 0.01f; tmax += 0.01f;
                var a = new PointF(p1.X + dx * tmin, p1.Y + dy * tmin);
                var b = new PointF(p1.X + dx * tmax, p1.Y + dy * tmax);
                var br = new LinearGradientBrush(a, b, Color.Black, Color.White);
                br.WrapMode = WrapMode.TileFlipX;
                var cols = new List<Color>(); var pos = new List<float>();
                cols.Add(WithAlpha(stops[0].Value, alpha)); pos.Add(0);
                foreach (var s in stops)
                {
                    float t = (s.Key - tmin) / (tmax - tmin);
                    t = Math.Max(pos[pos.Count - 1], Math.Min(1, t));
                    cols.Add(WithAlpha(s.Value, alpha)); pos.Add(t);
                }
                cols.Add(WithAlpha(stops[stops.Count - 1].Value, alpha)); pos.Add(1);
                var blend = new ColorBlend(cols.Count);
                blend.Colors = cols.ToArray(); blend.Positions = pos.ToArray();
                br.InterpolationColors = blend;
                return br;
            }
        }

        void RadialFill(GraphicsPath path, XmlElement grad, float alpha, RectangleF bounds)
        {
            var stops = Stops(grad);
            if (stops.Count == 0) return;
            Color outer = WithAlpha(stops[stops.Count - 1].Value, alpha);
            if (stops.Count == 1) { using (var one = new SolidBrush(outer)) g.FillPath(one, path); return; }
            bool bbox;
            using (var m = GradMatrix(grad, bounds, out bbox))
            {
                float cx = GradLen(grad, "cx", bbox ? 0.5f : vbW / 2, bbox, vbW), cy = GradLen(grad, "cy", bbox ? 0.5f : vbH / 2, bbox, vbH);
                float r = GradLen(grad, "r", bbox ? 0.5f : vbW / 2, bbox, (float)Math.Sqrt((vbW * vbW + vbH * vbH) / 2));
                if (r <= 0) { using (var one = new SolidBrush(outer)) g.FillPath(one, path); return; }
                using (var under = new SolidBrush(outer)) g.FillPath(under, path);
                using (var ell = new GraphicsPath())
                {
                    ell.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                    ell.Transform(m);
                    using (var pb = new PathGradientBrush(ell))
                    {
                        var cpt = new[] { new PointF(cx, cy) }; m.TransformPoints(cpt);
                        pb.CenterPoint = cpt[0];
                        // PathGradientBrush goes from the edge (0) to the center (1): reverse the stops
                        var cols = new List<Color>(); var pos = new List<float>();
                        for (int i = stops.Count - 1; i >= 0; i--)
                        {
                            float t = 1 - stops[i].Key;
                            if (pos.Count > 0) t = Math.Max(pos[pos.Count - 1], t);
                            cols.Add(WithAlpha(stops[i].Value, alpha)); pos.Add(t);
                        }
                        if (pos[0] > 0) { cols.Insert(0, cols[0]); pos.Insert(0, 0); }
                        if (pos[pos.Count - 1] < 1) { cols.Add(cols[cols.Count - 1]); pos.Add(1); }
                        var blend = new ColorBlend(cols.Count);
                        blend.Colors = cols.ToArray(); blend.Positions = pos.ToArray();
                        pb.InterpolationColors = blend;
                        var state = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        g.FillPath(pb, ell);
                        g.Restore(state);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ text (simple)
        void Text(XmlElement e, Dictionary<string, string> st, float op)
        {
            float x = 0, y = 0;
            var xs = Nums(e.GetAttribute("x")); var ys = Nums(e.GetAttribute("y"));
            if (xs.Count > 0) x = xs[0]; if (ys.Count > 0) y = ys[0];
            Runs(e, st, op, ref x, ref y);
        }

        void Runs(XmlElement e, Dictionary<string, string> st, float op, ref float x, ref float y)
        {
            foreach (XmlNode n in e.ChildNodes)
            {
                if (n is XmlText || n is XmlCDataSection || n is XmlWhitespace || n is XmlSignificantWhitespace)
                {
                    string t = Regex.Replace(n.Value ?? "", @"\s+", " ");
                    if (t.Trim().Length == 0) continue;
                    x += DrawRun(t, st, op, x, y);
                }
                else
                {
                    var c = n as XmlElement;
                    if (c == null || c.LocalName != "tspan") continue;
                    var cst = StyleOf(c, st);
                    var xs = Nums(c.GetAttribute("x")); var ys = Nums(c.GetAttribute("y"));
                    if (xs.Count > 0) x = xs[0]; if (ys.Count > 0) y = ys[0];
                    var dx = Nums(c.GetAttribute("dx")); var dy = Nums(c.GetAttribute("dy"));
                    if (dx.Count > 0) x += dx[0]; if (dy.Count > 0) y += dy[0];
                    Runs(c, cst, op, ref x, ref y);
                }
            }
        }

        float DrawRun(string text, Dictionary<string, string> st, float op, float x, float y)
        {
            float size = Len(Get(st, "font-size", "16"), 16, vbH);
            if (size <= 0) return 0;
            string fam = Get(st, "font-family", "Arial").Split(',')[0].Trim().Trim('\'', '"');
            string weight = Get(st, "font-weight", "normal");
            var fs = FontStyle.Regular;
            int wv; if (weight == "bold" || weight == "bolder" || (int.TryParse(weight, out wv) && wv >= 600)) fs |= FontStyle.Bold;
            if (Get(st, "font-style", "normal") == "italic") fs |= FontStyle.Italic;
            FontFamily ff;
            try { ff = new FontFamily(fam); } catch { ff = new FontFamily("Arial"); }
            using (ff)
            using (var p = new GraphicsPath())
            {
                if (!ff.IsStyleAvailable(fs)) fs = FontStyle.Regular;
                float asc = size * ff.GetCellAscent(fs) / ff.GetEmHeight(fs);
                p.AddString(text, ff, (int)fs, size, new PointF(0, 0), StringFormat.GenericTypographic);
                var b = p.GetBounds();
                float adv = b.Width > 0 ? b.Right : 0;
                string anchor = Get(st, "text-anchor", "start");
                float sx = x; if (anchor == "middle") sx -= adv / 2; else if (anchor == "end") sx -= adv;
                using (var m = new Matrix()) { m.Translate(sx, y - asc); p.Transform(m); }
                Paint(p, st, op);
                return adv + size * 0.25f * (text.EndsWith(" ") ? 1 : 0);
            }
        }

        // ------------------------------------------------------------------ values
        static float Clamp01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static Color WithAlpha(Color c, float a) { return Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(c.A * a))), c.R, c.G, c.B); }

        static readonly Regex NumRx = new Regex(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

        static float Num(string s, float def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            var m = NumRx.Match(s);
            float v;
            return m.Success && float.TryParse(m.Value, NumberStyles.Float, IC, out v) ? v : def;
        }

        static List<float> Nums(string s)
        {
            var l = new List<float>();
            if (string.IsNullOrEmpty(s)) return l;
            foreach (Match m in NumRx.Matches(s)) { float v; if (float.TryParse(m.Value, NumberStyles.Float, IC, out v)) l.Add(v); }
            return l;
        }

        // a length: 12, 12px, 9pt, 50%, 2em…
        static float Len(string s, float def, float ref0)
        {
            if (string.IsNullOrEmpty(s)) return def;
            s = s.Trim();
            float v = Num(s, float.NaN);
            if (float.IsNaN(v)) return def;
            if (s.EndsWith("%")) return v / 100f * ref0;
            if (s.EndsWith("pt")) return v * 4f / 3f;
            if (s.EndsWith("pc")) return v * 16f;
            if (s.EndsWith("mm")) return v * 96f / 25.4f;
            if (s.EndsWith("cm")) return v * 96f / 2.54f;
            if (s.EndsWith("in")) return v * 96f;
            if (s.EndsWith("em")) return v * 16f;
            return v;
        }

        static Color? ParseColor(string s, Dictionary<string, string> st)
        {
            s = s.Trim();
            if (s.Length == 0 || s == "none" || s == "transparent") return null;
            if (s == "currentColor" || s == "currentcolor")
            {
                string c = Get(st, "color", "black");
                if (c == "currentColor" || c == "currentcolor") c = "black";
                return ParseColor(c, st);
            }
            try
            {
                if (s.StartsWith("#"))
                {
                    string h = s.Substring(1);
                    if (h.Length == 3 || h.Length == 4)
                    {
                        int r = Convert.ToInt32(new string(h[0], 2), 16), gg = Convert.ToInt32(new string(h[1], 2), 16), b = Convert.ToInt32(new string(h[2], 2), 16);
                        int a = h.Length == 4 ? Convert.ToInt32(new string(h[3], 2), 16) : 255;
                        return Color.FromArgb(a, r, gg, b);
                    }
                    if (h.Length == 6 || h.Length == 8)
                    {
                        int r = Convert.ToInt32(h.Substring(0, 2), 16), gg = Convert.ToInt32(h.Substring(2, 2), 16), b = Convert.ToInt32(h.Substring(4, 2), 16);
                        int a = h.Length == 8 ? Convert.ToInt32(h.Substring(6, 2), 16) : 255;
                        return Color.FromArgb(a, r, gg, b);
                    }
                    return null;
                }
                if (s.StartsWith("rgb"))
                {
                    var parts = s.Substring(s.IndexOf('(') + 1).TrimEnd(')').Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
                    var v = new float[4] { 0, 0, 0, 1 };
                    for (int i = 0; i < Math.Min(4, parts.Length); i++)
                    {
                        string p = parts[i].Trim();
                        float n = Num(p, 0);
                        if (p.EndsWith("%")) n = i < 3 ? n * 2.55f : n / 100f;
                        v[i] = n;
                    }
                    Func<float, int> c255 = delegate (float f) { return Math.Max(0, Math.Min(255, (int)Math.Round(f))); };
                    return Color.FromArgb(c255(v[3] * 255), c255(v[0]), c255(v[1]), c255(v[2]));
                }
                if (s.StartsWith("hsl")) return null;
                var named = Color.FromName(s);
                if (named.IsKnownColor) return Color.FromArgb(named.A, named.R, named.G, named.B);
            }
            catch { }
            return null;
        }

        // transform="translate(..) scale(..) rotate(..) matrix(..) skewX(..) skewY(..)"
        static Matrix Transform(string s)
        {
            var m = new Matrix();
            foreach (Match t in Regex.Matches(s, @"(matrix|translate|scale|rotate|skewX|skewY)\s*\(([^)]*)\)"))
            {
                var n = Nums(t.Groups[2].Value);
                var one = new Matrix();
                switch (t.Groups[1].Value)
                {
                    case "matrix": if (n.Count >= 6) { one.Dispose(); one = new Matrix(n[0], n[1], n[2], n[3], n[4], n[5]); } break;
                    case "translate": if (n.Count >= 1) one.Translate(n[0], n.Count > 1 ? n[1] : 0); break;
                    case "scale": if (n.Count >= 1) one.Scale(n[0], n.Count > 1 ? n[1] : n[0]); break;
                    case "rotate":
                        if (n.Count >= 3) one.RotateAt(n[0], new PointF(n[1], n[2]));
                        else if (n.Count >= 1) one.Rotate(n[0]);
                        break;
                    case "skewX": if (n.Count >= 1) one.Shear((float)Math.Tan(n[0] * Math.PI / 180), 0); break;
                    case "skewY": if (n.Count >= 1) one.Shear(0, (float)Math.Tan(n[0] * Math.PI / 180)); break;
                }
                m.Multiply(one, MatrixOrder.Prepend);
                one.Dispose();
            }
            return m;
        }
    }

    // ------------------------------------------------------------------ the "d" of a <path>
    class PathData
    {
        string s; int i;
        PathData(string d) { s = d ?? ""; }

        void Sep() { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',')) i++; }
        bool HasNum()
        {
            Sep();
            if (i >= s.Length) return false;
            char c = s[i];
            return char.IsDigit(c) || c == '.' || c == '-' || c == '+';
        }
        float Num()
        {
            Sep();
            int st = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            bool dot = false;
            while (i < s.Length && (char.IsDigit(s[i]) || (s[i] == '.' && !dot))) { if (s[i] == '.') dot = true; i++; }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E') && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '-' || s[i + 1] == '+'))
            {
                i++; if (s[i] == '-' || s[i] == '+') i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            float v;
            if (i == st || !float.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException();
            return v;
        }
        bool Flag()
        {
            Sep();
            if (i >= s.Length) throw new FormatException();
            char c = s[i++];
            if (c == '0') return false; if (c == '1') return true;
            throw new FormatException();
        }

        public static void Build(GraphicsPath p, string d)
        {
            var pd = new PathData(d);
            try { pd.Run(p); } catch { }
        }

        void Run(GraphicsPath p)
        {
            PointF cur = new PointF(0, 0), start = cur, lastC = cur;
            char prev = ' ';
            char cmd = ' ';
            bool open = false;
            while (true)
            {
                Sep();
                if (i >= s.Length) break;
                char c = s[i];
                if (char.IsLetter(c) && c != 'e' && c != 'E') { cmd = c; i++; }
                else if (cmd == ' ') break;
                bool rel = char.IsLower(cmd);
                char C = char.ToUpperInvariant(cmd);
                switch (C)
                {
                    case 'M':
                        {
                            float x = Num(), y = Num();
                            cur = rel ? new PointF(cur.X + x, cur.Y + y) : new PointF(x, y);
                            p.StartFigure(); start = cur; open = true;
                            cmd = rel ? 'l' : 'L';   // more numbers after M are lines
                            lastC = cur; prev = 'M';
                            continue;
                        }
                    case 'Z':
                        p.CloseFigure(); cur = start; lastC = cur; prev = 'Z'; open = false;
                        cmd = ' ';
                        continue;
                    case 'L':
                        {
                            float x = Num(), y = Num();
                            var n = rel ? new PointF(cur.X + x, cur.Y + y) : new PointF(x, y);
                            Line(p, ref open, cur, n); cur = n; break;
                        }
                    case 'H':
                        {
                            float x = Num(); var n = new PointF(rel ? cur.X + x : x, cur.Y);
                            Line(p, ref open, cur, n); cur = n; break;
                        }
                    case 'V':
                        {
                            float y = Num(); var n = new PointF(cur.X, rel ? cur.Y + y : y);
                            Line(p, ref open, cur, n); cur = n; break;
                        }
                    case 'C':
                        {
                            var c1 = Pt(rel, cur); var c2 = Pt(rel, cur); var n = Pt(rel, cur);
                            Bez(p, ref open, cur, c1, c2, n); lastC = c2; cur = n; prev = 'C';
                            if (!HasNum()) cmd = ' ';
                            continue;
                        }
                    case 'S':
                        {
                            var c1 = (prev == 'C') ? new PointF(2 * cur.X - lastC.X, 2 * cur.Y - lastC.Y) : cur;
                            var c2 = Pt(rel, cur); var n = Pt(rel, cur);
                            Bez(p, ref open, cur, c1, c2, n); lastC = c2; cur = n; prev = 'C';
                            if (!HasNum()) cmd = ' ';
                            continue;
                        }
                    case 'Q':
                        {
                            var q = Pt(rel, cur); var n = Pt(rel, cur);
                            Quad(p, ref open, cur, q, n); lastC = q; cur = n; prev = 'Q';
                            if (!HasNum()) cmd = ' ';
                            continue;
                        }
                    case 'T':
                        {
                            var q = (prev == 'Q') ? new PointF(2 * cur.X - lastC.X, 2 * cur.Y - lastC.Y) : cur;
                            var n = Pt(rel, cur);
                            Quad(p, ref open, cur, q, n); lastC = q; cur = n; prev = 'Q';
                            if (!HasNum()) cmd = ' ';
                            continue;
                        }
                    case 'A':
                        {
                            float rx = Num(), ry = Num(), rot = Num(); bool large = Flag(), sweep = Flag();
                            var n = Pt(rel, cur);
                            Arc(p, ref open, cur, rx, ry, rot, large, sweep, n); cur = n; break;
                        }
                    default:
                        return;
                }
                prev = C; lastC = cur;
                if (!HasNum()) cmd = ' ';
            }
        }

        PointF Pt(bool rel, PointF cur) { float x = Num(), y = Num(); return rel ? new PointF(cur.X + x, cur.Y + y) : new PointF(x, y); }

        static void Line(GraphicsPath p, ref bool open, PointF a, PointF b) { p.AddLine(a, b); open = true; }
        static void Bez(GraphicsPath p, ref bool open, PointF a, PointF c1, PointF c2, PointF b) { p.AddBezier(a, c1, c2, b); open = true; }
        static void Quad(GraphicsPath p, ref bool open, PointF a, PointF q, PointF b)
        {
            var c1 = new PointF(a.X + 2f / 3f * (q.X - a.X), a.Y + 2f / 3f * (q.Y - a.Y));
            var c2 = new PointF(b.X + 2f / 3f * (q.X - b.X), b.Y + 2f / 3f * (q.Y - b.Y));
            Bez(p, ref open, a, c1, c2, b);
        }

        // elliptical arc -> curves (SVG spec, appendix F.6)
        static void Arc(GraphicsPath p, ref bool open, PointF a, float rx, float ry, float angle, bool large, bool sweep, PointF b)
        {
            if (a == b) return;
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            if (rx < 1e-6 || ry < 1e-6) { Line(p, ref open, a, b); return; }
            double phi = angle * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
            double dx2 = (a.X - b.X) / 2.0, dy2 = (a.Y - b.Y) / 2.0;
            double x1 = cos * dx2 + sin * dy2, y1 = -sin * dx2 + cos * dy2;
            double lam = (x1 * x1) / (rx * rx) + (y1 * y1) / (ry * ry);
            double Rx = rx, Ry = ry;
            if (lam > 1) { double sq = Math.Sqrt(lam); Rx *= sq; Ry *= sq; }
            double num = Rx * Rx * Ry * Ry - Rx * Rx * y1 * y1 - Ry * Ry * x1 * x1;
            double den = Rx * Rx * y1 * y1 + Ry * Ry * x1 * x1;
            double co = den == 0 ? 0 : Math.Sqrt(Math.Max(0, num / den));
            if (large == sweep) co = -co;
            double cxp = co * Rx * y1 / Ry, cyp = -co * Ry * x1 / Rx;
            double cx = cos * cxp - sin * cyp + (a.X + b.X) / 2.0, cy = sin * cxp + cos * cyp + (a.Y + b.Y) / 2.0;
            double t1 = Ang(1, 0, (x1 - cxp) / Rx, (y1 - cyp) / Ry);
            double dt = Ang((x1 - cxp) / Rx, (y1 - cyp) / Ry, (-x1 - cxp) / Rx, (-y1 - cyp) / Ry);
            if (!sweep && dt > 0) dt -= 2 * Math.PI; else if (sweep && dt < 0) dt += 2 * Math.PI;
            int segs = Math.Max(1, (int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 2)));
            double step = dt / segs;
            double k = 4.0 / 3.0 * Math.Tan(step / 4);
            PointF from = a;
            for (int s = 0; s < segs; s++)
            {
                double ta = t1 + s * step, tb = ta + step;
                double ca = Math.Cos(ta), sa = Math.Sin(ta), cb = Math.Cos(tb), sb = Math.Sin(tb);
                double e1x = ca - k * sa, e1y = sa + k * ca, e2x = cb + k * sb, e2y = sb - k * cb;
                PointF c1 = Map(cx, cy, Rx, Ry, cos, sin, e1x, e1y), c2 = Map(cx, cy, Rx, Ry, cos, sin, e2x, e2y);
                PointF to = s == segs - 1 ? b : Map(cx, cy, Rx, Ry, cos, sin, cb, sb);
                Bez(p, ref open, from, c1, c2, to);
                from = to;
            }
        }
        static PointF Map(double cx, double cy, double rx, double ry, double cos, double sin, double x, double y)
        {
            double X = rx * x, Y = ry * y;
            return new PointF((float)(cos * X - sin * Y + cx), (float)(sin * X + cos * Y + cy));
        }
        static double Ang(double ux, double uy, double vx, double vy)
        {
            return Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        }
    }
}
