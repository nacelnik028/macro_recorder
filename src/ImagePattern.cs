using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Makra
{
    /// <summary>Kde na obrazovce predloha je: o kolik bodu vedle (kladne = vpravo a dole) a jak moc tam sedi.</summary>
    public sealed class ImageShift
    {
        public int X, Y;
        /// <summary>Shoda v procentech.</summary>
        public double Match;
    }

    /// <summary>Zmensena predloha kousku obrazovky. Uklada se do makra jako PNG v base64.</summary>
    public sealed class ImagePattern
    {
        /// <summary>Delsi strana predlohy. Staci na poznani malych posunu a makro zustane male.</summary>
        public const int MaxSide = 160;
        /// <summary>Delsi strana predlohy pro srovnani polohy. Posun se podle ni urci asi na 2 body obrazovky.</summary>
        public const int MaxSideAlign = 320;

        private readonly byte[] _rgb;

        public int Width { get; private set; }
        public int Height { get; private set; }

        private ImagePattern(int w, int h, byte[] rgb)
        {
            Width = w;
            Height = h;
            _rgb = rgb;
        }

        /// <param name="px">Body 0xRRGGBB po radcich.</param>
        public static ImagePattern FromPixels(int[] px, int w, int h) { return FromPixels(px, w, h, MaxSide); }

        public static ImagePattern FromPixels(int[] px, int w, int h, int maxSide)
        {
            double k = Math.Min(1, maxSide / (double)Math.Max(w, h));
            int pw = Math.Max(1, (int)Math.Round(w * k)), ph = Math.Max(1, (int)Math.Round(h * k));
            var f = Shrink(px, w, w, h, pw, ph);
            var rgb = new byte[f.Length];
            for (int i = 0; i < f.Length; i++) rgb[i] = (byte)Math.Round(f[i]);
            return new ImagePattern(pw, ph, rgb);
        }

        /// <summary>null = text neni obrazek.</summary>
        public static ImagePattern TryParse(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            try
            {
                using (var ms = new MemoryStream(Convert.FromBase64String(base64)))
                using (var b = new Bitmap(ms))
                {
                    if (b.Width > 4000 || b.Height > 4000) return null;
                    var px = PixelsOf(b);
                    var rgb = new byte[px.Length * 3];
                    for (int i = 0; i < px.Length; i++)
                    {
                        rgb[i * 3] = (byte)(px[i] >> 16);
                        rgb[i * 3 + 1] = (byte)(px[i] >> 8);
                        rgb[i * 3 + 2] = (byte)px[i];
                    }
                    return new ImagePattern(b.Width, b.Height, rgb);
                }
            }
            catch (FormatException) { return null; }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
        }

        internal static int[] PixelsOf(Bitmap b)
        {
            var px = new int[b.Width * b.Height];
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(d.Scan0, px, 0, px.Length); }
            finally { b.UnlockBits(d); }
            return px;
        }

        public Bitmap ToBitmap()
        {
            var b = new Bitmap(Width, Height, PixelFormat.Format24bppRgb);
            for (int i = 0; i < Width * Height; i++)
                b.SetPixel(i % Width, i / Width, Color.FromArgb(_rgb[i * 3], _rgb[i * 3 + 1], _rgb[i * 3 + 2]));
            return b;
        }

        public override string ToString()
        {
            using (var b = ToBitmap())
            using (var ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        /// <summary>
        /// Shoda v procentech. Vetsi svetlost nebo kontrast nevadi, rozhoduje tvar.
        /// Jednobarevna plocha nema co porovnat, vrati 0.
        /// </summary>
        public double Similarity(int[] px, int w, int h)
        {
            var f = Shrink(px, w, w, h, Width, Height);
            double fg = 0, ff = 0, gg = 0;
            int n = Width * Height;
            for (int c = 0; c < 3; c++)
            {
                double mf = 0, mg = 0;
                for (int i = c; i < f.Length; i += 3) { mf += f[i]; mg += _rgb[i]; }
                mf /= n;
                mg /= n;
                for (int i = c; i < f.Length; i += 3)
                {
                    double x = f[i] - mf, y = _rgb[i] - mg;
                    fg += x * y;
                    ff += x * x;
                    gg += y * y;
                }
            }
            if (ff < n || gg < n) return 0;
            return Math.Max(0, 100 * fg / Math.Sqrt(ff * gg));
        }

        /// <summary>
        /// Najde predlohu ve vetsim kusu obrazovky. Nejdriv hrube ve zmensenem obrazku, pak presne kolem nejlepsich mist.
        /// </summary>
        /// <param name="px">Body kusu obrazovky, w × h.</param>
        /// <param name="areaW">Velikost, kterou ma predloha na obrazovce.</param>
        /// <param name="baseX">Kde v kusu obrazovky by predloha byla bez posunu.</param>
        /// <returns>null = kus obrazovky je mensi nez predloha.</returns>
        public ImageShift Find(int[] px, int w, int h, int areaW, int areaH, int baseX, int baseY)
        {
            if (areaW < 1 || areaH < 1 || w < areaW || h < areaH) return null;
            double kx = Width / (double)areaW, ky = Height / (double)areaH;
            int sw = Math.Max(Width, (int)(w * kx + 1e-6)), sh = Math.Max(Height, (int)(h * ky + 1e-6));
            var fine = new Layer(Shrink(px, w, Math.Min(w, (int)Math.Round(sw / kx)), Math.Min(h, (int)Math.Round(sh / ky)), sw, sh), sw, sh);
            var mine = new float[_rgb.Length];
            for (int i = 0; i < mine.Length; i++) mine[i] = _rgb[i];
            var pattern = new Layer(mine, Width, Height);

            int f = Math.Max(1, Math.Min(4, Math.Min(Width, Height) / 12));
            Layer smallScreen = fine.Reduce(f), smallPattern = pattern.Reduce(f).Centered();
            pattern = pattern.Centered();
            int cols = smallScreen.W - smallPattern.W + 1, rows = smallScreen.H - smallPattern.H + 1;
            var scores = new double[cols * rows];
            Parallel.For(0, rows, y => { for (int x = 0; x < cols; x++) scores[y * cols + x] = smallPattern.ScoreAt(smallScreen, x, y); });

            var best = new ImageShift { Match = -1 };
            double bestX = 0, bestY = 0;
            for (int n = 0; n < 3; n++)
            {
                int at = 0;
                for (int i = 1; i < scores.Length; i++) if (scores[i] > scores[at]) at = i;
                int cx = at % cols, cy = at / cols;
                double x, y, match = Refine(pattern, fine, cx * f, cy * f, f + 1, out x, out y);
                if (match > best.Match) { best.Match = match; bestX = x; bestY = y; }
                for (int y1 = Math.Max(0, cy - 2); y1 <= Math.Min(rows - 1, cy + 2); y1++)
                    for (int x1 = Math.Max(0, cx - 2); x1 <= Math.Min(cols - 1, cx + 2); x1++) scores[y1 * cols + x1] = -2;
            }
            best.X = (int)Math.Round(bestX / kx - baseX);
            best.Y = (int)Math.Round(bestY / ky - baseY);
            best.Match = Math.Max(0, 100 * best.Match);
            return best;
        }

        /// <summary>Nejlepsi misto v okoli, vcetne casti bodu predlohy (vrchol paraboly mezi sousedy).</summary>
        private static double Refine(Layer pattern, Layer screen, int cx, int cy, int r, out double bestX, out double bestY)
        {
            int x0 = Math.Max(0, cx - r), y0 = Math.Max(0, cy - r);
            int cols = Math.Min(screen.W - pattern.W, cx + r) - x0 + 1, rows = Math.Min(screen.H - pattern.H, cy + r) - y0 + 1;
            bestX = cx;
            bestY = cy;
            if (cols < 1 || rows < 1) return -1;
            var s = new double[cols * rows];
            Parallel.For(0, s.Length, i => { s[i] = pattern.ScoreAt(screen, x0 + i % cols, y0 + i / cols); });
            int at = 0;
            for (int i = 1; i < s.Length; i++) if (s[i] > s[at]) at = i;
            int bx = at % cols, by = at / cols;
            bestX = x0 + bx + (bx > 0 && bx < cols - 1 ? Peak(s[at - 1], s[at], s[at + 1]) : 0);
            bestY = y0 + by + (by > 0 && by < rows - 1 ? Peak(s[at - cols], s[at], s[at + cols]) : 0);
            return s[at];
        }

        private static double Peak(double before, double top, double after)
        {
            double bend = before - 2 * top + after;
            return bend < -1e-9 ? Math.Max(-0.5, Math.Min(0.5, 0.5 * (before - after) / bend)) : 0;
        }

        /// <summary>Obrazek v pameti, 3 slozky za sebou.</summary>
        private sealed class Layer
        {
            public readonly int W, H;
            private readonly float[] _v;
            /// <summary>Soucet ctvercu, jen u predlohy bez prumeru.</summary>
            private double _power;

            public Layer(float[] v, int w, int h)
            {
                _v = v;
                W = w;
                H = h;
            }

            public Layer Reduce(int f)
            {
                if (f == 1) return this;
                int w = W / f, h = H / f;
                var r = new float[w * h * 3];
                for (int y = 0; y < h * f; y++)
                    for (int x = 0; x < w * f; x++)
                        for (int c = 0; c < 3; c++) r[((y / f) * w + x / f) * 3 + c] += _v[(y * W + x) * 3 + c] / (f * f);
                return new Layer(r, w, h);
            }

            /// <summary>Odecte prumer kazde slozky, porovnani pak nezavisi na svetlosti.</summary>
            public Layer Centered()
            {
                var r = (float[])_v.Clone();
                var result = new Layer(r, W, H);
                for (int c = 0; c < 3; c++)
                {
                    double m = 0;
                    for (int i = c; i < r.Length; i += 3) m += r[i];
                    m /= W * H;
                    for (int i = c; i < r.Length; i += 3) { r[i] -= (float)m; result._power += (double)r[i] * r[i]; }
                }
                return result;
            }

            /// <summary>Shoda -1 az 1 predlohy (Centered) s mistem na obrazovce.</summary>
            public double ScoreAt(Layer screen, int ox, int oy)
            {
                double fg = 0, ff = 0, s0 = 0, s1 = 0, s2 = 0;
                for (int y = 0; y < H; y++)
                {
                    int p = y * W * 3, q = ((oy + y) * screen.W + ox) * 3, end = p + W * 3;
                    float a = 0, b = 0, m0 = 0, m1 = 0, m2 = 0; // po radcich, at se nescita male k velkemu
                    for (; p < end; p += 3, q += 3)
                    {
                        float u = screen._v[q], v = screen._v[q + 1], z = screen._v[q + 2];
                        a += u * _v[p] + v * _v[p + 1] + z * _v[p + 2];
                        b += u * u + v * v + z * z;
                        m0 += u;
                        m1 += v;
                        m2 += z;
                    }
                    fg += a;
                    ff += b;
                    s0 += m0;
                    s1 += m1;
                    s2 += m2;
                }
                int n = W * H;
                ff -= (s0 * s0 + s1 * s1 + s2 * s2) / n;
                return ff < n || _power < n ? 0 : fg / Math.Sqrt(ff * _power);
            }
        }

        /// <summary>Zmenseni prumerem plochy, 3 slozky za sebou.</summary>
        /// <param name="stride">Kolik bodu ma radek v px, zmensuje se z nej jen prvnich w.</param>
        private static float[] Shrink(int[] px, int stride, int w, int h, int tw, int th)
        {
            var result = new float[tw * th * 3];
            var line = new float[tw * 3];
            for (int ty = 0; ty < th; ty++)
            {
                double y0 = (double)ty * h / th, y1 = (double)(ty + 1) * h / th;
                int last = Math.Min(h, (int)Math.Ceiling(y1 - 1e-9));
                for (int y = (int)y0; y < last; y++)
                {
                    float wy = (float)((Math.Min(y1, y + 1) - Math.Max(y0, y)) / (y1 - y0));
                    Array.Clear(line, 0, line.Length);
                    ShrinkLine(px, y * stride, w, tw, line);
                    int o = ty * tw * 3;
                    for (int i = 0; i < line.Length; i++) result[o + i] += line[i] * wy;
                }
            }
            return result;
        }

        private static void ShrinkLine(int[] px, int offset, int w, int tw, float[] line)
        {
            for (int tx = 0; tx < tw; tx++)
            {
                double x0 = (double)tx * w / tw, x1 = (double)(tx + 1) * w / tw;
                int last = Math.Min(w, (int)Math.Ceiling(x1 - 1e-9));
                for (int x = (int)x0; x < last; x++)
                {
                    float k = (float)((Math.Min(x1, x + 1) - Math.Max(x0, x)) / (x1 - x0));
                    int p = px[offset + x];
                    line[tx * 3] += ((p >> 16) & 0xFF) * k;
                    line[tx * 3 + 1] += ((p >> 8) & 0xFF) * k;
                    line[tx * 3 + 2] += (p & 0xFF) * k;
                }
            }
        }
    }
}
