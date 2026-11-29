using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// Gives its object's <see cref="Highlight"/> a look each time it is enabled (a sequence's step enabling it as
    /// it starts), and leaves it so: how it marks its parts (<see cref="halo"/>, <see cref="shape"/>, <see cref="ringSize"/>,
    /// <see cref="neutral"/>), its colour, and how many times it pulses (<see cref="pulseCount"/>, counted from then).
    /// A part highlighted in several steps has one Highlight; where the steps mark it differently (a ring as a tool
    /// is introduced, its own glow once the user knows it), each has a look, enabled by its own step.
    /// </summary>
    /// <remarks>
    /// Prior art: as <see cref="EmissionStateSwitch"/>'s, which names a track's state the same way. A second
    /// Highlight on the part was weighed and not adopted: the nearest Highlight above a renderer is the one it shows,
    /// so two on one object would each write the same renderers.
    /// </remarks>
    [AddComponentMenu("Rendering/Highlight Look")]
    [RequireComponent(typeof(Highlight))]
    public sealed class HighlightLook : MonoBehaviour
    {
        [Tooltip("Mark the part instead of glowing on it (the Highlight's halo).")]
        public bool halo;

        [Tooltip("The mark's shape where it marks: by size, a ring or an outline.")]
        public MarkShape shape;

        [Tooltip("The glow at intensity 1; its dim colour goes with it.")]
        [ColorUsage(false, true)]
        public Color color = Highlight.DefaultColor;

        [Tooltip("The ring's least diameter, in metres (the Highlight's ringSize): 0 hugs the part.")]
        [Min(0f)]
        public float ringSize;

        [Tooltip("Draw the part neutral while it glows on it (the Highlight's neutral).")]
        public bool neutral;

        [Tooltip("How many times it pulses from then, then it holds lit (the Highlight's pulseCount); -1: as long as it is on.")]
        [Min(-1f)]
        public int pulseCount = EffectRecipeDefaults.PulseCount;

        /// <summary>Give the Highlight its look now (what enabling it does).</summary>
        /// <returns>False where its object has no Highlight.</returns>
        public bool Apply()
        {
            var glow = GetComponent<Highlight>();
            if (glow == null) return false;
            glow.halo = halo;
            glow.shape = shape;
            glow.color = color;
            glow.colorDim = Highlight.DimOf(color);
            glow.ringSize = ringSize;
            glow.neutral = neutral;
            glow.pulseCount = pulseCount;
            glow.Restart();  // a new row's cue: its count from its step's start
            return true;
        }

        void OnEnable() => Apply();
    }
}
