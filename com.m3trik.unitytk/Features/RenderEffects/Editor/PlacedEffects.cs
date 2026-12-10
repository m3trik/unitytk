using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>The render effects' part in what a placed model is given (<see cref="PlacedRecords"/>).</summary>
    [Provides(typeof(IPlacedRecord))]
    internal sealed class PlacedEffects : IPlacedRecord
    {
        /// <inheritdoc/>
        public string Key => UnitytkRecords.RenderEffects;

        /// <inheritdoc/>
        public int Order => 1;

        /// <inheritdoc/>
        public bool Attach(GameObject model, OpContext ctx = null) => RenderEffectsActions.Attach(model, ctx);
    }
}
