using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Makra
{
    /// <summary>Co prehravac potrebuje vedet o obrazovce. null = ted nejde precist.</summary>
    public interface IScreen
    {
        /// <summary>Je v dane oblasti barva?</summary>
        bool? Contains(int x, int y, int w, int h, int color, int tolerance);

        /// <summary>Prvni cele cislo v oblasti, null i kdyz tam zadne citelne neni.</summary>
        int? ReadNumber(int x, int y, int w, int h);

        /// <summary>Shoda oblasti s predlohou v procentech.</summary>
        double? Similarity(int x, int y, int w, int h, ImagePattern pattern);

        /// <summary>Nazev programu, jehoz okno je vepredu.</summary>
        string FrontApp();
    }

    /// <summary>Obrazovka, na ktere jde hledat posunuta predloha (krok Srovnat polohu).</summary>
    public interface IImageFinder
    {
        /// <summary>Najde predlohu nejvys range bodu od oblasti. null = obrazovka nejde precist.</summary>
        ImageShift Locate(int x, int y, int w, int h, int range, ImagePattern pattern);
    }

    /// <summary>Cteni obrazovky ve skutecnych pixelech.</summary>
    public sealed class ScreenColor : IScreen, IImageFinder, IDisposable
    {
        private Bitmap _bmp;
        private int[] _px = new int[0];
        private IntPtr _front;
        private string _frontApp = "";

        public bool? Contains(int x, int y, int w, int h, int color, int tolerance)
        {
            var r = Rectangle.Intersect(new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h)), VirtualScreen());
            if (!Grab(r)) return null;
            for (int i = 0; i < _px.Length; i++)
                if (Matches(_px[i], color, tolerance)) return true;
            return false;
        }

        public int? ReadNumber(int x, int y, int w, int h)
        {
            return GrabWhole(x, y, w, h) ? NumberReader.Read(_px, w, h) : null;
        }

        public double? Similarity(int x, int y, int w, int h, ImagePattern pattern)
        {
            if (!GrabWhole(x, y, w, h)) return null;
            return pattern.Similarity(_px, w, h);
        }

        public ImageShift Locate(int x, int y, int w, int h, int range, ImagePattern pattern)
        {
            var area = new Rectangle(x, y, w, h);
            var all = VirtualScreen();
            if (w <= 0 || h <= 0 || !all.Contains(area)) return null;
            var r = Rectangle.Intersect(Rectangle.Inflate(area, range, range), all);
            return Grab(r) ? pattern.Find(_px, r.Width, r.Height, w, h, x - r.X, y - r.Y) : null;
        }

        public string FrontApp()
        {
            IntPtr front = Native.GetForegroundWindow();
            if (front != _front || _frontApp.Length == 0)
            {
                _frontApp = OpenWindows.AppOf(front);
                _front = front;
            }
            return _frontApp;
        }

        /// <summary>Body oblasti 0xRRGGBB po radcich, null = nejde precist.</summary>
        public static int[] Capture(int x, int y, int w, int h)
        {
            using (var s = new ScreenColor()) return s.GrabWhole(x, y, w, h) ? s._px : null;
        }

        /// <summary>Vsechny monitory najednou, null = nejde precist.</summary>
        public static Bitmap Photo()
        {
            using (var s = new ScreenColor())
            {
                if (!s.Grab(VirtualScreen())) return null;
                var photo = s._bmp;
                s._bmp = null; // uz patri volajicimu
                return photo;
            }
        }

        /// <summary>Cislo a obrazek davaji smysl, jen kdyz je videt cela oblast.</summary>
        private bool GrabWhole(int x, int y, int w, int h)
        {
            var r = new Rectangle(x, y, w, h);
            return w > 0 && h > 0 && VirtualScreen().Contains(r) && Grab(r);
        }

        private bool Grab(Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0 || !OnMonitor(r)) return false;
            try
            {
                if (_bmp == null || _bmp.Width != r.Width || _bmp.Height != r.Height)
                {
                    if (_bmp != null) _bmp.Dispose();
                    _bmp = null;
                    _bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
                    _px = new int[r.Width * r.Height];
                }
                using (var g = Graphics.FromImage(_bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                var data = _bmp.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try { Marshal.Copy(data.Scan0, _px, 0, _px.Length); }
                finally { _bmp.UnlockBits(data); }
                return true;
            }
            catch (Exception ex)
            {
                // zamceny pocitac, vyzva spravce apod.
                if (ex is Win32Exception || ex is ExternalException || ex is ArgumentException) return false;
                throw;
            }
        }

        public void Dispose()
        {
            if (_bmp != null) _bmp.Dispose();
            _bmp = null;
        }

        /// <summary>Kazda slozka (R, G, B) se smi lisit nejvyse o toleranci.</summary>
        public static bool Matches(int a, int b, int tolerance)
        {
            return Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= tolerance &&
                   Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= tolerance &&
                   Math.Abs((a & 0xFF) - (b & 0xFF)) <= tolerance;
        }

        /// <summary>Barva jednoho bodu, null = nejde precist.</summary>
        public static int? PixelAt(int x, int y)
        {
            var r = new Rectangle(x, y, 1, 1);
            if (!OnMonitor(r)) return null;
            try
            {
                using (var b = new Bitmap(1, 1, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    return b.GetPixel(0, 0).ToArgb() & 0xFFFFFF;
                }
            }
            catch (Exception ex)
            {
                if (ex is Win32Exception || ex is ExternalException) return null;
                throw;
            }
        }

        /// <summary>#RRGGBB, RRGGBB nebo #RGB.</summary>
        public static bool TryParse(string text, out int color)
        {
            color = 0;
            string s = (text ?? "").Trim().TrimStart('#');
            if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
            return s.Length == 6 && int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
        }

        private static Rectangle VirtualScreen()
        {
            return new Rectangle(
                Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN),
                Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));
        }

        private static bool OnMonitor(Rectangle r)
        {
            var n = new Native.RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
            return Native.MonitorFromRect(ref n, 0) != IntPtr.Zero;
        }
    }
}
