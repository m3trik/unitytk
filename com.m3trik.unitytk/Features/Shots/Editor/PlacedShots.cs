using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.Shots
{
    /// <summary>The shots' part in what a placed model is given (<see cref="PlacedRecords"/>).</summary>
    [Provides(typeof(IPlacedRecord))]
    internal sealed class PlacedShots : IPlacedRecord
    {
        /// <inheritdoc/>
        public string Key => UnitytkRecords.Animation;

        /// <inheritdoc/>
        public int Order => 0;

        /// <inheritdoc/>
        public bool Attach(GameObject model, OpContext ctx = null) => ShotsActions.Attach(model, ctx);
    }
}
