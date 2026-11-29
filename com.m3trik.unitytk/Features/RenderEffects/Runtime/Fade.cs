using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// The opacity of every renderer under this object, as a <c>CanvasGroup</c>'s alpha
    /// is a UI subtree's: a Fade under another multiplies its parent's alpha. At 1 the
    /// renderers wear their materials as authored (opaque, sorted with the opaque pass,
    /// writing depth, casting shadows); below 1 each wears its material's blended twin,
    /// one per material shared by every renderer the root covers; at 0 they are hidden.
    /// Keyed in the Animation window (<see cref="alpha"/>), or by a delivery's
    /// <c>render_effects</c> record, whose <c>opacity</c> curves the import binds here.
    /// Its see-through may be shaped (<see cref="Shaped"/>): graded, its rim keeping more of its
    /// opacity than its middle (<see cref="rim"/>, <see cref="falloff"/>), so a door goes clear in
    /// the middle and stays framed, and drawn by its nearest surface alone (<see cref="inside"/> off),
    /// so its inner skin never shows through; a <see cref="FadeTo"/> sets them as it plays.
    /// </summary>
    /// <remarks>
    /// Prior art: <c>CanvasGroup.alpha</c>, the nesting and the name of the field; the
    /// pipelines' own blend switches (<see cref="M3trik.Unitytk.Kernel.IRenderPipelineHost.SetBlended"/>)
    /// make the twin, as their material inspectors do.
    /// </remarks>
    [AddComponentMenu("Rendering/Fade")]
    [DisallowMultipleComponent]
    public sealed class Fade : SubtreeEffect
    {
        [Tooltip("The opacity of the renderers under this object, 0 hidden to 1 as authored; " +
                 "multiplied by every Fade above it.")]
        [Range(0f, 1f)]
        public float alpha = 1f;

        /// <summary>How far in from its rim a shaped see-through's grade reaches, by default: half the way to its middle.</summary>
        public const float DefaultFalloff = 0.5f;

        [Tooltip("How much of the fade its rim takes: 1 an even fade; below 1 its rim keeps more of its opacity than " +
                 "its middle (0: all of it); above 1, less. A FadeTo sets it.")]
        [Min(0f)]
        public float rim = 1f;

        [Tooltip("How far in from its rim the grade reaches: a share of the way to its middle (1: the whole way).")]
        [Range(0f, 1f)]
        public float falloff = DefaultFalloff;

        [Tooltip("While see-through, show its surfaces behind its nearest (its inside); off: its nearest surface " +
                 "alone, its depth drawn first.")]
        public bool inside = true;

        /// <summary>Whether its see-through is shaped: graded (<see cref="rim"/> not 1), or its nearest surface alone.</summary>
        public bool Shaped => IsShaped(rim, inside);

        /// <summary>Whether a see-through of <paramref name="rim"/> and <paramref name="inside"/> is shaped (<see cref="Shaped"/>).</summary>
        public static bool IsShaped(float rim, bool inside) => !Mathf.Approximately(rim, 1f) || !inside;

        /// <summary>
        /// The share of the fade a rim takes (<see cref="rim"/>) so it shows <paramref name="edge"/> as its middle shows
        /// <paramref name="opacity"/>: 1 (an even fade) where <paramref name="edge"/> is below 0 or nothing fades.
        /// </summary>
        /// <param name="opacity">The middle's opacity, 0 to 1.</param>
        /// <param name="edge">The rim's opacity then, 0 to 1; below 0: as the middle's.</param>
        public static float RimFor(float opacity, float edge)
        {
            opacity = Mathf.Clamp01(opacity);
            if (edge < 0f || opacity >= 1f) return 1f;
            return (1f - Mathf.Clamp01(edge)) / (1f - opacity);
        }

        /// <summary>
        /// The opacity <paramref name="node"/> is shown at: the <see cref="alpha"/> of every enabled Fade at or above it,
        /// multiplied, none past an <see cref="EffectExempt"/> (as none writes past one); 1 under none.
        /// </summary>
        /// <param name="node">What is shown.</param>
        internal static float AlphaAt(Transform node)
        {
            float a = 1f;
            for (Transform t = node; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out Fade fade) && fade.Live) a *= Mathf.Clamp01(fade.alpha);
                if (EffectExempt.On(t)) break;
            }
            return a;
        }

        /// <summary>The opacity shown: <see cref="alpha"/> times that of every enabled Fade above it.</summary>
        public float EffectiveAlpha
        {
            get
            {
                float a = Mathf.Clamp01(alpha);
                for (Transform t = transform.parent; t != null; t = t.parent)
                {
                    Fade above = t.GetComponent<Fade>();
                    if (above != null && above.Live) a *= Mathf.Clamp01(above.alpha);
                }
                return a;
            }
        }
    }
}
