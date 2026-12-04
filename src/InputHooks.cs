using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Makra
{
    public enum Hotkey { Record, Play, Stop }

    public class RawEvent
    {
        public const int Move = 0, Down = 1, Up = 2, Wheel = 3, HWheel = 4, KeyDown = 5, KeyUp = 6;
        public int Type;
        public int X, Y;
        public int Button;
        public int Data;
        public int Vk, Scan;
        public bool Ext;
        public double Time;
    }

    /// <summary>
    /// Globalni nizkourovnove hooky mysi a klavesnice. Bezi na vlastnim vlakne s message loopem,
    /// aby je nezdrzovalo UI. Obsluhuje zkratky F9 / F10 / Esc, nahravani a "zamereni" pozice.
    /// </summary>
    public sealed class InputHooks : IDisposable
    {
        private const int VK_ESCAPE = 0x1B, VK_F9 = 0x78, VK_F10 = 0x79;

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
        private int _actionCount;
        private readonly bool[] _skipUp = new bool[5];

        private volatile bool _recording;
        private volatile bool _recordMoves = true;
        private volatile bool _capturing;
        private bool _swallowLUp, _swallowRUp;
        private bool _f9Down, _f10Down, _escDown;

        /// <summary>Pri prehravani Esc zastavuje.</summary>
        public volatile bool Playing;

        /// <summary>Kdyz je false (napr. otevreny dialog), F9/F10 se propousti dal.</summary>
        public volatile bool HotkeysEnabled = true;

        public event Action<Hotkey> HotkeyPressed;
        public event Action<int, int> PointCaptured;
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
            _ready.Set();

            Native.MSG msg;
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }

            if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
            if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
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
                Interlocked.Exchange(ref _actionCount, 0);
                _recording = true;
            }
        }

        public List<RawEvent> StopRecording()
        {
            lock (_lock)
            {
                _recording = false;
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
            }
            if (e.Type != RawEvent.Move && e.Type != RawEvent.Up && e.Type != RawEvent.KeyUp)
                Interlocked.Increment(ref _actionCount);
        }

        // ------------------------------------------------------------------ zamereni pozice

        public void StartCapture() { _capturing = true; }

        public void CancelCapture() { _capturing = false; }

        // ------------------------------------------------------------------ hook callbacky

        private void Post(Action a)
        {
            _ui.BeginInvoke(a);
        }

        private void RaiseHotkey(Hotkey k)
        {
            Post(() => { var h = HotkeyPressed; if (h != null) h(k); });
        }

        private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                int msg = wParam.ToInt32();
                bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;
                int vk = (int)k.vkCode;

                if (!injected)
                {
                    // Esc ruší zaměřování
                    if (_capturing && vk == VK_ESCAPE)
                    {
                        if (down)
                        {
                            _capturing = false;
                            Post(() => { var h = CaptureCancelled; if (h != null) h(); });
                        }
                        _escDown = down;
                        return (IntPtr)1;
                    }

                    if (vk == VK_F9 && (HotkeysEnabled || _f9Down))
                    {
                        if (down && !_f9Down && HotkeysEnabled) RaiseHotkey(Hotkey.Record);
                        _f9Down = down;
                        return (IntPtr)1;
                    }
                    if (vk == VK_F10 && (HotkeysEnabled || _f10Down))
                    {
                        if (down && !_f10Down && HotkeysEnabled) RaiseHotkey(Hotkey.Play);
                        _f10Down = down;
                        return (IntPtr)1;
                    }
                    if (vk == VK_ESCAPE && (Playing || _escDown))
                    {
                        if (down && !_escDown && Playing) RaiseHotkey(Hotkey.Stop);
                        _escDown = down;
                        return (IntPtr)1;
                    }

                    // 0x200 = falesny LCtrl, ktery Windows posila s AltGr
                    if (_recording && (k.scanCode & 0x200) == 0)
                    {
                        var e = new RawEvent();
                        e.Type = down ? RawEvent.KeyDown : RawEvent.KeyUp;
                        e.Vk = vk;
                        e.Scan = (int)(k.scanCode & 0xFF);
                        e.Ext = (k.flags & Native.LLKHF_EXTENDED) != 0;
                        Add(e);
                    }
                }
            }
            return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (_capturing || _swallowLUp || _swallowRUp || _recording)
                {
                    var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    bool injected = (m.flags & Native.LLMHF_INJECTED) != 0;
                    if (!injected)
                    {
                        if (_capturing)
                        {
                            if (msg == Native.WM_LBUTTONDOWN)
                            {
                                _capturing = false;
                                _swallowLUp = true;
                                int x = m.pt.X, y = m.pt.Y;
                                Post(() => { var h = PointCaptured; if (h != null) h(x, y); });
                                return (IntPtr)1;
                            }
                            if (msg == Native.WM_RBUTTONDOWN)
                            {
                                _capturing = false;
                                _swallowRUp = true;
                                Post(() => { var h = CaptureCancelled; if (h != null) h(); });
                                return (IntPtr)1;
                            }
                        }
                        if (_swallowLUp && msg == Native.WM_LBUTTONUP) { _swallowLUp = false; return (IntPtr)1; }
                        if (_swallowRUp && msg == Native.WM_RBUTTONUP) { _swallowRUp = false; return (IntPtr)1; }

                        if (_recording) RecordMouse(msg, m);
                    }
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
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
            Add(e);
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
