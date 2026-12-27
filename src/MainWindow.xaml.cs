using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Makra
{
    /// <summary>
    /// Hlavni okno. Tady je okno samotne, zkratky, nahravani a prehravani.
    /// Seznam maker je v MainWindow.Macros.cs, uprava kroku v MainWindow.Steps.cs.
    /// </summary>
    public partial class MainWindow : Window
    {
        private enum Mode { Idle, Recording, Playing }

        private readonly ObservableCollection<Macro> _macros = new ObservableCollection<Macro>();
        private readonly ICollectionView _macroView;
        private readonly HashSet<Macro> _unsaved = new HashSet<Macro>();
        private ObservableCollection<MacroAction> _steps = new ObservableCollection<MacroAction>();
        private readonly History _history = new History();
        private readonly AppSettings _settings;
        private readonly InputHooks _hooks;
        private readonly Player _player = new Player(new SystemInput(), new ScreenColor());
        private readonly DispatcherTimer _recTimer;
        private Overlay _overlay;
        private TrayIcon _tray;

        private Macro _current;
        private Macro _playingMacro;
        private List<MacroAction> _playingSteps;
        private Macro _appendTarget;
        private MacroAction _currentStep;
        private Mode _mode = Mode.Idle;
        private bool _loading;
        private bool _exiting;
        private bool _hidWindow;
        private bool _wasInFront;
        private WindowState _stateBeforeHide = WindowState.Normal;
        private readonly Stopwatch _recClock = new Stopwatch();
        private int _modalDepth;
        private int _lastStepTick;
        private PlayLog _playLog;
        private Action _statusAction, _noticeAction;

        public MainWindow() : this(true) { }

        /// <param name="globalInput">false = nezachytavat mys a klavesnici (testy).</param>
        internal MainWindow(bool globalInput)
        {
            InitializeComponent();

            _settings = Storage.LoadSettings();
            ApplyWindowPlacement();

            _loading = true;
            HideWindowCheck.IsChecked = _settings.HideWindow;
            RecordMovesCheck.IsChecked = _settings.RecordMoves;
            _loading = false;

            var loaded = Storage.LoadAll();
            foreach (var m in loaded.Macros) _macros.Add(m);
            _macroView = CollectionViewSource.GetDefaultView(_macros);
            _macroView.Filter = o => Search.Matches(((Macro)o).Name, SearchBox.Text);
            MacroList.ItemsSource = _macroView;
            StepList.ItemsSource = _steps;

            _hooks = new InputHooks(Dispatcher);
            _hooks.HotkeyPressed += OnHotkey;
            _hooks.PointCaptured += (x, y) => FinishCapture(true, x, y);
            _hooks.RegionChanged += OnRegionChanged;
            _hooks.RegionCaptured += FinishRegion;
            _hooks.CaptureCancelled += CancelCapture;
            if (globalInput) _hooks.Start();

            OnlyInBtn.EmptyText = "Kdekoli";
            OnlyInBtn.Choices = OnlyInChoices;
            OnlyInBtn.Picked += SetOnlyIn;

            _player.StepStarted += OnPlayerStep;
            _player.Traced += line => { var log = _playLog; if (log != null) log.Line(line); };
            _player.Paused += paused => Dispatcher.BeginInvoke(new Action(() => ShowPlayerPaused(paused)));
            _player.Finished += r =>
            {
                // jeste ve vlakne prehravace: az se Makra ukaze, zakryje misto, na kterem se makro zaseklo
                string photo = r.Outcome == PlayOutcome.Timeout || r.Outcome == PlayOutcome.Failed ? StopPhoto.Save(r.Step) : null;
                Dispatcher.BeginInvoke(new Action(() => OnPlaybackFinished(r, photo)));
            };

            _recTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _recTimer.Tick += (s, e) => UpdateRecordingStatus();

            SourceInitialized += (s, e) => Theme.StyleWindow(this);
            Theme.Changed += OnThemeChanged;
            Closing += OnClosing;
            Closed += OnClosed;
            KeyDown += Window_KeyDown;

            if (_macros.Count > 0) MacroList.SelectedIndex = 0;
            else ShowMacro(null);
            UpdateMacroCount();
            UpdateHotkeys();
            UpdateTray();
            SetStatus(_settings.HotkeysEnabled
                ? "Připraveno. Klávesa " + _settings.RecordKey + " spustí nahrávání."
                : "Připraveno.");
            ReportLoadProblems(loaded);
        }

        // ================================================================ okno

        private void OnThemeChanged() { Theme.StyleWindow(this); }

        private void ApplyWindowPlacement()
        {
            Width = Math.Max(MinWidth, _settings.Width > 0 ? _settings.Width : 1040);
            Height = Math.Max(MinHeight, _settings.Height > 0 ? _settings.Height : 700);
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

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_tray != null && !_exiting)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            if (_mode == Mode.Recording) StopRecording(true);
            // pocka, az prehravac pusti vsechny klavesy – jinak by zustaly "zmacknute" i po ukonceni
            if (!_player.StopAndWait(2000)) App.Log("Prehravac se pri ukonceni nezastavil vcas.");
            CommitName();

            RetryUnsaved();
            if (_unsaved.Count > 0 && !Ask("Tato makra se nepodařilo uložit:\n\n" + string.Join("\n", _unsaved.Select(m => "• " + m.Name)) +
                                           "\n\nZavřít Makra i tak? Neuložené změny se ztratí.", "Neuložená makra"))
            {
                e.Cancel = true;
                _exiting = false;
                return;
            }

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
        }

        private void OnClosed(object sender, EventArgs e)
        {
            Theme.Changed -= OnThemeChanged;
            _hooks.Dispose();
            if (_overlay != null) _overlay.Close();
            if (_tray != null) _tray.Dispose();
            _tray = null;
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
            if (!IsVisible || WindowState == WindowState.Minimized) return;
            _stateBeforeHide = WindowState;
            _hidWindow = true;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            _wasInFront = Native.GetForegroundWindow() == hwnd;
            // obycejna minimalizace prepne na jine okno, i kdyz nase vepredu nebylo – makro by pak psalo jinam
            if (_wasInFront) WindowState = WindowState.Minimized;
            else Native.ShowWindow(hwnd, Native.SW_SHOWMINNOACTIVE);
        }

        /// <param name="toFront">false = kdo pracoval v jinem programu, zustane v nem.</param>
        private void RestoreMain(bool toFront)
        {
            if (!_hidWindow) return;
            _hidWindow = false;
            IntPtr front = Native.GetForegroundWindow();
            if (toFront || _wasInFront || front == IntPtr.Zero)
            {
                WindowState = _stateBeforeHide;
                if (IsVisible) Activate();
                return;
            }
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            if (_stateBeforeHide == WindowState.Maximized && WindowState != WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
                Native.SetForegroundWindow(front);
            }
            // zpatky pod okno, ve kterem uzivatel pracuje; za okno "vzdy navrchu" se radit nesmi, stalo by se takovym taky
            if ((Native.GetWindowLong(front, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0)
                Native.SetWindowPos(hwnd, front, 0, 0, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
        }

        /// <summary>Kratka zprava dole v okne, pripadne s tlacitkem (treba Vratit).</summary>
        private void SetStatus(string text, string actionLabel = null, Action action = null)
        {
            StatusText.Text = text;
            StatusText.ToolTip = text.Length > 60 ? text : null; // dlouha zprava se do radku nemusi vejit
            _statusAction = action;
            StatusBtn.Content = actionLabel;
            StatusBtn.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void StatusAction_Click(object sender, RoutedEventArgs e)
        {
            var a = _statusAction;
            SetStatus("");
            if (a != null) a();
        }

        /// <summary>Vyrazne oznameni, ktere zustane, dokud ho uzivatel nezavre.</summary>
        private void ShowNotice(string text, string actionLabel = null, Action action = null)
        {
            NoticeText.Text = text;
            _noticeAction = action;
            NoticeBtn.Content = actionLabel;
            NoticeBtn.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            NoticeBar.Visibility = Visibility.Visible;
        }

        private void HideNotice()
        {
            _noticeAction = null;
            NoticeBar.Visibility = Visibility.Collapsed;
        }

        private void NoticeClose_Click(object sender, RoutedEventArgs e) { HideNotice(); }

        private void NoticeAction_Click(object sender, RoutedEventArgs e)
        {
            var a = _noticeAction;
            HideNotice();
            if (a != null) a();
        }

        private Color ResColor(string key)
        {
            object o = Application.Current.Resources[key + "Color"];
            return o is Color ? (Color)o : Colors.DodgerBlue;
        }

        /// <summary>Dokud je otevreny dialog, globalni zkratky nic nespousti.</summary>
        private T Modal<T>(Func<T> show)
        {
            _modalDepth++;
            _hooks.Engine.Suspended = true;
            try
            {
                return show();
            }
            finally
            {
                _modalDepth--;
                if (_modalDepth == 0) _hooks.Engine.Suspended = false;
            }
        }

        private bool? ShowModal(Window dlg)
        {
            dlg.Owner = this;
            return Modal(() => dlg.ShowDialog());
        }

        private bool Ask(string text, string title)
        {
            return Modal(() => IsVisible
                ? MessageBox.Show(this, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                : MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)) == MessageBoxResult.Yes;
        }

        internal static void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            Process.Start("explorer.exe", "\"" + path + "\"");
        }

        // ================================================================ ikona u hodin

        private void UpdateTray()
        {
            if (_settings.CloseToTray == (_tray != null)) return;
            if (!_settings.CloseToTray)
            {
                _tray.Dispose();
                _tray = null;
                return;
            }
            _tray = new TrayIcon();
            _tray.OpenRequested += ShowFromTray;
            _tray.RecordRequested += ToggleRecording;
            _tray.PlayRequested += TogglePlayback;
            _tray.HotkeysToggled += () =>
            {
                _settings.HotkeysEnabled = !_settings.HotkeysEnabled;
                Storage.SaveSettings(_settings);
                UpdateHotkeys();
            };
            _tray.ExitRequested += ExitApp;
            _tray.MenuOpening += () => _tray.SetMenu(
                _mode == Mode.Recording ? "Zastavit nahrávání" : "Nahrát nové makro",
                _mode != Mode.Playing && _modalDepth == 0,
                _mode == Mode.Playing ? "Zastavit přehrávání" : _current == null ? "Přehrát" : "Přehrát „" + _current.Name + "“",
                _mode == Mode.Playing || (_mode == Mode.Idle && _modalDepth == 0 && _current != null && _current.Actions.Count > 0),
                _settings.HotkeysEnabled);
        }

        private void HideToTray()
        {
            Hide();
            _hidWindow = false;
            if (_settings.TrayHintShown) return;
            _settings.TrayHintShown = true;
            Storage.SaveSettings(_settings);
            _tray.Notify("Makra běží dál", "Zkratky fungují. Úplně je ukončíš pravým tlačítkem na ikoně.");
        }

        /// <summary>Ukaze okno, at je schovane u hodin, nebo minimalizovane.</summary>
        public void ShowFromTray()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized && _mode == Mode.Idle && _captureDone == null && _regionDone == null)
                WindowState = WindowState.Normal;
            Activate();
        }

        /// <summary>Pristi zavreni okna aplikaci opravdu ukonci (treba pri vypinani Windows).</summary>
        public void AllowExit() { _exiting = true; }

        private void ExitApp()
        {
            if (_modalDepth > 0) { ShowFromTray(); return; }
            _exiting = true;
            Close();
        }

        // ================================================================ zkratky

        /// <summary>Preda zkratky hookum a prepise vsechny popisky, ktere je zminuji.</summary>
        private void UpdateHotkeys()
        {
            var list = new List<HotkeyBinding>
            {
                new HotkeyBinding(HotkeyKind.Stop, _settings.StopKey),
                new HotkeyBinding(HotkeyKind.Record, _settings.RecordKey),
                new HotkeyBinding(HotkeyKind.Play, _settings.PlayKey)
            };
            foreach (var m in _macros)
                if (m.Hotkey != null) list.Add(new HotkeyBinding(HotkeyKind.Macro, m.Hotkey, m.Id));
            _hooks.Engine.SetBindings(list);
            _hooks.Engine.Enabled = _settings.HotkeysEnabled;

            string rec = _settings.RecordKey.ToString(), play = _settings.PlayKey.ToString(), stop = _settings.StopKey.ToString();
            RecordKeyLabel.Text = StatusRecordKey.Text = WelcomeRecordKey.Text = rec;
            StatusPlayKey.Text = WelcomePlayKey.Text = play;
            StatusStopKey.Text = WelcomeStopKey.Text = stop;
            PlayBtnKey.Text = _mode == Mode.Playing ? stop : play;
            WelcomeText.Text = "Stiskni " + rec + ", udělej, co potřebuješ (pohyby myši, kliky, psaní), a pak znovu " + rec +
                               ". Makro se uloží a přehraješ ho klávesou " + play + ". Každý krok můžeš potom upravit. " +
                               "Pozor na hesla: co při nahrávání napíšeš, uloží se čitelně.";
            HotkeysPanel.Visibility = _settings.HotkeysEnabled ? Visibility.Visible : Visibility.Collapsed;
            HotkeysOffText.Visibility = _settings.HotkeysEnabled ? Visibility.Collapsed : Visibility.Visible;
            UpdateMacroCount();
        }

        private void OnHotkey(HotkeyBinding b)
        {
            if (_modalDepth > 0 || _captureDone != null || _regionDone != null) return;
            switch (b.Kind)
            {
                case HotkeyKind.Record: ToggleRecording(); break;
                case HotkeyKind.Play: TogglePlayback(); break;
                case HotkeyKind.Stop: if (_mode == Mode.Playing) _player.Stop(); break;
                case HotkeyKind.Macro:
                    var m = _macros.FirstOrDefault(x => x.Id == b.MacroId);
                    if (_mode == Mode.Idle && m != null) StartPlayback(m);
                    break;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (_mode != Mode.Idle) return;
            var mods = Keyboard.Modifiers;
            if (mods == ModifierKeys.Control && e.Key == Key.F)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
                return;
            }
            // v textovem poli patri Ctrl+Z, Ctrl+C a dalsi jemu
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
            bool redo = (mods == ModifierKeys.Control && e.Key == Key.Y) ||
                        (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z);
            if (redo) Redo();
            else if (mods != ModifierKeys.Control) return;
            else if (e.Key == Key.Z) Undo();
            else if (e.Key == Key.C) CopySteps();
            else if (e.Key == Key.X) CutSteps();
            else if (e.Key == Key.V) PasteSteps();
            else return;
            e.Handled = true;
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            if (_mode != Mode.Idle) return;
            CommitName();
            var dlg = new SettingsDialog(_settings, MacroUsing);
            if (ShowModal(dlg) != true) return;
            Storage.SaveSettings(_settings);
            UpdateHotkeys();
            UpdateTray();
            SetStatus("Nastavení je uložené.");
        }

        // ================================================================ nahravani

        private void ToggleRecording()
        {
            if (_mode == Mode.Idle) StartRecording(null);
            else if (_mode == Mode.Recording) StopRecording(false);
        }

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
            _recClock.Restart();
            _hooks.StartRecording(_settings.RecordMoves);

            RecordBtnText.Text = "Zastavit nahrávání";
            RecordBtn.Tag = "\uE71A";
            SetBusyUi(true);

            OverlayWin.ShowState("Nahrávám", _settings.RecordKey + " = zastavit", ResColor("Record"), true);
            if (_settings.HideWindow) HideMain();
            _recTimer.Start();
            UpdateRecordingStatus();
        }

        private void UpdateRecordingStatus()
        {
            if (_mode != Mode.Recording) return;
            int n = _hooks.RecordedActionCount;
            var el = _recClock.Elapsed;
            string time = ((int)el.TotalMinutes) + ":" + el.Seconds.ToString("00");
            string text = "Nahrávám   " + time + "   ·   " + n + " " + Fmt.Plural(n, "akce", "akce", "akcí");
            OverlayWin.SetText(text);
            SetStatus(text + "  –  zastavíš klávesou " + _settings.RecordKey);
        }

        private void StopRecording(bool byButton)
        {
            var raw = _hooks.StopRecording();
            _recTimer.Stop();
            if (_overlay != null) _overlay.Hide();
            _mode = Mode.Idle;
            RecordBtnText.Text = "Nahrát nové makro";
            RecordBtn.Tag = "\uE7C8";
            SetBusyUi(false);
            RestoreMain(true);

            var target = _appendTarget;
            _appendTarget = null;
            AddRecording(Recorder.Compact(raw, byButton, _settings.MergeTyping, new KeyboardCharMap()), target);
        }

        /// <summary>Ulozi nahrane kroky jako nove makro, nebo je prida na konec existujiciho.</summary>
        internal void AddRecording(List<MacroAction> actions, Macro target)
        {
            if (actions.Count == 0)
            {
                SetStatus("Nic se nenahrálo. Zkus to znovu – nahrávání spustí " + _settings.RecordKey + ".");
                return;
            }
            string count = actions.Count + " " + Fmt.Plural(actions.Count, "krok", "kroky", "kroků");
            string warning = actions.Any(a => a.Kind == ActionKind.Text) ? " Hesla v textu jsou uložená čitelně." : "";

            if (target != null)
            {
                actions[0].Delay = 300;
                if (target == _current) PushUndo();
                int first = target.Actions.Count;
                target.Actions.AddRange(actions);
                SaveMacro(target);
                if (target == _current)
                {
                    ShowMacro(target, true);
                    StepList.SelectedItem = _steps[first];
                    StepList.ScrollIntoView(_steps[_steps.Count - 1]);
                }
                SetStatus("Přidáno na konec makra „" + target.Name + "“: " + count + "." + warning);
            }
            else
            {
                var m = new Macro { Name = NextName(), Actions = actions };
                // nejdriv do seznamu, az pak na disk – kdyz zapis selze, nahravka se neztrati
                _macros.Insert(0, m);
                SelectMacro(m);
                UpdateMacroCount();
                SaveMacro(m);
                SetStatus("Nahráno jako „" + m.Name + "“ (" + count + ")." + warning);
                if (_tray != null && !IsVisible) _tray.Notify("Nahráno jako „" + m.Name + "“", count);
            }
        }

        private string NextName()
        {
            int n = 1;
            while (_macros.Any(x => x.Name == "Makro " + n)) n++;
            return "Makro " + n;
        }

        // ================================================================ prehravani

        private void Play_Click(object sender, RoutedEventArgs e) { TogglePlayback(); }

        private void TogglePlayback()
        {
            if (_mode == Mode.Idle) StartPlayback(_current);
            else if (_mode == Mode.Playing) _player.Stop();
        }

        private void StartPlayback(Macro m)
        {
            if (m == null || m.Actions.Count == 0)
            {
                SetStatus("Vyber makro s alespoň jedním krokem, které chceš přehrát.");
                return;
            }
            CommitName();
            _playingMacro = m;
            _playingSteps = m.Actions.Select(a => a.Clone()).ToList();
            _mode = Mode.Playing;
            _hooks.Engine.PlayingMacroId = m.Id;
            _hooks.Engine.Playing = true;

            PlayBtnText.Text = "Zastavit";
            PlayBtnKey.Text = _settings.StopKey.ToString();
            PlayBtn.Tag = "\uE71A";
            SetBusyUi(true);

            OverlayWin.ShowState("Přehrávám", _settings.StopKey + " = zastavit", ResColor("Accent"), false);
            SetStatus("Přehrávám „" + m.Name + "“ – zastavíš klávesou " + _settings.StopKey + ".");
            if (_settings.HideWindow) HideMain();
            _playLog = new PlayLog(m.Name);
            _player.Start(new PlayRequest
            {
                Actions = _playingSteps, Repeat = m.Repeat, RepeatPause = m.RepeatPause, Speed = m.Speed, OnlyIn = m.OnlyIn
            });
        }

        private void OnPlayerStep(int rep, int idx)
        {
            // volá se z vlákna přehrávače – UI aktualizujeme nejvýš ~25× za sekundu, delší čekání ale vždy
            int now = Environment.TickCount;
            var steps = _playingSteps;
            bool waits = idx < steps.Count && steps[idx].IsCondition && !steps[idx].Watch && (steps[idx].Timeout == 0 || steps[idx].Timeout > 1000);
            if (idx != 0 && !waits && unchecked(now - _lastStepTick) < 40) return;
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
                if (IsVisible && WindowState != WindowState.Minimized) StepList.ScrollIntoView(_currentStep);
            }
            _playText = PlayText(_playingSteps, idx, rep, _playingMacro.Repeat);
            if (!_playPaused) OverlayWin.SetText(_playText);
        }

        private string _playText = "";
        private bool _playPaused;

        /// <summary>Text stitku: cast makra (posledni znacka), co se deje a kolikaty je to krok.</summary>
        internal static string PlayText(IList<MacroAction> steps, int idx, int rep, int repeat)
        {
            const string dot = "   ·   ";
            var a = steps[idx];
            string part = null;
            for (int i = idx; i >= 0 && part == null; i--) if (steps[i].IsLabel) part = steps[i].Text;
            string what = !a.IsCondition || a.Watch ? (part == null ? "Přehrávám" : null)
                : !string.IsNullOrEmpty(a.Note) ? "čekám: " + a.Note
                : a.Kind == ActionKind.WaitNumber ? "čekám na číslo" : a.Kind == ActionKind.WaitImage ? "čekám na obrázek" : a.Kind == ActionKind.Align ? "srovnávám polohu" : "čekám na barvu";
            string text = part ?? "";
            if (what != null) text += (text.Length > 0 ? dot : "") + what;
            text = char.ToUpper(text[0]) + text.Substring(1) + dot + "krok " + (idx + 1) + "/" + steps.Count;
            if (repeat == 0) text += dot + "průchod " + rep;
            else if (repeat > 1) text += dot + "průchod " + rep + "/" + repeat;
            return text;
        }

        private void ShowPlayerPaused(bool paused)
        {
            if (_mode != Mode.Playing) return;
            _playPaused = paused;
            OverlayWin.SetText(paused ? "Pauza – přepni do okna " + _playingMacro.OnlyIn : _playText);
        }

        private void OnPlaybackFinished(PlayResult r, string photo)
        {
            var macro = _playingMacro;
            _mode = Mode.Idle;
            _playPaused = false;
            string end = r.Outcome == PlayOutcome.Finished ? "hotovo" : r.Outcome == PlayOutcome.Stopped ? "zastaveno uživatelem"
                : "zastaveno na kroku " + (r.Step + 1) + ": " + Reason(r);
            if (_playLog != null)
            {
                _playLog.Line(end);
                if (photo != null) _playLog.Line("fotka obrazovky: " + photo);
                _playLog.Dispose();
                _playLog = null;
            }
            _hooks.Engine.Playing = false;
            _hooks.Engine.PlayingMacroId = null;
            if (_currentStep != null) _currentStep.IsCurrent = false;
            _currentStep = null;
            _playingMacro = null;

            PlayBtnText.Text = "Přehrát";
            PlayBtnKey.Text = _settings.PlayKey.ToString();
            PlayBtn.Tag = "\uE768";
            if (_overlay != null) _overlay.Hide();
            SetBusyUi(false);
            RestoreMain(r.Outcome == PlayOutcome.Timeout || r.Outcome == PlayOutcome.Failed);

            switch (r.Outcome)
            {
                case PlayOutcome.Finished: SetStatus("Hotovo – makro „" + macro.Name + "“ bylo přehráno."); break;
                case PlayOutcome.Stopped: SetStatus("Přehrávání zastaveno."); break;
                default: StoppedWithProblem(macro, r.Step, Reason(r), photo != null); break;
            }
        }

        private string Reason(PlayResult r)
        {
            if (r.Outcome != PlayOutcome.Timeout) return r.Error;
            var a = _playingSteps[r.Step];
            string what = a.Kind == ActionKind.Align ? "poloha se nesrovnala" : a.Kind == ActionKind.WaitNumber ? "číslo nebylo " + a.NumberText
                : (a.Kind == ActionKind.WaitImage ? "obrázek" : "barva " + a.ColorText) +
                  (a.UntilGone ? " nezmizel" : " se neobjevil") + (a.Kind == ActionKind.WaitImage ? "" : "a");
            return (string.IsNullOrEmpty(a.Note) ? "" : a.Note + " – ") + what + " do " + Fmt.Ms(a.Timeout) + " (" + r.Error + ")";
        }

        private void OpenPlayLog_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(PlayLog.FilePath))
            {
                SetStatus("Zatím se nic nepřehrávalo.");
                return;
            }
            try { Process.Start("notepad.exe", "\"" + PlayLog.FilePath + "\""); }
            catch (Win32Exception ex) { ShowNotice("Záznam nejde otevřít: " + ex.Message.Trim()); }
        }

        private void StoppedWithProblem(Macro macro, int step, string why, bool photo)
        {
            string text = "Makro „" + macro.Name + "“ se zastavilo na kroku " + (step + 1) + ": " + why + ".";
            SetStatus("Přehrávání se zastavilo.");
            if (photo) ShowNotice(text, "Ukázat fotku", () => OpenFolder(StopPhoto.Dir));
            else ShowNotice(text);
            if (macro == _current && step < _steps.Count) SelectSteps(new[] { _steps[step] });
            if (_tray != null && !IsVisible) _tray.Notify("Makro se zastavilo", text);
        }

        private void SetBusyUi(bool busy)
        {
            bool idle = !busy;
            MacroList.IsEnabled = idle;
            SearchBox.IsEnabled = idle;
            NameBox.IsEnabled = idle;
            RepeatBox.IsEnabled = idle && (_current == null || _current.Repeat != 0);
            LoopCheck.IsEnabled = idle;
            PauseBox.IsEnabled = idle;
            MacroKeyBtn.IsEnabled = idle;
            OnlyInBtn.IsEnabled = idle;
            SpeedPanel.IsEnabled = idle;
            AddBtn.IsEnabled = idle;
            MoreBtn.IsEnabled = idle;
            HideWindowCheck.IsEnabled = idle;
            RecordMovesCheck.IsEnabled = idle;
            SettingsBtn.IsEnabled = idle;
            ImportBtn.IsEnabled = idle;
            TrashBtn.IsEnabled = idle;
            StatusBtn.IsEnabled = idle;
            RecordBtn.IsEnabled = _mode != Mode.Playing;
            UpdateButtons();
        }
    }
}
