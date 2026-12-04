using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Makra
{
    /// <summary>
    /// Maly plovouci stitek nahore na obrazovce ("Nahravam… F9 = stop").
    /// Nejde na nej kliknout a nekrade fokus.
    /// </summary>
    public class Overlay : Window
    {
        private readonly TextBlock _text;
        private readonly TextBlock _hint;
        private readonly Ellipse _dot;
        private readonly Border _border;

        public Overlay()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;

            _dot = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            _text = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            _hint = new TextBlock
            {
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(_dot);
            panel.Children.Add(_text);
            panel.Children.Add(_hint);

            _border = new Border
            {
                CornerRadius = new CornerRadius(20),
                Padding = new Thickness(18, 9, 18, 10),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x1E)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(12),
                Child = panel,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.35 }
            };
            Content = _border;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
                Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
                    ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            };
            SizeChanged += (s, e) => Reposition();
        }

        public void ShowState(string text, string hint, Color dotColor, bool pulse)
        {
            _text.Text = text;
            _hint.Text = hint;
            _dot.Fill = new SolidColorBrush(dotColor);
            _dot.BeginAnimation(OpacityProperty, null);
            if (pulse)
            {
                var anim = new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(700))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                };
                _dot.BeginAnimation(OpacityProperty, anim);
            }
            else _dot.Opacity = 1;

            if (!IsVisible) Show();
            Reposition();
        }

        public void SetText(string text)
        {
            _text.Text = text;
        }

        private void Reposition()
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2;
            Top = wa.Top + 8;
        }
    }
}
