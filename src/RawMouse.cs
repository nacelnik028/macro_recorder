using System;
using System.Runtime.InteropServices;

namespace Makra
{
    /// <summary>
    /// Skutecny pohyb mysi primo ze zarizeni (Raw Input). Na rozdil od hooku ho ukaze i ve chvili,
    /// kdy hra pri otaceni kamery drzi kurzor na jednom miste.
    /// Vytvorit se musi na vlakne, ktere vybira zpravy; WM_INPUT pak chodi do jeho fronty.
    /// </summary>
    internal sealed class RawMouse : IDisposable
    {
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTHEADER));
        private IntPtr _hwnd;

        public RawMouse()
        {
            _hwnd = Native.CreateWindowEx(0, "STATIC", "Makra raw input", 0, 0, 0, 0, 0,
                Native.HWND_MESSAGE, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (_hwnd == IntPtr.Zero) App.Log("Okno pro raw input nejde vytvorit: " + Marshal.GetLastWin32Error());
        }

        /// <summary>Zapina se jen na dobu nahravani, mys muze posilat i tisice zprav za sekundu.</summary>
        public bool Enable(bool on)
        {
            if (_hwnd == IntPtr.Zero) return false;
            var d = new Native.RAWINPUTDEVICE
            {
                usUsagePage = 1, // obecne ovladani
                usUsage = 2,     // mys
                dwFlags = on ? Native.RIDEV_INPUTSINK : Native.RIDEV_REMOVE,
                hwndTarget = on ? _hwnd : IntPtr.Zero
            };
            bool ok = Native.RegisterRawInputDevices(new[] { d }, 1, (uint)Marshal.SizeOf(d));
            if (!ok) App.Log("RegisterRawInputDevices selhal: " + Marshal.GetLastWin32Error());
            return ok;
        }

        /// <summary>Precte posun ze zpravy WM_INPUT. false = nejde o posun mysi (klik, tablet, vzdalena plocha).</summary>
        public static bool TryRead(IntPtr lParam, out int dx, out int dy, out bool injected)
        {
            dx = dy = 0;
            injected = false;
            Native.RAWINPUT r;
            uint size = (uint)Marshal.SizeOf(typeof(Native.RAWINPUT));
            uint got = Native.GetRawInputData(lParam, Native.RID_INPUT, out r, ref size, HeaderSize);
            if (got == uint.MaxValue || got == 0 || r.header.dwType != Native.RIM_TYPEMOUSE) return false;
            if ((r.mouse.usFlags & Native.MOUSE_MOVE_ABSOLUTE) != 0) return false;
            dx = r.mouse.lLastX;
            dy = r.mouse.lLastY;
            injected = r.header.hDevice == IntPtr.Zero;
            return dx != 0 || dy != 0;
        }

        public void Dispose()
        {
            if (_hwnd == IntPtr.Zero) return;
            Native.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
