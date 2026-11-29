using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>list</c>: the placard shows a list of items, each checked off by a <c>check</c> row, until its <c>until</c> (by default
    /// <c>done</c>: through the step of its last check), built by its part <c>checklist</c> (<see cref="ChecklistBehavior"/>),
    /// which also takes it away.
    /// </summary>
    [TaskBehavior("list", NamesObjects = false, About = "The placard shows a list of items, each checked off by a check row, until its span ends.",
                  Settings = new[] { nameof(TaskSettings.checklistShow) })]
    internal sealed class ListBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, "checklist"));
            var end = Blocks.SpanEnd(row, step, plan, "until");
            if (end != null)
                yield return new ManifestRow(end.Value.step, Blocks.Made(row, "checklist", (nameof(TaskSettings.checklistShow), "Hide")), Blocks.Ending(end.Value.another));
        }
    }
}
