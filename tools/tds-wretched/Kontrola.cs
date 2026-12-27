// Zkontroluje podminky makra na snimcich z videa: kdy ktera plati a co se cte. Pouziva stejny kod jako Makra pri hrani.
// Kontrola.exe makro slozka-se-snimky slozka-pro-vysledek [snimku za sekundu = 2] [text v poznamce kroku]
// Snimky 3840x2160 musi byt ocislovane od 1 (00001.jpg = zacatek videa).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Makra;

/// <summary>Jeden snimek z videa misto obrazovky.</summary>
sealed class Snimek
{
    public const int W = 3840, H = 2160;
    private readonly int[] _px = new int[W * H];

    public Snimek(string file)
    {
        using (var b = new Bitmap(file))
        {
            if (b.Width != W || b.Height != H) throw new Exception(file + " nemá 3840×2160");
            var d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(d.Scan0, _px, 0, _px.Length); }
            finally { b.UnlockBits(d); }
        }
    }

    private int[] Cut(Rectangle r)
    {
        var p = new int[r.Width * r.Height];
        for (int y = 0; y < r.Height; y++) Array.Copy(_px, (r.Y + y) * W + r.X, p, y * r.Width, r.Width);
        return p;
    }

    /// <summary>Kratky zapis toho, co krok na snimku vidi.</summary>
    public string Ask(MacroAction a, ImagePattern pattern, out double match)
    {
        match = 0;
        var r = new Rectangle(a.X, a.Y, Math.Max(1, a.AreaWidth), Math.Max(1, a.AreaHeight));
        switch (a.Kind)
        {
            case ActionKind.WaitColor: return Cut(r).Any(p => ScreenColor.Matches(p, a.Color, a.Tolerance)) ? "ano" : "ne";
            case ActionKind.WaitNumber:
                int? n = NumberReader.Read(Cut(r), r.Width, r.Height);
                return n.HasValue ? n.Value.ToString() : "?";
            case ActionKind.WaitImage:
                match = pattern.Similarity(Cut(r), r.Width, r.Height);
                return match >= a.Match ? "ano" : "ne";
            default:
                var all = Rectangle.Intersect(Rectangle.Inflate(r, Player.AlignRange, Player.AlignRange), new Rectangle(0, 0, W, H));
                var s = pattern.Find(Cut(all), all.Width, all.Height, r.Width, r.Height, r.X - all.X, r.Y - all.Y);
                match = s.Match;
                return s.Match < a.Match ? "nevidí" : s.X + "," + s.Y;
        }
    }
}

static class Program
{
    private static string Key(MacroAction a)
    {
        return string.Join("|", (int)a.Kind, a.X, a.Y, a.AreaWidth, a.AreaHeight, a.Kind == ActionKind.WaitColor ? a.Color + "/" + a.Tolerance : "",
            a.Kind == ActionKind.WaitImage || a.Kind == ActionKind.Align ? a.Match + a.Image : "");
    }

    private static int Main(string[] arg)
    {
        Console.OutputEncoding = Encoding.UTF8;
        double fps = arg.Length > 3 ? double.Parse(arg[3], CultureInfo.InvariantCulture) : 2;
        string filter = arg.Length > 4 ? arg[4] : "";
        var steps = Storage.Import(arg[0]).Actions.Where(a => a.IsCondition && (a.Note ?? "").Contains(filter)).GroupBy(Key).Select(g => g.First()).ToList();
        var patterns = steps.Select(a => a.HasImage ? ImagePattern.TryParse(a.Image) : null).ToList();
        var files = Directory.GetFiles(arg[1], "*.jpg").OrderBy(f => f, StringComparer.Ordinal).ToList();
        var seen = new string[files.Count, steps.Count];
        var match = new double[files.Count, steps.Count];
        Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, f =>
        {
            var s = new Snimek(files[f]);
            for (int i = 0; i < steps.Count; i++) seen[f, i] = s.Ask(steps[i], patterns[i], out match[f, i]);
        });
        Func<int, string> time = f => ((int.Parse(Path.GetFileNameWithoutExtension(files[f])) - 1) / fps).ToString("0.0#", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(arg[2]);
        using (var w = new StreamWriter(Path.Combine(arg[2], "kontrola.txt"), false, Encoding.UTF8))
            for (int i = 0; i < steps.Count; i++)
            {
                w.WriteLine("== " + steps[i].Title + ": " + steps[i].Detail);
                for (int f = 0, from = 0; f < files.Count; f++)
                {
                    if (f + 1 < files.Count && seen[f + 1, i] == seen[from, i]) continue;
                    string m = "";
                    if (steps[i].HasImage)
                    {
                        var part = Enumerable.Range(from, f - from + 1).Select(q => match[q, i]).ToList();
                        m = "  shoda " + part.Min().ToString("0") + "–" + part.Max().ToString("0");
                    }
                    w.WriteLine("   " + time(from) + "–" + time(f) + "  " + seen[from, i] + m);
                    from = f + 1;
                }
            }
        Console.WriteLine(steps.Count + " podmínek na " + files.Count + " snímcích");
        return 0;
    }
}
