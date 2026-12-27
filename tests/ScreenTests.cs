using System;
using System.Drawing;

namespace Makra.Testy
{
    /// <summary>Cteni ze skutecne obrazovky. Okno s cislem si test nakresli sam v rohu a hned ho zavre.</summary>
    public static class ScreenTests
    {
        [Test]
        public static void Precte_cislo_a_obrazek_z_obrazovky()
        {
            using (var now = new ScreenColor())
                Check.True(now.FrontApp() != "LockApp", "počítač je zamčený, test potřebuje vidět obrazovku – odemkni ho a spusť testy znovu");
            using (var bmp = NumberReaderTests.Draw("$2,477", "Arial", 40, Color.White, Color.FromArgb(40, 40, 70)))
            using (var f = new System.Windows.Forms.Form())
            {
                f.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
                f.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                f.ShowInTaskbar = false;
                f.TopMost = true;
                f.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
                f.BackgroundImage = bmp;
                f.BackgroundImageLayout = System.Windows.Forms.ImageLayout.None;
                f.Bounds = new Rectangle(40, 40, bmp.Width, bmp.Height);
                f.Show();
                f.Refresh();
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(150);
                var at = f.PointToScreen(Point.Empty);
                using (var screen = new ScreenColor())
                {
                    Check.Equal((int?)2477, screen.ReadNumber(at.X, at.Y, bmp.Width, bmp.Height), "číslo");
                    var p = ImagePattern.FromPixels(NumberReaderTests.Pixels(bmp), bmp.Width, bmp.Height);
                    double? same = screen.Similarity(at.X, at.Y, bmp.Width, bmp.Height, p);
                    Check.True(same > 99, "shoda " + same);
                    Check.True(screen.Similarity(at.X + 30, at.Y, bmp.Width, bmp.Height, p) < 60, "posunuté místo");
                }
            }
        }

        [Test]
        public static void Oblast_mimo_monitor_nejde_precist()
        {
            using (var screen = new ScreenColor())
            {
                var p = ImagePattern.FromPixels(new[] { 0, 0xFFFFFF }, 2, 1);
                Check.True(screen.ReadNumber(-90000, 0, 50, 20) == null, "číslo");
                Check.True(screen.Similarity(-90000, 0, 50, 20, p) == null, "obrázek");
                Check.True(screen.ReadNumber(-20, 0, 50, 20) == null || System.Windows.Forms.SystemInformation.VirtualScreen.Left < 0, "zčásti mimo obrazovku");
            }
        }

        [Test]
        public static void Pozna_program_podle_okna()
        {
            using (var f = new System.Windows.Forms.Form { Text = "Okno z testu", ShowInTaskbar = false, Opacity = 0 })
            {
                f.Show();
                Check.Equal("MakraTesty", OpenWindows.AppOf(f.Handle), "program");
                Check.True(OpenWindows.List(0).Exists(w => w.App == "MakraTesty"), "v seznamu oken je");
                int me = System.Diagnostics.Process.GetCurrentProcess().Id;
                Check.True(!OpenWindows.List(me).Exists(w => w.Title == "Okno z testu"), "vlastní okna jdou vynechat");
            }
            Check.Equal("", OpenWindows.AppOf(IntPtr.Zero), "žádné okno");
        }
    }
}
