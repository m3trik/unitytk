using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>point</c>: a pointer shows where its row's target is (an arrow, the delivery's where its <c>where</c> names one, else
    /// one the kit makes and places, flat or solid as its <c>shape</c> says), built by its part <c>arrow</c>
    /// (<see cref="ArrowBehavior"/>).
    /// </summary>
    [TaskBehavior("point", Former = new[] { "indicate" }, NamesObjects = true,
                  About = "A pointer shows where the object is while its step runs: the arrow the delivery's where names, else one the kit makes, flat or solid.",
                  Settings = new[] { nameof(TaskSettings.size), nameof(TaskSettings.color), nameof(TaskSettings.shape), nameof(TaskSettings.arrowOutline),
                                     nameof(TaskSettings.arrowMerge), nameof(TaskSettings.cueWhen) })]
    internal sealed class PointBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            var arrow = Blocks.Kit(row, "arrow");
            string where = row.Field("where");
            if (!string.IsNullOrEmpty(where)) arrow.fields[TaskKit.Fields.Arrows] = new List<object> { where };  // where its tip rests
            yield return new ManifestRow(step.id, arrow);
        }
    }
}
