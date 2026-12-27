using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Makra
{
    public class RawEvent
    {
        public const int Move = 0, Down = 1, Up = 2, Wheel = 3, HWheel = 4, KeyDown = 5, KeyUp = 6, Turn = 7;
        public int Type;
        /// <summary>Misto na obrazovce, u Turn posun mysi.</summary>
        public int X, Y;
        public int Button;
        public int Data;
        public int Vk, Scan;
        public bool Ext;
        /// <summary>Caps Lock a rozlozeni klavesnice v okne, kam se psalo.</summary>
        public bool Caps;
        public IntPtr Layout;
        /// <summary>Kolikrat Windows stisk samy zopakovaly (doplni Recorder).</summary>
        public int Repeats;
        public double Time;
    }

    /// <summary>
    /// Globalni nizkourovnove hooky mysi a klavesnice. Bezi na vlastnim vlakne s message loopem,
    /// aby je nezdrzovalo UI. Obsluhuje zkratky, nahravani a vyber mista nebo oblasti na obrazovce.
    /// </summary>
    public sealed class InputHooks : IDisposable
    {
        private const int VK_ESCAPE = 0x1B;
        private enum Capture { None, Point, Region }

        private readonly Dispatcher _ui;
        private readonly uint _pid;
        private readonly Native.LowLevelProc _kbProc;
        private readonly Native.LowLevelProc _mouseProc;
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);
        private Thread _thread;
        private uint _threadId;
        private IntPtr _kbHook, _mouseHook;

        private readonly object _lock = new object();
        private List<RawEvent> _events = new List<RawEvent>();
        private Stopwatch _sw = new Stopwatch();
        private readonly HashSet<int> _recordedKeys = new HashSet<int>();
        private int _actionCount;
        private readonly bool[] _skipUp = new bool[5];

        private volatile bool _recording;
        private volatile bool _recordMoves = true;
        /// <summary>Drzi se prave tlacitko, kterym hry otaceji kameru.</summary>
        private volatile bool _rightHeld;
        private RawMouse _rawMouse;
        private volatile Capture _capture;
        private bool _dragging;
        private Native.POINT _dragStart;
        private int _regionPosted;
        private Native.POINT _dragLast;
        private bool _swallowLUp, _swallowRUp, _swallowEscUp;
        private readonly HashSet<int> _heldModifiers = new HashSet<int>();

        /// <summary>Rozhodovani, co je zkratka.</summary>
        public readonly HotkeyEngine Engine = new HotkeyEngine();

        public event Action<HotkeyBinding> HotkeyPressed;
        public event Action<int, int> PointCaptured;
        /// <summary>(x, y, sirka, vyska) behem tazeni.</summary>
        public event Action<int, int, int, int> RegionChanged;
        public event Action<int, int, int, int> RegionCaptured;
        public event Action CaptureCancelled;

        public InputHooks(Dispatcher ui)
        {
            _ui = ui;
            _pid = (uint)Process.GetCurrentProcess().Id;
            _kbProc = KeyboardProc;
            _mouseProc = MouseProc;
        }

        public bool IsRecording { get { return _recording; } }

        public int RecordedActionCount { get { return Interlocked.CompareExchange(ref _actionCount, 0, 0); } }

        public void Start()
        {
            _thread = new Thread(Run);
            _thread.Name = "Makra hooks";
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.Highest;
            _thread.Start();
            _ready.WaitOne(3000);
        }

        private void Run()
        {
            _threadId = Native.GetCurrentThreadId();
            IntPtr hMod = Native.GetModuleHandle(null);
            _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, hMod, 0);
            _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, hMod, 0);
            if (_kbHook == IntPtr.Zero || _mouseHook == IntPtr.Zero)
                App.Log("SetWindowsHookEx selhal: " + Marshal.GetLastWin32Error());
            _rawMouse = new RawMouse();
            _ready.Set();

            Native.MSG msg;
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == Native.WM_INPUT) RecordTurn(msg.lParam);
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }

            if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
            if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
            _rawMouse.Dispose();
        }

        public void Dispose()
        {
            if (_thread != null && _threadId != 0)
            {
                Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                _thread.Join(1000);
            }
        }

        // ------------------------------------------------------------------ nahravani

        public void StartRecording(bool recordMoves)
        {
            lock (_lock)
            {
                _events = new List<RawEvent>(4096);
                for (int i = 0; i < _skipUp.Length; i++) _skipUp[i] = false;
                _sw = Stopwatch.StartNew();
                _recordMoves = recordMoves;
                _recordedKeys.Clear();
                _rightHeld = false;
                Interlocked.Exchange(ref _actionCount, 0);
                _recording = true;
                Engine.Recording = true;
            }
            if (_rawMouse != null) _rawMouse.Enable(true);
        }

        public List<RawEvent> StopRecording()
        {
            if (_rawMouse != null) _rawMouse.Enable(false);
            lock (_lock)
            {
                _recording = false;
                Engine.Recording = false;
                var copy = _events;
                _events = new List<RawEvent>();
                return copy;
            }
        }

        private void Add(RawEvent e)
        {
            lock (_lock)
            {
                if (!_recording) return;
                e.Time = _sw.Elapsed.TotalMilliseconds;
                _events.Add(e);
                // drzena klavesa se pocita jednou
                if (e.Type == RawEvent.KeyUp) { _recordedKeys.Remove(e.Vk); return; }
                if (e.Type == RawEvent.KeyDown && !_recordedKeys.Add(e.Vk)) return;
            }
            if (e.Type != RawEvent.Move && e.Type != RawEvent.Turn && e.Type != RawEvent.Up) Interlocked.Increment(ref _actionCount);
        }

        // ------------------------------------------------------------------ zamereni pozice

        public void StartCapture() { _capture = Capture.Point; }

        public void StartRegionCapture()
        {
            _dragging = false;
            _capture = Capture.Region;
        }

        public void CancelCapture() { _capture = Capture.None; }

        // ------------------------------------------------------------------ hook callbacky

        private void Post(Action a)
        {
            _ui.BeginInvoke(a);
        }

        private void RaiseHotkey(HotkeyBinding b)
        {
            Post(() =>
            {
                // samotne pusteni Altu nebo Win by otevrelo nabidku; neskodna klavesa tomu zabrani
                if ((b.Key.Modifiers & (Mods.Alt | Mods.Win)) != 0)
                {
                    var input = new SystemInput();
                    input.Key(0xE8, 0, false, true);
                    input.Key(0xE8, 0, false, false);
                }
                var h = HotkeyPressed;
                if (h != null) h(b);
            });
        }

        private void RaiseCancelled()
        {
            Post(() => { var h = CaptureCancelled; if (h != null) h(); });
        }

        private static Mods ModOf(int vk)
        {
            switch (vk)
            {
                case 0xA0: case 0xA1: return Mods.Shift;
                case 0xA2: case 0xA3: return Mods.Ctrl;
                case 0xA4: case 0xA5: return Mods.Alt;
                case 0x5B: case 0x5C: return Mods.Win;
                default: return Mods.None;
            }
        }

        /// <summary>Co drzi uzivatel – ne to, co prave drzi prehravane makro.</summary>
        private Mods HeldByUser()
        {
            var m = Mods.None;
            // uvolneni behem Ctrl+Alt+Del nebo UAC hook nevidi, proto kontrola skutecneho stavu
            _heldModifiers.RemoveWhere(vk => Native.GetAsyncKeyState(vk) >= 0);
            foreach (int vk in _heldModifiers) m |= ModOf(vk);
            return m;
        }

        private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                int msg = wParam.ToInt32();
                bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                if ((k.flags & Native.LLKHF_INJECTED) == 0 && HandleKey(k, down)) return (IntPtr)1;
            }
            return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        /// <summary>true = klavesu uz nikomu neposilat.</summary>
        private bool HandleKey(Native.KBDLLHOOKSTRUCT k, bool down)
        {
            int vk = (int)k.vkCode;

            if (vk == VK_ESCAPE)
            {
                if (down && _capture != Capture.None)
                {
                    _capture = Capture.None;
                    _swallowEscUp = true;
                    RaiseCancelled();
                    return true;
                }
                if (_swallowEscUp)
                {
                    if (!down) _swallowEscUp = false;
                    return true;
                }
            }

            HotkeyBinding fired;
            bool swallow = Engine.OnKey(vk, down, HeldByUser(), out fired);
            if (fired != null) RaiseHotkey(fired);
            if (swallow) return true;

            if (ModOf(vk) != Mods.None)
            {
                if (down) _heldModifiers.Add(vk); else _heldModifiers.Remove(vk);
            }

            // 0x200 = falesny LCtrl, ktery Windows posila s AltGr
            if (_recording && (k.scanCode & 0x200) == 0)
            {
                Add(new RawEvent
                {
                    Type = down ? RawEvent.KeyDown : RawEvent.KeyUp,
                    Vk = vk,
                    Scan = (int)(k.scanCode & 0xFF),
                    Ext = (k.flags & Native.LLKHF_EXTENDED) != 0,
                    Caps = (Native.GetKeyState(0x14) & 1) != 0,
                    Layout = ForegroundLayout()
                });
            }
            return false;
        }

        private static IntPtr ForegroundLayout()
        {
            uint pid;
            IntPtr h = Native.GetForegroundWindow();
            IntPtr layout = h == IntPtr.Zero ? IntPtr.Zero : Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(h, out pid));
            return layout != IntPtr.Zero ? layout : Native.GetKeyboardLayout(0);
        }

        private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (_capture != Capture.None || _swallowLUp || _swallowRUp || _recording))
            {
                int msg = wParam.ToInt32();
                var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                if ((m.flags & Native.LLMHF_INJECTED) == 0)
                {
                    if (_capture != Capture.None && CaptureMouse(msg, m.pt)) return (IntPtr)1;
                    if (_swallowLUp && msg == Native.WM_LBUTTONUP) { _swallowLUp = false; return (IntPtr)1; }
                    if (_swallowRUp && msg == Native.WM_RBUTTONUP) { _swallowRUp = false; return (IntPtr)1; }
                    if (_recording) RecordMouse(msg, m);
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private bool CaptureMouse(int msg, Native.POINT pt)
        {
            if (msg == Native.WM_RBUTTONDOWN)
            {
                _capture = Capture.None;
                _swallowRUp = true;
                if (_dragging) { _dragging = false; _swallowLUp = true; }
                RaiseCancelled();
                return true;
            }
            if (_capture == Capture.Point)
            {
                if (msg != Native.WM_LBUTTONDOWN) return false;
                _capture = Capture.None;
                _swallowLUp = true;
                Post(() => { var h = PointCaptured; if (h != null) h(pt.X, pt.Y); });
                return true;
            }

            switch (msg)
            {
                case Native.WM_LBUTTONDOWN:
                    _dragging = true;
                    _dragStart = _dragLast = pt;
                    PostRegion();
                    return true;
                case Native.WM_MOUSEMOVE:
                    if (_dragging) { _dragLast = pt; PostRegion(); }
                    return false;
                case Native.WM_LBUTTONUP:
                    if (!_dragging) return false;
                    _dragging = false;
                    _capture = Capture.None;
                    _dragLast = pt;
                    Post(() => RaiseRegion(RegionCaptured));
                    return true;
            }
            return false;
        }

        /// <summary>Rychla mys posila az tisic pohybu za sekundu, do UI staci vzdy jen posledni.</summary>
        private void PostRegion()
        {
            if (Interlocked.Exchange(ref _regionPosted, 1) == 1) return;
            Post(() =>
            {
                Interlocked.Exchange(ref _regionPosted, 0);
                RaiseRegion(RegionChanged);
            });
        }

        private void RaiseRegion(Action<int, int, int, int> h)
        {
            var a = _dragStart;
            var b = _dragLast;
            if (h != null) h(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
        }

        private void RecordMouse(int msg, Native.MSLLHOOKSTRUCT m)
        {
            var e = new RawEvent();
            e.X = m.pt.X;
            e.Y = m.pt.Y;
            switch (msg)
            {
                case Native.WM_MOUSEMOVE:
                    if (!_recordMoves) return;
                    e.Type = RawEvent.Move; break;
                case Native.WM_LBUTTONDOWN: e.Type = RawEvent.Down; e.Button = 0; break;
                case Native.WM_LBUTTONUP: e.Type = RawEvent.Up; e.Button = 0; break;
                case Native.WM_RBUTTONDOWN: e.Type = RawEvent.Down; e.Button = 1; break;
                case Native.WM_RBUTTONUP: e.Type = RawEvent.Up; e.Button = 1; break;
                case Native.WM_MBUTTONDOWN: e.Type = RawEvent.Down; e.Button = 2; break;
                case Native.WM_MBUTTONUP: e.Type = RawEvent.Up; e.Button = 2; break;
                case Native.WM_XBUTTONDOWN:
                case Native.WM_XBUTTONUP:
                    e.Type = msg == Native.WM_XBUTTONDOWN ? RawEvent.Down : RawEvent.Up;
                    e.Button = ((m.mouseData >> 16) & 0xFFFF) == 1 ? 3 : 4;
                    break;
                case Native.WM_MOUSEWHEEL:
                case Native.WM_MOUSEHWHEEL:
                    e.Type = msg == Native.WM_MOUSEWHEEL ? RawEvent.Wheel : RawEvent.HWheel;
                    e.Data = (short)((m.mouseData >> 16) & 0xFFFF);
                    break;
                default:
                    return;
            }

            // Kliky do okna samotne aplikace (tlacitko Stop apod.) se nenahravaji.
            if (e.Type == RawEvent.Down)
            {
                if (IsOwnWindow(m.pt)) { _skipUp[e.Button] = true; return; }
                _skipUp[e.Button] = false;
            }
            else if (e.Type == RawEvent.Up)
            {
                if (_skipUp[e.Button]) { _skipUp[e.Button] = false; return; }
            }
            else if (e.Type == RawEvent.Wheel || e.Type == RawEvent.HWheel)
            {
                if (IsOwnWindow(m.pt)) return;
            }
            if (e.Button == 1) _rightHeld = e.Type == RawEvent.Down;
            Add(e);
        }

        /// <summary>
        /// Posun mysi pri drzenem pravem tlacitku. Jestli hra opravdu drzela kurzor na miste,
        /// nebo slo o obycejne tazeni, rozhodne az Recorder.
        /// </summary>
        private void RecordTurn(IntPtr lParam)
        {
            if (!_recording || !_rightHeld) return;
            int dx, dy;
            bool injected;
            if (RawMouse.TryRead(lParam, out dx, out dy, out injected) && !injected)
                Add(new RawEvent { Type = RawEvent.Turn, X = dx, Y = dy });
        }

        private bool IsOwnWindow(Native.POINT pt)
        {
            IntPtr h = Native.WindowFromPoint(pt);
            if (h == IntPtr.Zero) return false;
            IntPtr root = Native.GetAncestor(h, Native.GA_ROOT);
            uint pid;
            Native.GetWindowThreadProcessId(root != IntPtr.Zero ? root : h, out pid);
            return pid == _pid;
        }
    }
}
