using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Makra
{
    /// <summary>Ukladani maker a nastaveni do %APPDATA%\Makra.</summary>
    public static class Storage
    {
        public static readonly string Root =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Makra");

        public static readonly string MacroDir = Path.Combine(Root, "makra");
        private static readonly string SettingsFile = Path.Combine(Root, "nastaveni.json");

        public static void EnsureDirs()
        {
            Directory.CreateDirectory(MacroDir);
        }

        public static List<Macro> LoadAll()
        {
            EnsureDirs();
            var list = new List<Macro>();
            foreach (var file in Directory.GetFiles(MacroDir, "*.json"))
            {
                try
                {
                    var m = Read<Macro>(file);
                    if (m != null)
                    {
                        // nazev souboru je zdroj pravdy pro Id
                        m.Id = Path.GetFileNameWithoutExtension(file);
                        list.Add(m);
                    }
                }
                catch (Exception ex)
                {
                    App.Log("Nelze nacist " + file + ": " + ex.Message);
                }
            }
            list.Sort((a, b) => b.Created.CompareTo(a.Created));
            return list;
        }

        public static void Save(Macro m)
        {
            EnsureDirs();
            Write(Path.Combine(MacroDir, m.Id + ".json"), m);
        }

        public static void Delete(Macro m)
        {
            string path = Path.Combine(MacroDir, m.Id + ".json");
            if (File.Exists(path)) File.Delete(path);
        }

        public static AppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    var s = Read<AppSettings>(SettingsFile);
                    if (s != null) return s;
                }
            }
            catch (Exception ex)
            {
                App.Log("Nelze nacist nastaveni: " + ex.Message);
            }
            return new AppSettings();
        }

        public static void SaveSettings(AppSettings s)
        {
            try
            {
                EnsureDirs();
                Write(SettingsFile, s);
            }
            catch (Exception ex)
            {
                App.Log("Nelze ulozit nastaveni: " + ex.Message);
            }
        }

        private static T Read<T>(string path) where T : class
        {
            using (var fs = File.OpenRead(path))
            {
                var ser = new DataContractJsonSerializer(typeof(T));
                return ser.ReadObject(fs) as T;
            }
        }

        private static void Write<T>(string path, T obj)
        {
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            {
                var ser = new DataContractJsonSerializer(typeof(T));
                ser.WriteObject(fs, obj);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
