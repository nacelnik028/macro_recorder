using System;
using System.Collections.Generic;
using System.Linq;

namespace Makra.Testy
{
    public static class HotkeyTests
    {
        private const int F9 = 0x78, F10 = 0x79, Esc = 0x1B, One = 0x31;

        private static HotkeyEngine Engine()
        {
            var e = new HotkeyEngine();
            e.SetBindings(new[]
            {
                new HotkeyBinding(HotkeyKind.Record, new HotkeyDef(F9, Mods.None)),
                new HotkeyBinding(HotkeyKind.Play, new HotkeyDef(F10, Mods.None)),
                new HotkeyBinding(HotkeyKind.Stop, new HotkeyDef(Esc, Mods.None)),
                new HotkeyBinding(HotkeyKind.Macro, new HotkeyDef(One, Mods.Ctrl | Mods.Alt), "m1"),
                new HotkeyBinding(HotkeyKind.Macro, new HotkeyDef(One, Mods.Ctrl), "m2")
            });
            return e;
        }

        /// <summary>Co se spustilo: "-" klavesa patri programum, "x" jen pohlcena.</summary>
        private static string Press(HotkeyEngine e, int vk, Mods held)
        {
            HotkeyBinding b;
            bool swallowed = e.OnKey(vk, true, held, out b);
            if (b != null) return b.Kind + (b.MacroId ?? "");
            return swallowed ? "x" : "-";
        }

        private static bool Release(HotkeyEngine e, int vk)
        {
            HotkeyBinding b;
            return e.OnKey(vk, false, Mods.None, out b);
        }

        [Test]
        public static void Jen_presna_kombinace()
        {
            var e = Engine();
            Check.Equal("Record", Press(e, F9, Mods.None), "F9");
            Check.Equal("x", Press(e, F9, Mods.None), "držená F9 se nespustí znovu");
            Check.True(Release(e, F9), "uvolnění se programům nepošle");
            Check.True(!Release(e, F9), "druhé uvolnění už není naše");
            Check.Equal("-", Press(e, F9, Mods.Ctrl), "Ctrl+F9 patří programu");
            Check.Equal("-", Press(e, F10, Mods.Shift), "Shift+F10 patří programu");
            Check.Equal("Macrom1", Press(e, One, Mods.Ctrl | Mods.Alt), "makro 1");
            Release(e, One);
            Check.Equal("Macrom2", Press(e, One, Mods.Ctrl), "makro 2");
            Release(e, One);
            Check.Equal("-", Press(e, One, Mods.None), "samotná 1");
            Check.Equal("-", Press(e, Esc, Mods.None), "Esc mimo přehrávání");
        }

        [Test]
        public static void Zastaveni_funguje_vzdy()
        {
            var e = Engine();
            e.Playing = true; e.PlayingMacroId = "m2"; e.Enabled = false;
            Check.Equal("Stop", Press(e, Esc, Mods.None), "Esc i s vypnutými zkratkami");
            Release(e, Esc);
            Check.Equal("Stop", Press(e, Esc, Mods.Ctrl | Mods.Shift), "Esc, když makro drží Ctrl a Shift");
            Release(e, Esc);
            Check.Equal("Stop", Press(e, F10, Mods.None), "F10");
            Release(e, F10);
            Check.Equal("Stop", Press(e, One, Mods.Ctrl), "klávesa právě přehrávaného makra");
            Release(e, One);
            e.PlayingMacroId = "m1";
            Check.Equal("-", Press(e, One, Mods.Ctrl), "klávesa jiného makra nic nedělá");
        }

        [Test]
        public static void Pri_nahravani_funguje_jen_konec_nahravani()
        {
            var e = Engine();
            e.Recording = true; e.Enabled = false;
            Check.Equal("Record", Press(e, F9, Mods.None), "F9");
            Check.Equal("-", Press(e, F10, Mods.None), "F10 se nahraje");
            Check.Equal("-", Press(e, One, Mods.Ctrl), "Ctrl+1 se nahraje");
            Check.Equal("-", Press(e, Esc, Mods.None), "Esc se nahraje");
        }

        [Test]
        public static void Vypnute_a_pozastavene_zkratky()
        {
            var e = Engine();
            e.Enabled = false;
            Check.Equal("-", Press(e, F9, Mods.None), "vypnuté");
            e.Enabled = true; e.Suspended = true;
            Check.Equal("-", Press(e, F10, Mods.None), "otevřený dialog");
            Check.Equal("-", Press(e, One, Mods.Ctrl), "otevřený dialog, makro");
        }

        [Test]
        public static void Pravidla_pro_zkratky()
        {
            Func<int, Mods, bool, bool> ok = (vk, m, stop) => HotkeyRules.Validate(new HotkeyDef(vk, m), stop) == null;
            Check.True(ok(F9, Mods.None, false), "F9");
            Check.True(ok(0x13, Mods.None, false), "Pause");
            Check.True(ok(0x41, Mods.Ctrl | Mods.Alt, false), "Ctrl+Alt+A");
            Check.True(!ok(0x41, Mods.None, false), "samotné A");
            Check.True(!ok(0x41, Mods.Shift, false), "Shift+A je velké písmeno");
            Check.True(!ok(0x0D, Mods.None, false), "Enter");
            Check.True(!ok(0x20, Mods.None, false), "mezerník");
            Check.True(!ok(0xA2, Mods.None, false), "samotný Ctrl");
            Check.True(!ok(0xA2, Mods.None, true), "samotný Ctrl pro zastavení");
            Check.True(!ok(0, Mods.None, false), "nic");
            Check.True(ok(Esc, Mods.None, true), "Esc pro zastavení");
            Check.True(!ok(Esc, Mods.None, false), "Esc pro nahrávání");
            Check.True(HotkeyRules.Validate(null, false) != null, "null");
        }
    }

    public static class StepOpsTests
    {
        private static string Move(string items, int[] selected, int target)
        {
            return new string(StepOps.MoveTo(items.ToList(), selected.ToList(), target).ToArray());
        }

        [Test]
        public static void Presun_kroku()
        {
            Check.Equal("bcdae", Move("abcde", new[] { 0 }, 4), "dolů");
            Check.Equal("eabcd", Move("abcde", new[] { 4 }, 0), "na začátek");
            Check.Equal("bcdea", Move("abcde", new[] { 0 }, 5), "na konec");
            Check.Equal("abcde", Move("abcde", new[] { 2 }, 2), "na stejné místo");
            Check.Equal("abcde", Move("abcde", new[] { 2 }, 3), "těsně za sebe");
            Check.Equal("baced", Move("abcde", new[] { 0, 2, 4 }, 3), "víc kroků najednou");
        }

        private static List<MacroAction> Steps(params int[] delays)
        {
            return delays.Select(d => new MacroAction { Kind = ActionKind.Wait, Delay = d }).ToList();
        }

        private static string Show(IEnumerable<MacroAction> a) { return string.Join(",", a.Select(x => x.Delay)); }

        [Test]
        public static void Zpet_a_znovu()
        {
            var h = new History();
            Check.True(h.Undo(Steps(1)) == null, "není co vrátit");
            h.Push(Steps(1));
            h.Push(Steps(1, 2));
            var s = h.Undo(Steps(1, 2, 3));
            Check.Equal("1,2", Show(s), "první zpět");
            s = h.Undo(s);
            Check.Equal("1", Show(s), "druhé zpět");
            s = h.Redo(s);
            Check.Equal("1,2", Show(s), "znovu");
            s = h.Redo(s);
            Check.Equal("1,2,3", Show(s), "znovu podruhé");
            Check.True(h.Redo(s) == null, "není co opakovat");
            s = h.Undo(s);
            h.Push(s);
            Check.True(h.Redo(Steps(9)) == null, "nová úprava zahodí budoucnost");
        }

        [Test]
        public static void Historie_neprerusta_a_neni_sdilena()
        {
            var h = new History();
            for (int i = 0; i < 200; i++) h.Push(Steps(i));
            int n = 0;
            var s = Steps(200);
            for (var x = h.Undo(s); x != null; x = h.Undo(s)) { s = x; n++; }
            Check.Equal(History.Limit, n, "počet kroků zpět");
            var a = Steps(5);
            h.Clear();
            h.Push(a);
            a[0].Delay = 99;
            Check.Equal("5", Show(h.Undo(a)), "pozdější změna historii nepřepíše");
        }

        [Test]
        public static void Kroky_ve_schrance()
        {
            var a = Steps(5, 6);
            a.Add(new MacroAction { Kind = ActionKind.Text, Text = "ěšč \"x\"" });
            var b = StepClipboard.Parse(StepClipboard.Format(a));
            Check.Equal("5,6,0", Show(b), "kroky");
            Check.Equal("ěšč \"x\"", b[2].Text, "text");
            Check.True(StepClipboard.Parse("nesmysl") == null, "cizí obsah");
            Check.True(StepClipboard.Parse("[]") == null, "prázdný seznam");
            Check.True(StepClipboard.Parse(null) == null, "nic");
        }
    }
}
