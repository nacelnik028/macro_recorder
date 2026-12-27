using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Makra.Testy
{
    /// <summary>Misto skutecne mysi a klavesnice si jen zapisuje, co by se stalo.</summary>
    internal sealed class FakeInput : IInputSink
    {
        private readonly object _lock = new object();
        private readonly List<string> _log = new List<string>();
        public volatile bool Held;
        public int ReleasedModifiers;
        public Action OnEvent;

        private void Add(string s)
        {
            lock (_lock) _log.Add(s);
            var h = OnEvent;
            if (h != null) h();
        }

        public string Log { get { lock (_lock) return string.Join(" ", _log); } }
        public int Count(string s) { lock (_lock) return _log.Count(x => x == s); }

        public void MoveSmooth(int x, int y) { Add("m" + x + "," + y); }
        public void MoveExact(int x, int y) { Add("@" + x + "," + y); }
        public void MoveBy(int dx, int dy) { Add("r" + dx + "," + dy); }
        public void Button(int b, bool down) { Add("b" + b + (down ? "↓" : "↑")); }
        public void Wheel(int delta, bool horizontal) { Add("w" + delta); }
        public void Key(int vk, int scan, bool ext, bool down) { Add(vk.ToString("X2") + (down ? "↓" : "↑")); }
        public void Char(char c) { Add("'" + c); }
        public bool ModifiersHeld { get { return Held; } }
        public void ReleaseModifiers() { ReleasedModifiers++; Held = false; }
    }

    /// <summary>Obrazovka, na ktere je to, co test rekne. Parametr = kolikaty je to dotaz.</summary>
    internal sealed class FakeScreen : IScreen
    {
        public Func<int, bool?> Answer = n => true;
        public Func<int, int?> Number = n => null;
        public Func<int, double?> Match = n => null;
        public volatile string Front = "hra";
        public int Asked, NumberAsked, MatchAsked;

        public bool? Contains(int x, int y, int w, int h, int color, int tolerance) { return Answer(Interlocked.Increment(ref Asked)); }
        public int? ReadNumber(int x, int y, int w, int h) { return Number(Interlocked.Increment(ref NumberAsked)); }
        public double? Similarity(int x, int y, int w, int h, ImagePattern pattern) { return Match(Interlocked.Increment(ref MatchAsked)); }
        public string FrontApp() { return Front; }
    }

    /// <summary>Jedno prehravani nanecisto.</summary>
    internal sealed class Session
    {
        public readonly FakeInput Input = new FakeInput();
        public readonly FakeScreen Screen = new FakeScreen();
        public readonly Player Player;
        public readonly List<string> Trace = new List<string>();
        public PlayResult Result;
        public string OnlyIn;
        public long Ms;
        private readonly ManualResetEvent _done = new ManualResetEvent(false);
        private readonly Stopwatch _sw = new Stopwatch();

        public Session()
        {
            Player = new Player(Input, Screen);
            Player.Traced += s => { lock (Trace) Trace.Add(s); };
            Player.Finished += r => { Result = r; Ms = _sw.ElapsedMilliseconds; _done.Set(); };
        }

        public Session Start(int repeat, int pause, double speed, params MacroAction[] a)
        {
            _sw.Start();
            Player.Start(new PlayRequest { Actions = a.ToList(), Repeat = repeat, RepeatPause = pause, Speed = speed, OnlyIn = OnlyIn });
            return this;
        }

        public Session Wait()
        {
            Check.True(_done.WaitOne(5000), "přehrávání neskončilo do 5 s");
            return this;
        }
    }

    public static class PlayerTests
    {
        private static MacroAction KeyStep(int vk, int hold = 0) { return new MacroAction { Kind = ActionKind.KeyPress, Vk = vk, Hold = hold }; }
        private static MacroAction Pause(int ms) { return new MacroAction { Kind = ActionKind.Wait, Delay = ms }; }

        private static void Near(long expected, long actual, int tolerance, string what)
        {
            Check.True(Math.Abs(expected - actual) <= tolerance, what + ": čekal jsem kolem " + expected + " ms, bylo " + actual + " ms");
        }

        [Test]
        public static void Nahodna_pauza_je_pokazde_jina_ale_v_mezich()
        {
            var s = new Session();
            var times = new List<long>();
            var sw = Stopwatch.StartNew();
            s.Player.StepStarted += (rep, i) => { if (i == 1) lock (times) times.Add(sw.ElapsedMilliseconds); };
            // mezi dvema druhymi kroky probehne prave jedna nahodna pauza
            s.Start(9, 0, 1, new MacroAction { Kind = ActionKind.Wait, Delay = 60, DelayRandom = 200 }, new MacroAction { Kind = ActionKind.Label, Text = "x" }).Wait();
            var gaps = times.Skip(1).Zip(times, (b, a) => b - a).ToList();
            Check.Equal(8, gaps.Count, "počet pauz");
            Check.True(gaps.Min() >= 55 && gaps.Max() <= 320, "meze: " + string.Join(", ", gaps));
            Check.True(gaps.Max() - gaps.Min() >= 15, "pauzy se liší: " + string.Join(", ", gaps));
        }

        [Test]
        public static void Prehraje_kroky_ve_spravnem_poradi()
        {
            var s = new Session().Start(1, 0, 1,
                new MacroAction { Kind = ActionKind.Click, X = 5, Y = 6, Hold = 10 },
                new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x43, Modifiers = Mods.Ctrl | Mods.Shift },
                new MacroAction { Kind = ActionKind.Text, Text = "ě\n" },
                new MacroAction { Kind = ActionKind.Wheel, X = 1, Y = 2, Delta = -240 }).Wait();
            Check.Equal("@5,6 b0↓ b0↑ A2↓ A0↓ 43↓ 43↑ A0↑ A2↑ 'ě 0D↓ 0D↑ @1,2 w-120 w-120", s.Input.Log, "vstupy");
            Check.Equal(PlayOutcome.Finished, s.Result.Outcome, "výsledek");
        }

        [Test]
        public static void Opakuje_zadany_pocet_s_pauzou()
        {
            var s = new Session().Start(3, 100, 4, KeyStep(0x41), Pause(80)).Wait();
            Check.Equal(3, s.Input.Count("41↓"), "počet opakování");
            Near(3 * 20 + 2 * 100, s.Ms, 60, "pauza se rychlostí nemění a po posledním opakování není");
        }

        [Test]
        public static void Neomezene_bezi_do_zastaveni()
        {
            var s = new Session();
            s.Input.OnEvent = () => { if (s.Input.Count("41↓") >= 25) s.Player.Stop(); };
            s.Start(0, 0, 1, KeyStep(0x41), Pause(5)).Wait();
            Check.True(s.Input.Count("41↓") >= 25, "opakovalo se");
            Check.Equal(PlayOutcome.Stopped, s.Result.Outcome, "výsledek");
        }

        [Test]
        public static void Zastaveni_pusti_vsechno_drzene()
        {
            var s = new Session().Start(1, 0, 1,
                new MacroAction { Kind = ActionKind.KeyDown, Vk = 0x57 },
                new MacroAction { Kind = ActionKind.MouseDown, X = 1, Y = 1, Button = 1 },
                Pause(60000));
            Thread.Sleep(100);
            Check.True(s.Player.StopAndWait(1000), "přehrávač skončil včas");
            Check.Equal(1, s.Input.Count("57↑"), "klávesa W");
            Check.Equal(1, s.Input.Count("b1↑"), "pravé tlačítko");
            Check.True(s.Player.StopAndWait(1000), "druhé zastavení nevadí");
        }

        [Test]
        public static void Drzena_klavesa_se_opakuje()
        {
            var a = KeyStep(0x28, 600);
            a.Repeats = 5;
            var s = new Session().Start(1, 0, 1, a).Wait();
            Check.Equal(6, s.Input.Count("28↓"), "stisk + 5 opakování");
            Check.Equal(1, s.Input.Count("28↑"), "uvolnění");
            Near(600, s.Ms, 60, "délka držení");
            Check.Equal(0, KeyRepeat.CountFor(300), "krátký stisk");
            Check.Equal(46, KeyRepeat.CountFor(2005), "2 sekundy");
        }

        private static MacroAction TurnStep(params MovePoint[] p) { return new MacroAction { Kind = ActionKind.Turn, Points = p.ToList() }; }

        [Test]
        public static void Otoceni_kamery_posila_posuny()
        {
            var s = new Session().Start(1, 0, 2, TurnStep(new MovePoint(3, -2, 0), new MovePoint(0, 40, 200))).Wait();
            Check.Equal("r3,-2 r0,40", s.Input.Log, "vstupy");
            Near(100, s.Ms, 60, "rychlost 2x zkrátí čas, ne otočení");
        }

        [Test]
        public static void Behem_otaceni_se_kurzor_neposouva_na_misto()
        {
            // hra drzi kurzor na miste; kazde umisteni by kamerou znovu pohnulo
            var s = new Session().Start(2, 0, 1,
                new MacroAction { Kind = ActionKind.MouseDown, Button = 1, X = 10, Y = 10 },
                TurnStep(new MovePoint(5, 5, 0)),
                new MacroAction { Kind = ActionKind.Wheel, X = 12, Y = 17, Delta = 120 },
                new MacroAction { Kind = ActionKind.Click, X = 12, Y = 17 },
                new MacroAction { Kind = ActionKind.MouseUp, Button = 1, X = 12, Y = 17 },
                new MacroAction { Kind = ActionKind.Click, X = 50, Y = 60 }).Wait();
            const string once = "@10,10 b1↓ r5,5 w120 b0↓ b0↑ b1↑ @50,60 b0↓ b0↑";
            Check.Equal(once + " " + once, s.Input.Log, "vstupy");
        }

        [Test]
        public static void Nedokoncene_otaceni_neovlivni_dalsi_prehrani()
        {
            // nahravka skoncila s drzenym pravym tlacitkem
            var s = new Session().Start(2, 0, 1,
                new MacroAction { Kind = ActionKind.MouseDown, Button = 1, X = 10, Y = 10 },
                TurnStep(new MovePoint(5, 5, 0))).Wait();
            Check.Equal(2, s.Input.Count("@10,10"), "každé opakování začne na svém místě");
        }

        [Test]
        public static void Pocka_az_se_barva_objevi()
        {
            var s = new Session();
            s.Screen.Answer = n => n >= 4;
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitColor, Timeout = 5000, StopOnTimeout = true }, Pause(50), KeyStep(0x41)).Wait();
            Check.Equal(4, s.Screen.Asked, "počet dotazů");
            Check.Equal(1, s.Input.Count("41↓"), "pokračovalo se");
            Check.Equal(PlayOutcome.Finished, s.Result.Outcome, "výsledek");
            Check.True(s.Ms >= 50 + 3 * 15, "další pauza se po čekání nezkrátí, trvalo " + s.Ms);
        }

        [Test]
        public static void Pocka_az_barva_zmizi()
        {
            var s = new Session();
            s.Screen.Answer = n => n == 1 ? true : n == 2 ? (bool?)null : false; // null = obrazovka nejde precist
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitColor, UntilGone = true }).Wait();
            Check.Equal(3, s.Screen.Asked, "nečitelná obrazovka se nepočítá jako zmizení");
        }

        [Test]
        public static void Barva_se_neobjevi_vcas()
        {
            var stop = new Session();
            stop.Screen.Answer = n => false;
            stop.Start(1, 0, 1, KeyStep(0x42), new MacroAction { Kind = ActionKind.WaitColor, Timeout = 150, StopOnTimeout = true }, KeyStep(0x41)).Wait();
            Check.Equal(PlayOutcome.Timeout, stop.Result.Outcome, "výsledek");
            Check.Equal(1, stop.Result.Step, "krok");
            Check.Equal(0, stop.Input.Count("41↓"), "další krok se neprovede");
            Near(150, stop.Ms, 80, "doba čekání");

            var go = new Session();
            go.Screen.Answer = n => false;
            go.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitColor, Timeout = 100 }, KeyStep(0x41)).Wait();
            Check.Equal(1, go.Input.Count("41↓"), "pokračuje dál");
        }

        [Test]
        public static void Cekani_na_barvu_jde_zastavit()
        {
            var s = new Session();
            s.Screen.Answer = n => false;
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitColor });
            Thread.Sleep(80);
            Check.True(s.Player.StopAndWait(500), "skončí hned");
            Check.Equal(PlayOutcome.Stopped, s.Wait().Result.Outcome, "výsledek");
        }

        [Test]
        public static void Zacne_az_uzivatel_pusti_Ctrl()
        {
            var s = new Session();
            s.Input.Held = true;
            s.Start(1, 0, 1, KeyStep(0x41));
            Thread.Sleep(150);
            Check.Equal("", s.Input.Log, "čeká na uvolnění");
            s.Input.Held = false;
            s.Wait();
            Check.Equal(0, s.Input.ReleasedModifiers, "nic se nepouští násilím");
            Check.Equal(1, s.Input.Count("41↓"), "pak se přehraje");
        }

        [Test]
        public static void Po_uspani_pocitace_makro_nedohani_cas()
        {
            var s = new Session();
            bool slept = false;
            s.Input.OnEvent = () => { if (!slept) { slept = true; Thread.Sleep(700); } };
            s.Start(1, 0, 1, KeyStep(0x41), Pause(100), KeyStep(0x42), Pause(100), KeyStep(0x43)).Wait();
            Check.True(s.Ms >= 850, "pauzy po výpadku zůstaly, trvalo " + s.Ms);
        }

        [Test]
        public static void Hned_po_skonceni_jde_spustit_znovu()
        {
            var input = new FakeInput();
            var p = new Player(input, new FakeScreen());
            var done = new ManualResetEvent(false);
            int runs = 0;
            var req = new PlayRequest { Actions = new List<MacroAction> { KeyStep(0x41) }, Repeat = 1, Speed = 1 };
            p.Finished += r => { if (++runs < 3) Check.True(p.Start(req), "start"); else done.Set(); };
            p.Start(req);
            Check.True(done.WaitOne(3000), "třikrát po sobě");
        }
    }

    public static class ScreenColorTests
    {
        [Test]
        public static void Shoda_barvy_s_toleranci()
        {
            Check.True(ScreenColor.Matches(0xFF8000, 0xFF8000, 0), "stejná");
            Check.True(!ScreenColor.Matches(0xFF8000, 0xFF8001, 0), "přesná shoda je přesná");
            Check.True(ScreenColor.Matches(0xF08010, 0xFF8000, 16), "podobná");
            Check.True(!ScreenColor.Matches(0xEE8000, 0xFF8000, 16), "za hranicí");
            Check.True(ScreenColor.Matches(unchecked((int)0xFF123456), 0x123456, 0), "průhlednost se ignoruje");
        }

        [Test]
        public static void Misto_mimo_monitor_nejde_precist()
        {
            Check.True(new ScreenColor().Contains(-90000, -90000, 10, 10, 0, 255) == null, "mimo obrazovku");
            Check.True(ScreenColor.PixelAt(-90000, -90000) == null, "bod mimo obrazovku");
        }

        [Test]
        public static void Zapis_barvy()
        {
            int c;
            Check.True(ScreenColor.TryParse("#ff8000", out c) && c == 0xFF8000, "s křížkem");
            Check.True(ScreenColor.TryParse(" FF8000 ", out c) && c == 0xFF8000, "bez křížku");
            Check.True(ScreenColor.TryParse("#f80", out c) && c == 0xFF8800, "zkrácená");
            foreach (string bad in new[] { "", "#12", "#GGGGGG", "červená", "#1234567" })
                Check.True(!ScreenColor.TryParse(bad, out c), "„" + bad + "“ není barva");
        }
    }
}
