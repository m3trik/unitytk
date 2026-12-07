using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Shots
{
    /// <summary>
    /// Stretches of a clip as clips of their own: the same curves over each stretch, their keys and tangents as they were,
    /// and one at each end where the clip has none, on the curve.
    /// </summary>
    /// <remarks>
    /// Prior art: the Animation window copies keys, which leaves a stretch that starts between two without its value there;
    /// <see cref="AnimationClipSettings.startTime"/> and its stop play a part of a clip, and each copy would hold every key.
    /// </remarks>
    internal sealed class ClipCut
    {
        // How far a key may be from a stretch's end and be the key there, in seconds.
        const float Slack = 1e-4f;

        readonly AnimationClip _clip;
        readonly EditorCurveBinding[] _bindings;
        readonly AnimationCurve[] _curves;

        internal ClipCut(AnimationClip clip)
        {
            _clip = clip;
            _bindings = AnimationUtility.GetCurveBindings(clip);
            _curves = _bindings.Select(b => AnimationUtility.GetEditorCurve(clip, b)).ToArray();
        }

        /// <summary>The stretch of the clip from <paramref name="start"/> for <paramref name="length"/> seconds, as a clip named <paramref name="name"/>.</summary>
        internal AnimationClip Of(string name, float start, float length)
        {
            var cut = new AnimationClip { name = name, frameRate = _clip.frameRate, legacy = _clip.legacy, wrapMode = _clip.wrapMode };
            AnimationUtility.SetEditorCurves(cut, _bindings, _curves.Select(c => Stretch(c, start, length)).ToArray());
            return cut;
        }

        /// <summary>Whether two clips play the same: the same curves of the same values.</summary>
        internal static bool Same(AnimationClip one, AnimationClip other)
        {
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(one);
            return one.frameRate == other.frameRate && bindings.SequenceEqual(AnimationUtility.GetCurveBindings(other))
                   && bindings.All(b => AnimationUtility.GetEditorCurve(one, b).Equals(AnimationUtility.GetEditorCurve(other, b)));
        }

        static AnimationCurve Stretch(AnimationCurve curve, float start, float length)
        {
            Keyframe[] keys = curve.keys;
            float end = start + length;
            var cut = new List<Keyframe> { At(curve, keys, start, 0f) };
            for (int i = 0; i < keys.Length; i++)
            {
                Keyframe key = keys[i];
                if (key.time <= start + Slack || key.time >= end - Slack) continue;
                key.time -= start;
                if (i == 0) key.inTangent = 0f;  // the curve is flat before its first key and after its last
                if (i + 1 == keys.Length) key.outTangent = 0f;
                cut.Add(key);
            }
            cut.Add(At(curve, keys, end, length));
            return new AnimationCurve(cut.ToArray()) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
        }

        // The curve's key at time, put at to: its own, else one on the curve, whose slope leaves the stretches beside it as they were.
        static Keyframe At(AnimationCurve curve, Keyframe[] keys, float time, float to)
        {
            int before = -1;
            for (int i = 0; i < keys.Length && keys[i].time <= time + Slack; i++) before = i;
            if (before >= 0 && keys[before].time >= time - Slack)
            {
                Keyframe own = keys[before];
                own.time = to;
                return own;
            }
            float slope = before < 0 || before + 1 == keys.Length ? 0f : Slope(keys[before], keys[before + 1], time);
            return new Keyframe(to, curve.Evaluate(time), slope, slope);
        }

        // The slope at a time between two keys: of the cubic Unity draws between them, or infinite where the first is held.
        static float Slope(Keyframe a, Keyframe b, float time)
        {
            if (float.IsInfinity(a.outTangent) || float.IsInfinity(b.inTangent)) return float.PositiveInfinity;
            float span = b.time - a.time, u = (time - a.time) / span;
            return 6f * u * (u - 1f) * (a.value - b.value) / span + (3f * u * u - 4f * u + 1f) * a.outTangent + (3f * u * u - 2f * u) * b.inTangent;
        }
    }
}
