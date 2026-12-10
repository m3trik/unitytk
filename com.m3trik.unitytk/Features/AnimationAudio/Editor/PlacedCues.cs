using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>The sound cues' part in what a placed model is given (<see cref="PlacedRecords"/>).</summary>
    [Provides(typeof(IPlacedRecord))]
    internal sealed class PlacedCues : IPlacedRecord
    {
        /// <inheritdoc/>
        public string Key => UnitytkRecords.Audio;

        /// <inheritdoc/>
        public int Order => 1;

        /// <inheritdoc/>
        public bool Attach(GameObject model, OpContext ctx = null) => AnimationAudioActions.Attach(model, ctx);
    }
}
