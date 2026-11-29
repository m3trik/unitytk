using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using UnityEngine.Serialization;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// One named state of an <see cref="EmissionTrack"/>: the tint and weight
    /// <see cref="EmissionTrack.SetState"/> switches to.
    /// </summary>
    [Serializable]
    public struct EmissionState
    {
        [Tooltip("The state's name, as SetState names it.")]
        public string name;

        [Tooltip("The colour the emission colour (or map) is multiplied by in this state, linear RGB.")]
        [ColorUsage(false, true)]
        public Color tint;

        [Tooltip("The emission's weight in this state, 0 dark to 1.")]
        [Range(0f, 1f)]
        public float weight;
    }

    /// <summary>
    /// An animated emission on one <see cref="material"/>: <see cref="color"/> times
    /// <see cref="tint"/> times <see cref="strength"/> times <see cref="weight"/>, its map
    /// kept, on every renderer wearing it in this object's scope (the nearest Animator's
    /// hierarchy, else this hierarchy). While the emission differs from the material's
    /// own, those renderers wear its twin, one shared by all of them; where it equals the
    /// material's own, the shared original. A Fade or Highlight over one of them takes it
    /// into its own twin. A delivery's <c>render_effects</c> record names each material
    /// whose emission is animated, with its colour and strength: its <c>emission</c> curve,
    /// a weight from 0 to 1, is bound to <see cref="weight"/>, and its <c>tint_r</c>,
    /// <c>tint_g</c>, <c>tint_b</c> curves to <see cref="tint"/>, one track per material.
    /// Its named <see cref="states"/> (an indicator light's off, green, red...) switch by
    /// name at run time (<see cref="SetState"/>).
    /// </summary>
    /// <remarks>
    /// Prior art: glTF's animated <c>emissiveFactor</c> (<c>KHR_animation_pointer</c>, and
    /// <c>KHR_materials_emissive_strength</c> for a glow above 1), the open standard's
    /// animated emission, which colour times strength times weight states; a key on the
    /// material's own emission was weighed and not adopted: the Animator writes it through
    /// a property block.
    /// </remarks>
    [AddComponentMenu("Rendering/Emission Track")]
    [DisallowMultipleComponent]
    public sealed class EmissionTrack : RenderEffect
    {
        [Tooltip("The material whose emission this animates, on every renderer in scope wearing it.")]
        public Material material;

        [Tooltip("The emission's weight, 0 dark to 1 at its colour and strength.")]
        [Range(0f, 1f)]
        public float weight = 1f;

        [Tooltip("The emission's colour at weight 1.")]
        [ColorUsage(false, true)]
        public Color color = Color.white;

        [Tooltip("A multiplier of the colour: above 1 for a glow brighter than white.")]
        [Min(0f)]
        public float strength = 1f;

        [Tooltip("The colour the emission colour (or map) is multiplied by, linear RGB: white keeps the material's own.")]
        [ColorUsage(false, true)]
        public Color tint = Color.white;

        [Tooltip("Named states, a tint and a weight each: SetState switches to one.")]
        public List<EmissionState> states = new List<EmissionState>();

        [Tooltip("Seconds per flash of the state it shows, lit the first half and dark the second, from when SetState " +
                 "switched to it (a status light's flashing); 0: steady.")]
        [Min(0f)]
        [FormerlySerializedAs("blink")]
        public float flash;

        [Tooltip("How bright a flash is while lit, a multiple of the state's own light (1: as the state is).")]
        [Min(0f)]
        public float flashIntensity = 1f;

        // When the flashing began: its lit half first. Game time in play (a paused game holds it), real time in the editor.
        float _flashFrom;
        static float Clock => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        /// <summary>The emission shown now, linear RGB: colour times tint times strength times weight; flashing, its lit
        /// half at the flash's intensity and its second half dark.</summary>
        public Color Emission => EmissionAt(Clock - _flashFrom);

        /// <summary>
        /// The emission shown <paramref name="since"/> seconds after the state was switched to: colour times tint times
        /// strength times weight; flashing (<see cref="flash"/>), times <see cref="flashIntensity"/> in the first half of each
        /// cycle and black in the second.
        /// </summary>
        /// <param name="since">Seconds since its state was switched to.</param>
        internal Color EmissionAt(float since)
        {
            if (flash > 0f && Mathf.Repeat(since, flash) >= 0.5f * flash) return new Color(0f, 0f, 0f, 1f);
            float lit = flash > 0f ? Mathf.Max(0f, flashIntensity) : 1f;
            Color e = MaterialColor.Decode(color) * new Color(Mathf.Max(0f, tint.r), Mathf.Max(0f, tint.g), Mathf.Max(0f, tint.b), 1f)
                      * (Mathf.Max(0f, strength) * Mathf.Clamp01(weight) * lit);
            e.a = 1f;
            return e;
        }

        /// <summary>
        /// Switch to the state named <paramref name="stateName"/>: its tint and weight, shown
        /// from the next frame. An Animator playing this track's curves writes them over it.
        /// </summary>
        /// <returns>False, the track unchanged, for a name it has no state of (said).</returns>
        public bool SetState(string stateName) => SetState(stateName, 0f);

        /// <summary>
        /// Switch to the state named <paramref name="stateName"/>, flashing every <paramref name="flashSeconds"/> (lit the
        /// first half at <paramref name="intensity"/> times the state's light, dark the second, from now; 0: steady): a
        /// status light's "flashing red".
        /// </summary>
        /// <param name="stateName">One of its <see cref="states"/>.</param>
        /// <param name="flashSeconds">Seconds per flash; 0 or less: steady.</param>
        /// <param name="intensity">How bright a flash is while lit, a multiple of the state's light (1: as the state is).</param>
        /// <returns>False, the track unchanged, for a name it has no state of (said).</returns>
        public bool SetState(string stateName, float flashSeconds, float intensity = 1f)
        {
            foreach (EmissionState state in states)
            {
                if (!string.Equals(state.name, stateName, StringComparison.Ordinal)) continue;
                tint = state.tint;
                weight = Mathf.Clamp01(state.weight);
                flash = Mathf.Max(0f, flashSeconds);
                flashIntensity = Mathf.Max(0f, intensity);
                _flashFrom = Clock;
                return true;
            }
            EffectWriter.Warn($"'{name}' has no emission state '{stateName}'; it has " +
                              (states.Count > 0 ? string.Join(", ", states.ConvertAll(s => s.name)) : "none"));
            return false;
        }

        // The material its writer was scanned for: a change of it rescans.
        Material _scanned;

        /// <summary>
        /// Whether it is the track its material plays in its scope: the first enabled one there
        /// animating that material (a second is said once, and left out).
        /// </summary>
        internal bool Leads()
        {
            Transform scope = ScopeOf(this);
            foreach (EmissionTrack other in scope.GetComponentsInChildren<EmissionTrack>(true))
            {
                if (other == this) return true;
                if (other.Live && other.material == material && ScopeOf(other) == scope) return false;
            }
            return true;
        }

        internal override IEnumerable<RenderEffect> Writers()
        {
            yield return this;
            foreach (SubtreeEffect root in transform.root.GetComponentsInChildren<SubtreeEffect>(true))
                if (root.writer != null || SubtreeEffect.RootAbove(root.transform) == root)
                    yield return root;
        }

        internal override bool WriteNow()
        {
            bool rebuilt = dirty;
            if (dirty)
            {
                writer?.Release();
                writer = null;
                _scanned = material;
                if (Live && material != null)
                {
                    if (Leads())
                    {
                        writer = new EffectWriter();
                        writer.ScanTrack(this, ScopeOf(this));
                    }
                    else
                    {
                        EffectWriter.Warn($"'{name}' animates '{material.name}', which an Emission Track before it in its " +
                                          "scope animates already: only the first plays");
                    }
                }
                dirty = false;
            }
            return writer != null ? writer.Write() | rebuilt : rebuilt;
        }

        /// <summary>Unity's: an indicator (one with states) is drawn its glow while lit (<see cref="IndicatorGlow"/>).</summary>
        protected override void OnEnable()
        {
            base.OnEnable();
            ShowGlow();
        }

        /// <summary>Unity's: its glow is drawn no more, and its card is destroyed.</summary>
        protected override void OnDisable()
        {
            HideGlow();
            base.OnDisable();
        }

        /// <summary>Its glow while it is switched on; null while it is off.</summary>
        internal IndicatorGlow Glow { get; private set; }

        // What switching it on and off does to its glow (an Edit Mode test, which is sent neither, calls them itself).
        internal void ShowGlow()
        {
            if (Glow == null) Glow = new IndicatorGlow(this);
        }

        internal void HideGlow()
        {
            if (Glow == null) return;
            Glow.Dispose();
            Glow = null;
        }

        internal override void Touch()
        {
            dirty = true;
            foreach (SubtreeEffect root in transform.root.GetComponentsInChildren<SubtreeEffect>(true))
                root.dirty = true;
            // Another track may lead its material now, or no longer.
            foreach (EmissionTrack other in transform.root.GetComponentsInChildren<EmissionTrack>(true))
                other.dirty = true;
        }

#if UNITY_EDITOR
        /// <summary>Unity's: another material is another scan.</summary>
        protected override void OnValidate()
        {
            base.OnValidate();
            if (material != _scanned) Touch();
        }
#endif
    }
}
