using System;
using System.Windows;

namespace Makra
{
    public partial class HotkeyDialog : Window
    {
        private readonly Func<HotkeyDef, string> _usedBy;

        /// <summary>null = makro nema mit vlastni klavesu.</summary>
        public HotkeyDef Result { get; private set; }

        /// <param name="usedBy">Vrati popis toho, kdo uz klavesu pouziva, nebo null.</param>
        public HotkeyDialog(string macroName, HotkeyDef current, Func<HotkeyDef, string> usedBy)
        {
            InitializeComponent();
            _usedBy = usedBy;
            HeaderText.Text = "Klávesa pro „" + macroName + "“";
            KeyBox.SetHotkey(current);
            ClearBtn.Visibility = current == null ? Visibility.Collapsed : Visibility.Visible;
            KeyBox.KeyCaptured += (s, e) => Check();
            SourceInitialized += (s, e) => Theme.StyleWindow(this);
            Loaded += (s, e) => KeyBox.Focus();
        }

        internal string Problem()
        {
            var k = KeyBox.Hotkey;
            string bad = HotkeyRules.Validate(k, false);
            if (bad != null) return bad;
            string owner = _usedBy(k);
            return owner == null ? null : "Klávesu " + k + " už používá " + owner + ".";
        }

        private bool Check()
        {
            string p = Problem();
            ErrorText.Text = p ?? "";
            ErrorText.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
            return p == null;
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            Result = null;
            DialogResult = true;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!Check()) return;
            Result = KeyBox.Hotkey;
            DialogResult = true;
        }
    }
}
