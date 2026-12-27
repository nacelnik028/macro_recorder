using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.Serialization;
using System.Text;

namespace Makra
{
    public enum ActionKind
    {
        Move = 0,
        Click = 1,
        MouseDown = 2,
        MouseUp = 3,
        Wheel = 4,
        KeyPress = 5,
        KeyDown = 6,
        KeyUp = 7,
        Text = 8,
        Wait = 9,
        WaitColor = 10,
        /// <summary>Otoceni kamery ve hre: Points jsou posuny mysi, ne mista na obrazovce.</summary>
        Turn = 11,
        WaitNumber = 12,
        WaitImage = 13,
        /// <summary>Pojmenovane misto v makru, na ktere jde skocit. Jmeno je v Text.</summary>
        Label = 14,
        Jump = 15,
        /// <summary>Dojde postavou (W, A, S, D) na misto, kde je na obrazovce stejny obrazek jako v predloze.</summary>
        Align = 16
    }

    [Flags]
    public enum Mods
    {
        None = 0,
        Ctrl = 1,
        Shift = 2,
        Alt = 4,
        Win = 8
    }

    [DataContract]
    public class MovePoint
    {
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        /// <summary>Cas v ms od predchoziho bodu.</summary>
        [DataMember(Name = "t")] public int T;

        public MovePoint() { }
        public MovePoint(int x, int y, int t) { X = x; Y = y; T = t; }
    }

    [DataContract]
    public class MacroAction : INotifyPropertyChanged
    {
        public const int TextCharDelay = 12;

        [DataMember(Name = "k")] public ActionKind Kind;
        /// <summary>Pauza pred krokem v ms.</summary>
        [DataMember(Name = "d", EmitDefaultValue = false)] public int Delay;
        /// <summary>K pauze se pokazde prida nahodna cast od 0 do teto hodnoty (ms).</summary>
        [DataMember(Name = "dr", EmitDefaultValue = false)] public int DelayRandom;
        [DataMember(Name = "x", EmitDefaultValue = false)] public int X;
        [DataMember(Name = "y", EmitDefaultValue = false)] public int Y;
        /// <summary>0 leve, 1 prave, 2 prostredni, 3 zpet (X1), 4 vpred (X2).</summary>
        [DataMember(Name = "b", EmitDefaultValue = false)] public int Button;
        /// <summary>Doba drzeni tlacitka / klavesy v ms.</summary>
        [DataMember(Name = "h", EmitDefaultValue = false)] public int Hold;
        [DataMember(Name = "p", EmitDefaultValue = false)] public List<MovePoint> Points;
        /// <summary>Otoceni kolecka (nasobky 120, kladne = nahoru / doprava).</summary>
        [DataMember(Name = "w", EmitDefaultValue = false)] public int Delta;
        [DataMember(Name = "hz", EmitDefaultValue = false)] public bool Horizontal;
        [DataMember(Name = "vk", EmitDefaultValue = false)] public int Vk;
        [DataMember(Name = "sc", EmitDefaultValue = false)] public int Scan;
        [DataMember(Name = "ex", EmitDefaultValue = false)] public bool Ext;
        [DataMember(Name = "m", EmitDefaultValue = false)] public Mods Modifiers;
        [DataMember(Name = "t", EmitDefaultValue = false)] public string Text;
        /// <summary>Kolikrat Windows behem drzeni klavesu samy zopakovaly.</summary>
        [DataMember(Name = "rc", EmitDefaultValue = false)] public int Repeats;
        /// <summary>Tempo psani textu v ms na znak, 0 = vychozi.</summary>
        [DataMember(Name = "cd", EmitDefaultValue = false)] public int CharDelay;

        // ---- cekani na barvu ----
        /// <summary>Velikost hlidane oblasti od X, Y. 0 = jediny bod.</summary>
        [DataMember(Name = "rw", EmitDefaultValue = false)] public int AreaWidth;
        [DataMember(Name = "rh", EmitDefaultValue = false)] public int AreaHeight;
        /// <summary>Barva 0xRRGGBB.</summary>
        [DataMember(Name = "c", EmitDefaultValue = false)] public int Color;
        /// <summary>Nejvetsi povoleny rozdil v kazde slozce barvy (0-255). U srovnani polohy povolena odchylka v bodech.</summary>
        [DataMember(Name = "tol", EmitDefaultValue = false)] public int Tolerance;
        /// <summary>true = ceka, az barva zmizi.</summary>
        [DataMember(Name = "wg", EmitDefaultValue = false)] public bool UntilGone;
        /// <summary>Nejdelsi cekani v ms, 0 = bez omezeni.</summary>
        [DataMember(Name = "to", EmitDefaultValue = false)] public int Timeout;
        /// <summary>Po vyprseni casu true = zastavit makro, false = pokracovat dal. Skok v Else ma prednost.</summary>
        [DataMember(Name = "st", EmitDefaultValue = false)] public bool StopOnTimeout;

        // ---- cekani na cislo a obrazek ----
        /// <summary>Hledane cislo.</summary>
        [DataMember(Name = "v", EmitDefaultValue = false)] public int Value;
        /// <summary>true = ceka na cislo nejvyse Value, false = aspon Value.</summary>
        [DataMember(Name = "bl", EmitDefaultValue = false)] public bool Below;
        /// <summary>Predloha obrazku (PNG v base64, viz ImagePattern).</summary>
        [DataMember(Name = "im", EmitDefaultValue = false)] public string Image;
        /// <summary>Nejmensi shoda s predlohou v procentech.</summary>
        [DataMember(Name = "mt", EmitDefaultValue = false)] public int Match;

        // ---- pravidla a skoky ----
        /// <summary>Neceka: od tohoto kroku se podminka hlida na pozadi, a kdyz nastane, makro skoci na Then.</summary>
        [DataMember(Name = "wt", EmitDefaultValue = false)] public bool Watch;
        /// <summary>Znacka, na kterou se skoci po splneni. null = pokracuje dalsim krokem.</summary>
        [DataMember(Name = "th", EmitDefaultValue = false)] public string Then;
        /// <summary>Znacka, na kterou se skoci, kdyz cas vyprsi.</summary>
        [DataMember(Name = "el", EmitDefaultValue = false)] public string Else;
        /// <summary>Kolikrat nejvys se smi skocit v jednom pruchodu, 0 = bez omezeni.</summary>
        [DataMember(Name = "li", EmitDefaultValue = false)] public int Limit;
        /// <summary>Poznamka uzivatele, k cemu krok je.</summary>
        [DataMember(Name = "n", EmitDefaultValue = false)] public string Note;

        // ---- jen pro zobrazeni ----
        private int _number;
        private bool _isCurrent;

        public int Number
        {
            get { return _number; }
            set { if (_number != value) { _number = value; OnChanged("Number"); } }
        }

        public bool IsCurrent
        {
            get { return _isCurrent; }
            set { if (_isCurrent != value) { _isCurrent = value; OnChanged("IsCurrent"); } }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnChanged(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }

        /// <summary>Oznami, ze se zmenilo vsechno (po uprave kroku).</summary>
        public void Refresh() { OnChanged(string.Empty); }

        public bool HasPosition
        {
            get
            {
                return Kind == ActionKind.Click || Kind == ActionKind.MouseDown ||
                       Kind == ActionKind.MouseUp || Kind == ActionKind.Wheel || IsCondition;
            }
        }

        /// <summary>Krok, ktery se diva na obrazovku.</summary>
        public bool IsCondition
        {
            get { return Kind == ActionKind.WaitColor || Kind == ActionKind.WaitNumber || HasImage; }
        }

        /// <summary>Krok, ktery ma predlohu z obrazovky.</summary>
        public bool HasImage
        {
            get { return Kind == ActionKind.WaitImage || Kind == ActionKind.Align; }
        }

        public bool IsLabel { get { return Kind == ActionKind.Label; } }

        public bool IsKey
        {
            get { return Kind == ActionKind.KeyPress || Kind == ActionKind.KeyDown || Kind == ActionKind.KeyUp; }
        }

        public string Glyph
        {
            get
            {
                switch (Kind)
                {
                    case ActionKind.Move: return "";
                    case ActionKind.Click:
                    case ActionKind.MouseDown:
                    case ActionKind.MouseUp: return "";
                    case ActionKind.Wheel: return (Delta > 0) ? "" : "";
                    case ActionKind.KeyPress:
                    case ActionKind.KeyDown:
                    case ActionKind.KeyUp: return "";
                    case ActionKind.Text: return "";
                    case ActionKind.Wait: return "";
                    case ActionKind.WaitColor: return "\uE790";
                    case ActionKind.Turn: return "\uE7AD";
                    case ActionKind.WaitNumber: return "\uE8EF";
                    case ActionKind.WaitImage: return "\uEB9F";
                    case ActionKind.Label: return "\uE8EC";
                    case ActionKind.Jump: return "\uE72A";
                    case ActionKind.Align: return "\uE819";
                }
                return "";
            }
        }

        private static readonly string[] ButtonInstr = { "levým", "pravým", "prostředním", "tlačítkem Zpět", "tlačítkem Vpřed" };
        private static readonly string[] ButtonGen = { "levého tlačítka", "pravého tlačítka", "prostředního tlačítka", "tlačítka Zpět", "tlačítka Vpřed" };

        public static string ButtonName(int b, bool genitive)
        {
            if (b < 0 || b > 4) b = 0;
            return genitive ? ButtonGen[b] : ButtonInstr[b];
        }

        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case ActionKind.Move: return "Pohyb myši";
                    case ActionKind.Click: return "Klik " + ButtonName(Button, false);
                    case ActionKind.MouseDown: return "Stisk " + ButtonName(Button, true);
                    case ActionKind.MouseUp: return "Uvolnění " + ButtonName(Button, true);
                    case ActionKind.Wheel:
                        if (Horizontal) return Delta > 0 ? "Kolečko doprava" : "Kolečko doleva";
                        return Delta > 0 ? "Kolečko nahoru" : "Kolečko dolů";
                    case ActionKind.KeyPress: return "Klávesa";
                    case ActionKind.KeyDown: return "Podržet klávesu";
                    case ActionKind.KeyUp: return "Pustit klávesu";
                    case ActionKind.Text: return "Napsat text";
                    case ActionKind.Wait: return "Pauza";
                    case ActionKind.WaitColor:
                        return Watch ? "Hlídat barvu" : UntilGone ? "Čekat, až barva zmizí" : "Čekat na barvu";
                    case ActionKind.WaitNumber: return Watch ? "Hlídat číslo" : "Čekat na číslo";
                    case ActionKind.WaitImage:
                        return Watch ? "Hlídat obrázek" : UntilGone ? "Čekat, až obrázek zmizí" : "Čekat na obrázek";
                    case ActionKind.Label: return "Značka";
                    case ActionKind.Jump: return "Skočit na značku";
                    case ActionKind.Turn: return "Otočení kamery";
                    case ActionKind.Align: return "Srovnat polohu";
                }
                return "?";
            }
        }

        public string Detail
        {
            get
            {
                string text = OwnDetail;
                if (string.IsNullOrEmpty(Note)) return text;
                return text.Length > 0 ? Note + "   ·   " + text : Note;
            }
        }

        private string OwnDetail
        {
            get
            {
                switch (Kind)
                {
                    case ActionKind.Move:
                        {
                            int n = Points == null ? 0 : Points.Count;
                            if (n == 0) return "(prázdný)";
                            var last = Points[n - 1];
                            return "→ " + last.X + ", " + last.Y + "   ·   " + n + " " +
                                   Fmt.Plural(n, "bod", "body", "bodů") + ", " + Fmt.Ms(MoveDuration);
                        }
                    case ActionKind.Turn:
                        return TurnText + "   ·   " + Fmt.Ms(MoveDuration);
                    case ActionKind.Click:
                    case ActionKind.MouseDown:
                    case ActionKind.MouseUp:
                        return X + ", " + Y + HoldText;
                    case ActionKind.Wheel:
                        {
                            int steps = Math.Max(1, Math.Abs(Delta) / 120);
                            return steps + "×   ·   " + X + ", " + Y;
                        }
                    case ActionKind.KeyPress:
                    case ActionKind.KeyDown:
                    case ActionKind.KeyUp:
                        return KeyNames.Combo(Modifiers, Vk, Scan, Ext) + HoldText;
                    case ActionKind.Text:
                        {
                            string t = (Text ?? "").Replace("\r", "").Replace("\n", " ⏎ ");
                            if (t.Length > 48) t = t.Substring(0, 47) + "…";
                            return "„" + t + "“";
                        }
                    case ActionKind.Wait:
                        return Fmt.Ms(Delay);
                    case ActionKind.WaitColor:
                        return ColorText + "   ·   " + OutcomeText + "   ·   " + PlaceText;
                    case ActionKind.WaitNumber:
                        return NumberText + "   ·   " + OutcomeText + "   ·   " + PlaceText;
                    case ActionKind.WaitImage:
                        return "shoda aspoň " + Match + " %   ·   " + OutcomeText + "   ·   " + PlaceText;
                    case ActionKind.Align:
                        return "na " + Tolerance + " " + Fmt.Plural(Tolerance, "bod", "body", "bodů") + "   ·   " + OutcomeText + "   ·   " + PlaceText;
                    case ActionKind.Label:
                        return Text ?? "";
                    case ActionKind.Jump:
                        return Quoted(Then) + (Limit > 0 ? "   ·   nejvýš " + Limit + "×" : "");
                }
                return "";
            }
        }

        private string PlaceText { get { return X + ", " + Y + (IsArea ? "  (" + AreaWidth + " × " + AreaHeight + ")" : ""); } }

        /// <summary>Podminka pro cislo, treba "aspoň 1500".</summary>
        public string NumberText { get { return (Below ? "nejvýš " : "aspoň ") + Value; } }

        private static string Quoted(string label) { return "„" + (label ?? "").Trim() + "“"; }

        /// <summary>Jak dlouho se ceka a kam se jde pak.</summary>
        private string OutcomeText
        {
            get
            {
                if (Watch) return "pak skočit na " + Quoted(Then);
                string s = Timeout > 0 ? "nejdéle " + Fmt.Ms(Timeout) : "bez omezení";
                if (!string.IsNullOrEmpty(Then)) s += ", pak " + Quoted(Then);
                if (Timeout > 0 && !string.IsNullOrEmpty(Else)) s += ", jinak " + Quoted(Else);
                return s;
            }
        }

        /// <summary>Celkovy posun mysi, treba "vlevo 40, dolu 500".</summary>
        private string TurnText
        {
            get
            {
                long x = 0, y = 0;
                if (Points != null) foreach (var p in Points) { x += p.X; y += p.Y; }
                var parts = new List<string>();
                if (x != 0) parts.Add((x < 0 ? "vlevo " : "vpravo ") + Math.Abs(x));
                if (y != 0) parts.Add((y < 0 ? "nahoru " : "dolů ") + Math.Abs(y));
                return parts.Count > 0 ? string.Join(", ", parts) : "tam a zpět";
            }
        }

        /// <summary>Delsi drzeni stoji za zminku, bezny stisk ne.</summary>
        private string HoldText
        {
            get
            {
                bool holds = Kind == ActionKind.Click || Kind == ActionKind.KeyPress;
                return holds && (Hold >= 500 || Repeats > 0) ? "   ·   držet " + Fmt.Ms(Hold) : "";
            }
        }

        public bool IsArea { get { return AreaWidth > 1 || AreaHeight > 1; } }

        public string ColorText { get { return "#" + (Color & 0xFFFFFF).ToString("X6"); } }

        /// <summary>Vzorek barvy do seznamu kroku, u ostatnich kroku null.</summary>
        public System.Windows.Media.Brush Swatch
        {
            get
            {
                if (Kind != ActionKind.WaitColor) return null;
                var b = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(
                    (byte)(Color >> 16), (byte)(Color >> 8), (byte)Color));
                b.Freeze();
                return b;
            }
        }

        public string DelayText
        {
            get
            {
                if (DelayRandom == 0) return Delay > 0 ? Fmt.Ms(Delay) : "–";
                return (Delay > 0 ? Fmt.Ms(Delay) + " + " : "") + "až " + Fmt.Ms(DelayRandom);
            }
        }

        public int MoveDuration
        {
            get
            {
                int s = 0;
                if (Points != null) foreach (var p in Points) s += p.T;
                return s;
            }
        }

        /// <summary>Skutecne tempo psani v ms na znak.</summary>
        public int EffectiveCharDelay { get { return CharDelay > 0 ? CharDelay : TextCharDelay; } }

        /// <summary>Delka kroku vcetne pauzy pred nim (pri rychlosti 1x). Cekani na barvu se nepocita.</summary>
        public long TotalMs
        {
            get
            {
                long t = Delay + DelayRandom / 2;
                switch (Kind)
                {
                    case ActionKind.Move:
                    case ActionKind.Turn: t += MoveDuration; break;
                    case ActionKind.Click:
                    case ActionKind.KeyPress: t += Hold; break;
                    case ActionKind.Text: t += (long)(Text ?? "").Length * EffectiveCharDelay; break;
                }
                return t;
            }
        }

        public MacroAction Clone()
        {
            var c = (MacroAction)MemberwiseClone();
            c.PropertyChanged = null;
            c._isCurrent = false;
            if (Points != null)
            {
                c.Points = new List<MovePoint>(Points.Count);
                foreach (var p in Points) c.Points.Add(new MovePoint(p.X, p.Y, p.T));
            }
            return c;
        }

        /// <summary>Opravi hodnoty z rucne upraveneho nebo ciziho souboru. false = krok nejde pouzit.</summary>
        public bool Normalize()
        {
            if (!Enum.IsDefined(typeof(ActionKind), Kind)) return false;
            Delay = Math.Max(0, Delay);
            DelayRandom = Math.Max(0, Math.Min(3600000, DelayRandom));
            Hold = Math.Max(0, Hold);
            if (Button < 0 || Button > 4) Button = 0;
            Repeats = Math.Max(0, Math.Min(100000, Repeats));
            CharDelay = Math.Max(0, Math.Min(10000, CharDelay));
            AreaWidth = Math.Max(0, Math.Min(100000, AreaWidth));
            AreaHeight = Math.Max(0, Math.Min(100000, AreaHeight));
            Tolerance = Math.Max(0, Math.Min(255, Tolerance));
            Timeout = Math.Max(0, Timeout);
            Limit = Math.Max(0, Limit);
            Match = Math.Max(0, Math.Min(100, Match));
            if (Kind == ActionKind.Align) Watch = UntilGone = false; // postava musi dojit hned, na pozadi to nejde
            if (string.IsNullOrWhiteSpace(Then)) Then = null;
            if (string.IsNullOrWhiteSpace(Else)) Else = null;
            if (Points != null)
            {
                Points.RemoveAll(p => p == null);
                foreach (var p in Points) p.T = Math.Max(0, p.T);
            }
            return true;
        }
    }

    [DataContract]
    public class Macro : INotifyPropertyChanged
    {
        public const int MaxRepeat = 999999;

        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] private string _name;
        [DataMember(Name = "created")] public DateTime Created;
        /// <summary>Pocet opakovani, 0 = porad dokola.</summary>
        [DataMember(Name = "repeat")] public int Repeat;
        [DataMember(Name = "speed")] public double Speed;
        /// <summary>Pauza mezi opakovanimi v ms.</summary>
        [DataMember(Name = "rp", EmitDefaultValue = false)] public int RepeatPause;
        /// <summary>Vlastni klavesa, ktera makro prehraje odkudkoli.</summary>
        [DataMember(Name = "hk", EmitDefaultValue = false)] public HotkeyDef Hotkey;
        /// <summary>Program (nazev procesu bez .exe), do ktereho makro patri. Kdyz je vepredu jine okno, prehravani pocka. null = hraje kdekoli.</summary>
        [DataMember(Name = "win", EmitDefaultValue = false)] public string OnlyIn;
        [DataMember(Name = "actions")] public List<MacroAction> Actions;

        public Macro()
        {
            Repeat = 1;
            Init();
        }

        private void Init()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
            if (Created == default(DateTime)) Created = DateTime.Now;
            if (Repeat < 0) Repeat = 1;
            Repeat = Math.Min(Repeat, MaxRepeat);
            RepeatPause = Math.Max(0, RepeatPause);
            if (!(Speed > 0) || Speed > 100) Speed = 1.0;
            if (Actions == null) Actions = new List<MacroAction>();
            Actions.RemoveAll(a => a == null || !a.Normalize());
            if (string.IsNullOrWhiteSpace(_name)) _name = "Makro";
            if (Hotkey != null && Hotkey.Vk <= 0) Hotkey = null;
            if (string.IsNullOrWhiteSpace(OnlyIn)) OnlyIn = null;
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext ctx)
        {
            if (Repeat == 0 && Speed <= 0) Repeat = 1; // starsi / poskozeny soubor
            Init();
        }

        public string Name
        {
            get { return _name; }
            set { if (_name != value) { _name = value; OnChanged("Name"); } }
        }

        /// <summary>Jeden pruchod pri rychlosti 1x.</summary>
        public long TotalMs
        {
            get
            {
                long t = 0;
                foreach (var a in Actions) t += a.TotalMs;
                return t;
            }
        }

        /// <summary>Jeden pruchod pri nastavene rychlosti.</summary>
        public long PassMs { get { return (long)(TotalMs / Speed); } }

        /// <summary>Cele prehravani vcetne pauz mezi opakovanimi (jen pro konecny pocet opakovani).</summary>
        public long PlaybackMs
        {
            get { return PassMs * Math.Max(1, Repeat) + (long)RepeatPause * Math.Max(0, Repeat - 1); }
        }

        /// <summary>Ma kroky, ktere cekaji na obrazovku, takze delku prehravani nejde spocitat.</summary>
        public bool WaitsForScreen { get { return Actions.Exists(a => a.IsCondition && !a.Watch); } }

        public bool HasJumps { get { return Actions.Exists(a => a.Then != null || a.Else != null); } }

        /// <summary>Popisek vlastni klavesy do seznamu maker.</summary>
        public string HotkeyText { get { return Hotkey == null ? "" : Hotkey.ToString(); } }

        public string Summary
        {
            get
            {
                int n = Actions.Count;
                return n + " " + Fmt.Plural(n, "krok", "kroky", "kroků") + "   ·   " + Fmt.Ms(TotalMs);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnChanged(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }

        public void Refresh() { OnChanged(string.Empty); }

        public Macro CloneAs(string newName)
        {
            var m = new Macro();
            m.Name = newName;
            m.Repeat = Repeat;
            m.Speed = Speed;
            m.RepeatPause = RepeatPause;
            m.OnlyIn = OnlyIn;
            foreach (var a in Actions) m.Actions.Add(a.Clone());
            return m;
        }
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember(Name = "hideWindow")] public bool HideWindow;
        [DataMember(Name = "recordMoves")] public bool RecordMoves;
        /// <summary>Spojovat psani do kroku "Napsat text".</summary>
        [DataMember(Name = "mergeTyping")] public bool MergeTyping;
        [DataMember(Name = "hotkeysEnabled")] public bool HotkeysEnabled;
        [DataMember(Name = "closeToTray")] public bool CloseToTray;
        [DataMember(Name = "trayHintShown")] public bool TrayHintShown;
        [DataMember(Name = "recordKey")] public HotkeyDef RecordKey;
        [DataMember(Name = "playKey")] public HotkeyDef PlayKey;
        [DataMember(Name = "stopKey")] public HotkeyDef StopKey;
        [DataMember(Name = "hasPos")] public bool HasPosition;
        [DataMember(Name = "left")] public double Left;
        [DataMember(Name = "top")] public double Top;
        [DataMember(Name = "width")] public double Width;
        [DataMember(Name = "height")] public double Height;
        [DataMember(Name = "maximized")] public bool Maximized;

        public static HotkeyDef DefaultRecordKey { get { return new HotkeyDef(0x78, Mods.None); } }
        public static HotkeyDef DefaultPlayKey { get { return new HotkeyDef(0x79, Mods.None); } }
        public static HotkeyDef DefaultStopKey { get { return new HotkeyDef(0x1B, Mods.None); } }

        public AppSettings() { SetDefaults(); }

        /// <summary>Serializer konstruktor nevola – bez tohohle by chybejici volby byly vypnute.</summary>
        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx) { SetDefaults(); }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext ctx)
        {
            if (RecordKey == null || RecordKey.Vk <= 0) RecordKey = DefaultRecordKey;
            if (PlayKey == null || PlayKey.Vk <= 0) PlayKey = DefaultPlayKey;
            if (StopKey == null || StopKey.Vk <= 0) StopKey = DefaultStopKey;
        }

        private void SetDefaults()
        {
            HideWindow = true;
            RecordMoves = true;
            MergeTyping = true;
            HotkeysEnabled = true;
            RecordKey = DefaultRecordKey;
            PlayKey = DefaultPlayKey;
            StopKey = DefaultStopKey;
            Width = 1040;
            Height = 700;
        }
    }

    public static class Search
    {
        /// <summary>Hledani bez ohledu na velikost pismen a hacky/carky.</summary>
        public static bool Matches(string name, string query)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0) return true;
            return CultureInfo.InvariantCulture.CompareInfo.IndexOf(name ?? "", query,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        }
    }

    public static class Fmt
    {
        private static readonly CultureInfo Cz = new CultureInfo("cs-CZ");

        public static string Ms(long ms)
        {
            if (ms < 1000) return ms + " ms";
            if (ms < 60000) return (ms / 1000.0).ToString("0.##", Cz) + " s";
            long sec = (ms + 500) / 1000;
            if (sec < 3600) return (sec / 60) + " min " + (sec % 60) + " s";
            long min = (sec + 30) / 60;
            return (min / 60) + " h " + (min % 60) + " min";
        }

        public static string Plural(int n, string one, string few, string many)
        {
            if (n == 1) return one;
            if (n >= 2 && n <= 4) return few;
            return many;
        }
    }

    public static class KeyNames
    {
        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            { 0x08, "Backspace" }, { 0x09, "Tab" }, { 0x0D, "Enter" }, { 0x10, "Shift" }, { 0x11, "Ctrl" },
            { 0x12, "Alt" }, { 0x13, "Pause" }, { 0x14, "Caps Lock" }, { 0x1B, "Esc" }, { 0x20, "Mezerník" },
            { 0x21, "Page Up" }, { 0x22, "Page Down" }, { 0x23, "End" }, { 0x24, "Home" },
            { 0x25, "←" }, { 0x26, "↑" }, { 0x27, "→" }, { 0x28, "↓" }, { 0x2C, "Print Screen" },
            { 0x2D, "Insert" }, { 0x2E, "Delete" }, { 0x5B, "Win" }, { 0x5C, "Win (pravý)" }, { 0x5D, "Menu" },
            { 0x6A, "Num *" }, { 0x6B, "Num +" }, { 0x6D, "Num -" }, { 0x6E, "Num ," }, { 0x6F, "Num /" },
            { 0x90, "Num Lock" }, { 0x91, "Scroll Lock" },
            { 0xA0, "Shift" }, { 0xA1, "Shift (pravý)" }, { 0xA2, "Ctrl" }, { 0xA3, "Ctrl (pravý)" },
            { 0xA4, "Alt" }, { 0xA5, "AltGr" },
            { 0xAD, "Ztlumit" }, { 0xAE, "Hlasitost −" }, { 0xAF, "Hlasitost +" },
            { 0xB0, "Další skladba" }, { 0xB1, "Předchozí skladba" }, { 0xB2, "Stop" }, { 0xB3, "Přehrát/Pauza" }
        };

        public static string Name(int vk, int scan, bool ext)
        {
            string n;
            if (Names.TryGetValue(vk, out n)) return n;
            if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            int sc = scan != 0 ? scan : (int)Native.MapVirtualKey((uint)vk, 0);
            if (sc != 0)
            {
                var sb = new StringBuilder(64);
                int lp = (sc << 16) | (ext ? (1 << 24) : 0);
                if (Native.GetKeyNameText(lp, sb, sb.Capacity) > 0)
                {
                    string s = sb.ToString();
                    if (s.Length == 1) s = s.ToUpper(Cz());
                    return s;
                }
            }
            return "Klávesa 0x" + vk.ToString("X2");
        }

        private static CultureInfo Cz() { return new CultureInfo("cs-CZ"); }

        public static string Combo(Mods mods, int vk, int scan, bool ext)
        {
            var sb = new StringBuilder();
            if ((mods & Mods.Ctrl) != 0) sb.Append("Ctrl + ");
            if ((mods & Mods.Shift) != 0) sb.Append("Shift + ");
            if ((mods & Mods.Alt) != 0) sb.Append("Alt + ");
            if ((mods & Mods.Win) != 0) sb.Append("Win + ");
            sb.Append(Name(vk, scan, ext));
            return sb.ToString();
        }

        private static readonly HashSet<int> ExtendedVks = new HashSet<int>
        {
            0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E,
            0x5B, 0x5C, 0x5D, 0x6F, 0x90, 0xA3, 0xA5,
            0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3
        };

        public static bool IsExtended(int vk) { return ExtendedVks.Contains(vk); }

        public static int ScanFor(int vk) { return (int)Native.MapVirtualKey((uint)vk, 0); }

        public static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x5C ||
                   (vk >= 0xA0 && vk <= 0xA5);
        }
    }
}
