using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Makra
{
    public sealed class AppWindow
    {
        /// <summary>Nazev procesu bez .exe.</summary>
        public string App;
        public string Title;
    }

    /// <summary>Otevrena okna jinych programu.</summary>
    public static class OpenWindows
    {
        /// <summary>Program, kteremu okno patri. "" = nejde zjistit.</summary>
        public static string AppOf(IntPtr hwnd)
        {
            uint pid;
            if (hwnd == IntPtr.Zero || Native.GetWindowThreadProcessId(hwnd, out pid) == 0) return "";
            return NameOf(pid);
        }

        private static string NameOf(uint pid)
        {
            try
            {
                using (var p = Process.GetProcessById((int)pid)) return p.ProcessName;
            }
            catch (ArgumentException) { return ""; }          // mezitim skoncil
            catch (InvalidOperationException) { return ""; }
        }

        /// <summary>Od okna nejvic vepredu, kazdy program jednou.</summary>
        /// <param name="exceptPid">Proces, ktery se vynecha (sama Makra).</param>
        public static List<AppWindow> List(int exceptPid)
        {
            var list = new List<AppWindow>();
            Native.EnumWindows((hwnd, _) =>
            {
                uint pid;
                if (!Native.IsWindowVisible(hwnd) || Native.IsCloaked(hwnd)) return true;
                if (Native.GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == exceptPid) return true;
                var title = new StringBuilder(256);
                if (Native.GetWindowText(hwnd, title, title.Capacity) == 0) return true;
                string app = NameOf(pid);
                if (app.Length > 0 && !list.Any(w => string.Equals(w.App, app, StringComparison.OrdinalIgnoreCase)))
                    list.Add(new AppWindow { App = app, Title = title.ToString() });
                return true;
            }, IntPtr.Zero);
            list.RemoveAll(w => w.Title == "Program Manager");
            return list;
        }
    }
}
