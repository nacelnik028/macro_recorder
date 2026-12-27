using System;
using System.Runtime.InteropServices;

namespace Makra
{
    /// <summary>Kam prehravac posila vstupy. Testy misto mysi a klavesnice pouzivaji zapisnik.</summary>
    public interface IInputSink
    {
        void MoveSmooth(int x, int y);
        void MoveExact(int x, int y);
        /// <summary>Posune mys o dany kus, i kdyz hra drzi kurzor na miste.</summary>
        void MoveBy(int dx, int dy);
        void Button(int b, bool down);
        void Wheel(int delta, bool horizontal);
        void Key(int vk, int scan, bool ext, bool down);
        void Char(char c);
        /// <summary>Drzi uzivatel Ctrl, Shift, Alt nebo Win?</summary>
        bool ModifiersHeld { get; }
        void ReleaseModifiers();
    }

    /// <summary>Skutecna mys a klavesnice pres SendInput.</summary>
    public sealed class SystemInput : IInputSink
    {
        private static readonly int InputSize = Marshal.SizeOf(typeof(Native.INPUT));
        private static readonly int[] ModifierVks = { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C };

        private static void Send(params Native.INPUT[] inputs)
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
        public void MoveSmooth(int x, int y)
        {
            int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
            int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int vw = Math.Max(2, Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN));
            int vh = Math.Max(2, Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));
            int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            int ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            Send(MouseInput(nx, ny, 0,
                Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK));
        }

        /// <summary>Presne umisteni pred klikem (na pixel).</summary>
        public void MoveExact(int x, int y)
        {
            Native.POINT p;
            if (Native.GetCursorPos(out p) && p.X == x && p.Y == y) return;
            MoveSmooth(x, y);
            Native.SetCursorPos(x, y);
        }

        public void MoveBy(int dx, int dy)
        {
            Send(MouseInput(dx, dy, 0, Native.MOUSEEVENTF_MOVE));
        }

        public void Button(int b, bool down)
        {
            uint flags, data = 0;
            switch (b)
            {
                case 1: flags = down ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_RIGHTUP; break;
                case 2: flags = down ? Native.MOUSEEVENTF_MIDDLEDOWN : Native.MOUSEEVENTF_MIDDLEUP; break;
                case 3: flags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP; data = 1; break;
                case 4: flags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP; data = 2; break;
                default: flags = down ? Native.MOUSEEVENTF_LEFTDOWN : Native.MOUSEEVENTF_LEFTUP; break;
            }
            Send(MouseInput(0, 0, data, flags));
        }

        public void Wheel(int delta, bool horizontal)
        {
            Send(MouseInput(0, 0, unchecked((uint)delta),
                horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL));
        }

        public void Key(int vk, int scan, bool ext, bool down)
        {
            if (scan == 0) scan = KeyNames.ScanFor(vk);
            uint flags = (ext ? Native.KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : Native.KEYEVENTF_KEYUP);
            Send(KeyInput((ushort)vk, (ushort)scan, flags));
        }

        public void Char(char ch)
        {
            Send(KeyInput(0, ch, Native.KEYEVENTF_UNICODE),
                 KeyInput(0, ch, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP));
        }

        public bool ModifiersHeld
        {
            get
            {
                foreach (int vk in ModifierVks) if (Native.GetAsyncKeyState(vk) < 0) return true;
                return false;
            }
        }

        public void ReleaseModifiers()
        {
            foreach (int vk in ModifierVks)
                if (Native.GetAsyncKeyState(vk) < 0) Key(vk, 0, KeyNames.IsExtended(vk), false);
        }
    }
}
