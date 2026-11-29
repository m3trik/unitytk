using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Interaction
{
    /// <summary>
    /// The open scene posed as a step finds it (<see cref="Interactions.PosedAt"/>: the clips before it played, the
    /// step's take under way) and held by Unity's animation preview until disposed: a save while it holds writes every
    /// part's rest, never the pose, and disposing puts back what it posed. A part nothing poses stays as a person
    /// moves it (a spot under a posed part, riding it). A part code poses (<see cref="Hold"/>: a tool drawn at its
    /// working spot) is held and put back the same way.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's Animation window previews a clip the same way (<c>AnimationMode</c>), and only one preview
    /// runs at a time: one already running (the Animation window's) is refused, never stopped.
    /// </remarks>
    public sealed class PosePreview : IDisposable
    {
        static readonly string[] Channels =
        {
            "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z",
        };

        readonly GameObject _root;
        readonly List<AnimationClip> _before;
        readonly AnimationClip _take;
        readonly Dictionary<Transform, Pose> _held = new Dictionary<Transform, Pose>();
        bool _open;

        PosePreview(GameObject root, IEnumerable<AnimationClip> before, AnimationClip take)
        {
            _root = root;
            _before = new List<AnimationClip>(before ?? Array.Empty<AnimationClip>());
            _take = take;
        }

        /// <summary>
        /// Pose <paramref name="root"/> as a step finds it, its <paramref name="take"/> <paramref name="seconds"/> in, and
        /// hold it.
        /// </summary>
        /// <param name="root">The delivery's root, its clips' animator root.</param>
        /// <param name="before">The clips played before the step, in order, each to its end.</param>
        /// <param name="take">The step's take under way; null: none.</param>
        /// <param name="seconds">How far into its motion, in seconds.</param>
        /// <returns>The held pose; dispose it to put the scene back.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Another preview is running (the Animation window's): stop it first.</exception>
        public static PosePreview Start(GameObject root, IEnumerable<AnimationClip> before, AnimationClip take, float seconds = 0f)
        {
            if (root == null) throw new ArgumentNullException(nameof(root), "name the delivery's root");
            if (AnimationMode.InAnimationMode())
                throw new InvalidOperationException("another animation preview is running (the Animation window's): stop it first");
            var preview = new PosePreview(root, before, take);
            preview.At(seconds);
            return preview;
        }

        /// <summary>Whether it holds the scene posed (not yet disposed).</summary>
        public bool Holding => _open && AnimationMode.InAnimationMode();

        /// <summary>The take's length in seconds; 0 without one.</summary>
        public float Length => _take != null ? _take.length : 0f;

        /// <summary>Pose the scene again with the take <paramref name="seconds"/> in; what <see cref="Hold"/> holds stays held.</summary>
        /// <param name="seconds">How far into the take's motion, in seconds.</param>
        public void At(float seconds)
        {
            if (_open) AnimationMode.StopAnimationMode();  // back to rest: the pose is measured from it
            var posed = new Dictionary<Transform, Pose>();
            var scale = new Dictionary<Transform, Vector3>();
            var rest = new Dictionary<Transform, (Vector3, Quaternion, Vector3)>();
            foreach (Transform part in _root.GetComponentsInChildren<Transform>(true))
                rest[part] = (part.localPosition, part.localRotation, part.localScale);
            using (Interactions.PosedAt(_root, _before, _take, seconds))
            {
                foreach (var kept in rest)
                {
                    Transform part = kept.Key;
                    if (part == null) continue;
                    var (position, rotation, size) = kept.Value;
                    if (part.localPosition == position && part.localRotation == rotation && part.localScale == size) continue;
                    posed[part] = new Pose(part.localPosition, part.localRotation);
                    scale[part] = part.localScale;
                }
            }
            AnimationMode.StartAnimationMode();
            _open = true;
            foreach (var each in posed)
            {
                Drive(each.Key);
                each.Key.localPosition = each.Value.position;
                each.Key.localRotation = each.Value.rotation;
                each.Key.localScale = scale[each.Key];
            }
            foreach (var each in _held)
            {
                Drive(each.Key);
                each.Key.SetPositionAndRotation(each.Value.position, each.Value.rotation);
            }
        }

        /// <summary>
        /// Hold <paramref name="part"/> at a world <paramref name="pose"/> while the preview runs (a tool drawn at its working
        /// spot), put back with the rest.
        /// </summary>
        /// <param name="part">A part of the open scene.</param>
        /// <param name="pose">Where it stands, in world space.</param>
        public void Hold(Transform part, Pose pose)
        {
            if (part == null || !_open) return;
            if (!_held.ContainsKey(part)) Drive(part);
            _held[part] = pose;
            part.SetPositionAndRotation(pose.position, pose.rotation);
        }

        /// <summary>
        /// Let <paramref name="part"/> move, turn and change size while the preview runs (a placard shown at a spot, sized as
        /// it is seen), each put back as the preview ends and never saved with the scene meanwhile, as a held part is.
        /// </summary>
        /// <param name="part">A part of the open scene.</param>
        public void Keep(Transform part)
        {
            if (part == null || !_open || _held.ContainsKey(part)) return;
            Drive(part);
            _held[part] = new Pose(part.position, part.rotation);
        }

        /// <summary>Put the scene back: every part posed or held stands at its rest again.</summary>
        public void Dispose()
        {
            if (!_open) return;
            _open = false;
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
        }

        // Have the preview put part's local transform back as it ends: its channels registered as driven.
        void Drive(Transform part)
        {
            Transform top = part;
            while (top.parent != null && top != _root.transform) top = top.parent;
            string path = AnimationUtility.CalculateTransformPath(part, top);
            foreach (string channel in Channels)
                AnimationMode.AddEditorCurveBinding(top.gameObject, EditorCurveBinding.FloatCurve(path, typeof(Transform), channel));
        }
    }
}
