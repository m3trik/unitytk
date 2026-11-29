using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary><c>grab</c>: selecting the object puts it in the user's hand, built by its part <c>take</c> (<see cref="TakeBehavior"/>).</summary>
    [TaskBehavior("grab", About = "Selecting the object puts it in the user's hand.",
                  Settings = new[] { nameof(TaskSettings.heldPosition), nameof(TaskSettings.heldRotation) })]
    internal sealed class GrabBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, "take"));
        }
    }
}
