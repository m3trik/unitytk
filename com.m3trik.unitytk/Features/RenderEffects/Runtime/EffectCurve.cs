using System;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>One effect's curve in one clip, as a <see cref="RenderEffectsPlayer"/> plays it.</summary>
    [Serializable]
    public struct EffectCurve
    {
        [Tooltip("The clip it plays in.")]
        public AnimationClip clip;

        [Tooltip("What it changes: a Fade, a Highlight or an Emission Track; for visibility, the object's own Transform.")]
        public Component target;

        [Tooltip("Which of its values.")]
        public EffectChannel channel;

        [Tooltip("The value, over the clip's seconds.")]
        public AnimationCurve curve;

        [Tooltip("The clip only holds what the take before it left: where clips are laid one over another in any order, " +
                 "it leaves the value as the others have it.")]
        public bool held;
    }
}
