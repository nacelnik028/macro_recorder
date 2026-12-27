using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Makra.Testy
{
    /// <summary>Krok Srovnat polohu: postava chodi po mape a mapa se podle toho na obrazovce posouva.</summary>
    public static class AlignTests
    {
        /// <summary>Hra, ve ktere jde chodit. DX, DY = o kolik bodu je mapa mimo misto z predlohy.</summary>
        private sealed class Walk : IInputSink, IScreen, IImageFinder
        {
            private readonly object _lock = new object();
            private readonly Stopwatch _sw = Stopwatch.StartNew();
            private readonly HashSet<int> _down = new HashSet<int>();
            private double _last;
            public double DX, DY, Speed = 0.65;
            public bool Blocked, Hidden, Switch;
            public int Presses;
            public volatile string Front = "hra";

            private void Tick()
            {
                double now = _sw.Elapsed.TotalMilliseconds, d = (now - _last) * Speed;
                _last = now;
                if (Blocked) return;
                if (_down.Contains('D')) DX -= d;
                if (_down.Contains('A')) DX += d;
                if (_down.Contains('S')) DY -= d;
                if (_down.Contains('W')) DY += d;
            }

            public void Key(int vk, int scan, bool ext, bool down)
            {
                lock (_lock)
                {
                    Tick();
                    if (down) { _down.Add(vk); Presses++; if (Switch) { Switch = false; Front = "jinde"; } }
                    else _down.Remove(vk);
                }
            }

            public int Held { get { lock (_lock) return _down.Count; } }

            public ImageShift Locate(int x, int y, int w, int h, int range, ImagePattern pattern)
            {
                lock (_lock)
                {
                    Tick();
                    if (Hidden) return new ImageShift { X = 200, Y = 200, Match = 20 };
                    return new ImageShift { X = (int)Math.Round(DX), Y = (int)Math.Round(DY), Match = 90 };
                }
            }

            public string FrontApp() { return Front; }
            public void MoveSmooth(int x, int y) { }
            public void MoveExact(int x, int y) { }
            public void MoveBy(int dx, int dy) { }
            public void Button(int b, bool down) { }
            public void Wheel(int delta, bool horizontal) { }
            public void Char(char c) { }
            public bool ModifiersHeld { get { return false; } }
            public void ReleaseModifiers() { }
            public bool? Contains(int x, int y, int w, int h, int color, int tolerance) { return false; }
            public int? ReadNumber(int x, int y, int w, int h) { return null; }
            public double? Similarity(int x, int y, int w, int h, ImagePattern pattern) { return null; }
        }

        private static readonly string Pattern = ImagePattern.FromPixels(new[] { 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF }, 2, 2).ToString();

        private static MacroAction Step(int timeout)
        {
            return new MacroAction
            {
                Kind = ActionKind.Align, X = 100, Y = 100, AreaWidth = 400, AreaHeight = 300, Image = Pattern,
                Match = 60, Tolerance = 10, Timeout = timeout, StopOnTimeout = true
            };
        }

        private static PlayResult Play(Walk g, string onlyIn, params MacroAction[] steps)
        {
            PlayResult result = null;
            var p = new Player(g, g);
            p.Finished += r => result = r;
            p.Start(new PlayRequest { Actions = new List<MacroAction>(steps), OnlyIn = onlyIn });
            var sw = Stopwatch.StartNew();
            while (result == null)
            {
                Check.True(sw.ElapsedMilliseconds < 15000, "srovnávání neskončilo");
                if (g.Front == "jinde" && g.Held == 0) g.Front = "hra";
                System.Threading.Thread.Sleep(10);
            }
            Check.Equal(0, g.Held, "po skončení nic nezůstane stisknuté");
            return result;
        }

        private static void Arrives(Walk g, string what)
        {
            var r = Play(g, null, Step(12000));
            Check.Equal(PlayOutcome.Finished, r.Outcome, what + ": výsledek (" + r.Error + ")");
            Check.True(Math.Abs(g.DX) <= 20 && Math.Abs(g.DY) <= 20, what + ": zbylo " + (int)g.DX + ", " + (int)g.DY);
        }

        [Test]
        public static void Dojde_na_misto_ze_vsech_stran()
        {
            Arrives(new Walk { DX = 180, DY = -120 }, "mapa vpravo nahoře");
            Arrives(new Walk { DX = -90, DY = 240 }, "mapa vlevo dole");
        }

        [Test]
        public static void Nauci_se_rychlost_chuze()
        {
            Arrives(new Walk { DX = 200, DY = 60, Speed = 1.3 }, "rychlá postava");
            Arrives(new Walk { DX = -150, Speed = 0.2 }, "pomalá postava");
        }

        [Test]
        public static void Na_miste_se_nehne()
        {
            var g = new Walk { DX = 4, DY = -7 };
            Arrives(g, "už stojí");
            Check.Equal(0, g.Presses, "počet stisků");
        }

        [Test]
        public static void Bez_obrazku_nikam_nejde()
        {
            var g = new Walk { DX = 200, Hidden = true };
            var r = Play(g, null, Step(700));
            Check.Equal(PlayOutcome.Timeout, r.Outcome, "výsledek");
            Check.True(r.Error.Contains("20"), "řekne shodu: " + r.Error);
            Check.Equal(0, g.Presses, "počet stisků");
        }

        [Test]
        public static void Zablokovana_postava_skonci_vcas()
        {
            var r = Play(new Walk { DX = 200, Blocked = true }, null, Step(1500));
            Check.Equal(PlayOutcome.Timeout, r.Outcome, "výsledek");
            Check.True(r.Error.Contains("200"), "řekne, kolik chybí: " + r.Error);
        }

        [Test]
        public static void Prepnuti_okna_pusti_klavesu_a_pak_se_dojde()
        {
            var g = new Walk { DX = 250, Switch = true };
            var r = Play(g, "hra", Step(12000));
            Check.Equal(PlayOutcome.Finished, r.Outcome, "výsledek (" + r.Error + ")");
            Check.True(Math.Abs(g.DX) <= 20, "zbylo " + (int)g.DX);
        }

        [Test]
        public static void Srovnani_skoci_na_znacku_a_chce_obrazek()
        {
            var a = Step(500);
            a.Then = "ano";
            a.Else = "ne";
            var g = new Walk { DX = 200, Hidden = true };
            Func<string, MacroAction> label = t => new MacroAction { Kind = ActionKind.Label, Text = t };
            var key = new MacroAction { Kind = ActionKind.KeyPress, Vk = 'Q' };
            var jump = new MacroAction { Kind = ActionKind.Jump, Then = "konec" };
            Play(g, null, a, label("ano"), key, jump, label("ne"), label("konec"));
            Check.Equal(0, g.Presses, "nenašel, jde na „ne“");
            g = new Walk();
            Play(g, null, a, label("ano"), key, jump, label("ne"), label("konec"));
            Check.Equal(1, g.Presses, "našel, jde na „ano“");

            var bad = Step(500);
            bad.Image = "nic";
            Check.Equal(PlayOutcome.Failed, Play(new Walk(), null, bad).Outcome, "bez obrázku nejde začít");
        }
    }
}
