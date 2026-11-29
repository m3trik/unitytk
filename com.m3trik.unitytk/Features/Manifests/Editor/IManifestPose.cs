using System;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// The open scene posed as a row's step finds it, held while a person adjusts what the row placed
    /// (<see cref="IManifestAdjust.Pose"/>): nothing posed is saved, and disposing puts the scene back.
    /// </summary>
    public interface IManifestPose : IDisposable
    {
        /// <summary>The row's take, in seconds; 0 where it plays none.</summary>
        float Length { get; }

        /// <summary>Pose the row's take <paramref name="seconds"/> in (0: as it starts).</summary>
        /// <param name="seconds">How far into the take, in seconds.</param>
        void At(float seconds);

        /// <summary>Keep what follows a moved part in step with it (a tool drawn at its working spot): called as the person moves it.</summary>
        void Follow();
    }
}
