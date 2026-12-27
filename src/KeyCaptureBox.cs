using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Makra
{
    /// <summary>Pole, do ktereho se klavesa nepise, ale stiskne – i s Ctrl / Shift / Alt / Win.</summary>
    public class KeyCaptureBox : TextBox
    {
        private int _pendingModVk;

        public int Vk { get; private set; }
        public int Scan { get; private set; }
        public bool Ext { get; private set; }
        public Mods Modifiers { get; private set; }

        /// <summary>Co je v poli, kdyz zadna klavesa neni nastavena.</summary>
        public string EmptyText { get; set; }

        /// <summary>Uzivatel stiskl klavesu.</summary>
        public event EventHandler KeyCaptured;

        public KeyCaptureBox()
        {
            EmptyText = "Klikni sem a stiskni klávesu";
            IsReadOnly = true;
            IsReadOnlyCaretVisible = false;
            IsUndoEnabled = false;
            ContextMenu = null;
            Cursor = Cursors.Hand;
            FontWeight = FontWeights.SemiBold;
            SetResourceReference(StyleProperty, typeof(TextBox));
            UpdateText();
        }

        public HotkeyDef Hotkey { get { return Vk == 0 ? null : new HotkeyDef(Vk, Modifiers); } }

        public void SetKey(int vk, int scan, bool ext, Mods mods)
        {
            Vk = vk;
            Scan = scan;
            Ext = ext;
            Modifiers = mods;
            UpdateText();
        }

        public void SetHotkey(HotkeyDef k)
        {
            if (k == null) SetKey(0, 0, false, Mods.None);
            else SetKey(k.Vk, KeyNames.ScanFor(k.Vk), KeyNames.IsExtended(k.Vk), k.Modifiers);
        }

        private void UpdateText()
        {
            Text = Vk != 0 ? KeyNames.Combo(Modifiers, Vk, Scan, Ext) : IsKeyboardFocused ? "Stiskni klávesu…" : EmptyText;
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            UpdateText();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            _pendingModVk = 0;
            UpdateText();
        }

        private static Key RealKey(KeyEventArgs e)
        {
            if (e.Key == Key.System) return e.SystemKey;
            if (e.Key == Key.ImeProcessed) return e.ImeProcessedKey;
            if (e.Key == Key.DeadCharProcessed) return e.DeadCharProcessedKey;
            return e.Key;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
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
            Capture(vk, mods);
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            e.Handled = true;
            int vk = KeyInterop.VirtualKeyFromKey(RealKey(e));
            if (_pendingModVk != 0 && KeyNames.IsModifier(vk))
            {
                int mod = _pendingModVk; // samotny modifikator (napr. jen Shift)
                _pendingModVk = 0;
                Capture(mod, Mods.None);
            }
        }

        private void Capture(int vk, Mods mods)
        {
            SetKey(vk, KeyNames.ScanFor(vk), KeyNames.IsExtended(vk), mods);
            var h = KeyCaptured;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
