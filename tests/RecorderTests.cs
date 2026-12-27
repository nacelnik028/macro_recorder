using System;
using System.Collections.Generic;
using System.Linq;

namespace Makra.Testy
{
    /// <summary>Sklada surovou nahravku: cas je v ms od zacatku.</summary>
    internal sealed class Tape
    {
        public readonly List<RawEvent> Events = new List<RawEvent>();

        private Tape Add(double t, int type, int vk, int x, int y, int button)
        {
            Events.Add(new RawEvent { Time = t, Type = type, Vk = vk, X = x, Y = y, Button = button, Scan = vk == 0 ? 0 : KeyNames.ScanFor(vk) });
            return this;
        }

        public Tape Down(double t, int vk) { return Add(t, RawEvent.KeyDown, vk, 0, 0, 0); }
        public Tape Up(double t, int vk) { return Add(t, RawEvent.KeyUp, vk, 0, 0, 0); }
        public Tape Tap(double t, int vk, double hold = 40) { return Down(t, vk).Up(t + hold, vk); }
        public Tape Move(double t, int x, int y) { return Add(t, RawEvent.Move, 0, x, y, 0); }
        public Tape Press(double t, int x, int y) { return Add(t, RawEvent.Down, 0, x, y, 0); }
        public Tape Release(double t, int x, int y) { return Add(t, RawEvent.Up, 0, x, y, 0); }

        public Tape PressRight(double t, int x, int y) { return Add(t, RawEvent.Down, 0, x, y, 1); }
        public Tape ReleaseRight(double t, int x, int y) { return Add(t, RawEvent.Up, 0, x, y, 1); }
        public Tape Wheel(double t, int x, int y) { return Add(t, RawEvent.Wheel, 0, x, y, 0); }
        public Tape Turn(double t, int dx, int dy) { return Add(t, RawEvent.Turn, 0, dx, dy, 0); }

        /// <summary>Hra drzi kurzor na miste: hook vidi jen poskoceni kolem nej, mys se ale posouva dal.</summary>
        public Tape LockedTurn(double from, double to, int dx, int dy)
        {
            for (double t = from; t < to; t += 5) Move(t, 1949 + dx, 902 + dy).Turn(t, dx, dy);
            return this;
        }

        public List<MacroAction> Build(bool merge = true)
        {
            var sorted = Events.OrderBy(e => e.Time).ToList();
            return Recorder.Compact(sorted, false, merge, new FakeMap());
        }
    }

    /// <summary>Jednoducha ceska klavesnice: pismena, 2 = ě, ˇ jako mrtva klavesa, AltGr+V = @.</summary>
    internal sealed class FakeMap : ICharMap
    {
        private bool _dead;
        public void Reset() { _dead = false; }
        public string Translate(RawEvent e, bool shift, bool altGr)
        {
            string s = null;
            if (altGr) return e.Vk == 0x56 ? "@" : null;
            if (e.Vk >= 0x41 && e.Vk <= 0x5A) s = ((char)(shift ? e.Vk : e.Vk + 32)).ToString();
            else if (e.Vk == 0x32) s = shift ? "2" : "ě";
            else if (e.Vk == 0x20) s = " ";
            else if (e.Vk == 0xBF) { _dead = true; return ""; }
            if (s != null && _dead) { _dead = false; return s == "c" ? "č" : "ˇ" + s; }
            return s;
        }
    }

    public static class RecorderTests
    {
        private const int Ctrl = 0xA2, Shift = 0xA0, Alt = 0xA4, AltGr = 0xA5, Win = 0x5B, Enter = 0x0D, Tab = 0x09, Down = 0x28;
        private const int A = 0x41, C = 0x43, D = 0x44, H = 0x48, J = 0x4A, O = 0x4F, V = 0x56, W = 0x57;

        private static string Show(IEnumerable<MacroAction> a)
        {
            return string.Join(" | ", a.Select(x =>
                x.Kind == ActionKind.Text ? "„" + x.Text + "“" :
                x.IsKey ? (x.Kind == ActionKind.KeyDown ? "↓" : x.Kind == ActionKind.KeyUp ? "↑" : "") + KeyNames.Combo(x.Modifiers, x.Vk, 0, false) :
                x.Kind == ActionKind.Turn ? "otočení" : x.Kind == ActionKind.Move ? "pohyb" : x.Kind == ActionKind.Click ? "klik" : x.Kind.ToString()));
        }

        private static long Length(IEnumerable<MacroAction> a) { return a.Sum(x => x.TotalMs); }

        [Test]
        public static void Rychle_psani_je_jeden_text()
        {
            var a = new Tape().Down(0, A).Down(60, H).Up(80, A).Down(120, O).Up(140, H).Down(190, J).Up(205, O).Up(265, J).Build();
            Check.Equal("„ahoj“", Show(a), "kroky");
            Check.True(Math.Abs(a[0].TotalMs - 253) < 30, "tempo psaní zůstává, trvá " + a[0].TotalMs);
        }

        [Test]
        public static void Shift_hacky_a_zavinac()
        {
            var a = new Tape().Down(0, Shift).Down(50, A).Up(90, A).Up(110, Shift).Tap(200, H)
                .Tap(300, 0xBF).Tap(400, C).Down(500, AltGr).Tap(550, V).Up(620, AltGr).Tap(700, 0x32).Build();
            Check.Equal("„Ahč@ě“", Show(a), "kroky");
        }

        [Test]
        public static void Enter_a_sipky_jsou_zvlast()
        {
            var a = new Tape().Tap(0, A).Tap(100, H).Down(200, O).Down(230, Enter).Up(240, O).Up(270, Enter).Tap(400, J).Tap(500, A).Tap(600, Down).Build();
            Check.Equal("„aho“ | Enter | „ja“ | ↓", Show(a), "kroky");
        }

        [Test]
        public static void Dlouha_odmlka_rozdeli_text()
        {
            var a = new Tape().Tap(0, A).Tap(100, H).Tap(3000, O).Tap(3100, J).Build();
            Check.Equal("„ah“ | „oj“", Show(a), "kroky");
            Check.True(Math.Abs(a[1].Delay - 2850) < 100, "odmlka zůstane, je " + a[1].Delay);
        }

        [Test]
        public static void Jedna_klavesa_zustane_klavesou()
        {
            Check.Equal("A", Show(new Tape().Tap(0, A).Build()), "písmeno");
            Check.Equal("Shift + A", Show(new Tape().Down(0, Shift).Tap(40, A).Up(100, Shift).Build()), "se Shiftem");
            Check.Equal("„@“", Show(new Tape().Down(0, AltGr).Tap(40, V).Up(100, AltGr).Build()), "zavináč");
            Check.Equal("Mezerník | Mezerník", Show(new Tape().Tap(0, 0x20).Tap(200, 0x20).Build()), "jen mezery");
            Check.Equal("Win", Show(new Tape().Tap(0, Win).Build()), "samotný Win");
        }

        [Test]
        public static void Zkratka_je_jeden_krok()
        {
            Check.Equal("Ctrl + C", Show(new Tape().Down(0, Ctrl).Down(80, C).Up(140, C).Up(180, Ctrl).Build()), "běžně");
            Check.Equal("Ctrl + C", Show(new Tape().Down(0, Ctrl).Down(80, C).Up(140, Ctrl).Up(180, C).Build()), "Ctrl puštěný dřív");
            Check.Equal("Ctrl + Shift + V", Show(new Tape().Down(0, Ctrl).Down(20, Shift).Tap(80, V).Up(180, Shift).Up(190, Ctrl).Build()), "tři klávesy");
            Check.Equal("Ctrl + C | Ctrl + V", Show(new Tape().Down(0, Ctrl).Tap(80, C).Tap(200, V).Up(300, Ctrl).Build()), "dvě za sebou");
            Check.Equal("Ctrl + C", Show(new Tape().Down(0, Ctrl).Down(500, Ctrl).Down(533, Ctrl).Tap(560, C).Up(700, Ctrl).Build()), "Ctrl s opakováním");
        }

        [Test]
        public static void Alt_Tab_Tab_se_nerozdeli()
        {
            var a = new Tape().Down(0, Alt).Tap(80, Tab).Tap(200, Tab).Up(400, Alt).Build();
            Check.Equal("↓Alt | Tab | Tab | ↑Alt", Show(a), "dvě okna zpět");
            Check.Equal("Alt + Tab", Show(new Tape().Down(0, Alt).Tap(80, Tab).Up(200, Alt).Build()), "jednou");
        }

        [Test]
        public static void Drzena_klavesa_je_jeden_krok()
        {
            var t = new Tape().Down(0, Down);
            for (int i = 0; i < 46; i++) t.Down(500 + i * 33, Down);
            var a = t.Up(2005, Down).Build();
            Check.Equal(1, a.Count, "počet kroků");
            Check.Equal(2005, a[0].Hold, "délka držení");
            Check.Equal(46, a[0].Repeats, "počet opakování");
        }

        [Test]
        public static void Drzene_pismeno_neni_text()
        {
            var t = new Tape().Tap(0, A).Tap(100, H);
            t.Down(300, W);
            for (int i = 0; i < 10; i++) t.Down(800 + i * 33, W);
            var a = t.Up(1200, W).Build();
            Check.Equal("„ah“ | W", Show(a), "kroky");
            Check.Equal(10, a[1].Repeats, "opakování");
        }

        [Test]
        public static void Hra_drzeni_vice_klaves_zustane_rozepsane()
        {
            var t = new Tape().Down(0, W);
            for (int i = 0; i < 5; i++) t.Down(500 + i * 33, W);
            var a = t.Down(700, D).Up(900, D).Up(1000, W).Build();
            Check.Equal("↓W | D | ↑W", Show(a), "kroky");
            Check.Equal(1000L, Length(a), "celková délka");
        }

        [Test]
        public static void Vypnute_spojovani_psani()
        {
            var a = new Tape().Down(0, W).Down(60, D).Up(80, W).Up(120, D).Build(false);
            Check.Equal("↓W | ↓D | ↑W | ↑D", Show(a), "překryté klávesy");
            Check.Equal("A | H", Show(new Tape().Tap(0, A).Tap(100, H).Build(false)), "psaní");
            Check.Equal("Ctrl + C", Show(new Tape().Down(0, Ctrl).Tap(80, C).Up(200, Ctrl).Build(false)), "zkratka");
            Check.Equal("↓Shift | W | D | ↑Shift", Show(new Tape().Down(0, Shift).Tap(80, W).Tap(200, D).Up(300, Shift).Build(false)), "sprint ve hře");
        }

        [Test]
        public static void Ctrl_pres_kliky_zustane()
        {
            var a = new Tape().Down(0, Ctrl).Press(100, 5, 5).Release(150, 5, 5).Press(300, 50, 90).Release(350, 50, 90).Up(400, Ctrl).Build();
            Check.Equal("↓Ctrl | klik | klik | ↑Ctrl", Show(a), "kroky");
            Check.Equal(400L, Length(a), "celková délka");
        }

        [Test]
        public static void Zastaveni_zkratkou_nenecha_viset_Ctrl()
        {
            var a = new Tape().Press(100, 5, 5).Release(150, 5, 5).Down(500, Ctrl).Down(550, Shift).Build();
            Check.Equal("klik", Show(a), "na konci");
            var b = new Tape().Up(20, Ctrl).Up(30, 0x78).Press(100, 5, 5).Release(150, 5, 5).Build();
            Check.Equal("klik", Show(b), "na začátku");
        }

        [Test]
        public static void Ctrl_drzeny_pres_klik_az_do_konce_nahravky()
        {
            var a = new Tape().Down(0, Ctrl).Press(100, 5, 5).Release(150, 5, 5).Build();
            Check.Equal("↓Ctrl | klik | ↑Ctrl", Show(a), "kroky");
        }

        [Test]
        public static void Klavesa_drzena_pri_zastaveni_ma_delku()
        {
            var t = new Tape().Down(0, W);
            for (int i = 0; i < 10; i++) t.Down(500 + i * 33, W);
            var a = t.Build();
            Check.Equal("W", Show(a), "kroky");
            Check.Equal(797, a[0].Hold, "délka");
        }

        [Test]
        public static void Chveni_mysi_psani_nerozdeli()
        {
            var a = new Tape().Tap(0, A).Move(50, 100, 100).Tap(100, H).Move(120, 101, 100).Move(160, 102, 101).Tap(200, O).Build();
            Check.Equal("„aho“", Show(a), "kroky");
        }

        [Test]
        public static void Pohyb_a_klik_jako_driv()
        {
            var t = new Tape();
            for (int i = 0; i <= 30; i++) t.Move(i * 10, 400 + i * 8, 300 + i * 4);
            var a = t.Press(360, 640, 420).Release(430, 640, 420).Build();
            Check.Equal("pohyb | klik", Show(a), "kroky");
            Check.Equal(70, a[1].Hold, "držení");
            Check.Equal(430L, Length(a), "délka");
        }

        [Test]
        public static void Delka_nahravky_se_nemeni()
        {
            var a = new Tape().Press(0, 5, 5).Release(50, 5, 5).Tap(500, A).Tap(600, H).Tap(700, O).Tap(800, J)
                .Tap(1500, Enter).Press(4000, 9, 9).Release(4060, 9, 9).Build();
            Check.True(Math.Abs(Length(a) - 4060) <= 5, "délka " + Length(a));
        }

        private static string TurnSum(IEnumerable<MacroAction> a)
        {
            var p = a.Where(x => x.Kind == ActionKind.Turn).SelectMany(x => x.Points).ToList();
            return p.Sum(x => x.X) + "," + p.Sum(x => x.Y);
        }

        [Test]
        public static void Otoceni_kamery_se_nahraje_jako_posun()
        {
            var a = new Tape().PressRight(0, 1950, 895).LockedTurn(10, 510, 1, 6).ReleaseRight(600, 1949, 902).Build();
            Check.Equal("MouseDown | otočení | MouseUp", Show(a), "kroky");
            Check.Equal("100,600", TurnSum(a), "celkové otočení");
            Check.True(Math.Abs(Length(a) - 600) <= 5, "délka " + Length(a));
        }

        [Test]
        public static void Tazeni_s_volnym_kurzorem_zustane_pohybem()
        {
            var t = new Tape().PressRight(0, 100, 200);
            for (int i = 1; i <= 50; i++) t.Move(i * 10, 100 + i * 5, 200).Turn(i * 10, 5, 0);
            Check.Equal("MouseDown | pohyb | MouseUp", Show(t.ReleaseRight(600, 350, 200).Build()), "kroky");
        }

        [Test]
        public static void Otoceni_kamery_i_bez_nahravani_pohybu()
        {
            var t = new Tape().PressRight(0, 1949, 902);
            for (int i = 1; i <= 50; i++) t.Turn(i * 10, 0, 4);
            Check.Equal("MouseDown | otočení | MouseUp", Show(t.ReleaseRight(600, 1949, 902).Build()), "kurzor stál");
            t = new Tape().PressRight(0, 100, 200);
            for (int i = 1; i <= 50; i++) t.Turn(i * 10, 4, 0);
            Check.Equal("MouseDown | MouseUp", Show(t.ReleaseRight(600, 300, 200).Build()), "kurzor odjel");
        }

        [Test]
        public static void Kolecko_a_chuze_behem_otaceni()
        {
            var a = new Tape().PressRight(0, 1949, 902).LockedTurn(10, 100, 0, 5).Wheel(110, 1949, 902)
                .LockedTurn(120, 200, 0, 5).Down(210, W).LockedTurn(220, 300, 2, 0).Up(310, W).ReleaseRight(320, 1949, 902).Build(false);
            Check.Equal("MouseDown | otočení | Wheel | otočení | ↓W | otočení | ↑W | MouseUp", Show(a), "kroky");
            Check.Equal("32,170", TurnSum(a), "celkové otočení");
        }

        [Test]
        public static void Pravy_klik_s_chvenim_neni_otoceni()
        {
            var a = new Tape().PressRight(0, 100, 100).Move(20, 101, 100).Turn(20, 1, 0).Move(40, 101, 102).Turn(40, 0, 2)
                .ReleaseRight(80, 101, 102).Build();
            Check.Equal("klik", Show(a), "kroky");
        }

        [Test]
        public static void Otaceni_do_konce_nahravky_se_neztrati()
        {
            var a = new Tape().PressRight(0, 1949, 902).LockedTurn(10, 210, 0, 3).Build();
            Check.Equal("MouseDown | otočení", Show(a), "kroky");
        }

        [Test]
        public static void Rychla_mys_nezahlti_makro()
        {
            var t = new Tape().PressRight(0, 1949, 902);
            for (int i = 0; i < 2000; i++) t.Turn(1 + i, 1, -1);
            var a = t.ReleaseRight(2100, 1949, 902).Build();
            Check.Equal("2000,-2000", TurnSum(a), "ani kousek se neztratí");
            Check.True(a[1].Points.Count <= 502, "bodů je " + a[1].Points.Count);
        }

        [Test]
        public static void Skutecna_klavesnice_cte_pismena()
        {
            var map = new KeyboardCharMap();
            var e = new RawEvent { Type = RawEvent.KeyDown, Vk = A, Scan = KeyNames.ScanFor(A), Layout = Native.GetKeyboardLayout(0) };
            map.Reset();
            Check.Equal("a", map.Translate(e, false, false), "a");
            Check.Equal("A", map.Translate(e, true, false), "Shift");
            e.Caps = true;
            Check.Equal("A", map.Translate(e, false, false), "Caps Lock");
            var enter = new RawEvent { Vk = Enter, Scan = 0x1C, Layout = e.Layout };
            Check.True(map.Translate(enter, false, false) == null, "Enter není znak");
        }

        [Test]
        public static void Skutecna_ceska_klavesnice_sklada_hacky()
        {
            IntPtr cz = Native.InstalledLayout(0x0405);
            if (cz == IntPtr.Zero) { Console.WriteLine("         (česká klávesnice není v systému, přeskočeno)"); return; }
            var map = new KeyboardCharMap();
            map.Reset();
            Func<int, bool, string> key = (scan, shift) => map.Translate(new RawEvent
            {
                Scan = scan, Vk = (int)Native.MapVirtualKeyEx((uint)scan, 1, cz), Layout = cz
            }, shift, false);
            Check.Equal("ě", key(0x03, false), "klávesa 2");
            Check.Equal("", key(0x0D, true), "ˇ čeká na písmeno");
            Check.Equal("ď", key(0x20, false), "ˇ + d");
            Check.Equal("d", key(0x20, false), "další d už bez háčku");
        }
    }
}
