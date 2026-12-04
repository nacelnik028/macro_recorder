using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Makra
{
    public partial class MainWindow : Window
    {
        private enum Mode { Idle, Recording, Playing }

        private readonly ObservableCollection<Macro> _macros = new ObservableCollection<Macro>();
        private ObservableCollection<MacroAction> _steps = new ObservableCollection<MacroAction>();
        private readonly Stack<List<MacroAction>> _undo = new Stack<List<MacroAction>>();
        private readonly AppSettings _settings;
        private readonly InputHooks _hooks;
        private readonly Player _player = new Player();
        private readonly DispatcherTimer _recTimer;
        private Overlay _overlay;

        private Macro _current;
        private Macro _playingMacro;
        private Macro _appendTarget;
        private MacroAction _currentStep;
        private Mode _mode = Mode.Idle;
        private bool _loading;
        private bool _hidWindow;
        private WindowState _stateBeforeHide = WindowState.Normal;
        private DateTime _recStart;
        private int _modalDepth;
        private int _lastStepTick;
        private int _playRepeat;

        private Action<bool, int, int> _captureDone;
        private WindowState _stateBeforeCapture;

        public MainWindow()
        {
            InitializeComponent();

            _settings = Storage.LoadSettings();
            ApplyWindowPlacement();

            _loading = true;
            HideWindowCheck.IsChecked = _settings.HideWindow;
            RecordMovesCheck.IsChecked = _settings.RecordMoves;
            _loading = false;

            foreach (var m in Storage.LoadAll()) _macros.Add(m);
            MacroList.ItemsSource = _macros;
            StepList.ItemsSource = _steps;

            _hooks = new InputHooks(Dispatcher);
            _hooks.HotkeyPressed += OnHotkey;
            _hooks.PointCaptured += (x, y) => FinishCapture(true, x, y);
            _hooks.CaptureCancelled += () => FinishCapture(false, 0, 0);
            _hooks.Start();

            _player.StepStarted += OnPlayerStep;
            _player.Finished += cancelled => Dispatcher.BeginInvoke(new Action(() => OnPlaybackFinished(cancelled)));

            _recTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _recTimer.Tick += (s, e) => UpdateRecordingStatus();

            SourceInitialized += (s, e) => Theme.StyleWindow(this);
            Theme.Changed += () => Theme.StyleWindow(this);
            Closing += OnClosing;
            KeyDown += Window_KeyDown;

            if (_macros.Count > 0) MacroList.SelectedIndex = 0;
            else ShowMacro(null);
            UpdateMacroCount();
            SetStatus("Připraveno. Klávesa F9 spustí nahrávání.");
        }

        // ================================================================ okno

        private void ApplyWindowPlacement()
        {
            Width = Math.Max(MinWidth, _settings.Width > 0 ? _settings.Width : 1040);
            Height = Math.Max(MinHeight, _settings.Height > 0 ? _settings.Height : 680);
            if (_settings.HasPosition)
            {
                double l = _settings.Left, t = _settings.Top;
                bool visible = l + 100 > SystemParameters.VirtualScreenLeft &&
                               t + 50 > SystemParameters.VirtualScreenTop &&
                               l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
                               t + 50 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
                if (visible)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = l;
                    Top = t;
                }
            }
            if (_settings.Maximized) WindowState = WindowState.Maximized;
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_mode == Mode.Recording) StopRecording(true);
            if (_mode == Mode.Playing) _player.Stop();
            CommitName();

            Rect b = (WindowState == WindowState.Normal) ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!b.IsEmpty)
            {
                _settings.HasPosition = true;
                _settings.Left = b.Left;
                _settings.Top = b.Top;
                _settings.Width = b.Width;
                _settings.Height = b.Height;
            }
            _settings.Maximized = WindowState == WindowState.Maximized;
            Storage.SaveSettings(_settings);

            _hooks.Dispose();
            if (_overlay != null) _overlay.Close();
        }

        private Overlay OverlayWin
        {
            get
            {
                if (_overlay == null) _overlay = new Overlay();
                return _overlay;
            }
        }

        private void HideMain()
        {
            if (WindowState == WindowState.Minimized) return;
            _stateBeforeHide = WindowState;
            _hidWindow = true;
            WindowState = WindowState.Minimized;
        }

        private void RestoreMain()
        {
            if (!_hidWindow) return;
            _hidWindow = false;
            WindowState = _stateBeforeHide;
            Activate();
        }

        private void SetStatus(string text)
        {
            StatusText.Text = text;
        }

        private Color ResColor(string key)
        {
            object o = Application.Current.Resources[key + "Color"];
            return o is Color ? (Color)o : Colors.DodgerBlue;
        }

        // ================================================================ zkratky

        private void OnHotkey(Hotkey k)
        {
            if (_modalDepth > 0 || _captureDone != null) return;
            switch (k)
            {
                case Hotkey.Record:
                    if (_mode == Mode.Idle) StartRecording(null);
                    else if (_mode == Mode.Recording) StopRecording(false);
                    break;
                case Hotkey.Play:
                    if (_mode == Mode.Idle) StartPlayback();
                    else if (_mode == Mode.Playing) _player.Stop();
                    break;
                case Hotkey.Stop:
                    if (_mode == Mode.Playing) _player.Stop();
                    break;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && _mode == Mode.Idle)
            {
                Undo();
                e.Handled = true;
            }
        }

        // ================================================================ nahravani

        private void Record_Click(object sender, RoutedEventArgs e)
        {
            if (_mode == Mode.Idle) StartRecording(null);
            else if (_mode == Mode.Recording) StopRecording(true);
        }

        private void RecordAppend_Click(object sender, RoutedEventArgs e)
        {
            if (_mode == Mode.Idle && _current != null) StartRecording(_current);
        }

        private void StartRecording(Macro appendTo)
        {
            CommitName();
            _appendTarget = appendTo;
            _mode = Mode.Recording;
            _recStart = DateTime.Now;
            _hooks.StartRecording(_settings.RecordMoves);

            RecordBtnText.Text = "Zastavit nahrávání";
            RecordBtn.Tag = "";
            SetBusyUi(true);

            OverlayWin.ShowState("Nahrávám", "F9 = zastavit", ResColor("Record"), true);
            if (_settings.HideWindow) HideMain();
            _recTimer.Start();
            UpdateRecordingStatus();
        }

        private void UpdateRecordingStatus()
        {
            if (_mode != Mode.Recording) return;
            int n = _hooks.RecordedActionCount;
            var el = DateTime.Now - _recStart;
            string time = ((int)el.TotalMinutes) + ":" + el.Seconds.ToString("00");
            string text = "Nahrávám   " + time + "   ·   " + n + " " + Fmt.Plural(n, "akce", "akce", "akcí");
            OverlayWin.SetText(text);
            SetStatus(text + "  –  zastavíš klávesou F9");
        }

        private void StopRecording(bool byButton)
        {
            var raw = _hooks.StopRecording();
            _recTimer.Stop();
            if (_overlay != null) _overlay.Hide();
            _mode = Mode.Idle;
            RecordBtnText.Text = "Nahrát nové makro";
            RecordBtn.Tag = "";
            SetBusyUi(false);
            RestoreMain();

            var actions = Recorder.Compact(raw, byButton);
            if (actions.Count == 0)
            {
                SetStatus("Nic se nenahrálo. Zkus to znovu – F9 spustí nahrávání.");
                return;
            }

            if (_appendTarget != null)
            {
                var m = _appendTarget;
                _appendTarget = null;
                actions[0].Delay = 300;
                if (m == _current) PushUndo();
                m.Actions.AddRange(actions);
                Storage.Save(m);
                m.Refresh();
                if (m == _current)
                {
                    int first = _steps.Count;
                    ShowMacro(m, true);
                    if (first < _steps.Count)
                    {
                        StepList.SelectedItem = _steps[first];
                        StepList.ScrollIntoView(_steps[_steps.Count - 1]);
                    }
                }
                SetStatus("Přidáno " + actions.Count + " " + Fmt.Plural(actions.Count, "krok", "kroky", "kroků") +
                          " na konec makra „" + m.Name + "“.");
            }
            else
            {
                var m = new Macro();
                m.Name = NextName();
                m.Actions = actions;
                Storage.Save(m);
                _macros.Insert(0, m);
                MacroList.SelectedItem = m;
                MacroList.ScrollIntoView(m);
                UpdateMacroCount();
                SetStatus("Uloženo jako „" + m.Name + "“ (" + actions.Count + " " +
                          Fmt.Plural(actions.Count, "krok", "kroky", "kroků") + "). Kliknutím na název ho přejmenuješ.");
            }
        }

        private string NextName()
        {
            int n = 1;
            while (_macros.Any(x => x.Name == "Makro " + n)) n++;
            return "Makro " + n;
        }

        // ================================================================ prehravani

        private void Play_Click(object sender, RoutedEventArgs e)
        {
            if (_mode == Mode.Idle) StartPlayback();
            else if (_mode == Mode.Playing) _player.Stop();
        }

        private void StartPlayback()
        {
            if (_current == null || _current.Actions.Count == 0)
            {
                SetStatus("Vyber makro s alespoň jedním krokem, které chceš přehrát.");
                return;
            }
            CommitName();
            var copy = _current.Actions.Select(a => a.Clone()).ToList();
            _playingMacro = _current;
            _playRepeat = _current.Repeat;
            _mode = Mode.Playing;
            _hooks.Playing = true;

            PlayBtnText.Text = "Zastavit";
            PlayBtnKey.Text = "Esc";
            PlayBtn.Tag = "";
            SetBusyUi(true);

            OverlayWin.ShowState("Přehrávám", "Esc = zastavit", ResColor("Accent"), false);
            SetStatus("Přehrávám „" + _current.Name + "“ – Esc zastaví.");
            if (_settings.HideWindow) HideMain();
            _player.Start(copy, _current.Repeat, _current.Speed);
        }

        private void OnPlayerStep(int rep, int idx)
        {
            // volá se z vlákna přehrávače – UI aktualizujeme nejvýš ~25× za sekundu
            int now = Environment.TickCount;
            if (idx != 0 && unchecked(now - _lastStepTick) < 40) return;
            _lastStepTick = now;
            Dispatcher.BeginInvoke(new Action(() => ShowPlayerStep(rep, idx)));
        }

        private void ShowPlayerStep(int rep, int idx)
        {
            if (_mode != Mode.Playing) return;
            if (_currentStep != null) _currentStep.IsCurrent = false;
            _currentStep = null;
            if (_playingMacro == _current && idx < _steps.Count)
            {
                _currentStep = _steps[idx];
                _currentStep.IsCurrent = true;
                if (WindowState != WindowState.Minimized) StepList.ScrollIntoView(_currentStep);
            }
            int total = _playingMacro != null ? _playingMacro.Actions.Count : 0;
            string text = "Přehrávám   krok " + (idx + 1) + "/" + total;
            if (_playRepeat == 0) text += "   ·   průchod " + rep;
            else if (_playRepeat > 1) text += "   ·   průchod " + rep + "/" + _playRepeat;
            OverlayWin.SetText(text);
        }

        private void OnPlaybackFinished(bool cancelled)
        {
            _mode = Mode.Idle;
            _hooks.Playing = false;
            if (_currentStep != null) _currentStep.IsCurrent = false;
            _currentStep = null;
            _playingMacro = null;

            PlayBtnText.Text = "Přehrát";
            PlayBtnKey.Text = "F10";
            PlayBtn.Tag = "";
            if (_overlay != null) _overlay.Hide();
            SetBusyUi(false);
            RestoreMain();
            SetStatus(cancelled ? "Přehrávání zastaveno." : "Hotovo – makro bylo přehráno.");
        }

        private void SetBusyUi(bool busy)
        {
            bool idle = !busy;
            MacroList.IsEnabled = idle;
            NameBox.IsEnabled = idle;
            RepeatBox.IsEnabled = idle && (_current == null || _current.Repeat != 0);
            LoopCheck.IsEnabled = idle;
            SpeedPanel.IsEnabled = idle;
            AddBtn.IsEnabled = idle;
            MoreBtn.IsEnabled = idle;
            HideWindowCheck.IsEnabled = idle;
            RecordMovesCheck.IsEnabled = idle;
            RecordBtn.IsEnabled = _mode != Mode.Playing;
            UpdateButtons();
        }

        // ================================================================ seznam maker

        private void MacroList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ShowMacro(MacroList.SelectedItem as Macro);
        }

        private void ShowMacro(Macro m, bool keepUndo = false)
        {
            if (!keepUndo && m != _current) _undo.Clear();
            _current = m;
            _loading = true;
            if (m == null)
            {
                EditorPanel.Visibility = Visibility.Collapsed;
                WelcomePanel.Visibility = Visibility.Visible;
                _steps = new ObservableCollection<MacroAction>();
            }
            else
            {
                EditorPanel.Visibility = Visibility.Visible;
                WelcomePanel.Visibility = Visibility.Collapsed;
                NameBox.Text = m.Name;
                LoopCheck.IsChecked = m.Repeat == 0;
                RepeatBox.Text = m.Repeat == 0 ? "1" : m.Repeat.ToString();
                RepeatBox.IsEnabled = m.Repeat != 0 && _mode == Mode.Idle;
                foreach (var child in SpeedPanel.Children)
                {
                    var rb = child as RadioButton;
                    if (rb == null) continue;
                    double v = double.Parse((string)rb.Tag, CultureInfo.InvariantCulture);
                    rb.IsChecked = Math.Abs(v - m.Speed) < 0.0001;
                }
                _steps = new ObservableCollection<MacroAction>(m.Actions);
            }
            StepList.ItemsSource = _steps;
            Renumber();
            _loading = false;
            UpdateStepInfo();
        }

        private void UpdateMacroCount()
        {
            MacroCountText.Text = _macros.Count > 0 ? _macros.Count.ToString() : "";
            EmptyListText.Visibility = _macros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DuplicateMacro_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            CommitName();
            var copy = _current.CloneAs(_current.Name + " (kopie)");
            Storage.Save(copy);
            int idx = _macros.IndexOf(_current);
            _macros.Insert(idx + 1, copy);
            MacroList.SelectedItem = copy;
            UpdateMacroCount();
            SetStatus("Vytvořena kopie „" + copy.Name + "“.");
        }

        private void DeleteMacro_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            var r = MessageBox.Show(this, "Opravdu smazat makro „" + _current.Name + "“?\nTuto akci nejde vrátit zpět.",
                "Smazat makro", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (r != MessageBoxResult.Yes) return;
            var m = _current;
            int idx = _macros.IndexOf(m);
            try { Storage.Delete(m); }
            catch (Exception ex) { App.Log("Mazani: " + ex.Message); }
            _macros.Remove(m);
            UpdateMacroCount();
            if (_macros.Count > 0) MacroList.SelectedIndex = Math.Min(idx, _macros.Count - 1);
            else ShowMacro(null);
            SetStatus("Makro „" + m.Name + "“ bylo smazáno.");
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            Storage.EnsureDirs();
            Process.Start("explorer.exe", "\"" + Storage.MacroDir + "\"");
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _settings == null) return;
            _settings.HideWindow = HideWindowCheck.IsChecked == true;
            _settings.RecordMoves = RecordMovesCheck.IsChecked == true;
            Storage.SaveSettings(_settings);
        }

        // ================================================================ nazev a volby

        private void CommitName()
        {
            if (_current == null) return;
            string name = (NameBox.Text ?? "").Trim();
            if (name.Length == 0)
            {
                NameBox.Text = _current.Name;
                return;
            }
            if (name != _current.Name)
            {
                _current.Name = name;
                SaveCurrent();
            }
        }

        private void NameBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CommitName();
        }

        private void NameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitName();
                StepList.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _current != null)
            {
                NameBox.Text = _current.Name;
                StepList.Focus();
                e.Handled = true;
            }
        }

        private void Digits_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !e.Text.All(char.IsDigit);
        }

        private void RepeatBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading || _current == null || LoopCheck.IsChecked == true) return;
            int v;
            if (int.TryParse(RepeatBox.Text, out v) && v >= 1 && v != _current.Repeat)
            {
                _current.Repeat = v;
                SaveCurrent();
                UpdateStepInfo();
            }
        }

        private void LoopCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _current == null) return;
            if (LoopCheck.IsChecked == true)
            {
                _current.Repeat = 0;
                RepeatBox.IsEnabled = false;
            }
            else
            {
                int v;
                _current.Repeat = int.TryParse(RepeatBox.Text, out v) && v >= 1 ? v : 1;
                RepeatBox.Text = _current.Repeat.ToString();
                RepeatBox.IsEnabled = true;
            }
            SaveCurrent();
            UpdateStepInfo();
        }

        private void Speed_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading || _current == null) return;
            var rb = (RadioButton)sender;
            _current.Speed = double.Parse((string)rb.Tag, CultureInfo.InvariantCulture);
            SaveCurrent();
            UpdateStepInfo();
        }

        private void SaveCurrent()
        {
            if (_current == null) return;
            try
            {
                Storage.Save(_current);
            }
            catch (Exception ex)
            {
                App.Log("Ukladani: " + ex);
                SetStatus("Makro se nepodařilo uložit: " + ex.Message);
            }
            _current.Refresh();
        }

        // ================================================================ kroky

        private void Renumber()
        {
            for (int i = 0; i < _steps.Count; i++) _steps[i].Number = i + 1;
        }

        /// <summary>Zapise zmeny ze seznamu kroku do makra a ulozi ho.</summary>
        private void Commit()
        {
            if (_current == null) return;
            _current.Actions = _steps.ToList();
            Renumber();
            SaveCurrent();
            UpdateStepInfo();
        }

        private void PushUndo()
        {
            if (_current == null) return;
            _undo.Push(_current.Actions.Select(a => a.Clone()).ToList());
            if (_undo.Count > 50)
            {
                var keep = _undo.Take(50).Reverse().ToList();
                _undo.Clear();
                foreach (var s in keep) _undo.Push(s);
            }
        }

        private void Undo()
        {
            if (_current == null || _undo.Count == 0)
            {
                SetStatus("Není co vrátit.");
                return;
            }
            _current.Actions = _undo.Pop();
            SaveCurrent();
            ShowMacro(_current, true);
            SetStatus("Poslední změna byla vrácena.");
        }

        private void UpdateStepInfo()
        {
            int n = _steps.Count;
            string count = n + " " + Fmt.Plural(n, "krok", "kroky", "kroků");
            StepCountText.Text = count;
            NoStepsPanel.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            string info = count;
            if (_current != null && n > 0)
            {
                int one = (int)(_current.TotalMs / Math.Max(0.01, _current.Speed));
                info += "   ·   jeden průchod trvá " + Fmt.Ms(one);
                if (_current.Repeat > 1) info += "   ·   celkem " + Fmt.Ms(one * _current.Repeat);
                else if (_current.Repeat == 0) info += "   ·   opakuje se pořád dokola";
            }
            MacroInfoText.Text = info;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool idle = _mode == Mode.Idle;
            int sel = StepList.SelectedItems.Count;
            EditBtn.IsEnabled = idle && sel >= 1;
            DupBtn.IsEnabled = idle && sel >= 1;
            DeleteBtn.IsEnabled = idle && sel >= 1;
            UpBtn.IsEnabled = idle && sel >= 1;
            DownBtn.IsEnabled = idle && sel >= 1;
            PlayBtn.IsEnabled = _mode == Mode.Playing || (idle && _steps.Count > 0);
        }

        private List<int> SelectedIndices()
        {
            var list = new List<int>();
            foreach (var o in StepList.SelectedItems)
            {
                int i = _steps.IndexOf((MacroAction)o);
                if (i >= 0) list.Add(i);
            }
            list.Sort();
            return list;
        }

        private void SelectSteps(IEnumerable<MacroAction> items)
        {
            StepList.SelectedItems.Clear();
            MacroAction last = null;
            foreach (var a in items)
            {
                StepList.SelectedItems.Add(a);
                last = a;
            }
            if (last != null)
            {
                StepList.ScrollIntoView(last);
                var c = StepList.ItemContainerGenerator.ContainerFromItem(last) as ListBoxItem;
                if (c != null) c.Focus();
            }
        }

        private void StepList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateButtons();
        }

        private void StepList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var dep = e.OriginalSource as DependencyObject;
            while (dep != null && !(dep is ListBoxItem)) dep = VisualTreeHelper.GetParent(dep);
            if (dep != null) EditSelected();
        }

        private void StepList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_mode != Mode.Idle) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            if (key == Key.Delete) { DeleteSelected(); e.Handled = true; }
            else if (key == Key.Enter) { EditSelected(); e.Handled = true; }
            else if (key == Key.D && mods == ModifierKeys.Control) { DuplicateSelected(); e.Handled = true; }
            else if (key == Key.Up && mods == ModifierKeys.Alt) { MoveSelected(-1); e.Handled = true; }
            else if (key == Key.Down && mods == ModifierKeys.Alt) { MoveSelected(1); e.Handled = true; }
        }

        private void Edit_Click(object sender, RoutedEventArgs e) { EditSelected(); }
        private void DuplicateSteps_Click(object sender, RoutedEventArgs e) { DuplicateSelected(); }
        private void DeleteSteps_Click(object sender, RoutedEventArgs e) { DeleteSelected(); }
        private void MoveUp_Click(object sender, RoutedEventArgs e) { MoveSelected(-1); }
        private void MoveDown_Click(object sender, RoutedEventArgs e) { MoveSelected(1); }
        private void SelectAll_Click(object sender, RoutedEventArgs e) { StepList.SelectAll(); StepList.Focus(); }

        private bool? ShowModal(Window dlg)
        {
            dlg.Owner = this;
            _modalDepth++;
            _hooks.HotkeysEnabled = false;
            try
            {
                return dlg.ShowDialog();
            }
            finally
            {
                _modalDepth--;
                if (_modalDepth == 0) _hooks.HotkeysEnabled = true;
            }
        }

        private void EditSelected()
        {
            if (_mode != Mode.Idle || _current == null) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;

            if (idx.Count == 1)
            {
                var original = _steps[idx[0]];
                var dlg = new StepDialog(original.Clone(), false, this);
                if (ShowModal(dlg) == true)
                {
                    PushUndo();
                    _steps[idx[0]] = dlg.Result;
                    Commit();
                    SelectSteps(new[] { dlg.Result });
                    SetStatus("Krok " + (idx[0] + 1) + " byl upraven.");
                }
            }
            else
            {
                var dlg = StepDialog.ForDelay(idx.Count, _steps[idx[0]].Delay, this);
                if (ShowModal(dlg) == true)
                {
                    PushUndo();
                    var items = idx.Select(i => _steps[i]).ToList();
                    foreach (var a in items)
                    {
                        a.Delay = dlg.Result.Delay;
                        a.Refresh();
                    }
                    Commit();
                    SelectSteps(items);
                    SetStatus("Pauza nastavena u " + idx.Count + " " + Fmt.Plural(idx.Count, "kroku", "kroků", "kroků") + ".");
                }
            }
        }

        private void DuplicateSelected()
        {
            if (_mode != Mode.Idle) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            PushUndo();
            var clones = idx.Select(i => _steps[i].Clone()).ToList();
            int at = idx[idx.Count - 1] + 1;
            for (int i = 0; i < clones.Count; i++) _steps.Insert(at + i, clones[i]);
            Commit();
            SelectSteps(clones);
            SetStatus("Zkopírováno " + clones.Count + " " + Fmt.Plural(clones.Count, "krok", "kroky", "kroků") + ".");
        }

        private void DeleteSelected()
        {
            if (_mode != Mode.Idle) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            PushUndo();
            for (int i = idx.Count - 1; i >= 0; i--) _steps.RemoveAt(idx[i]);
            Commit();
            if (_steps.Count > 0) SelectSteps(new[] { _steps[Math.Min(idx[0], _steps.Count - 1)] });
            SetStatus("Smazáno " + idx.Count + " " + Fmt.Plural(idx.Count, "krok", "kroky", "kroků") + ". Ctrl+Z to vrátí.");
        }

        private void MoveSelected(int dir)
        {
            if (_mode != Mode.Idle) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            if (dir < 0 && idx[0] == 0) return;
            if (dir > 0 && idx[idx.Count - 1] == _steps.Count - 1) return;
            PushUndo();
            var items = idx.Select(i => _steps[i]).ToList();
            if (dir < 0)
                foreach (int i in idx) _steps.Move(i, i - 1);
            else
                for (int k = idx.Count - 1; k >= 0; k--) _steps.Move(idx[k], idx[k] + 1);
            Commit();
            SelectSteps(items);
        }

        private void RemoveMoves_Click(object sender, RoutedEventArgs e)
        {
            if (_mode != Mode.Idle || _current == null) return;
            var moves = _steps.Where(a => a.Kind == ActionKind.Move).ToList();
            if (moves.Count == 0)
            {
                SetStatus("Makro neobsahuje žádné pohyby myši.");
                return;
            }
            PushUndo();
            foreach (var m in moves)
            {
                // pauzu i delku pohybu prevedeme na dalsi krok, aby se nezmenilo casovani
                int i = _steps.IndexOf(m);
                if (i + 1 < _steps.Count)
                {
                    _steps[i + 1].Delay += m.Delay + m.MoveDuration;
                    _steps[i + 1].Refresh();
                }
                _steps.RemoveAt(i);
            }
            Commit();
            SetStatus("Odstraněno " + moves.Count + " " + Fmt.Plural(moves.Count, "pohyb", "pohyby", "pohybů") +
                      " myši. Kliky se dál provedou na správném místě. Ctrl+Z to vrátí.");
        }

        private void ZeroDelays_Click(object sender, RoutedEventArgs e)
        {
            if (_mode != Mode.Idle || _current == null) return;
            PushUndo();
            foreach (var a in _steps)
            {
                if (a.Kind == ActionKind.Wait) continue;
                a.Delay = 0;
                a.Refresh();
            }
            Commit();
            SetStatus("Pauzy mezi kroky byly zrušeny (kroky typu Pauza zůstaly). Ctrl+Z to vrátí.");
        }

        // ---------------------------------------------------------------- pridavani

        private void AddBtn_Click(object sender, RoutedEventArgs e) { OpenMenu("AddMenu", AddBtn); }
        private void MoreBtn_Click(object sender, RoutedEventArgs e) { OpenMenu("MoreMenu", MoreBtn); }

        private void OpenMenu(string key, Button target)
        {
            var menu = (ContextMenu)Resources[key];
            menu.PlacementTarget = target;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void AddClick_Click(object sender, RoutedEventArgs e)
        {
            var p = CursorPos();
            AddStep(new MacroAction { Kind = ActionKind.Click, X = p.X, Y = p.Y, Hold = 40, Delay = 200 });
        }

        private void AddKey_Click(object sender, RoutedEventArgs e)
        {
            AddStep(new MacroAction { Kind = ActionKind.KeyPress, Hold = 30, Delay = 100 });
        }

        private void AddText_Click(object sender, RoutedEventArgs e)
        {
            AddStep(new MacroAction { Kind = ActionKind.Text, Text = "", Delay = 100 });
        }

        private void AddWait_Click(object sender, RoutedEventArgs e)
        {
            AddStep(new MacroAction { Kind = ActionKind.Wait, Delay = 1000 });
        }

        private void AddWheel_Click(object sender, RoutedEventArgs e)
        {
            var p = CursorPos();
            AddStep(new MacroAction { Kind = ActionKind.Wheel, X = p.X, Y = p.Y, Delta = -120 * 3, Delay = 100 });
        }

        private static Native.POINT CursorPos()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            return p;
        }

        private void AddStep(MacroAction a)
        {
            if (_mode != Mode.Idle || _current == null) return;
            var dlg = new StepDialog(a, true, this);
            if (ShowModal(dlg) != true) return;
            PushUndo();
            var idx = SelectedIndices();
            int at = idx.Count > 0 ? idx[idx.Count - 1] + 1 : _steps.Count;
            _steps.Insert(at, dlg.Result);
            Commit();
            SelectSteps(new[] { dlg.Result });
            SetStatus("Přidán krok " + (at + 1) + ": " + dlg.Result.Title.ToLower() + ".");
        }

        // ================================================================ zamereni pozice (pro dialog)

        public void CapturePoint(Action<bool, int, int> done)
        {
            if (_captureDone != null) return;
            _captureDone = done;
            _stateBeforeCapture = WindowState;
            WindowState = WindowState.Minimized; // schova i otevreny dialog
            OverlayWin.ShowState("Klikni na místo na obrazovce", "pravé tlačítko nebo Esc = zrušit", ResColor("Accent"), true);
            _hooks.StartCapture();
        }

        private void FinishCapture(bool ok, int x, int y)
        {
            var done = _captureDone;
            if (done == null) return;
            _captureDone = null;
            _hooks.CancelCapture();
            if (_overlay != null) _overlay.Hide();
            WindowState = _stateBeforeCapture == WindowState.Minimized ? WindowState.Normal : _stateBeforeCapture;
            done(ok, x, y);
        }
    }
}
