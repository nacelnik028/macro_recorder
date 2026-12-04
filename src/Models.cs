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
        Wait = 9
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
                       Kind == ActionKind.MouseUp || Kind == ActionKind.Wheel;
            }
        }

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
                }
                return "?";
            }
        }

        public string Detail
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
                    case ActionKind.Click:
                    case ActionKind.MouseDown:
                    case ActionKind.MouseUp:
                        return X + ", " + Y;
                    case ActionKind.Wheel:
                        {
                            int steps = Math.Max(1, Math.Abs(Delta) / 120);
                            return steps + "×   ·   " + X + ", " + Y;
                        }
                    case ActionKind.KeyPress:
                    case ActionKind.KeyDown:
                    case ActionKind.KeyUp:
                        return KeyNames.Combo(Modifiers, Vk, Scan, Ext);
                    case ActionKind.Text:
                        {
                            string t = (Text ?? "").Replace("\r", "").Replace("\n", " ⏎ ");
                            if (t.Length > 48) t = t.Substring(0, 47) + "…";
                            return "„" + t + "“";
                        }
                    case ActionKind.Wait:
                        return Fmt.Ms(Delay);
                }
                return "";
            }
        }

        public string DelayText
        {
            get { return Delay > 0 ? Fmt.Ms(Delay) : "–"; }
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

        /// <summary>Delka kroku vcetne pauzy pred nim (pri rychlosti 1x).</summary>
        public int TotalMs
        {
            get
            {
                int t = Delay;
                switch (Kind)
                {
                    case ActionKind.Move: t += MoveDuration; break;
                    case ActionKind.Click:
                    case ActionKind.KeyPress: t += Hold; break;
                    case ActionKind.Text: t += (Text ?? "").Length * TextCharDelay; break;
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
    }

    [DataContract]
    public class Macro : INotifyPropertyChanged
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] private string _name;
        [DataMember(Name = "created")] public DateTime Created;
        /// <summary>Pocet opakovani, 0 = porad dokola.</summary>
        [DataMember(Name = "repeat")] public int Repeat;
        [DataMember(Name = "speed")] public double Speed;
        [DataMember(Name = "actions")] public List<MacroAction> Actions;

        public Macro()
        {
            Init();
        }

        private void Init()
        {
            if (string.IsNullOrEmpty(Id)) Id = Guid.NewGuid().ToString("N");
            if (Created == default(DateTime)) Created = DateTime.Now;
            if (Repeat < 0) Repeat = 1;
            if (Speed <= 0) Speed = 1.0;
            if (Actions == null) Actions = new List<MacroAction>();
            if (_name == null) _name = "Makro";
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

        public int TotalMs
        {
            get
            {
                int t = 0;
                foreach (var a in Actions) t += a.TotalMs;
                return t;
            }
        }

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
            foreach (var a in Actions) m.Actions.Add(a.Clone());
            return m;
        }
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember(Name = "hideWindow")] public bool HideWindow = true;
        [DataMember(Name = "recordMoves")] public bool RecordMoves = true;
        [DataMember(Name = "hasPos")] public bool HasPosition;
        [DataMember(Name = "left")] public double Left;
        [DataMember(Name = "top")] public double Top;
        [DataMember(Name = "width")] public double Width = 1040;
        [DataMember(Name = "height")] public double Height = 680;
        [DataMember(Name = "maximized")] public bool Maximized;
    }

    public static class Fmt
    {
        private static readonly CultureInfo Cz = new CultureInfo("cs-CZ");

        public static string Ms(int ms)
        {
            if (ms < 1000) return ms + " ms";
            if (ms < 60000) return (ms / 1000.0).ToString("0.##", Cz) + " s";
            int min = ms / 60000;
            double sec = (ms % 60000) / 1000.0;
            return min + " min " + sec.ToString("0", Cz) + " s";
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
