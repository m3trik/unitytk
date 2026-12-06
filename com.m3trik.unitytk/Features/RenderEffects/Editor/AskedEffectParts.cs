using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// <see cref="EffectParts"/> made through an action's context: each is asked for before it is made or given the
    /// record's settings, one that has them already is left alone, and a dry run plans them under the keys the other
    /// actions ask by, so <see cref="RenderEffectsActions.PrepareMaterials"/> counts them as made.
    /// </summary>
    internal sealed class AskedEffectParts : EffectParts
    {
        const string Action = "what its delivery animates";

        readonly OpContext _ctx;

        internal AskedEffectParts(OpContext ctx) => _ctx = ctx;

        /// <summary>Whether it asked for anything.</summary>
        internal bool Asked { get; private set; }

        /// <summary>The tracks a dry run planned.</summary>
        internal readonly List<(PlannedObject at, Material material)> planned = new List<(PlannedObject at, Material material)>();

        /// <inheritdoc/>
        internal override T On<T>(GameObject node, Action<T> fill = null)
        {
            T part = node.GetComponent<T>();
            if (part == null)
            {
                string key = OpContextEdits.Key(node, typeof(T));
                if (_ctx.Planned("create", key)) return null;
                Asked = true;
                return _ctx == null || _ctx.ShouldCreate(key, Action) ? Made(node, fill) : null;
            }
            if (fill == null) return Kept(part);
            string was = EditorJsonUtility.ToJson(part);
            fill(part);
            if (EditorJsonUtility.ToJson(part) == was) return Kept(part);
            EditorJsonUtility.FromJsonOverwrite(was, part);
            Asked = true;
            if (_ctx == null || _ctx.ShouldChange(part, "its delivery's settings"))
            {
                fill(part);
                _ctx.Edited(part);
            }
            return Kept(part);
        }

        /// <inheritdoc/>
        internal override EmissionTrack Track(Transform parent, string name, Material material, Action<EmissionTrack> fill)
        {
            Transform child = parent.Find(name);
            if (child != null) return On(child.gameObject, fill);
            var at = new PlannedObject(name, parent);
            Asked = true;
            if (_ctx != null && !_ctx.ShouldCreate(at.Path, Action))
            {
                planned.Add((at, material));
                return null;
            }
            child = new GameObject(name).transform;
            child.SetParent(parent, false);
            _ctx.Created(child.gameObject);
            return Made(child.gameObject, fill);
        }

        T Made<T>(GameObject node, Action<T> fill) where T : RenderEffect
        {
            T part = _ctx.AddComponent<T>(node);
            fill?.Invoke(part);
            _ctx.Edited(part);
            return Kept(part);
        }
    }
}
