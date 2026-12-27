using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Makra
{
    /// <summary>Zmensena predloha kousku obrazovky. Uklada se do makra jako PNG v base64.</summary>
    public sealed class ImagePattern
    {
        /// <summary>Delsi strana predlohy. Staci na poznani malych posunu a makro zustane male.</summary>
        public const int MaxSide = 160;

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
        public static ImagePattern FromPixels(int[] px, int w, int h)
        {
            double k = Math.Min(1, MaxSide / (double)Math.Max(w, h));
            int pw = Math.Max(1, (int)Math.Round(w * k)), ph = Math.Max(1, (int)Math.Round(h * k));
            var f = Shrink(px, w, h, pw, ph);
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
            var f = Shrink(px, w, h, Width, Height);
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

        /// <summary>Zmenseni prumerem plochy, 3 slozky za sebou.</summary>
        private static float[] Shrink(int[] px, int w, int h, int tw, int th)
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
                    ShrinkLine(px, y * w, w, tw, line);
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
