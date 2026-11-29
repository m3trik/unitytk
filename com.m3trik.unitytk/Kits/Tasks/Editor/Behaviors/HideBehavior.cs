using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary><c>hide</c>: the object goes as its step ends, fading over its <c>fade</c> (0: at once), built by its part <c>fade_out</c> (<see cref="FadeOutBehavior"/>).</summary>
    [TaskBehavior("hide", About = "The object fades away as its step ends (its fade: 0, at once).",
                  Settings = new[] { nameof(TaskSettings.fade), nameof(TaskSettings.fadeReturned) })]
    internal sealed class HideBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, "fade_out"));
        }
    }
}
