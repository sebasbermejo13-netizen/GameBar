// Dibujo de las tarjetas (solo GDI+). Todo se pre-renderiza una vez y se reutiliza.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace BarraJuegos
{
    public class GameItem
    {
        public string Name;
        public string Path;
        public Bitmap Art;
        public bool IsCover;
        public bool IsPlaceholder;
        public bool Glass;      // tarjeta de logo (fondo oscuro propio)
        public Bitmap Face;     // contenido de la tarjeta (a tamaño "encima")
        public Bitmap NameBmp;  // nombre ya dibujado
        public Bitmap Normal;   // fotograma normal
        public Bitmap Hover;    // fotograma con el ratón encima
        public Bitmap PeekA, PeekB; // versiones desvanecidas para asomar por los lados (se crean al necesitarlas)
        public bool PeekHoriz;
    }

    public static class Painter
    {
        public static float S = 1f;
        // Ajustables desde el menú
        public static float Card = 150;
        public static Color Accent = Color.FromArgb(255, 222, 140, 170);

        public static int Names = 0; // 0 = nunca, 1 = al pasar el mouse, 2 = siempre

        public const float Margin = 20, HoverScale = 1.06f;
        public static float NameFontPx { get { return Math.Max(13.5f, 15.5f * K); } }
        public static int NameHPx { get { return Names == 0 ? 0 : (int)Math.Ceiling(D(NameFontPx * 2.3f + 14)); } }
        public static float K { get { return Card / 150f; } }
        public static float Gap { get { return 17 * K; } }
        public static float Win { get { return Card + 46 * K; } }
        public static float Radius { get { return 22 * K; } }

        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static float D(float v) { return v * S; }
        public static int WinPx { get { return WinW; } }
        public static bool Tall;   // tarjetas rectangulares (verticales)
        public static float CardH { get { return Tall ? Card * 4f / 3f : Card; } }
        public static int WinW { get { return (int)Math.Ceiling(D(Card + 46 * K)); } }
        public static int WinH { get { return (int)Math.Ceiling(D(CardH + 46 * K)); } }   // zona de la tarjeta (sin el nombre)

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            rad = Math.Max(0.5f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
            float d = rad * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static RectangleF Grow(RectangleF r, float by) { return new RectangleF(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by); }

        static Graphics Prep(Bitmap b)
        {
            var g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        static void SoftShape(Graphics g, int W, RectangleF r, float rad, float dy, Color c, bool ring)
        {
            SoftShape(g, new Size(W, W), r, rad, dy, c, ring);
        }

        static void SoftShape(Graphics g, Size canvas, RectangleF r, float rad, float dy, Color c, bool ring)
        {
            const int f = 5;
            int sw = Math.Max(4, canvas.Width / f), sh = Math.Max(4, canvas.Height / f);
            using (var small = new Bitmap(sw, sh, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(small))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    var sr = new RectangleF(r.X / f, (r.Y + dy) / f, r.Width / f, r.Height / f);
                    using (var path = Round(sr, rad / f))
                    {
                        if (ring)
                            using (var pen = new Pen(c, D(9) / f)) sg.DrawPath(pen, path);
                        else
                            using (var b = new SolidBrush(c)) sg.FillPath(b, path);
                    }
                }
                var old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, sw * f, sh * f), 0, 0, sw, sh, GraphicsUnit.Pixel);
                g.InterpolationMode = old;
            }
        }

        // ======== Tarjetas de la barra (estilo consola) ========
        // Se preparan una vez: cara (contenido), sombra y brillo comunes, nombre.
        // Cada fotograma solo compone esas piezas a la escala del momento.

        static Bitmap shadowBmp, glowBmp;
        static string partsKey;

        public static void ResetCache()
        {
            if (shadowBmp != null) { shadowBmp.Dispose(); shadowBmp = null; }
            if (glowBmp != null) { glowBmp.Dispose(); glowBmp = null; }
            partsKey = null;
        }

        static void EnsureShared()
        {
            string key = Card + "|" + S + "|" + Accent.ToArgb() + "|" + Tall;
            if (key == partsKey && shadowBmp != null) return;
            ResetCache();
            partsKey = key;
            int W = WinW, Hc = WinH;
            var canvas = new Size(W, Hc);
            float cw = D(Card), ch = D(CardH);
            var r = new RectangleF((W - cw) / 2f, (Hc - ch) / 2f, cw, ch);
            shadowBmp = new Bitmap(W, Hc, PixelFormat.Format32bppArgb);
            using (var g = Prep(shadowBmp))
                SoftShape(g, canvas, r, D(Radius), D(5), Color.FromArgb(95, 0, 0, 0), false);
            var hr = new RectangleF((W - cw * HoverScale) / 2f, (Hc - ch * HoverScale) / 2f, cw * HoverScale, ch * HoverScale);
            glowBmp = new Bitmap(W, Hc, PixelFormat.Format32bppArgb);
            using (var g = Prep(glowBmp))
                SoftShape(g, canvas, Grow(hr, D(5)), D(Radius) * HoverScale + D(5), 0, Color.FromArgb(70, Accent), false);
        }

        public static Color Dominant(Bitmap art)
        {
            if (art == null) return Color.FromArgb(255, 70, 70, 90);
            using (var small = new Bitmap(16, 16, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(art, 0, 0, 16, 16);
                }
                double r = 0, gg = 0, b = 0, w = 0;
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        var c = small.GetPixel(x, y);
                        if (c.A < 40) continue;
                        float sat = c.GetSaturation(), bri = c.GetBrightness();
                        double wt = (0.08 + sat * sat) * (bri > 0.08 && bri < 0.95 ? 1 : 0.15) * c.A / 255.0;
                        r += c.R * wt; gg += c.G * wt; b += c.B * wt; w += wt;
                    }
                if (w < 0.5) return Color.FromArgb(255, 70, 70, 90);
                var res = Color.FromArgb(255, (int)(r / w), (int)(gg / w), (int)(b / w));
                return res.GetSaturation() < 0.12f ? Color.FromArgb(255, 72, 72, 92) : res;
            }
        }

        static Color A(Color c, float a) { return Color.FromArgb((int)Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        // Prepara las piezas de una tarjeta (usa it.Art; después se puede liberar)
        public static void Prepare(GameItem it)
        {
            EnsureShared();
            int fs = (int)Math.Ceiling(D(Card) * HoverScale);
            int fh = (int)Math.Ceiling(D(CardH) * HoverScale);
            var face = new Bitmap(fs, fh, PixelFormat.Format32bppArgb);
            using (var g = Prep(face))
            {
                var r = new RectangleF(0, 0, fs, fh);
                float rad = D(Radius) * HoverScale;
                using (var path = Round(r, rad))
                {
                    g.SetClip(path);
                    if (it.IsPlaceholder)
                    {
                        using (var b = new SolidBrush(Color.FromArgb(150, 18, 18, 24))) g.FillRectangle(b, r);
                        g.ResetClip();
                        using (var pen = new Pen(Color.FromArgb(170, 255, 255, 255), D(2)) { DashStyle = DashStyle.Dash })
                            g.DrawPath(pen, Round(Grow(r, -D(7)), rad - D(7)));
                        using (var pen = new Pen(Color.FromArgb(225, 255, 255, 255), D(5)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            float c = fs / 2f, cyy = fh / 2f, a = fs * 0.15f;
                            g.DrawLine(pen, c - a, cyy, c + a, cyy);
                            g.DrawLine(pen, c, cyy - a, c, cyy + a);
                        }
                    }
                    else
                    {
                        if (it.IsCover && it.Art != null)
                        {
                            float ar = (float)it.Art.Width / it.Art.Height;
                            float dw = fs, dh = fs / ar;
                            if (dh < fh) { dh = fh; dw = dh * ar; }
                            g.DrawImage(it.Art, (fs - dw) / 2, (fh - dh) / 2, dw, dh);
                        }
                        else if (it.Art != null)
                        {
                            float cov;
                            Rectangle bb = OpaqueBounds(it.Art, out cov);
                            float ar = (float)bb.Width / bb.Height;
                            bool tile = cov > 0.85f && ar > 0.8f && ar < 1.25f;
                            if (tile && !Tall)
                            {
                                // icono que ya es un cuadro: ocupa todo
                                float dw = fs + 2, dh = dw / ar;
                                if (dh < fs + 2) { dh = fs + 2; dw = dh * ar; }
                                g.DrawImage(it.Art, new RectangleF((fs - dw) / 2, (fh - dh) / 2, dw, dh), bb, GraphicsUnit.Pixel);
                            }
                            else if (tile)
                            {
                                // rectangular: fondo con el color del juego e icono centrado (como una app)
                                Color tint = Dominant(it.Art);
                                bool neutral = tint.GetSaturation() < 0.15f;
                                Color top = neutral ? Color.FromArgb(255, 58, 58, 68) : Mix(tint, Color.Black, 0.30f);
                                Color bot = neutral ? Color.FromArgb(255, 22, 22, 28) : Mix(tint, Color.Black, 0.72f);
                                using (var b = new LinearGradientBrush(new RectangleF(0, -1, fs, fh + 2), top, bot, 90f))
                                    g.FillRectangle(b, r);
                                float isz = fs * 0.70f;
                                var ir = new RectangleF((fs - isz) / 2, (fh - isz) / 2, isz, isz);
                                SoftShape(g, face.Size, ir, isz * 0.22f, D(6), Color.FromArgb(130, 0, 0, 0), false);
                                using (var ip = Round(ir, isz * 0.22f))
                                {
                                    GraphicsState s2 = g.Save();
                                    g.SetClip(ip, CombineMode.Intersect);
                                    g.DrawImage(it.Art, ir, bb, GraphicsUnit.Pixel);
                                    g.Restore(s2);
                                    using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1)) g.DrawPath(pen, ip);
                                }
                                using (var b = new LinearGradientBrush(new RectangleF(0, -1, fs, fh * 0.5f + 2), Color.FromArgb(18, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                                    g.FillRectangle(b, 0, 0, fs, fh * 0.5f);
                            }
                            else
                            {
                                // logo suelto: cristal teñido con su color, logo centrado con sombra
                                Color tint = Dominant(it.Art);
                                bool neutral = tint.GetSaturation() < 0.15f;
                                Color top = neutral ? Color.FromArgb(255, 52, 52, 62) : Mix(tint, Color.Black, 0.50f);
                                Color bot = neutral ? Color.FromArgb(255, 24, 24, 30) : Mix(tint, Color.Black, 0.78f);
                                using (var b = new LinearGradientBrush(new RectangleF(0, -1, fs, fh + 2), A(top, 245), A(bot, 245), 90f))
                                    g.FillRectangle(b, r);
                                it.Glass = true;
                                float box = fs * 0.62f;
                                float dw = box, dh = box / ar;
                                if (dh > box) { dh = box; dw = dh * ar; }
                                var dst = new RectangleF((fs - dw) / 2, (fh - dh) / 2, dw, dh);
                                LogoShadow(g, face.Size, it.Art, bb, dst, D(5));
                                g.DrawImage(it.Art, dst, bb, GraphicsUnit.Pixel);
                            }
                        }
                        else
                        {
                            using (var b = new SolidBrush(Color.FromArgb(200, 40, 40, 52))) g.FillRectangle(b, r);
                            using (var f = Fonts.Title(fs * 0.42f))
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(it.Name.Length > 0 ? it.Name.Substring(0, 1).ToUpper() : "?", f, Brushes.White, r, sf);
                        }
                        if (it.Glass)
                        {
                            // brillo suave solo en las tarjetas de logo
                            using (var b = new LinearGradientBrush(new RectangleF(0, -1, fs, fh * 0.5f + 2), Color.FromArgb(18, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                                g.FillRectangle(b, 0, 0, fs, fh * 0.5f);
                            g.ResetClip();
                            using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), Math.Max(1f, D(1f))))
                                g.DrawPath(pen, Round(Grow(r, -D(0.5f)), rad - D(0.5f)));
                        }
                        g.ResetClip();
                    }
                }
            }
            it.Face = face;

            if (Names > 0 && !it.IsPlaceholder)
            {
                int W = WinW;
                var nb = new Bitmap(W, NameHPx, PixelFormat.Format32bppArgb);
                using (var g = Prep(nb))
                    DrawName(g, it.Name, W / 2f, D(2), D(Card) + D(Gap) - D(4), nb.Width, nb.Height);
                it.NameBmp = nb;
            }
        }

        static void LogoShadow(Graphics g, Size canvas, Bitmap art, Rectangle src, RectangleF dst, float dy)
        {
            const int f = 5;
            using (var small = new Bitmap(canvas.Width / f + 2, canvas.Height / f + 2, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(small))
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix(new[]
                    {
                        new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 }, new float[] { 0, 0, 0, 0, 0 },
                        new float[] { 0, 0, 0, 0.6f, 0 }, new float[] { 0, 0, 0, 0, 1 }
                    }));
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    var d = new Rectangle((int)(dst.X / f), (int)((dst.Y + dy) / f), (int)(dst.Width / f), (int)(dst.Height / f));
                    sg.DrawImage(art, d, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
                var old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(small, new Rectangle(0, 0, small.Width * f, small.Height * f));
                g.InterpolationMode = old;
            }
        }

        static float EaseOutCubic(float t) { t = Math.Max(0, Math.Min(1, t)); return 1 - (1 - t) * (1 - t) * (1 - t); }

        // Compone la tarjeta con el ratón encima en una proporción t (0 = normal, 1 = encima)
        public static Bitmap RenderFrame(GameItem it, float t, Bitmap reuse)
        {
            EnsureShared();
            int W = WinW, Hc = WinH, H = Hc + NameHPx;
            Bitmap bmp = reuse != null && reuse.Width == W && reuse.Height == H ? reuse : new Bitmap(W, H, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float e = EaseOutCubic(t);
                float sc = 1 + (HoverScale - 1) * e;
                float cw = D(Card) * sc, chh = D(CardH) * sc, c = W / 2f, cyc = Hc / 2f;
                var r = new RectangleF(c - cw / 2, cyc - chh / 2, cw, chh);
                float rad = D(Radius) * sc;

                // sombra (escalada con la tarjeta)
                float ss = sc;
                g.DrawImage(shadowBmp, new RectangleF(c - W * ss / 2, cyc - Hc * ss / 2 + D(3) * e, W * ss, Hc * ss));
                // halo de color
                if (e > 0.01f && !it.IsPlaceholder)
                {
                    float gs = sc / HoverScale;
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = e });
                        var gr = new RectangleF(c - W * gs / 2, cyc - Hc * gs / 2, W * gs, Hc * gs);
                        g.DrawImage(glowBmp, Rectangle.Round(gr), 0, 0, W, Hc, GraphicsUnit.Pixel, ia);
                    }
                }
                // contenido
                g.DrawImage(it.Face, r);

                // borde fino separado de la tarjeta (como en PS5 / Switch 2)
                if (e > 0.01f && !it.IsPlaceholder)
                {
                    float gapR = D(3.5f) * Math.Max(0.8f, K), wR = D(2.6f) * Math.Max(0.8f, K);
                    using (var path = Round(Grow(r, gapR + wR / 2), rad + gapR + wR / 2))
                    using (var pen = new Pen(A(Accent, 255 * e), wR))
                        g.DrawPath(pen, path);
                }
                else if (e > 0.01f)
                {
                    using (var path = Round(Grow(r, D(3)), rad + D(3)))
                    using (var pen = new Pen(A(Color.White, 220 * e), D(2.5f)))
                        g.DrawPath(pen, path);
                }

                // nombre + rayita debajo (como en las consolas)
                if (it.NameBmp != null)
                {
                    float na = Names == 2 ? 0.80f + 0.20f * e : e;
                    float ny = (Hc + D(CardH) * HoverScale) / 2f + D(14);   // separación del nombre
                    if (na > 0.01f)
                        using (var ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(new ColorMatrix { Matrix33 = na });
                            g.DrawImage(it.NameBmp, new Rectangle(0, (int)ny, it.NameBmp.Width, it.NameBmp.Height), 0, 0, it.NameBmp.Width, it.NameBmp.Height, GraphicsUnit.Pixel, ia);
                        }
                    if (e > 0.01f)
                    {
                        float bw = D(22) * K * (0.4f + 0.6f * e), bh = Math.Max(2f, D(3.5f) * K);
                        var bar = new RectangleF(c - bw / 2, ny + D(2) + D(NameFontPx) * 1.5f + D(6), bw, bh);
                        using (var path = Round(bar, bh / 2))
                        using (var b = new SolidBrush(A(Color.White, 255 * e)))
                            g.FillPath(b, path);
                    }
                }
            }
            return bmp;
        }

        // Nombre con sombra suave para que se lea sobre cualquier fondo
        static void DrawName(Graphics g, string name, float cx, float y, float maxW, int bw, int bh)
        {
            float px = D(NameFontPx);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var rect = new RectangleF(cx - maxW / 2, y, maxW, px * 1.6f);
                const int f = 3;
                using (var small = new Bitmap(bw / f + 1, bh / f + 1, PixelFormat.Format32bppArgb))
                {
                    using (var sg = Graphics.FromImage(small))
                    using (var font = Fonts.Name(px / f))
                    using (var b = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
                    {
                        sg.TextRenderingHint = TextRenderingHint.AntiAlias;
                        sg.DrawString(name, font, b, new RectangleF(rect.X / f, (rect.Y + D(1.5f)) / f, rect.Width / f, rect.Height / f), sf);
                    }
                    var old = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(small, new Rectangle(0, 0, small.Width * f, small.Height * f));
                    g.InterpolationMode = old;
                }
                using (var font = Fonts.Name(px))
                using (var b = new SolidBrush(Color.White))
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.DrawString(name, font, b, rect, sf);
                }
            }
        }

        public static Rectangle OpaqueBounds(Bitmap b, out float coverage)
        {
            coverage = 1f;
            int w = b.Width, h = b.Height;
            var full = new Rectangle(0, 0, w, h);
            try
            {
                var data = b.LockBits(full, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] px = new byte[data.Stride * h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                int stride = data.Stride;
                b.UnlockBits(data);
                int minX = w, minY = h, maxX = -1, maxY = -1, count = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[y * stride + x * 4 + 3] > 24)
                        {
                            count++;
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                if (maxX < minX || maxY < minY) return full;
                var bb = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                coverage = (float)count / (bb.Width * bb.Height);
                return bb;
            }
            catch { return full; }
        }

        public static Bitmap MakeWash(Bitmap art)
        {
            if (art == null) return null;
            var tiny = new Bitmap(5, 5, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(tiny))
            {
                g.Clear(Color.FromArgb(255, 40, 40, 50));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(art, new Rectangle(-1, -1, 7, 7));
            }
            return tiny;
        }

        // Flecha minimalista (sin círculo) con sombra suave. dir: 0=izquierda 1=derecha 2=arriba 3=abajo
        public static Bitmap RenderArrow(int dir, bool hot)
        {
            int W = (int)Math.Ceiling(D(52));
            var bmp = new Bitmap(W, W, PixelFormat.Format32bppArgb);
            float c = W / 2f, a = D(hot ? 10 : 9), lw = D(hot ? 3.6f : 3f);
            float nudge = hot ? D(2) : 0;
            float dx = dir == 0 ? -nudge : dir == 1 ? nudge : 0, dy = dir == 2 ? -nudge : dir == 3 ? nudge : 0;
            PointF[] pts;
            switch (dir)
            {
                case 0: pts = new[] { new PointF(c + a / 2, c - a), new PointF(c - a / 2, c), new PointF(c + a / 2, c + a) }; break;
                case 1: pts = new[] { new PointF(c - a / 2, c - a), new PointF(c + a / 2, c), new PointF(c - a / 2, c + a) }; break;
                case 2: pts = new[] { new PointF(c - a, c + a / 2), new PointF(c, c - a / 2), new PointF(c + a, c + a / 2) }; break;
                default: pts = new[] { new PointF(c - a, c - a / 2), new PointF(c, c + a / 2), new PointF(c + a, c - a / 2) }; break;
            }
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(pts[i].X + dx, pts[i].Y + dy);
            using (var g = Prep(bmp))
            {
                // sombra difuminada para que se vea sobre cualquier fondo
                const int f = 3;
                using (var small = new Bitmap(W / f + 1, W / f + 1, PixelFormat.Format32bppArgb))
                {
                    using (var sg = Graphics.FromImage(small))
                    using (var pen = new Pen(Color.FromArgb(200, 0, 0, 0), (lw + D(4)) / f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        sg.SmoothingMode = SmoothingMode.AntiAlias;
                        var sp = new PointF[pts.Length];
                        for (int i = 0; i < pts.Length; i++) sp[i] = new PointF(pts[i].X / f, (pts[i].Y + D(1)) / f);
                        sg.DrawLines(pen, sp);
                    }
                    g.DrawImage(small, new Rectangle(0, 0, small.Width * f, small.Height * f));
                }
                using (var pen = new Pen(Color.FromArgb(hot ? 255 : 230, 255, 255, 255), lw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, pts);
            }
            return bmp;
        }

        // Versión de la tarjeta que se desvanece hacia un lado (para "asomar" el juego siguiente)
        // side: 0 = se desvanece hacia la izquierda/arriba, 1 = hacia la derecha/abajo
        public static Bitmap Faded(Bitmap src, bool horizontal, int side)
        {
            var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(src, 0, 0);
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = data.Stride, w = bmp.Width, h = bmp.Height;
            var px = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            int len = horizontal ? w : h;
            var factor = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / (len - 1);          // 0 en el borde exterior, 1 en el interior
                if (side == 1) t = 1 - t;
                t = Math.Max(0, Math.Min(1, (t - 0.05f) / 0.95f));
                factor[i] = 0.70f * t * t;
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int idx = y * stride + x * 4 + 3;
                    px[idx] = (byte)(px[idx] * factor[horizontal ? x : y]);
                }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
            return bmp;
        }

        // Sombra suave solo en el borde donde sale la barra (0=arriba 1=abajo 2=izquierda 3=derecha)
        public static Bitmap RenderStrip(int w, int h, int side)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            PointF a, b;
            switch (side)
            {
                case 1: a = new PointF(0, h + 1); b = new PointF(0, -1); break;
                case 2: a = new PointF(-1, 0); b = new PointF(w + 1, 0); break;
                case 3: a = new PointF(w + 1, 0); b = new PointF(-1, 0); break;
                default: a = new PointF(0, -1); b = new PointF(0, h + 1); break;
            }
            using (var g = Graphics.FromImage(bmp))
            using (var br = new LinearGradientBrush(a, b, Color.FromArgb(105, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)))
            {
                var blend = new Blend();
                blend.Positions = new[] { 0f, 0.4f, 0.75f, 1f };
                blend.Factors = new[] { 0f, 0.35f, 0.8f, 1f };
                br.Blend = blend;
                g.FillRectangle(br, 0, 0, w, h);
            }
            return bmp;
        }
    }
}
