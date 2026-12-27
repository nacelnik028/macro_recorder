using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Makra
{
    public static class StepOps
    {
        /// <summary>
        /// Presune vybrane polozky pred misto <paramref name="target"/> (pocitano v puvodnim seznamu) a zachova jejich poradi.
        /// </summary>
        public static List<T> MoveTo<T>(IList<T> items, ICollection<int> selected, int target)
        {
            var before = new List<T>();
            var moved = new List<T>();
            var after = new List<T>();
            for (int i = 0; i < items.Count; i++)
            {
                if (selected.Contains(i)) moved.Add(items[i]);
                else if (i < target) before.Add(items[i]);
                else after.Add(items[i]);
            }
            before.AddRange(moved);
            before.AddRange(after);
            return before;
        }
    }

    /// <summary>Zpet a znovu pro kroky jednoho makra.</summary>
    public sealed class History
    {
        public const int Limit = 50;

        private readonly List<List<MacroAction>> _undo = new List<List<MacroAction>>();
        private readonly List<List<MacroAction>> _redo = new List<List<MacroAction>>();

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }

        /// <summary>Zavolat pred upravou se stavem, ke kteremu se ma jit vratit.</summary>
        public void Push(IEnumerable<MacroAction> before)
        {
            Add(_undo, before);
            _redo.Clear();
        }

        /// <summary>null = neni co vratit.</summary>
        public List<MacroAction> Undo(IEnumerable<MacroAction> current) { return Swap(_undo, _redo, current); }

        public List<MacroAction> Redo(IEnumerable<MacroAction> current) { return Swap(_redo, _undo, current); }

        private static List<MacroAction> Swap(List<List<MacroAction>> from, List<List<MacroAction>> to, IEnumerable<MacroAction> current)
        {
            if (from.Count == 0) return null;
            var result = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Add(to, current);
            return result;
        }

        private static void Add(List<List<MacroAction>> stack, IEnumerable<MacroAction> steps)
        {
            stack.Add(steps.Select(a => a.Clone()).ToList());
            if (stack.Count > Limit) stack.RemoveAt(0);
        }
    }

    /// <summary>Podoba kroku ve schrance Windows, takze jdou prenaset i mezi makry.</summary>
    public static class StepClipboard
    {
        public const string DataFormat = "Makra.Kroky";

        public static string Format(IEnumerable<MacroAction> steps)
        {
            using (var ms = new MemoryStream())
            {
                Storage.Serialize(ms, steps.ToList());
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        /// <summary>null = ve schrance nejsou kroky.</summary>
        public static List<MacroAction> Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                {
                    var list = Storage.Deserialize<List<MacroAction>>(ms);
                    if (list == null) return null;
                    list.RemoveAll(a => a == null || !a.Normalize());
                    return list.Count > 0 ? list : null;
                }
            }
            catch (System.Runtime.Serialization.SerializationException)
            {
                return null;
            }
        }
    }
}
