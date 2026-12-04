using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Makra
{
    /// <summary>Svetly / tmavy vzhled podle nastaveni Windows + barva zvyrazneni.</summary>
    public static class Theme
    {
        public static bool IsDark { get; private set; }
        public static Color Background { get; private set; }

        public static event Action Changed;

        public static void Apply()
        {
            IsDark = ReadDark();
            // pevna modra (jako ikona) – at se "Prehrat" nikdy nesplete s cervenym "Nahrat"
            Color accent = C("#4361EE");
            var r = Application.Current.Resources;

            if (IsDark)
            {
                Background = C("#202020");
                Set(r, "WindowBg", Background);
                Set(r, "SidebarBg", C("#1A1A1A"));
                Set(r, "CardBg", C("#2B2B2B"));
                Set(r, "CardBgHover", C("#323232"));
                Set(r, "CardBgPressed", C("#272727"));
                Set(r, "InputBg", C("#1F1F1F"));
                Set(r, "Stroke", C("#3A3A3A"));
                Set(r, "StrokeStrong", C("#4A4A4A"));
                Set(r, "Text", C("#FFFFFF"));
                Set(r, "SubText", C("#A8A8A8"));
                Set(r, "Faint", C("#6E6E6E"));
                Set(r, "Hover", Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
                Set(r, "Selected", Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                Set(r, "MenuBg", C("#2C2C2C"));
                accent = Lighten(accent, 0.35);
            }
            else
            {
                Background = C("#F3F3F3");
                Set(r, "WindowBg", Background);
                Set(r, "SidebarBg", C("#EAEAEA"));
                Set(r, "CardBg", C("#FFFFFF"));
                Set(r, "CardBgHover", C("#F9F9F9"));
                Set(r, "CardBgPressed", C("#F0F0F0"));
                Set(r, "InputBg", C("#FFFFFF"));
                Set(r, "Stroke", C("#E0E0E0"));
                Set(r, "StrokeStrong", C("#C8C8C8"));
                Set(r, "Text", C("#1B1B1B"));
                Set(r, "SubText", C("#5F5F5F"));
                Set(r, "Faint", C("#9A9A9A"));
                Set(r, "Hover", Color.FromArgb(0x0C, 0x00, 0x00, 0x00));
                Set(r, "Selected", Color.FromArgb(0x16, 0x00, 0x00, 0x00));
                Set(r, "MenuBg", C("#FBFBFB"));
            }

            Set(r, "Accent", accent);
            Set(r, "AccentHover", IsDark ? Lighten(accent, 0.12) : Darken(accent, 0.1));
            Set(r, "AccentSoft", Color.FromArgb(IsDark ? (byte)0x38 : (byte)0x22, accent.R, accent.G, accent.B));
            Set(r, "OnAccent", IsDark ? C("#101010") : C("#FFFFFF"));
            Set(r, "Record", C("#E5484D"));
            Set(r, "RecordHover", C("#D63A40"));
            Set(r, "RecordSoft", Color.FromArgb(0x26, 0xE5, 0x48, 0x4D));

            var h = Changed;
            if (h != null) h();
        }

        /// <summary>Tmavy titulek okna a barva titulku jako pozadi (Windows 11).</summary>
        public static void StyleWindow(Window w)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return;
                int dark = IsDark ? 1 : 0;
                Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);          // DWMWA_USE_IMMERSIVE_DARK_MODE
                int caption = Background.R | (Background.G << 8) | (Background.B << 16);
                Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4);       // DWMWA_CAPTION_COLOR
            }
            catch (Exception)
            {
                // starsi Windows – nevadi
            }
        }

        private static bool ReadDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v is int) return (int)v == 0;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        private static void Set(ResourceDictionary r, string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            r[key] = b;
            r[key + "Color"] = c;
        }

        private static Color C(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static Color Lighten(Color c, double f)
        {
            return Color.FromRgb((byte)(c.R + (255 - c.R) * f), (byte)(c.G + (255 - c.G) * f), (byte)(c.B + (255 - c.B) * f));
        }

        private static Color Darken(Color c, double f)
        {
            return Color.FromRgb((byte)(c.R * (1 - f)), (byte)(c.G * (1 - f)), (byte)(c.B * (1 - f)));
        }
    }
}
