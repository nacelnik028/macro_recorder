using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Makra.Testy
{
    /// <summary>
    /// Skutecna okna mimo obrazovku a bez zachytavani mysi a klavesnice.
    /// Kdyz je nastavena promenna MAKRA_OBRAZKY, ulozi do te slozky i jejich nahledy.
    /// </summary>
    public static class UiTests
    {
        private static App _app;

        private static MainWindow Open()
        {
            if (_app == null)
            {
                App.Testing = true;
                _app = new App();
                _app.InitializeComponent();
                _app.ShutdownMode = ShutdownMode.OnExplicitShutdown; // az tady, App.xaml ma vlastni nastaveni
                Theme.Apply();
            }
            var w = new MainWindow(false);
            Hide(w);
            w.Show();
            Pump();
            return w;
        }

        private static void Hide(Window w)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -6000;
            w.Top = 0;
            w.ShowActivated = false;
            w.ShowInTaskbar = false;
        }

        private static void Pump()
        {
            var f = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => f.Continue = false));
            Dispatcher.PushFrame(f);
        }

        /// <summary>Otevre dialog modalne, provede v nem akci a kdyz zustane otevreny, zavre ho.</summary>
        private static bool Dialog(Window d, Action act)
        {
            Hide(d);
            Exception error = null;
            d.ContentRendered += (s, e) =>
            {
                try { act(); }
                catch (Exception ex) { error = ex; }
                if (d.IsVisible) d.Close();
            };
            bool ok = d.ShowDialog() == true;
            if (error != null) throw new Exception(error.Message, error);
            return ok;
        }

        private static void Click(ButtonBase b)
        {
            Check.True(b.IsEnabled, "tlačítko „" + b.Content + "“ má být zapnuté");
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Pump();
        }

        private static Button ButtonIn(DependencyObject root, string content)
        {
            return All<Button>(root).First(b => (b.Content as string) == content);
        }

        private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T) yield return (T)c;
                foreach (var x in All<T>(c)) yield return x;
            }
        }

        private static void Picture(Window w, string name)
        {
            string dir = Environment.GetEnvironmentVariable("MAKRA_OBRAZKY");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            Pump();
            var c = (FrameworkElement)w.Content;
            double width = c.ActualWidth + c.Margin.Left + c.Margin.Right, height = c.ActualHeight + c.Margin.Top + c.Margin.Bottom;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height));
            bmp.Render(back);
            bmp.Render(c);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(fs);
        }

        private static List<MacroAction> Steps(params string[] texts)
        {
            return texts.Select(t => new MacroAction { Kind = ActionKind.Text, Text = t, Delay = 100 }).ToList();
        }

        private static string Order(MainWindow w)
        {
            return string.Join(",", w.StepList.Items.Cast<MacroAction>().Select(a => a.Text));
        }

        private static string OnDisk(string macro)
        {
            return string.Join(",", Storage.LoadAll().Macros.Single(m => m.Name == macro).Actions.Select(a => a.Text));
        }

        // ================================================================ hlavni okno

        [Test]
        public static void Prazdna_aplikace_ukaze_uvod()
        {
            var w = Open();
            Check.Equal(Visibility.Visible, w.WelcomePanel.Visibility, "úvod");
            Check.True(w.WelcomeText.Text.Contains("F9") && w.WelcomeText.Text.Contains("hesla"), "úvod zmiňuje klávesu a hesla");
            Check.Equal(Visibility.Collapsed, w.SearchPanel.Visibility, "hledání bez maker");
            Picture(w, "uvod");
            w.Close();
        }

        [Test]
        public static void Nahravka_se_prida_ulozi_a_vybere()
        {
            var w = Open();
            w.AddRecording(Steps("a", "b"), null);
            w.AddRecording(Steps("c"), null);
            Check.Equal(2, w.MacroList.Items.Count, "makra v seznamu");
            Check.Equal("Makro 2", w.NameBox.Text, "vybrané makro");
            Check.Equal("a,b", OnDisk("Makro 1"), "na disku");
            Check.True(Storage.LoadAll().Macros.All(m => m.Repeat == 1), "nové makro se přehraje jednou");
            Check.True(w.StatusText.Text.Contains("Hesla"), "upozorní na heslo v textu");
            w.AddRecording(Steps("d"), (Macro)w.MacroList.SelectedItem);
            Check.Equal("c,d", OnDisk("Makro 2"), "přidání na konec");
            w.Undo();
            Check.Equal("c", OnDisk("Makro 2"), "přidání jde vrátit");
            w.Close();
        }

        [Test]
        public static void Kdyz_ulozeni_selze_nahravka_zustane()
        {
            var w = Open();
            Directory.Delete(Storage.MacroDir, true);
            File.WriteAllText(Storage.MacroDir, "misto slozky je tu soubor");
            w.AddRecording(Steps("cenné"), null);
            Check.Equal("cenné", Order(w), "kroky v okně");
            Check.Equal(Visibility.Visible, w.NoticeBar.Visibility, "oznámení");
            Picture(w, "neulozeno");
            File.Delete(Storage.MacroDir);
            Click(w.NoticeBtn);
            Check.Equal("cenné", OnDisk("Makro 1"), "po opakování je na disku");
            Check.Equal(Visibility.Collapsed, w.NoticeBar.Visibility, "oznámení zmizí");
            w.Close();
        }

        [Test]
        public static void Smazane_makro_jde_vratit()
        {
            var w = Open();
            w.AddRecording(Steps("a"), null);
            w.AddRecording(Steps("b"), null);
            w.DeleteMacro((Macro)w.MacroList.SelectedItem);
            Check.Equal(1, Storage.LoadAll().Macros.Count, "na disku po smazání");
            Check.Equal("Makro 1", w.NameBox.Text, "vybere se sousední makro");
            Click(w.StatusBtn);
            Check.Equal(2, Storage.LoadAll().Macros.Count, "na disku po vrácení");
            Check.Equal("Makro 2", w.NameBox.Text, "vrácené makro je vybrané");
            w.Close();
        }

        [Test]
        public static void Vracene_makro_nesebere_klavesu_jinemu()
        {
            var w = Open();
            w.AddRecording(Steps("a"), null);
            var first = (Macro)w.MacroList.SelectedItem;
            first.Hotkey = new HotkeyDef(0x75, Mods.None);
            Storage.Save(first);
            w.DeleteMacro(first);
            w.AddRecording(Steps("b"), null);
            ((Macro)w.MacroList.SelectedItem).Hotkey = new HotkeyDef(0x75, Mods.None);
            var item = Storage.ListTrash().Single();
            typeof(MainWindow).GetMethod("RestoreMacro", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(w, new object[] { item });
            Check.Equal(1, w.MacroList.Items.Cast<Macro>().Count(m => m.Hotkey != null), "klávesu F6 má jen jedno makro");
            Check.Equal(2, Storage.LoadAll().Macros.Count, "obě makra na disku");
            Check.Equal(0, Storage.LoadAll().Macros.Count(m => m.Hotkey != null && m.Name == first.Name && m.Actions[0].Text == "a"),
                "vrácené makro nemá klávesu ani na disku");
            w.Close();
        }

        [Test]
        public static void Presun_kopie_zpet_a_znovu()
        {
            var w = Open();
            w.AddRecording(Steps("a", "b", "c", "d"), null);
            var items = w.StepList.Items.Cast<MacroAction>().ToList();
            w.SelectSteps(new[] { items[0], items[2] });
            w.MoveSelectedTo(4);
            Check.Equal("b,d,a,c", Order(w), "přesun na konec");
            Check.Equal("b,d,a,c", OnDisk("Makro 1"), "přesun na disku");
            w.MoveSelectedTo(3); // pusteni na sebe nic nezmeni a neprida krok do historie
            w.Undo();
            Check.Equal("a,b,c,d", Order(w), "zpět");
            w.Redo();
            Check.Equal("b,d,a,c", Order(w), "znovu");
            w.Undo();
            w.SelectSteps(new[] { w.StepList.Items[0] as MacroAction });
            w.PasteText(StepClipboard.Format(Steps("x", "y")));
            Check.Equal("a,x,y,b,c,d", Order(w), "vložení za výběr");
            w.PasteText("obyčejný text");
            Check.Equal("a,x,y,b,c,d", Order(w), "cizí text se nevloží");
            w.DeleteSelected();
            Check.Equal("a,b,c,d", OnDisk("Makro 1"), "smazání vložených");
            w.Close();
        }

        [Test]
        public static void Hledani_nezavre_otevrene_makro()
        {
            var w = Open();
            w.AddRecording(Steps("a"), null);
            w.AddRecording(Steps("b"), null);
            w.NameBox.Text = "Přihlášení";
            w.NameBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent)); // okno neni aktivni, fokus se sam nezmeni
            w.SearchBox.Text = "makro";
            Check.Equal("1 z 2", w.MacroCountText.Text, "počet");
            Check.Equal("Přihlášení", w.NameBox.Text, "otevřené makro zůstává");
            w.SearchBox.Text = "prihlas";
            Check.Equal(1, w.MacroList.Items.Count, "hledání bez diakritiky");
            Check.True(w.MacroList.SelectedItem != null, "makro se v seznamu znovu označí");
            w.SearchBox.Text = "nic takového";
            Check.Equal(Visibility.Visible, w.EmptyListText.Visibility, "nic nenalezeno");
            w.AddRecording(Steps("c"), null);
            Check.Equal("", w.SearchBox.Text, "nová nahrávka hledání zruší");
            Check.Equal(3, w.MacroList.Items.Count, "vidět jsou všechna");
            w.Close();
        }

        [Test]
        public static void Opakovani_pauza_a_neomezene()
        {
            var w = Open();
            w.AddRecording(Steps("abcd"), null);
            w.RepeatBox.Text = "250";
            w.PauseBox.Text = "1500";
            var m = Storage.LoadAll().Macros.Single();
            Check.Equal(250, m.Repeat, "počet");
            Check.Equal(1500, m.RepeatPause, "pauza");
            Check.True(w.MacroInfoText.Text.Contains("celkem"), "ukáže celkový čas");
            w.RepeatBox.Text = "0"; // neplatne, plati dal posledni spravna hodnota
            Check.Equal(250, Storage.LoadAll().Macros.Single().Repeat, "nula se neuloží");
            w.RepeatBox.Text = "250";
            w.LoopCheck.IsChecked = true;
            Check.Equal(0, Storage.LoadAll().Macros.Single().Repeat, "neomezeně");
            Check.True(!w.RepeatBox.IsEnabled, "počet je při neomezeném běhu vypnutý");
            w.LoopCheck.IsChecked = false;
            Check.Equal(250, Storage.LoadAll().Macros.Single().Repeat, "počet se vrátí");
            w.Close();
        }

        [Test]
        public static void Poskozene_makro_se_oznami()
        {
            Storage.EnsureDirs();
            File.WriteAllText(Path.Combine(Storage.MacroDir, "zle.json"), "{\"id\":\"x\",\"name\":\"Moje důležité\",\"acti");
            var w = Open();
            Check.Equal(Visibility.Visible, w.NoticeBar.Visibility, "oznámení");
            Check.True(w.NoticeText.Text.Contains("Moje důležité"), "název v oznámení");
            w.Close();
        }

        [Test]
        public static void Import_prida_makro_a_nahlasi_spatny_soubor()
        {
            var w = Open();
            w.AddRecording(Steps("a"), null);
            string good = Path.Combine(Storage.Root, "dobre.makro"), bad = Path.Combine(Storage.Root, "spatne.makro");
            Storage.Export((Macro)w.MacroList.SelectedItem, good);
            File.WriteAllText(bad, "tohle není makro");
            w.ImportFiles(new[] { good, bad });
            Check.Equal("Makro 1 (2)", w.NameBox.Text, "stejný název dostane číslo");
            Check.Equal(2, Storage.LoadAll().Macros.Count, "na disku");
            Check.True(w.NoticeText.Text.Contains("spatne.makro"), "špatný soubor je v oznámení");
            w.Close();
        }

        [Test]
        public static void Neplatna_poloha_okna_nevadi()
        {
            Storage.EnsureDirs();
            var s = new AppSettings { HasPosition = true, Left = 90000, Top = -90000, Width = 10, Height = 10 };
            Storage.SaveSettings(s);
            var w = Open();
            Check.True(w.Width >= w.MinWidth && w.Height >= w.MinHeight, "velikost okna");
            w.Close();
        }

        [Test]
        public static void Nahled_plneho_okna()
        {
            foreach (var size in new[] { new Size(1040, 700), new Size(920, 600) })
            {
                var w = Open();
                w.Width = size.Width;
                w.Height = size.Height;
                var steps = new List<MacroAction>
                {
                    new MacroAction { Kind = ActionKind.Click, X = 640, Y = 420, Hold = 60, Delay = 300 },
                    new MacroAction { Kind = ActionKind.Text, Text = "Dobrý den, posílám výkaz", Delay = 200 },
                    new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x43, Scan = KeyNames.ScanFor(0x43), Modifiers = Mods.Ctrl, Hold = 60, Delay = 300 },
                    new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x28, Scan = KeyNames.ScanFor(0x28), Ext = true, Hold = 2000, Repeats = 46, Delay = 300 },
                    new MacroAction { Kind = ActionKind.WaitColor, X = 800, Y = 300, Color = 0x2EA043, Tolerance = 16, Timeout = 30000, StopOnTimeout = true },
                    new MacroAction { Kind = ActionKind.WaitColor, X = 100, Y = 100, AreaWidth = 300, AreaHeight = 200, Color = 0xE5484D, UntilGone = true, Timeout = 0 },
                    new MacroAction { Kind = ActionKind.Wait, Delay = 1500 }
                };
                w.AddRecording(Steps("x"), null);
                w.AddRecording(steps, null);
                var m = (Macro)w.MacroList.SelectedItem;
                w.NameBox.Text = "Odeslat výkaz";
                m.Hotkey = new HotkeyDef(0x31, Mods.Ctrl | Mods.Alt);
                m.Refresh();
                w.RepeatBox.Text = "25";
                w.PauseBox.Text = "2000";
                w.DeleteMacro(w.MacroList.Items.Cast<Macro>().Last());
                w.MacroKeyBtn.Content = "Ctrl + Alt + 1";
                Pump();
                Check.True(w.StepList.ActualHeight > 90, "na kroky zbývá místo (" + size + ": " + w.StepList.ActualHeight + ")");
                w.SearchBox.Text = "vyk";
                Picture(w, "okno-" + size.Width);
                w.Close();
                Storage.UseRoot(Storage.Root + "-male");
            }
        }

        [Test]
        public static void Makro_jen_pro_jedno_okno()
        {
            var w = OpenWith(LabelStep("a"));
            Check.True(w.OnlyInBtn.Value == null, "nové makro hraje kdekoli");
            w.SetOnlyIn("RobloxPlayerBeta");
            Check.Equal("RobloxPlayerBeta", Storage.LoadAll().Macros.Single().OnlyIn, "na disku");
            Check.Equal("RobloxPlayerBeta", w.OnlyInBtn.Value, "na tlačítku");
            Check.True(w.OnlyInBtn.Choices().Any(c => c.Key == null) && w.OnlyInBtn.Choices().Any(c => c.Key == "RobloxPlayerBeta"),
                "v nabídce je „kdekoli“ i zavřený program");
            w.SetOnlyIn(null);
            Check.True(Storage.LoadAll().Macros.Single().OnlyIn == null, "jde zrušit");
            w.Close();
        }

        [Test]
        public static void Stitek_rekne_co_se_deje()
        {
            var steps = new List<MacroAction>
            {
                new MacroAction { Kind = ActionKind.Click }, LabelStep("Věž 1"),
                new MacroAction { Kind = ActionKind.WaitNumber, Value = 5, Note = "peníze na věž" }, new MacroAction { Kind = ActionKind.WaitColor }
            };
            Check.Equal("Přehrávám   ·   krok 1/4", MainWindow.PlayText(steps, 0, 1, 1), "bez značky");
            Check.Equal("Věž 1   ·   čekám: peníze na věž   ·   krok 3/4   ·   průchod 2", MainWindow.PlayText(steps, 2, 2, 0), "čekání s poznámkou");
            Check.Equal("Věž 1   ·   čekám na barvu   ·   krok 4/4   ·   průchod 1/3", MainWindow.PlayText(steps, 3, 1, 3), "čekání bez poznámky");
        }

        /// <summary>Prehraje otevrene makro a pocka na konec. Krok ceka na barvu mimo obrazovku, takze mys ani klavesnici nepouzije.</summary>
        private static void PlayToEnd(MainWindow w, Action during)
        {
            w.HideWindowCheck.IsChecked = false; // okno se nesmi minimalizovat a pak vyskocit pres to, co uzivatel dela
            Click(w.HideWindowCheck);
            Check.True(!Storage.LoadSettings().HideWindow, "okno se při přehrávání neschovává");
            Click(w.PlayBtn);
            Check.Equal("Zastavit", w.PlayBtnText.Text, "přehrává se");
            during();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (w.PlayBtnText.Text != "Přehrát")
            {
                Check.True(sw.ElapsedMilliseconds < 15000, "přehrávání neskončilo");
                System.Threading.Thread.Sleep(20);
                Pump();
            }
        }

        private static MacroAction NeverThere(int timeout)
        {
            return new MacroAction { Kind = ActionKind.WaitColor, X = -90000, AreaWidth = 5, AreaHeight = 5, Timeout = timeout, StopOnTimeout = true, Note = "nikde není" };
        }

        [Test]
        public static void Kdyz_se_makro_zastavi_ulozi_fotku()
        {
            var w = OpenWith(NeverThere(100));
            PlayToEnd(w, () => { });
            string photo = Directory.Exists(StopPhoto.Dir) ? Directory.GetFiles(StopPhoto.Dir).SingleOrDefault() : null;
            Check.True(photo != null, "fotka je uložená");
            Check.True(File.ReadAllText(PlayLog.FilePath).Contains(photo), "v záznamu je, kde fotka leží");
            Check.True(w.NoticeText.Text.Contains("nikde není"), "důvod zůstal: " + w.NoticeText.Text);
            Check.True(w.NoticeBtn.IsVisible && (string)w.NoticeBtn.Content == "Ukázat fotku", "tlačítko na fotku");
            w.Close();
        }

        [Test]
        public static void Kdyz_makro_zastavi_uzivatel_fotka_neni()
        {
            var w = OpenWith(NeverThere(60000));
            PlayToEnd(w, () => Click(w.PlayBtn));
            Check.True(!Directory.Exists(StopPhoto.Dir), "bez fotky");
            Check.True(File.ReadAllText(PlayLog.FilePath).Contains("zastaveno uživatelem"), "zastavil ho uživatel");
            w.Close();
        }

        [Test]
        public static void Nahled_makra_s_pravidly()
        {
            var w = OpenWith(
                new MacroAction { Kind = ActionKind.WaitColor, X = 1950, Y = 1612, Color = 0x29DA43, Tolerance = 30, Watch = true, Then = "Konec zápasu", Note = "tlačítko Restart Match" },
                LabelStep("Věž 1"),
                new MacroAction { Kind = ActionKind.WaitNumber, X = 2280, Y = 2036, AreaWidth = 180, AreaHeight = 56, Value = 1500, Timeout = 900000, StopOnTimeout = true, Note = "peníze na Shotgunnera" },
                new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x33, Scan = KeyNames.ScanFor(0x33), Hold = 60, Delay = 300 },
                new MacroAction { Kind = ActionKind.Click, X = 1291, Y = 1594, Hold = 60, Delay = 300 },
                new MacroAction { Kind = ActionKind.WaitNumber, X = 2280, Y = 2092, AreaWidth = 120, AreaHeight = 48, Value = 1, Timeout = 3000, Else = "Věž 1", Note = "věž stojí" },
                LabelStep("Konec zápasu"),
                new MacroAction { Kind = ActionKind.WaitImage, X = 100, Y = 100, AreaWidth = 300, AreaHeight = 200, Match = 90, Timeout = 5000 },
                new MacroAction { Kind = ActionKind.Jump, Then = "Věž 1", Limit = 3 });
            w.SetOnlyIn("RobloxPlayerBeta");
            w.LoopCheck.IsChecked = true;
            Pump();
            Check.True(w.StepList.ActualHeight > 90, "na kroky zbývá místo: " + w.StepList.ActualHeight);
            Picture(w, "okno-pravidla");
            w.Close();
        }

        // ================================================================ dialogy

        [Test]
        public static void Cekani_na_barvu_se_nastavi_v_dialogu()
        {
            var w = Open();
            var d = new StepDialog(MainWindow.NewWaitColor(), true, w);
            bool ok = Dialog(d, () =>
            {
                Click(ButtonIn(d, "Uložit"));
                Check.Equal(Visibility.Visible, d.ErrorText.Visibility, "bez barvy nejde uložit");
                d.ColorBox.Text = "#2EA043";
                d.WaArea.IsChecked = true;
                d.XBox.Text = "-50"; d.YBox.Text = "10"; d.WBox.Text = "300"; d.HBox.Text = "200";
                d.WcGone.IsChecked = true;
                d.Tol0.IsChecked = true;
                d.TimeoutBox.Text = "0";
                d.ToGo.IsChecked = true;
                Pump();
                Picture(d, "cekani-oblast");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "dialog se uloží");
            var r = d.Result;
            Check.Equal(0x2EA043, r.Color, "barva");
            Check.True(r.IsArea && r.X == -50 && r.AreaWidth == 300 && r.AreaHeight == 200, "oblast");
            Check.True(r.UntilGone && r.Tolerance == 0 && r.Timeout == 0 && !r.StopOnTimeout, "volby");

            var again = new StepDialog(r.Clone(), false, w);
            Dialog(again, () =>
            {
                Check.True(again.WcGone.IsChecked == true && again.WaArea.IsChecked == true && again.Tol0.IsChecked == true &&
                           again.ToGo.IsChecked == true && again.ColorBox.Text == "#2EA043", "volby se znovu načtou");
                again.WaPoint.IsChecked = true;
                Pump();
                Picture(again, "cekani-bod");
            });
            w.Close();
        }

        private static MacroAction LabelStep(string name) { return new MacroAction { Kind = ActionKind.Label, Text = name }; }

        private static MainWindow OpenWith(params MacroAction[] steps)
        {
            var w = Open();
            w.AddRecording(steps.ToList(), null);
            return w;
        }

        [Test]
        public static void Cekani_na_cislo_se_nastavi_v_dialogu()
        {
            var w = OpenWith(LabelStep("Věž 1"), LabelStep("Konec"));
            var d = new StepDialog(MainWindow.NewWaitNumber(), true, w);
            bool ok = Dialog(d, () =>
            {
                Click(ButtonIn(d, "Uložit"));
                Check.Equal(Visibility.Visible, d.ErrorText.Visibility, "bez oblasti nejde uložit");
                using (var bmp = NumberReaderTests.Draw("$1,536", "Arial", 30, System.Drawing.Color.White, System.Drawing.Color.Black))
                    d.UseRegion(700, 300, bmp.Width, bmp.Height, NumberReaderTests.Pixels(bmp));
                Check.True(d.NumberHint.Text.Contains("1536"), "ukáže, co přečetl: " + d.NumberHint.Text);
                d.UseRegion(10, 20, 80, 30, new int[80 * 30]);
                Check.True(d.NumberHint.Text.Contains("nepodařilo"), "upozorní, že tam číslo není: " + d.NumberHint.Text);
                d.NbAtMost.IsChecked = true;
                d.ValueBox.Text = "12";
                d.ThJump.IsChecked = true;
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.IsVisible, "chybí značka, na kterou se má skočit");
                d.ThenPick.Value = "Věž 1";
                d.ToJump.IsChecked = true;
                d.ElsePick.Value = "Konec";
                d.NoteBox.Text = "peníze";
                Pump();
                Picture(d, "cislo");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "uloží se");
            var r = d.Result;
            Check.True(r.X == 10 && r.Y == 20 && r.AreaWidth == 80 && r.AreaHeight == 30, "oblast");
            Check.True(r.Below && r.Value == 12 && r.Then == "Věž 1" && r.Else == "Konec" && !r.Watch && r.Note == "peníze", "volby");
            var again = new StepDialog(r.Clone(), false, w);
            Dialog(again, () => Check.True(again.NbAtMost.IsChecked == true && again.ValueBox.Text == "12" && again.ThJump.IsChecked == true &&
                again.ThenPick.Value == "Věž 1" && again.ToJump.IsChecked == true && again.ElsePick.Value == "Konec", "volby se znovu načtou"));
            w.Close();
        }

        [Test]
        public static void Cekani_na_obrazek_se_nastavi_v_dialogu()
        {
            var w = OpenWith(LabelStep("Konec"));
            var d = new StepDialog(MainWindow.NewWaitImage(), true, w);
            bool ok = Dialog(d, () =>
            {
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.IsVisible, "bez obrázku nejde uložit");
                using (var bmp = NumberReaderTests.Draw("OK 5", "Arial", 40, System.Drawing.Color.White, System.Drawing.Color.SeaGreen))
                    d.UseRegion(5, 6, bmp.Width, bmp.Height, NumberReaderTests.Pixels(bmp));
                Check.True(d.ImagePreview.Source != null, "náhled obrázku");
                d.MatchBox.Text = "85";
                d.RwWatch.IsChecked = true;
                d.ThenPick.Value = "Konec";
                Pump();
                Check.Equal(Visibility.Collapsed, d.TimeoutPanel.Visibility, "hlídání nemá časový limit");
                Picture(d, "obrazek");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "uloží se");
            Check.True(ImagePattern.TryParse(d.Result.Image) != null && d.Result.Match == 85 && d.Result.Watch && d.Result.Then == "Konec", "volby");
            w.Close();
        }

        [Test]
        public static void Srovnani_polohy_se_nastavi_v_dialogu()
        {
            var w = OpenWith(LabelStep("Stavba"));
            var d = new StepDialog(MainWindow.NewAlign(), true, w);
            bool ok = Dialog(d, () =>
            {
                Check.Equal(Visibility.Collapsed, d.ConditionPanel.Visibility, "na pozadí srovnávat nejde");
                Check.Equal(Visibility.Visible, d.AlignTolPanel.Visibility, "odchylka");
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.IsVisible, "bez obrázku nejde uložit");
                using (var bmp = NumberReaderTests.Draw("OK 5", "Arial", 40, System.Drawing.Color.White, System.Drawing.Color.SeaGreen))
                    d.UseRegion(5, 6, bmp.Width, bmp.Height, NumberReaderTests.Pixels(bmp));
                d.AlignTolBox.Text = "9";
                d.ThJump.IsChecked = true;
                d.ThenPick.Value = "Stavba";
                Pump();
                Picture(d, "srovnat");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "uloží se");
            var r = d.Result;
            Check.True(ImagePattern.TryParse(r.Image) != null && r.Tolerance == 9 && r.Match == 60 && r.Then == "Stavba" && !r.Watch && r.AreaWidth > 0, "volby");
            var again = new StepDialog(r.Clone(), false, w);
            Dialog(again, () => Check.True(again.AlignTolBox.Text == "9" && again.ImagePreview.Source != null, "volby se znovu načtou"));
            w.Close();
        }

        [Test]
        public static void Uprava_kroku_nemeni_presne_hodnoty()
        {
            var w = Open();
            var a = new MacroAction { Kind = ActionKind.WaitColor, X = 5, Y = 5, Color = 0x29E800, Tolerance = 20, Timeout = 2500 };
            var d = new StepDialog(a, false, w);
            Dialog(d, () => { d.NoteBox.Text = "tlačítko"; Click(ButtonIn(d, "Uložit")); });
            Check.Equal(20, d.Result.Tolerance, "vlastní tolerance zůstane");
            Check.Equal(2500, d.Result.Timeout, "čas na desetiny zůstane");
            w.Close();
        }

        [Test]
        public static void Nahodna_pauza_se_nastavi_v_dialogu()
        {
            var w = OpenWith(new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x20, Scan = KeyNames.ScanFor(0x20), Hold = 60, Delay = 100 });
            var d = new StepDialog(((MacroAction)w.StepList.Items[0]).Clone(), false, w);
            bool ok = Dialog(d, () =>
            {
                Check.Equal("0", d.DelayRandomBox.Text, "výchozí stav");
                d.DelayBox.Text = "25000";
                d.DelayRandomBox.Text = "45000";
                Check.True(d.DelayHint.Text.Contains("25 s") && d.DelayHint.Text.Contains("1 min 10 s"), "řekne rozmezí: " + d.DelayHint.Text);
                Pump();
                Picture(d, "nahodna-pauza");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok && d.Result.Delay == 25000 && d.Result.DelayRandom == 45000, "uloží se");
            w.ReplaceStep(0, d.Result);
            Picture(w, "okno-nahodna-pauza");
            var bulk = StepDialog.ForDelay(2, 100, w);
            Dialog(bulk, () => Check.Equal(Visibility.Collapsed, bulk.DelayRandomPanel.Visibility, "u více kroků se mění jen pevná pauza"));
            typeof(MainWindow).GetMethod("ZeroDelays_Click", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(w, new object[] { null, null });
            Check.Equal("–", ((MacroAction)w.StepList.Items[0]).DelayText, "zrušení pauz zruší i náhodnou");
            w.Close();
        }

        [Test]
        public static void Znacka_ma_jedinecne_jmeno_a_prejmenovani_opravi_skoky()
        {
            var jump = new MacroAction { Kind = ActionKind.Jump, Then = "Věž 1" };
            var w = OpenWith(LabelStep("Věž 1"), LabelStep("Konec"), jump);
            var d = new StepDialog(LabelStep("Věž 1"), false, w);
            bool ok = Dialog(d, () =>
            {
                d.LabelBox.Text = "";
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.IsVisible, "jméno je povinné");
                d.LabelBox.Text = "konec";
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.ErrorText.Text.Contains("už"), "stejné jméno: " + d.ErrorText.Text);
                Picture(d, "znacka");
                d.LabelBox.Text = "Farma";
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "uloží se");
            w.ReplaceStep(0, d.Result);
            Check.Equal("Farma", ((MacroAction)w.StepList.Items[2]).Then, "skok míří na nové jméno");
            Check.Equal("Farma", Storage.LoadAll().Macros.Single().Actions[2].Then, "i na disku");
            w.Undo();
            Check.Equal("Věž 1", ((MacroAction)w.StepList.Items[2]).Then, "zpět vrátí obojí");
            w.Close();
        }

        [Test]
        public static void Skok_potrebuje_znacku()
        {
            var w = OpenWith(LabelStep("Znovu"));
            var d = new StepDialog(new MacroAction { Kind = ActionKind.Jump }, true, w);
            bool ok = Dialog(d, () =>
            {
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.IsVisible, "bez značky nejde uložit");
                Check.Equal("Znovu", string.Join(",", d.JumpPick.Choices().Select(c => c.Key)), "nabídka značek");
                d.JumpPick.Value = "Znovu";
                d.LimitBox.Text = "5";
                Picture(d, "skok");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok && d.Result.Then == "Znovu" && d.Result.Limit == 5, "uloží se");
            w.Close();
        }

        [Test]
        public static void Zmena_drzeni_prepocita_opakovani()
        {
            var w = Open();
            var a = new MacroAction { Kind = ActionKind.KeyPress, Vk = 0x28, Scan = KeyNames.ScanFor(0x28), Ext = true, Hold = 2000, Repeats = 46 };
            var same = new StepDialog(a.Clone(), false, w);
            Dialog(same, () => Click(ButtonIn(same, "Uložit")));
            Check.Equal(46, same.Result.Repeats, "beze změny zůstane nahraný počet");
            var shorter = new StepDialog(a.Clone(), false, w);
            Dialog(shorter, () => { shorter.HoldBox.Text = "100"; Click(ButtonIn(shorter, "Uložit")); });
            Check.Equal(0, shorter.Result.Repeats, "krátký stisk se neopakuje");
            w.Close();
        }

        [Test]
        public static void Otoceni_kamery_ma_jen_delku()
        {
            var w = Open();
            var turn = new MacroAction { Kind = ActionKind.Turn, Points = new List<MovePoint> { new MovePoint(1, 100, 0), new MovePoint(1, 100, 400) } };
            var d = new StepDialog(turn.Clone(), false, w);
            Dialog(d, () =>
            {
                Check.Equal("Otočení kamery", d.HeaderText.Text, "nadpis");
                Check.Equal(Visibility.Collapsed, d.PosPanel.Visibility, "místo na obrazovce nedává smysl");
                Check.Equal("400", d.MoveDurBox.Text, "délka");
                d.MoveDurBox.Text = "200";
                Picture(d, "otoceni");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.Equal(200, d.Result.MoveDuration, "nová délka");
            Check.Equal(200, d.Result.Points.Sum(p => p.Y), "otočení zůstane");
            w.Close();
        }

        [Test]
        public static void Tempo_textu_jde_zmenit()
        {
            var w = Open();
            var d = new StepDialog(Steps("ahoj")[0], false, w);
            Dialog(d, () =>
            {
                Check.Equal(MacroAction.TextCharDelay.ToString(), d.CharDelayBox.Text, "výchozí tempo");
                d.CharDelayBox.Text = "50";
                Picture(d, "text");
                Click(ButtonIn(d, "Uložit"));
            });
            Check.Equal(200L + 100, d.Result.TotalMs, "délka kroku");
            w.Close();
        }

        [Test]
        public static void Nastaveni_hlida_stejne_klavesy()
        {
            var w = Open();
            var s = new AppSettings();
            var d = new SettingsDialog(s, k => k.Vk == 0x75 ? "Výkaz" : null);
            bool ok = Dialog(d, () =>
            {
                Picture(d, "nastaveni");
                Check.True(d.Problem() == null, "výchozí klávesy jsou v pořádku");
                d.PlayKeyBox.SetHotkey(s.RecordKey);
                Click(ButtonIn(d, "Uložit"));
                Check.Equal(Visibility.Visible, d.ErrorText.Visibility, "stejná klávesa");
                d.PlayKeyBox.SetHotkey(new HotkeyDef(0x75, Mods.None));
                Check.True(d.Problem().Contains("Výkaz"), "klávesa obsazená makrem");
                d.PlayKeyBox.SetHotkey(new HotkeyDef(0x74, Mods.Ctrl));
                d.TrayCheck.IsChecked = true;
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok, "uloží se");
            Check.Equal("Ctrl + F5", s.PlayKey.ToString(), "nová klávesa");
            Check.True(s.CloseToTray, "lišta u hodin");
            w.Close();
        }

        [Test]
        public static void Klavesa_makra_hlida_obsazene()
        {
            var w = Open();
            var d = new HotkeyDialog("Výkaz", null, k => k.Vk == 0x78 ? "nahrávání" : null);
            bool ok = Dialog(d, () =>
            {
                Check.True(d.Problem() != null, "bez klávesy nejde uložit");
                d.KeyBox.SetHotkey(new HotkeyDef(0x78, Mods.None));
                Click(ButtonIn(d, "Uložit"));
                Check.True(d.ErrorText.Text.Contains("nahrávání"), "řekne, kdo ji používá");
                Picture(d, "klavesa-makra");
                d.KeyBox.SetHotkey(new HotkeyDef(0x31, Mods.Ctrl | Mods.Alt));
                Click(ButtonIn(d, "Uložit"));
            });
            Check.True(ok && d.Result.ToString() == "Ctrl + Alt + 1", "uloží se");
            w.Close();
        }
    }
}
