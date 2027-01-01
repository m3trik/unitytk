using System.Collections;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.ArticulatedRig
{
    /// <summary>
    /// The edit-mode preview: while an inspector is open (the rig's or a joint's) every camera draws
    /// the parts posed from the values, a skin they carry with them, and between frames each part
    /// stands where its scene holds it -- so no preview pose is saved, copied, undone or built. It
    /// shows while any of the rig's inspectors is open (a rig disabled and enabled again too), whose
    /// handles edit their own joint alone; it poses only a part a value moves off its rest, draws a
    /// part the person moves where they put it (the move stays) until a value moves again, and leaves
    /// a rig that follows its animation to it, and every rig to its player in play mode.
    /// </summary>
    public class ArticulatedRigPreviewTests
    {
        const string Folder = "Assets/UnitytkArticulatedRigPreviewTests";
        const string Played = Folder + "/Play.unity";

        ArticulatedRig _rig;
        Transform _elbow;
        Quaternion _rest;

        [SetUp]
        public void SetUp()
        {
            if (SceneManager.GetActiveScene().path == Played) return;  // set up again as play mode reloads: the test's scene goes on
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = ArmRig.Build(out Transform part);
            _rig = ArmRig.Rig(root, part);
            _elbow = _rig.joints[1].transform;
            _rest = _elbow.localRotation;
            _rig.joints[1].rz = 40f;
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        // The elbow's turn as a camera draws it.
        Quaternion Drawn => Turn(_elbow);

        static Quaternion Turn(Transform part) => DrawnFrame.Found(() => part.localRotation);

        bool Posed => Quaternion.Angle(Drawn, Quaternion.Euler(0f, 0f, 40f)) < 1e-2f;

        // Where the scene holds it, and drawn there too: nothing is previewed.
        bool AtRest => _elbow.localRotation == _rest && Drawn == _rest;

        [Test]
        public void The_inspectors_preview_draws_the_parts_posed_and_leaves_them_where_they_stand()
        {
            int listening = CameraDrawing.Listeners;
            var geometry = _elbow.GetComponentInChildren<Renderer>();
            var editor = UnityEditor.Editor.CreateEditor(_rig);
            try
            {
                Assert.That(Posed, Is.True, "the open inspector shows it, posed from its values");
                Assert.That(geometry.HasPropertyBlock(), Is.True, "what a posed part carries is covered (FrameOverlay.Cover): the GPU Resident Drawer would draw it at rest");
                Assert.That(_elbow.localRotation, Is.EqualTo(_rest), "between frames it stands where its scene holds it");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(AtRest, Is.True, "closed: drawn as it stands");
            Assert.That(geometry.HasPropertyBlock(), Is.False, "its renderer its own");
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening), "and nothing runs as a camera draws");
            Assert.That(_rig.joints[1].rz, Is.EqualTo(40f), "the value stays");
        }

        [Test]
        public void A_joints_inspector_shows_its_rig_too()
        {
            var editor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            try
            {
                Assert.That(Posed, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(AtRest, Is.True);
        }

        [UnityTest]
        public IEnumerator In_play_mode_the_parts_are_the_players_whichever_inspector_is_open()
        {
            NewFolder();
            Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Played), Is.True);
            UnityEditor.Editor.CreateEditor(_rig);
            Assert.That(Posed, Is.True);
            yield return new EnterPlayMode();  // scripts may reload: no local or field from above is read past here
            UnityEditor.Editor.CreateEditor(Object.FindAnyObjectByType<ArticulatedRig>());
            Transform elbow = Object.FindAnyObjectByType<ArticulatedRig>().joints[1].transform;
            yield return null;
            yield return null;
            Quaternion between = elbow.localRotation;
            Quaternion written = Quaternion.Euler(0f, 0f, 5f);
            elbow.localRotation = written;  // a player's script, after the rig's own LateUpdate
            Quaternion drawn = Turn(elbow), after = elbow.localRotation;
            foreach (ArticulatedRigEditor open in Resources.FindObjectsOfTypeAll<ArticulatedRigEditor>()) Object.DestroyImmediate(open);
            yield return new ExitPlayMode();
            Assert.That(Quaternion.Angle(between, Quaternion.Euler(0f, 0f, 40f)), Is.LessThan(1e-2f), "the rig poses it, and it stays");
            Assert.That(Quaternion.Angle(drawn, written) + Quaternion.Angle(after, written), Is.LessThan(1e-3f), "drawn as the script left it, and left so");
            Assert.That(Object.FindAnyObjectByType<ArticulatedRig>().joints[1].transform.localRotation, Is.EqualTo(Quaternion.identity),
                        "back in edit mode: at rest, where the scene held it");
        }

        [UnityTest, Timeout(EditorCopies.Limit)]
        public IEnumerator Every_copy_the_editor_makes_of_a_shown_rig_holds_its_parts_own_transforms()
        {
            yield return EditorCopies.EachHoldsItsOwn(NewFolder(), () =>
            {
                GameObject root = ArmRig.Build(out Transform part);
                ArticulatedRig rig = ArmRig.Rig(root, part);
                rig.joints[1].rz = 40f;
                rig.transform.SetParent(null);  // its joints under it: a copy of it is a rig
                return rig;
            }, rig => { }, go => go.GetComponent<ArticulatedRig>().joints[1].transform.localRotation.ToString("F4"));
        }

        [UnityTest]
        public IEnumerator Undoing_a_turn_made_to_a_posed_joint_leaves_it_where_it_stood()
        {
            var editor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            try
            {
                Assert.That(Posed, Is.True);
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(_elbow, "Rotate");
                Quaternion turned = _elbow.localRotation * Quaternion.Euler(0f, 0f, 10f);
                _elbow.localRotation = turned;  // the Rotate tool
                yield return null;
                Assert.That(Quaternion.Angle(Drawn, turned), Is.LessThan(1e-3f), "drawn where the person turned it");
                Undo.PerformUndo();
                yield return null;
                Assert.That(_elbow.localRotation, Is.EqualTo(_rest), "undone: where it stood");
                Assert.That(Posed, Is.True, "and its value poses it again");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(AtRest, Is.True, "closed");
        }

        [Test]
        public void A_skin_the_joints_carry_is_drawn_with_them([Values(true, false)] bool inTheModel)
        {
            // A scriptable pipeline draws a skin where its bones stood between frames, unless it is told in the frame.
            Transform root = _rig.transform.root;
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            if (inTheModel) skin.transform.SetParent(root, false);
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh mesh = Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            Material material = cube.GetComponent<Renderer>().sharedMaterial;
            Object.DestroyImmediate(cube);
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { weight0 = 1f }, mesh.vertexCount).ToArray();
            mesh.bindposes = new[] { Matrix4x4.TRS(new Vector3(-0.6f, 0f, 0f), Quaternion.identity, Vector3.one) };
            skin.sharedMesh = mesh;
            skin.bones = new[] { _elbow };
            skin.rootBone = _elbow;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            skin.sharedMaterial = material;
            root.position = Vector3.forward * 5f;
            var frame = new DrawnFrame(64);
            UnityEditor.Editor editor = null;
            try
            {
                frame.Pixels();
                Color32[] rest = frame.Pixels();
                _elbow.localRotation = Quaternion.Euler(0f, 0f, 40f);
                frame.Pixels();
                Color32[] turned = frame.Pixels();
                _elbow.localRotation = _rest;
                Assert.That(DrawnFrame.Differ(rest, turned), Is.GreaterThan(50), "the skin turns with its bone");
                editor = UnityEditor.Editor.CreateEditor(_rig);
                Assert.That(DrawnFrame.Differ(frame.Pixels(), turned), Is.LessThan(5), "previewed: drawn as the bone turned, in the first frame");
                Assert.That(DrawnFrame.Differ(frame.Pixels(), turned), Is.LessThan(5), "and in the next");
                int dirtied = EditorUtility.GetDirtyCount(skin);
                Assert.That(FrameOverlay.AsDrawn(() => Quaternion.Angle(_elbow.localRotation, _rest)), Is.EqualTo(40f).Within(0.1f));
                Assert.That(EditorUtility.GetDirtyCount(skin), Is.EqualTo(dirtied), "read between frames, as a joint's inspector does at each paint: no camera draws, so the skin is left alone");
                Object.DestroyImmediate(editor);
                Assert.That(DrawnFrame.Differ(frame.Pixels(), rest), Is.LessThan(5), "closed: drawn as it stands");
                Assert.That(skin.enabled, Is.True);
            }
            finally
            {
                if (editor != null) Object.DestroyImmediate(editor);
                frame.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void A_joint_two_rigs_list_stands_where_it_stood_once_both_have_drawn_it()
        {
            var second = _rig.gameObject.AddComponent<ArticulatedRig>();
            second.joints.AddRange(_rig.joints);
            UnityEditor.Editor one = UnityEditor.Editor.CreateEditor(_rig), two = UnityEditor.Editor.CreateEditor(second);
            try
            {
                Assert.That(Posed, Is.True);
                Assert.That(_elbow.localRotation, Is.EqualTo(_rest), "posed by each, and put back the last first");
            }
            finally
            {
                Object.DestroyImmediate(one);
                Object.DestroyImmediate(two);
            }
            Assert.That(AtRest, Is.True);
        }

        [Test]
        public void Nothing_a_posed_part_carries_is_left_saying_it_moved()
        {
            Transform part = _elbow.GetComponentInChildren<Renderer>().transform;
            var editor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            try
            {
                Assert.That(Posed, Is.True);
                _elbow.hasChanged = part.hasChanged = false;
                Assert.That(Posed, Is.True);
                Assert.That((_elbow.hasChanged, part.hasChanged), Is.EqualTo((false, false)), "what watches Transform.hasChanged sees no move");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void Capture_rest_reads_a_part_where_it_is_drawn()
        {
            ArticulatedJoint joint = _rig.joints[1];
            Quaternion was = joint.restRotation;
            var editor = UnityEditor.Editor.CreateEditor(joint);
            try
            {
                Assert.That(ArticulatedRigActions.RestDiffers(joint), Is.False, "posed by its value: the person moved nothing");
                Assert.That(ArticulatedRigActions.CaptureRest(joint), Is.False, "so there is no rest to take");
                Assert.That(joint.restRotation, Is.EqualTo(was));
                Assert.That(_elbow.localRotation, Is.EqualTo(_rest), "read, and left where it stands");

                _elbow.localRotation = Quaternion.Euler(0f, 0f, 55f);  // the person's turn
                Assert.That(ArticulatedRigActions.RestDiffers(joint), Is.True);
                Assert.That(ArticulatedRigActions.CaptureRest(joint), Is.True);
                Assert.That(Quaternion.Angle(joint.restRotation, Quaternion.Euler(0f, 0f, 15f)), Is.LessThan(1e-2f), "at 40 it stands at 55");
                Assert.That(Quaternion.Angle(Drawn, Quaternion.Euler(0f, 0f, 55f)), Is.LessThan(1e-2f), "drawn where the person put it");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        string NewFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            return Folder;
        }

        [Test]
        public void A_part_moved_while_its_inspector_is_open_keeps_the_move_after_it_closes()
        {
            var editor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            var moved = new Vector3(-0.1f, 0.03f, 0.02f);
            Quaternion turned = Quaternion.Euler(0f, 15f, 40f);
            try
            {
                Assert.That(Posed, Is.True);
                _elbow.localPosition = moved;  // the Move and Rotate tools
                _elbow.localRotation = turned;
                for (int i = 0; i < 2; i++)
                    Assert.That(DrawnFrame.Found(() => (_elbow.localPosition, _elbow.localRotation)), Is.EqualTo((moved, turned)),
                                "drawn where the person put it");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(_elbow.localPosition, Is.EqualTo(moved), "closed: the move stays");
            Assert.That(_elbow.localRotation, Is.EqualTo(turned));
        }

        [Test]
        public void A_part_at_rest_is_drawn_where_it_stands_so_a_move_made_to_it_stays()
        {
            Transform bottom = _rig.joints[0].transform;  // its value is 0: the preview does not move it
            var editor = UnityEditor.Editor.CreateEditor(_rig);
            var moved = new Vector3(0.2f, 0f, 0f);
            try
            {
                Assert.That(Posed, Is.True);
                bottom.localPosition = moved;
                Assert.That(DrawnFrame.Found(() => bottom.localPosition), Is.EqualTo(moved), "not posed: at its rest value it is left alone");
                Assert.That(Posed, Is.True, "the elbow, off its rest, still is");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(bottom.localPosition, Is.EqualTo(moved), "and nothing takes the move back");
        }

        [Test]
        public void A_value_moved_again_after_a_yield_poses_the_part_once_more()
        {
            var editor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            try
            {
                Assert.That(Posed, Is.True);
                _elbow.localRotation = Quaternion.Euler(0f, 0f, 5f);
                Assert.That(Quaternion.Angle(Drawn, Quaternion.Euler(0f, 0f, 5f)), Is.LessThan(1e-3f), "yielded");
                _rig.joints[1].rz = 70f;
                Assert.That(Quaternion.Angle(Drawn, Quaternion.Euler(0f, 0f, 70f)), Is.LessThan(1e-2f),
                            "a value moved again: posed again");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            Assert.That(Quaternion.Angle(_elbow.localRotation, Quaternion.Euler(0f, 0f, 5f)), Is.LessThan(1e-3f),
                        "closed: the transform as the person left it");
        }

        [Test]
        public void The_preview_shows_again_after_a_save_while_an_inspector_is_open()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            var editor = UnityEditor.Editor.CreateEditor(_rig);
            bool restWhileSaving = false;
            void Saving(Scene saved, string path) => restWhileSaving = _elbow.localRotation == _rest;
            EditorSceneManager.sceneSaving += Saving;  // it sees what the file gets
            try
            {
                Assert.That(Posed, Is.True);
                Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Folder + "/Scene.unity"), Is.True);
                Assert.That(restWhileSaving, Is.True, "the save finds it where it stands");
                Assert.That(Posed, Is.True, "the inspector is still open: drawn posed after the scene is written");

                PrefabUtility.SaveAsPrefabAsset(_rig.transform.root.gameObject, Folder + "/Arm.prefab");
                Assert.That(Posed, Is.True, "and after a prefab's write");
            }
            finally
            {
                EditorSceneManager.sceneSaving -= Saving;
                Object.DestroyImmediate(editor);
            }
            Assert.That(AtRest, Is.True, "closed: not shown again");
        }

        [Test]
        public void The_rig_shows_while_any_of_its_inspectors_is_open_whichever_closes_first()
        {
            foreach (bool rigFirst in new[] { true, false })
            {
                var rigEditor = UnityEditor.Editor.CreateEditor(_rig);
                var jointEditor = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
                Object.DestroyImmediate(rigFirst ? rigEditor : jointEditor);
                Assert.That(Posed, Is.True, "one inspector still open");
                Object.DestroyImmediate(rigFirst ? jointEditor : rigEditor);
                Assert.That(AtRest, Is.True, "both closed");
            }
            // The selection's hop from the rig to a joint (measured: Unity disables the old
            // inspector, then enables the new one): the rig shows on, at the values' pose.
            var hopFrom = UnityEditor.Editor.CreateEditor(_rig);
            Object.DestroyImmediate(hopFrom);
            var hopTo = UnityEditor.Editor.CreateEditor(_rig.joints[1]);
            try
            {
                Assert.That(Posed, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(hopTo);
            }
            Assert.That(AtRest, Is.True);
        }

        [Test]
        public void A_rig_enabled_again_shows_again_until_the_last_of_its_inspectors_closes()
        {
            var first = UnityEditor.Editor.CreateEditor(_rig);
            var second = UnityEditor.Editor.CreateEditor(_rig);
            try
            {
                _rig.enabled = false;
                Assert.That(AtRest, Is.True, "disabled: drawn as it stands");
                _rig.enabled = true;
                Assert.That(Posed, Is.True, "its inspectors are open");
                Object.DestroyImmediate(first);
                Assert.That(Posed, Is.True, "one inspector still open");
            }
            finally
            {
                Object.DestroyImmediate(second);
            }
            Assert.That(AtRest, Is.True, "both closed");
        }

        [Test]
        public void A_joint_that_leaves_or_joins_a_rig_while_inspected_leaves_no_rig_showing_once_closed()
        {
            ArticulatedJoint joint = _rig.joints[1];
            var leaving = UnityEditor.Editor.CreateEditor(joint);
            Assert.That(Posed, Is.True);
            _rig.joints.RemoveAt(1);
            Assert.That(AtRest, Is.True, "it left: no inspector shows its rig");
            Object.DestroyImmediate(leaving);
            Assert.That(AtRest, Is.True, "closed");

            var joining = UnityEditor.Editor.CreateEditor(joint);
            _rig.joints.Add(joint);
            Assert.That(Posed, Is.True, "it joined: its inspector shows its rig");
            Object.DestroyImmediate(joining);
            Assert.That(AtRest, Is.True, "closed");
        }

        [Test]
        public void A_handle_dragged_with_two_joints_selected_edits_its_own_joint_alone()
        {
            ArticulatedJoint other = _rig.joints[0], dragged = _rig.joints[1];
            Vector3 others = other.anchorPosition = new Vector3(0.02f, 0.03f, 0.04f);
            var editor = UnityEditor.Editor.CreateEditor(new Object[] { other, dragged });
            try
            {
                Assert.That(ArticulatedJointEditor.Dragged(dragged, Vector3.right, Quaternion.Euler(0f, 90f, 0f)), Is.True);
                Assert.That(dragged.anchorPosition, Is.EqualTo(Vector3.right));
                Assert.That(other.anchorPosition, Is.EqualTo(others), "the other keeps its own");
                Quaternion loose = dragged.anchorRotation = new Quaternion(0f, 0f, 0f, 2f);  // as a file may hold it: shown as a unit turn
                Assert.That(ArticulatedJointEditor.Dragged(dragged, Vector3.up, null), Is.True);
                Assert.That(dragged.anchorPosition, Is.EqualTo(Vector3.up));
                Assert.That(dragged.anchorRotation.w, Is.EqualTo(loose.w), "moved, its turn is not written");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void A_rig_that_follows_its_animation_is_left_to_it()
        {
            _rig.followAnimation = true;
            _rig.joints[1].rz = 0f;  // stale: the clip, not the field, poses a following rig
            var clip = new AnimationClip();
            Quaternion frame = Quaternion.Euler(0f, 0f, 50f);
            string path = "arm_RIG/base/elbow";
            clip.SetCurve(path, typeof(Transform), "localRotation.x", AnimationCurve.Constant(0f, 1f, frame.x));
            clip.SetCurve(path, typeof(Transform), "localRotation.y", AnimationCurve.Constant(0f, 1f, frame.y));
            clip.SetCurve(path, typeof(Transform), "localRotation.z", AnimationCurve.Constant(0f, 1f, frame.z));
            clip.SetCurve(path, typeof(Transform), "localRotation.w", AnimationCurve.Constant(0f, 1f, frame.w));
            AnimationMode.StartAnimationMode();
            UnityEditor.Editor editor = null;
            try
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(_rig.transform.root.gameObject, clip, 0.5f);
                AnimationMode.EndSampling();
                Assert.That(Quaternion.Angle(_elbow.localRotation, frame), Is.LessThan(1e-2f), "the Animation window's frame");
                editor = UnityEditor.Editor.CreateEditor(_rig);
                Assert.That(Quaternion.Angle(Drawn, frame), Is.LessThan(1e-2f), "the preview leaves it be");
            }
            finally
            {
                if (editor != null) Object.DestroyImmediate(editor);
                AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(clip);
            }
            Assert.That(AtRest, Is.True, "the Animation window gives its parts back itself");
        }

        [Test]
        public void A_saved_scene_and_a_written_prefab_hold_the_parts_own_transforms()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            string scene = Folder + "/Scene.unity";
            var editor = UnityEditor.Editor.CreateEditor(_rig);
            try
            {
                Assert.That(Posed, Is.True);
                Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), scene), Is.True);
                Assert.That(Posed, Is.True, "drawn posed once the scene is written (the file holds the rest: below)");
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(_rig.transform.root.gameObject, Folder + "/Arm.prefab");
                Assert.That(_elbow.localRotation, Is.EqualTo(_rest), "the prefab's write found it where it stands");
                Transform elbow = saved.GetComponentInChildren<ArticulatedRig>().joints[1].transform;
                Assert.That(elbow.localRotation, Is.EqualTo(_rest), "the prefab holds the rest");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
            var reopened = EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            ArticulatedRig rig = Object.FindAnyObjectByType<ArticulatedRig>();
            Assert.That(reopened.IsValid() && rig != null);
            Assert.That(rig.joints[1].transform.localRotation, Is.EqualTo(_rest), "the saved scene holds the rest");
            Assert.That(rig.joints[1].rz, Is.EqualTo(40f), "and the value");
        }
    }
}
