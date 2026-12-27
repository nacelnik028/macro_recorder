using System;
using System.Collections.Generic;
using System.Linq;

namespace Makra
{
    /// <summary>
    /// Precte cele cislo z kousku obrazovky: svetle cislice na tmavem podkladu, nebo tmave na svetlem.
    /// Kdyz si neni jiste kazdou cislici, radsi nevrati nic – spatne prectene cislo by makro zmatlo vic nez zadne.
    /// </summary>
    public static class NumberReader
    {
        private const int GridW = 12, GridH = 16, ShapeW = 24, ShapeH = 32;
        /// <summary>Jak moc se musi znak podobat vzoru a o kolik mene se smi podobat jine cislici.</summary>
        private const double MinScore = 0.78, MinLead = 0.08;
        /// <summary>Od jakeho kryti bod patri k pismu. Vyssi hranice oddeli cislice, ktere se u maleho pisma dotykaji.</summary>
        private static readonly float[] Cuts = { 0.3f, 0.5f, 0.65f, 0.8f };
        /// <summary>Poradi pokusu. Nejnizsi hranice az nakonec, je pro tenka pisma, ktera se jinak rozpadnou.</summary>
        private static readonly int[] CutOrder = { 1, 2, 3, 0 };
        private const int MinHeight = 6;

        private sealed class Template
        {
            public char Char;
            public double Aspect;
            public bool[] Shape; // ShapeW x ShapeH
        }

        private sealed class Sample
        {
            public char Char;
            public double Aspect;
            public float[] Grid;
        }

        private sealed class Blob
        {
            public int Left, Top, Right, Bottom; // vcetne
            public char Char = '?';
            public readonly HashSet<int> Points = new HashSet<int>();
            public int Width { get { return Right - Left + 1; } }
            public int Height { get { return Bottom - Top + 1; } }
            public bool IsDigit { get { return Char >= '0' && Char <= '9'; } }
        }

        /// <param name="px">Body 0xRRGGBB po radcich.</param>
        /// <returns>Prvni cislo v oblasti ("$1,536" = 1536, "3 / 40" = 3), null = zadne tam spolehlive neni.</returns>
        public static int? Read(int[] px, int w, int h)
        {
            if (px == null || w < 3 || h < MinHeight || px.Length < w * h) return null;
            // podruhe podle jasu: u vyhlazovani ClearType ma okraj kazde cary jinou barvu
            return Read(Coverage(px, w * h, true), w, h) ?? Read(Coverage(px, w * h, false), w, h) ?? Read(Outlined(px, w, h), w, h);
        }

        private static int? Read(float[] cover, int w, int h)
        {
            if (cover == null) return null;
            foreach (int cut in CutOrder)
            {
                int? n = FirstNumber(Segment(cover, w, h, cut, null));
                if (n.HasValue) return n;
            }
            return null;
        }

        /// <summary>Jak moc je kazdy bod "pismo" (0-1). null = v oblasti neni zadny kontrast.</summary>
        /// <param name="whiteOnly">Pocitat jen bile pismo, barevne pozadi za nim pak nevadi.</param>
        private static float[] Coverage(int[] px, int n, bool whiteOnly)
        {
            var low = new int[n];
            for (int i = 0; i < n; i++)
                low[i] = whiteOnly ? Math.Min((px[i] >> 16) & 0xFF, Math.Min((px[i] >> 8) & 0xFF, px[i] & 0xFF)) : Luma(px[i]);
            int back = Median(low);
            if (back > 150)
            {
                // svetly podklad = tmave pismo
                for (int i = 0; i < n; i++) low[i] = 255 - Luma(px[i]);
                back = Median(low);
            }
            int top = low.Max();
            if (top - back < 80) return null;
            var c = new float[n];
            for (int i = 0; i < n; i++) c[i] = Math.Max(0f, Math.Min(1f, (low[i] - back) / (float)(top - back)));
            return c;
        }

        /// <summary>
        /// Bile pismo s tmavym okrajem na svetlem podkladu (cisla ve hrach). Podklad je vsechno svetle, kam se jde dostat
        /// od kraje oblasti, do cislic se pres jejich okraj nedostane.
        /// </summary>
        private static float[] Outlined(int[] px, int w, int h)
        {
            const int edge = 110;
            int n = w * h;
            var low = new int[n];
            for (int i = 0; i < n; i++) low[i] = Math.Min((px[i] >> 16) & 0xFF, Math.Min((px[i] >> 8) & 0xFF, px[i] & 0xFF));
            if (low.Max() < 230 || low.Min() > 80) return null;
            var stack = new Stack<int>();
            for (int x = 0; x < w; x++) { stack.Push(x); stack.Push(n - 1 - x); }
            for (int y = 0; y < h; y++) { stack.Push(y * w); stack.Push(y * w + w - 1); }
            while (stack.Count > 0)
            {
                int p = stack.Pop(), x = p % w;
                if (low[p] < edge) continue;
                low[p] = 0;
                if (x > 0) stack.Push(p - 1);
                if (x < w - 1) stack.Push(p + 1);
                if (p >= w) stack.Push(p - w);
                if (p < n - w) stack.Push(p + w);
            }
            var c = new float[n];
            for (int i = 0; i < n; i++) c[i] = Math.Max(0f, (low[i] - 40) / 215f);
            return c;
        }

        private static int Luma(int p)
        {
            return (((p >> 16) & 0xFF) * 30 + ((p >> 8) & 0xFF) * 59 + (p & 0xFF) * 11) / 100;
        }

        private static int Median(int[] v)
        {
            var s = (int[])v.Clone();
            Array.Sort(s);
            return s[s.Length / 2];
        }

        /// <summary>Rozpoznane znaky zleva doprava. Dve slepene cislice zkusi rozdelit prisnejsi hranici.</summary>
        /// <param name="inside">Hledat jen v teto skvrne, null = v cele oblasti.</param>
        private static List<Blob> Segment(float[] c, int w, int h, int cut, Blob inside)
        {
            var result = new List<Blob>();
            foreach (var b in Blobs(c, w, h, Cuts[cut], inside))
            {
                Classify(b, c, w, h);
                if (b.Char == '?' && b.Height >= MinHeight && b.Width > b.Height * 0.75 && cut + 1 < Cuts.Length)
                {
                    var parts = Segment(c, w, h, cut + 1, b);
                    if (parts.Count > 1 && parts.Exists(p => p.IsDigit))
                    {
                        result.AddRange(parts);
                        continue;
                    }
                }
                result.Add(b);
            }
            return result.OrderBy(b => b.Left).ToList();
        }

        /// <summary>Souvisle skvrny pisma.</summary>
        private static List<Blob> Blobs(float[] c, int w, int h, float cut, Blob inside)
        {
            var seen = new bool[w * h];
            var list = new List<Blob>();
            var stack = new Stack<int>();
            for (int start = 0; start < seen.Length; start++)
            {
                if (seen[start] || c[start] < cut || (inside != null && !inside.Points.Contains(start))) continue;
                var b = new Blob { Left = w, Top = h, Right = -1, Bottom = -1 };
                seen[start] = true;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int p = stack.Pop(), x = p % w, y = p / w;
                    b.Points.Add(p);
                    b.Left = Math.Min(b.Left, x);
                    b.Right = Math.Max(b.Right, x);
                    b.Top = Math.Min(b.Top, y);
                    b.Bottom = Math.Max(b.Bottom, y);
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int q = ny * w + nx;
                        if (seen[q] || c[q] < cut) continue;
                        seen[q] = true;
                        stack.Push(q);
                    }
                }
                list.Add(b);
            }
            return list;
        }

        private static void Classify(Blob b, float[] c, int w, int h)
        {
            if (b.Height < MinHeight || b.Width > b.Height * 1.4) return;
            double aspect, height;
            var grid = Normalized(b, c, w, h, out aspect, out height);
            double best = 0, second = 0;
            char found = '?';
            foreach (var t in SamplesFor(height))
            {
                if (Math.Abs(Math.Log(aspect / t.Aspect)) > 0.3) continue;
                double s = Correlation(grid, t.Grid);
                if (s > best)
                {
                    if (t.Char != found) second = best;
                    best = s;
                    found = t.Char;
                }
                else if (t.Char != found && s > second) second = s;
            }
            if (best >= MinScore && best - second >= MinLead) b.Char = found;
        }

        /// <summary>Znak roztazeny na mrizku. Okraj se pocita na zlomek bodu, u malych cislic na tom zalezi.</summary>
        private static float[] Normalized(Blob b, float[] c, int w, int h, out double aspect, out double height)
        {
            double left = b.Left + 1 - ColumnMax(c, w, h, b, b.Left) - ColumnMax(c, w, h, b, b.Left - 1);
            double right = b.Right + ColumnMax(c, w, h, b, b.Right) + ColumnMax(c, w, h, b, b.Right + 1);
            double top = b.Top + 1 - RowMax(c, w, h, b, b.Top) - RowMax(c, w, h, b, b.Top - 1);
            double bottom = b.Bottom + RowMax(c, w, h, b, b.Bottom) + RowMax(c, w, h, b, b.Bottom + 1);
            height = bottom - top;
            aspect = (right - left) / height;
            return Resample(c, w, h, left, top, right, bottom);
        }

        private static readonly Dictionary<int, List<Sample>> SampleCache = new Dictionary<int, List<Sample>>();

        /// <summary>
        /// Vzory zmensene na stejnou vysku, jakou maji cislice na obrazovce, a zmerene stejnym postupem.
        /// Male cislice jsou rozmazane na par bodu, s ostrym vzorem by se neshodly.
        /// </summary>
        private static List<Sample> SamplesFor(double height)
        {
            int key = (int)Math.Round(Math.Min(height, 24) * 2);
            lock (SampleCache)
            {
                List<Sample> list;
                if (SampleCache.TryGetValue(key, out list)) return list;
                list = new List<Sample>();
                foreach (var t in Templates)
                    for (int phase = 0; phase < 4; phase++)
                        AddSample(list, t, key / 2.0, (phase & 1) * 0.5, (phase >> 1) * 0.5);
                SampleCache[key] = list;
                return list;
            }
        }

        private static void AddSample(List<Sample> list, Template t, double height, double dx, double dy)
        {
            double width = height * t.Aspect;
            int w = (int)Math.Ceiling(width) + 4, h = (int)Math.Ceiling(height) + 4;
            var c = new float[w * h];
            const int sub = 6;
            for (int y = 0; y < h * sub; y++)
                for (int x = 0; x < w * sub; x++)
                {
                    int sx = (int)Math.Floor(((x + 0.5) / sub - 1 - dx) / width * ShapeW);
                    int sy = (int)Math.Floor(((y + 0.5) / sub - 1 - dy) / height * ShapeH);
                    if (sx < 0 || sy < 0 || sx >= ShapeW || sy >= ShapeH || !t.Shape[sy * ShapeW + sx]) continue;
                    c[y / sub * w + x / sub] += 1f / (sub * sub);
                }
            // tenke casti maleho znaku mohou byt pod polovinou, proto se bere cely, ne jen nejvetsi skvrna
            var b = new Blob { Left = w, Top = h, Right = -1, Bottom = -1 };
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] < 0.5f) continue;
                b.Left = Math.Min(b.Left, i % w);
                b.Right = Math.Max(b.Right, i % w);
                b.Top = Math.Min(b.Top, i / w);
                b.Bottom = Math.Max(b.Bottom, i / w);
            }
            if (b.Right < 0) return;
            var s = new Sample { Char = t.Char };
            double ignored;
            s.Grid = Normalized(b, c, w, h, out s.Aspect, out ignored);
            list.Add(s);
        }

        private static float ColumnMax(float[] c, int w, int h, Blob b, int x)
        {
            float m = 0;
            if (x < 0 || x >= w) return 0;
            for (int y = b.Top; y <= b.Bottom; y++) m = Math.Max(m, c[y * w + x]);
            return m;
        }

        private static float RowMax(float[] c, int w, int h, Blob b, int y)
        {
            float m = 0;
            if (y < 0 || y >= h) return 0;
            for (int x = b.Left; x <= b.Right; x++) m = Math.Max(m, c[y * w + x]);
            return m;
        }

        /// <summary>Prumer kryti v kazdem policku mrizky pres zadany vyrez (hranice smi vest vnitrkem bodu).</summary>
        private static float[] Resample(float[] c, int w, int h, double left, double top, double right, double bottom)
        {
            var g = new float[GridW * GridH];
            double sx = (right - left) / GridW, sy = (bottom - top) / GridH;
            for (int gy = 0; gy < GridH; gy++)
                for (int gx = 0; gx < GridW; gx++)
                {
                    double x0 = left + gx * sx, x1 = x0 + sx, y0 = top + gy * sy, y1 = y0 + sy, sum = 0;
                    for (int y = Math.Max(0, (int)Math.Floor(y0)); y < Math.Min(h, Math.Ceiling(y1)); y++)
                    {
                        double fy = Math.Min(y1, y + 1) - Math.Max(y0, y);
                        for (int x = Math.Max(0, (int)Math.Floor(x0)); x < Math.Min(w, Math.Ceiling(x1)); x++)
                            sum += c[y * w + x] * fy * (Math.Min(x1, x + 1) - Math.Max(x0, x));
                    }
                    g[gy * GridW + gx] = (float)(sum / (sx * sy));
                }
            return g;
        }

        private static double Correlation(float[] a, float[] b)
        {
            double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < a.Length; i++)
            {
                double x = a[i] - ma, y = b[i] - mb;
                ab += x * y;
                aa += x * x;
                bb += y * y;
            }
            return aa > 0 && bb > 0 ? ab / Math.Sqrt(aa * bb) : 0;
        }

        private static int? FirstNumber(List<Blob> blobs)
        {
            var digits = blobs.Where(b => b.IsDigit).ToList();
            if (digits.Count == 0) return null;
            int height = Median(digits.Select(b => b.Height).ToArray());
            double slack = Math.Max(1, height * 0.12);
            Func<Blob, bool> sameLine = b => Math.Abs(b.Height - height) <= slack;
            var first = digits.FirstOrDefault(sameLine);
            if (first == null) return null;

            long value = 0;
            int count = 0;
            int group = -1; // kolik cislic je za posledni carkou, -1 = zadna carka zatim nebyla
            Blob last = null;
            bool comma = false;
            foreach (var b in blobs)
            {
                if (b.Left < first.Left)
                {
                    // necitelny znak nebo ulomek pred cislem muze byt cislice, lomitko znamena, ze se neprecetlo prvni cislo
                    if (b.Char != '$' && b.Height >= height * 0.25 && Overlaps(b, first) && first.Left - b.Right <= height * 1.5) return null;
                    continue;
                }
                if (b.Top > first.Bottom + slack || b.Bottom < first.Top - slack) continue;
                double gap = last == null ? 0 : b.Left - last.Right;
                if (gap > height * 1.1) break;
                if (b.Height < height * 0.6)
                {
                    bool low = b.Top > first.Top + height * 0.5;
                    if (low && gap <= height * 0.6) comma = true; // carka u tisicu sedi dole tesne za cislici
                    else if (b.Height >= height * 0.25 && !low) return null; // ulomek rozpadle cislice
                    continue;
                }
                if (!b.IsDigit || !sameLine(b))
                {
                    if (b.Char != '?' && b.Char != '$' && !b.IsDigit) break; // lomitko, procento
                    return null;
                }
                if (gap > height * (comma ? 1.0 : 0.6)) return null; // mohla se ztratit carka i cela cislice
                if (comma)
                {
                    if (group >= 0 && group != 3) return null;
                    group = 0;
                    comma = false;
                }
                if (group >= 0) group++;
                value = value * 10 + (b.Char - '0');
                if (++count > 9) return null;
                last = b;
            }
            if (comma || (group >= 0 && group != 3)) return null;
            return (int)value;
        }

        private static bool Overlaps(Blob a, Blob b)
        {
            return a.Top <= b.Bottom && a.Bottom >= b.Top;
        }

        private static List<Template> Load()
        {
            var list = new List<Template>();
            foreach (string s in Data)
            {
                var p = s.Split(' ');
                var shape = new bool[ShapeW * ShapeH];
                for (int y = 0; y < ShapeH; y++)
                {
                    int row = Convert.ToInt32(p[2].Substring(y * 6, 6), 16);
                    for (int x = 0; x < ShapeW; x++) shape[y * ShapeW + x] = (row >> (ShapeW - 1 - x) & 1) != 0;
                }
                list.Add(new Template { Char = p[0][0], Aspect = int.Parse(p[1]) / 100.0, Shape = shape });
            }
            return list;
        }

        // Znak, pomer stran v %, tvar 24 x 32 bodu (6 sestnactkovych cislic na radek).
        // Source Sans Bold, Montserrat Bold, Builder Sans Bold (pisma v Robloxu), Segoe UI a Arial tucne i obycejne.
        private static readonly string[] Data =
        {
            "0 69 007E0003FFC007FFE00FFFF01FFFF83FFFFC3FC1FC7F81FE7F00FE7F00FE7F00FEFF00FFFF00FFFE007FFE007FFE007FFE007FFE007FFF007FFF00FFFF00FF7F00FE7F00FE7F00FE3F81FC3FC3FC1FFFF81FFFF80FFFF007FFE003FFC0007E00",
            "1 64 007F8001FF801FFF807FFF807FFF807FFF807FFF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF8000FF80FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF",
            "2 70 01FE0007FF801FFFE03FFFF07FFFF8FFFFF83E07FC1C03FC0801FC0001FC0001FC0001FC0001FC0003FC0003F80007F8000FF0001FE0003FE0007FC000FF8001FF0003FE0007FC000FF8001FF0003FFFFF7FFFFFFFFFFFFFFFFFFFFFFFFFFFFF",
            "3 70 00FF0007FFE01FFFF03FFFF83FFFFC3FFFFC1F03FE0C01FE0001FE0001FE0001FE0003FC000FF801FFF001FFE001FFC001FFF001FFF8000FFC0001FE0000FF0000FF0000FF1000FF1800FF3E03FF7FFFFEFFFFFC7FFFFC3FFFF00FFFE001FF00",
            "4 77 001FF0001FF0003FF0007FF0007FF000FFF000FFF001FBF003FBF003F3F007F3F007E3F00FE3F01FC3F01FC3F03F83F03F03F07F03F07E07F8FFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0007F80003F00003F00003F00003F00003F00003F00003F0",
            "5 71 0FFFFC1FFFFC1FFFFC1FFFFC1FFFFC1FFFFC1FC0001FC0001FC0001FC0001FC0001FDF001FFFE01FFFF81FFFFC1FFFFE0F87FE0601FF0000FF0000FF0000FF0000FF0000FF1000FF3C01FF3E03FE7FFFFEFFFFFC7FFFF81FFFF00FFFC001FF00",
            "6 69 003FC000FFF003FFFC07FFFE0FFFFE1FFFFC3FE0783FC0107F80007F00007F00007F0000FF0F80FE7FF0FEFFF8FFFFFCFFFFFEFFE3FEFF80FFFF007FFE007FFF007F7F007F7F007F7F80FF3FC0FE1FF7FE1FFFFC0FFFF807FFF001FFE0007F00",
            "7 70 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFE0001FC0003F80003F80007F00007E0000FE0001FC0001FC0003F80003F80007F00007F00007F0000FF0000FE0000FE0000FE0001FE0001FE0001FE0001FE0001FE0001FC0003FC0003FC0003FC00",
            "8 68 00FF0003FFC00FFFF01FFFF83FFFF83FC3FC3F81FC7F00FC7F00FC7F00FC3F80FC3FC1FC3FF1F81FFFF00FFFE007FFC007FFF01FFFF83F9FFC7F07FE7E01FEFE00FFFE00FFFE007FFE00FFFF00FF7FC3FE7FFFFE3FFFFC1FFFF807FFE000FF00",
            "9 69 00FE0007FF800FFFE01FFFF03FFFF87FCFF87F03FCFF01FEFE00FEFE00FEFE00FEFE007FFE00FFFF01FF7FC7FF7FFFFF3FFFFF1FFF7F0FFC7F01F0FF0000FE0000FE0000FE0001FE0803FC1E07FC3FFFF87FFFF07FFFE03FFFC00FFF0003FC00",
            "$ 51 003E00003E00003E00003E0001FFE007FFF81FFFFE3FFFFE3FE0F83F80107F80003FC0003FE0003FFC001FFF8007FFE001FFF8003FFC0007FE0001FF0000FF0000FF1800FF3F03FE7FFFFEFFFFFC3FFFF007FFC0003E00003E00003E00003E00",
            "/ 34 0000FF0000FE0001FE0001FC0003FC0003F80007F8000FF0000FF0001FE0001FE0003FC0003FC0007F80007F8000FF0000FF0001FE0001FE0003FC0003FC0007F80007F8000FF0000FF0001FE0001FC0003FC0003F80007F80007F0000FF0000",
            "% 119 1C00C03F00C07F01C07F8180738180E38380E38300E1C300E1C700E1C600E1C600E1CE00E1CC30E38C7C739CFC7799FE7F99EE3F39CE3E31C70C338700738700638700638700E38700C38700C1C701C1CF0181CE0181FE0380FE0300FC030038",
            "0 83 007E0003FFC007FFE00FFFF01FFFF81FFFF83FC3FC7F81FE7F00FE7F007E7E007EFE007FFE007FFE007FFE007FFE007FFE007FFE007FFE007FFE007FFE007F7E007E7F007E7F00FE3F81FC3FC3FC1FFFF81FFFF80FFFF007FFE003FFC0007E00",
            "1 43 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF001FFF",
            "2 79 00FF0007FFC01FFFF03FFFF87FFFFCFFFFFC7F83FE3E01FE0C00FE0000FE0000FE0000FE0001FE0001FC0003FC0007F8000FF0001FF0003FE0007FC000FF8001FF0003FE0007FC000FF8001FF0003FFFFF7FFFFF7FFFFF7FFFFF7FFFFF7FFFFF",
            "3 78 3FFFFE3FFFFE3FFFFE3FFFFE3FFFFE3FFFFC0003F80007F0000FE0001FE0003FC0003F80007F0000FFC000FFF000FFFC00FFFC00FFFE0001FE0000FF00007F00007F00007F20007F3800FF3F03FE7FFFFE7FFFFCFFFFF87FFFF01FFFE001FF00",
            "4 93 000FC0001FC0001F80003F00007F00007E0000FE0000FC0001F80003F80003F00007F00007E0000FE3F01FC3F01F83F03F83F03F03F07F03F0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0003F00003F00003F00003F00003F00003F00003F0",
            "5 78 0FFFFC0FFFFC0FFFFC0FFFFC1FFFFC1FFFFC1FC0001F80001F80001F80001F80001F80001FFF801FFFE01FFFF83FFFFC3FFFFE3FFFFE0001FF0000FF00007F00007F00007F10007F3800FF3F03FE7FFFFE7FFFFCFFFFF87FFFF01FFFE001FF00",
            "6 80 001FE000FFFC03FFFE07FFFC0FFFFC1FFFF81FF0183FC0007F80007F00007F0000FE0000FE1F80FEFFF0FFFFF8FFFFFCFFFFFEFFF7FEFF80FEFF007FFF007FFF007F7F007F7F007F7F007F3F80FE3FF7FE1FFFFC0FFFF807FFF001FFE0007F80",
            "7 80 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFC00FEFC01FEFC01FCFC01FCFC03FC0003F80007F80007F00007F0000FF0000FE0001FE0001FC0001FC0003FC0003F80007F80007F0000FF0000FE0000FE0001FE0001FC0003FC0003FC0003F800",
            "8 81 00FF0007FFE00FFFF01FFFF83FFFFC3FC3FC7F01FE7F00FE7F00FE7F00FE7F00FE7F00FE3FC3FC3FFFF81FFFF80FFFF03FFFFC3FFFFC7F81FEFF00FFFE007FFE007FFE007FFE007FFE007FFF00FF7FC3FE3FFFFC3FFFFC1FFFF007FFE000FF00",
            "9 79 01FE0007FF800FFFE01FFFF03FFFF87FC7FC7F01FCFE00FEFE00FEFE00FEFE00FFFE00FFFE00FFFF01FF7FC7FF7FFFFF3FFFFF1FFFFF0FFF7F01F87F00007E0000FE0000FE0001FE0003FC1807FC1FFFF83FFFF03FFFE07FFFC03FFF0007F800",
            "$ 62 003C00003C00003C00003E0001FFE00FFFFC1FFFFC3FFFFC7FFEF87F3C087E3C007E3C007FBC007FFC003FFF801FFFF007FFFC00FFFE003FFE003CFF003C7F003C7F383C7F7F3FFE7FFFFEFFFFFC3FFFF007FFC0003C00003C00003C00003C00",
            "/ 50 00007F0000FE0000FE0001FC0001FC0003F80007F80007F0000FE0000FE0001FC0001FC0003F80003F80007F00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007F0000FE0001FE0001FC0003F80003F80007F00007F0000FE0000",
            "% 115 1E00703F00707F80F07F80E073C1E0E1C1C0E1C3C0E1C3C0E1C380E1C780E1C700E1CF00F1CE007F9E007F9C003F3C781E3CFC0039FE0079FE00738F00F38700E38701E38701C38703C38703C3870383870783CF0701FE0F01FE0E00FC0E0078",
            "0 78 00FF0003FFC007FFE00FFFF01FFFF83FFFFC3FC1FC7F00FE7E007E7E007E7E007EFC003FFC003FFC003FFC003FFC003FFC003FFC003FFC003FFC003FFC003F7E007E7E007E7E007E7F00FE3FC1FC3FFFFC1FFFF80FFFF007FFE003FFC000FF00",
            "1 42 001FFF00FFFF07FFFF3FFFFFFFFFFFFFFFFFFFFFFFFF87FFFC07FFE007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF0007FF",
            "2 72 00FF0007FFC00FFFF03FFFF87FFFFC7FFFFC7F83FE3E00FE1C00FE0000FE0000FE0000FE0000FC0001FC0003F80007F8000FF0001FE0003FC000FF8001FF0003FE0007FC000FF8001FE0003FE0007FFFFF7FFFFF7FFFFF7FFFFF7FFFFF7FFFFF",
            "3 71 00FF0003FFE00FFFF01FFFF83FFFFC7FFFFC3F81FE1E00FE0C00FE0000FE0000FC0001FC0007F800FFF000FFE000FFE000FFF800FFFC0003FE0000FE00007F00007F00007F18007F3C00FF7F01FEFFFFFE7FFFFC3FFFFC1FFFF007FFE000FF00",
            "4 81 001FF0001FF0003FF0003FF0007FF000FFF000FFF001FFF001FBF003F3F007F3F007E3F00FC3F00FC3F01F83F03F83F03F03F07F03F07E03F0FE03F0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0003F00003F00003F00003F00003F00003F00003F0",
            "5 73 1FFFFC1FFFFC1FFFFC1FFFFC1FFFFC1FFFFC1F00001F00001F00001F00003F0F003F3FE03FFFF03FFFF83FFFFC3FFFFE3F81FE0600FF00007F00007F00007F00007F00007F18007F3C00FE7F03FEFFFFFC7FFFFC3FFFF81FFFF007FFC001FE00",
            "6 75 003F80007F80007F0000FE0001FE0001FC0003F80003F80007F0000FE0001FE7801FFFE03FFFF83FFFFC7FFFFC7FFFFE7F00FEFE007FFE007FFE007FFC003FFC003FFE007FFE007F7F00FE7F81FE3FFFFC3FFFFC1FFFF80FFFF003FFC000FF00",
            "7 68 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007F0000FE000",
            "8 74 00FF0007FFE00FFFF01FFFF83FFFFC3FFFFC7F81FE7F00FE7F00FE7F00FE3F00FC3F81FC1FC3F80FFFF807FFE007FFE00FFFF03FFFFC7FC3FE7F00FEFE007FFE007FFE007FFE007FFE007F7F80FF7FFFFE7FFFFE3FFFFC1FFFF807FFE000FF00",
            "9 75 00FF0003FFC00FFFF01FFFF83FFFFC3FFFFC7F81FE7F00FEFE007FFE007FFC003FFC003FFE003FFE007FFE007F7F00FE7FFFFE3FFFFE3FFFFC1FFFFC07FFF801E7F80007F0000FE0001FE0001FC0003F80007F80007F0000FE0001FE0001FC00",
            "$ 58 003E00003E00003E0000FF0007FFE01FFFFC3FFFFE7FFFFC7F3EF87E3E307E3E007F3E007FFE003FFE001FFFC00FFFF003FFFC007FFE003FFE003E7F003E7F003E3F183E7F3E3EFE7FFFFE7FFFFC3FFFF80FFFE000FF00003E00003E00003E00",
            "/ 48 0001FF0001FE0003FE0003FC0007FC0007F8000FF8000FF0001FF0001FE0001FE0003FC0007FC0007F80007F8000FF0000FF0001FE0001FE0003FC0003FC0007F80007F8000FF0000FF0001FE0001FE0003FC0003FC0007F80007F8000FF0000",
            "% 118 1E00C03F01C07F81C07F83C0738380E1C380E1C780E1C700E1C700E1CF00E1CE00E1CE00F3DE007F9C007F9C303F1CFC3F38FC0C39FE0039FE0073CF00738700738700F38700E38700E38701E38701C38701C1CE03C1FE0381FE0380FC030078",
            "0 70 007F0003FFC007FFF00FFFF81FFFF83FE7FC3F81FC7F81FE7F00FE7F00FE7F00FFFF00FFFF00FFFE00FFFE007FFE007FFE007FFE007FFE00FFFF00FFFF00FFFF00FE7F00FE7F00FE7F81FE3F81FC3FE7FC1FFFF81FFFF00FFFE003FFC000FE00",
            "1 43 0001FF0007FF003FFF03FFFF7FFFFFFFFFFFFFFFFFFFFFFFFFCFFFFE0FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF000FFF",
            "2 66 01FF800FFFE03FFFF83FFFFC3FFFFE3FFFFE3C03FF3001FF0000FF0000FF0000FF0001FF0001FE0003FE0007FC000FF8003FF8007FE001FFC003FF8007FE000FF8001FF0003FE0007FC0007F8000FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF",
            "3 62 07FF003FFFC07FFFF07FFFF87FFFFC7C1FFC6007FE0003FE0003FE0003FE0003FC0007FC001FF80FFFF00FFFC00FFF000FFFF00FFFF8001FFC0003FE0001FF0001FF0001FF0001FF0001FFC003FEFC1FFEFFFFFCFFFFF8FFFFF0FFFFC00FFE00",
            "4 76 0003F00007F0000FF0000FF0001FF0001FF0003FF0003FF0007FF000FFF000FBF001F3F003F3F007E3F007C3F00FC3F01F83F03F03F07F03F0FE03F0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0007F80003F00003F00003F00003F00003F00003F0",
            "5 62 3FFFFC3FFFFC3FFFFC3FFFFC3FFFFC3FFFFC3F00003F00007F00007F00007F00007F00007FFF807FFFE07FFFF87FFFFC7FFFFE001FFE0003FF0001FF0001FF0001FF0001FF0001FF0003FEC007FEFC1FFCFFFFFCFFFFF8FFFFE0FFFF801FFC00",
            "6 68 001FF0007FFC01FFFC03FFFC07FFFC0FFC3C1FE0003FC0003F80007F80007F00007F00007F3FE0FF7FF8FFFFFCFFFFFCFFFFFEFF81FEFF80FFFF00FFFF007FFF007F7F007F7F00FF7F80FE3F81FE3FE3FC1FFFFC0FFFF807FFF003FFC000FF00",
            "7 70 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFE0001FC0001FC0003F80003F80007F0000FF0000FE0001FE0001FC0003FC0003F80007F80007F00007F0000FF0000FE0001FE0001FE0001FC0003FC0003FC0003FC0003F80007F80007F80007F800",
            "8 69 00FF0003FFE00FFFF01FFFF83FFFFC3FC3FC3F81FE7F00FE7F00FE7F00FE3F00FC3F81FC1FE3F80FFFF007FFE003FFC00FFFF01FFFF83FC3FC7F00FE7F00FEFE007FFE007FFE007FFE007FFF00FF7F81FE7FFFFE3FFFFC1FFFF807FFE000FF00",
            "9 68 00FF0003FFC00FFFE01FFFF03FFFF87FC7FC7F81FC7F00FEFF00FEFE00FEFE00FFFE00FFFF00FFFF00FF7F81FF7FFFFF3FFFFF1FFFFF0FFE7F07FC7E0000FE0000FE0000FE0001FC0003FC2007F83C1FF83FFFF03FFFE03FFFC03FFF000FF800",
            "$ 53 003C00003C00003C0000FFC00FFFF81FFFFC3FFFFC7FBCFCFE3C0CFE3C00FE3C00FE3C007FBC007FFC003FFF000FFFE003FFF8007FFC003FFE003CFF003C7F003C7F403C7F7C3CFF7FFFFE7FFFFC7FFFF81FFFC0003C00003C00003C00003C00",
            "/ 59 00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007E0000FE0001FC0001FC0003F80003F80007F00007F0000FE0000FE0001FC0001FC0003F80003F80007F00007E0000FE0000FC0001FC0003F80003F80007F00007F0000FE0000",
            "% 108 1F00003F80707FC0F07FC0E071C1E0F1C1E0E1E3C0E1E3C0E1E780E1E780F1C700F1CF007FCE007F9E003F9C001E3C00003C780039FC0079FE0073FE00F38F00E38F01E78701C78703C78703C78707838F07838E0703FE0F01FE0E01FC0000F8",
            "0 63 007F0003FFC007FFF00FC1F81F00F81E007C3C003C3C003E78001E78001E78001FF8001FF8001FF0000FF0000FF0000FF0000FF0000FF0000FF8001FF8001FF8001E78001E78001E7C003C3C003C3E00781F00F80F81F007FFE003FFC000FE00",
            "1 34 00001F0000FF0007FF00FFFF1FFFFFFFFCFFFFE0FFFE00FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF",
            "2 61 01FE000FFFC03FFFF03E03F83800F820007C00007C00003C00003C00003C00003C00007C00007C0000F80001F00003F00007C0000F80003F0000FC0001F80007E0000F80001F00003E00007C0000780000F80000F80000FFFFFFFFFFFFFFFFFF",
            "3 56 03FE003FFFC03FFFF03C03F82000FC00007C00007C00003C00003C00007C00007C0000F80001F0000FE00FFF800FFE000FFFE00007F80000FC00003E00003E00001F00001F00001F00001F00003E00003EC000FCF803F8FFFFF0FFFFC00FFE00",
            "4 71 0001F00001F00003F00003F00007F0000FF0000EF0001EF0003CF00038F00078F000F0F000E0F001E0F003C0F00780F00F00F01E00F01E00F03C00F07800F0FFFFFFFFFFFFFFFFFF0001F00000F00000F00000F00000F00000F00000F00000F0",
            "5 55 3FFFFC3FFFFC3FFFFC3E00003C00003C00003C00003C00007C00007C00007C00007C00007FF8007FFF807FFFF0783FF80001FC0000FE00003E00003F00001F00001F00001F00001F00003E00003E00007E8001FCF807F8FFFFE0FFFF801FFC00",
            "6 62 001FF0007FFC01FFFC03F01C07C0000F80001F00001E00003C00003C0000780000780000783F80F9FFE0FBFFF8FFC1FCFF007CFC003EFC001EF8001FF8001FF8000F78000F78001F78001F3C001E3E003E1F007C0FC1F807FFF003FFE000FF00",
            "7 64 FFFFFFFFFFFFFFFFFF00003E00003C00007C0000780000F00000F00001E00003E00003C00007C0000780000F80000F00001F00001E00003E00003C00007C0000780000F80000F80000F00001F00001F00001E00003E00003E00003E00003C000",
            "8 63 00FF0003FFC00FFFF01F81F81F00F83E007C3C003C3C003C3C003C3C003C3E007C1E00780F81F007FFE003FFC007FFE01FC3F83E007C3C003C78001EF8001EF8001FF8001FF8001FF8001FF8001E7C003E3E007C3F81FC1FFFF007FFE000FF00",
            "9 62 00FF0003FFC00FFFF01F81F83E00F87C007C78003CF8001EF8001EF0001EF0001FF8001FF8001F78001F7C003F3E007F3F83FF1FFFDF07FF9F01FE1E00001E00001E00003E00003C00007C0000780000F00003F0380FE03FFF803FFF000FF800",
            "$ 45 00380000380000380000FFE007FFF81FFFF83E38087C3800F83800F83800F83800FC38007E38003FB8000FF80003FF00007FE0003FF80039FC00387E00383F00381F00381F00381FC0383EFC3DFCFFFFF01FFF80003800003800003800003800",
            "/ 51 00001F00001E00003C00007C0000780000F80000F00001E00003E00003C00007C0000780000F00001F00001E00003E00007C0000780000F80000F00001E00001E00003C00007C0000780000F00001F00001E00003E00003C0000780000F80000",
            "% 103 1F00003F80307B806061C06060C0C0C0C0C0C0C1C0C0E180C0C380C0C300C0C700E0C60061CE007B8C003F1C001E18000018780030FC0031DE00638600630700E30300C30301C3030187030383030303030703060603860601DE0C01FC0C0078",
            "0 64 00FF0003FFC007FFF00FFFF81FFFF83FC3FC3F81FC7F00FE7F00FE7F00FE7F00FFFF00FFFF007FFF007FFE007FFE007FFE007FFE007FFF007FFF007FFF00FFFF00FF7F00FE7F00FE7F80FE3F81FC3FC3FC1FFFF81FFFF807FFF003FFC000FF00",
            "1 44 0001FF0003FF0007FF000FFF003FFF00FFFF07FFFF3FFFFFFFFFFFFFF7FFFFC3FFFF03FFF803FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF0003FF",
            "2 67 00FF8003FFE00FFFF81FFFFC3FFFFE3FC1FE7F80FF7F007F7F007F7F007F00007F00007F0000FE0001FE0003FC0007FC000FF8001FF0003FE0007FC001FF8003FE0007FC000FF8001FF0001FE0003FFFFF7FFFFF7FFFFF7FFFFFFFFFFFFFFFFF",
            "3 65 00FF0007FFC00FFFE01FFFF03FFFF87F83FC7F01FC7E01FC3E01FC0001FC0001FC0003F8003FF0007FE0007FC0007FF0007FF80001FC0000FE0000FE00007F00007F00007FFE007FFE00FF7F01FE7F83FE3FFFFC1FFFF80FFFF007FFC000FF00",
            "4 72 0003F00007F00007F0000FF0001FF0001FF0003FF0007FF000FFF000FFF001FBF003F3F003E3F007E3F00FC3F01F83F01F83F03F03F07E03F07E03F0FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF0003F00003F00003F00003F00003F00003F0",
            "5 67 0FFFFC0FFFFC0FFFFC0FFFFC1FFFFC1FFFFC1F80001F80001F80003F80003FBF803FFFE03FFFF03FFFF87FFFFC7F83FE7E00FE0000FE00007F00007F00007F00007F00007FFE007FFE00FE7F00FE7F83FC3FFFFC1FFFF80FFFF007FFC000FF00",
            "6 66 007F8001FFE007FFF00FFFF81FFFFC3FE1FE3F80FE7F80FE7F00007F0000FF0000FE1F00FE7FE0FFFFF0FFFFF8FFFFFCFFC1FEFF80FEFF007FFF007FFF007FFF007F7F007F7F007F7F807F3F80FE3FE1FE1FFFFC0FFFF807FFF003FFE0007F00",
            "7 66 FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFE0001FC0003F80003F00007F0000FE0000FC0001FC0003F80003F00007F00007E0000FE0000FE0000FC0001FC0001F80003F80003F80003F80003F00003F00007F00007F00007F00007F00007F000",
            "8 65 00FF0007FFE00FFFF01FFFF83FFFFC7F81FC7F00FE7F00FE7F00FE7F00FE7F00FC3F81FC1FFFF80FFFF003FFC00FFFF01FFFF83FC3FC7F00FE7F00FEFE007FFE007FFE007FFE007FFE007F7F00FE7F81FE3FFFFC3FFFFC0FFFF007FFE000FF00",
            "9 66 00FE0007FFC00FFFE01FFFF03FFFF87F87FC7F01FCFE01FEFE00FEFE00FEFE00FFFE00FFFE00FFFE00FF7F01FF7F83FF3FFFFF1FFFFF0FFFFF07FE7F00F87F0000FE0000FE0000FE7F01FE7F01FC7F87FC3FFFF81FFFF00FFFE007FF8001FE00",
            "$ 55 003C00003C0003FFC00FFFF01FFFF83FFFFC3FBDFC7F3CFE7E3C607E3C007F3C003FBC003FFC001FFF800FFFF003FFFC00FFFE003FFE003CFF003C7F003C3FFE3C3FFE3C3F7FBC7E3FFDFE3FFFFC1FFFF807FFE000FE00003C00003C00003C00",
            "/ 38 0001FF0003FE0003FE0003FC0007FC0007F8000FF8000FF0001FF0001FE0003FE0003FC0007FC0007F8000FF8000FF8001FF0001FF0003FE0003FE0007FC0007FC000FF8000FF8000FF0001FF0001FE0003FE0003FC0007FC0007F8000FF8000",
            "% 105 1E00E03F00E07F81C07781C0F381C0E38380E38380E3C380E3C700E38700E38E00F38E00778E007F1C003F1C001C1C000038780038FC0038FE0071EE0071CF0071C700E1C700E1C701C1C701C1C701C1C70381CF0381EE0380FE0700FC070078",
            "0 64 00FF0003FFC007FFE00FC3F01F00F83E007C3C003C7C003E7C003E78001EF8001FF8001FF8001FF8001FF8001FF8001FF8001FF8001FF8001FF8001FF8001FF8001F78001E7C003E7C003E3C003C3E007C1F00F80FC3F007FFE003FFC000FF00",
            "1 37 00003F00007F0001FF0007FF001FFF007FFF03FFFF3FFEFFFFF0FFFF80FFFC00FFC000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF0000FF",
            "2 66 00FF8003FFE00FFFF81FC1FC3F007E3E003E7C001F7C001F78001F08001F00001F00001E00003E00007E0000FC0001F80003F00007E0000FC0003F80007E0000FC0003F80007E0000FC0001F80003F00007E00007FFFFFFFFFFFFFFFFFFFFFFF",
            "3 65 00FE0007FFC00FFFE01F83F03E00F87C007C7C007C78007C38007C00007C00007C0000F80003F0003FE0007FC0007FF00001FC00007C00003E00003E00001F00001F00001FF8001FF8001F7C003E7C007E3E00FC1F83F80FFFF007FFC000FF00",
            "4 70 0001E00001E00003E00007E0000FE0000FE0001FE0003DE00079E00079E000F1E001E1E003C1E003C1E00781E00F01E01E01E03E01E03C01E07801E0F801E0FFFFFFFFFFFFFFFFFF0001E00001E00001E00001E00001E00001E00001E00001E0",
            "5 66 0FFFFC0FFFFC0FFFFC0FFFFC1F00001E00001E00001E00001E00003E00003C1E003DFFC03FFFF07FFFF87F01FC7C007E38003E00001E00001F00001F00001F00001F00001FF8001FF8001E7C003E7C007C3E00FC3FC3F80FFFF007FFC000FF00",
            "6 65 007F8001FFE007FFF00FE1F81F807C3E003E3E003E7C001E780000780000780000F83F00F8FFE0F3FFF0F7FFF8FF00FCFE007EFC003EFC001FF8001FF8001FF8001F78001F78001F7C001E3C003E3E003E1F007C0FC1F807FFF003FFE0007F00",
            "7 66 FFFFFFFFFFFFFFFFFFFFFFFE00007E00007C0000F80001F00003E00007E00007C0000F80001F80001F00003E00003E00007C00007C0000780000F80000F80001F00001F00001E00003E00003E00003E00003C00003C00007C00007C00007C000",
            "8 65 00FF0003FFC00FFFF01FC3F83F00FC3E007C3C003C7C003C7C003E3C003C3E007C3F00FC1F81F807FFE003FFC00FFFF01F81F83E007C7C003E78001EF8001FF8001FF8001FF8001FF8001F7C001E7C003E3E007C3FC3FC0FFFF007FFE000FF00",
            "9 65 00FE0007FFC00FFFE01FC3F03F00F87E007C7C003EF8003EF8001EF8001FF8001FF8001FF8001FF8003F7C003F7E007F3F00FF1FFFFF0FFFDF07FF1F00FC1F00001E00001E00003E78003E7C007C7C007C3E00F83F87F01FFFE007FF8001FE00",
            "$ 54 001800003C0003FFC00FFFF01F9DF83E187C7C183E78183E7818007818007C18003E18003F98001FFC0007FFE000FFF8001FFC00187E00183E00181F00181FF8181FF8181F7C181E7E183E3F18FC1FFFF807FFE0007F00001800001800001800",
            "/ 38 00003F00007E0000FC0000FC0001F80001F80003F00003F00007E0000FC0000FC0001F80001F80003F00003F00007E00007E0000FC0000FC0001F80003F00003F00007E00007E0000FC0000FC0001F80001F80003F00007E00007E0000FC0000",
            "% 102 1E00603F00E07F00C06380C0E18180E18180C18380C1C300C1C300C18700E18600E18600638C007F0C003F1C001C18000018780038FC0030FE0031C600618700618700E38300C38300C3830183830181870181870301C60301FE0700FC060078"
        };

        // az za daty, staticka pole se plni v poradi, v jakem jsou napsana
        private static readonly List<Template> Templates = Load();
    }
}
