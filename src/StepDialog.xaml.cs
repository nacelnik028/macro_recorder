using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Makra
{
    public partial class StepDialog : Window
    {
        private readonly MacroAction _a;
        private readonly MainWindow _main;
        private readonly bool _bulk;
        private bool _loading = true;
        /// <summary>Text pole s casem po nacteni. Kdyz ho uzivatel nezmeni, zustane i cas na desetiny.</summary>
        private string _loadedTimeout;
        private RadioButton _loadedTolerance;
        private string _image;

        /// <summary>Vysledny krok po stisku Ulozit.</summary>
        public MacroAction Result { get; private set; }

        public StepDialog(MacroAction a, bool isNew, MainWindow main)
            : this(a, isNew, main, false)
        {
        }

        private StepDialog(MacroAction a, bool isNew, MainWindow main, bool bulk)
        {
            InitializeComponent();
            _a = a;
            _main = main;
            _bulk = bulk;
            SourceInitialized += (s, e) => Theme.StyleWindow(this);
            MaxHeight = SystemParameters.WorkArea.Height;
            foreach (var pick in new[] { JumpPick, ThenPick, ElsePick })
            {
                pick.EmptyText = "Vybrat značku…";
                pick.NoChoices = "V makru zatím není žádná značka. Přidej ji přes Přidat krok → Značka.";
                pick.Choices = () => _main.LabelNames().Select(n => new KeyValuePair<string, string>(n, n)).ToList();
                pick.Picked += v => ErrorText.Visibility = Visibility.Collapsed;
            }
            Title = isNew ? "Nový krok" : "Upravit krok";
            KeyBox.KeyCaptured += (s, e) => ErrorText.Visibility = Visibility.Collapsed;
            Load(isNew);
            _loading = false;
            UpdateVisibility();
            Loaded += (s, e) => FocusFirst();
        }

        /// <summary>Hromadna zmena pauzy u vice kroku.</summary>
        public static StepDialog ForDelay(int count, int delay, MainWindow main)
        {
            var a = new MacroAction { Kind = ActionKind.Wait, Delay = delay };
            var d = new StepDialog(a, false, main, true);
            d.Title = "Upravit kroky";
            d.HeaderText.Text = "Pauza u " + count + " " + Fmt.Plural(count, "kroku", "kroků", "kroků");
            d.HeaderSub.Text = "Nastaví stejnou pauzu všem vybraným krokům";
            d.HeaderIcon.Text = "";
            d.DelayLabel.Text = "Pauza před každým z kroků (ms)";
            return d;
        }

        private void Load(bool isNew)
        {
            HeaderIcon.Text = _a.Glyph;
            HeaderSub.Text = isNew ? "Nový krok" : "Úprava kroku";
            switch (_a.Kind)
            {
                case ActionKind.Click:
                case ActionKind.MouseDown:
                case ActionKind.MouseUp: HeaderText.Text = "Klik myší"; break;
                case ActionKind.Wheel: HeaderText.Text = "Kolečko myši"; break;
                case ActionKind.KeyPress:
                case ActionKind.KeyDown:
                case ActionKind.KeyUp: HeaderText.Text = "Klávesa"; break;
                case ActionKind.Text: HeaderText.Text = "Napsat text"; break;
                case ActionKind.Wait: HeaderText.Text = "Pauza"; break;
                case ActionKind.WaitColor: HeaderText.Text = "Čekat na barvu"; break;
                case ActionKind.WaitNumber: HeaderText.Text = "Čekat na číslo"; break;
                case ActionKind.WaitImage: HeaderText.Text = "Čekat na obrázek"; break;
                case ActionKind.Align: HeaderText.Text = "Srovnat polohu"; break;
                case ActionKind.Label: HeaderText.Text = "Značka"; break;
                case ActionKind.Jump: HeaderText.Text = "Skočit na značku"; break;
                case ActionKind.Move: HeaderText.Text = "Pohyb myši"; break;
                case ActionKind.Turn: HeaderText.Text = "Otočení kamery"; break;
            }

            CtClick.IsChecked = _a.Kind == ActionKind.Click || !(_a.Kind == ActionKind.MouseDown || _a.Kind == ActionKind.MouseUp);
            CtDown.IsChecked = _a.Kind == ActionKind.MouseDown;
            CtUp.IsChecked = _a.Kind == ActionKind.MouseUp;

            var btns = new[] { Btn0, Btn1, Btn2, Btn3, Btn4 };
            btns[Math.Max(0, Math.Min(4, _a.Button))].IsChecked = true;

            if (_a.Horizontal) { if (_a.Delta > 0) WhRight.IsChecked = true; else WhLeft.IsChecked = true; }
            else { if (_a.Delta > 0) WhUp.IsChecked = true; else WhDown.IsChecked = true; }
            WheelCountBox.Text = Math.Max(1, Math.Abs(_a.Delta) / 120).ToString();

            if (_a.Kind == ActionKind.Move && _a.Points != null && _a.Points.Count > 0)
            {
                var last = _a.Points[_a.Points.Count - 1];
                XBox.Text = last.X.ToString();
                YBox.Text = last.Y.ToString();
                PosLabel.Text = "Kam pohyb skončí";
            }
            else
            {
                XBox.Text = _a.X.ToString();
                YBox.Text = _a.Y.ToString();
            }

            MoveDurBox.Text = _a.MoveDuration.ToString();

            KeyBox.SetKey(_a.Vk, _a.Scan, _a.Ext, _a.Modifiers);
            KtPress.IsChecked = _a.Kind == ActionKind.KeyPress || !(_a.Kind == ActionKind.KeyDown || _a.Kind == ActionKind.KeyUp);
            KtDown.IsChecked = _a.Kind == ActionKind.KeyDown;
            KtUp.IsChecked = _a.Kind == ActionKind.KeyUp;

            (_a.UntilGone ? WcGone : WcAppear).IsChecked = true;
            if (_a.Kind == ActionKind.WaitImage)
            {
                WcAppear.Content = "Až se obrázek objeví";
                WcGone.Content = "Až obrázek zmizí";
            }
            (_a.Watch ? RwWatch : RwWait).IsChecked = true;
            (_a.IsArea ? WaArea : WaPoint).IsChecked = true;
            // u cisla a obrazku musi oblast nekdo vybrat, u barvy je to jen prednastavena velikost
            string noArea = IsColorKind ? "100" : "";
            WBox.Text = _a.IsArea ? Math.Max(1, _a.AreaWidth).ToString() : noArea;
            HBox.Text = _a.IsArea ? Math.Max(1, _a.AreaHeight).ToString() : noArea;
            ColorBox.Text = isNew ? "" : _a.ColorText; // novy krok nesmi jit ulozit bez vybrane barvy
            _loadedTolerance = _a.Tolerance < 8 ? Tol0 : _a.Tolerance < 32 ? Tol1 : Tol2;
            _loadedTolerance.IsChecked = true;
            TimeoutBox.Text = _loadedTimeout = ((_a.Timeout + 999L) / 1000).ToString();
            (_a.Else != null ? ToJump : _a.StopOnTimeout ? ToStop : ToGo).IsChecked = true;
            ElsePick.Value = _a.Else;
            (_a.Then != null ? ThJump : ThGo).IsChecked = true;
            ThenPick.Value = JumpPick.Value = _a.Then;
            LimitBox.Text = _a.Limit.ToString();
            LabelBox.Text = _a.IsLabel ? _a.Text ?? "" : "";
            NoteBox.Text = _a.Note ?? "";
            UpdateSwatch();

            (_a.Below ? NbAtMost : NbAtLeast).IsChecked = true;
            ValueBox.Text = _a.Value.ToString();
            MatchBox.Text = _a.Match.ToString();
            AlignTolBox.Text = _a.Tolerance.ToString();
            ShowImage(_a.Image);

            TextValueBox.Text = _a.Text ?? "";
            CharDelayBox.Text = _a.EffectiveCharDelay.ToString();
            HoldBox.Text = _a.Hold.ToString();
            DelayBox.Text = _a.Delay.ToString();
            DelayRandomBox.Text = _a.DelayRandom.ToString();
            Show(DelayRandomPanel, !_bulk);
            if (_a.Kind == ActionKind.Wait) DelayLabel.Text = "Jak dlouho čekat (ms)";
            UpdateDelayHint();
        }

        private bool IsMouseKind { get { return _a.Kind == ActionKind.Click || _a.Kind == ActionKind.MouseDown || _a.Kind == ActionKind.MouseUp; } }
        private bool IsKeyKind { get { return _a.IsKey; } }
        private bool IsColorKind { get { return _a.Kind == ActionKind.WaitColor; } }
        private bool IsNumberKind { get { return _a.Kind == ActionKind.WaitNumber; } }
        private bool IsImageKind { get { return _a.HasImage; } }
        private bool IsAlignKind { get { return _a.Kind == ActionKind.Align; } }

        /// <summary>Krok se diva na oblast, ne na jeden bod.</summary>
        private bool UsesArea { get { return IsNumberKind || IsImageKind || (IsColorKind && WaArea.IsChecked == true); } }

        private void UpdateVisibility()
        {
            Show(ClickTypePanel, !_bulk && IsMouseKind);
            Show(ButtonPanel, !_bulk && IsMouseKind);
            Show(WheelPanel, !_bulk && _a.Kind == ActionKind.Wheel);
            Show(PosPanel, !_bulk && (IsMouseKind || _a.Kind == ActionKind.Wheel || _a.Kind == ActionKind.Move || _a.IsCondition));
            bool watch = RwWatch.IsChecked == true, condition = !_bulk && _a.IsCondition;
            Show(LabelPanel, !_bulk && _a.IsLabel);
            Show(JumpPanel, !_bulk && _a.Kind == ActionKind.Jump);
            Show(ConditionPanel, condition && !IsAlignKind);
            Show(AlignPanel, !_bulk && IsAlignKind);
            Show(AlignTolPanel, IsAlignKind);
            Show(MatchHint, !IsAlignKind);
            Show(AppearPanel, IsColorKind || IsImageKind);
            Show(WherePanel, IsColorKind);
            Show(ColorPanel, !_bulk && IsColorKind);
            Show(NumberPanel, !_bulk && IsNumberKind);
            Show(ImagePanel, !_bulk && IsImageKind);
            Show(ThenPanel, condition);
            Show(ThenChips, !watch);
            Show(ThenPick, watch || ThJump.IsChecked == true);
            ThenLabel.Text = watch ? "Když nastane, skočit na značku" : IsAlignKind ? "Až postava stojí na místě" : "Až se to stane";
            Show(TimeoutPanel, condition && !watch);
            Show(ElsePick, ToJump.IsChecked == true);
            Show(NotePanel, !_bulk);
            bool area = UsesArea;
            Show(AreaPanel, area);
            Show(PickColorBtn, area);
            if (_a.IsCondition)
            {
                PosLabel.Text = area ? "Levý horní roh a velikost oblasti" : "Bod na obrazovce";
                CaptureBtn.Content = area ? "Vybrat tažením" : "Nabrat místo i barvu";
            }
            Show(MoveDurPanel, !_bulk && (_a.Kind == ActionKind.Move || _a.Kind == ActionKind.Turn));
            Show(KeyPanel, !_bulk && IsKeyKind);
            Show(TextPanel, !_bulk && _a.Kind == ActionKind.Text);
            bool hold = (IsMouseKind && CtClick.IsChecked == true) || (IsKeyKind && KtPress.IsChecked == true);
            Show(HoldPanel, !_bulk && hold);
        }

        private static void Show(UIElement e, bool visible)
        {
            e.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void FocusFirst()
        {
            if (_bulk || _a.Kind == ActionKind.Wait) { DelayBox.Focus(); DelayBox.SelectAll(); }
            else if (_a.Kind == ActionKind.Text) TextValueBox.Focus();
            else if (IsKeyKind && KeyBox.Vk == 0) KeyBox.Focus();
            else if (_a.IsLabel) { LabelBox.Focus(); LabelBox.SelectAll(); }
        }

        private void Type_Checked(object sender, RoutedEventArgs e)
        {
            if (!_loading) UpdateVisibility();
        }

        private void Digits_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void SignedDigits_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(c => char.IsDigit(c) || c == '-');
        }

        private void DelayBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateDelayHint();
        }

        private void UpdateDelayHint()
        {
            if (DelayHint == null || DelayRandomBox == null) return;
            int v, extra;
            int.TryParse(DelayBox.Text, out v);
            int.TryParse(DelayRandomBox.Text, out extra);
            DelayHint.Text = extra > 0 ? "= pokaždé jinak, " + Fmt.Ms(v) + " až " + Fmt.Ms((long)v + extra)
                : v >= 1000 ? "= " + Fmt.Ms(v) : "1000 ms = 1 sekunda";
        }

        // ---------------------------------------------------------------- zamereni

        private void Capture_Click(object sender, RoutedEventArgs e)
        {
            if (UsesArea)
            {
                _main.CaptureRegion((ok, x, y, w, h, px) =>
                {
                    if (ok) UseRegion(x, y, w, h, px);
                    Activate();
                });
                return;
            }
            _main.CapturePoint((ok, x, y, color) =>
            {
                if (ok)
                {
                    XBox.Text = x.ToString();
                    YBox.Text = y.ToString();
                    if (IsColorKind) UseColor(color);
                    ErrorText.Visibility = Visibility.Collapsed;
                }
                Activate();
            });
        }

        /// <summary>Uzivatel vybral oblast.</summary>
        /// <param name="px">Co v ni bylo videt, null = nejde precist.</param>
        internal void UseRegion(int x, int y, int w, int h, int[] px)
        {
            XBox.Text = x.ToString();
            YBox.Text = y.ToString();
            WBox.Text = w.ToString();
            HBox.Text = h.ToString();
            ErrorText.Visibility = Visibility.Collapsed;
            if (IsNumberKind)
            {
                int? n = NumberReader.Read(px, w, h);
                NumberHint.Text = n.HasValue
                    ? "Teď je tam číslo " + n.Value + "."
                    : "Číslo se tam teď nepodařilo přečíst. Vyber oblast těsně kolem něj, bez dalších znaků vlevo.";
            }
            if (IsImageKind && px != null) ShowImage(ImagePattern.FromPixels(px, w, h, IsAlignKind ? ImagePattern.MaxSideAlign : ImagePattern.MaxSide).ToString());
        }

        private void ShowImage(string image)
        {
            var p = ImagePattern.TryParse(image);
            _image = p == null ? null : image;
            Show(ImageHint, p == null);
            ImagePreview.Source = null;
            if (p == null) return;
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.StreamSource = new System.IO.MemoryStream(Convert.FromBase64String(image));
            bmp.EndInit();
            ImagePreview.Source = bmp;
        }

        private void PickColor_Click(object sender, RoutedEventArgs e)
        {
            _main.CapturePoint((ok, x, y, color) =>
            {
                if (ok) UseColor(color);
                Activate();
            });
        }

        private void UseColor(int? color)
        {
            if (color.HasValue) ColorBox.Text = "#" + color.Value.ToString("X6");
        }

        private void ColorBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSwatch();
            if (!_loading) ErrorText.Visibility = Visibility.Collapsed;
        }

        private void UpdateSwatch()
        {
            int c;
            if (Swatch == null) return;
            Swatch.Background = ScreenColor.TryParse(ColorBox.Text, out c)
                ? new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c))
                : null;
        }

        // ---------------------------------------------------------------- ulozeni

        private bool Fail(string msg, Control focus)
        {
            ErrorText.Text = msg;
            ErrorText.Visibility = Visibility.Visible;
            if (focus != null)
            {
                focus.Focus();
                var tb = focus as TextBox;
                if (tb != null) tb.SelectAll();
            }
            return false;
        }

        private bool ReadInt(TextBox box, int min, int max, string what, out int value)
        {
            if (!int.TryParse((box.Text ?? "").Trim(), out value) || value < min || value > max)
                return Fail(what + " musí být číslo od " + min + " do " + max + ".", box);
            return true;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            var r = _a;
            int delay;
            if (!ReadInt(DelayBox, 0, 3600000, _a.Kind == ActionKind.Wait ? "Délka pauzy" : "Pauza", out delay)) return;
            r.Delay = delay;
            int random;
            if (!ReadInt(DelayRandomBox, 0, 3600000, "Náhodná část pauzy", out random)) return;
            r.DelayRandom = random;

            if (_bulk)
            {
                Result = r;
                DialogResult = true;
                return;
            }

            if (PosPanel.Visibility == Visibility.Visible)
            {
                int x, y;
                if (!ReadInt(XBox, -100000, 100000, "Souřadnice X", out x)) return;
                if (!ReadInt(YBox, -100000, 100000, "Souřadnice Y", out y)) return;
                if (r.Kind == ActionKind.Move) ReshapeMove(r, x, y);
                else { r.X = x; r.Y = y; }
            }

            r.Note = string.IsNullOrWhiteSpace(NoteBox.Text) ? null : NoteBox.Text.Trim();

            if (HoldPanel.Visibility == Visibility.Visible)
            {
                int hold;
                if (!ReadInt(HoldBox, 0, 600000, "Doba držení", out hold)) return;
                if (IsKeyKind && hold != r.Hold)
                    r.Repeats = KeyNames.IsModifier(KeyBox.Vk) ? 0 : KeyRepeat.CountFor(hold);
                r.Hold = hold;
            }

            if (IsMouseKind)
            {
                r.Kind = CtDown.IsChecked == true ? ActionKind.MouseDown : CtUp.IsChecked == true ? ActionKind.MouseUp : ActionKind.Click;
                var btns = new[] { Btn0, Btn1, Btn2, Btn3, Btn4 };
                for (int i = 0; i < btns.Length; i++) if (btns[i].IsChecked == true) r.Button = i;
            }
            else if (r.Kind == ActionKind.Wheel)
            {
                int count;
                if (!ReadInt(WheelCountBox, 1, 100, "Počet otočení", out count)) return;
                bool positive = WhUp.IsChecked == true || WhRight.IsChecked == true;
                r.Horizontal = WhLeft.IsChecked == true || WhRight.IsChecked == true;
                r.Delta = (positive ? 1 : -1) * count * 120;
            }
            else if (IsKeyKind)
            {
                if (KeyBox.Vk == 0) { Fail("Klikni do pole Klávesa a stiskni klávesu, kterou má makro zmáčknout.", KeyBox); return; }
                r.Vk = KeyBox.Vk;
                r.Scan = KeyBox.Scan;
                r.Ext = KeyBox.Ext;
                r.Modifiers = KeyBox.Modifiers;
                r.Kind = KtDown.IsChecked == true ? ActionKind.KeyDown : KtUp.IsChecked == true ? ActionKind.KeyUp : ActionKind.KeyPress;
            }
            else if (r.Kind == ActionKind.Text)
            {
                if (string.IsNullOrEmpty(TextValueBox.Text)) { Fail("Napiš text, který se má napsat.", TextValueBox); return; }
                int tempo;
                if (!ReadInt(CharDelayBox, 1, 10000, "Tempo psaní", out tempo)) return;
                r.Text = TextValueBox.Text;
                r.CharDelay = tempo;
            }
            else if (r.IsLabel)
            {
                string name = (LabelBox.Text ?? "").Trim();
                if (name.Length == 0) { Fail("Napiš jméno značky, třeba „Začátek“.", LabelBox); return; }
                if (!Labels.Same(name, r.Text) && _main.LabelNames().Exists(n => Labels.Same(n, name)))
                {
                    Fail("Značka „" + name + "“ už v makru je, vyber jiné jméno.", LabelBox);
                    return;
                }
                r.Text = name;
            }
            else if (r.Kind == ActionKind.Jump)
            {
                int limit;
                if (JumpPick.Value == null) { Fail("Vyber značku, na kterou se má skočit.", JumpPick); return; }
                if (!ReadInt(LimitBox, 0, 1000000, "Počet skoků", out limit)) return;
                r.Then = JumpPick.Value;
                r.Limit = limit;
            }
            else if (r.IsCondition)
            {
                if (!ReadCondition(r)) return;
            }
            else if (r.Kind == ActionKind.Move || r.Kind == ActionKind.Turn)
            {
                int dur;
                if (!ReadInt(MoveDurBox, 0, 600000, "Délka pohybu", out dur)) return;
                RescaleMove(r, dur);
            }

            Result = r;
            DialogResult = true;
        }

        private bool ReadCondition(MacroAction r)
        {
            int w = 0, h = 0;
            if (IsColorKind)
            {
                int color;
                if (!ScreenColor.TryParse(ColorBox.Text, out color))
                    return Fail("Vyber barvu tlačítkem „" + (PickColorBtn.Visibility == Visibility.Visible ? PickColorBtn.Content : CaptureBtn.Content) +
                                "“, nebo ji napiš, třeba #FF8800.", ColorBox);
                r.Color = color;
                if (_loadedTolerance.IsChecked != true)
                    r.Tolerance = Tol0.IsChecked == true ? 0 : Tol1.IsChecked == true ? 16 : 48;
            }
            if (IsImageKind && _image == null) return Fail("Vyber obrázek tlačítkem „" + CaptureBtn.Content + "“.", null);
            if (IsNumberKind && WBox.Text.Length == 0) return Fail("Vyber oblast s číslem tlačítkem „" + CaptureBtn.Content + "“.", null);
            if (UsesArea)
            {
                if (!ReadInt(WBox, 1, 100000, "Šířka oblasti", out w)) return false;
                if (!ReadInt(HBox, 1, 100000, "Výška oblasti", out h)) return false;
            }
            if (IsNumberKind)
            {
                int value;
                if (!ReadInt(ValueBox, 0, 999999999, "Číslo", out value)) return false;
                r.Value = value;
                r.Below = NbAtMost.IsChecked == true;
            }
            if (IsImageKind)
            {
                int match;
                if (!ReadInt(MatchBox, 1, 100, "Shoda", out match)) return false;
                r.Image = _image;
                r.Match = match;
                int off;
                if (IsAlignKind)
                {
                    if (!ReadInt(AlignTolBox, 2, 255, "Povolená odchylka", out off)) return false;
                    r.Tolerance = off;
                }
            }
            r.AreaWidth = w;
            r.AreaHeight = h;
            r.UntilGone = !IsNumberKind && WcGone.IsChecked == true;
            return ReadOutcome(r);
        }

        /// <summary>Co se stane po splneni a po vyprseni casu.</summary>
        private bool ReadOutcome(MacroAction r)
        {
            bool watch = RwWatch.IsChecked == true;
            bool jump = watch || ThJump.IsChecked == true, jumpElse = !watch && ToJump.IsChecked == true;
            if (jump && ThenPick.Value == null) return Fail("Vyber značku, na kterou se má skočit, až se to stane.", ThenPick);
            if (jumpElse && ElsePick.Value == null) return Fail("Vyber značku, na kterou se má skočit, když se makro nedočká.", ElsePick);
            if (!watch)
            {
                int timeout;
                if (!ReadInt(TimeoutBox, 0, 86400, "Nejdelší čekání", out timeout)) return false;
                if (TimeoutBox.Text != _loadedTimeout) r.Timeout = timeout * 1000;
                r.StopOnTimeout = ToStop.IsChecked == true;
            }
            r.Watch = watch;
            r.Then = jump ? ThenPick.Value : null;
            r.Else = jumpElse ? ElsePick.Value : null;
            return true;
        }

        /// <summary>Posune konec drahy na novy bod, zbytek drahy plynule dorovna.</summary>
        private static void ReshapeMove(MacroAction m, int x, int y)
        {
            if (m.Points == null || m.Points.Count == 0)
            {
                m.Points = new List<MovePoint> { new MovePoint(x, y, 0) };
                return;
            }
            var last = m.Points[m.Points.Count - 1];
            int dx = x - last.X, dy = y - last.Y;
            if (dx == 0 && dy == 0) return;
            int n = m.Points.Count;
            for (int i = 0; i < n; i++)
            {
                double f = n == 1 ? 1.0 : (double)i / (n - 1);
                m.Points[i].X += (int)Math.Round(dx * f);
                m.Points[i].Y += (int)Math.Round(dy * f);
            }
        }

        private static void RescaleMove(MacroAction m, int newDur)
        {
            if (m.Points == null || m.Points.Count < 2) return;
            int old = m.MoveDuration;
            if (old == newDur) return;
            int n = m.Points.Count - 1;
            double acc = 0;
            int assigned = 0;
            for (int i = 1; i <= n; i++)
            {
                acc += old > 0 ? m.Points[i].T * (double)newDur / old : (double)newDur / n;
                int t = (int)Math.Round(acc) - assigned;
                m.Points[i].T = Math.Max(0, t);
                assigned += m.Points[i].T;
            }
        }
    }
}
