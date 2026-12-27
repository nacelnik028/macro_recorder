using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Makra
{
    /// <summary>Uprava kroku: vyber, presouvani, schranka, zpet a znovu, pridavani a vyber mista na obrazovce.</summary>
    public partial class MainWindow
    {
        private const string DragFormat = "Makra.PresunKroku";

        private Point _dragFrom;
        private bool _dragArmed;
        private MacroAction _dragItem;
        /// <summary>Klik do vicenasobneho vyberu – vyber se zuzi az po pusteni, kdyz se netahlo.</summary>
        private bool _clickPending;
        private int _lastAutoScroll;

        private Action<bool, int, int, int?> _captureDone;
        private Action<bool, int, int, int, int, int[]> _regionDone;
        private RegionFrame _regionFrame;
        private WindowState _stateBeforeCapture;

        // ================================================================ zmeny a historie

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
            SaveMacro(_current);
            UpdateStepInfo();
        }

        private void PushUndo()
        {
            if (_current != null) _history.Push(_current.Actions);
        }

        private void Undo_Click(object sender, RoutedEventArgs e) { Undo(); }
        private void Redo_Click(object sender, RoutedEventArgs e) { Redo(); }

        internal void Undo() { ApplyHistory(_current == null ? null : _history.Undo(_current.Actions), "Není co vrátit.", "Poslední změna byla vrácena. Ctrl+Y ji provede znovu."); }

        internal void Redo() { ApplyHistory(_current == null ? null : _history.Redo(_current.Actions), "Není co opakovat.", "Změna je zpátky."); }

        private void ApplyHistory(List<MacroAction> steps, string nothing, string done)
        {
            if (_mode != Mode.Idle) return;
            if (steps == null)
            {
                SetStatus(nothing);
                return;
            }
            _current.Actions = steps;
            SaveMacro(_current);
            ShowMacro(_current, true);
            SetStatus(done);
        }

        private void UpdateStepInfo()
        {
            int n = _steps.Count;
            string count = n + " " + Fmt.Plural(n, "krok", "kroky", "kroků");
            NoStepsPanel.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            string info = count;
            if (_current != null && n > 0)
            {
                info += "   ·   jeden průchod trvá " + Fmt.Ms(_current.PassMs);
                if (_current.WaitsForScreen) info += " + čekání";
                if (_current.Repeat > 1) info += "   ·   celkem " + Fmt.Ms(_current.PlaybackMs);
                else if (_current.Repeat == 0) info += "   ·   opakuje se neomezeně";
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

        // ================================================================ vyber

        private List<int> SelectedIndices()
        {
            var selected = new HashSet<object>(StepList.SelectedItems.Cast<object>());
            var list = new List<int>();
            for (int i = 0; i < _steps.Count; i++)
                if (selected.Contains(_steps[i])) list.Add(i);
            return list;
        }

        internal void SelectSteps(IEnumerable<MacroAction> items)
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

        private void StepList_SelectionChanged(object sender, SelectionChangedEventArgs e) { UpdateButtons(); }

        private static ListBoxItem RowAt(object source)
        {
            var dep = source as DependencyObject;
            while (dep != null && !(dep is ListBoxItem)) dep = VisualTreeHelper.GetParent(dep);
            return dep as ListBoxItem;
        }

        private void StepList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && RowAt(e.OriginalSource) != null) EditSelected();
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

        // ================================================================ uprava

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
                    int jumps = ReplaceStep(idx[0], dlg.Result);
                    SetStatus("Krok " + (idx[0] + 1) + " byl upraven" +
                              (jumps > 0 ? ", odkazy na značku taky (" + jumps + ")." : "."));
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

        /// <summary>Vymeni krok. Kdyz se tim prejmenuje znacka, opravi i skoky na ni a vrati jejich pocet.</summary>
        internal int ReplaceStep(int index, MacroAction step)
        {
            PushUndo();
            var old = _steps[index];
            _steps[index] = step;
            int jumps = old.IsLabel && step.IsLabel && !Labels.Same(old.Text, step.Text) ? Labels.Rename(_steps, old.Text, step.Text) : 0;
            Commit();
            SelectSteps(new[] { step });
            return jumps;
        }

        /// <summary>Znacky v otevrenem makru.</summary>
        internal List<string> LabelNames() { return Labels.Names(_steps); }

        private void InsertSteps(int at, List<MacroAction> items)
        {
            PushUndo();
            for (int i = 0; i < items.Count; i++) _steps.Insert(at + i, items[i]);
            Commit();
            SelectSteps(items);
        }

        /// <summary>Za vyberem, bez vyberu na konci.</summary>
        private int InsertPosition()
        {
            var idx = SelectedIndices();
            return idx.Count > 0 ? idx[idx.Count - 1] + 1 : _steps.Count;
        }

        private void DuplicateSelected()
        {
            if (_mode != Mode.Idle) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            var clones = idx.Select(i => _steps[i].Clone()).ToList();
            InsertSteps(InsertPosition(), clones);
            SetStatus("Zkopírováno " + clones.Count + " " + Fmt.Plural(clones.Count, "krok", "kroky", "kroků") + ".");
        }

        internal void DeleteSelected()
        {
            if (_mode != Mode.Idle) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            RemoveSteps(idx);
            SetStatus("Smazáno " + idx.Count + " " + Fmt.Plural(idx.Count, "krok", "kroky", "kroků") + ". Ctrl+Z to vrátí.");
        }

        private void RemoveSteps(List<int> idx)
        {
            PushUndo();
            for (int i = idx.Count - 1; i >= 0; i--) _steps.RemoveAt(idx[i]);
            Commit();
            if (_steps.Count > 0) SelectSteps(new[] { _steps[Math.Min(idx[0], _steps.Count - 1)] });
        }

        private void MoveSelected(int dir)
        {
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            if (dir < 0 && idx[0] == 0) return;
            if (dir > 0 && idx[idx.Count - 1] == _steps.Count - 1) return;
            if (_mode != Mode.Idle) return;
            PushUndo();
            var items = idx.Select(i => _steps[i]).ToList();
            if (dir < 0)
                foreach (int i in idx) _steps.Move(i, i - 1);
            else
                for (int k = idx.Count - 1; k >= 0; k--) _steps.Move(idx[k], idx[k] + 1);
            Commit();
            SelectSteps(items);
        }

        /// <summary>Presune vybrane kroky pred misto v puvodnim seznamu (pretazeni mysi).</summary>
        internal void MoveSelectedTo(int target)
        {
            if (_mode != Mode.Idle || _current == null) return;
            var idx = SelectedIndices();
            if (idx.Count == 0) return;
            var items = idx.Select(i => _steps[i]).ToList();
            var order = StepOps.MoveTo(_steps, new HashSet<int>(idx), target);
            if (order.SequenceEqual(_steps)) return;
            PushUndo();
            int at = order.IndexOf(items[0]);
            for (int i = idx.Count - 1; i >= 0; i--) _steps.RemoveAt(idx[i]);
            for (int i = 0; i < items.Count; i++) _steps.Insert(at + i, items[i]);
            Commit();
            SelectSteps(items);
            SetStatus("Přesunuto " + items.Count + " " + Fmt.Plural(items.Count, "krok", "kroky", "kroků") + ". Ctrl+Z to vrátí.");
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
                a.Delay = a.DelayRandom = 0;
                a.Refresh();
            }
            Commit();
            SetStatus("Pauzy mezi kroky byly zrušeny (kroky typu Pauza zůstaly). Ctrl+Z to vrátí.");
        }

        // ================================================================ schranka

        private void CopySteps_Click(object sender, RoutedEventArgs e) { CopySteps(); }
        private void CutSteps_Click(object sender, RoutedEventArgs e) { CutSteps(); }
        private void PasteSteps_Click(object sender, RoutedEventArgs e) { PasteSteps(); }

        private bool CopySteps()
        {
            var items = SelectedIndices().Select(i => _steps[i]).ToList();
            if (items.Count == 0)
            {
                SetStatus("Nejdřív vyber kroky, které chceš zkopírovat.");
                return false;
            }
            try
            {
                Clipboard.SetDataObject(new DataObject(StepClipboard.DataFormat, StepClipboard.Format(items)), true);
            }
            catch (ExternalException)
            {
                SetStatus("Schránku právě používá jiný program, zkus to znovu.");
                return false;
            }
            SetStatus("Ve schránce " + Fmt.Plural(items.Count, "je ", "jsou ", "je ") + items.Count + " " +
                      Fmt.Plural(items.Count, "krok", "kroky", "kroků") + ". Ctrl+V je vloží, klidně i do jiného makra.");
            return true;
        }

        private void CutSteps()
        {
            if (_mode != Mode.Idle || !CopySteps()) return;
            RemoveSteps(SelectedIndices());
        }

        private void PasteSteps()
        {
            if (_mode != Mode.Idle) return;
            if (_current == null)
            {
                SetStatus("Nejdřív vyber makro, do kterého chceš kroky vložit.");
                return;
            }
            string text = null;
            try
            {
                var data = Clipboard.GetDataObject();
                if (data != null) text = data.GetData(StepClipboard.DataFormat) as string;
            }
            catch (ExternalException)
            {
                SetStatus("Schránku právě používá jiný program, zkus to znovu.");
                return;
            }
            PasteText(text);
        }

        internal void PasteText(string text)
        {
            var items = StepClipboard.Parse(text);
            if (items == null)
            {
                SetStatus("Ve schránce nejsou žádné kroky z Makra.");
                return;
            }
            InsertSteps(InsertPosition(), items);
            SetStatus("Vloženo " + items.Count + " " + Fmt.Plural(items.Count, "krok", "kroky", "kroků") + ".");
        }

        // ================================================================ pretahovani mysi

        private void StepList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragArmed = false;
            _clickPending = false;
            var row = RowAt(e.OriginalSource);
            if (row == null || _mode != Mode.Idle) return;
            _dragItem = row.DataContext as MacroAction;
            _dragFrom = e.GetPosition(StepList);
            _dragArmed = _dragItem != null;
            if (_dragArmed && row.IsSelected && StepList.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1)
            {
                _clickPending = true;
                row.Focus();
                e.Handled = true;
            }
        }

        private void StepList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_clickPending) SelectSteps(new[] { _dragItem });
            _clickPending = false;
            _dragArmed = false;
        }

        private void StepList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
            var d = e.GetPosition(StepList) - _dragFrom;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            _dragArmed = false;
            // bez Ctrl a Shiftu se tahne to, na co uzivatel kliknul, i kdyz mys mezitim prejela na sousedni radek
            bool keep = _clickPending || Keyboard.Modifiers != ModifierKeys.None;
            if (!(keep && StepList.SelectedItems.Contains(_dragItem))) SelectSteps(new[] { _dragItem });
            _clickPending = false;
            try
            {
                DragDrop.DoDragDrop(StepList, new DataObject(DragFormat, "1"), DragDropEffects.Move);
            }
            finally
            {
                DropLine.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>Pred ktery krok by se vlozilo a kde nakreslit caru.</summary>
        private int DropTarget(Point p, out double lineY)
        {
            lineY = 0;
            var row = RowAt(StepList.InputHitTest(new Point(Math.Max(20, Math.Min(p.X, StepList.ActualWidth - 20)), p.Y)));
            if (row == null)
            {
                // pod poslednim krokem
                var last = StepList.ItemContainerGenerator.ContainerFromIndex(_steps.Count - 1) as ListBoxItem;
                if (last == null) return -1;
                double bottom = last.TranslatePoint(new Point(0, last.ActualHeight), StepList).Y;
                if (p.Y < bottom) return -1;
                lineY = bottom;
                return _steps.Count;
            }
            int i = StepList.ItemContainerGenerator.IndexFromContainer(row);
            double top = row.TranslatePoint(new Point(0, 0), StepList).Y;
            bool after = p.Y > top + row.ActualHeight / 2;
            lineY = after ? top + row.ActualHeight : top;
            return after ? i + 1 : i;
        }

        private void StepList_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (!e.Data.GetDataPresent(DragFormat) || _mode != Mode.Idle) return;
            e.Effects = DragDropEffects.Move;
            var p = e.GetPosition(StepList);
            AutoScroll(p.Y);
            double y;
            if (DropTarget(p, out y) < 0) return;
            DropLine.Margin = new Thickness(8, Math.Max(0, Math.Min(y - 1, StepList.ActualHeight - 2)), 8, 0);
            DropLine.Visibility = Visibility.Visible;
        }

        private void StepList_DragLeave(object sender, DragEventArgs e) { DropLine.Visibility = Visibility.Collapsed; }

        private void StepList_Drop(object sender, DragEventArgs e)
        {
            DropLine.Visibility = Visibility.Collapsed;
            e.Handled = true;
            if (!e.Data.GetDataPresent(DragFormat)) return;
            double y;
            int target = DropTarget(e.GetPosition(StepList), out y);
            if (target >= 0) MoveSelectedTo(target);
        }

        private void AutoScroll(double y)
        {
            int dir = y < 26 ? -1 : y > StepList.ActualHeight - 26 ? 1 : 0;
            if (dir == 0 || unchecked(Environment.TickCount - _lastAutoScroll) < 60) return;
            _lastAutoScroll = Environment.TickCount;
            var scroll = VisualTreeHelper.GetChild(StepList, 0) as ScrollViewer;
            if (scroll == null) return;
            if (dir < 0) scroll.LineUp(); else scroll.LineDown();
        }

        // ================================================================ pridavani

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

        private void AddWaitColor_Click(object sender, RoutedEventArgs e)
        {
            AddStep(NewWaitColor());
        }

        internal static MacroAction NewWaitColor()
        {
            var p = CursorPos();
            return new MacroAction
            {
                Kind = ActionKind.WaitColor, X = p.X, Y = p.Y, Tolerance = 16, Timeout = 30000, StopOnTimeout = true
            };
        }

        private void AddWaitNumber_Click(object sender, RoutedEventArgs e) { AddStep(NewWaitNumber()); }
        private void AddWaitImage_Click(object sender, RoutedEventArgs e) { AddStep(NewWaitImage()); }
        private void AddAlign_Click(object sender, RoutedEventArgs e) { AddStep(NewAlign()); }
        private void AddLabel_Click(object sender, RoutedEventArgs e) { AddStep(new MacroAction { Kind = ActionKind.Label }); }
        private void AddJump_Click(object sender, RoutedEventArgs e) { AddStep(new MacroAction { Kind = ActionKind.Jump }); }

        internal static MacroAction NewWaitNumber()
        {
            return new MacroAction { Kind = ActionKind.WaitNumber, Timeout = 30000, StopOnTimeout = true };
        }

        internal static MacroAction NewWaitImage()
        {
            return new MacroAction { Kind = ActionKind.WaitImage, Match = 90, Timeout = 30000, StopOnTimeout = true };
        }

        internal static MacroAction NewAlign()
        {
            return new MacroAction { Kind = ActionKind.Align, Match = 60, Tolerance = 12, Timeout = 30000, StopOnTimeout = true };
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
            int at = InsertPosition();
            InsertSteps(at, new List<MacroAction> { dlg.Result });
            SetStatus("Přidán krok " + (at + 1) + ": " + dlg.Result.Title.ToLower() + ".");
        }

        // ================================================================ vyber mista a oblasti (pro dialog kroku)

        private void HideForCapture(string text, string hint)
        {
            _stateBeforeCapture = WindowState;
            WindowState = WindowState.Minimized; // schova i otevreny dialog
            OverlayWin.ShowState(text, hint, ResColor("Accent"), true);
        }

        private void ShowAfterCapture()
        {
            _hooks.CancelCapture();
            if (_overlay != null) _overlay.Hide();
            if (_regionFrame != null) _regionFrame.Close();
            _regionFrame = null;
            WindowState = _stateBeforeCapture == WindowState.Minimized ? WindowState.Normal : _stateBeforeCapture;
        }

        /// <summary>Uzivatel klikne na misto. Vrati (povedlo se, x, y, barva v tom miste).</summary>
        public void CapturePoint(Action<bool, int, int, int?> done)
        {
            if (_captureDone != null || _regionDone != null) return;
            _captureDone = done;
            HideForCapture("Klikni na místo na obrazovce", "pravé tlačítko nebo Esc = zrušit");
            _hooks.StartCapture();
        }

        /// <summary>Uzivatel tazenim vybere oblast. Vrati (povedlo se, x, y, sirka, vyska, co v ni bylo videt).</summary>
        public void CaptureRegion(Action<bool, int, int, int, int, int[]> done)
        {
            if (_captureDone != null || _regionDone != null) return;
            _regionDone = done;
            HideForCapture("Táhni myší přes oblast", "pravé tlačítko nebo Esc = zrušit");
            _hooks.StartRegionCapture();
        }

        private void FinishCapture(bool ok, int x, int y)
        {
            var done = _captureDone;
            if (done == null) return;
            _captureDone = null;
            int? color = ok ? ScreenColor.PixelAt(x, y) : null; // driv, nez se okno vrati pres to misto
            ShowAfterCapture();
            done(ok, x, y, color);
        }

        private void OnRegionChanged(int x, int y, int w, int h)
        {
            if (_regionDone == null) return;
            if (_regionFrame == null) _regionFrame = new RegionFrame(ResColor("Accent"));
            _regionFrame.ShowAt(x, y, w, h);
        }

        private void FinishRegion(int x, int y, int w, int h)
        {
            var done = _regionDone;
            if (done == null) return;
            _regionDone = null;
            var px = ScreenColor.Capture(x, y, w, h); // driv, nez se okno vrati pres to misto
            ShowAfterCapture();
            done(true, x, y, w, h, px);
        }

        private void CancelCapture()
        {
            var region = _regionDone;
            FinishCapture(false, 0, 0);
            if (region == null) return;
            _regionDone = null;
            ShowAfterCapture();
            region(false, 0, 0, 0, 0, null);
        }
    }
}
