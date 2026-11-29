using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// A building block whose rows are built by its parts alone (a <c>button</c>'s pause, goto and exit): what the plan, the
    /// manifest and the sheet name, its rows read as written and built by the parts its <see cref="Expand"/> names
    /// (<see cref="Manifests.ManifestBehaviorAttribute.Of"/>). A row of it no expansion read says so, never builds by a guess.
    /// </summary>
    internal abstract class TaskBlock : IManifestBlock
    {
        /// <inheritdoc/>
        public abstract IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan);

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            yield return $"it names no part of its {action?.behavior}: read the sheet again (a row in cells names its block, which builds it)";
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx) { }
    }
}
