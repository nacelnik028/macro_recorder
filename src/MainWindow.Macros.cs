using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Makra
{
    /// <summary>Seznam maker, jejich ukladani, kos, import a export a volby prehravani.</summary>
    public partial class MainWindow
    {
        private const int MaxPauseMs = 86400000; // den

        // ================================================================ seznam

        private void MacroList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var m = MacroList.SelectedItem as Macro;
            if (m == null && _current != null && _macros.Contains(_current)) return; // jen ho skrylo hledani
            if (m != _current || m == null) ShowMacro(m);
        }

        private void SelectMacro(Macro m)
        {
            if (!Search.Matches(m.Name, SearchBox.Text)) SearchBox.Text = "";
            MacroList.SelectedItem = m;
            MacroList.ScrollIntoView(m);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_macroView == null) return;
            _macroView.Refresh();
            if (_current != null && MacroList.SelectedItem != _current && _macroView.Contains(_current))
                MacroList.SelectedItem = _current;
            UpdateMacroCount();
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) SearchBox.Text = "";
            else if ((e.Key == Key.Enter || e.Key == Key.Down) && MacroList.Items.Count > 0)
            {
                if (MacroList.SelectedItem == null) MacroList.SelectedIndex = 0;
                MacroList.UpdateLayout();
                var c = MacroList.ItemContainerGenerator.ContainerFromItem(MacroList.SelectedItem) as ListBoxItem;
                if (c != null) c.Focus();
            }
            else return;
            e.Handled = true;
        }

        private void ShowMacro(Macro m, bool keepHistory = false)
        {
            if (!keepHistory && m != _current) _history.Clear();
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
                PauseBox.Text = m.RepeatPause.ToString();
                MacroKeyBtn.Content = m.Hotkey == null ? "Nastavit…" : m.Hotkey.ToString();
                OnlyInBtn.Value = m.OnlyIn;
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
            int shown = MacroList.Items.Count;
            MacroCountText.Text = _macros.Count == 0 ? "" : shown == _macros.Count ? shown.ToString() : shown + " z " + _macros.Count;
            SearchPanel.Visibility = _macros.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyListText.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyListText.Text = _macros.Count > 0 ? "Hledání nic neodpovídá."
                : "Zatím tu nejsou žádná makra. Nahraj první klávesou " + _settings.RecordKey + ".";
        }

        private string UniqueName(string name)
        {
            if (_macros.All(m => m.Name != name)) return name;
            int n = 2;
            while (_macros.Any(m => m.Name == name + " (" + n + ")")) n++;
            return name + " (" + n + ")";
        }

        private void DuplicateMacro_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null || _mode != Mode.Idle) return;
            CommitName();
            var copy = _current.CloneAs(UniqueName(_current.Name + " (kopie)"));
            _macros.Insert(_macros.IndexOf(_current) + 1, copy);
            SelectMacro(copy);
            UpdateMacroCount();
            SaveMacro(copy);
            SetStatus("Vytvořena kopie „" + copy.Name + "“.");
        }

        // ================================================================ ukladani

        /// <summary>Ulozi makro. Kdyz to nejde, zustane v pameti, uzivatel to uvidi a zkusi se to znovu.</summary>
        private bool SaveMacro(Macro m)
        {
            bool ok;
            try
            {
                Storage.Save(m);
                ok = true;
                if (_unsaved.Remove(m) && _unsaved.Count == 0) HideNotice();
            }
            catch (Exception ex)
            {
                ok = false;
                App.Log("Ukladani: " + ex);
                _unsaved.Add(m);
                ShowNotice("Makro „" + m.Name + "“ se nepodařilo uložit: " + ex.Message.Trim() +
                           " Zůstává otevřené, ale po zavření aplikace by se změny ztratily.", "Zkusit znovu", RetryUnsaved);
            }
            m.Refresh();
            return ok;
        }

        private void RetryUnsaved()
        {
            foreach (var m in _unsaved.ToList()) SaveMacro(m);
        }

        private void ReportLoadProblems(LoadResult r)
        {
            var parts = new List<string>();
            if (r.Broken.Count > 0)
                parts.Add("Poškozená makra, která nejde načíst: " + string.Join(", ", r.Broken) + ". Jejich soubory jsem odložil stranou.");
            if (r.Unreadable.Count > 0)
                parts.Add("Tyto soubory teď nejde otevřít, možná je používá jiný program: " + string.Join(", ", r.Unreadable) + ".");
            if (parts.Count == 0) return;
            string folder = r.Broken.Count > 0 ? Storage.BrokenDir : Storage.MacroDir;
            ShowNotice(string.Join(" ", parts), "Otevřít složku", () => OpenFolder(folder));
        }

        // ================================================================ kos

        private void DeleteMacro_Click(object sender, RoutedEventArgs e)
        {
            if (_current != null && _mode == Mode.Idle) DeleteMacro(_current);
        }

        internal void DeleteMacro(Macro m)
        {
            CommitName();
            try
            {
                Storage.MoveToTrash(m);
            }
            catch (Exception ex)
            {
                App.Log("Mazani: " + ex);
                ShowNotice("Makro „" + m.Name + "“ se nepodařilo smazat: " + ex.Message.Trim());
                return;
            }
            int idx = MacroList.Items.IndexOf(m);
            _unsaved.Remove(m);
            _macros.Remove(m);
            if (MacroList.Items.Count > 0) MacroList.SelectedIndex = Math.Max(0, Math.Min(idx, MacroList.Items.Count - 1));
            else if (_macros.Count > 0) SelectMacro(_macros[0]);
            else ShowMacro(null);
            UpdateHotkeys();
            SetStatus("Makro „" + m.Name + "“ je v koši.", "Vrátit", () =>
            {
                var item = Storage.ListTrash().FirstOrDefault(t => t.Macro.Id == m.Id);
                if (item != null) RestoreMacro(item);
            });
        }

        private void RestoreMacro(TrashItem item)
        {
            if (_mode != Mode.Idle) return;
            Macro m;
            try
            {
                m = item.Macro;
                if (m.Hotkey != null && HotkeyOwner(m.Hotkey, m) != null) m.Hotkey = null; // klavesu mezitim dostal nekdo jiny
                Storage.Restore(item);
            }
            catch (Exception ex)
            {
                App.Log("Obnova z kose: " + ex);
                ShowNotice("Makro se nepodařilo vrátit z koše: " + ex.Message.Trim());
                return;
            }
            int at = 0;
            while (at < _macros.Count && _macros[at].Created > m.Created) at++;
            _macros.Insert(at, m);
            SelectMacro(m);
            UpdateHotkeys();
            SetStatus("Makro „" + m.Name + "“ je zpátky.");
        }

        private void Trash_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = TrashBtn, Placement = PlacementMode.Top };
            var items = Storage.ListTrash();
            if (items.Count == 0) menu.Items.Add(new MenuItem { Header = "Koš je prázdný", Tag = "\uE74D", IsEnabled = false });
            foreach (var item in items.Take(15))
            {
                var it = item;
                var mi = new MenuItem
                {
                    // TextBlock, aby se podtrzitko v nazvu nebralo jako klavesova zkratka
                    Header = new TextBlock { Text = "Vrátit „" + it.Macro.Name + "“   ·   " + it.DeletedAt.ToLocalTime().ToString("d. M. H:mm") },
                    Tag = "\uE7A7"
                };
                mi.Click += (s, a) => RestoreMacro(it);
                menu.Items.Add(mi);
            }
            if (items.Count > 0)
            {
                menu.Items.Add(new Separator());
                var empty = new MenuItem { Header = "Vysypat koš…", Tag = "\uE74D" };
                empty.Click += (s, a) =>
                {
                    if (!Ask("Smazat z koše natrvalo " + items.Count + " " + Fmt.Plural(items.Count, "makro", "makra", "maker") +
                             "?\nTohle už vrátit nejde.", "Vysypat koš")) return;
                    try
                    {
                        Storage.EmptyTrash();
                        SetStatus("Koš je prázdný.");
                    }
                    catch (Exception ex)
                    {
                        App.Log("Kos: " + ex);
                        ShowNotice("Koš se nepodařilo celý vysypat: " + ex.Message.Trim());
                    }
                };
                menu.Items.Add(empty);
            }
            menu.IsOpen = true;
        }

        // ================================================================ import a export

        private void ExportMacro_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null || _mode != Mode.Idle) return;
            CommitName();
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Exportovat makro", FileName = Storage.ExportFileName(_current.Name),
                Filter = "Makro (*.makro)|*.makro", DefaultExt = Storage.ExportExtension
            };
            if (Modal(() => dlg.ShowDialog(this)) != true) return;
            try
            {
                Storage.Export(_current, dlg.FileName);
                SetStatus("Makro „" + _current.Name + "“ je uložené v souboru " + Path.GetFileName(dlg.FileName) + ".");
            }
            catch (Exception ex)
            {
                App.Log("Export: " + ex);
                ShowNotice("Export se nepovedl: " + ex.Message.Trim());
            }
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            if (_mode != Mode.Idle) return;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importovat makra", Multiselect = true,
                Filter = "Makra (*.makro, *.json)|*.makro;*.json|Všechny soubory|*.*"
            };
            if (Modal(() => dlg.ShowDialog(this)) == true) ImportFiles(dlg.FileNames);
        }

        internal void ImportFiles(IEnumerable<string> files)
        {
            CommitName();
            var errors = new List<string>();
            Macro last = null;
            int n = 0;
            foreach (var file in files)
            {
                try
                {
                    var m = Storage.Import(file);
                    m.Name = UniqueName(m.Name);
                    _macros.Insert(0, m);
                    SaveMacro(m);
                    last = m;
                    n++;
                }
                catch (Exception ex)
                {
                    App.Log("Import " + file + ": " + ex);
                    errors.Add(Path.GetFileName(file) + " – " + ex.Message.Trim());
                }
            }
            if (last != null) SelectMacro(last);
            UpdateMacroCount();
            if (n > 0) SetStatus(n == 1 ? "Importováno makro „" + last.Name + "“. Než ho spustíš, projdi si kroky."
                                        : "Importováno " + n + " " + Fmt.Plural(n, "makro", "makra", "maker") + ". Než je spustíš, projdi si kroky.");
            if (errors.Count > 0) ShowNotice("Nepodařilo se načíst: " + string.Join("; ", errors));
        }

        // ================================================================ nazev a volby

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _settings == null) return;
            _settings.HideWindow = HideWindowCheck.IsChecked == true;
            _settings.RecordMoves = RecordMovesCheck.IsChecked == true;
            Storage.SaveSettings(_settings);
        }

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
                SaveMacro(_current);
            }
        }

        private void NameBox_LostFocus(object sender, RoutedEventArgs e) { CommitName(); }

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
            if (int.TryParse(RepeatBox.Text, out v) && v >= 1 && v <= Macro.MaxRepeat && v != _current.Repeat)
            {
                _current.Repeat = v;
                SaveMacro(_current);
                UpdateStepInfo();
            }
        }

        /// <summary>Prazdne pole nebo nula se vrati na posledni platnou hodnotu.</summary>
        private void RepeatBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_current != null && _current.Repeat != 0) RepeatBox.Text = _current.Repeat.ToString();
        }

        private void PauseBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_loading || _current == null) return;
            int v;
            if (int.TryParse(PauseBox.Text, out v) && v >= 0 && v <= MaxPauseMs && v != _current.RepeatPause)
            {
                _current.RepeatPause = v;
                SaveMacro(_current);
                UpdateStepInfo();
            }
        }

        private void PauseBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_current != null) PauseBox.Text = _current.RepeatPause.ToString();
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
                _current.Repeat = int.TryParse(RepeatBox.Text, out v) && v >= 1 && v <= Macro.MaxRepeat ? v : 1;
                RepeatBox.Text = _current.Repeat.ToString();
                RepeatBox.IsEnabled = true;
            }
            SaveMacro(_current);
            UpdateStepInfo();
        }

        private void Speed_Checked(object sender, RoutedEventArgs e)
        {
            if (_loading || _current == null) return;
            var rb = (RadioButton)sender;
            _current.Speed = double.Parse((string)rb.Tag, CultureInfo.InvariantCulture);
            SaveMacro(_current);
            UpdateStepInfo();
        }

        // ---------------------------------------------------------------- vlastni klavesa makra

        /// <summary>Nazev makra, ktere klavesu pouziva.</summary>
        private string MacroUsing(HotkeyDef k)
        {
            var m = _macros.FirstOrDefault(x => k.Same(x.Hotkey));
            return m == null ? null : m.Name;
        }

        /// <summary>Kdo klavesu pouziva krome daneho makra, null = je volna.</summary>
        private string HotkeyOwner(HotkeyDef k, Macro except)
        {
            if (k.Same(_settings.RecordKey)) return "nahrávání";
            if (k.Same(_settings.PlayKey)) return "přehrávání";
            if (k.Same(_settings.StopKey)) return "zastavení přehrávání";
            var m = _macros.FirstOrDefault(x => x != except && k.Same(x.Hotkey));
            return m == null ? null : "makro „" + m.Name + "“";
        }

        // ---------------------------------------------------------------- okno, do ktereho makro patri

        /// <summary>Nabidka: kdekoli, vybrany program a programy s otevrenym oknem.</summary>
        private List<KeyValuePair<string, string>> OnlyInChoices()
        {
            var list = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(null, "Kdekoli") };
            var open = OpenWindows.List(Process.GetCurrentProcess().Id);
            string now = _current == null ? null : _current.OnlyIn;
            if (now != null && !open.Exists(w => string.Equals(w.App, now, StringComparison.OrdinalIgnoreCase)))
                list.Add(new KeyValuePair<string, string>(now, now + "   ·   teď neběží"));
            foreach (var w in open)
                list.Add(new KeyValuePair<string, string>(w.App, (w.Title.Length > 50 ? w.Title.Substring(0, 49) + "…" : w.Title) + "   ·   " + w.App));
            return list;
        }

        internal void SetOnlyIn(string app)
        {
            if (_current == null || _mode != Mode.Idle) return;
            _current.OnlyIn = app;
            OnlyInBtn.Value = app;
            SaveMacro(_current);
            SetStatus(app == null ? "Makro „" + _current.Name + "“ se přehraje kdekoli."
                                  : "Makro „" + _current.Name + "“ hraje jen v okně programu " + app + ". Jinde počká.");
        }

        private void MacroKey_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null || _mode != Mode.Idle) return;
            CommitName();
            var m = _current;
            var dlg = new HotkeyDialog(m.Name, m.Hotkey, k => HotkeyOwner(k, m));
            if (ShowModal(dlg) != true) return;
            m.Hotkey = dlg.Result;
            MacroKeyBtn.Content = m.Hotkey == null ? "Nastavit…" : m.Hotkey.ToString();
            SaveMacro(m);
            UpdateHotkeys();
            SetStatus(m.Hotkey == null ? "Makro „" + m.Name + "“ už nemá vlastní klávesu."
                                       : "Makro „" + m.Name + "“ přehraješ klávesou " + m.Hotkey + ".");
        }
    }
}
