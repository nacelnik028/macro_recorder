using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Makra
{
    /// <summary>Klavesova zkratka: klavesa + presna kombinace Ctrl/Shift/Alt/Win.</summary>
    [DataContract]
    public sealed class HotkeyDef
    {
        [DataMember(Name = "vk")] public int Vk;
        [DataMember(Name = "m", EmitDefaultValue = false)] public Mods Modifiers;

        public HotkeyDef(int vk, Mods modifiers) { Vk = vk; Modifiers = modifiers; }

        public bool Same(HotkeyDef o)
        {
            return o != null && o.Vk == Vk && o.Modifiers == Modifiers;
        }

        public override string ToString()
        {
            return KeyNames.Combo(Modifiers, Vk, 0, KeyNames.IsExtended(Vk));
        }
    }

    public static class HotkeyRules
    {
        // Backspace, Tab, Enter, mezernik, Page Up az sipky, Insert, Delete
        private static readonly HashSet<int> EditingKeys = new HashSet<int>
        {
            0x08, 0x09, 0x0D, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x1B
        };

        /// <summary>
        /// Vrati null, kdyz zkratka jde pouzit, jinak duvod. Zastaveni prehravani funguje jen behem prehravani,
        /// proto pro nej staci i samotna psaci klavesa.
        /// </summary>
        public static string Validate(HotkeyDef k, bool isStop)
        {
            if (k == null || k.Vk <= 0) return "Klikni do pole a stiskni klávesu.";
            if (KeyNames.IsModifier(k.Vk)) return "Samotný Ctrl, Shift, Alt ani Win jako zkratka nestačí.";
            if (isStop) return null;
            bool strong = (k.Modifiers & (Mods.Ctrl | Mods.Alt | Mods.Win)) != 0;
            if (!strong && IsTypingKey(k.Vk))
                return "Klávesu " + k + " potřebuješ k normální práci. Přidej k ní Ctrl, Alt nebo Win.";
            return null;
        }

        /// <summary>Klavesy, ktere by bez Ctrl/Alt/Win nesly pouzit k psani a upravam.</summary>
        private static bool IsTypingKey(int vk)
        {
            return EditingKeys.Contains(vk) || (vk >= 0x30 && vk <= 0x5A) || (vk >= 0x60 && vk <= 0x6F) ||
                   (vk >= 0xBA && vk <= 0xE4);
        }
    }

    public enum HotkeyKind { Record, Play, Stop, Macro }

    public sealed class HotkeyBinding
    {
        public readonly HotkeyKind Kind;
        public readonly HotkeyDef Key;
        public readonly string MacroId;

        public HotkeyBinding(HotkeyKind kind, HotkeyDef key, string macroId = null)
        {
            Kind = kind;
            Key = key;
            MacroId = macroId;
        }
    }

    /// <summary>
    /// Rozhoduje, ktere stisky jsou zkratky a ktere patri ostatnim programum.
    /// Vola se z vlakna s hookem, stav nastavuje UI.
    /// </summary>
    public sealed class HotkeyEngine
    {
        private readonly HashSet<int> _swallowed = new HashSet<int>();
        private volatile HotkeyBinding[] _bindings = new HotkeyBinding[0];

        /// <summary>Uzivatel muze globalni zkratky vypnout. Zastaveni prehravani funguje vzdy.</summary>
        public volatile bool Enabled = true;
        /// <summary>Otevreny dialog – klavesy patri jemu.</summary>
        public volatile bool Suspended;
        public volatile bool Playing;
        public volatile string PlayingMacroId;
        public volatile bool Recording;

        public void SetBindings(IEnumerable<HotkeyBinding> bindings)
        {
            _bindings = new List<HotkeyBinding>(bindings).ToArray();
        }

        /// <summary>true = klavesu dal nepoustet. fired = zkratka, ktera se prave spustila.</summary>
        public bool OnKey(int vk, bool down, Mods held, out HotkeyBinding fired)
        {
            fired = null;
            if (!down) return _swallowed.Remove(vk);
            if (_swallowed.Contains(vk)) return true; // automaticke opakovani drzene zkratky
            var hit = Find(vk, held);
            if (hit == null) return false;
            _swallowed.Add(vk);
            fired = hit;
            return true;
        }

        private HotkeyBinding Find(int vk, Mods held)
        {
            foreach (var b in _bindings)
            {
                if (b.Key == null || b.Key.Vk != vk) continue;
                bool exact = b.Key.Modifiers == held;
                if (Playing)
                {
                    // zastavit musi jit vzdy, i kdyz makro nebo uzivatel zrovna drzi treba Ctrl
                    bool stops = b.Kind == HotkeyKind.Stop || b.Kind == HotkeyKind.Play ||
                                 (b.Kind == HotkeyKind.Macro && b.MacroId == PlayingMacroId);
                    if (stops && (b.Key.Modifiers & held) == b.Key.Modifiers)
                        return new HotkeyBinding(HotkeyKind.Stop, b.Key);
                    continue;
                }
                if (b.Kind == HotkeyKind.Stop || Suspended || !exact) continue;
                if (Recording)
                {
                    // behem nahravani funguje jen jeho zastaveni, ostatni klavesy se nahraji
                    if (b.Kind == HotkeyKind.Record) return b;
                    continue;
                }
                if (Enabled) return b;
            }
            return null;
        }
    }
}
