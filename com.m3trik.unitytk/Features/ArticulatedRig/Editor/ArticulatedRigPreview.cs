using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.ArticulatedRig
{
    /// <summary>
    /// The one keeper of what articulated rigs show outside play mode, where a rig gets no LateUpdate. Each inspector that
    /// shows one (<see cref="Open"/>: the rig's, or one of its joints') hands it here, and while any of them is open the
    /// rig is drawn posed: as a camera starts, the parts its values move off their rest are posed, and once it has drawn
    /// each stands where its scene holds it (the kernel's <see cref="FrameOverlay"/>). So nothing a preview posed can be
    /// saved, copied or undone; the values stay, and pose the rig in play. A part the person moves while it is drawn posed
    /// (the Move tool, an undo, a script) is theirs: it is drawn where they put it, until a value or the shape of its
    /// joint, or of one above it, moves again (Capture Rest From Transform makes the move the joint's rest).
    /// A rig that follows its animation is left to it (the Animation window and Timeline pose its parts), as is any part
    /// the Animation window animates; a rig disabled, deactivated, or in a prefab or model asset shows nothing (open the
    /// prefab, or place it in a scene). A world-space Canvas on a posed part, and an object a constraint ties to one, are
    /// drawn where the scene holds them: Unity places both in its player loop, between frames, and nothing asked of them as
    /// a camera starts moves what is drawn.
    /// </summary>
    /// <remarks>
    /// The registry the C# rules allow is where a rig's parts stood, while one of its inspectors is open: empty after every
    /// domain reload (Unity opens its inspectors again after).
    ///
    /// Prior art: <c>[ExecuteAlways]</c> would run the rig's LateUpdate in edit mode in every open scene, posing rigs no
    /// inspector shows and writing their poses into saved scenes, so it was not taken. <c>AnimationMode</c> is Unity's own
    /// preview that reverts what it changed, but it is one mode the Animation window and Timeline drive: an inspector
    /// starting or stopping it would end their preview, or have their recording key the preview's pose. So this keeper
    /// stands aside where that mode animates a part.
    /// </remarks>
    internal static class ArticulatedRigPreview
    {
        /// <summary>Where a part stood when its joint's values or shape, or those above it, last moved: moved since, it is the person's.</summary>
        struct Stood
        {
            public int signature;
            public (Vector3, Quaternion) pose;
        }

        // Before what reads where a part stands: a shadow cast on it, an effect shaped by its place.
        static readonly FrameOverlay _overlay = new FrameOverlay(PutOn, order: -20);
        static readonly Dictionary<ArticulatedRig, Dictionary<ArticulatedJoint, Stood>> _stood
            = new Dictionary<ArticulatedRig, Dictionary<ArticulatedJoint, Stood>>();
        static readonly List<Transform> _posed = new List<Transform>();  // the parts one rig has posed, as it is
        static readonly List<Renderer> _renderers = new List<Renderer>();
        // The skins each inspected rig's parts carry, found once and again as the hierarchy changes.
        static readonly Dictionary<ArticulatedRig, List<SkinnedMeshRenderer>> _skins = new Dictionary<ArticulatedRig, List<SkinnedMeshRenderer>>();

        static ArticulatedRigPreview() => EditorApplication.hierarchyChanged += _skins.Clear;

        /// <summary><paramref name="inspector"/> opened: its rigs show while any inspector of theirs is open.</summary>
        internal static void Open(UnityEditor.Editor inspector)
        {
            _skins.Clear();  // its joints or a skin's bones may have changed, which is no change of the hierarchy
            _overlay.Open(inspector);
        }

        /// <summary><paramref name="inspector"/> closed: every rig no other open inspector shows is drawn as it stands.</summary>
        internal static void Close(UnityEditor.Editor inspector)
        {
            _overlay.Close(inspector);
            HashSet<ArticulatedRig> inspected = Inspected();
            foreach (ArticulatedRig rig in new List<ArticulatedRig>(_stood.Keys))
                if (!inspected.Contains(rig)) _stood.Remove(rig);
            _skins.Clear();
        }

        // The rigs an open inspector shows now: those it inspects, or whose joints it does.
        static HashSet<ArticulatedRig> Inspected()
        {
            var rigs = new HashSet<ArticulatedRig>();
            foreach (Object o in _overlay.Inspected)
            {
                ArticulatedRig rig = o is ArticulatedRig itself ? itself : ArticulatedJointEditor.RigOf(o as ArticulatedJoint);
                if (rig != null) rigs.Add(rig);
            }
            return rigs;
        }

        static void PutOn()
        {
            foreach (ArticulatedRig rig in Inspected())
            {
                _posed.Clear();
                Pose(rig);
                if (_posed.Count == 0) continue;
                foreach (Transform part in _posed)
                {
                    part.GetComponentsInChildren(_renderers);
                    foreach (Renderer renderer in _renderers)
                        if (!(renderer is SkinnedMeshRenderer)) _overlay.Cover(renderer);
                }
                foreach (SkinnedMeshRenderer skin in Skins(rig))
                    if (skin != null) _overlay.Cover(skin);
            }
        }

        // The skins that follow a part of rig's or what it carries: one may hang anywhere in the scene, whichever bones it follows.
        static List<SkinnedMeshRenderer> Skins(ArticulatedRig rig)
        {
            if (_skins.TryGetValue(rig, out List<SkinnedMeshRenderer> skins)) return skins;
            var carried = new HashSet<Transform>();
            foreach (ArticulatedJoint joint in rig.joints) carried.UnionWith(joint.GetComponentsInChildren<Transform>(true));
            skins = OpenScenes.All<SkinnedMeshRenderer>().FindAll(skin => carried.Contains(skin.transform) || carried.Contains(skin.rootBone) || carried.Overlaps(skin.bones));
            return _skins[rig] = skins;
        }

        // The parts a value moves, posed; the rest left as they stand.
        static void Pose(ArticulatedRig rig)
        {
            if (!rig.enabled || !rig.gameObject.activeInHierarchy || !OpenScenes.Holds(rig) || rig.followAnimation || !rig.IsValid) return;
            if (!_stood.TryGetValue(rig, out Dictionary<ArticulatedJoint, Stood> stood))
                _stood[rig] = stood = new Dictionary<ArticulatedJoint, Stood>();
            int count = rig.joints.Count;
            var moving = new bool[count];  // the part moves off where it stands at rest, posed or carried
            var leave = new bool[count];
            for (int j = 0; j < count; j++)
            {
                ArticulatedJoint joint = rig.joints[j];
                Transform part = joint.transform;
                Vector3 position = part.localPosition;
                Quaternion rotation = part.localRotation;
                int signature = Signature(joint);
                if (!stood.TryGetValue(joint, out Stood was) || was.signature != signature)
                    stood[joint] = was = new Stood { signature = signature, pose = (position, rotation) };
                bool theirs = !was.pose.Equals((position, rotation));
                int above = rig.IndexOf(joint.parent);
                bool carried = above >= 0 && above < j && moving[above];
                moving[j] = !theirs && (OffRest(joint) || carried);
                // Posed where a value of its own moves it, or (off the chain) where the joints above do; a nested part is
                // carried by its scene parent.
                bool posed = moving[j] && !Animated(part) && (OffRest(joint) || !ArticulatedRig.Nested(joint));
                leave[j] = !posed;
                if (posed) _posed.Add(part);
            }
            foreach (Transform part in _posed) _overlay.Keep(part);
            rig.ApplyNow(leave);
        }

        // Whether a value of joint's moves it off its rest.
        static bool OffRest(ArticulatedJoint joint)
        {
            foreach (ArticulatedJoint.Channel c in joint.channels)
                if (c != null && joint.GetValue(c.axis) != 0f) return true;
            return false;
        }

        // What a part the person moved waits on: the values and shape of its joint and those above it.
        static int Signature(ArticulatedJoint joint)
        {
            unchecked
            {
                int v = 17;
                for (int up = 0; joint != null && up < 64; joint = joint.parent, up++)
                {
                    v = v * 31 + joint.Version;
                    v = v * 31 + joint.rx.GetHashCode();
                    v = v * 31 + joint.ry.GetHashCode();
                    v = v * 31 + joint.rz.GetHashCode();
                    v = v * 31 + joint.tx.GetHashCode();
                    v = v * 31 + joint.ty.GetHashCode();
                    v = v * 31 + joint.tz.GetHashCode();
                }
                return v;
            }
        }

        // A part the Animation window (or Timeline) animates: its pose is that mode's.
        static bool Animated(Transform t)
            => AnimationMode.InAnimationMode()
               && (AnimationMode.IsPropertyAnimated(t, "m_LocalRotation.x") || AnimationMode.IsPropertyAnimated(t, "m_LocalPosition.x"));
    }
}
