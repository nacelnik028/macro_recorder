using System;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Makra
{
    /// <summary>
    /// Fotky obrazovky z okamziku, kdy se makro samo zastavilo, aby slo zjistit, co na ni bylo.
    /// Zustava jen par poslednich, jedna muze mit i 10 MB.
    /// </summary>
    public static class StopPhoto
    {
        private const int Keep = 5;

        public static string Dir { get { return Path.Combine(Storage.Root, "zastaveni"); } }

        /// <summary>Vrati cestu k fotce, null = nepovedla se. Vyjimku nevyhodi nikdy, konec prehravani na fotce nesmi zaviset.</summary>
        public static string Save(int step)
        {
            try
            {
                using (var photo = ScreenColor.Photo())
                {
                    if (photo == null)
                    {
                        App.Log("Fotka pri zastaveni: obrazovka nejde precist.");
                        return null;
                    }
                    Directory.CreateDirectory(Dir);
                    string path = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + " krok " + (step + 1) + ".png");
                    photo.Save(path, ImageFormat.Png);
                    // nazev zacina datem, takze poradi podle nazvu je poradi v case
                    foreach (var old in Directory.GetFiles(Dir, "????-??-?? ??-??-?? krok *.png").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Keep))
                        File.Delete(old);
                    return path;
                }
            }
            catch (Exception ex)
            {
                App.Log("Fotka pri zastaveni: " + ex.Message);
                return null;
            }
        }
    }
}
