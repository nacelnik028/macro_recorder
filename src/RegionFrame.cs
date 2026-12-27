using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Makra
{
    /// <summary>Ramecek kolem oblasti, kterou uzivatel prave vybira tazenim. Kliky jim prochazeji.</summary>
    public class RegionFrame : Window
    {
        public RegionFrame(Color color)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Height = 1;
            Content = new Border
            {
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(color),
                Background = new SolidColorBrush(Color.FromArgb(0x30, color.R, color.G, color.B))
            };
            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeClickThrough(hwnd);
                // ramecek nesmi byt na snimku vybrane oblasti
                Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);
            };
        }

        /// <summary>Poloha ve skutecnych pixelech obrazovky.</summary>
        public void ShowAt(int x, int y, int w, int h)
        {
            if (!IsVisible) Show();
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_NOACTIVATE);
        }
    }
}
