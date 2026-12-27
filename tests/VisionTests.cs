using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace Makra.Testy
{
    public static class NumberReaderTests
    {
        /// <summary>Vyrezy ze hry: penize "$1,150", "$64", "$557", pocet vezi "3 / 40", uroven veze 1 a 2.</summary>
        private static readonly Dictionary<int, string> FromGame = new Dictionary<int, string>
        {
            { 1150, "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" },
            { 64, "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" },
            { 557, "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" },
            { 3, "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" },
            { 1, "iVBORw0KGgoAAAANSUhEUgAAADwAAAAkCAIAAABaG87TAAAE/klEQVR42s1YXW8bRRQ9596xnaaUpBVforwAQoh/0N/CS38ife4PACreW0RVQUlpkWhaNWmaxLtzDw+zXo+x18RNUhhZ0Xqynjlz5s65Zy6vXfmMpLuTlASAJNB/lpps/ijN+xmr+6vO0shVw27S0soJLq+dGzAApIgwswJ9eQGFlZqbBXLn/RIIaC1ckpB4fppSRJCYzdcPx+rvCgDDA6p6QUsvF9xxXtBASB3HEVEGNiNppC2RR9JWs971EACh/nl5hVaNUMf6RqBrhjT/KmgwBLn4q9IjzCNkiOmh0TbjPhVGSSsxV+ZWSAyIxgUsPYurVELr1WPN0ZSwkaQkIQuSDGAoK0Ld6g3oomQmiH3/itB+lxqU2pg6jBEA2txEzpIAClZQJU9XfNstRWQFKQO8gCRsFtlRI9cCa2fZ+thUPRrAlEOhpj0B2ll0OuBl93KeWnfqfUhE3iXTLlCKCOVogGZx9QIS5REomYzmVOojhKh1ekFKBCjijPlvU+VOMBl9NB7v7Ox88vFH21e2pdy0+fS4OTg4/Ov589OTkzZnIMzGZgnQ7LOO3w0THzfareQj35pMdnZ3b926dfv2t19/+c10evLy4OWTvaf37v1057s7e48fAwghYFKCguj0u2I3wOhn7fTZAFBDHqZWbitZ4sygQckEhrnGE//gw+s3buw20ezdfHZw8Oru3YmQAQi54ngDpnUJTDvIyPn05PTFi/37D+7/9usjSyT9+M3p3uPff/z+h/39fQDGNBqPk40NqVK9ypNw5ZRnYnrTyE5S5DbnZvrH3ptnT5+8Pnr1+Vdf7Oxed47rgdiJWwjiCqZr+i9fp7vJCAQi6/Xx8WnbtMrOYKEJAOhGIUttoO0Tp3XiCBX3thK04szHMjaI6W4DBQhN0wrq83oP2sxIiUGtJPUdM02AoJsUCJgs+Wg0GiUmdzcjAJs1gmbERXji8zSDzc4ViwSaJ3fzLqDVH5IgyAu5eFwA00YIyoEADGkruZuktm2bpinaGRFNM03u9E4KOvTi0CWlkhcCZ9oZs7kVK85+GHQsGWlVyjBjOisLwv+jGaZCKzqLgDRv2txkIczdU6LzrdLyZYMOIBOystfRiDJnGvk4eaoskQvU2pw2XHa4eJ02wphduQWy0cY2maTtxJR8zP6Gq1GEq9zbO9WjZjrdp77uUT14ipcieQaYyQWJcXx8/MvPDyejLcIe3H9wdHRE0n2SfEJ6BBAwrjMbBPKlF09sTJp7knKO6WQyuXnz0/euXlPo8ODw6Z9P2iZfvbqbfNLmVhkWI4PT/hEOYRBQ3DOjCpOAvbXrGNKQ5JZAGo1GQNPT5tHDR3VuSz7uLsxdvSIGYrjKiIu3340937+5cm6N3i/Fn5L8JOWcc27baIEgzGDmTnc3d3NXYlXKYfltlfEFRDHIHXzvX948j2rlSpPRSjIwGM0AGN3NrU1SLvWPnDMhY1+j4JJs2IJNrThn96/1/lvrqOaA90DHlADQ6DSSElXKT3SQNKq/Glo/KkkKIhbqfVpZhhpyd7FuMXWmnBVrkAjOPv2uO02Qi1JJy6QggxEOmFXBMKPCqpl45vLSW0mea9KDXqgjFYoJgcb57ktGWC+/XLiT90KdF+4u52vLGpIIn4NeiEqxsz5mlWxFtwAOH3ItOnpd0s1lsPrdmbl5XBZ3yqX+5QvBRfuNKrLTf1LKP2f7G85puJsbbyhSAAAAAElFTkSuQmCC" },
            { 2, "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" }
        };

        internal static int[] Pixels(Bitmap b)
        {
            var px = new int[b.Width * b.Height];
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(d.Scan0, px, 0, px.Length);
            b.UnlockBits(d);
            return px;
        }

        private static int? Read(Bitmap b) { return NumberReader.Read(Pixels(b), b.Width, b.Height); }

        private static Bitmap Decode(string s) { return new Bitmap(new MemoryStream(Convert.FromBase64String(s))); }

        internal static Bitmap Draw(string text, string font, float px, Color fore, Color back)
        {
            var b = new Bitmap((int)(px * (text.Length + 2)), (int)(px * 2), PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(b))
            using (var f = new Font(font, px, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(fore))
            {
                g.Clear(back);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(text, f, br, px * 0.4f, px * 0.3f);
            }
            return b;
        }

        [Test]
        public static void Precte_cisla_ze_hry()
        {
            foreach (var p in FromGame)
                using (var b = Decode(p.Value)) Check.Equal((int?)p.Key, Read(b), "číslo " + p.Key);
        }

        [Test]
        public static void Precte_cisla_z_beznych_pisem()
        {
            foreach (string font in new[] { "Segoe UI", "Arial" })
                foreach (float size in new[] { 20f, 24f, 40f })
                    foreach (int n in new[] { 1234567, 809, 5, 640 })
                    {
                        string what = font + " " + size + ": " + n;
                        using (var b = Draw(n.ToString(), font, size, Color.White, Color.FromArgb(30, 30, 60))) Check.Equal((int?)n, Read(b), "světlé " + what);
                        using (var b = Draw(n.ToString(), font, size, Color.FromArgb(20, 20, 20), Color.White)) Check.Equal((int?)n, Read(b), "tmavé " + what);
                    }
        }

        [Test]
        public static void Drobne_pismo_necte_spatne()
        {
            foreach (string font in new[] { "Segoe UI", "Arial" })
                foreach (float size in new[] { 9f, 11f, 13f, 16f })
                    foreach (int n in new[] { 1234567, 890, 55, 317 })
                        using (var b = Draw(n.ToString(), font, size, Color.White, Color.Black))
                        {
                            int? r = Read(b);
                            Check.True(r == null || r == n, font + " " + size + ": místo " + n + " přečteno " + r);
                        }
        }

        [Test]
        public static void Oddelovac_tisicu_a_text_kolem_cisla()
        {
            using (var b = Draw("$1,536", "Arial", 30, Color.White, Color.Black)) Check.Equal((int?)1536, Read(b), "dolary s čárkou");
            using (var b = Draw("12/40", "Arial", 30, Color.White, Color.Black)) Check.Equal((int?)12, Read(b), "první číslo ze dvou");
        }

        [Test]
        public static void Nejiste_cislo_radsi_neprecte()
        {
            using (var b = Draw("7485", "Arial", 30, Color.White, Color.Black))
            {
                Check.Equal((int?)7485, Read(b), "celé číslo");
                using (var top = b.Clone(new Rectangle(0, 0, b.Width, 24), b.PixelFormat)) Check.True(Read(top) == null, "uříznutá spodní půlka");
                using (var g = Graphics.FromImage(b)) g.FillRectangle(Brushes.White, 33, 14, 5, 8);
                Check.True(Read(b) == null, "poškozená číslice uprostřed neudělá kratší číslo");
            }
            using (var b = Draw("Wave", "Arial", 30, Color.White, Color.Black)) Check.True(Read(b) == null, "jen písmena");
            using (var b = new Bitmap(80, 30, PixelFormat.Format32bppRgb)) Check.True(Read(b) == null, "prázdná plocha");
            Check.True(NumberReader.Read(new int[4], 2, 2) == null, "příliš malá oblast");
            Check.True(NumberReader.Read(null, 20, 20) == null, "žádná data");
        }
    }

    public static class ImagePatternTests
    {
        private static Bitmap Scene(int seed, int w, int h, int shift, int light)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            var rnd = new Random(seed);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(60 + light, 90 + light, 50 + light));
                for (int i = 0; i < 60; i++)
                {
                    var c = Color.FromArgb(rnd.Next(180) + light, rnd.Next(180) + light, rnd.Next(180) + light);
                    using (var br = new SolidBrush(c))
                        g.FillEllipse(br, (float)(rnd.NextDouble() * w) + shift, (float)(rnd.NextDouble() * h), w / 9f, h / 7f);
                }
            }
            return b;
        }

        private static double Compare(string pattern, Bitmap b)
        {
            return ImagePattern.TryParse(pattern).Similarity(NumberReaderTests.Pixels(b), b.Width, b.Height);
        }

        [Test]
        public static void Stejny_obrazek_sedi_a_jiny_ne()
        {
            using (var a = Scene(1, 400, 240, 0, 0))
            using (var other = Scene(2, 400, 240, 0, 0))
            {
                string p = ImagePattern.FromPixels(NumberReaderTests.Pixels(a), 400, 240).ToString();
                Check.True(Compare(p, a) > 99.5, "stejný: " + Compare(p, a));
                Check.True(Compare(p, other) < 50, "jiný: " + Compare(p, other));
                using (var light = Scene(1, 400, 240, 0, 40)) Check.True(Compare(p, light) > 97, "světlejší: " + Compare(p, light));
            }
        }

        [Test]
        public static void Shoda_klesa_s_posunutim()
        {
            using (var a = Scene(1, 400, 240, 0, 0))
            using (var near = Scene(1, 400, 240, 2, 0))
            using (var far = Scene(1, 400, 240, 25, 0))
            {
                string p = ImagePattern.FromPixels(NumberReaderTests.Pixels(a), 400, 240).ToString();
                double n = Compare(p, near), f = Compare(p, far);
                Check.True(n > 90 && n < 99.9 && f < 70, "o 2 body " + n + ", o 25 bodů " + f);
            }
        }

        [Test]
        public static void Vzor_je_maly_a_poskozeny_se_pozna()
        {
            using (var a = Scene(3, 1000, 600, 0, 0))
            {
                var p = ImagePattern.FromPixels(NumberReaderTests.Pixels(a), 1000, 600);
                Check.Equal(160, p.Width, "šířka");
                Check.Equal(96, p.Height, "výška");
            }
            foreach (string bad in new[] { null, "", "abc", "iVBORw0KGgo=" }) Check.True(ImagePattern.TryParse(bad) == null, "„" + bad + "“ není obrázek");
            var flat = ImagePattern.FromPixels(new int[100], 10, 10);
            Check.Equal(0.0, flat.Similarity(new int[100], 10, 10), "jednobarevná plocha nejde porovnat");
        }
    }
}
