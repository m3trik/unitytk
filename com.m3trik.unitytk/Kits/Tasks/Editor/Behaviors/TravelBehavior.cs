using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>travel</c>: the user is brought to a viewpoint (the one its <c>where</c> names, else one the kit places facing its
    /// target) as its step starts, or after Next (<c>when=end</c>), a ring marking where they stand while its <c>ring</c> span
    /// lasts; built by its parts <c>teleport</c> (<see cref="TeleportBehavior"/>) and <c>marker</c> (<see cref="MarkerBehavior"/>).
    /// One after Next whose ring shows in its step is, where the task says so (<see cref="TaskSettings.travelBySelect"/>, off by
    /// default: a ring is often out of sight), taken by selecting the ring (a <c>select</c> part on the viewpoint going where the
    /// step's Next goes), and Next is held back (the user, 2026-12-01).
    /// </summary>
    [TaskBehavior("travel", About = "The user is brought to a viewpoint as the step starts (or after Next), a ring showing where they will stand.",
                  Settings = new[] { nameof(TaskSettings.teleportWhen), nameof(TaskSettings.markerShow), nameof(TaskSettings.color),
                                     nameof(TaskSettings.travelBySelect) })]
    internal sealed class TravelBehavior : TaskBlock
    {
        // The step step's one way on goes to (its Next: the only row of it that offers a choice and says where it goes; the
        // sheet's next, the step after it); null where it has none, several (which one the ring stands for is never guessed),
        // or one that goes to no step (exit, restart, retry).
        static string WayOn(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            string on = null;
            int ways = 0;
            foreach (var each in step.actions ?? new List<SheetPlan.Shape.PlanAction>())
            {
                string to = each == null || each == row ? null : !string.IsNullOrEmpty(each.to) ? each.to : Blocks.Cell(each, "to");  // a block's, in its cells
                if (string.IsNullOrEmpty(to) || !TaskBehaviors.Traits(each).Offers) continue;
                ways++;
                on = to;
            }
            if (ways != 1 || plan?.steps == null) return null;
            int at = plan.steps.FindIndex(s => s.id == step.id);
            if (string.Equals(on, "next", System.StringComparison.OrdinalIgnoreCase))
                return at >= 0 && at + 1 < plan.steps.Count ? plan.steps[at + 1].id : null;
            return plan.steps.Exists(s => s.id == on) ? on : null;
        }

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
                // After Next, its ring shown here: the ring is what the user selects to be moved, going where Next goes.
                string on = end ? WayOn(row, step, plan) : null;
                if (on != null && !string.IsNullOrEmpty(where))
                {
                    var select = Blocks.Made(row, "select");
                    select.targets.Add(where);
                    select.to = on;
                    yield return new ManifestRow(step.id, select);
                }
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
