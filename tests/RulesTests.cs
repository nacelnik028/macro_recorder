using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace Makra.Testy
{
    /// <summary>Znacky, skoky, cekani na cislo a obrazek, hlidana pravidla a hrani jen v jednom okne.</summary>
    public static class RulesTests
    {
        private static MacroAction Key(char c) { return new MacroAction { Kind = ActionKind.KeyPress, Vk = c }; }
        private static MacroAction Pause(int ms) { return new MacroAction { Kind = ActionKind.Wait, Delay = ms }; }
        private static MacroAction Label(string name) { return new MacroAction { Kind = ActionKind.Label, Text = name }; }
        private static MacroAction Jump(string to, int limit = 0) { return new MacroAction { Kind = ActionKind.Jump, Then = to, Limit = limit }; }
        private static MacroAction Number(int value, int timeout = 0) { return new MacroAction { Kind = ActionKind.WaitNumber, Value = value, Timeout = timeout }; }

        private static string Keys(Session s)
        {
            return string.Concat(s.Input.Log.Split(' ').Where(x => x.EndsWith("↓") && x.Length == 3).Select(x => (char)Convert.ToInt32(x.Substring(0, 2), 16)));
        }

        [Test]
        public static void Pocka_az_cislo_doroste()
        {
            var s = new Session();
            int?[] seen = { 5, null, 1500, 900, 1500, 1536 }; // 1500 na jediny snimek muze byt omyl pri zmene cisla
            s.Screen.Number = n => seen[Math.Min(n, seen.Length) - 1];
            s.Start(1, 0, 1, Number(1500), Key('A')).Wait();
            Check.Equal(6, s.Screen.NumberAsked, "potřebuje dvě dobrá čtení po sobě");
            Check.Equal("A", Keys(s), "pokračovalo se");
        }

        [Test]
        public static void Pocka_az_cislo_klesne()
        {
            var s = new Session();
            s.Screen.Number = n => 5 - n;
            var a = Number(0);
            a.Below = true;
            s.Start(1, 0, 1, a, Key('A')).Wait();
            Check.Equal(6, s.Screen.NumberAsked, "až při 0 a −1");
        }

        [Test]
        public static void Rychla_kontrola_cisla_nepotrebuje_dlouhy_cas()
        {
            var s = new Session();
            s.Screen.Number = n => 7;
            var a = Number(7, 1);
            a.Then = "ano";
            s.Start(1, 0, 1, a, Key('N'), Label("ano"), Key('A')).Wait();
            Check.Equal("A", Keys(s), "podmínka platí hned");
        }

        [Test]
        public static void Cislo_ktere_nejde_precist_skonci_vyprsenim()
        {
            var s = new Session();
            var a = Number(100, 100);
            a.StopOnTimeout = true;
            s.Start(1, 0, 1, a, Key('A')).Wait();
            Check.Equal(PlayOutcome.Timeout, s.Result.Outcome, "výsledek");
            Check.True(s.Result.Error.Contains("nepodařilo přečíst"), "řekne proč: " + s.Result.Error);

            s = new Session();
            s.Screen.Number = n => 64;
            s.Start(1, 0, 1, a, Key('A')).Wait();
            Check.True(s.Result.Error.Contains("64"), "řekne poslední číslo: " + s.Result.Error);
        }

        [Test]
        public static void Pocka_na_obrazek()
        {
            var pattern = ImagePattern.FromPixels(new[] { 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF }, 2, 2).ToString();
            var s = new Session();
            s.Screen.Match = n => n == 1 ? 50 : n == 2 ? (double?)null : 95;
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitImage, Image = pattern, Match = 90 }, Key('A')).Wait();
            Check.Equal(3, s.Screen.MatchAsked, "počet dotazů");

            s = new Session();
            s.Start(1, 0, 1, Key('B'), new MacroAction { Kind = ActionKind.WaitImage, Image = "nic", Match = 90 }).Wait();
            Check.Equal(PlayOutcome.Failed, s.Result.Outcome, "bez obrázku nejde začít");
            Check.Equal("", Keys(s), "a nic se nestiskne");
        }

        [Test]
        public static void Skok_preskoci_kroky_a_vraci_se()
        {
            var s = new Session().Start(1, 0, 1, Key('A'), Jump("Dál"), Key('X'), Label(" dál "), Key('B')).Wait();
            Check.Equal("AB", Keys(s), "skok dopředu, na velikosti písmen a mezerách nezáleží");

            s = new Session().Start(2, 0, 1, Label("znovu"), Key('A'), Jump("znovu", 2), Key('B')).Wait();
            Check.Equal("AAABAAAB", Keys(s), "nejvýš 2 skoky v každém průchodu");
        }

        [Test]
        public static void Podminka_rozhodne_kam_dal()
        {
            Func<bool, string> run = found =>
            {
                var s = new Session();
                s.Screen.Answer = n => found;
                var c = new MacroAction { Kind = ActionKind.WaitColor, Timeout = 60, Then = "je", Else = "není", StopOnTimeout = true };
                s.Start(1, 0, 1, c, Key('X'), Label("je"), Key('A'), Jump("konec"), Label("není"), Key('N'), Label("konec")).Wait();
                Check.Equal(PlayOutcome.Finished, s.Result.Outcome, "výsledek");
                return Keys(s);
            };
            Check.Equal("A", run(true), "splněno");
            Check.Equal("N", run(false), "nesplněno včas, skok má přednost před zastavením");
        }

        [Test]
        public static void Chybejici_znacka_se_ohlasi_pred_zacatkem()
        {
            var s = new Session().Start(1, 0, 1, Key('A'), Jump("Kamera"), Label("Věž")).Wait();
            Check.Equal(PlayOutcome.Failed, s.Result.Outcome, "výsledek");
            Check.Equal(1, s.Result.Step, "krok se skokem");
            Check.True(s.Result.Error.Contains("„Kamera“"), "jméno značky: " + s.Result.Error);
            Check.Equal("", s.Input.Log, "nic se neprovede");
        }

        [Test]
        public static void Smycka_bez_pauz_nezahlti_pocitac_a_jde_zastavit()
        {
            var s = new Session().Start(1, 0, 1, Label("a"), Key('A'), Jump("a"));
            Thread.Sleep(200);
            Check.True(s.Player.StopAndWait(500), "skončí hned");
            Check.True(s.Input.Count("41↓") <= 210, "nejvýš jedno kolo za milisekundu, bylo " + s.Input.Count("41↓"));
        }

        private static MacroAction Watch(string to) { return new MacroAction { Kind = ActionKind.WaitColor, Watch = true, Then = to }; }

        [Test]
        public static void Hlidane_pravidlo_skoci_z_cekani()
        {
            var s = new Session();
            bool shown = false;
            s.Screen.Answer = n => shown;
            s.Input.OnEvent = () => { if (s.Input.Count("57↓") > 0) shown = true; };
            s.Start(1, 0, 1, Watch("konec"), Key('A'), new MacroAction { Kind = ActionKind.KeyDown, Vk = 'W' }, Pause(60000), Key('X'),
                Label("konec"), Key('B')).Wait();
            Check.True(s.Input.Log.EndsWith("57↓ 57↑ 42↓ 42↑"), "držená klávesa se před skokem pustí: " + s.Input.Log);
            Check.Equal("AWB", Keys(s), "kroky");
            Check.True(s.Ms < 1500, "zareaguje rychle, trvalo " + s.Ms);
        }

        [Test]
        public static void Pravidlo_se_spusti_jednou_dokud_podminka_nezmizi()
        {
            var s = new Session();
            bool shown = true;
            s.Screen.Answer = n => shown;
            // tlacitko zustava videt i po skoku; druhy skok smi prijit, az zmizi a objevi se znovu
            s.Input.OnEvent = () =>
            {
                if (s.Input.Count("42↑") > 0) shown = false;
                if (s.Input.Count("43↑") > 0) shown = true;
            };
            s.Start(1, 0, 1, Watch("konec"), Pause(60000), Label("konec"), Key('A'), Pause(500), Key('B'), Pause(500), Key('C'), Pause(700), Key('D')).Wait();
            // podruhe uz zustane videt naporad, takze dalsi skok neprijde
            Check.Equal("ABCABCD", Keys(s), "kroky");
        }

        [Test]
        public static void Pravidlo_plati_i_v_dalsim_pruchodu()
        {
            var s = new Session();
            s.Screen.Answer = n => s.Input.Count("41↓") == 2 && s.Input.Count("42↓") == 0;
            s.Start(3, 0, 1, Jump("bez pravidla", 0), Label("pravidlo"), Watch("konec"), Label("hra"), Key('A'), Pause(300), Jump("hotovo"),
                Label("konec"), Key('B'), Jump("hotovo"), Label("bez pravidla"), Jump("pravidlo", 1), Jump("hra"), Label("hotovo")).Wait();
            Check.Equal("AABA", Keys(s), "kroky");
        }

        [Test]
        public static void Hraje_jen_ve_svem_okne()
        {
            var s = new Session { OnlyIn = "hra" };
            s.Screen.Front = "prohlížeč";
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.KeyDown, Vk = 'W' }, Pause(300), new MacroAction { Kind = ActionKind.KeyUp, Vk = 'W' }, Key('A'));
            Thread.Sleep(200);
            Check.Equal("", s.Input.Log, "cizí okno: nic se neposílá");
            s.Screen.Front = "HRA";
            Thread.Sleep(550);
            Check.Equal("57↓", s.Input.Log, "po návratu do hry začne");
            s.Screen.Front = "prohlížeč";
            Thread.Sleep(400);
            Check.Equal("57↓ 57↑", s.Input.Log, "při odchodu z okna pustí klávesy a čeká");
            s.Screen.Front = "hra";
            s.Wait();
            Check.Equal("57↓ 57↑ 57↓ 57↑ 41↓ 41↑", s.Input.Log, "po návratu pokračuje tam, kde přestalo");
        }

        /// <summary>Prehraje krok, pri jehoz stisku se na chvili prepne okno, a vrati, kolikrat se stisklo.</summary>
        private static int PressesWhenSwitched(MacroAction a, string press)
        {
            var s = new Session { OnlyIn = "hra" };
            bool switched = false;
            s.Input.OnEvent = () =>
            {
                if (s.Input.Log.EndsWith("↑")) s.Screen.Front = "hra";
                else if (!switched && s.Input.Log.EndsWith(press)) { switched = true; s.Screen.Front = "jiné"; }
            };
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.MouseDown, Button = 1 }, a, new MacroAction { Kind = ActionKind.MouseUp, Button = 1 }, Key('A')).Wait();
            Check.Equal(PlayOutcome.Finished, s.Result.Outcome, "výsledek");
            Check.Equal(2, s.Input.Count("b1↓"), "tlačítko držené i mimo tenhle krok se po návratu zase stiskne");
            Check.True(s.Input.Log.EndsWith("41↓ 41↑"), "další krok proběhl: " + s.Input.Log);
            return s.Input.Count(press);
        }

        [Test]
        public static void Tuknuti_prerusene_prepnutim_okna_se_neopakuje()
        {
            Check.Equal(1, PressesWhenSwitched(new MacroAction { Kind = ActionKind.KeyPress, Vk = 'E', Hold = 100 }, "45↓"), "klávesa už se stiskla, podruhé by třeba koupila navíc");
            Check.Equal(1, PressesWhenSwitched(new MacroAction { Kind = ActionKind.Click, Hold = 100 }, "b0↓"), "klik už proběhl");
            Check.Equal(2, PressesWhenSwitched(new MacroAction { Kind = ActionKind.KeyPress, Vk = 'W', Hold = 400 }, "57↓"), "dlouhé držení po návratu pokračuje");
        }

        [Test]
        public static void Cas_mimo_okno_se_nepocita()
        {
            var s = new Session { OnlyIn = "hra" };
            s.Screen.Answer = n => false;
            s.Start(1, 0, 1, new MacroAction { Kind = ActionKind.WaitColor, Timeout = 300, StopOnTimeout = true });
            Thread.Sleep(100);
            s.Screen.Front = "jiné";
            Thread.Sleep(600);
            Check.True(s.Result == null, "při pauze čekání nevyprší");
            s.Screen.Front = "hra";
            Check.Equal(PlayOutcome.Timeout, s.Wait().Result.Outcome, "výsledek");
        }

        [Test]
        public static void Zaznam_rekne_co_se_delo_a_neprozradi_text()
        {
            var s = new Session();
            s.Screen.Number = n => 1536;
            s.Start(1, 0, 1, Label("Věž 1"), Number(1500), new MacroAction { Kind = ActionKind.Text, Text = "tajné" }, Key('Q'), Jump("konec"), Label("konec")).Wait();
            string log = string.Join("\n", s.Trace);
            foreach (string part in new[] { "Věž 1", "1536", "konec" }) Check.True(log.Contains(part), "chybí „" + part + "“ v:\n" + log);
            Check.True(!log.Contains("tajné") && !log.Contains("Q"), "text ani klávesy v záznamu nejsou:\n" + log);
        }
    }
}
