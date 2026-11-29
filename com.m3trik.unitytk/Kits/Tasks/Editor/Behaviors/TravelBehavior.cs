using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>travel</c>: the user is brought to a viewpoint (the one its <c>where</c> names, else one the kit places facing its
    /// target) as its step starts, or after Next (<c>when=end</c>), a ring marking where they stand while its <c>ring</c> span
    /// lasts; built by its parts <c>teleport</c> (<see cref="TeleportBehavior"/>) and <c>marker</c> (<see cref="MarkerBehavior"/>).
    /// </summary>
    [TaskBehavior("travel", About = "The user is brought to a viewpoint as the step starts (or after Next), a ring showing where they will stand.",
                  Settings = new[] { nameof(TaskSettings.teleportWhen), nameof(TaskSettings.markerShow), nameof(TaskSettings.color) })]
    internal sealed class TravelBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            string where = row.Field("where");
            string target = row.targets != null && row.targets.Count > 0 ? row.targets[0] : null;
            bool end = Blocks.Is(row, "when", "end");
            var go = Blocks.Kit(row, "teleport");
            if (string.IsNullOrEmpty(where))
            {
                go.targets = new List<string>();  // no viewpoint named: the kit places one, facing the target
                if (target != null) go.fields[TaskKit.Fields.Facing] = target;
            }
            else
            {
                go.targets = new List<string> { where };
                if (target != null) go.fields[TaskKit.Fields.Faces] = target;
            }
            if (end) go.settings[nameof(TaskSettings.teleportWhen)] = "End";
            if (row.targets != null && row.targets.Count > 1)  // the user faces one thing: which is never guessed
                go.issues.Add($"a travel faces one Target, not {row.targets.Count}: keep one, and write each other on a row of its own");
            var ring = Blocks.SpanEnd(row, step, plan, "ring");
            if (ring != null)  // a ring where they will stand, shown first, gone as its span ends
            {
                var shown = Blocks.Made(row, "marker");
                if (!string.IsNullOrEmpty(where)) shown.targets.Add(where);
                yield return new ManifestRow(step.id, shown, ManifestRow.At.Start);
            }
            yield return new ManifestRow(step.id, go, end ? ManifestRow.At.End : ManifestRow.At.Start);
            if (ring != null)
            {
                var gone = Blocks.Made(row, "marker", (nameof(TaskSettings.markerShow), "Hide"));
                if (!string.IsNullOrEmpty(where)) gone.targets.Add(where);
                yield return new ManifestRow(ring.Value.step, gone, Blocks.Ending(ring.Value.another));
            }
        }
    }
}
