using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Makra
{
    /// <summary>Preklad stisku na znaky podle rozlozeni klavesnice.</summary>
    public interface ICharMap
    {
        /// <summary>Zapomene rozepsanou mrtvou klavesu.</summary>
        void Reset();

        /// <summary>null = klavesa nic nepise, "" = mrtva klavesa (hacek, carka), ktera ceka na pismeno.</summary>
        string Translate(RawEvent e, bool shift, bool altGr);
    }

    public sealed class KeyboardCharMap : ICharMap
    {
        private readonly StringBuilder _buf = new StringBuilder(16);
        private IntPtr _lastLayout;

        public void Reset()
        {
            // mezernik dokonci pripadnou mrtvou klavesu, ktera by jinak ovlivnila dalsi znak
            var keys = new byte[256];
            for (int i = 0; i < 3; i++)
                if (Native.ToUnicodeEx(0x20, 0x39, keys, _buf, _buf.Capacity, 0, _lastLayout) >= 0) return;
        }

        public string Translate(RawEvent e, bool shift, bool altGr)
        {
            _lastLayout = e.Layout;
            var keys = new byte[256];
            if (shift) { keys[0x10] = 0x80; keys[0xA0] = 0x80; }
            if (altGr) { keys[0x11] = 0x80; keys[0xA2] = 0x80; keys[0x12] = 0x80; keys[0xA5] = 0x80; }
            if (e.Caps) keys[0x14] = 1;
            _buf.Clear();
            int n = Native.ToUnicodeEx((uint)e.Vk, (uint)e.Scan, keys, _buf, _buf.Capacity, 0, e.Layout);
            if (n < 0) return "";
            if (n == 0) return null;
            string s = _buf.ToString(0, Math.Min(n, _buf.Length));
            return s.Length == 0 || s.Any(char.IsControl) ? null : s;
        }
    }

    /// <summary>
    /// Prevod surove nahravky na prehledne kroky: klik, zkratka, drzena klavesa a souvisly text jsou vzdy jeden krok.
    /// Kde by spojeni zmenilo vyznam, zustavaji jednotlive stisky a uvolneni.
    /// </summary>
    public static class Recorder
    {
        /// <summary>Delsi odmlka pri psani rozdeli text na dva kroky.</summary>
        private const int TypingGap = 1000;
        private const int ShortcutSlack = 1000;
        private const int JitterPx = 4;
        /// <summary>Mensi posun pri drzenem pravem tlacitku je jen chveni ruky.</summary>
        private const int TurnMin = 8;
        private const int TurnStepMs = 4;

        public static List<MacroAction> Compact(List<RawEvent> events, bool trimTrailingMoves, bool mergeTyping, ICharMap map)
        {
            var ev = StripJitter(Clean(SplitTurns(events)));
            if (trimTrailingMoves)
            {
                int end = ev.Count;
                while (end > 0 && ev[end - 1].Type == RawEvent.Move) end--;
                ev.RemoveRange(end, ev.Count - end);
            }

            var actions = new Builder(ev, mergeTyping, map).Build();
            MergePairs(actions);
            if (actions.Count > 0) actions[0].Delay = 0;
            return actions;
        }

        /// <summary>
        /// Pri kazdem drzeni praveho tlacitka necha bud pohyb kurzoru, nebo skutecny posun mysi. Posun vyhraje,
        /// kdyz mys ujela daleko, ale kurzor zustal na miste – tak hry otaceji kameru.
        /// </summary>
        private static List<RawEvent> SplitTurns(List<RawEvent> events)
        {
            var result = new List<RawEvent>(events.Count);
            int i = 0;
            while (i < events.Count)
            {
                var e = events[i];
                if (e.Type != RawEvent.Down || e.Button != 1)
                {
                    if (e.Type != RawEvent.Turn) result.Add(e);
                    i++;
                    continue;
                }
                int end = i + 1;
                while (end < events.Count && !(events[end].Type == RawEvent.Up && events[end].Button == 1)) end++;
                int drop = CursorLocked(events, i, Math.Min(end, events.Count - 1)) ? RawEvent.Move : RawEvent.Turn;
                for (; i < end; i++) if (events[i].Type != drop) result.Add(events[i]);
            }
            return result;
        }

        private static bool CursorLocked(List<RawEvent> ev, int from, int to)
        {
            var mouse = new Extent();
            var cursor = new Extent();
            int x = 0, y = 0;
            mouse.Add(0, 0);
            for (int i = from; i <= to; i++)
            {
                if (IsKey(ev[i])) continue;
                if (ev[i].Type == RawEvent.Turn) mouse.Add(x += ev[i].X, y += ev[i].Y);
                else cursor.Add(ev[i].X, ev[i].Y);
            }
            return mouse.Size >= TurnMin && cursor.Size * 2 <= mouse.Size;
        }

        /// <summary>Jak velke uzemi body zabraly (delsi strana).</summary>
        private sealed class Extent
        {
            private int _x0 = int.MaxValue, _y0 = int.MaxValue, _x1 = int.MinValue, _y1 = int.MinValue;

            public void Add(int x, int y)
            {
                _x0 = Math.Min(_x0, x); _x1 = Math.Max(_x1, x);
                _y0 = Math.Min(_y0, y); _y1 = Math.Max(_y1, y);
            }

            public long Size { get { return Math.Max((long)_x1 - _x0, (long)_y1 - _y0); } }
        }

        private static bool IsKey(RawEvent e) { return e.Type == RawEvent.KeyDown || e.Type == RawEvent.KeyUp; }

        /// <summary>Sloucí automaticke opakovani drzenych klaves a dorovna stisky bez uvolneni i naopak.</summary>
        private static List<RawEvent> Clean(List<RawEvent> events)
        {
            var result = new List<RawEvent>(events.Count);
            var held = new Dictionary<int, RawEvent>();
            var buttons = new HashSet<int>();
            double last = 0;
            foreach (var e in events)
            {
                last = Math.Max(last, e.Time);
                if (e.Type == RawEvent.KeyDown)
                {
                    RawEvent first;
                    if (held.TryGetValue(e.Vk, out first)) { first.Repeats++; continue; }
                    e.Repeats = 0;
                    held[e.Vk] = e;
                }
                else if (e.Type == RawEvent.KeyUp)
                {
                    if (!held.Remove(e.Vk)) continue; // stisknuto uz pred nahravanim (treba Ctrl ze zkratky)
                }
                else if (e.Type == RawEvent.Down) buttons.Add(e.Button);
                else if (e.Type == RawEvent.Up && !buttons.Remove(e.Button)) continue;
                result.Add(e);
            }

            // klavesy drzene pri zastaveni nahravani
            var open = held.Values.OrderBy(e => KeyNames.IsModifier(e.Vk)).ThenByDescending(e => e.Time).ToList();
            foreach (var e in open)
            {
                int at = result.IndexOf(e);
                if (KeyNames.IsModifier(e.Vk) && result.Skip(at + 1).All(x => x.Type == RawEvent.Move))
                {
                    result.RemoveAt(at); // zacatek zkratky, ktera nahravani zastavila
                    continue;
                }
                result.Add(new RawEvent { Type = RawEvent.KeyUp, Vk = e.Vk, Scan = e.Scan, Ext = e.Ext, Time = last });
            }
            return result;
        }

        /// <summary>Drobne chveni mysi behem psani by jinak text rozdelilo na kousky.</summary>
        private static List<RawEvent> StripJitter(List<RawEvent> ev)
        {
            var result = new List<RawEvent>(ev.Count);
            int i = 0;
            while (i < ev.Count)
            {
                if (ev[i].Type != RawEvent.Move) { result.Add(ev[i++]); continue; }
                int j = i;
                bool small = true;
                while (j < ev.Count && ev[j].Type == RawEvent.Move)
                {
                    if (Math.Abs(ev[j].X - ev[i].X) > JitterPx || Math.Abs(ev[j].Y - ev[i].Y) > JitterPx) small = false;
                    j++;
                }
                bool amongKeys = i > 0 && IsKey(ev[i - 1]) && j < ev.Count && IsKey(ev[j]);
                if (!(small && amongKeys)) result.AddRange(ev.GetRange(i, j - i));
                i = j;
            }
            return result;
        }

        private sealed class Press
        {
            public RawEvent Key;
            public double Start, End;
            public bool Shift, AltGr;
            public string Text;
            public bool IsDead { get { return Text != null && Text.Length == 0; } }
        }

        private sealed class Builder
        {
            private readonly List<RawEvent> _ev;
            private readonly bool _merge;
            private readonly ICharMap _map;
            private readonly List<MacroAction> _out = new List<MacroAction>();
            private readonly List<Press> _run = new List<Press>();
            /// <summary>Kde bude prehravani po poslednim kroku – pauzy se dopocitavaji od nej, takze se cas nerozjede.</summary>
            private long _pos;

            public Builder(List<RawEvent> ev, bool merge, ICharMap map)
            {
                _ev = ev;
                _merge = merge;
                _map = map;
            }

            public List<MacroAction> Build()
            {
                int i = 0;
                while (i < _ev.Count)
                {
                    int j = i;
                    if (!IsKey(_ev[i]))
                    {
                        while (j < _ev.Count && !IsKey(_ev[j])) j++;
                        Flush();
                        Raw(i, j);
                    }
                    else
                    {
                        bool onlyKeys = true;
                        var held = new HashSet<int>();
                        do
                        {
                            var e = _ev[j++];
                            if (e.Type == RawEvent.KeyDown) held.Add(e.Vk);
                            else if (e.Type == RawEvent.KeyUp) held.Remove(e.Vk);
                            else onlyKeys = false;
                        }
                        while (held.Count > 0 && j < _ev.Count);

                        if (!onlyKeys || !KeyGroup(i, j))
                        {
                            Flush();
                            Raw(i, j);
                        }
                    }
                    i = j;
                }
                Flush();
                return _out;
            }

            private void Emit(MacroAction a, double start)
            {
                a.Delay = 0;
                a.Delay = (int)Math.Max(0, (long)Math.Round(start) - _pos);
                _pos += a.TotalMs;
                _out.Add(a);
            }

            // ------------------------------------------------------------ jednotlive udalosti

            private void Raw(int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    var e = _ev[i];
                    if (e.Type == RawEvent.Move)
                    {
                        int end = i;
                        while (end < to && _ev[end].Type == RawEvent.Move) end++;
                        Emit(BuildMove(i, end), e.Time);
                        i = end - 1;
                        continue;
                    }
                    if (e.Type == RawEvent.Turn)
                    {
                        int end = i;
                        while (end < to && _ev[end].Type == RawEvent.Turn) end++;
                        Emit(BuildTurn(i, end), e.Time);
                        i = end - 1;
                        continue;
                    }
                    var a = new MacroAction { X = e.X, Y = e.Y };
                    switch (e.Type)
                    {
                        case RawEvent.Down: a.Kind = ActionKind.MouseDown; a.Button = e.Button; break;
                        case RawEvent.Up: a.Kind = ActionKind.MouseUp; a.Button = e.Button; break;
                        case RawEvent.Wheel: a.Kind = ActionKind.Wheel; a.Delta = e.Data; break;
                        case RawEvent.HWheel: a.Kind = ActionKind.Wheel; a.Delta = e.Data; a.Horizontal = true; break;
                        default:
                            a.Kind = e.Type == RawEvent.KeyDown ? ActionKind.KeyDown : ActionKind.KeyUp;
                            a.X = 0; a.Y = 0;
                            a.Vk = e.Vk; a.Scan = e.Scan; a.Ext = e.Ext;
                            break;
                    }
                    Emit(a, e.Time);
                }
            }

            private MacroAction BuildMove(int from, int to)
            {
                var pts = new List<MovePoint> { new MovePoint(_ev[from].X, _ev[from].Y, 0) };
                long prev = (long)Math.Round(_ev[from].Time);
                for (int i = from + 1; i < to; i++)
                {
                    var e = _ev[i];
                    long abs = (long)Math.Round(e.Time);
                    int dt = (int)Math.Max(0, abs - prev);
                    prev = abs;
                    var last = pts[pts.Count - 1];
                    // ztencime body na ~1 za 12 ms (plynule, ale ne zbytecne velke)
                    if (pts.Count > 1 && last.T + dt <= 12) { last.X = e.X; last.Y = e.Y; last.T += dt; }
                    else pts.Add(new MovePoint(e.X, e.Y, dt));
                }
                return new MacroAction { Kind = ActionKind.Move, Points = pts };
            }

            /// <summary>Posuny se jen scitaji, zadny se nesmi ztratit.</summary>
            private MacroAction BuildTurn(int from, int to)
            {
                var pts = new List<MovePoint> { new MovePoint(_ev[from].X, _ev[from].Y, 0) };
                long prev = (long)Math.Round(_ev[from].Time);
                for (int i = from + 1; i < to; i++)
                {
                    var e = _ev[i];
                    long abs = (long)Math.Round(e.Time);
                    int dt = (int)Math.Max(0, abs - prev);
                    prev = abs;
                    var last = pts[pts.Count - 1];
                    if (pts.Count > 1 && last.T + dt <= TurnStepMs) { last.X += e.X; last.Y += e.Y; last.T += dt; }
                    else pts.Add(new MovePoint(e.X, e.Y, dt));
                }
                return new MacroAction { Kind = ActionKind.Turn, Points = pts };
            }

            // ------------------------------------------------------------ klavesy

            /// <summary>
            /// Usek od prvniho stisku do chvile, kdy jsou vsechny klavesy pustene.
            /// false = nejde bezpecne zjednodusit.
            /// </summary>
            private bool KeyGroup(int from, int to)
            {
                var mods = new List<Press>();
                var keys = new List<Press>();
                var open = new Dictionary<int, Press>();
                for (int i = from; i < to; i++)
                {
                    var e = _ev[i];
                    if (e.Type == RawEvent.KeyUp) { open[e.Vk].End = e.Time; open.Remove(e.Vk); continue; }
                    var p = new Press
                    {
                        Key = e, Start = e.Time, End = e.Time,
                        Shift = open.Keys.Any(IsShift), AltGr = open.ContainsKey(0xA5)
                    };
                    open[e.Vk] = p;
                    (KeyNames.IsModifier(e.Vk) ? mods : keys).Add(p);
                }

                if (keys.Count == 0)
                {
                    if (mods.Count != 1) return false;
                    mods[0].Key.Repeats = 0;
                    Flush();
                    EmitPress(mods[0], Mods.None);
                    return true;
                }

                bool altGr = mods.Any(m => m.Key.Vk == 0xA5);
                bool onlyShift = mods.All(m => IsShift(m.Key.Vk));
                if (!_merge)
                {
                    if (keys.Count > 1 || altGr) return false;
                    return Shortcut(mods, keys);
                }
                if (altGr && !mods.All(m => m.Key.Vk == 0xA5 || IsShift(m.Key.Vk))) return false;
                return altGr || onlyShift ? Typing(keys) : Shortcut(mods, keys);
            }

            private static bool IsShift(int vk) { return vk == 0x10 || vk == 0xA0 || vk == 0xA1; }

            private static Mods ModOf(int vk)
            {
                switch (vk)
                {
                    case 0x10: case 0xA0: case 0xA1: return Mods.Shift;
                    case 0x11: case 0xA2: case 0xA3: return Mods.Ctrl;
                    case 0x12: case 0xA4: case 0xA5: return Mods.Alt;
                    default: return Mods.Win;
                }
            }

            /// <summary>Klavesy s Ctrl / Shift / Alt / Win (nebo jedina klavesa bez nich).</summary>
            private bool Shortcut(List<Press> mods, List<Press> keys)
            {
                var flags = Mods.None;
                double first = keys[0].Start, last = keys[keys.Count - 1].Start;
                foreach (var m in mods)
                {
                    // modifikator musi platit pro vsechny klavesy a nesmi se drzet vyrazne dele nez ony
                    if (m.Start > first || m.End < last) return false;
                    if (first - m.Start > ShortcutSlack || m.End - keys[keys.Count - 1].End > ShortcutSlack) return false;
                    flags |= ModOf(m.Key.Vk);
                }
                if (keys.Count > 1)
                {
                    // Alt+Tab+Tab neni totez co dvakrat Alt+Tab
                    if ((flags & (Mods.Alt | Mods.Win)) != 0 || keys.Any(k => k.Key.Vk == 0x09)) return false;
                    if (HasHeldOverlap(keys)) return false;
                }
                Flush();
                Sequence(keys);
                foreach (var k in keys) EmitPress(k, flags);
                return true;
            }

            /// <summary>Psani: znaky se sbiraji do textu, ostatni klavesy jsou samostatne kroky.</summary>
            private bool Typing(List<Press> keys)
            {
                if (_run.Count == 0) _map.Reset();
                foreach (var k in keys) k.Text = _map.Translate(k.Key, k.Shift, k.AltGr);
                if (keys.Any(k => k.AltGr && k.Text == null)) return false;
                if (HasHeldOverlap(keys)) return false;
                for (int i = 0; i + 1 < keys.Count; i++)
                    if (keys[i + 1].Start < keys[i].End && keys[i].Text == null && keys[i + 1].Text == null)
                        return false; // napr. sipka nahoru + doprava ve hre

                Sequence(keys);
                foreach (var k in keys)
                {
                    if (k.Text == null || k.Key.Repeats > 0)
                    {
                        Flush();
                        EmitPress(k, k.Shift ? Mods.Shift : Mods.None);
                        continue;
                    }
                    if (_run.Count > 0)
                    {
                        var prev = _run[_run.Count - 1];
                        if (k.Start - prev.Start > TypingGap && !prev.IsDead) FlushRun();
                    }
                    _run.Add(k);
                }
                return true;
            }

            private static bool HasHeldOverlap(List<Press> keys)
            {
                for (int i = 0; i < keys.Count; i++)
                    for (int j = i + 1; j < keys.Count && keys[j].Start < keys[i].End; j++)
                        if (keys[i].Key.Repeats > 0 || keys[j].Key.Repeats > 0) return true;
                return false;
            }

            /// <summary>Prekryvajici se stisky srovna za sebe.</summary>
            private static void Sequence(List<Press> keys)
            {
                for (int i = 0; i + 1 < keys.Count; i++) keys[i].End = Math.Min(keys[i].End, keys[i + 1].Start);
            }

            private void EmitPress(Press p, Mods mods)
            {
                Emit(new MacroAction
                {
                    Kind = ActionKind.KeyPress, Vk = p.Key.Vk, Scan = p.Key.Scan, Ext = p.Key.Ext, Modifiers = mods,
                    Hold = (int)(Math.Round(p.End) - Math.Round(p.Start)), Repeats = p.Key.Repeats
                }, p.Start);
            }

            private void Flush()
            {
                FlushRun();
                _map.Reset();
            }

            private void FlushRun()
            {
                if (_run.Count == 0) return;
                Press deadTail = null;
                if (_run[_run.Count - 1].IsDead)
                {
                    deadTail = _run[_run.Count - 1];
                    _run.RemoveAt(_run.Count - 1);
                }

                string text = string.Concat(_run.Select(p => p.Text));
                bool single = _run.Count == 1;
                // jedina klavesa zustava klavesou (kvuli hram a zkratkam na webu), AltGr znak ale jinak zapsat nejde
                if (text.Trim().Length > 0 && (!single || _run[0].AltGr))
                {
                    double first = _run[0].Start, last = _run[_run.Count - 1].Start;
                    int perChar = single ? 0 : (int)Math.Round((last - first) * _run.Count / (_run.Count - 1) / text.Length);
                    Emit(new MacroAction
                    {
                        Kind = ActionKind.Text, Text = text, CharDelay = single ? 0 : Math.Max(1, Math.Min(2000, perChar))
                    }, first);
                }
                else
                {
                    foreach (var p in _run) EmitPress(p, p.Shift ? Mods.Shift : Mods.None);
                }
                if (deadTail != null) EmitPress(deadTail, deadTail.Shift ? Mods.Shift : Mods.None);
                _run.Clear();
            }
        }

        // ================================================================ sousedni stisk a uvolneni

        /// <summary>Stisk + uvolneni hned po sobe = jeden krok "Klik" / "Klavesa".</summary>
        private static void MergePairs(List<MacroAction> a)
        {
            for (int i = 0; i < a.Count; i++)
            {
                var d = a[i];
                if (d.Kind == ActionKind.MouseDown)
                {
                    int j = i + 1;
                    int extra = 0;
                    if (j < a.Count && a[j].Kind == ActionKind.Move && IsSmallMove(a[j], d.X, d.Y))
                    {
                        extra = a[j].Delay + a[j].MoveDuration;
                        j++;
                    }
                    if (j < a.Count && a[j].Kind == ActionKind.MouseUp && a[j].Button == d.Button &&
                        Math.Abs(a[j].X - d.X) <= JitterPx && Math.Abs(a[j].Y - d.Y) <= JitterPx)
                    {
                        var c = new MacroAction
                        {
                            Kind = ActionKind.Click, Delay = d.Delay, X = d.X, Y = d.Y,
                            Button = d.Button, Hold = extra + a[j].Delay
                        };
                        a.RemoveRange(i, j - i + 1);
                        a.Insert(i, c);
                    }
                }
                else if (d.Kind == ActionKind.KeyDown && i + 1 < a.Count)
                {
                    var u = a[i + 1];
                    if (u.Kind == ActionKind.KeyUp && u.Vk == d.Vk)
                    {
                        var p = new MacroAction
                        {
                            Kind = ActionKind.KeyPress, Delay = d.Delay, Vk = d.Vk, Scan = d.Scan,
                            Ext = d.Ext, Hold = u.Delay
                        };
                        a.RemoveRange(i, 2);
                        a.Insert(i, p);
                    }
                }
            }
        }

        private static bool IsSmallMove(MacroAction m, int x, int y)
        {
            if (m.Points == null) return true;
            foreach (var p in m.Points)
                if (Math.Abs(p.X - x) > JitterPx || Math.Abs(p.Y - y) > JitterPx) return false;
            return true;
        }
    }
}
