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
    /// <summary>Kolikrat vetsi je tlacitko na konci zapasu.</summary>
    public double EndScale = 1;
    public double Income = 2500, MatchSec = 400, Speed = 0.6, WalkError = 0.02;
    public bool RealIncome, NoNumbers, Switch, Midway, AtPlace, WrongSlot, WrongStart, Disconnect, Dialog, CoverClose, NoRestartText, HardSpot, HalfWalk, LongLife, Blocked;
    public int Matches = 1, MaxSec = 330;
    /// <summary>Jak ma scenar skoncit: null = zapasy dohrat, jinak cast hlaseni, se kterym se makro ma samo zastavit.</summary>
    public string Stops;
}

/// <summary>Kde je co na obrazovce. Mapa se zmensuje podle vysky, panel veze a lista dole jinak, tlacitka na konci zas jinak.</summary>
sealed class Screen
{
    public string Name;
    public double Scale;
    /// <summary>Obdelniky x1, y1, x2, y2.</summary>
    public int[] Ready, Lobby, Wave, Restart, Lock, Panel, Sell, Card, Bar;
    public int BarStep;
    /// <summary>Stredy oblasti s cisly, prvni slot a jejich rozestup.</summary>
    public int[] Money, Count, Level, Slot;
    public int SlotStep;
    /// <summary>Levy horni roh oblasti, kde se hleda mapa, zacatek mapy.</summary>
    public int[] Map, Start;

    public static readonly Screen Main = new Screen
    {
        Name = "3840x2160", Scale = 1,
        Ready = new[] { 1905, 295, 2235, 420 }, Lobby = new[] { 1362, 1593, 1914, 1718 }, Wave = new[] { 1678, 1745, 2179, 1851 }, Restart = new[] { 1941, 1593, 2493, 1718 },
        Lock = new[] { 1514, 2046, 1596, 2132 }, Panel = new[] { 1270, 1471, 2400, 1987 }, Sell = new[] { 1505, 1895, 1860, 1965 }, Card = new[] { 1890, 1536, 2371, 1682 },
        Bar = new[] { 1912, 1650, 2010, 1671 }, BarStep = 112,
        Money = new[] { 2370, 2064 }, Count = new[] { 2340, 2116 }, Level = new[] { 1570, 1830 }, Slot = new[] { 1634, 2040 }, SlotStep = 120,
        Map = new[] { 640, 560 }, Start = new[] { 2300, 520 }
    };

    public static readonly Screen Second = new Screen
    {
        Name = "1920x1280", Scale = 1280 / 2160.0,
        Ready = new[] { 954, 191, 1117, 250 }, Lobby = new[] { 633, 947, 955, 1018 }, Wave = new[] { 818, 1035, 1113, 1097 }, Restart = new[] { 975, 947, 1298, 1018 },
        Lock = new[] { 685, 1198, 746, 1264 }, Panel = new[] { 527, 821, 1280, 1165 }, Sell = new[] { 663, 1112, 918, 1156 }, Card = new[] { 940, 864, 1261, 962 },
        Bar = new[] { 951, 940, 1005, 954 }, BarStep = 61,
        Money = new[] { 1250, 1215 }, Count = new[] { 1239, 1251 }, Level = new[] { 715, 1061 }, Slot = new[] { 768, 1200 }, SlotStep = 80,
        Map = new[] { 202, 332 }, Start = new[] { 1180, 300 }
    };

    /// <summary>Bod obrazovky na misto na mape v bodech hlavni obrazovky (opak funkce misto v generatoru).</summary>
    public void ToMap(double x, double y, out double mx, out double my)
    {
        if (Scale == 1) { mx = x; my = y; return; }
        double a = Scale - 0.00092, b = 0.01027, c = Scale + 0.00232, d = -0.00423, u = x - 961, v = y - 636.5, det = a * c - b * d;
        mx = (u * c - b * v) / det + 1920;
        my = (a * v - d * u) / det + 1080;
    }
}

sealed class Tower { public string Kind; public double X, Y; public int Level; }

sealed class Game : IInputSink, IScreen, IImageFinder
{
    private readonly Opt o;
    private readonly Screen e;
    private readonly Random rnd;
    private readonly object L = new object();
    private readonly Stopwatch sw = Stopwatch.StartNew();
    private readonly List<KeyValuePair<double, Action>> later = new List<KeyValuePair<double, Action>>();
    private readonly HashSet<int> keys = new HashSet<int>();
    public readonly List<string> Errors = new List<string>(), Results = new List<string>();
    public readonly List<double> Jumps = new List<double>();
    public int Done, Clicks, AfterLoss;
    /// <summary>Nejdelsi doba bez skoku od zacatku prvniho zapasu.</summary>
    public double LongestStill { get { lock (L) { double m = 0, p = begun; if (begun == 0) return 0; foreach (double j in Jumps.Concat(new[] { T })) if (j > p) { m = Math.Max(m, j - p); p = j; } return m; } } }
    private double begun;
    /// <summary>O kolik jsou tlacitka na konci tohohle zapasu jinde.</summary>
    private int endX, endY;

    // kamera a postava; DX, DY = o kolik bodu je mapa mimo misto z videa
    private double DX, DY, startX, startY, lastT, jumpT = -9;
    private int pitch, yaw, notches;
    private bool rmb;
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
    /// <summary>Polomer kruhu kolem veze, zmereny ve videu pri pokladani. Kruhy se nesmi prekryvat.</summary>
    private static double Circle(string kind) { return kind == "Farm" ? 64 : kind == "Boomerang" ? 51.5 : kind == "Crook" ? 54 : 52; }
    /// <summary>Kde hra vez odmitla, i kdyz na ni byly penize.</summary>
    public readonly List<string> Refused = new List<string>();
    /// <summary>Co ma na konci stat: druh, misto, uroven.</summary>
    private static readonly object[][] Want =
    {
        new object[] { "Farm", 2424, 1508, 3 }, new object[] { "Farm", 2267, 1512, 3 }, new object[] { "Farm", 2123, 1522, 3 },
        new object[] { "Farm", 1851, 1540, 2 }, new object[] { "Farm", 1843, 1731, 2 }, new object[] { "Farm", 1858, 1395, 2 },
        new object[] { "Farm", 2046, 1656, 2 }, new object[] { "Farm", 2487, 1358, 3 }, new object[] { "Farm", 2578, 1469, 3 },
        new object[] { "Boomerang", 1985, 922, 4 }, new object[] { "Crook", 1776, 1295, 3 }, new object[] { "Crook", 1594, 1299, 2 },
        new object[] { "Crook", 1684, 1219, 2 }, new object[] { "Mini", 2083, 982, 3 }, new object[] { "Mini", 1881, 973, 3 },
        new object[] { "Mini", 1793, 897, 3 }, new object[] { "Mini", 1728, 994, 3 }, new object[] { "Mini", 2086, 866, 3 }, new object[] { "Mini", 2197, 958, 3 }
    };
    /// <summary>Cesta a okraje, kde se stavet neda (x1, y1, x2, y2).</summary>
    private static readonly int[][] Path =
    {
        new[] { 1345, 1062, 2060, 1165 }, new[] { 1345, 1062, 1465, 1570 }, new[] { 1345, 1450, 1710, 1570 }, new[] { 1600, 1450, 1710, 2160 },
        new[] { 1960, 1062, 2060, 1410 }, new[] { 1960, 1300, 2390, 1410 }, new[] { 2260, 850, 2390, 1410 }
    };
    /// <summary>Kolik penez celkem uz ve videu pribylo, po 30 s od zacatku videa (READY bylo v 30 s).</summary>
    private static readonly int[] VideoIncome = { 0, 1741, 5504, 10370, 19156, 28559, 41680, 46738, 56897, 62457, 69575, 82471, 92220, 108065, 121820, 135000, 148000 };

    public Game(Opt opt, Screen screen, int seed)
    {
        o = opt;
        e = screen;
        rnd = new Random(seed);
        DX = startX = 338 * (1 + Noise());
        DY = startY = 2388 * (1 + Noise());
        if (o.HalfWalk) { DY += 900; startY += 900; }
        if (o.WrongStart) { DX += 1500; DY += 1500; }
        Shift();
        if (o.Midway || o.AtPlace) { DX = 9; DY = -14; pitch = 400; yaw = 2; notches = 8; }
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
    private bool Covered { get { return o.Dialog && T > 40 && T < 60 || T < coverTo; } }
    private double coverTo;
    private int closings;
    private bool Hud { get { return !Dead && !Covered; } }
    private bool Jumping { get { return T - jumpT < 0.9; } }

    private void Inp(double s, Action a) { lastIn = Math.Max(lastIn + 0.0001, T + s + Math.Min(o.Lag, 0.15) * rnd.NextDouble()); later.Add(new KeyValuePair<double, Action>(lastIn, a)); }
    private void Later(double s, Action a) { later.Add(new KeyValuePair<double, Action>(T + s + o.Lag * rnd.NextDouble(), a)); }
    private void Begin() { phase = "play"; matchT = T; builtAt = 0; if (begun == 0) begun = T; }
    private void Shift() { endX = (int)(rnd.Next(-9, 10) * e.Scale); endY = (int)(rnd.Next(-13, 14) * e.Scale); }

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
            yaw += dx;
            pitch = Math.Min(400, pitch + dy);
        }
    }

    public void Wheel(int d, bool h) { lock (L) { Tick(); notches = Math.Max(0, Math.Min(8, notches - d / 120)); } }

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
    private static bool In(double x, double y, int[] r) { return In(x, y, r[0], r[1], r[2], r[3]); }
    /// <summary>Tlacitka na konci zapasu.</summary>
    private bool AtEnd(double x, double y, int[] r) { return In(x - endX, y - endY, r); }
    /// <summary>Zasahuje cteny kousek obrazovky do obdelniku?</summary>
    private static bool Hits(int x, int y, int w, int h, int[] r) { return x <= r[2] && x + Math.Max(1, w) > r[0] && y <= r[3] && y + Math.Max(1, h) > r[1]; }

    private Tower Hit(double mx, double my)
    {
        return towers.FirstOrDefault(t => Math.Abs(t.X + DX - mx) < (t.Kind == "Farm" ? 60 : 32) && Math.Abs(t.Y + DY - my) < (t.Kind == "Farm" ? 60 : 32));
    }

    private void Click(int x, int y)
    {
        Clicks++;
        if (Dead) { AfterLoss++; if (T > 47) Errors.Add("klik do okna Disconnected"); return; }
        if (Covered) { if (T > 42) Errors.Add("klik do cizího okna ve hře"); return; }
        if (In(x, y, e.Lock)) { Errors.Add("klik na zámek rychlosti (tiket)"); return; }
        if (phase == "ready") { if (In(x, y, e.Ready)) { Later(0.3, Begin); return; } }
        if (phase == "end" || phase == "fade")
        {
            if (AtEnd(x, y, e.Lobby)) Errors.Add("ODCHOD DO LOBBY");
            else if (AtEnd(x, y, e.Wave)) Errors.Add("RESTART VLNY");
            else if (phase == "end" && AtEnd(x, y, e.Restart) && !restartClicked)
            {
                restartClicked = true;
                Later(2.5, () => { phase = "reset"; towers.Clear(); money = shown = 1150; Done++; Shift(); Later(0.8, () => phase = "ready"); });
            }
            return;
        }
        if (phase != "ready" && phase != "play") return;
        double mx, my;
        e.ToMap(x, y, out mx, out my);
        // okno vyskoci presne pri zavirani panelu: klik spolkne a panel pod nim zustane otevreny
        if (o.CoverClose && panel != null && placing == null && !In(x, y, e.Panel) && Hit(mx, my) == null && ++closings % 4 == 2) { coverTo = T + 3; return; }
        if (placing != null)
        {
            string kind = placing;
            // hra vez nepolozi presne pod kurzor a prepocet mista na druhou obrazovku ma taky malou chybu
            double wx = mx - DX + (rnd.NextDouble() * 2 - 1) * 3, wy = my - DY + (rnd.NextDouble() * 2 - 1) * 3, r = kind == "Farm" ? 68 : 28;
            if (Jumping) Errors.Add("staví ve skoku");
            if (Math.Abs(DX) > 25 || Math.Abs(DY) > 25 || !CameraOk) Errors.Add("staví mimo místo (" + (int)DX + ", " + (int)DY + ")");
            bool bad = money < Price[kind] || Path.Any(p => In(wx, wy, (int)(p[0] - r), (int)(p[1] - r), (int)(p[2] + r), (int)(p[3] + r))) ||
                towers.Exists(t => Math.Sqrt(Math.Pow(t.X - wx, 2) + Math.Pow(t.Y - wy, 2)) < Circle(t.Kind) + Circle(kind)) ||
                (o.HardSpot && kind == "Crook" && Math.Abs(wx - 1770) < 60 && Math.Abs(wy - 1294) < 60);
            if (bad)
            {
                if (money >= Price[kind] && !o.HardSpot) Refused.Add(kind + " na " + (int)wx + ", " + (int)wy);
                return;
            }
            placing = null;
            money -= Price[kind];
            var n = new Tower { Kind = kind, X = wx, Y = wy };
            Later(0.1, () => towers.Add(n));
            Later(0.5, () => { if (phase != "end" && phase != "fade") panel = n; });
            return;
        }
        if (panel != null && In(x, y, e.Panel))
        {
            if (In(x, y, e.Sell)) { Errors.Add("PRODANÁ VĚŽ"); towers.Remove(panel); panel = null; }
            else if (In(x, y, e.Card)) Upgrade();
            return;
        }
        var hit = Hit(mx, my);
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
                else if (vk == 'E') Upgrade();
                else Errors.Add("nečekaná klávesa " + (char)vk);
            });
        }
    }

    private void Upgrade()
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
                case 0x68A50C: case 0x73AA0E: return true;
                case 0x29E800: case 0x28E800: return phase == "ready" && Hits(x, y, w, h, e.Ready);
                case 0x29E644: case 0x28E242:
                    // stejnou zelenou maji i koupene dilky vylepseni v panelu veze
                    if (panel != null)
                        for (int i = 0; i < panel.Level; i++)
                            if (Hits(x, y, w, h, new[] { e.Bar[0] + i * e.BarStep, e.Bar[1], e.Bar[2] + i * e.BarStep, e.Bar[3] })) return true;
                    return phase == "end" && Hits(x - endX, y - endY, w, h, e.Restart);
                case 0xFF3A3E: case 0xFE3B39: return panel != null && Hits(x, y, w, h, e.Sell);
                case 0x2A7D44: case 0x2A8044: return panel != null && Hits(x, y, w, h, e.Card) && panel.Level < Up[panel.Kind].Length && money >= Up[panel.Kind][panel.Level];
            }
            throw new Exception("neznámá barva");
        }
    }

    private static bool Has(int x, int y, int w, int h, int[] point) { return In(point[0], point[1], x, y, x + w, y + h); }

    public int? ReadNumber(int x, int y, int w, int h)
    {
        lock (L)
        {
            Tick();
            if (!Hud || o.NoNumbers || rnd.NextDouble() < 0.05) return null;
            if (Has(x, y, w, h, e.Money)) return (int)shown;
            if (Has(x, y, w, h, e.Count)) return towers.Count;
            if (Has(x, y, w, h, e.Level)) return panel == null ? (int?)null : panel.Level;
            throw new Exception("neznámá oblast");
        }
    }

    /// <summary>Hodnoty shody jsou zmerene na snimcich z videa.</summary>
    public double? Similarity(int x, int y, int w, int h, ImagePattern p)
    {
        lock (L)
        {
            Tick();
            for (int i = 0; i < 4; i++)
                if (x == e.Slot[0] + i * e.SlotStep && y == e.Slot[1]) return !Hud ? 30 : i == 2 && o.WrongSlot ? 48 : 94;
            throw new Exception("neznámý obrázek");
        }
    }

    public ImageShift Locate(int x, int y, int w, int h, int range, ImagePattern pattern)
    {
        lock (L)
        {
            Tick();
            Thread.Sleep(60); // tak dlouho to asi trva doopravdy
            var none = new ImageShift { X = 91, Y = 95, Match = 41 };
            if (In(x + w / 2, y + h / 2, e.Restart))
            {
                if (phase != "end") return none;
                if (o.NoRestartText) return new ImageShift { X = -30, Y = 0, Match = 59 };
                // zmereno skutecnym kodem: cim sirsi vyrez, tim vic vadi, ze je tlacitko jinak velke. Pod mysi je o 10 % vetsi
                double size = o.EndScale * (AtEnd(cx, cy, e.Restart) ? 1.1 : 1) / (w / (double)pattern.Width);
                return new ImageShift { X = endX, Y = endY, Match = Math.Max(45, 98 - 3.7 * w / (e.Scale == 1 ? 1.7 : 1) * Math.Abs(size - 1)) };
            }
            bool start = x == e.Start[0] && y == e.Start[1];
            if (!start && (x != e.Map[0] || y != e.Map[1])) throw new Exception("neznámý obrázek k hledání");
            if (!CameraOk || !Hud || phase == "fade" || phase == "end") return none;
            double dx = (DX - (start ? startX : 0)) * e.Scale, dy = (DY - (start ? startY : 0)) * e.Scale;
            if (Math.Abs(dx) >= range || Math.Abs(dy) >= range) return none;
            if (Jumping) return new ImageShift { X = (int)dx + 20, Y = (int)dy - 30, Match = 65 };
            return new ImageShift { X = (int)Math.Round(dx), Y = (int)Math.Round(dy), Match = 85 };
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
        var screen = m.Name.Contains("1920×1280") ? Screen.Second : Screen.Main;
        Console.WriteLine(m.Name + ", obrazovka " + screen.Name);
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
            new Opt { Name = "okno vyskočí při zavírání panelu", CoverClose = true, MaxSec = 420 },
            new Opt { Name = "hra se odpojí", Disconnect = true, MaxSec = 150, Stops = "odpojila" },
            new Opt { Name = "jiná věž ve slotu 3", WrongSlot = true, MaxSec = 40, Stops = "slotu 3" },
            new Opt { Name = "spuštěno jinde než na začátku", WrongStart = true, MaxSec = 60, Stops = "začátek mapy" },
            new Opt { Name = "postava se zasekla", Blocked = true, MaxSec = 90, Stops = "nedošla" },
            new Opt { Name = "tlačítko na konci je o 3 % větší", EndScale = 1.03, MatchSec = 60, Matches = 2, MaxSec = 240 },
            new Opt { Name = "tlačítko na konci je o 9 % menší", EndScale = 0.91, MatchSec = 60, Matches = 2, MaxSec = 240 },
            new Opt { Name = "na konci není Restart Match", NoRestartText = true, MatchSec = 30, MaxSec = 120, Stops = "Restart Match" }
        };
        if (a.Length > 2) all = all.Where(q => q.Name.Contains(a[2])).ToList();
        int bad = 0;
        var threads = all.Select((o, i) =>
        {
            var t = new Thread(() => { if (!Run(m, o, screen, i, a[1])) Interlocked.Increment(ref bad); });
            t.Start();
            return t;
        }).ToList();
        foreach (var t in threads) t.Join();
        Console.WriteLine(bad == 0 ? "Všech " + all.Count + " scénářů dopadlo, jak má." : "ŠPATNĚ DOPADLO " + bad + " z " + all.Count + " scénářů.");
        Environment.ExitCode = bad == 0 ? 0 : 1;
    }

    private static bool Run(Macro m, Opt o, Screen screen, int seed, string dir)
    {
        var g = new Game(o, screen, seed + 1);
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
        double still = g.LongestStill;
        pl.Stop();
        while (end == null) Thread.Sleep(20);
        File.WriteAllLines(Path.Combine(dir, "log" + seed + ".txt"), log);
        string said = self ? end.Outcome + " krok " + (end.Step + 1) + ": " + m.Actions[end.Step].Note + " / " + end.Error : "";
        bool incomplete = g.Results.Exists(r => r.StartsWith("NEDOKONČENO")) && !o.HardSpot && o.MatchSec > 100;
        bool ok = g.Errors.Count == 0 && g.Refused.Count == 0 && still < 180 && (o.Stops != null ? self && said.Contains(o.Stops) : !self && g.Done >= o.Matches && !incomplete);
        lock (typeof(Program))
            Console.WriteLine("{0}  {1,-34} {2,4:0} s  zápasů {3}  {4}{5}{6}{7}{8}", ok ? "ok   " : "CHYBA", o.Name, sec, g.Done, string.Join(" | ", g.Results),
                g.Jumps.Count > 0 ? "  skoků " + g.Jumps.Count + ", nejdéle bez skoku " + still.ToString("0") + " s" : "", g.Refused.Count > 0 ? "  odmítnuto: " + string.Join("; ", g.Refused.Take(6)) : "", g.Errors.Count > 0 ? "  CHYBY: " + string.Join(", ", g.Errors.GroupBy(e => e).Take(5).Select(e => e.Key + " " + e.Count() + "×")) : "",
                said.Length > 0 ? "\n         zastavilo se: " + said : "");
        return ok;
    }
}
