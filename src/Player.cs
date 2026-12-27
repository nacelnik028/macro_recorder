using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace Makra
{
    public enum PlayOutcome { Finished, Stopped, Timeout, Failed }

    public sealed class PlayResult
    {
        public PlayOutcome Outcome;
        /// <summary>Index kroku, na kterem prehravani skoncilo.</summary>
        public int Step;
        /// <summary>Proc se prehravani zastavilo (u Timeout a Failed).</summary>
        public string Error;
    }

    public sealed class PlayRequest
    {
        public List<MacroAction> Actions;
        /// <summary>0 = porad dokola.</summary>
        public int Repeat = 1;
        /// <summary>Pauza mezi opakovanimi v ms. Rychlost ji nemeni.</summary>
        public int RepeatPause;
        public double Speed = 1;
        /// <summary>Nazev procesu, do ktereho se smi hrat. null = kamkoli.</summary>
        public string OnlyIn;
    }

    /// <summary>Automaticke opakovani drzene klavesy tak, jak ho dela Windows (500 ms, pak asi 30x za sekundu).</summary>
    public static class KeyRepeat
    {
        public const int FirstMs = 500;
        public const int NextMs = 33;

        public static int CountFor(int holdMs)
        {
            return holdMs < FirstMs ? 0 : 1 + (holdMs - FirstMs) / NextMs;
        }
    }

    /// <summary>Prehravani makra na pozadi.</summary>
    public sealed class Player
    {
        /// <summary>O kolik se prehravani smi opozdit, nez prestane ztraceny cas dohanet (treba po uspani pocitace).</summary>
        private const double MaxLagMs = 250;
        private readonly Random _random = new Random();
        private const int PollMs = 30;
        private const int ModifierWaitMs = 1500;
        /// <summary>Jak casto se behem cekani kontroluji hlidana pravidla.</summary>
        private const int WatchMs = 200;
        /// <summary>Jak dlouho musi byt okno zpatky vepredu, nez se pokracuje.</summary>
        private const int ReturnMs = 300;
        /// <summary>Kratsi stisk je tuknuti: kdyz ho prerusi prepnuti okna, po navratu se neopakuje, hra uz ho dostala.</summary>
        private const int TapMs = 200;
        private bool _tap;

        // srovnani polohy
        /// <summary>Jak daleko od puvodniho mista se obrazek hleda (body).</summary>
        public const int AlignRange = 600;
        /// <summary>Kratsi stisk by hra mohla prehlednout, delsi by pri spatnem odhadu rychlosti zasel daleko.</summary>
        private const int MinStepMs = 25, MaxStepMs = 500;
        /// <summary>Nez se postava zastavi a kamera ustali.</summary>
        private const int SettleMs = 250;
        /// <summary>Po tolika stiscich staci dvojnasobna odchylka, jemneji uz to postava zjevne neumi.</summary>
        private const int FineSteps = 12;
        private const int KeyW = 0x57, KeyA = 0x41, KeyS = 0x53, KeyD = 0x44;
        /// <summary>O kolik bodu za ms se mapa pri chuzi posouva. Pri srovnavani se opravuje podle skutecnosti.</summary>
        private double _walkSpeed = 0.5;

        private sealed class TimeoutReached : Exception
        {
            public TimeoutReached(string why) : base(why) { }
        }

        /// <summary>Hlidane pravidlo prerusilo krok.</summary>
        private sealed class RuleFired : Exception
        {
            public MacroAction Rule;
        }

        private sealed class Watcher
        {
            public MacroAction Rule;
            public int Hits;
            /// <summary>Uz zareagovalo a podminka od te doby porad plati.</summary>
            public bool Done;
        }

        private sealed class HeldKey
        {
            public int Scan;
            public bool Ext, Tap;
        }

        private readonly IInputSink _input;
        private readonly IScreen _screen;
        private readonly bool[] _buttonsDown = new bool[5], _buttonTaps = new bool[5];
        private readonly Dictionary<int, HeldKey> _keysDown = new Dictionary<int, HeldKey>();
        private readonly List<Watcher> _watchers = new List<Watcher>();
        private readonly Dictionary<MacroAction, int> _jumps = new Dictionary<MacroAction, int>();
        private readonly Dictionary<MacroAction, ImagePattern> _patterns = new Dictionary<MacroAction, ImagePattern>();
        private List<MacroAction> _steps;
        private string _onlyIn;
        private double _nextWatch;
        private int _lastX, _lastY;
        /// <summary>Co podminka naposledy videla, pro zaznam a hlaseni.</summary>
        private string _seen;
        /// <summary>Hra prave drzi kurzor na miste kvuli otaceni kamery (do pusteni praveho tlacitka).</summary>
        private bool _turning;
        private Stopwatch _sw;
        private volatile bool _cancel;
        private volatile bool _running;
        private Thread _thread;

        /// <summary>(opakovani, index kroku) – vola se z vlakna prehravace.</summary>
        public event Action<int, int> StepStarted;

        /// <summary>Radky zaznamu, co se pri prehravani delo. Neobsahuje text ani klavesy.</summary>
        public event Action<string> Traced;

        /// <summary>true = ceka, az bude vepredu spravne okno.</summary>
        public event Action<bool> Paused;

        /// <summary>Vola se z vlakna prehravace, kdyz uz je vsechno pustene.</summary>
        public event Action<PlayResult> Finished;

        public Player(IInputSink input, IScreen screen)
        {
            _input = input;
            _screen = screen;
        }

        public bool IsRunning { get { return _running; } }

        public bool Start(PlayRequest r)
        {
            if (_running) return false;
            _cancel = false;
            _running = true;
            _thread = new Thread(() => Run(r));
            _thread.Name = "Makra player";
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
            return true;
        }

        public void Stop() { _cancel = true; }

        /// <summary>Zastavi a pocka, az prehravac pusti vsechny klavesy a tlacitka. false = nestihl to.</summary>
        public bool StopAndWait(int ms)
        {
            _cancel = true;
            var t = _thread;
            return t == null || t.Join(ms);
        }

        private void Run(PlayRequest r)
        {
            var result = new PlayResult();
            double speed = r.Speed > 0 ? r.Speed : 1;
            Native.timeBeginPeriod(1);
            try
            {
                _sw = Stopwatch.StartNew();
                Prepare(r, result);
                if (result.Error != null) return;
                Checkpoint();
                WaitForModifiers();
                double t = _sw.Elapsed.TotalMilliseconds;
                long total = 0;
                foreach (var a in r.Actions) total += a.TotalMs;

                for (int rep = 1; r.Repeat == 0 || rep <= r.Repeat; rep++)
                {
                    if (rep > 1)
                    {
                        // aspon kratka mezera, aby prazdne makro nezahltilo pocitac
                        t += Math.Max(r.RepeatPause, total < 20 ? 20 : 0);
                        WaitUntil(ref t);
                    }
                    if (r.Repeat != 1) Trace("průchod " + rep);
                    _turning = false;
                    _jumps.Clear();
                    int i = 0;
                    while (i < r.Actions.Count)
                    {
                        Checkpoint();
                        result.Step = i;
                        var h = StepStarted;
                        if (h != null) h(rep, i);
                        int next = RunStep(i, ref t, speed);
                        if (next <= i) Thread.Sleep(1); // smycka bez pauz nesmi zahltit pocitac
                        i = next;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                result.Outcome = PlayOutcome.Stopped;
            }
            catch (TimeoutReached ex)
            {
                result.Outcome = PlayOutcome.Timeout;
                result.Error = ex.Message;
            }
            catch (Exception ex)
            {
                App.Log("Chyba prehravani: " + ex);
                result.Outcome = PlayOutcome.Failed;
                result.Error = ex.Message;
            }
            finally
            {
                ReleaseAll();
                Native.timeEndPeriod(1);
                _running = false;
                var f = Finished;
                if (f != null) f(result);
            }
        }

        private void Trace(string line)
        {
            var h = Traced;
            if (h != null) h(line);
        }

        private void Prepare(PlayRequest r, PlayResult result)
        {
            _steps = r.Actions;
            _onlyIn = r.OnlyIn;
            _watchers.Clear();
            _patterns.Clear();
            _nextWatch = 0;
            int bad;
            string problem = Labels.FirstProblem(r.Actions, out bad);
            if (problem != null)
            {
                result.Outcome = PlayOutcome.Failed;
                result.Error = problem;
                result.Step = bad;
                return;
            }
            foreach (var a in r.Actions)
                if (a.HasImage) _patterns[a] = ImagePattern.TryParse(a.Image);
        }

        /// <summary>Provede krok a vrati index dalsiho.</summary>
        private int RunStep(int i, ref double t, double speed)
        {
            var a = _steps[i];
            try
            {
                CheckRules();
                t += (a.Delay + (a.DelayRandom > 0 ? _random.Next(a.DelayRandom + 1) : 0)) / speed;
                WaitUntil(ref t);
                string to = Execute(a, ref t, speed);
                return to == null ? i + 1 : Labels.Find(_steps, to);
            }
            catch (RuleFired ex)
            {
                ReleaseAll();
                _turning = false;
                t = Now;
                Trace("pravidlo na kroku " + (i + 1) + ": " + ex.Rule.Title.ToLower() + " " + ex.Rule.Detail);
                return Labels.Find(_steps, ex.Rule.Then);
            }
        }

        private double Now { get { return _sw.Elapsed.TotalMilliseconds; } }

        /// <summary>Makro spustene zkratkou s Ctrl by jinak psalo "Ctrl + pismena".</summary>
        private void WaitForModifiers()
        {
            while (_input.ModifiersHeld)
            {
                Checkpoint();
                if (_sw.ElapsedMilliseconds > ModifierWaitMs)
                {
                    _input.ReleaseModifiers();
                    return;
                }
                Thread.Sleep(10);
            }
        }

        private void CheckCancel()
        {
            if (_cancel) throw new OperationCanceledException();
        }

        /// <summary>Vola se pred kazdou akci a behem cekani: zastaveni a pauza, kdyz je vepredu jine okno.</summary>
        private void Checkpoint()
        {
            CheckCancel();
            if (_onlyIn != null && !InFront()) WaitForWindow();
        }

        private bool InFront()
        {
            return string.Equals(_screen.FrontApp(), _onlyIn, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Pusti, co makro drzi, pocka na navrat okna a zase to stiskne. Cas mezitim stoji.</summary>
        private void WaitForWindow()
        {
            _sw.Stop();
            bool turning = _turning;
            var keys = new List<KeyValuePair<int, HeldKey>>(_keysDown);
            var buttons = (bool[])_buttonsDown.Clone();
            ReleaseAll();
            Trace("pauza, vepředu je jiné okno");
            var h = Paused;
            if (h != null) h(true);
            var back = new Stopwatch();
            while (!back.IsRunning || back.ElapsedMilliseconds < ReturnMs)
            {
                CheckCancel();
                Thread.Sleep(PollMs);
                if (!InFront()) back.Reset();
                else back.Start();
            }
            _tap = false;
            foreach (var k in keys) if (!k.Value.Tap) Key(k.Key, k.Value.Scan, k.Value.Ext, true);
            for (int b = 0; b < buttons.Length; b++)
            {
                if (!buttons[b] || _buttonTaps[b]) continue;
                _input.MoveExact(_lastX, _lastY);
                Button(b, true);
            }
            _turning = turning;
            Trace("okno je zpátky, pokračuji");
            if (h != null) h(false);
            _sw.Start();
        }

        /// <summary>Podiva se na hlidana pravidla, kdyz je cas. Splnene pravidlo prerusi, co se zrovna dela.</summary>
        private void CheckRules()
        {
            if (_watchers.Count == 0 || Now < _nextWatch) return;
            bool almost = false;
            foreach (var w in _watchers)
            {
                bool? ok = Holds(w.Rule);
                if (ok == false) w.Done = false;
                if (ok != true || w.Done) { w.Hits = 0; continue; }
                if (++w.Hits < 2) { almost = true; continue; }
                w.Hits = 0;
                w.Done = true;
                throw new RuleFired { Rule = w.Rule };
            }
            _nextWatch = Now + (almost ? PollMs : WatchMs);
        }

        private void WaitUntil(ref double targetMs)
        {
            while (true)
            {
                Checkpoint();
                // kontrola obrazovky chvili trva, tesne pred akci by ji zdrzela
                if (targetMs - Now > 2 * PollMs) CheckRules();
                double now = Now;
                double rem = targetMs - now;
                if (rem <= 0)
                {
                    if (-rem > MaxLagMs) targetMs = now;
                    return;
                }
                if (rem > 3) Thread.Sleep((int)Math.Min(rem - 2, 30));
                else if (rem > 1.2) Thread.Sleep(1);
                else Thread.Yield();
            }
        }

        /// <summary>Vrati znacku, na kterou se ma skocit, nebo null.</summary>
        private string Execute(MacroAction a, ref double t, double speed)
        {
            _tap = (a.Kind == ActionKind.KeyPress || a.Kind == ActionKind.Click) && a.Hold < TapMs;
            switch (a.Kind)
            {
                case ActionKind.Label:
                    Trace("— " + a.Text);
                    break;

                case ActionKind.Jump:
                    {
                        int used;
                        _jumps.TryGetValue(a, out used);
                        if (a.Limit > 0 && used >= a.Limit)
                        {
                            Trace("skok na „" + a.Then + "“ už byl " + used + "×, pokračuji dál");
                            break;
                        }
                        _jumps[a] = used + 1;
                        Trace("skok na „" + a.Then + "“" + (used > 0 ? " (" + (used + 1) + ".)" : ""));
                        return a.Then;
                    }

                case ActionKind.WaitColor:
                case ActionKind.WaitNumber:
                case ActionKind.WaitImage:
                    if (a.Watch)
                    {
                        if (!_watchers.Exists(w => w.Rule == a)) _watchers.Add(new Watcher { Rule = a });
                        break;
                    }
                    bool met = WaitFor(a);
                    t = Now;
                    return met ? a.Then : a.Else;

                case ActionKind.Align:
                    bool there = Align(a);
                    t = Now;
                    return there ? a.Then : a.Else;

                case ActionKind.Move:
                    if (a.Points != null)
                    {
                        foreach (var p in a.Points)
                        {
                            t += p.T / speed;
                            WaitUntil(ref t);
                            _input.MoveSmooth(p.X, p.Y);
                        }
                    }
                    break;

                case ActionKind.Turn:
                    _turning = true;
                    if (a.Points != null)
                    {
                        foreach (var p in a.Points)
                        {
                            t += p.T / speed;
                            WaitUntil(ref t);
                            _input.MoveBy(p.X, p.Y);
                        }
                    }
                    break;

                case ActionKind.Click:
                    Trace("klik " + a.X + ", " + a.Y);
                    Place(a);
                    Button(a.Button, true);
                    t += a.Hold / speed;
                    WaitUntil(ref t);
                    Button(a.Button, false);
                    break;

                case ActionKind.MouseDown:
                    Place(a);
                    Button(a.Button, true);
                    break;

                case ActionKind.MouseUp:
                    Place(a);
                    Button(a.Button, false);
                    break;

                case ActionKind.Wheel:
                    {
                        Place(a);
                        int left = a.Delta;
                        int sign = Math.Sign(left);
                        if (sign == 0) break;
                        // velke otoceni posleme po jednotlivych "zubech"
                        while (Math.Abs(left) > 120)
                        {
                            _input.Wheel(sign * 120, a.Horizontal);
                            left -= sign * 120;
                            t += 15 / speed;
                            WaitUntil(ref t);
                        }
                        _input.Wheel(left, a.Horizontal);
                    }
                    break;

                case ActionKind.KeyPress:
                    ModsDown(a.Modifiers);
                    Key(a.Vk, a.Scan, a.Ext, true);
                    HoldKey(a, ref t, speed);
                    Key(a.Vk, a.Scan, a.Ext, false);
                    ModsUp(a.Modifiers);
                    break;

                case ActionKind.KeyDown:
                    ModsDown(a.Modifiers);
                    Key(a.Vk, a.Scan, a.Ext, true);
                    break;

                case ActionKind.KeyUp:
                    Key(a.Vk, a.Scan, a.Ext, false);
                    ModsUp(a.Modifiers);
                    break;

                case ActionKind.Text:
                    foreach (char ch in a.Text ?? "")
                    {
                        Checkpoint();
                        if (ch == '\r') continue;
                        if (ch == '\n') { TapVk(0x0D); }
                        else if (ch == '\t') { TapVk(0x09); }
                        else _input.Char(ch);
                        t += a.EffectiveCharDelay / speed;
                        WaitUntil(ref t);
                    }
                    break;

                case ActionKind.Wait:
                    break;
            }
            return null;
        }

        /// <summary>Najede na misto kroku. Pri otaceni kamery ne, hra by to vzala jako dalsi otoceni.</summary>
        private void Place(MacroAction a)
        {
            _lastX = a.X;
            _lastY = a.Y;
            if (!_turning) _input.MoveExact(a.X, a.Y);
        }

        /// <summary>Drzi klavesu a posila stejna opakovani, jaka pri nahravani posilaly Windows.</summary>
        private void HoldKey(MacroAction a, ref double t, double speed)
        {
            double end = t + a.Hold / speed;
            if (a.Repeats > 0)
            {
                double first = Math.Min(KeyRepeat.FirstMs, a.Hold / 2.0) / speed;
                double gap = (a.Hold / speed - first) / a.Repeats;
                t += first;
                for (int i = 0; i < a.Repeats; i++)
                {
                    WaitUntil(ref t);
                    Key(a.Vk, a.Scan, a.Ext, true);
                    t += gap;
                }
                end = Math.Max(end, t);
            }
            t = end;
            WaitUntil(ref t);
        }

        /// <summary>Plati podminka prave ted? null = z obrazovky to nejde poznat.</summary>
        private bool? Holds(MacroAction a)
        {
            switch (a.Kind)
            {
                case ActionKind.WaitNumber:
                    {
                        int? n = _screen.ReadNumber(a.X, a.Y, a.AreaWidth, a.AreaHeight);
                        _seen = n.HasValue ? "na obrazovce je " + n.Value : "číslo se nepodařilo přečíst";
                        if (n == null) return null;
                        return a.Below ? n.Value <= a.Value : n.Value >= a.Value;
                    }
                case ActionKind.WaitImage:
                    {
                        double? s = _screen.Similarity(a.X, a.Y, a.AreaWidth, a.AreaHeight, _patterns[a]);
                        _seen = s.HasValue ? "shoda je " + s.Value.ToString("0.0", CultureInfo.InvariantCulture) + " %" : "obrazovka nejde přečíst";
                        if (s == null) return null;
                        return s.Value >= a.Match != a.UntilGone;
                    }
                default:
                    {
                        bool? found = _screen.Contains(a.X, a.Y, a.AreaWidth, a.AreaHeight, a.Color, a.Tolerance);
                        _seen = found == null ? "obrazovka nejde přečíst" : found.Value ? "barva tam je" : "barva tam není";
                        if (found == null) return null;
                        return found.Value != a.UntilGone;
                    }
            }
        }

        /// <summary>true = podminka je splnena, false = vyprsel cas.</summary>
        private bool WaitFor(MacroAction a)
        {
            double start = Now;
            double deadline = a.Timeout > 0 ? start + a.Timeout : double.MaxValue;
            // behem zmeny cisla muze byt na jednom snimku stara i nova cislice, proto dve cteni po sobe
            int need = a.Kind == ActionKind.WaitNumber ? 2 : 1;
            int hits = 0;
            while (true)
            {
                Checkpoint();
                CheckRules();
                hits = Holds(a) == true ? hits + 1 : 0;
                if (hits >= need)
                {
                    Trace(a.Title.ToLower() + ConditionText(a) + ": ano po " + Fmt.Ms((long)(Now - start)) + ", " + _seen);
                    return true;
                }
                double left = deadline - Now;
                if (hits == 0 && left <= 0)
                {
                    Trace(a.Title.ToLower() + ConditionText(a) + ": ne do " + Fmt.Ms(a.Timeout) + ", " + _seen);
                    if (a.StopOnTimeout && a.Else == null) throw new TimeoutReached(_seen);
                    return false;
                }
                Thread.Sleep((int)Math.Ceiling(Math.Min(PollMs, Math.Max(1, left))));
            }
        }

        /// <summary>Kratkymi kroky dojde tam, kde obrazek sedi. Kdyz ho nevidi, nikam nejde. false = vyprsel cas.</summary>
        private bool Align(MacroAction a)
        {
            double start = Now;
            int steps = 0;
            while (true)
            {
                Checkpoint();
                CheckRules();
                var s = Locate(a);
                if (s != null)
                {
                    if (Fits(a, s, steps))
                    {
                        // postava muze jeste dochazet, proto dve mereni po sobe
                        Rest(SettleMs / 2);
                        s = Locate(a);
                        if (s != null && Fits(a, s, steps))
                        {
                            Trace(a.Title.ToLower() + ConditionText(a) + ": ano po " + Fmt.Ms((long)(Now - start)) + ", kroků " + steps + ", " + _seen);
                            return true;
                        }
                    }
                    else if (!Late(a, start))
                    {
                        Walk(a, s);
                        steps++;
                    }
                }
                if (Late(a, start))
                {
                    Trace(a.Title.ToLower() + ConditionText(a) + ": ne do " + Fmt.Ms(a.Timeout) + ", kroků " + steps + ", " + _seen);
                    if (a.StopOnTimeout && a.Else == null) throw new TimeoutReached(_seen);
                    return false;
                }
                Thread.Sleep(PollMs);
            }
        }

        private bool Late(MacroAction a, double start) { return a.Timeout > 0 && Now - start >= a.Timeout; }

        private static bool Fits(MacroAction a, ImageShift s, int steps)
        {
            return Math.Max(Math.Abs(s.X), Math.Abs(s.Y)) <= a.Tolerance * (steps < FineSteps ? 1 : 2);
        }

        /// <summary>null = obrazek neni videt nebo nesedi dost.</summary>
        private ImageShift Locate(MacroAction a)
        {
            var finder = _screen as IImageFinder;
            var s = finder == null ? null : finder.Locate(a.X, a.Y, a.AreaWidth, a.AreaHeight, AlignRange, _patterns[a]);
            if (s == null)
            {
                _seen = "obrazovka nejde přečíst";
                return null;
            }
            string match = "shoda " + s.Match.ToString("0.0", CultureInfo.InvariantCulture) + " %";
            _seen = s.Match < a.Match ? "obrázek není vidět, " + match : "vedle o " + s.X + ", " + s.Y + " bodů, " + match;
            return s.Match < a.Match ? null : s;
        }

        /// <summary>Jeden stisk ve smeru, ve kterem to chybi vic. Podle vysledku opravi odhad rychlosti.</summary>
        private void Walk(MacroAction a, ImageShift from)
        {
            bool side = Math.Abs(from.X) >= Math.Abs(from.Y);
            int d = side ? from.X : from.Y;
            int vk = side ? (d > 0 ? KeyD : KeyA) : (d > 0 ? KeyS : KeyW);
            double ms = Math.Max(MinStepMs, Math.Min(MaxStepMs, Math.Abs(d) / _walkSpeed));
            Key(vk, KeyNames.ScanFor(vk), false, true);
            Rest(ms);
            Key(vk, KeyNames.ScanFor(vk), false, false);
            Rest(SettleMs);
            var to = Locate(a);
            if (to == null) return;
            int moved = Math.Abs(d - (side ? to.X : to.Y));
            if (ms >= 60 && moved >= 10) _walkSpeed = Math.Max(0.05, Math.Min(5, (_walkSpeed + moved / ms) / 2));
        }

        private void Rest(double ms)
        {
            double t = Now + ms;
            WaitUntil(ref t);
        }

        private static string ConditionText(MacroAction a)
        {
            string note = string.IsNullOrEmpty(a.Note) ? "" : " [" + a.Note + "]";
            return a.Kind == ActionKind.WaitNumber ? " " + a.NumberText + note : note;
        }

        // ------------------------------------------------------------------ co je prave stisknute

        private void Button(int b, bool down)
        {
            if (b < 0 || b >= _buttonsDown.Length) b = 0;
            _input.Button(b, down);
            _buttonsDown[b] = down;
            if (down) _buttonTaps[b] = _tap;
            if (b == 1 && !down) _turning = false;
        }

        private void Key(int vk, int scan, bool ext, bool down)
        {
            _input.Key(vk, scan, ext, down);
            if (down) _keysDown[vk] = new HeldKey { Scan = scan, Ext = ext, Tap = _tap };
            else _keysDown.Remove(vk);
        }

        private void TapVk(int vk)
        {
            bool ext = KeyNames.IsExtended(vk);
            Key(vk, 0, ext, true);
            Key(vk, 0, ext, false);
        }

        private static readonly int[] ModVks = { 0xA2, 0xA0, 0xA4, 0x5B }; // LCtrl, LShift, LAlt, LWin
        private static readonly Mods[] ModFlags = { Mods.Ctrl, Mods.Shift, Mods.Alt, Mods.Win };

        private void ModsDown(Mods m)
        {
            for (int i = 0; i < ModVks.Length; i++)
                if ((m & ModFlags[i]) != 0) Key(ModVks[i], 0, KeyNames.IsExtended(ModVks[i]), true);
        }

        private void ModsUp(Mods m)
        {
            for (int i = ModVks.Length - 1; i >= 0; i--)
                if ((m & ModFlags[i]) != 0) Key(ModVks[i], 0, KeyNames.IsExtended(ModVks[i]), false);
        }

        /// <summary>Po zastaveni pusti vse, co zustalo stisknute.</summary>
        private void ReleaseAll()
        {
            try
            {
                foreach (var k in new List<KeyValuePair<int, HeldKey>>(_keysDown))
                    Key(k.Key, k.Value.Scan, k.Value.Ext, false);
                for (int b = 0; b < _buttonsDown.Length; b++)
                    if (_buttonsDown[b]) Button(b, false);
            }
            catch (Exception ex)
            {
                App.Log("ReleaseAll: " + ex.Message);
            }
        }
    }
}
