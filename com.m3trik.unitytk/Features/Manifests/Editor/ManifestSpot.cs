using System;
using System.Collections.Generic;
using UnityEngine;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// A part a row placed that a person may move in the open scene (<see cref="IManifestAdjust.Spots"/>): a tool's
    /// working spot, an arrow. Moved, it is an adjustment the manifest keeps (its kit's <see cref="IManifestKit.Keep"/>).
    /// </summary>
    public sealed class ManifestSpot
    {
        /// <summary>A part that <paramref name="steps"/> use.</summary>
        /// <param name="part">What a person moves.</param>
        /// <param name="label">What it is, in a few words.</param>
        /// <param name="steps">The steps that use it: more than one where it is one spot for them all.</param>
        /// <exception cref="ArgumentNullException"><paramref name="part"/> is null.</exception>
        public ManifestSpot(Transform part, string label, IReadOnlyList<string> steps)
        {
            Part = part != null ? part : throw new ArgumentNullException(nameof(part), "name the part a person moves");
            Label = label ?? part.name;
            Steps = steps ?? Array.Empty<string>();
        }

        /// <summary>What a person moves.</summary>
        public Transform Part { get; }

        /// <summary>What it is, in a few words.</summary>
        public string Label { get; }

        /// <summary>The steps that use it: more than one where it is one spot for them all.</summary>
        public IReadOnlyList<string> Steps { get; }
    }
}
