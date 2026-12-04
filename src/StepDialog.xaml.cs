using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Makra
{
    public partial class StepDialog : Window
    {
        private readonly MacroAction _a;
        private readonly MainWindow _main;
        private readonly bool _bulk;
        private bool _loading = true;

        private int _keyVk, _keyScan;
        private bool _keyExt;
        private Mods _keyMods;
        private int _pendingModVk;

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
            Title = isNew ? "Nový krok" : "Upravit krok";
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
                case ActionKind.Move: HeaderText.Text = "Pohyb myši"; break;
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
                MoveDurBox.Text = _a.MoveDuration.ToString();
                PosLabel.Text = "Kam pohyb skončí";
            }
            else
            {
                XBox.Text = _a.X.ToString();
                YBox.Text = _a.Y.ToString();
            }

            _keyVk = _a.Vk;
            _keyScan = _a.Scan;
            _keyExt = _a.Ext;
            _keyMods = _a.Modifiers;
            ShowKey();
            KtPress.IsChecked = _a.Kind == ActionKind.KeyPress || !(_a.Kind == ActionKind.KeyDown || _a.Kind == ActionKind.KeyUp);
            KtDown.IsChecked = _a.Kind == ActionKind.KeyDown;
            KtUp.IsChecked = _a.Kind == ActionKind.KeyUp;

            TextValueBox.Text = _a.Text ?? "";
            HoldBox.Text = _a.Hold.ToString();
            DelayBox.Text = _a.Delay.ToString();
            if (_a.Kind == ActionKind.Wait) DelayLabel.Text = "Jak dlouho čekat (ms)";
            UpdateDelayHint();
        }

        private bool IsMouseKind { get { return _a.Kind == ActionKind.Click || _a.Kind == ActionKind.MouseDown || _a.Kind == ActionKind.MouseUp; } }
        private bool IsKeyKind { get { return _a.IsKey; } }

        private void UpdateVisibility()
        {
            Show(ClickTypePanel, !_bulk && IsMouseKind);
            Show(ButtonPanel, !_bulk && IsMouseKind);
            Show(WheelPanel, !_bulk && _a.Kind == ActionKind.Wheel);
            Show(PosPanel, !_bulk && (IsMouseKind || _a.Kind == ActionKind.Wheel || _a.Kind == ActionKind.Move));
            Show(MoveDurPanel, !_bulk && _a.Kind == ActionKind.Move);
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
            else if (IsKeyKind && _keyVk == 0) KeyBox.Focus();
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
            if (DelayHint == null) return;
            int v;
            DelayHint.Text = int.TryParse(DelayBox.Text, out v) && v >= 1000 ? "= " + Fmt.Ms(v) : "1000 ms = 1 sekunda";
        }

        // ---------------------------------------------------------------- zamereni

        private void Capture_Click(object sender, RoutedEventArgs e)
        {
            _main.CapturePoint((ok, x, y) =>
            {
                if (ok)
                {
                    XBox.Text = x.ToString();
                    YBox.Text = y.ToString();
                    ErrorText.Visibility = Visibility.Collapsed;
                }
                Activate();
            });
        }

        // ---------------------------------------------------------------- klavesa

        private void ShowKey()
        {
            KeyBox.Text = _keyVk == 0
                ? (KeyBox.IsKeyboardFocused ? "Stiskni klávesu…" : "Klikni sem a stiskni klávesu")
                : KeyNames.Combo(_keyMods, _keyVk, _keyScan, _keyExt);
        }

        private void KeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) { ShowKey(); }
        private void KeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) { _pendingModVk = 0; ShowKey(); }

        private static Key RealKey(KeyEventArgs e)
        {
            if (e.Key == Key.System) return e.SystemKey;
            if (e.Key == Key.ImeProcessed) return e.ImeProcessedKey;
            if (e.Key == Key.DeadCharProcessed) return e.DeadCharProcessedKey;
            return e.Key;
        }

        private void KeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            int vk = KeyInterop.VirtualKeyFromKey(RealKey(e));
            if (vk == 0) return;
            if (KeyNames.IsModifier(vk))
            {
                if (!e.IsRepeat) _pendingModVk = vk;
                return;
            }
            _pendingModVk = 0;
            var m = Keyboard.Modifiers;
            Mods mods = Mods.None;
            if ((m & ModifierKeys.Control) != 0) mods |= Mods.Ctrl;
            if ((m & ModifierKeys.Shift) != 0) mods |= Mods.Shift;
            if ((m & ModifierKeys.Alt) != 0) mods |= Mods.Alt;
            if ((m & ModifierKeys.Windows) != 0) mods |= Mods.Win;
            SetKey(vk, mods);
        }

        private void KeyBox_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            int vk = KeyInterop.VirtualKeyFromKey(RealKey(e));
            if (_pendingModVk != 0 && KeyNames.IsModifier(vk))
            {
                // samotny modifikator (napr. jen Shift)
                SetKey(_pendingModVk, Mods.None);
                _pendingModVk = 0;
            }
        }

        private void SetKey(int vk, Mods mods)
        {
            _keyVk = vk;
            _keyScan = KeyNames.ScanFor(vk);
            _keyExt = KeyNames.IsExtended(vk);
            _keyMods = mods;
            ErrorText.Visibility = Visibility.Collapsed;
            ShowKey();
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

            if (HoldPanel.Visibility == Visibility.Visible)
            {
                int hold;
                if (!ReadInt(HoldBox, 0, 600000, "Doba držení", out hold)) return;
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
                if (_keyVk == 0) { Fail("Klikni do pole Klávesa a stiskni klávesu, kterou má makro zmáčknout.", KeyBox); return; }
                r.Vk = _keyVk;
                r.Scan = _keyScan;
                r.Ext = _keyExt;
                r.Modifiers = _keyMods;
                r.Kind = KtDown.IsChecked == true ? ActionKind.KeyDown : KtUp.IsChecked == true ? ActionKind.KeyUp : ActionKind.KeyPress;
            }
            else if (r.Kind == ActionKind.Text)
            {
                if (string.IsNullOrEmpty(TextValueBox.Text)) { Fail("Napiš text, který se má napsat.", TextValueBox); return; }
                r.Text = TextValueBox.Text;
            }
            else if (r.Kind == ActionKind.Move)
            {
                int dur;
                if (!ReadInt(MoveDurBox, 0, 600000, "Délka pohybu", out dur)) return;
                RescaleMove(r, dur);
            }

            Result = r;
            DialogResult = true;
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
