using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.ArticulatedRig
{
    /// <summary>The articulated rigs' part in what a placed model is given (<see cref="PlacedRecords"/>).</summary>
    [Provides(typeof(IPlacedRecord))]
    internal sealed class PlacedRigs : IPlacedRecord
    {
        /// <inheritdoc/>
        public string Key => UnitytkRecords.Articulation;

        /// <inheritdoc/>
        public int Order => 1;

        /// <inheritdoc/>
        public bool Attach(GameObject model, OpContext ctx = null) => ArticulatedRigActions.Attach(model, ctx);
    }
}
