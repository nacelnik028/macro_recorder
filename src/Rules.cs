using System;
using System.Collections.Generic;
using System.Linq;

namespace Makra
{
    /// <summary>Znacky v makru a odkazy na ne. Na velikosti pismen a mezerach kolem nezalezi.</summary>
    public static class Labels
    {
        public static bool Same(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Jmena znacek v poradi, kazde jednou.</summary>
        public static List<string> Names(IEnumerable<MacroAction> steps)
        {
            return steps.Where(a => a.IsLabel && !string.IsNullOrWhiteSpace(a.Text)).Select(a => a.Text.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Index kroku se znackou, -1 = neni.</summary>
        public static int Find(IList<MacroAction> steps, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return -1;
            for (int i = 0; i < steps.Count; i++)
                if (steps[i].IsLabel && Same(steps[i].Text, name)) return i;
            return -1;
        }

        private static bool IsAmbiguous(IEnumerable<MacroAction> steps, string name)
        {
            return steps.Count(a => a.IsLabel && Same(a.Text, name)) > 1;
        }

        /// <summary>Znacka se prejmenovala: vsechny skoky na ni se upravi. Vrati, kolik jich bylo.</summary>
        public static int Rename(IEnumerable<MacroAction> steps, string from, string to)
        {
            if (string.IsNullOrWhiteSpace(from)) return 0;
            int n = 0;
            foreach (var a in steps)
            {
                bool changed = false;
                if (a.Then != null && Same(a.Then, from)) { a.Then = to; changed = true; }
                if (a.Else != null && Same(a.Else, from)) { a.Else = to; changed = true; }
                if (!changed) continue;
                n++;
                a.Refresh();
            }
            return n;
        }

        /// <summary>Prvni krok, ktery nejde provest, a proc. null = vsechno je v poradku.</summary>
        public static string FirstProblem(IList<MacroAction> steps, out int index)
        {
            for (index = 0; index < steps.Count; index++)
            {
                var a = steps[index];
                if ((a.Kind == ActionKind.Jump || (a.IsCondition && a.Watch)) && string.IsNullOrWhiteSpace(a.Then))
                    return "není vybraná značka, na kterou se má skočit";
                foreach (string to in new[] { a.Then, a.Else })
                {
                    if (string.IsNullOrWhiteSpace(to)) continue;
                    if (Find(steps, to) < 0) return "značka „" + to.Trim() + "“ v makru není";
                    if (IsAmbiguous(steps, to)) return "značka „" + to.Trim() + "“ je v makru víckrát";
                }
                if (a.HasImage && ImagePattern.TryParse(a.Image) == null)
                    return a.Kind == ActionKind.Align ? "chybí obrázek, podle kterého se má srovnat poloha" : "chybí obrázek, na který se má čekat";
            }
            index = 0;
            return null;
        }
    }
}
