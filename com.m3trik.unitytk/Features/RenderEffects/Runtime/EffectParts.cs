using System;
using System.Collections.Generic;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// How the components a <c>render_effects</c> record asks for are made (<see cref="DeliveredEffects"/>): found, or
    /// added at once, as an import and a runtime load do. The Editor's action asks its context for each.
    /// </summary>
    internal class EffectParts
    {
        /// <summary>The effects found or made, each once.</summary>
        internal readonly List<RenderEffect> effects = new List<RenderEffect>();

        /// <summary>The <typeparamref name="T"/> on <paramref name="node"/>, added where it has none, given its settings.</summary>
        /// <param name="node">The object it is on.</param>
        /// <param name="fill">What gives it the record's settings; null where the record has none.</param>
        /// <returns>It; null where it was only planned.</returns>
        internal virtual T On<T>(GameObject node, Action<T> fill = null) where T : RenderEffect
        {
            T part = node.GetComponent<T>();
            if (part == null) part = node.AddComponent<T>();
            fill?.Invoke(part);
            return Kept(part);
        }

        /// <summary>
        /// The track of <paramref name="material"/> on the child of <paramref name="parent"/> named
        /// <paramref name="name"/>, each made where missing.
        /// </summary>
        /// <param name="parent">The object above it.</param>
        /// <param name="name">The child's name.</param>
        /// <param name="material">The material it animates.</param>
        /// <param name="fill">What gives it the record's settings.</param>
        /// <returns>It; null where it was only planned.</returns>
        internal virtual EmissionTrack Track(Transform parent, string name, Material material, Action<EmissionTrack> fill)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                child = new GameObject(name).transform;
                child.SetParent(parent, false);
            }
            return On(child.gameObject, fill);
        }

        /// <summary><paramref name="part"/>, counted among the effects.</summary>
        protected T Kept<T>(T part) where T : RenderEffect
        {
            if (!effects.Contains(part)) effects.Add(part);
            return part;
        }
    }
}
