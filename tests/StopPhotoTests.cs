using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace Makra.Testy
{
    /// <summary>Fotka skutecne obrazovky. Uklada se jen do slozky testu, ktera se na konci smaze.</summary>
    public static class StopPhotoTests
    {
        [Test]
        public static void Fotka_ukazuje_celou_obrazovku()
        {
            using (var now = new ScreenColor())
                Check.True(now.FrontApp() != "LockApp", "počítač je zamčený, test potřebuje vidět obrazovku – odemkni ho a spusť testy znovu");
            using (var f = new System.Windows.Forms.Form())
            {
                f.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
                f.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                f.ShowInTaskbar = false;
                f.TopMost = true;
                f.BackColor = Color.FromArgb(200, 30, 120);
                f.Bounds = new Rectangle(40, 40, 60, 40);
                f.Show();
                f.Refresh();
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(150);
                var at = f.PointToScreen(new Point(20, 20));

                string path = StopPhoto.Save(3733);

                Check.True(path != null && File.Exists(path), "fotka se uložila");
                Check.True(path.EndsWith("krok 3734.png"), "v názvu je číslo kroku, jak ho vidí uživatel: " + path);
                var all = System.Windows.Forms.SystemInformation.VirtualScreen;
                using (var photo = new Bitmap(path))
                {
                    Check.Equal(all.Size, photo.Size, "velikost");
                    Check.Equal(Color.FromArgb(200, 30, 120).ToArgb(), photo.GetPixel(at.X - all.X, at.Y - all.Y).ToArgb(), "barva okna z testu");
                }
            }
        }

        [Test]
        public static void Zustane_jen_pet_poslednich_fotek()
        {
            Directory.CreateDirectory(StopPhoto.Dir);
            for (int i = 1; i <= 7; i++) File.WriteAllText(Path.Combine(StopPhoto.Dir, "2020-01-0" + i + " 10-00-00 krok 9.png"), "");
            string own = Path.Combine(StopPhoto.Dir, "moje poznámky.png");
            File.WriteAllText(own, "");

            string path = StopPhoto.Save(0);

            var left = Directory.GetFiles(StopPhoto.Dir, "*krok*.png").Select(Path.GetFileName).OrderBy(n => n).ToList();
            Check.Equal("2020-01-04,2020-01-05,2020-01-06,2020-01-07", string.Join(",", left.Take(4).Select(n => n.Substring(0, 10))), "ze starších zůstaly nejnovější");
            Check.Equal(5, left.Count, "počet");
            Check.Equal(Path.GetFileName(path), left.Last(), "nová fotka");
            Check.True(File.Exists(own), "cizí soubor se nemaže");
        }

        [Test]
        public static void Kdyz_fotka_nejde_ulozit_nic_nespadne()
        {
            Storage.EnsureDirs();
            File.WriteAllText(StopPhoto.Dir, "soubor místo složky");
            Check.True(StopPhoto.Save(0) == null, "bez fotky");
            Check.True(File.ReadAllText(Path.Combine(Storage.Root, "makra.log")).Contains("Fotka"), "důvod je v makra.log");
        }
    }
}
