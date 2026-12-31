using System;
using System.Collections.Generic;
using System.Globalization;

namespace M3trik.Unitytk.Manifests
{
    // What a row of a word is, by its settings and cells, as pythontk's ManifestActions says it: the children it is
    // (children_of) and its chip (chip). A sheet's rows carry pythontk's chip in the plan; a row added here has none, so
    // the window says it by this, held to pythontk's own by the cases the contract writes (SheetWords.ChipCases).
    public static partial class SheetWords
    {
        /// <summary>
        /// The children of <paramref name="word"/> a row is (pythontk's <c>ManifestActions.children_of</c>): each child all of
        /// whose values the row has (a value the child leaves empty: any value there), less one another child that matches
        /// says more of, in the block's order. Empty for a row of the block as declared, or for a word that is none.
        /// </summary>
        /// <param name="word">The row's block.</param>
        /// <param name="settings">The row's settings, by the sheet's names.</param>
        /// <param name="cells">The row's cells (<c>label</c>, <c>to</c> ...).</param>
        public static List<SheetChild> ChildrenOf(string word, IDictionary<string, object> settings, IDictionary<string, object> cells)
        {
            var hits = new List<SheetChild>();
            SheetWord declared = Of(word ?? "");
            if (declared == null) return hits;
            Dictionary<string, string> given = Texts(settings), filled = Texts(cells);
            foreach (SheetChild child in declared.Children)
                if ((child.Settings.Count > 0 || child.Cells.Count > 0) && Has(given, child.Settings) && Has(filled, child.Cells))
                    hits.Add(child);
            return hits.FindAll(child => !hits.Exists(other => Keys(child).IsProperSubsetOf(Keys(other))));
        }

        /// <summary>
        /// A row as a chip says it (pythontk's <c>ManifestActions.chip</c>): its block, the take it plays where its Clip names
        /// one (a word that plays none, whose Clip only times its row, names none: <see cref="SheetWord.Take"/>), then each
        /// child its settings make, in the block's order and between commas, then the values of its key no cell says
        /// (<see cref="SheetWord.Distinct"/>: an object by its name, another by its setting's name and value; a child only a
        /// key's setting makes is said by that value), then its label and where it goes (<c>Use A01_1</c>, <c>Use A07 hold</c>,
        /// <c>Ghost opacity, framed</c>, <c>Point VALVE_BACK</c>, <c>Use B02_2 after B02_1</c>, <c>Button 'YES' → B05</c>).
        /// </summary>
        /// <param name="word">The row's block.</param>
        /// <param name="settings">The row's settings, by the sheet's names.</param>
        /// <param name="cells">The row's cells (<c>clip</c>, <c>label</c>, <c>to</c> ...).</param>
        public static string Chip(string word, IDictionary<string, object> settings, IDictionary<string, object> cells)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(word)) parts.Add(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(word.Replace('_', ' ')));
            Dictionary<string, string> filled = Texts(cells), given = Texts(settings);
            SheetWord declared = Of(word ?? "");
            if (filled.TryGetValue("clip", out string clip) && clip.Length > 0 && declared?.Take == true) parts.Add(clip);
            var keyed = new List<string>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (name, type) in declared?.Distinct ?? Array.Empty<(string, string)>())
            {
                if (type == "cell" || !given.TryGetValue(name, out string value) || value.Length == 0) continue;  // a cell says itself
                keys.Add(name);
                keyed.Add(type == "object" ? value : $"{name} {value}");
            }
            var named = ChildrenOf(word, settings, cells)
                        .FindAll(c => c.Settings.Count > 0 && !string.IsNullOrEmpty(c.Name) && !SaidByKey(c, keys)).ConvertAll(c => c.Name);
            if (named.Count > 0) parts.Add(string.Join(", ", named));
            parts.AddRange(keyed);
            if (filled.TryGetValue("label", out string label) && label.Length > 0) parts.Add($"'{label}'");
            if (filled.TryGetValue("to", out string to) && to.Length > 0) parts.Add("→ " + to);
            return string.Join(" ", parts);
        }

        /// <summary>
        /// A name in words, each with its first letter raised and the rest as written: <c>press_hold</c> as <c>Press Hold</c>,
        /// <c>debugTools</c> as <c>DebugTools</c>.
        /// </summary>
        /// <param name="name">A behavior's or a part's name; null or empty: empty.</param>
        public static string InWords(string name)
        {
            string[] words = (name ?? "").Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++) words[i] = char.ToUpper(words[i][0], CultureInfo.InvariantCulture) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        // Whether child is made only by key settings the row gives, each left the row's (point's "placed": where=): its
        // key's value says it.
        static bool SaidByKey(SheetChild child, HashSet<string> keys)
        {
            if (keys.Count == 0 || child.Settings.Count == 0) return false;
            foreach (var (key, value) in child.Settings)
                if (!keys.Contains(key) || !string.IsNullOrEmpty(value)) return false;
            return true;
        }

        // Each value as text, trimmed; a null left out.
        static Dictionary<string, string> Texts(IDictionary<string, object> values)
        {
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            if (values != null)
                foreach (var pair in values)
                    if (pair.Value != null) texts[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture).Trim();
            return texts;
        }

        // Whether the row gives every value wanted: any where it is empty, else the same (a number as the sheet writes it: 0, 0.0).
        static bool Has(Dictionary<string, string> given, IReadOnlyList<(string, string)> wanted)
        {
            foreach (var (key, value) in wanted)
            {
                if (!given.TryGetValue(key, out string own) || own.Length == 0) return false;
                if (!string.IsNullOrEmpty(value) && !Same(own, value)) return false;
            }
            return true;
        }

        static bool Same(string own, string value)
        {
            const NumberStyles number = NumberStyles.Float;
            if (double.TryParse(own, number, CultureInfo.InvariantCulture, out double a)
                && double.TryParse(value, number, CultureInfo.InvariantCulture, out double b)) return a == b;
            return string.Equals(own, value, StringComparison.OrdinalIgnoreCase);
        }

        // What a child sets: its settings and (apart) its cells.
        static HashSet<string> Keys(SheetChild child)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, _) in child.Settings) keys.Add(key);
            foreach (var (key, _) in child.Cells) keys.Add("cell:" + key);
            return keys;
        }
    }
}
