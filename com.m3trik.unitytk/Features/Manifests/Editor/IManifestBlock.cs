using System.Collections.Generic;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// A building block's builder: what a row written in cells (a sheet's word, its cells and its Settings as written:
    /// pythontk's <c>ManifestActions</c>) is built as, the rows of its kit's parts (<see cref="ManifestBehaviorAttribute.Of"/>)
    /// or its own, each in a step and where it stands there: a picture shown in its step and gone as the step its
    /// <c>until</c> names starts, a button's choice by its To. The manifest expands every row of a block once, after its own
    /// edits and before any row is assessed or built (<see cref="ManifestsActions.Effective"/>): what a person sees and
    /// edits is the row as the sheet writes it, what is built is what its block makes of it.
    /// </summary>
    public interface IManifestBlock : IManifestBehavior
    {
        /// <summary>
        /// The rows <paramref name="row"/>, a row of this block as written, is built as: each the part that builds it (its
        /// <c>part</c>; empty: this block's own <see cref="IManifestBehavior.Apply"/>) in a step of <paramref name="plan"/>.
        /// A value of the row it does not read is passed on as it is, so a row a sentence's reading named the kit's way
        /// builds as it did.
        /// </summary>
        /// <param name="row">The row, as written.</param>
        /// <param name="step">Its step.</param>
        /// <param name="plan">The plan it is in (a span's end, a row of its step it pairs with).</param>
        IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan);
    }
}
