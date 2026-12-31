using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using WindowRules = M3trik.Unitytk.Interaction.Interactions.WindowRules;

namespace M3trik.Unitytk.Interaction
{
    // What a clip moves under its root (Interactions.Moves), the holdables it lends and rests, and the scene posed
    // as clips leave it (Interactions.PosedAfter).
    internal static class ClipMotion
    {
        // What root's take players change in clip (an effect's value, a sound), by path from root: null where no object is.
        internal static List<(string path, float from, float until)> Changes(GameObject root, AnimationClip clip)
        {
            var changes = new List<TakeChange>();
            foreach (TakePlayer player in root.GetComponents<TakePlayer>()) player.Changes(clip, changes);
            return changes.ConvertAll(change => (change.node != null && change.node.IsChildOf(root.transform)
                                                     ? AnimationUtility.CalculateTransformPath(change.node, root.transform) : null,
                                                 change.from, change.until));
        }

        // The paths (from root, the animator's) clip moves or its take's effects change: a curve whose keys change. A take
        // that keys every node, most at the pose they hold, moves only those whose values change.
        internal static HashSet<string> Moving(GameObject root, AnimationClip clip)
        {
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (path, _, _) in Changes(root, clip))
                if (path != null) paths.Add(path);
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (paths.Contains(binding.path)) continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null) continue;
                Keyframe[] keys = curve.keys;
                for (int i = 1; i < keys.Length; i++)
                    if (Mathf.Abs(keys[i].value - keys[0].value) > MovedBy)
                    {
                        paths.Add(binding.path);
                        break;
                    }
            }
            return paths;
        }

        // How far a key's value must stand from the first for the curve to move anything.
        const float MovedBy = 1e-4f;

        // The parts clip keys by their transforms, by path from the animator's root, sorted: those it moves (a transform curve
        // whose keys change) and those it only holds (every transform curve of theirs keeps its first value).
        internal static (List<string> moves, List<string> holds) Parts(AnimationClip clip)
        {
            var keyed = new SortedSet<string>(StringComparer.Ordinal);
            var moving = new HashSet<string>(StringComparer.Ordinal);
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform)) continue;
                keyed.Add(binding.path);
                if (moving.Contains(binding.path)) continue;
                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
                Keyframe[] keys = curve == null ? Array.Empty<Keyframe>() : curve.keys;
                for (int i = 1; i < keys.Length; i++)
                    if (Mathf.Abs(keys[i].value - keys[0].value) > MovedBy)
                    {
                        moving.Add(binding.path);
                        break;
                    }
            }
            var moves = new List<string>();
            var holds = new List<string>();
            foreach (string path in keyed) (moving.Contains(path) ? moves : holds).Add(path);
            return (moves, holds);
        }

        internal static IDisposable PosedAfter(GameObject root, IEnumerable<AnimationClip> clips, WindowRules rules)
            => PosedAt(root, clips, null, 0f, rules);

        // PosedAfter's clips, then take (null: none) seconds into its window: what each moves, its lent tools left out.
        internal static IDisposable PosedAt(GameObject root, IEnumerable<AnimationClip> clips, AnimationClip take, float seconds, WindowRules rules)
        {
            if (root == null) throw new ArgumentNullException(nameof(root), "name the delivery's root");
            var posed = new Posed(root);
            var sampled = new List<AnimationClip>();
            foreach (AnimationClip clip in clips ?? Array.Empty<AnimationClip>())
                if (clip != null) sampled.Add(clip);
            // What the clips key beside transforms (a fade's alpha, a renderer's switch), kept first: sampling writes it, and
            // it goes back too. An object a clip swaps (a material, a sprite) it never writes.
            posed.KeepValues(root, take != null ? new List<AnimationClip>(sampled) { take } : sampled);
            // What the takes carry beside their motion, as a ClipPlayer plays them: each over those before.
            var playing = new List<PlayingTake>();
            foreach (AnimationClip clip in sampled) playing.Add(Sample(root, clip, null, rules, playing.Count));
            if (take != null) playing.Add(Sample(root, take, seconds, rules, playing.Count));
            posed.Play(root, playing);
            return posed;
        }

        // root posed as clip leaves it (at: that many seconds into its window instead), what it does not move put back; the
        // clip as it then plays, in layer.
        static PlayingTake Sample(GameObject root, AnimationClip clip, float? at, WindowRules rules, int layer)
        {
            HashSet<string> moving = Moving(root, clip);
            List<string> tools = Paths(root, Lends(root, clip));
            foreach (string own in tools)
                moving.RemoveWhere(path => path == own || path.StartsWith(own + "/", StringComparison.Ordinal));
            Vector2 window = ClipWindow.Of(clip, tools, rules, Changes(root, clip));
            var before = new Posed(root);
            float time = at.HasValue ? Mathf.Clamp(window.x + at.Value, window.x, window.y) : window.y;
            clip.SampleAnimation(root, time);
            before.RestoreExcept(root.transform, moving);
            PlayingTake take = PlayingTake.At(clip, time, 1f, layer, false);
            take.overlaid = true;
            return take;
        }

        internal static List<Transform> Moves(GameObject root, AnimationClip clip)
        {
            if (root == null) throw new ArgumentNullException(nameof(root), "name the delivery's root");
            if (clip == null) throw new ArgumentNullException(nameof(clip), "name a clip");
            var paths = new List<string>(Moving(root, clip));
            List<string> tools = Paths(root, Lends(root, clip));
            paths.RemoveAll(path => tools.Exists(own => path == own || path.StartsWith(own + "/", StringComparison.Ordinal)));
            paths.Sort((a, b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b));
            var kept = new List<string>();
            var moved = new List<Transform>();
            foreach (string path in paths)
            {
                if (kept.Exists(over => over.Length == 0 || path.StartsWith(over + "/", StringComparison.Ordinal))) continue;
                Transform part = path.Length == 0 ? root.transform : root.transform.Find(path);
                if (part == null) continue;
                kept.Add(path);
                moved.Add(part);
            }
            return moved;
        }

        // Every part's pose and switch under a root, put back on Dispose (or all but what clips moved).
        sealed class Posed : IDisposable
        {
            readonly List<(Transform part, Vector3 position, Quaternion rotation, Vector3 scale, bool active)> _parts =
                new List<(Transform, Vector3, Quaternion, Vector3, bool)>();

            // The component values the clips key, as they stood, whatever their type (an effect's opacity, a renderer's
            // switch: a yes or no): sampling a clip writes them as it writes a transform, so they go back with the parts.
            readonly List<(SerializedObject owner, string property, object value)> _values =
                new List<(SerializedObject, string, object)>();

            // A blend shape's weight, which a clip keys by the shape's name and no property of its skin holds under it.
            readonly List<(SkinnedMeshRenderer skin, int shape, float weight)> _shapes = new List<(SkinnedMeshRenderer, int, float)>();
            const string Shape = "blendShape.";

            internal void KeepValues(GameObject root, IEnumerable<AnimationClip> clips)
            {
                foreach (AnimationClip clip in clips)
                    foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                    {
                        if (binding.type == typeof(Transform) || binding.type == typeof(GameObject)) continue;
                        Transform part = binding.path.Length == 0 ? root.transform : root.transform.Find(binding.path);
                        Component owner = part != null ? part.GetComponent(binding.type) : null;
                        if (owner == null) continue;
                        if (owner is SkinnedMeshRenderer skin && binding.propertyName.StartsWith(Shape, StringComparison.Ordinal))
                        {
                            int shape = skin.sharedMesh != null ? skin.sharedMesh.GetBlendShapeIndex(binding.propertyName.Substring(Shape.Length)) : -1;
                            if (shape >= 0) _shapes.Add((skin, shape, skin.GetBlendShapeWeight(shape)));
                            continue;
                        }
                        var serialized = new SerializedObject(owner);
                        SerializedProperty property = serialized.FindProperty(binding.propertyName);
                        if (property != null) _values.Add((serialized, binding.propertyName, property.boxedValue));
                    }
            }

            internal Posed(GameObject root)
            {
                foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
                    _parts.Add((part, part.localPosition, part.localRotation, part.localScale, part.gameObject.activeSelf));
            }

            // Put back each part whose path from root a clip does not move.
            internal void RestoreExcept(Transform root, HashSet<string> moved)
            {
                foreach (var kept in _parts)
                    if (kept.part != null && !moved.Contains(AnimationUtility.CalculateTransformPath(kept.part, root))) Put(kept);
            }

            TakePlayer[] _players = Array.Empty<TakePlayer>();

            // Have root's take players show what the takes carry at playing, until Dispose.
            internal void Play(GameObject root, List<PlayingTake> playing)
            {
                _players = root.GetComponents<TakePlayer>();
                foreach (TakePlayer player in _players) player.Follow(playing);
            }

            public void Dispose()
            {
                foreach (TakePlayer player in _players)
                    if (player != null) player.Rest();
                foreach (var kept in _parts)
                    if (kept.part != null) Put(kept);
                foreach (var (owner, property, value) in _values)  // each kept before any clip sampled
                {
                    if (owner.targetObject == null) continue;
                    owner.Update();
                    owner.FindProperty(property).boxedValue = value;
                    owner.ApplyModifiedPropertiesWithoutUndo();
                }
                foreach (var (skin, shape, weight) in _shapes)
                    if (skin != null) skin.SetBlendShapeWeight(shape, weight);
            }

            static void Put((Transform part, Vector3 position, Quaternion rotation, Vector3 scale, bool active) kept)
            {
                kept.part.localPosition = kept.position;
                kept.part.localRotation = kept.rotation;
                kept.part.localScale = kept.scale;
                if (kept.part.gameObject.activeSelf != kept.active) kept.part.gameObject.SetActive(kept.active);
            }
        }

        // The highest part at or under target that clip moves (root: the animator's); null when it moves none.
        internal static Transform MovedUnder(GameObject root, AnimationClip clip, Transform target)
        {
            string own = AnimationUtility.CalculateTransformPath(target, root.transform);
            string best = null;
            foreach (string path in Moving(root, clip))
            {
                if (path != own && !(own.Length == 0 || path.StartsWith(own + "/", StringComparison.Ordinal))) continue;
                if (best == null || Depth(path) < Depth(best) || Depth(path) == Depth(best) && string.CompareOrdinal(path, best) < 0) best = path;
            }
            return best == null ? null : best.Length == 0 ? root.transform : root.transform.Find(best);
        }

        static int Depth(string path)
        {
            int depth = path.Length == 0 ? 0 : 1;
            foreach (char c in path) if (c == '/') depth++;
            return depth;
        }

        // Of lends, those clip keys no curve on (it moves their parts): their parts move from where they rest.
        internal static List<Holdable> Rests(GameObject root, AnimationClip clip, List<Holdable> lends)
        {
            var keyed = new HashSet<string>(StringComparer.Ordinal);
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip)) keyed.Add(binding.path);
            foreach (var (path, _, _) in Changes(root, clip))
                if (path != null) keyed.Add(path);
            var rests = new List<Holdable>();
            foreach (Holdable holdable in lends)
                if (!keyed.Contains(AnimationUtility.CalculateTransformPath(holdable.transform, root.transform))) rests.Add(holdable);
            return rests;
        }

        // The holdables under root that clip moves: a curve on it, or under it, whose keys change.
        internal static List<Holdable> Lends(GameObject root, AnimationClip clip)
        {
            HashSet<string> paths = Moving(root, clip);
            var lends = new List<Holdable>();
            foreach (Holdable holdable in root.GetComponentsInChildren<Holdable>(true))
            {
                string own = AnimationUtility.CalculateTransformPath(holdable.transform, root.transform);
                foreach (string path in paths)
                    if (path == own || path.StartsWith(own + "/", StringComparison.Ordinal))
                    {
                        lends.Add(holdable);
                        break;
                    }
            }
            return lends;
        }

        // Each holdable's path from root (the clip's root), as a clip's curves name it.
        internal static List<string> Paths(GameObject root, List<Holdable> holdables)
        {
            var paths = new List<string>();
            foreach (Holdable holdable in holdables)
                if (holdable != null) paths.Add(AnimationUtility.CalculateTransformPath(holdable.transform, root.transform));
            return paths;
        }
    }
}
