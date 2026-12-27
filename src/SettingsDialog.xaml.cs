using System;
using System.Reflection;
using System.Windows;

namespace Makra
{
    public partial class SettingsDialog : Window
    {
        private readonly AppSettings _settings;
        private readonly Func<HotkeyDef, string> _macroUsing;

        /// <param name="macroUsing">Vrati nazev makra, ktere uz klavesu pouziva, nebo null.</param>
        public SettingsDialog(AppSettings settings, Func<HotkeyDef, string> macroUsing)
        {
            InitializeComponent();
            _settings = settings;
            _macroUsing = macroUsing;
            SourceInitialized += (s, e) => Theme.StyleWindow(this);

            RecordKeyBox.SetHotkey(settings.RecordKey);
            PlayKeyBox.SetHotkey(settings.PlayKey);
            StopKeyBox.SetHotkey(settings.StopKey);
            foreach (var box in new[] { RecordKeyBox, PlayKeyBox, StopKeyBox })
                box.KeyCaptured += (s, e) => Check();
            HotkeysCheck.IsChecked = settings.HotkeysEnabled;
            MergeCheck.IsChecked = settings.MergeTyping;
            TrayCheck.IsChecked = settings.CloseToTray;
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = "Makra " + v.Major + "." + v.Minor;
        }

        private void Defaults_Click(object sender, RoutedEventArgs e)
        {
            RecordKeyBox.SetHotkey(AppSettings.DefaultRecordKey);
            PlayKeyBox.SetHotkey(AppSettings.DefaultPlayKey);
            StopKeyBox.SetHotkey(AppSettings.DefaultStopKey);
            Check();
        }

        internal string Problem()
        {
            var rec = RecordKeyBox.Hotkey;
            var play = PlayKeyBox.Hotkey;
            var stop = StopKeyBox.Hotkey;
            string bad = HotkeyRules.Validate(rec, false) ?? HotkeyRules.Validate(play, false) ?? HotkeyRules.Validate(stop, true);
            if (bad != null) return bad;
            if (rec.Same(play) || rec.Same(stop) || play.Same(stop)) return "Každá akce musí mít jinou klávesu.";
            foreach (var k in new[] { rec, play, stop })
            {
                string macro = _macroUsing(k);
                if (macro != null) return "Klávesu " + k + " už používá makro „" + macro + "“.";
            }
            return null;
        }

        private bool Check()
        {
            string p = Problem();
            ErrorText.Text = p ?? "";
            ErrorText.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
            return p == null;
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.OpenFolder(Storage.MacroDir);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!Check()) return;
            _settings.RecordKey = RecordKeyBox.Hotkey;
            _settings.PlayKey = PlayKeyBox.Hotkey;
            _settings.StopKey = StopKeyBox.Hotkey;
            _settings.HotkeysEnabled = HotkeysCheck.IsChecked == true;
            _settings.MergeTyping = MergeCheck.IsChecked == true;
            _settings.CloseToTray = TrayCheck.IsChecked == true;
            DialogResult = true;
        }
    }
}
