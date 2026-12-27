using System;
using System.IO;
using System.Text;

namespace Makra
{
    /// <summary>
    /// Zaznam posledniho prehravani, aby slo zjistit, na cem makro uvizlo.
    /// Kdyz naroste, starsi pulka se odlozi do druheho souboru, takze konec je v nem vzdycky.
    /// </summary>
    public sealed class PlayLog : IDisposable
    {
        private const long MaxBytes = 1000000;

        private readonly object _lock = new object();
        private StreamWriter _out;
        private bool _failed;

        public static string FilePath { get { return Path.Combine(Storage.Root, "posledni-prehravani.txt"); } }
        private static string OlderPath { get { return Path.Combine(Storage.Root, "posledni-prehravani-starsi.txt"); } }

        public PlayLog(string macroName)
        {
            Guard(() =>
            {
                Storage.EnsureDirs();
                File.Delete(OlderPath);
                Open();
            });
            Line("makro „" + macroName + "“ " + DateTime.Now.ToString("d. M. yyyy"));
        }

        private void Open()
        {
            _out = new StreamWriter(new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
            _out.AutoFlush = true;
        }

        public void Line(string text)
        {
            lock (_lock)
            {
                if (_out == null) return;
                Guard(() =>
                {
                    _out.WriteLine(DateTime.Now.ToString("HH:mm:ss.f") + "  " + text);
                    if (_out.BaseStream.Length < MaxBytes) return;
                    _out.Dispose();
                    File.Delete(OlderPath);
                    File.Move(FilePath, OlderPath);
                    Open();
                });
            }
        }

        /// <summary>Zaznam neni dulezity, kvuli plnemu disku se prehravani nesmi zastavit.</summary>
        private void Guard(Action write)
        {
            try { write(); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                if (!_failed) App.Log("Zaznam prehravani: " + ex.Message);
                _failed = true;
                _out = null;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_out != null) Guard(() => _out.Dispose());
                _out = null;
            }
        }
    }
}
