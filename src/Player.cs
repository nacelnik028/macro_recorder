using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Makra
{
    /// <summary>Prevod surove nahravky na prehledne kroky.</summary>
    public static class Recorder
    {
        public static List<MacroAction> Compact(List<RawEvent> events, bool trimTrailingMoves)
        {
            var actions = new List<MacroAction>();
            long prevAbs = 0;
            MacroAction move = null;

            foreach (var e in events)
            {
                long abs = (long)Math.Round(e.Time);
                int dt = (int)Math.Max(0, abs - prevAbs);
                prevAbs = abs;

                if (e.Type == RawEvent.Move)
                {
                    if (move == null)
                    {
                        move = new MacroAction { Kind = ActionKind.Move, Delay = dt, Points = new List<MovePoint>() };
                        move.Points.Add(new MovePoint(e.X, e.Y, 0));
                    }
                    else
                    {
                        var pts = move.Points;
                        var last = pts[pts.Count - 1];
                        // ztencime body na ~1 za 12 ms (plynule, ale ne zbytecne velke)
                        if (pts.Count > 1 && last.T + dt <= 12)
                        {
                            last.X = e.X; last.Y = e.Y; last.T += dt;
                        }
                        else pts.Add(new MovePoint(e.X, e.Y, dt));
                    }
                    continue;
                }

                if (move != null) { actions.Add(move); move = null; }

                var a = new MacroAction { Delay = dt, X = e.X, Y = e.Y };
                switch (e.Type)
                {
                    case RawEvent.Down: a.Kind = ActionKind.MouseDown; a.Button = e.Button; break;
                    case RawEvent.Up: a.Kind = ActionKind.MouseUp; a.Button = e.Button; break;
                    case RawEvent.Wheel: a.Kind = ActionKind.Wheel; a.Delta = e.Data; break;
                    case RawEvent.HWheel: a.Kind = ActionKind.Wheel; a.Delta = e.Data; a.Horizontal = true; break;
                    case RawEvent.KeyDown:
                    case RawEvent.KeyUp:
                        a.Kind = e.Type == RawEvent.KeyDown ? ActionKind.KeyDown : ActionKind.KeyUp;
                        a.X = 0; a.Y = 0;
                        a.Vk = e.Vk; a.Scan = e.Scan; a.Ext = e.Ext;
                        break;
                }
                actions.Add(a);
            }
            if (move != null && !trimTrailingMoves) actions.Add(move);

            MergePairs(actions);
            if (actions.Count > 0) actions[0].Delay = 0;
            return actions;
        }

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
                        Math.Abs(a[j].X - d.X) <= 4 && Math.Abs(a[j].Y - d.Y) <= 4)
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
                if (Math.Abs(p.X - x) > 4 || Math.Abs(p.Y - y) > 4) return false;
            return true;
        }
    }

    /// <summary>Prehravani makra na pozadi pomoci SendInput.</summary>
    public sealed class Player
    {
        private volatile bool _cancel;
        private Thread _thread;
        private readonly bool[] _buttonsDown = new bool[5];
        private readonly HashSet<int> _keysDown = new HashSet<int>();
        private static readonly int InputSize = Marshal.SizeOf(typeof(Native.INPUT));

        /// <summary>(opakovani, index kroku) – vola se z vlakna prehravace.</summary>
        public event Action<int, int> StepStarted;

        /// <summary>true = zastaveno uzivatelem – vola se z vlakna prehravace.</summary>
        public event Action<bool> Finished;

        public bool IsRunning { get { return _thread != null && _thread.IsAlive; } }

        public void Start(List<MacroAction> actions, int repeat, double speed)
        {
            if (IsRunning) return;
            _cancel = false;
            if (speed <= 0) speed = 1;
            _thread = new Thread(() => Run(actions, repeat, speed));
            _thread.Name = "Makra player";
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
        }

        public void Stop() { _cancel = true; }

        private void Run(List<MacroAction> actions, int repeat, double speed)
        {
            bool cancelled = false;
            Native.timeBeginPeriod(1);
            try
            {
                var sw = Stopwatch.StartNew();
                double t = 0;
                int total = 0;
                foreach (var a in actions) total += a.TotalMs;

                for (int rep = 1; repeat == 0 || rep <= repeat; rep++)
                {
                    for (int i = 0; i < actions.Count; i++)
                    {
                        CheckCancel();
                        var a = actions[i];
                        var h = StepStarted;
                        if (h != null) h(rep, i);
                        t += a.Delay / speed;
                        WaitUntil(sw, t);
                        Execute(a, sw, ref t, speed);
                    }
                    if (total < 20) { t += 20; WaitUntil(sw, t); } // ochrana proti zahlceni
                }
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
            catch (Exception ex)
            {
                App.Log("Chyba prehravani: " + ex);
                cancelled = true;
            }
            finally
            {
                ReleaseAll();
                Native.timeEndPeriod(1);
                var f = Finished;
                if (f != null) f(cancelled);
            }
        }

        private void CheckCancel()
        {
            if (_cancel) throw new OperationCanceledException();
        }

        private void WaitUntil(Stopwatch sw, double targetMs)
        {
            while (true)
            {
                CheckCancel();
                double rem = targetMs - sw.Elapsed.TotalMilliseconds;
                if (rem <= 0) return;
                if (rem > 3) Thread.Sleep((int)Math.Min(rem - 2, 30));
                else if (rem > 1.2) Thread.Sleep(1);
                else Thread.Yield();
            }
        }

        private void Execute(MacroAction a, Stopwatch sw, ref double t, double speed)
        {
            switch (a.Kind)
            {
                case ActionKind.Move:
                    if (a.Points != null)
                    {
                        foreach (var p in a.Points)
                        {
                            t += p.T / speed;
                            WaitUntil(sw, t);
                            MoveSmooth(p.X, p.Y);
                        }
                    }
                    break;

                case ActionKind.Click:
                    MoveExact(a.X, a.Y);
                    Button(a.Button, true);
                    t += a.Hold / speed;
                    WaitUntil(sw, t);
                    Button(a.Button, false);
                    break;

                case ActionKind.MouseDown:
                    MoveExact(a.X, a.Y);
                    Button(a.Button, true);
                    break;

                case ActionKind.MouseUp:
                    MoveExact(a.X, a.Y);
                    Button(a.Button, false);
                    break;

                case ActionKind.Wheel:
                    {
                        MoveExact(a.X, a.Y);
                        int left = a.Delta;
                        int sign = Math.Sign(left);
                        if (sign == 0) break;
                        // velke otoceni posleme po jednotlivych "zubech"
                        while (Math.Abs(left) > 120)
                        {
                            Wheel(sign * 120, a.Horizontal);
                            left -= sign * 120;
                            t += 15 / speed;
                            WaitUntil(sw, t);
                        }
                        Wheel(left, a.Horizontal);
                    }
                    break;

                case ActionKind.KeyPress:
                    ModsDown(a.Modifiers);
                    Key(a.Vk, a.Scan, a.Ext, true);
                    t += a.Hold / speed;
                    WaitUntil(sw, t);
                    Key(a.Vk, a.Scan, a.Ext, false);
                    ModsUp(a.Modifiers);
                    break;

                case ActionKind.KeyDown:
                    ModsDown(a.Modifiers);
                    Key(a.Vk, a.Scan, a.Ext, true);
                    break;

                case ActionKind.KeyUp:
                    Key(a.Vk, a.Scan, a.Ext, false);
                    ModsUp(a.Modifiers);
                    break;

                case ActionKind.Text:
                    foreach (char ch in a.Text ?? "")
                    {
                        CheckCancel();
                        if (ch == '\r') continue;
                        if (ch == '\n') { TapVk(0x0D); }
                        else if (ch == '\t') { TapVk(0x09); }
                        else UnicodeChar(ch);
                        t += MacroAction.TextCharDelay / speed;
                        WaitUntil(sw, t);
                    }
                    break;

                case ActionKind.Wait:
                    break;
            }
        }

        // ------------------------------------------------------------------ SendInput

        private static void Send(Native.INPUT[] inputs)
        {
            Native.SendInput((uint)inputs.Length, inputs, InputSize);
        }

        private static Native.INPUT MouseInput(int dx, int dy, uint data, uint flags)
        {
            var i = new Native.INPUT();
            i.type = Native.INPUT_MOUSE;
            i.u.mi.dx = dx;
            i.u.mi.dy = dy;
            i.u.mi.mouseData = data;
            i.u.mi.dwFlags = flags;
            i.u.mi.dwExtraInfo = Native.MakraSignature;
            return i;
        }

        private static Native.INPUT KeyInput(ushort vk, ushort scan, uint flags)
        {
            var i = new Native.INPUT();
            i.type = Native.INPUT_KEYBOARD;
            i.u.ki.wVk = vk;
            i.u.ki.wScan = scan;
            i.u.ki.dwFlags = flags;
            i.u.ki.dwExtraInfo = Native.MakraSignature;
            return i;
        }

        /// <summary>Plynuly pohyb – skutecny vstup mysi (vidi ho i hry a kresleni).</summary>
        private static void MoveSmooth(int x, int y)
        {
            int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
            int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int vw = Math.Max(2, Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN));
            int vh = Math.Max(2, Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));
            int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            int ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            Send(new[] { MouseInput(nx, ny, 0,
                Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK) });
        }

        /// <summary>Presne umisteni pred klikem (na pixel).</summary>
        private static void MoveExact(int x, int y)
        {
            Native.POINT p;
            if (Native.GetCursorPos(out p) && p.X == x && p.Y == y) return;
            MoveSmooth(x, y);
            Native.SetCursorPos(x, y);
        }

        private void Button(int b, bool down)
        {
            uint flags, data = 0;
            switch (b)
            {
                case 1: flags = down ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_RIGHTUP; break;
                case 2: flags = down ? Native.MOUSEEVENTF_MIDDLEDOWN : Native.MOUSEEVENTF_MIDDLEUP; break;
                case 3: flags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP; data = 1; break;
                case 4: flags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP; data = 2; break;
                default: b = 0; flags = down ? Native.MOUSEEVENTF_LEFTDOWN : Native.MOUSEEVENTF_LEFTUP; break;
            }
            Send(new[] { MouseInput(0, 0, data, flags) });
            _buttonsDown[b] = down;
        }

        private static void Wheel(int delta, bool horizontal)
        {
            Send(new[] { MouseInput(0, 0, unchecked((uint)delta),
                horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL) });
        }

        private void Key(int vk, int scan, bool ext, bool down)
        {
            if (scan == 0) scan = KeyNames.ScanFor(vk);
            uint flags = (ext ? Native.KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : Native.KEYEVENTF_KEYUP);
            Send(new[] { KeyInput((ushort)vk, (ushort)scan, flags) });
            if (down) _keysDown.Add(vk); else _keysDown.Remove(vk);
        }

        private void TapVk(int vk)
        {
            bool ext = KeyNames.IsExtended(vk);
            Key(vk, 0, ext, true);
            Key(vk, 0, ext, false);
        }

        private static void UnicodeChar(char ch)
        {
            Send(new[]
            {
                KeyInput(0, ch, Native.KEYEVENTF_UNICODE),
                KeyInput(0, ch, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP)
            });
        }

        private static readonly int[] ModVks = { 0xA2, 0xA0, 0xA4, 0x5B }; // LCtrl, LShift, LAlt, LWin
        private static readonly Mods[] ModFlags = { Mods.Ctrl, Mods.Shift, Mods.Alt, Mods.Win };

        private void ModsDown(Mods m)
        {
            for (int i = 0; i < ModVks.Length; i++)
                if ((m & ModFlags[i]) != 0) Key(ModVks[i], 0, KeyNames.IsExtended(ModVks[i]), true);
        }

        private void ModsUp(Mods m)
        {
            for (int i = ModVks.Length - 1; i >= 0; i--)
                if ((m & ModFlags[i]) != 0) Key(ModVks[i], 0, KeyNames.IsExtended(ModVks[i]), false);
        }

        /// <summary>Po zastaveni pusti vse, co zustalo stisknute.</summary>
        private void ReleaseAll()
        {
            try
            {
                foreach (int vk in new List<int>(_keysDown))
                    Key(vk, 0, KeyNames.IsExtended(vk), false);
                _keysDown.Clear();
                for (int b = 0; b < _buttonsDown.Length; b++)
                    if (_buttonsDown[b]) Button(b, false);
            }
            catch (Exception ex)
            {
                App.Log("ReleaseAll: " + ex.Message);
            }
        }
    }
}
