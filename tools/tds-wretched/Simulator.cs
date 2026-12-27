// Zjednodusena hra TDS (mapa Wretched Front) pro zkouseni makra. Makro prehrava skutecny Player z Makry, jen misto mysi,
// klavesnice a obrazovky dostane tridu Game. Na skutecnou mys ani hru nesaha.
// Spousti se pres simulace.ps1: Simulator.exe makro slozka-pro-zaznamy [text v nazvu scenare]
// Scenare jsou v Program.Main, co umi pokazit, je ve tride Opt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Makra;

sealed class Opt
{
    public string Name;
    /// <summary>Kolik se ztrati kliku a klaves (0-1), zpozdeni hry v s, jak casto hra prehledne posledni pohyb mysi.</summary>
    public double Drop, Lag, Stale;
    public double Income = 2500, MatchSec = 400, Speed = 0.6, WalkError = 0.02;
    public bool RealIncome, NoNumbers, Switch, Midway, AtPlace, WrongSlot, WrongStart, Disconnect, Dialog, NoRestartText, HardSpot, HalfWalk, LongLife, Blocked;
    public int Matches = 1, MaxSec = 330;
    /// <summary>Jak ma scenar skoncit: null = zapasy dohrat, jinak cast hlaseni, se kterym se makro ma samo zastavit.</summary>
    public string Stops;
}

sealed class Tower { public string Kind; public double X, Y; public int Level; }

sealed class Game : IInputSink, IScreen, IImageFinder
{
    private readonly Opt o;
    private readonly Random rnd;
    private readonly object L = new object();
    private readonly Stopwatch sw = Stopwatch.StartNew();
    private readonly List<KeyValuePair<double, Action>> later = new List<KeyValuePair<double, Action>>();
    private readonly HashSet<int> keys = new HashSet<int>();
    public readonly List<string> Errors = new List<string>(), Results = new List<string>();
    public readonly List<double> Jumps = new List<double>();
    public int Done, Clicks, AfterLoss;

    // kamera a postava; DX, DY = o kolik bodu je mapa mimo misto z videa
    private double DX, DY, lastT, jumpT = -9;
    private int pitch, yaw, notches;
    private bool rmb, spawnView = true;
    // zapas
    private string phase = "ready";
    private double money = 1150, shown = 1150, matchT, builtAt;
    private readonly List<Tower> towers = new List<Tower>();
    private Tower panel;
    private string placing;
    private int cx, cy, prevX, prevY, sentX = -1, sentY = -1;
    private double moveT = -9, lastIn;
    private bool restartClicked;

    public static readonly Dictionary<string, int> Price = new Dictionary<string, int> { { "Farm", 300 }, { "Boomerang", 550 }, { "Crook", 2250 }, { "Mini", 1850 } };
    private static readonly string[] Slots = { "Farm", "Boomerang", "Crook", "Mini" };
    private static readonly Dictionary<string, int[]> Up = new Dictionary<string, int[]>
    {
        { "Farm", new[] { 200, 600, 1250, 2500, 5000 } }, { "Boomerang", new[] { 400, 750, 2500, 7000 } },
        { "Crook", new[] { 1500, 2750, 14000, 47500 } }, { "Mini", new[] { 350, 1500, 6500, 21500 } }
    };
    /// <summary>Vysledek z videa: druh, misto, uroven.</summary>
    private static readonly object[][] Want =
    {
        new object[] { "Farm", 2424, 1508, 3 }, new object[] { "Farm", 2267, 1512, 3 }, new object[] { "Farm", 2123, 1522, 3 },
        new object[] { "Farm", 1851, 1540, 2 }, new object[] { "Farm", 1843, 1731, 2 }, new object[] { "Farm", 1848, 1383, 2 },
        new object[] { "Farm", 2046, 1656, 2 }, new object[] { "Farm", 2487, 1358, 3 }, new object[] { "Farm", 2578, 1469, 3 },
        new object[] { "Boomerang", 1989, 924, 4 }, new object[] { "Crook", 1770, 1294, 3 }, new object[] { "Crook", 1595, 1298, 2 },
        new object[] { "Crook", 1686, 1218, 2 }, new object[] { "Mini", 2081, 974, 3 }, new object[] { "Mini", 1878, 970, 3 },
        new object[] { "Mini", 1795, 902, 3 }, new object[] { "Mini", 1729, 992, 3 }, new object[] { "Mini", 2084, 867, 3 }, new object[] { "Mini", 2196, 959, 3 }
    };
    /// <summary>Cesta a okraje, kde se stavet neda (x1, y1, x2, y2).</summary>
    private static readonly int[][] Path =
    {
        new[] { 1345, 1062, 2060, 1165 }, new[] { 1345, 1062, 1465, 1570 }, new[] { 1345, 1450, 1710, 1570 }, new[] { 1600, 1450, 1710, 2160 },
        new[] { 1960, 1062, 2060, 1410 }, new[] { 1960, 1300, 2390, 1410 }, new[] { 2260, 850, 2390, 1410 }
    };
    /// <summary>Kolik penez celkem uz ve videu pribylo, po 30 s od zacatku videa (READY bylo v 30 s).</summary>
    private static readonly int[] VideoIncome = { 0, 1741, 5504, 10370, 19156, 28559, 41680, 46738, 56897, 62457, 69575, 82471, 92220, 108065, 121820, 135000, 148000 };

    public Game(Opt opt, int seed)
    {
        o = opt;
        rnd = new Random(seed);
        DX = 338 * (1 + Noise());
        DY = 2388 * (1 + Noise());
        if (o.HalfWalk) DY += 900;
        if (o.Midway || o.AtPlace) { DX = 9; DY = -14; pitch = 400; yaw = 2; notches = 8; spawnView = false; }
        if (o.Midway)
        {
            Begin();
            money = shown = 2000;
            for (int i = 0; i < 3; i++) towers.Add(new Tower { Kind = "Farm", X = (int)Want[i][1] + DX, Y = (int)Want[i][2] + DY, Level = i == 0 ? 1 : 0 });
        }
    }

    private double Noise() { return (rnd.NextDouble() * 2 - 1) * o.WalkError; }
    private double T { get { return sw.Elapsed.TotalSeconds; } }
    private bool Lost { get { return rnd.NextDouble() < o.Drop; } }
    private bool Dead { get { return o.Disconnect && T > 45; } }
    private bool Covered { get { return o.Dialog && T > 40 && T < 60; } }
    private bool Hud { get { return !Dead && !Covered; } }
    private bool Jumping { get { return T - jumpT < 0.9; } }

    private void Inp(double s, Action a) { lastIn = Math.Max(lastIn + 0.0001, T + s + Math.Min(o.Lag, 0.15) * rnd.NextDouble()); later.Add(new KeyValuePair<double, Action>(lastIn, a)); }
    private void Later(double s, Action a) { later.Add(new KeyValuePair<double, Action>(T + s + o.Lag * rnd.NextDouble(), a)); }
    private void Begin() { phase = "play"; matchT = T; builtAt = 0; }

    private void Tick()
    {
        double t = T, dt = t - lastT, ms = dt * 1000 * o.Speed;
        lastT = t;
        while (true)
        {
            int b = -1;
            for (int i = 0; i < later.Count; i++) if (later[i].Key <= t && (b < 0 || later[i].Key < later[b].Key)) b = i;
            if (b < 0) break;
            var a = later[b].Value;
            later.RemoveAt(b);
            a();
        }
        if (!o.Blocked)
        {
            if (keys.Contains('S')) DY -= ms;
            if (keys.Contains('W')) DY += ms;
            if (keys.Contains('D')) DX -= ms;
            if (keys.Contains('A')) DX += ms;
        }
        if (keys.Count > 0) spawnView = false;
        if (phase == "play")
        {
            money += o.RealIncome ? VideoGain(t - matchT, dt) : o.Income * dt;
            if (builtAt == 0 && Complete()) builtAt = t - matchT;
            if (t - matchT > o.MatchSec || (builtAt > 0 && t - matchT > builtAt + (o.LongLife ? 70 : 6))) End();
        }
        shown += (money - shown) * Math.Min(1, dt * 4);
        if (Math.Abs(shown - money) < 3) shown = money;
    }

    private static double VideoGain(double t, double dt)
    {
        int i = Math.Min(VideoIncome.Length - 2, (int)(t / 30));
        return (VideoIncome[i + 1] - VideoIncome[i]) / 30.0 * dt;
    }

    private bool Complete() { return towers.Count == Want.Length && Missing() == 0; }

    /// <summary>Kolika vezim chybi misto nebo uroven z videa.</summary>
    private int Missing()
    {
        return Want.Count(w => !towers.Exists(t => t.Kind == (string)w[0] && Math.Abs(t.X - (int)w[1]) <= 25 && Math.Abs(t.Y - (int)w[2]) <= 25 && t.Level == (int)w[3]));
    }

    private void End()
    {
        phase = "fade";
        panel = null;
        placing = null;
        restartClicked = false;
        Results.Add(Complete() ? "vše jako ve videu za " + builtAt.ToString("0") + " s"
            : "NEDOKONČENO, věží " + towers.Count + ", nesedí " + Missing() + ": " + string.Join(" ", towers.Select(t => t.Kind[0] + "" + t.Level)));
        Later(0.6, () => phase = "end");
    }

    // ---------------------------------------------------------------- vstup

    public void MoveSmooth(int x, int y) { MoveExact(x, y); }

    public void MoveExact(int x, int y)
    {
        lock (L)
        {
            Tick();
            if (rmb || (sentX == x && sentY == y)) return; // skutecna aplikace pri stejnem miste zadny pohyb neposle
            sentX = x;
            sentY = y;
            moveT = T;
            Inp(0.02, () => { prevX = cx; prevY = cy; cx = x; cy = y; });
        }
    }

    public void MoveBy(int dx, int dy)
    {
        lock (L)
        {
            Tick();
            if (!rmb) { Errors.Add("otáčení bez pravého tlačítka"); return; }
            spawnView = false;
            yaw += dx;
            pitch = Math.Min(400, pitch + dy);
        }
    }

    public void Wheel(int d, bool h) { lock (L) { Tick(); spawnView = false; notches = Math.Max(0, Math.Min(8, notches - d / 120)); } }

    public void Button(int b, bool down)
    {
        lock (L)
        {
            Tick();
            if (b == 1) { rmb = down; return; }
            if (!down || Lost) return;
            if (T - moveT < 0.1) Errors.Add("klik hned po pohybu");
            bool miss = T - moveT < 0.03 && rnd.NextDouble() < o.Stale;
            Inp(0.02, () => { if (miss) { cx = prevX; cy = prevY; } Click(cx, cy); });
        }
    }

    private static bool In(double x, double y, int a, int b, int c, int d) { return x >= a && x <= c && y >= b && y <= d; }

    private void Click(int x, int y)
    {
        Clicks++;
        if (Dead) { AfterLoss++; if (In(x, y, 1500, 800, 2340, 1360) && T > 47) Errors.Add("klik do okna Disconnected"); return; }
        if (Covered) { if (In(x, y, 1400, 700, 2440, 1560) && T > 42) Errors.Add("klik do cizího okna ve hře"); return; }
        if (In(x, y, 1514, 2046, 1596, 2132)) { Errors.Add("klik na zámek rychlosti (tiket)"); return; }
        if (phase == "ready") { if (In(x, y, 1905, 295, 2235, 420)) Later(0.3, Begin); else if (placing == null && panel == null) { } }
        if (phase == "end" || phase == "fade")
        {
            if (In(x, y, 1362, 1593, 1914, 1718)) Errors.Add("ODCHOD DO LOBBY");
            else if (In(x, y, 1678, 1745, 2179, 1851)) Errors.Add("RESTART VLNY");
            else if (phase == "end" && In(x, y, 1941, 1593, 2493, 1718) && !restartClicked)
            {
                restartClicked = true;
                Later(2.5, () => { phase = "reset"; towers.Clear(); money = shown = 1150; Done++; Later(0.8, () => phase = "ready"); });
            }
            return;
        }
        if (phase != "ready" && phase != "play") return;
        if (placing != null)
        {
            string kind = placing;
            double wx = x - DX, wy = y - DY, r = kind == "Farm" ? 68 : 28;
            if (Jumping) Errors.Add("staví ve skoku");
            if (Math.Abs(DX) > 25 || Math.Abs(DY) > 25 || !CameraOk) Errors.Add("staví mimo místo (" + (int)DX + ", " + (int)DY + ")");
            bool bad = money < Price[kind] || Path.Any(p => In(wx, wy, (int)(p[0] - r), (int)(p[1] - r), (int)(p[2] + r), (int)(p[3] + r))) ||
                towers.Exists(t => Math.Sqrt(Math.Pow(t.X - wx, 2) + Math.Pow(t.Y - wy, 2)) < (t.Kind == "Farm" ? 68 : 28) + r) ||
                (o.HardSpot && kind == "Crook" && Math.Abs(wx - 1770) < 60 && Math.Abs(wy - 1294) < 60);
            if (bad) return;
            placing = null;
            money -= Price[kind];
            var n = new Tower { Kind = kind, X = wx, Y = wy };
            Later(0.1, () => towers.Add(n));
            Later(0.5, () => { if (phase != "end" && phase != "fade") panel = n; });
            return;
        }
        if (panel != null && In(x, y, 1270, 1471, 2400, 1987))
        {
            if (In(x, y, 1505, 1895, 1860, 1965)) { Errors.Add("PRODANÁ VĚŽ"); towers.Remove(panel); panel = null; }
            return;
        }
        var hit = towers.FirstOrDefault(t => Math.Abs(t.X + DX - x) < (t.Kind == "Farm" ? 60 : 32) && Math.Abs(t.Y + DY - y) < (t.Kind == "Farm" ? 60 : 32));
        Later(0.1, () => { if (phase == "play" || phase == "ready") panel = hit; });
    }

    public void Key(int vk, int sc, bool e, bool down)
    {
        lock (L)
        {
            Tick();
            if (vk == 'W' || vk == 'A' || vk == 'S' || vk == 'D')
            {
                if (!CameraOk && !Dead) Errors.Add("chůze bez správné kamery");
                if (!down) Inp(0.02, () => keys.Remove(vk));
                else if (!Lost) Inp(0.02, () => keys.Add(vk));
                return;
            }
            if (!down || Lost || !Hud) return;
            Inp(0.03, () =>
            {
                if (phase != "play" && phase != "ready") return;
                if (vk == 32) { if (placing != null) Errors.Add("skok při pokládání"); jumpT = T; Jumps.Add(T); }
                else if (vk >= '1' && vk <= '4') placing = Slots[vk - '1'];
                else if (vk == 'Q') placing = null;
                else if (vk == 'E')
                {
                    if (panel == null) return;
                    var u = Up[panel.Kind];
                    if (panel.Level >= u.Length || money < u[panel.Level]) return;
                    money -= u[panel.Level];
                    var p = panel;
                    var want = Want.FirstOrDefault(w => Math.Abs(p.X - (int)w[1]) <= 25 && Math.Abs(p.Y - (int)w[2]) <= 25);
                    if (want != null && p.Level >= (int)want[3]) Errors.Add("vylepšení navíc: " + p.Kind + " na " + (p.Level + 1));
                    Later(0.15, () => p.Level++);
                }
                else Errors.Add("nečekaná klávesa " + (char)vk);
            });
        }
    }

    public void Char(char c) { Errors.Add("text"); }
    public bool ModifiersHeld { get { return false; } }
    public void ReleaseModifiers() { }

    // ---------------------------------------------------------------- obrazovka

    private bool CameraOk { get { return pitch >= 280 && notches >= 8 && Math.Abs(yaw - 2) <= 1; } }

    public bool? Contains(int x, int y, int w, int h, int c, int tol)
    {
        lock (L)
        {
            Tick();
            if (!Hud) return false;
            switch (c)
            {
                case 0x6EB918: return true;
                case 0x29E800: return phase == "ready";
                case 0x39FF47: return phase == "end";
                case 0xFF3A3E: return panel != null;
                case 0x2A7D44: return panel != null && panel.Level < Up[panel.Kind].Length && money >= Up[panel.Kind][panel.Level];
            }
            throw new Exception("neznámá barva");
        }
    }

    public int? ReadNumber(int x, int y, int w, int h)
    {
        lock (L)
        {
            Tick();
            if (!Hud || o.NoNumbers || rnd.NextDouble() < 0.05) return null;
            if (y == 2036) return (int)shown;
            if (y == 2092) return towers.Count;
            if (y == 1812) return panel == null ? (int?)null : panel.Level;
            throw new Exception("neznámá oblast");
        }
    }

    /// <summary>Hodnoty shody jsou zmerene na snimcich z videa.</summary>
    public double? Similarity(int x, int y, int w, int h, ImagePattern p)
    {
        lock (L)
        {
            Tick();
            if (y == 2040) return !Hud ? 30 : x == 1874 && o.WrongSlot ? 48 : 94;
            if (y == 440) return spawnView && Hud && !o.WrongStart ? 73 : 40;
            if (y == 1604) return phase == "end" && !o.NoRestartText ? (In(cx, cy, 1941, 1593, 2493, 1718) ? 48 : 90) : 45;
            throw new Exception("neznámý obrázek");
        }
    }

    public ImageShift Locate(int x, int y, int w, int h, int range, ImagePattern pattern)
    {
        lock (L)
        {
            Tick();
            Thread.Sleep(60); // tak dlouho to asi trva doopravdy
            bool seen = CameraOk && Hud && Math.Abs(DX) < range && Math.Abs(DY) < range && phase != "fade" && phase != "end";
            if (!seen) return new ImageShift { X = 91, Y = 95, Match = 41 };
            if (Jumping) return new ImageShift { X = (int)DX + 20, Y = (int)DY - 30, Match = 65 };
            return new ImageShift { X = (int)Math.Round(DX), Y = (int)Math.Round(DY), Match = 85 };
        }
    }

    public string FrontApp()
    {
        lock (L)
        {
            Tick();
            double c = T % 17;
            return o.Switch && c > 9 && c < 11 ? "chrome" : "RobloxPlayerBeta";
        }
    }
}

static class Program
{
    private static void Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var m = Storage.Import(a[0]);
        var all = new List<Opt>
        {
            new Opt { Name = "celá hra a pak další zápas", Matches = 2, MaxSec = 520 },
            new Opt { Name = "peníze přibývají jako ve videu", RealIncome = true, MatchSec = 419, MaxSec = 480 },
            new Opt { Name = "10 % kliků a kláves se ztratí", Drop = 0.1, MaxSec = 420 },
            new Opt { Name = "zpoždění hry až 0,5 s", Lag = 0.5, Drop = 0.03, MaxSec = 420 },
            new Opt { Name = "přepínání do jiného okna", Switch = true, MaxSec = 420 },
            new Opt { Name = "žádné číslo nejde přečíst", NoNumbers = true, MaxSec = 420 },
            new Opt { Name = "spuštěno uprostřed zápasu", Midway = true },
            new Opt { Name = "postava už stojí na místě", AtPlace = true },
            new Opt { Name = "chůze o 6 % jinak daleko", WalkError = 0.06, Speed = 0.62 },
            new Opt { Name = "postava došla jen kus", HalfWalk = true },
            new Opt { Name = "hra přehlédne poslední pohyb", Stale = 1 },
            new Opt { Name = "jedna věž nejde postavit", HardSpot = true, MatchSec = 260 },
            new Opt { Name = "konec přijde v půlce stavby", MatchSec = 70, Matches = 3 },
            new Opt { Name = "zápas pokračuje po dostavění", LongLife = true, MaxSec = 420 },
            new Opt { Name = "okno ve hře na 20 s", Dialog = true },
            new Opt { Name = "hra se odpojí", Disconnect = true, MaxSec = 150, Stops = "odpojila" },
            new Opt { Name = "jiná věž ve slotu 3", WrongSlot = true, MaxSec = 40, Stops = "slotu 3" },
            new Opt { Name = "spuštěno jinde než na začátku", WrongStart = true, MaxSec = 60, Stops = "na začátku mapy" },
            new Opt { Name = "postava se zasekla", Blocked = true, MaxSec = 90, Stops = "nedošla" },
            new Opt { Name = "na konci není Restart Match", NoRestartText = true, MatchSec = 30, MaxSec = 120, Stops = "Restart Match" }
        };
        if (a.Length > 2) all = all.Where(q => q.Name.Contains(a[2])).ToList();
        int bad = 0;
        var threads = all.Select((o, i) =>
        {
            var t = new Thread(() => { if (!Run(m, o, i, a[1])) Interlocked.Increment(ref bad); });
            t.Start();
            return t;
        }).ToList();
        foreach (var t in threads) t.Join();
        Console.WriteLine(bad == 0 ? "Všech " + all.Count + " scénářů dopadlo, jak má." : "ŠPATNĚ DOPADLO " + bad + " z " + all.Count + " scénářů.");
        Environment.ExitCode = bad == 0 ? 0 : 1;
    }

    private static bool Run(Macro m, Opt o, int seed, string dir)
    {
        var g = new Game(o, seed + 1);
        var pl = new Player(g, g);
        var log = new List<string>();
        var sw = Stopwatch.StartNew();
        PlayResult end = null;
        pl.Traced += s => { lock (log) log.Add(sw.Elapsed.TotalSeconds.ToString("0.0") + " " + s); };
        pl.Finished += r => end = r;
        pl.Start(new PlayRequest { Actions = m.Actions, Repeat = 0, RepeatPause = m.RepeatPause, Speed = 1, OnlyIn = m.OnlyIn });
        while (end == null && g.Done < o.Matches && sw.Elapsed.TotalSeconds < o.MaxSec) Thread.Sleep(100);
        double sec = sw.Elapsed.TotalSeconds;
        bool self = end != null;
        pl.Stop();
        while (end == null) Thread.Sleep(20);
        File.WriteAllLines(Path.Combine(dir, "log" + seed + ".txt"), log);
        string said = self ? end.Outcome + " krok " + (end.Step + 1) + ": " + m.Actions[end.Step].Note + " / " + end.Error : "";
        bool incomplete = g.Results.Exists(r => r.StartsWith("NEDOKONČENO")) && !o.HardSpot && o.MatchSec > 100;
        bool ok = g.Errors.Count == 0 && (o.Stops != null ? self && said.Contains(o.Stops) : !self && g.Done >= o.Matches && !incomplete);
        lock (typeof(Program))
            Console.WriteLine("{0}  {1,-34} {2,4:0} s  zápasů {3}  {4}{5}{6}{7}", ok ? "ok   " : "CHYBA", o.Name, sec, g.Done, string.Join(" | ", g.Results),
                g.Jumps.Count > 1 ? "  skoků " + g.Jumps.Count : "", g.Errors.Count > 0 ? "  CHYBY: " + string.Join(", ", g.Errors.GroupBy(e => e).Take(5).Select(e => e.Key + " " + e.Count() + "×")) : "",
                said.Length > 0 ? "\n         zastavilo se: " + said : "");
        return ok;
    }
}
