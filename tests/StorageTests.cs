using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Makra.Testy
{
    public static class StorageTests
    {
        private static Macro Sample(string name)
        {
            var m = new Macro { Name = name };
            m.Actions.Add(new MacroAction { Kind = ActionKind.Click, X = 10, Y = 20, Hold = 40 });
            m.Actions.Add(new MacroAction { Kind = ActionKind.Text, Text = "Příliš žluťoučký", Delay = 100 });
            return m;
        }

        [Test]
        public static void Ulozene_makro_se_nacte_stejne()
        {
            var m = Sample("Žluté");
            m.Repeat = 0; m.RepeatPause = 1500; m.Speed = 2;
            m.Hotkey = new HotkeyDef(0x31, Mods.Ctrl | Mods.Alt);
            Storage.Save(m);
            Storage.Save(m); // prepis existujiciho
            var r = Storage.LoadAll();
            Check.Equal(1, r.Macros.Count, "počet");
            var n = r.Macros[0];
            Check.Equal("Žluté", n.Name, "název");
            Check.Equal(0, n.Repeat, "opakování");
            Check.Equal(1500, n.RepeatPause, "pauza");
            Check.Equal("Příliš žluťoučký", n.Actions[1].Text, "text");
            Check.Equal("Ctrl + Alt + 1", n.Hotkey.ToString(), "klávesa");
            Check.Equal(0, Directory.GetFiles(Storage.MacroDir, "*.tmp").Length, "dočasné soubory");
        }

        [Test]
        public static void Pravidla_a_okno_se_ulozi()
        {
            var m = new Macro { Name = "Hra", OnlyIn = "RobloxPlayerBeta" };
            m.Actions.Add(new MacroAction
            {
                Kind = ActionKind.WaitNumber, X = 1, Y = 2, AreaWidth = 30, AreaHeight = 20, Value = 1500, Below = true, Then = "A", Else = "B", Note = "peníze"
            });
            m.Actions.Add(new MacroAction { Kind = ActionKind.WaitImage, Image = "abc", Match = 91, Watch = true, Then = "A" });
            m.Actions.Add(new MacroAction { Kind = ActionKind.Jump, Then = "A", Limit = 4 });
            Storage.Save(m);
            var n = Storage.LoadAll().Macros.Single();
            Check.Equal("RobloxPlayerBeta", n.OnlyIn, "okno");
            var a = n.Actions[0];
            Check.True(a.Value == 1500 && a.Below && a.Then == "A" && a.Else == "B" && a.Note == "peníze", "číslo");
            Check.True(n.Actions[1].Image == "abc" && n.Actions[1].Match == 91 && n.Actions[1].Watch, "obrázek");
            Check.Equal(4, n.Actions[2].Limit, "skok");
            Check.Equal("RobloxPlayerBeta", n.CloneAs("Kopie").OnlyIn, "kopie makra");
            Check.True(n.Actions[0].Detail.StartsWith("peníze") && n.Actions[0].Detail.Contains("nejvýš 1500"), "popis kroku: " + n.Actions[0].Detail);
        }

        [Test]
        public static void Srovnani_polohy_se_ulozi_a_je_videt()
        {
            var m = new Macro { Name = "Chůze" };
            m.Actions.Add(new MacroAction
            {
                Kind = ActionKind.Align, X = 3, Y = 4, AreaWidth = 50, AreaHeight = 40, Image = "abc", Match = 60, Tolerance = 12, Timeout = 20000,
                Watch = true, UntilGone = true, Then = "A"
            });
            Storage.Save(m);
            var a = Storage.LoadAll().Macros.Single().Actions.Single();
            Check.True(a.Kind == ActionKind.Align && a.Image == "abc" && a.Match == 60 && a.Tolerance == 12 && a.AreaWidth == 50, "hodnoty");
            Check.True(!a.Watch && !a.UntilGone, "na pozadí srovnávat nejde");
            Check.Equal("Srovnat polohu", a.Title, "název");
            Check.True(a.Detail.StartsWith("na 12 bodů") && a.Detail.Contains("20 s") && a.Glyph.Length == 1, "popis: " + a.Detail);
        }

        [Test]
        public static void Nahodna_pauza_se_ulozi_a_je_videt()
        {
            var m = new Macro { Name = "Skoky" };
            m.Actions.Add(new MacroAction { Kind = ActionKind.Wait, Delay = 25000, DelayRandom = 45000 });
            m.Actions.Add(new MacroAction { Kind = ActionKind.Wait, DelayRandom = 2000 });
            m.Actions.Add(new MacroAction { Kind = ActionKind.Wait, Delay = 100, DelayRandom = -5 });
            Storage.Save(m);
            var a = Storage.LoadAll().Macros.Single().Actions;
            Check.Equal("25 s + až 45 s", a[0].DelayText, "popis");
            Check.Equal("až 2 s", a[1].DelayText, "jen náhodná část");
            Check.Equal("100 ms", a[2].DelayText, "nesmysl ze souboru se zahodí");
            Check.Equal(47500L, a[0].TotalMs, "odhad délky počítá s průměrem");
        }

        [Test]
        public static void Dvakrat_stejna_znacka_se_ohlasi()
        {
            Func<string, MacroAction> label = t => new MacroAction { Kind = ActionKind.Label, Text = t };
            var steps = new List<MacroAction> { label("A"), label("B"), label("b "), new MacroAction { Kind = ActionKind.Jump, Then = "A" } };
            int bad;
            Check.True(Labels.FirstProblem(steps, out bad) == null, "nepoužitá dvojice nevadí");
            steps.Add(new MacroAction { Kind = ActionKind.Jump, Then = "B" });
            Check.True(Labels.FirstProblem(steps, out bad).Contains("víckrát"), "není jasné, kam skočit");
            Check.Equal(4, bad, "krok");
        }

        /// <summary>Zaznam ma behem prehravani otevreny aplikace, cist ho ale jde.</summary>
        private static string LogText()
        {
            using (var fs = new FileStream(PlayLog.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(fs)) return r.ReadToEnd();
        }

        [Test]
        public static void Zaznam_prehravani_se_neprodluzuje_donekonecna()
        {
            using (var log = new PlayLog("Hra")) log.Line("první");
            using (var log = new PlayLog("Hra"))
            {
                Check.True(!LogText().Contains("první"), "nové přehrávání začne nový záznam");
                log.Line("důležité");
                Check.True(LogText().Contains("důležité"), "zapisuje se hned");
                for (int i = 0; i < 40000; i++) log.Line("řádek číslo " + i + " s nějakým delším textem, aby soubor rostl");
                Check.True(LogText().Contains("řádek číslo 39999"), "konec tam je");
            }
            long size = Directory.GetFiles(Storage.Root, "posledni-prehravani*").Sum(f => new FileInfo(f).Length);
            Check.True(size < 2600000, "velikost " + size);
        }

        [Test]
        public static void Makro_z_verze_1_0_se_nacte()
        {
            Storage.EnsureDirs();
            File.WriteAllText(Path.Combine(Storage.MacroDir, "abc.json"),
                "{\"actions\":[{\"k\":5,\"vk\":65,\"sc\":30,\"h\":50},{\"k\":8,\"t\":\"ahoj\"}],\"created\":\"\\/Date(1764875000000+0100)\\/\",\"id\":\"abc\",\"name\":\"Staré\",\"repeat\":3,\"speed\":1}");
            var m = Storage.LoadAll().Macros.Single();
            Check.Equal("Staré", m.Name, "název");
            Check.Equal(3, m.Repeat, "opakování");
            Check.Equal(0, m.RepeatPause, "pauza");
            Check.True(m.Hotkey == null, "staré makro nemá vlastní klávesu");
            Check.Equal(4L * MacroAction.TextCharDelay, m.Actions[1].TotalMs, "tempo textu zůstává");
        }

        [Test]
        public static void Poskozeny_soubor_se_odlozi_a_oznami()
        {
            Storage.Save(Sample("Dobré"));
            File.WriteAllText(Path.Combine(Storage.MacroDir, "zle.json"), "{\"id\":\"x\",\"name\":\"Moje důležité\",\"acti");
            File.WriteAllText(Path.Combine(Storage.MacroDir, "prazdne.json"), "");
            var r = Storage.LoadAll();
            Check.Equal(1, r.Macros.Count, "zdravá makra");
            Check.Equal(2, r.Broken.Count, "poškozená makra");
            Check.True(r.Broken.Contains("Moje důležité"), "oznámí název makra");
            Check.Equal(2, Directory.GetFiles(Storage.BrokenDir).Length, "odložené soubory");
            Check.Equal(0, Storage.LoadAll().Broken.Count, "podruhé už se neoznamuje");
        }

        [Test]
        public static void Zamceny_soubor_se_neodklada()
        {
            var m = Sample("Zamčené");
            Storage.Save(m);
            string path = Path.Combine(Storage.MacroDir, m.Id + ".json");
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var r = Storage.LoadAll();
                Check.Equal(1, r.Unreadable.Count, "nečitelné");
                Check.Equal(0, r.Broken.Count, "poškozené");
            }
            Check.Equal(1, Storage.LoadAll().Macros.Count, "po odemčení se načte");
        }

        [Test]
        public static void Zbytek_po_padu_pri_ukladani_se_obnovi()
        {
            var m = Sample("Zachráněné");
            Storage.Save(m);
            string path = Path.Combine(Storage.MacroDir, m.Id + ".json");
            File.Move(path, path + ".tmp"); // stav po padu mezi smazanim a prejmenovanim
            Check.Equal("Zachráněné", Storage.LoadAll().Macros.Single().Name, "obnovené makro");
        }

        [Test]
        public static void Neuspesne_ulozeni_nechava_puvodni_soubor()
        {
            var m = Sample("Původní");
            Storage.Save(m);
            string path = Path.Combine(Storage.MacroDir, m.Id + ".json");
            m.Name = "Nové";
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                bool failed = false;
                try { Storage.Save(m); }
                catch (Exception) { failed = true; }
                Check.True(failed, "uložení do zamčeného souboru musí ohlásit chybu");
            }
            Check.Equal("Původní", Storage.LoadAll().Macros.Single().Name, "obsah");
        }

        [Test]
        public static void Smazane_makro_jde_vratit()
        {
            var m = Sample("Omylem smazané");
            Storage.Save(m);
            Storage.MoveToTrash(m);
            Check.Equal(0, Storage.LoadAll().Macros.Count, "po smazání");
            var item = Storage.ListTrash().Single();
            Check.Equal("Omylem smazané", item.Macro.Name, "v koši");
            var back = Storage.Restore(item);
            Check.Equal(m.Id, back.Id, "stejné makro");
            Check.Equal(1, Storage.LoadAll().Macros.Count, "po vrácení");
            Check.Equal(0, Storage.ListTrash().Count, "koš je prázdný");
        }

        [Test]
        public static void Kos_jde_vysypat_a_radi_od_nejnovejsiho()
        {
            var a = Sample("A"); var b = Sample("B");
            Storage.Save(a); Storage.Save(b);
            Storage.MoveToTrash(a);
            System.Threading.Thread.Sleep(30);
            Storage.MoveToTrash(b);
            Check.Equal("B", Storage.ListTrash()[0].Macro.Name, "nejnovější první");
            Storage.EmptyTrash();
            Check.Equal(0, Storage.ListTrash().Count, "po vysypání");
        }

        [Test]
        public static void Export_a_import()
        {
            var m = Sample("Sdílené");
            m.Repeat = 7; m.Hotkey = new HotkeyDef(0x70, Mods.None);
            Storage.Save(m);
            string file = Path.Combine(Storage.Root, "sdilene.makro");
            Storage.Export(m, file);
            Check.True(m.Hotkey != null, "export nemění původní makro");
            var n = Storage.Import(file);
            Check.True(n.Id != m.Id, "import má vlastní Id");
            Check.Equal("Sdílené", n.Name, "název");
            Check.Equal(7, n.Repeat, "opakování");
            Check.True(n.Hotkey == null, "klávesa se nepřenáší");
            Check.Equal(2, n.Actions.Count, "kroky");
        }

        [Test]
        public static void Import_odmitne_cizi_soubor()
        {
            Directory.CreateDirectory(Storage.Root);
            string f = Path.Combine(Storage.Root, "x.json");
            foreach (string s in new[] { "", "ahoj", "[]", "null", "{}", "{\"name\":\"x\"}", "{\"actions\":[null]}", "{\"actions\":[{\"k\":99}]}" })
            {
                File.WriteAllText(f, s);
                Check.Throws<InvalidDataException>(() => Storage.Import(f), "obsah „" + s + "“");
            }
        }

        [Test]
        public static void Import_opravi_nesmyslne_hodnoty()
        {
            Directory.CreateDirectory(Storage.Root);
            string f = Path.Combine(Storage.Root, "x.json");
            File.WriteAllText(f, "{\"name\":\"  \",\"repeat\":-5,\"speed\":-1,\"rp\":-9,\"actions\":[null,{\"k\":1,\"d\":-50,\"h\":-1,\"b\":77},{\"k\":0,\"p\":[null,{\"x\":1,\"y\":2,\"t\":-3}]}]}");
            var m = Storage.Import(f);
            Check.Equal("Makro", m.Name, "název");
            Check.Equal(1, m.Repeat, "opakování");
            Check.Equal(1.0, m.Speed, "rychlost");
            Check.Equal(0, m.RepeatPause, "pauza");
            Check.Equal(2, m.Actions.Count, "kroky");
            Check.Equal(0, m.Actions[0].Delay + m.Actions[0].Hold + m.Actions[0].Button, "klik");
            Check.Equal(1, m.Actions[1].Points.Count, "body");
            Check.Equal(0, m.Actions[1].MoveDuration, "čas bodu");
        }

        [Test]
        public static void Otoceni_kamery_se_ulozi_a_popise()
        {
            var m = new Macro { Name = "Kamera" };
            m.Actions.Add(new MacroAction
            {
                Kind = ActionKind.Turn, Delay = 50, Points = new List<MovePoint> { new MovePoint(-30, 200, 0), new MovePoint(-10, 300, 700) }
            });
            Storage.Save(m);
            var a = Storage.LoadAll().Macros.Single().Actions.Single();
            Check.Equal(ActionKind.Turn, a.Kind, "druh");
            Check.Equal(300, a.Points[1].Y, "posun");
            Check.Equal(750L, a.TotalMs, "délka");
            Check.Equal("Otočení kamery", a.Title, "název kroku");
            Check.Equal("vlevo 40, dolů 500   ·   " + Fmt.Ms(700), a.Detail, "popis");
        }

        [Test]
        public static void Nazev_souboru_pro_export()
        {
            Check.Equal("a_b_c.makro", Storage.ExportFileName("a/b:c"), "zakázané znaky");
            Check.Equal("Makro.makro", Storage.ExportFileName(" ... "), "nic nezbylo");
            Check.Equal("_CON.makro", Storage.ExportFileName("CON"), "vyhrazený název");
        }

        [Test]
        public static void Nastaveni_z_verze_1_0_dostane_vychozi_hodnoty()
        {
            Storage.EnsureDirs();
            File.WriteAllText(Path.Combine(Storage.Root, "nastaveni.json"), "{\"hideWindow\":false,\"recordMoves\":false,\"width\":900}");
            var s = Storage.LoadSettings();
            Check.Equal(false, s.HideWindow, "uložená volba");
            Check.Equal(true, s.MergeTyping, "spojování psaní");
            Check.Equal(true, s.HotkeysEnabled, "zkratky");
            Check.Equal("F9", s.RecordKey.ToString(), "nahrát");
            Check.Equal("F10", s.PlayKey.ToString(), "přehrát");
            Check.Equal("Esc", s.StopKey.ToString(), "zastavit");
            s.PlayKey = new HotkeyDef(0x77, Mods.Ctrl);
            Storage.SaveSettings(s);
            Check.Equal("Ctrl + F8", Storage.LoadSettings().PlayKey.ToString(), "změněná zkratka");
        }
    }

    public static class ModelTests
    {
        [Test]
        public static void Dlouhe_casy_nepretecou()
        {
            Check.Equal("1666 h 40 min", Fmt.Ms(60000L * 100000), "60 s × 100 000");
            Check.Equal("2 min 0 s", Fmt.Ms(119999), "zaokrouhlení");
            Check.Equal("1,5 s", Fmt.Ms(1500), "sekundy");
            var m = new Macro { Repeat = 100000, RepeatPause = 1000 };
            m.Actions.Add(new MacroAction { Kind = ActionKind.Wait, Delay = 60000 });
            Check.Equal(60000L * 100000 + 1000L * 99999, m.PlaybackMs, "celkový čas s pauzami");
        }

        [Test]
        public static void Kopie_makra_nema_stejnou_klavesu()
        {
            var m = new Macro { Hotkey = new HotkeyDef(0x31, Mods.Ctrl), RepeatPause = 5 };
            var c = m.CloneAs("kopie");
            Check.True(c.Hotkey == null, "klávesa");
            Check.Equal(5, c.RepeatPause, "pauza");
        }

        [Test]
        public static void Hledani_nehledi_na_diakritiku()
        {
            Check.True(Search.Matches("Přihlášení do banky", "prihlas"), "bez háčků");
            Check.True(Search.Matches("prihlaseni", "PŘIHLÁŠ"), "s háčky");
            Check.True(Search.Matches("cokoli", "  "), "prázdné hledání");
            Check.True(!Search.Matches("Makro 1", "2"), "neodpovídá");
        }
    }
}
