using System;
using System.Collections.Generic;
using System.Reflection;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// What every block reads a row as written by (a sheet's word, its cells and its Settings by the sheet's names), and
    /// writes the rows of its parts with: the kit's names for what the sheet says, each part's own fields, a shown thing's span.
    /// </summary>
    internal static class Blocks
    {
        /// <summary>
        /// A copy of <paramref name="row"/>, built by <paramref name="part"/> (empty: its block's own builder): its settings the
        /// kit's, each sheet name <paramref name="renames"/> gives the kit's name for renamed, then only those
        /// <see cref="TaskSettings"/> holds (a sheet setting no field holds is its block's to read, as a field or a span);
        /// its fields, targets, issues and warnings a copy of its own.
        /// </summary>
        /// <param name="row">The row, as written.</param>
        /// <param name="part">The part that builds the copy.</param>
        /// <param name="renames">Each sheet setting the kit names otherwise: <c>("size", "ringSize")</c>.</param>
        internal static SheetPlan.Shape.PlanAction Kit(SheetPlan.Shape.PlanAction row, string part, params (string sheet, string kit)[] renames)
        {
            var settings = new Dictionary<string, object>(StringComparer.Ordinal);
            if (row.settings != null)
                foreach (var each in row.settings)
                {
                    string name = each.Key;
                    foreach (var (sheet, kit) in renames)
                        if (sheet == name)
                        {
                            name = kit;
                            break;
                        }
                    if (Holds(name)) settings[name] = each.Value;
                }
            return new SheetPlan.Shape.PlanAction
            {
                behavior = row.behavior, part = part ?? "", chip = row.chip, text = row.text, clip = row.clip, to = row.to,
                restart = row.restart, notes = row.notes, upstream = row.upstream,
                issues = row.issues == null ? new List<string>() : new List<string>(row.issues),
                warnings = row.warnings == null ? new List<string>() : new List<string>(row.warnings),
                targets = row.targets == null ? new List<string>() : new List<string>(row.targets),
                fields = row.fields == null ? new Dictionary<string, object>(StringComparer.Ordinal) : new Dictionary<string, object>(row.fields, StringComparer.Ordinal),
                settings = settings,
            };
        }

        /// <summary>A row of <paramref name="part"/> its block makes beside a row as written (a span's end, a pad it brings): no targets, no chip.</summary>
        /// <param name="row">The row as written it is made for.</param>
        /// <param name="part">The part that builds it.</param>
        /// <param name="settings">Its settings, by the kit's names.</param>
        internal static SheetPlan.Shape.PlanAction Made(SheetPlan.Shape.PlanAction row, string part, params (string name, string value)[] settings)
        {
            var own = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var (name, value) in settings) own[name] = value;
            return new SheetPlan.Shape.PlanAction
            {
                behavior = row.behavior, part = part ?? "", chip = "", text = row.text, targets = new List<string>(),
                fields = new Dictionary<string, object>(StringComparer.Ordinal), settings = own, issues = new List<string>(),
                upstream = new List<string>(), warnings = new List<string>(), notes = "",
            };
        }

        // Whether the kit's settings hold a setting named name.
        static bool Holds(string name) => !string.IsNullOrEmpty(name) && typeof(TaskSettings).GetField(name, BindingFlags.Public | BindingFlags.Instance) != null;

        /// <summary>The setting <paramref name="name"/> as <paramref name="row"/> writes it, else its word's declared default (<see cref="SheetWords"/>); empty for neither.</summary>
        /// <param name="row">A row as written.</param>
        /// <param name="name">A setting's name, as the sheet spells it.</param>
        internal static string Setting(SheetPlan.Shape.PlanAction row, string name)
        {
            if (row.settings != null && row.settings.TryGetValue(name, out object value) && value != null)
            {
                string written = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture).Trim();
                if (written.Length > 0) return written;
            }
            return SheetWords.Of(row.behavior)?.Default(name) ?? "";
        }

        /// <summary>
        /// <paramref name="row"/>'s cell <paramref name="name"/> as written (its <c>fields</c> entry: a To's <c>next</c>), else the
        /// plan's own field of that name (the step a To names); empty for neither.
        /// </summary>
        internal static string Cell(SheetPlan.Shape.PlanAction row, string name)
        {
            if (row.fields != null && row.fields.TryGetValue(name, out object value) && value is string written && written.Trim().Length > 0)
                return written.Trim();
            return (row.Field(name) ?? "").Trim();
        }

        /// <summary>The value <paramref name="row"/> writes for its setting <paramref name="name"/>; empty where it writes none.</summary>
        internal static string Written(SheetPlan.Shape.PlanAction row, string name)
            => row.settings != null && row.settings.TryGetValue(name, out object value) && value != null
                ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture).Trim() : "";

        /// <summary>
        /// The warning for a setting <paramref name="row"/> writes that the case it reads as does not take (a hold on a click):
        /// built without it, and said, as the sheet's check says a stray setting.
        /// </summary>
        /// <param name="row">The row as written.</param>
        /// <param name="name">The setting.</param>
        /// <param name="reads">The case the row reads as, in the sheet's words (<c>a use row with trigger=near</c>).</param>
        /// <param name="instead">What to write for what it seems to mean (<c>write trigger=hold</c>); empty: nothing.</param>
        internal static string Stray(SheetPlan.Shape.PlanAction row, string name, string reads, string instead = "")
            => $"Settings {name}={Written(row, name)}: {reads} takes no {name}, so it does nothing here: " +
               (instead.Length > 0 ? instead + ", or remove it" : "remove it, or leave it as a note in Notes");

        /// <summary>Whether <paramref name="row"/>'s setting <paramref name="name"/> is <paramref name="value"/>, in any case.</summary>
        internal static bool Is(SheetPlan.Shape.PlanAction row, string name, string value)
            => string.Equals(Setting(row, name), value, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Where the span of <paramref name="row"/>'s setting <paramref name="by"/> ends (<c>until</c>, or a travel's <c>ring</c>),
        /// as its row or its word says: as its own step ends (<c>step</c>), as the step a step's ID names starts, or for a word
        /// another completes (<c>done</c>), as the step after the step of its last completing row starts. Null for no span, a
        /// span to the task's end, or a step the plan lacks (the sheet's check says so).
        /// </summary>
        /// <param name="row">A row as written.</param>
        /// <param name="step">Its step.</param>
        /// <param name="plan">The plan.</param>
        /// <param name="by">The setting its span is.</param>
        /// <returns>The step its span ends in, and whether that is another step than its own.</returns>
        internal static (string step, bool another)? SpanEnd(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step,
                                                            SheetPlan.Shape.Payload plan, string by)
        {
            string span = Setting(row, by);
            if (span.Length == 0) return null;
            string at;
            if (string.Equals(span, "done", StringComparison.OrdinalIgnoreCase)) at = Done(row, step, plan);
            else if (string.Equals(span, "step", StringComparison.OrdinalIgnoreCase)) at = step.id;
            else at = span.ToUpperInvariant().Replace('.', '_');
            if (string.IsNullOrEmpty(at) || !plan.steps.Exists(s => s.id == at)) return null;
            return (at, at != step.id);
        }

        // The step a done span of row ends at: the one after the step of the last row of the word that completes it (its word's
        // DoneBy), up to the next row of its own word; null where there is none.
        static string Done(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            string by = SheetWords.Of(row.behavior)?.DoneBy ?? "";
            int s = plan.steps.IndexOf(step), last = -1;
            bool past = false;
            for (int i = Math.Max(0, s); i < plan.steps.Count; i++)
            {
                var actions = plan.steps[i].actions ?? new List<SheetPlan.Shape.PlanAction>();
                foreach (var other in actions)
                {
                    if (!past)
                    {
                        past = ReferenceEquals(other, row);
                        continue;
                    }
                    if (other.behavior == row.behavior) return last >= 0 && last < plan.steps.Count - 1 ? plan.steps[last + 1].id : null;
                    if (by.Length > 0 && other.behavior == by) last = i;
                }
            }
            return last >= 0 && last < plan.steps.Count - 1 ? plan.steps[last + 1].id : null;
        }

        /// <summary>Where a row that ends a span stands in the step it ends in: as it starts (another step's), or as it ends (its own).</summary>
        internal static ManifestRow.At Ending(bool another) => another ? ManifestRow.At.Start : ManifestRow.At.End;
    }
}
