using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.Looks
{
    /// <summary>The look's part in what a placed model is given (<see cref="PlacedRecords"/>).</summary>
    [Provides(typeof(IPlacedRecord))]
    internal sealed class PlacedLook : IPlacedRecord
    {
        /// <inheritdoc/>
        public string Key => UnitytkRecords.Rendering;

        /// <inheritdoc/>
        public int Order => 1;

        /// <inheritdoc/>
        public bool Attach(GameObject model, OpContext ctx = null) => LooksActions.Attach(model, ctx);
    }
}
