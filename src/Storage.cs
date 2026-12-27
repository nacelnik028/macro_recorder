using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Makra
{
    public sealed class LoadResult
    {
        public readonly List<Macro> Macros = new List<Macro>();
        /// <summary>Nazvy poskozenych maker, jejichz soubory se odlozily stranou.</summary>
        public readonly List<string> Broken = new List<string>();
        /// <summary>Soubory, ktere ted nejde otevrit (napr. je drzi jiny program). Zustavaji na miste.</summary>
        public readonly List<string> Unreadable = new List<string>();
    }

    public sealed class TrashItem
    {
        public string Path;
        public Macro Macro;
        public DateTime DeletedAt;
    }

    /// <summary>Ukladani maker a nastaveni do %APPDATA%\Makra.</summary>
    public static class Storage
    {
        public const string ExportExtension = ".makro";

        public static string Root { get; private set; }
        public static string MacroDir { get { return Path.Combine(Root, "makra"); } }
        public static string TrashDir { get { return Path.Combine(Root, "kos"); } }
        public static string BrokenDir { get { return Path.Combine(Root, "poskozene"); } }
        private static string SettingsFile { get { return Path.Combine(Root, "nastaveni.json"); } }

        static Storage()
        {
            Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Makra");
        }

        /// <summary>Jina slozka s daty – pouzivaji testy.</summary>
        internal static void UseRoot(string path) { Root = path; }

        public static void EnsureDirs()
        {
            Directory.CreateDirectory(MacroDir);
        }

        // ================================================================ makra

        private static string FileFor(Macro m) { return Path.Combine(MacroDir, m.Id + ".json"); }

        public static LoadResult LoadAll()
        {
            EnsureDirs();
            RecoverTemp();
            var result = new LoadResult();
            foreach (var file in Directory.GetFiles(MacroDir, "*.json"))
            {
                try
                {
                    result.Macros.Add(ReadMacro(file));
                }
                catch (Exception ex)
                {
                    App.Log("Nelze nacist " + file + ": " + ex.Message);
                    if (ex is IOException || ex is UnauthorizedAccessException)
                        result.Unreadable.Add(Path.GetFileName(file));
                    else
                        result.Broken.Add(SetAside(file));
                }
            }
            result.Macros.Sort((a, b) => b.Created.CompareTo(a.Created));
            return result;
        }

        private static Macro ReadMacro(string file)
        {
            var m = Read<Macro>(file);
            if (m == null) throw new FormatException("Soubor neobsahuje makro.");
            m.Id = Path.GetFileNameWithoutExtension(file); // nazev souboru je zdroj pravdy pro Id
            return m;
        }

        /// <summary>
        /// Verze 1.0 puvodni soubor pred prejmenovanim docasneho mazala. Kdyz mezi tim spadla, je makro jen v .tmp.
        /// </summary>
        private static void RecoverTemp()
        {
            foreach (var tmp in Directory.GetFiles(MacroDir, "*.json.tmp"))
            {
                string target = tmp.Substring(0, tmp.Length - ".tmp".Length);
                try
                {
                    if (File.Exists(target)) { File.Delete(tmp); continue; }
                    if (Read<Macro>(tmp) != null) File.Move(tmp, target);
                }
                catch (Exception ex)
                {
                    App.Log("Nelze obnovit " + tmp + ": " + ex.Message);
                }
            }
        }

        /// <summary>Presune poskozeny soubor stranou a vrati nazev makra, pokud ho jde precist.</summary>
        private static string SetAside(string file)
        {
            string name = Path.GetFileName(file);
            try
            {
                var match = Regex.Match(File.ReadAllText(file), "\"name\"\\s*:\\s*\"([^\"\\\\]+)\"");
                if (match.Success) name = match.Groups[1].Value;
                Directory.CreateDirectory(BrokenDir);
                string target = Path.Combine(BrokenDir, Path.GetFileName(file));
                if (File.Exists(target))
                    target = Path.Combine(BrokenDir, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(file));
                File.Move(file, target);
            }
            catch (Exception ex)
            {
                App.Log("Nelze odlozit " + file + ": " + ex.Message);
            }
            return name;
        }

        public static void Save(Macro m)
        {
            EnsureDirs();
            Write(FileFor(m), m);
        }

        // ================================================================ kos

        public static void MoveToTrash(Macro m)
        {
            Directory.CreateDirectory(TrashDir);
            string target = Path.Combine(TrashDir, m.Id + ".json");
            // zapisujeme aktualni stav z pameti, soubor na disku mohl zustat starsi
            Write(target, m);
            File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
            File.Delete(FileFor(m));
        }

        /// <summary>Smazana makra od nejnovejsiho.</summary>
        public static List<TrashItem> ListTrash()
        {
            var list = new List<TrashItem>();
            if (!Directory.Exists(TrashDir)) return list;
            foreach (var file in Directory.GetFiles(TrashDir, "*.json"))
            {
                try
                {
                    list.Add(new TrashItem { Path = file, Macro = ReadMacro(file), DeletedAt = File.GetLastWriteTimeUtc(file) });
                }
                catch (Exception ex)
                {
                    App.Log("Kos: " + file + ": " + ex.Message);
                }
            }
            list.Sort((a, b) => b.DeletedAt.CompareTo(a.DeletedAt));
            return list;
        }

        public static Macro Restore(TrashItem item)
        {
            Save(item.Macro);
            File.Delete(item.Path);
            return item.Macro;
        }

        public static void EmptyTrash()
        {
            if (!Directory.Exists(TrashDir)) return;
            foreach (var file in Directory.GetFiles(TrashDir, "*.json")) File.Delete(file);
        }

        // ================================================================ export a import

        public static void Export(Macro m, string path)
        {
            var copy = m.CloneAs(m.Name); // bez vlastni klavesy, ta patri k tomuto pocitaci
            Write(path, copy);
        }

        /// <summary>Nacte makro ze souboru jako nove. Neulozi ho.</summary>
        public static Macro Import(string path)
        {
            Macro m;
            try
            {
                m = Read<Macro>(path);
            }
            catch (IOException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                throw new InvalidDataException("Soubor není makro z této aplikace, nebo je poškozený.", ex);
            }
            if (m == null || m.Actions.Count == 0)
                throw new InvalidDataException("V souboru není žádné makro s kroky.");
            return m.CloneAs(m.Name);
        }

        public static string ExportFileName(string macroName)
        {
            var sb = new StringBuilder(macroName ?? "");
            foreach (char c in Path.GetInvalidFileNameChars()) sb.Replace(c, '_');
            string name = sb.ToString().Trim(' ', '.');
            if (name.Length > 100) name = name.Substring(0, 100).TrimEnd(' ', '.');
            if (name.Length == 0) name = "Makro";
            if (Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)", RegexOptions.IgnoreCase)) name = "_" + name;
            return name + ExportExtension;
        }

        // ================================================================ nastaveni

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

        // ================================================================ soubory

        private static T Read<T>(string path) where T : class
        {
            using (var fs = File.OpenRead(path)) return Deserialize<T>(fs);
        }

        internal static T Deserialize<T>(Stream s) where T : class
        {
            return new DataContractJsonSerializer(typeof(T)).ReadObject(s) as T;
        }

        internal static void Serialize<T>(Stream s, T obj)
        {
            new DataContractJsonSerializer(typeof(T)).WriteObject(s, obj);
        }

        /// <summary>Zapise vedle a pak soubor najednou vymeni – pri padu nebo chybe zustane puvodni obsah.</summary>
        private static void Write<T>(string path, T obj)
        {
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Serialize(fs, obj);
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
