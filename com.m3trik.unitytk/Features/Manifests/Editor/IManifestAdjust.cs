using System.Collections.Generic;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// What a kit offers a person adjusting a row's placed parts in the open scene (the Manifest window's Adjust in
    /// Scene, <see cref="ManifestsActions.Spots"/>): the parts the row placed that a person may move, and the scene
    /// posed as the row's step finds it while they do. Optional beside <see cref="IManifestKit"/>: a kit without it
    /// offers nothing to adjust.
    /// </summary>
    public interface IManifestAdjust
    {
        /// <summary>
        /// The parts <paramref name="action"/> of <paramref name="step"/> placed that a person may move (a tool's working
        /// spot, an arrow): none where it placed none.
        /// </summary>
        /// <param name="scene">The delivery, in the open scene, its plan set.</param>
        /// <param name="step">The row's step.</param>
        /// <param name="action">The row.</param>
        /// <returns>The parts, each with the steps that share it.</returns>
        IReadOnlyList<ManifestSpot> Spots(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action);

        /// <summary>
        /// The open scene posed as <paramref name="step"/> finds it, <paramref name="action"/>'s take under way, held
        /// until disposed: nothing posed is saved, and disposing puts it back. Null where the kit poses nothing for it.
        /// </summary>
        /// <param name="scene">The delivery, in the open scene, its plan set.</param>
        /// <param name="step">The row's step.</param>
        /// <param name="action">The row.</param>
        /// <returns>The held pose.</returns>
        IManifestPose Pose(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action);
    }
}
