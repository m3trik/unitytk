using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// Which twins a hierarchy's render effects can ask for, each once: per material,
    /// every state the effects over its renderers can combine to (a Fade's blend, a
    /// Highlight's glow, a track's emission, alone or together), in the order first met.
    /// The importer and <see cref="RenderEffectsActions.PrepareMaterials"/> make a
    /// template for each, so the runtime only instances them.
    /// </summary>
    internal static class TwinPlan
    {
        /// <summary>
        /// Every (material, state) the effects at or under <paramref name="root"/> can ask
        /// for: a renderer under a Fade or a Highlight (enabled or not: a clip may enable
        /// it), or wearing a material an <see cref="EmissionTrack"/> in its scope animates.
        /// None above an <see cref="EffectExempt"/> reaches past it.
        /// </summary>
        /// <param name="root">Where to look.</param>
        /// <param name="on">The Fade's and Highlight's states a node holds (<see cref="OwnStates"/> where null: its
        /// components; a dry run adds the ones it planned).</param>
        /// <param name="planned">The tracks a dry run planned, each the material it animates and where it is looked for.</param>
        internal static List<(Material material, TwinState state)> Needed(Transform root, Func<Transform, TwinState> on = null,
                                                                          IEnumerable<(Material material, Transform scope)> planned = null)
        {
            on = on ?? OwnStates;
            List<(Material material, Transform scope)> tracks = Tracks(root).ConvertAll(t => (t.material, RenderEffect.ScopeOf(t)));
            if (planned != null) tracks.AddRange(planned);
            var needed = new List<(Material, TwinState)>();
            var seen = new HashSet<(Material, TwinState)>();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Transform node = renderer.transform;
                TwinState over = Over(node, on);
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null) continue;
                    bool tracked = tracks.Exists(t => t.material == material && node.IsChildOf(t.scope));
                    TwinState all = over | (tracked ? TwinState.Emitting : 0);
                    for (int sub = (int)all; sub > 0; sub = (sub - 1) & (int)all)
                    {
                        TwinState state = MaterialWriter.Normalized((TwinState)sub);
                        if (seen.Add((material, state))) needed.Add((material, state));
                    }
                }
            }
            return needed;
        }

        /// <summary>
        /// The tracks in <paramref name="root"/>'s hierarchy whose scope meets it (holds it, or
        /// lies under it): those that may animate a material its renderers wear.
        /// </summary>
        internal static List<EmissionTrack> Tracks(Transform root)
        {
            var tracks = new List<EmissionTrack>();
            foreach (EmissionTrack track in root.root.GetComponentsInChildren<EmissionTrack>(true))
            {
                Transform scope = RenderEffect.ScopeOf(track);
                if (root.IsChildOf(scope) || scope.IsChildOf(root)) tracks.Add(track);
            }
            return tracks;
        }

        /// <summary>
        /// The states <paramref name="node"/>'s own effects give what is under it: a Fade's blend (shaped too where it, or a
        /// FadeTo of its, shapes its see-through), a Highlight's glow.
        /// </summary>
        internal static TwinState OwnStates(Transform node)
        {
            TwinState own = node.GetComponent<Highlight>() != null ? TwinState.Glowing : 0;
            Fade fade = node.GetComponent<Fade>();
            if (fade == null) return own;
            own |= TwinState.Blended;
            if (fade.Shaped) return own | TwinState.Shaped;
            foreach (FadeTo to in node.GetComponents<FadeTo>())
                if (to.Shaped) return own | TwinState.Shaped;
            return own;
        }

        // The states the effects at and above node give it (on: a node's own), up to an exemption, whose own still count.
        static TwinState Over(Transform node, Func<Transform, TwinState> on)
        {
            TwinState over = 0;
            for (Transform t = node; t != null; t = t.parent)
            {
                over |= on(t);
                if (EffectExempt.On(t)) break;
            }
            return over;
        }
    }
}
