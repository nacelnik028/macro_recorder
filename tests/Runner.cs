using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Makra.Testy
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public static class Check
    {
        public static void True(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(what + ": čekal jsem „" + expected + "“, přišlo „" + actual + "“");
        }

        public static void Throws<TEx>(Action a, string what) where TEx : Exception
        {
            try { a(); }
            catch (TEx) { return; }
            throw new Exception(what + ": čekal jsem výjimku " + typeof(TEx).Name);
        }
    }

    /// <summary>Maly spoustec testu – bez NuGetu, staci MSBuild z Windows. Argument = cast nazvu testu.</summary>
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string filter = args.Length > 0 ? args[0] : "";
            string root = Path.Combine(Path.GetTempPath(), "MakraTesty-" + Guid.NewGuid().ToString("N"));
            int ok = 0, failed = 0;
            var tests = Assembly.GetExecutingAssembly().GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public))
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.MetadataToken);
            foreach (var t in tests)
            {
                string name = t.DeclaringType.Name + "." + t.Name;
                if (name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                // kazdy test ma vlastni prazdnou slozku, skutecna data uzivatele se nikdy nepouziji
                Storage.UseRoot(Path.Combine(root, name));
                try
                {
                    t.Invoke(null, null);
                    ok++;
                    Console.WriteLine("  ok     " + name);
                }
                catch (TargetInvocationException ex)
                {
                    failed++;
                    Console.WriteLine("  CHYBA  " + name + "\n         " + ex.InnerException.Message);
                    if (ex.InnerException.GetType() != typeof(Exception)) Console.WriteLine(ex.InnerException.StackTrace);
                }
            }
            try { if (Directory.Exists(root)) Directory.Delete(root, true); }
            catch (IOException) { }
            Console.WriteLine();
            Console.WriteLine(failed == 0 ? "Všech " + ok + " testů prošlo." : "Neprošlo " + failed + " z " + (ok + failed) + " testů.");
            return failed == 0 && ok > 0 ? 0 : 1;
        }
    }
}
