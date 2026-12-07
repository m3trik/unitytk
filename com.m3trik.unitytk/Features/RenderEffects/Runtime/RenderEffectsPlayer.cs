using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// Plays a model's render effects in time with the clips it plays, whatever plays them (<see cref="TakePlayer"/>):
    /// each <see cref="EffectCurve"/> sets its value, what a <see cref="Fade"/>, a <see cref="Highlight"/> or an
    /// <see cref="EmissionTrack"/> shows, or whether an object is there at all. It sits on the model's root, where the
    /// import of a delivery puts it. A value no playing clip states is at rest: as it was before one did.
    /// </summary>
    /// <remarks>
    /// <para>Clips mix as the Animator mixes their motion: weighed within a layer, with what is below for what is left of
    /// the weight, and each layer over the ones under it. A value is written only as it changes, so what a script sets in
    /// the meantime (a <see cref="FadeTo"/>, <see cref="EmissionTrack.SetState(string)"/>) stands until the take moves
    /// it.</para>
    /// <para><b>Visibility</b> switches the object itself, so its lights, its colliders and everything under it go with
    /// its renderers. Unity's own import of an FBX node's Visibility switches the renderers alone, at the same
    /// times.</para>
    /// <para>Prior art: curves bound to the components' fields in the imported clips, what this feature did before,
    /// retired: only Unity's own FBX importer lets its clips be changed. The curves are Unity's own
    /// <see cref="AnimationCurve"/>, so the inspector shows and edits them.</para>
    /// </remarks>
    [AddComponentMenu("Rendering/Render Effects Player")]
    [DefaultExecutionOrder(-100)]  // before the effects show their values, at the end of the same frame
    [DisallowMultipleComponent]
    public sealed class RenderEffectsPlayer : TakePlayer
    {
        [Tooltip("The curves the model was delivered with: written again by each import of it.")]
        public List<EffectCurve> curves = new List<EffectCurve>();

        // One value, and what is made of it this frame.
        sealed class Slot
        {
            public Component target;
            public EffectChannel channel;
            public bool driven;        // a clip stated it when last followed
            public float rest, shown;  // as it was before one did; as last written
            public bool met;           // this frame: a clip stated it,
            public float value;        // what it comes to, up to the layers laid,
            public float sum, weight;  // and what the layer being weighed adds
        }

        struct Part
        {
            public Slot slot;
            public AnimationCurve curve;
            public bool held;
        }

        readonly List<Slot> _slots = new List<Slot>();
        readonly List<RenderEffect> _under = new List<RenderEffect>();
        ClipLookup<List<Part>> _byClip;

        /// <inheritdoc/>
        public override void Follow(List<PlayingTake> playing)
        {
            if (_byClip == null) Read();
            for (int i = 0; i < _slots.Count; i++) _slots[i].met = false;
            for (int first = 0, next; first < playing.Count; first = next)
            {
                for (next = first; next < playing.Count && playing[next].layer == playing[first].layer; next++) Weigh(playing[next]);
                for (int i = first; i < next; i++) Lay(playing[i].clip);
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot slot = _slots[i];
                if (slot.target == null) continue;
                if (!slot.met)
                {
                    Free(slot);
                }
                else if (!slot.driven || slot.value != slot.shown)
                {
                    slot.driven = true;
                    slot.shown = slot.value;
                    Show(slot);
                }
            }
        }

        /// <inheritdoc/>
        public override void Rest()
        {
            // No object is switched while the one above it is being: what plays when the model is back does it.
            bool going = Application.isPlaying && !gameObject.activeInHierarchy;
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].target != null && !(going && _slots[i].channel == EffectChannel.Visibility)) Free(_slots[i]);
        }

        /// <inheritdoc/>
        public override void Refresh()
        {
            if (_byClip == null) return;
            Rest();
            _byClip = null;
        }

        /// <inheritdoc/>
        public override bool Plays(AnimationClip clip) => PartsOf(clip) != null;

        /// <inheritdoc/>
        public override void Changes(AnimationClip clip, List<TakeChange> into)
        {
            List<Part> parts = PartsOf(clip);
            if (parts == null) return;
            foreach (Part part in parts)
            {
                // An emission's is its material's, worn anywhere: no object of its own.
                Transform node = part.slot.target == null || part.slot.target is EmissionTrack ? null : part.slot.target.transform;
                Keyframe[] keys = part.curve.keys;
                for (int i = 1; i < keys.Length; i++)
                {
                    if (keys[i - 1].value == keys[i].value) continue;
                    bool jumps = float.IsInfinity(keys[i - 1].outTangent) || float.IsInfinity(keys[i].inTangent);
                    into.Add(new TakeChange { node = node, from = jumps ? keys[i].time : keys[i - 1].time, until = keys[i].time });
                }
            }
        }

        List<Part> PartsOf(AnimationClip clip)
        {
            if (_byClip == null) Read();
            return _byClip.Of(clip);
        }

        // What a clip states, added to its layer's.
        void Weigh(PlayingTake take)
        {
            List<Part> parts = _byClip.Of(take.clip);
            if (parts == null) return;
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                if (part.held && take.overlaid) continue;
                part.slot.sum += take.weight * part.curve.Evaluate(take.time);
                part.slot.weight += take.weight;
            }
        }

        // The layer's values, over what is below it.
        void Lay(AnimationClip clip)
        {
            List<Part> parts = _byClip.Of(clip);
            if (parts == null) return;
            for (int i = 0; i < parts.Count; i++)
            {
                Slot slot = parts[i].slot;
                if (slot.weight <= 0f || slot.target == null) continue;  // held, or laid with another clip of the layer
                if (!slot.met && !slot.driven) slot.rest = Get(slot);
                float below = slot.met ? slot.value : slot.rest;
                slot.value = slot.weight >= 1f ? slot.sum / slot.weight : slot.sum + (1f - slot.weight) * below;
                slot.met = true;
                slot.sum = slot.weight = 0f;
            }
        }

        // No clip states it any more: as it was, unless something else has set it since.
        static void Free(Slot slot)
        {
            if (!slot.driven) return;
            slot.driven = false;
            float now = Get(slot);
            bool ours = slot.channel == EffectChannel.Visibility ? now >= 0.5f == slot.shown >= 0.5f : now == slot.shown;
            if (ours && now != slot.rest) Set(slot, slot.rest);
        }

        void Show(Slot slot)
        {
            bool appears = slot.channel == EffectChannel.Visibility && slot.shown >= 0.5f && Get(slot) < 0.5f;
            Set(slot, slot.shown);
            if (!appears || !Application.isPlaying) return;
            // The effects under it show their values as it appears, not a frame later.
            slot.target.GetComponentsInChildren(_under);
            for (int i = 0; i < _under.Count; i++) _under[i].Apply();
            _under.Clear();
        }

        static float Get(Slot slot)
        {
            switch (slot.channel)
            {
                case EffectChannel.Visibility: return slot.target.gameObject.activeSelf ? 1f : 0f;
                case EffectChannel.Opacity: return ((Fade)slot.target).alpha;
                case EffectChannel.Highlight: return ((Highlight)slot.target).intensity;
                case EffectChannel.Emission: return ((EmissionTrack)slot.target).weight;
                case EffectChannel.TintRed: return ((EmissionTrack)slot.target).tint.r;
                case EffectChannel.TintGreen: return ((EmissionTrack)slot.target).tint.g;
                default: return ((EmissionTrack)slot.target).tint.b;
            }
        }

        static void Set(Slot slot, float value)
        {
            switch (slot.channel)
            {
                case EffectChannel.Visibility: slot.target.gameObject.SetActive(value >= 0.5f); break;
                case EffectChannel.Opacity: ((Fade)slot.target).alpha = value; break;
                case EffectChannel.Highlight: ((Highlight)slot.target).intensity = value; break;
                case EffectChannel.Emission: ((EmissionTrack)slot.target).weight = value; break;
                case EffectChannel.TintRed: ((EmissionTrack)slot.target).tint.r = value; break;
                case EffectChannel.TintGreen: ((EmissionTrack)slot.target).tint.g = value; break;
                default: ((EmissionTrack)slot.target).tint.b = value; break;
            }
        }

        // Whether a curve's target is one its channel changes: an object at or above the player's own, or what animates the
        // model, would switch off what plays it.
        bool Takes(EffectCurve each)
        {
            switch (each.channel)
            {
                case EffectChannel.Visibility: return each.target is Transform node && !transform.IsChildOf(node) && !Clock.AnimatesFrom(node);
                case EffectChannel.Opacity: return each.target is Fade;
                case EffectChannel.Highlight: return each.target is Highlight;
                default: return each.target is EmissionTrack;
            }
        }

        void Read()
        {
            _slots.Clear();
            _byClip = new ClipLookup<List<Part>>();
            var slots = new Dictionary<(Component, EffectChannel), Slot>();
            var clips = new Dictionary<AnimationClip, List<Part>>();
            foreach (EffectCurve each in curves)
            {
                if (each.clip == null || each.target == null || each.curve == null || each.curve.length == 0 || !Takes(each)) continue;
                if (!slots.TryGetValue((each.target, each.channel), out Slot slot))
                    _slots.Add(slots[(each.target, each.channel)] = slot = new Slot { target = each.target, channel = each.channel });
                if (!clips.TryGetValue(each.clip, out List<Part> parts))
                    _byClip.Keep(each.clip, clips[each.clip] = parts = new List<Part>());
                parts.Add(new Part { slot = slot, curve = each.curve, held = each.held });
            }
        }
    }
}
