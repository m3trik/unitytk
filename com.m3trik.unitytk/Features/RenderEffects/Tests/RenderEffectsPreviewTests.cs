using System.Collections;
using System.IO;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// The editor's one keeper of what an effect shows outside play mode, where Unity
    /// sends it no OnDisable, OnDestroy or LateUpdate: a camera draws its renderers on their
    /// twins (or hidden, at 0), and between frames each wears its material as authored, so no
    /// scene, prefab, copy or undo ever holds a twin. With no inspector open, an effect
    /// removed (or its Add undone), disabled or deactivated is drawn as authored at once, and
    /// its twins, a closed scene's too, are freed on the next editor update; an effect in a
    /// prefab asset shows nothing (a twin on an asset's renderer would save as a missing
    /// material); and while the Animation window or a Timeline previews a clip (Animation mode)
    /// every effect in the open scenes shows its values each update, until the preview stops.
    /// With inspectors open, what an edit shows is drawn until the last inspector showing it
    /// closes, and a material a person assigns meanwhile stays. In play mode the effects are
    /// the player's, whichever inspector is open.
    /// </summary>
    public class RenderEffectsPreviewTests
    {
        const string Folder = "Assets/UnitytkRenderEffectsPreviewTests";

        Stage _stage;

        [SetUp]
        public void SetUp() => _stage = new Stage(previewed: true);

        [TearDown]
        public void TearDown()
        {
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            _stage.Dispose();
            AssetDatabase.DeleteAsset(Folder);
        }

        // A root fading the one renderer under it to alpha.
        (Fade fade, MeshRenderer renderer, Material original) Faded(string name, float alpha, Material material = null)
        {
            material = material != null ? material : _stage.Lit(name + "_MAT");
            var root = _stage.Node(name);
            var fade = root.AddComponent<Fade>();
            fade.alpha = alpha;
            return (fade, _stage.Renderer(name + "_Body", root.transform, material), material);
        }

        // A material saved in the test's folder: a saved scene or prefab can hold a reference to it.
        Material Saved(string name)
        {
            NewFolder();
            var material = new Material(Shader.Find(_stage.Host.LitShader)) { name = name };
            Assert.That(MaterialWriter.Write(material, new LitSurface(), _stage.Host), Is.True);
            AssetDatabase.CreateAsset(material, $"{Folder}/{name}.mat");
            return material;
        }

        static string NewFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            return Folder;
        }

        // What it wears as a camera draws it, and whether that camera leaves it out.
        static (Material material, bool hidden) Drawn(Renderer renderer)
            => DrawnFrame.Found(() => (renderer.sharedMaterial, renderer.forceRenderingOff));

        static void AssertOwn(Renderer renderer, Material original, string why)
        {
            Assert.That(renderer.sharedMaterial, Is.SameAs(original), why + ": its material as authored");
            Assert.That(renderer.forceRenderingOff, Is.False, why + ": shown");
        }

        // Nothing shows on it: its own, and drawn so.
        static void AssertBack(Renderer renderer, Material original, string why)
        {
            AssertOwn(renderer, original, why);
            Assert.That(Drawn(renderer), Is.EqualTo((original, false)), why + ": drawn as authored");
        }

        // Two editor updates: the keeper's runs between them whatever order the updates take.
        static IEnumerator Updates()
        {
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_shown_effect_removed_is_drawn_as_authored_at_once_and_its_twin_freed()
        {
            int listening = CameraDrawing.Listeners;
            var (half, halfRenderer, halfMaterial) = Faded("Half", 0.5f);
            var (gone, goneRenderer, goneMaterial) = Faded("Gone", 0f);
            half.Apply();
            gone.Apply();
            Material twin = Drawn(halfRenderer).material;
            Assert.That(twin, Is.Not.SameAs(halfMaterial), "drawn on its twin");
            Assert.That(Drawn(goneRenderer).hidden, Is.True, "drawn hidden");
            Assert.That(goneRenderer.HasPropertyBlock(), Is.True, "one hidden is covered (FrameOverlay.Cover): the GPU Resident Drawer would draw it");
            AssertOwn(halfRenderer, halfMaterial, "between frames");
            AssertOwn(goneRenderer, goneMaterial, "between frames, at 0");

            Object.DestroyImmediate(half);
            Object.DestroyImmediate(gone);
            AssertBack(halfRenderer, halfMaterial, "a removed Fade");
            AssertBack(goneRenderer, goneMaterial, "a removed Fade at 0");
            yield return Updates();
            Assert.That(twin == null, Is.True, "its twin freed");
            Assert.That(goneRenderer.HasPropertyBlock(), Is.False, "its renderer its own");
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening), "nothing shows: nothing runs as a camera draws");
        }

        [UnityTest]
        public IEnumerator A_shown_effects_add_undone_leaves_its_renderers_their_own()
        {
            var material = _stage.Lit("Crate_MAT");
            var root = _stage.Node("Crate");
            var renderer = _stage.Renderer("Crate_Body", root.transform, material);
            Undo.IncrementCurrentGroup();
            var fade = Undo.AddComponent<Fade>(root);
            fade.alpha = 0f;
            fade.Apply();
            Assert.That(Drawn(renderer).hidden, Is.True, "drawn hidden");

            Undo.PerformUndo();
            Assert.That(fade == null, Is.True, "the Add undone");
            AssertBack(renderer, material, "an undone Add");
            yield return Updates();
            AssertBack(renderer, material, "an undone Add, later");
        }

        [UnityTest]
        public IEnumerator A_shown_effect_disabled_or_deactivated_is_drawn_as_authored()
        {
            var (off, offRenderer, offMaterial) = Faded("Off", 0.5f);
            var (away, awayRenderer, awayMaterial) = Faded("Away", 0f);
            off.Apply();
            away.Apply();
            Assert.That(Drawn(offRenderer).material, Is.Not.SameAs(offMaterial));
            Assert.That(Drawn(awayRenderer).hidden, Is.True);

            off.enabled = false;
            away.gameObject.SetActive(false);
            AssertBack(offRenderer, offMaterial, "a disabled Fade");
            AssertBack(awayRenderer, awayMaterial, "a deactivated Fade");
            yield return Updates();
            Assert.That(RenderEffectsPreview.Showing(off) || RenderEffectsPreview.Showing(away), Is.False, "let go");
        }

        [Test]
        public void A_scene_saved_while_an_effect_shows_holds_only_the_originals()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Material material = Saved("Sign_MAT");
                var (fade, renderer, _) = Faded("Sign", 0.5f, material);
                var (hidden, hiddenRenderer, _) = Faded("Hidden", 0f, material);
                fade.Apply();
                hidden.Apply();
                Assert.That(Drawn(renderer).material, Is.Not.SameAs(material), "drawn on its twin");
                Assert.That(Drawn(hiddenRenderer).hidden, Is.True, "drawn hidden");

                string path = Folder + "/Preview.unity";
                Assert.That(EditorSceneManager.SaveScene(scene, path), Is.True);
                Assert.That(AssetDatabase.GetAssetPath(Drawn(renderer).material), Is.Empty, "drawn on the twin still, never the asset");
                Assert.That(Drawn(hiddenRenderer).hidden, Is.True, "drawn hidden still");
                string guid = AssetDatabase.AssetPathToGUID(Folder + "/Sign_MAT.mat");
                string[] slots = MaterialSlots(File.ReadAllText(path));
                Assert.That(slots, Has.Length.EqualTo(2), "two renderers, one slot each");
                Assert.That(slots, Has.All.Contains("guid: " + guid), "the saved scene references the original alone");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void A_scene_saved_right_after_a_prefab_is_written_shows_its_effects_still()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                Material material = Saved("Lamp_MAT");
                var (fade, renderer, _) = Faded("Lamp", 0.5f, material);
                fade.Apply();
                Assert.That(Drawn(renderer).material, Is.Not.SameAs(material), "drawn on its twin");

                PrefabUtility.SaveAsPrefabAsset(fade.gameObject, Folder + "/Lamp.prefab");
                Assert.That(EditorSceneManager.SaveScene(scene, Folder + "/AfterPrefab.unity"), Is.True);
                Assert.That(RenderEffectsPreview.Showing(fade), Is.True, "shown once the scene is written");
                Assert.That(AssetDatabase.GetAssetPath(Drawn(renderer).material), Is.Empty, "on its twin, never the asset");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void An_effect_in_a_prefab_asset_shows_nothing()
        {
            Material material = Saved("Crate_MAT");
            var (fade, _, _) = Faded("Crate", 0.5f, material);
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(fade.gameObject, Folder + "/Crate.prefab");
            var held = RenderEffectsPreview.Count;

            asset.GetComponent<Fade>().Apply();
            var renderer = asset.GetComponentInChildren<Renderer>();
            Assert.That(AssetDatabase.GetAssetPath(renderer.sharedMaterial),
                        Is.EqualTo(Folder + "/Crate_MAT.mat"), "a twin on an asset's renderer would save as a missing material");
            Assert.That(Drawn(renderer).material, Is.SameAs(material), "nor while a camera draws");
            Assert.That(RenderEffectsPreview.Count, Is.EqualTo(held), "nothing held for it");
        }

        [Test]
        public void A_prefab_written_while_an_effect_shows_holds_the_materials_as_authored()
        {
            Material material = Saved("Crate_MAT");
            var (fade, renderer, _) = Faded("Crate", 0.5f, material);
            fade.Apply();
            Assert.That(AssetDatabase.GetAssetPath(Drawn(renderer).material), Is.Empty, "drawn on its twin");

            // As a drag into the Project window, or an instance's overrides applied, writes it.
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(fade.gameObject, Folder + "/Crate.prefab");
            Assert.That(AssetDatabase.GetAssetPath(prefab.GetComponentInChildren<Renderer>().sharedMaterial), Is.EqualTo(Folder + "/Crate_MAT.mat"),
                        "the prefab holds the original: a twin would save as a missing material");
            Assert.That(AssetDatabase.GetAssetPath(Drawn(renderer).material), Is.Empty, "and the effect shows still");
            Assert.That(AssetDatabase.GetAssetPath(renderer.sharedMaterial), Is.EqualTo(Folder + "/Crate_MAT.mat"), "the scene's renderer its own between frames");
        }

        // Every material slot a scene file's renderers hold, as written.
        static string[] MaterialSlots(string yaml)
        {
            var slots = new System.Collections.Generic.List<string>();
            string[] lines = yaml.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim() != "m_Materials:") continue;
                for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("- "); j++) slots.Add(lines[j].Trim());
            }
            return slots.ToArray();
        }

        [UnityTest, Timeout(EditorCopies.Limit)]
        public IEnumerator Every_copy_the_editor_makes_of_a_shown_object_wears_its_material_as_authored([Values(0.5f, 0f)] float alpha)
        {
            Material material = Saved("Copies_MAT");
            yield return EditorCopies.EachHoldsItsOwn(Folder, () =>
            {
                var root = new GameObject("Crate");
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.transform.SetParent(root.transform, false);
                body.GetComponent<Renderer>().sharedMaterial = material;
                var fade = root.AddComponent<Fade>();
                fade.alpha = alpha;
                return fade;
            }, fade => RenderEffectsPreview.Show(new Object[] { fade }), go =>
            {
                var renderer = go.GetComponentInChildren<Renderer>();
                return $"{(renderer.sharedMaterial != null ? AssetDatabase.GetAssetPath(renderer.sharedMaterial) : "missing")}, hidden {renderer.forceRenderingOff}";
            });
        }

        [UnityTest]
        public IEnumerator A_scene_closed_while_an_effect_shows_frees_its_twins()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var (fade, renderer, material) = Faded("Lamp", 0.5f);
            fade.Apply();
            Material twin = Drawn(renderer).material;
            Assert.That(twin, Is.Not.SameAs(material), "drawn on its twin");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return Updates();
            Assert.That(twin == null, Is.True, "a twin outlives no scene");
        }

        [Test]
        public void An_edit_shows_while_any_of_the_effects_inspectors_is_open_whichever_closes_first()
        {
            var (fade, renderer, material) = Faded("Sign", 0f);
            foreach (bool olderFirst in new[] { true, false })
            {
                var older = UnityEditor.Editor.CreateEditor(fade);
                var newer = UnityEditor.Editor.CreateEditor(fade);
                RenderEffectsPreview.Show(new Object[] { fade });  // as an inspector does after an edit
                Object.DestroyImmediate(olderFirst ? older : newer);
                Assert.That(Drawn(renderer).hidden, Is.True, "one inspector still open");
                AssertOwn(renderer, material, "between frames");
                Object.DestroyImmediate(olderFirst ? newer : older);
                Assert.That(RenderEffectsPreview.Showing(fade), Is.False, "both closed");
                AssertBack(renderer, material, "both closed");
            }
        }

        [Test]
        public void An_inspector_closing_lets_go_only_what_no_other_inspectors_effect_shows()
        {
            // Two objects in one inspector, one of them in another too.
            var (locked, lockedRenderer, lockedMaterial) = Faded("Locked", 0f);
            var (other, otherRenderer, otherMaterial) = Faded("Other", 0f);
            var one = UnityEditor.Editor.CreateEditor(locked);
            var both = UnityEditor.Editor.CreateEditor(new Object[] { locked, other });
            RenderEffectsPreview.Show(new Object[] { locked, other });
            Assert.That(Drawn(otherRenderer).hidden, Is.True);
            Object.DestroyImmediate(both);
            Assert.That(Drawn(lockedRenderer).hidden, Is.True, "its own inspector is open");
            AssertBack(otherRenderer, otherMaterial, "no inspector shows it");

            // Two effects on one object write through one writer: it stays while either's inspector is open.
            var highlight = locked.gameObject.AddComponent<Highlight>();
            var glow = UnityEditor.Editor.CreateEditor(highlight);
            RenderEffectsPreview.Show(new Object[] { highlight });
            Object.DestroyImmediate(glow);
            Assert.That(Drawn(lockedRenderer).hidden, Is.True, "the Fade's inspector is open");
            Object.DestroyImmediate(one);
            AssertBack(lockedRenderer, lockedMaterial, "every inspector closed");
        }

        [Test]
        public void An_inspector_closing_lets_go_an_edit_whose_effect_left_its_root_and_never_a_scripts()
        {
            // The nested Fade's edit shows through its root's writer; moved out, or removed, it names that root no more.
            var scripted = Faded("Scripted", 0f);
            scripted.fade.Apply();
            foreach (bool removed in new[] { true, false })
            {
                var (root, rootRenderer, rootMaterial) = Faded("Root", 1f);
                var (nested, renderer, material) = Faded("Nested", 0f);
                nested.transform.SetParent(root.transform, false);
                var editor = UnityEditor.Editor.CreateEditor(nested);
                RenderEffectsPreview.Show(new Object[] { nested });
                Assert.That(Drawn(renderer).hidden, Is.True, "drawn through its root");
                if (removed) Object.DestroyImmediate(nested);
                else nested.transform.SetParent(null);
                Object.DestroyImmediate(editor);
                AssertBack(renderer, material, removed ? "removed" : "moved out");
                AssertBack(rootRenderer, rootMaterial, "its root");
                Assert.That(RenderEffectsPreview.Count, Is.EqualTo(1), "the script's alone is held");
            }
            Assert.That(Drawn(scripted.renderer).hidden, Is.True, "a script's Apply shows whatever inspector closes");
        }

        [Test]
        public void A_material_assigned_while_its_effect_shows_stays()
        {
            var theirs = _stage.Lit("Theirs_MAT");
            foreach (float alpha in new[] { 0.5f, 0f })
            {
                var (fade, renderer, material) = Faded("Crate", alpha);
                var editor = UnityEditor.Editor.CreateEditor(fade);
                RenderEffectsPreview.Show(new Object[] { fade });
                Assert.That(Drawn(renderer), Is.Not.EqualTo((material, false)), "it shows");
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(renderer, "Assign a material");
                renderer.sharedMaterial = theirs;
                Undo.FlushUndoRecordObjects();
                Assert.That(Drawn(renderer).material, Is.SameAs(theirs), "drawn with it");
                Assert.That(renderer.sharedMaterial, Is.SameAs(theirs), "and it stays");
                Undo.PerformUndo();
                Assert.That(renderer.sharedMaterial, Is.SameAs(material), "undone: the one before, never a twin");
                Assert.That(Drawn(renderer), Is.Not.EqualTo((material, false)), "which shows the effect again");
                Undo.PerformRedo();
                Object.DestroyImmediate(editor);
                AssertBack(renderer, theirs, "its inspector closed");
            }
        }

        [UnityTest]
        public IEnumerator A_material_dropped_on_it_in_the_scene_view_and_undone_leaves_the_one_before()
        {
            Material authored = Saved("Authored_MAT"), dropped = Saved("Dropped_MAT");
            // The asset it wears, as a scene saved now would name it: a twin is none.
            string Worn(Renderer worn) => Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(worn.sharedMaterial));
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.localScale = Vector3.one * 2f;
            var renderer = box.GetComponent<Renderer>();
            renderer.sharedMaterial = authored;
            var fade = box.AddComponent<Fade>();
            fade.alpha = 0.5f;
            SceneView view = DrawnFrame.View(Vector3.zero, 2f);
            var editor = UnityEditor.Editor.CreateEditor(fade);
            try
            {
                RenderEffectsPreview.Show(new Object[] { fade });
                for (int i = 0; i < 4; i++) yield return null;
                Undo.IncrementCurrentGroup();
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.objectReferences = new Object[] { dropped };
                Vector2 middle = view.position.size / 2f + Vector2.up * 10f;
                view.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = middle });
                view.SendEvent(new Event { type = EventType.DragPerform, mousePosition = middle });
                Undo.FlushUndoRecordObjects();
                yield return null;
                yield return null;
                Assert.That(Worn(renderer), Is.EqualTo(dropped.name), "Unity's own drop found it");
                Undo.IncrementCurrentGroup();
                Object.DestroyImmediate(editor);  // something else is selected: its twins are freed
                editor = null;
                yield return null;
                yield return null;
                Undo.PerformUndo();
                yield return null;
                yield return null;
                Assert.That(Worn(renderer), Is.EqualTo(authored.name), "the one before, never a twin");
            }
            finally
            {
                DragAndDrop.PrepareStartDrag();
                if (editor != null) Object.DestroyImmediate(editor);
                view.Close();
                Object.DestroyImmediate(box);
            }
        }

        [Test]
        public void An_undone_value_is_drawn_undone()
        {
            var (fade, renderer, material) = Faded("Crate", 1f);
            var editor = UnityEditor.Editor.CreateEditor(fade);
            try
            {
                Undo.IncrementCurrentGroup();
                var serialized = new SerializedObject(fade);
                serialized.FindProperty(nameof(Fade.alpha)).floatValue = 0f;
                serialized.ApplyModifiedProperties();
                RenderEffectsPreview.Show(new Object[] { fade });
                Assert.That(Drawn(renderer).hidden, Is.True);
                Undo.PerformUndo();
                Assert.That(fade.alpha, Is.EqualTo(1f));
                AssertBack(renderer, material, "undone");
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }

        [UnityTest]
        public IEnumerator In_animation_mode_every_effect_shows_its_values_until_it_stops()
        {
            var (a, aRenderer, aMaterial) = Faded("A", 0.5f);
            var (b, bRenderer, bMaterial) = Faded("B", 0f);
            var glowMaterial = _stage.Lit("Glow_MAT");
            var glow = _stage.Node("Glow");
            var highlight = glow.AddComponent<Highlight>();
            highlight.intensity = 1f;
            var glowRenderer = _stage.Renderer("Glow_Body", glow.transform, glowMaterial);

            AnimationMode.StartAnimationMode();
            yield return Updates();
            Assert.That(Drawn(aRenderer).material.name, Does.EndWith("(Blended)"), "every effect shows, none inspected");
            Assert.That(Drawn(bRenderer).hidden, Is.True);
            Assert.That(Drawn(glowRenderer).material.name, Does.EndWith("(Glowing)"));
            a.alpha = 0.25f;  // as a clip's sample writes it
            Assert.That(_stage.BaseColor(Drawn(aRenderer).material).a, Is.EqualTo(0.25f).Within(1e-5f), "each frame shows the values now");
            AssertOwn(aRenderer, aMaterial, "between frames");

            AnimationMode.StopAnimationMode();
            yield return Updates();
            AssertBack(aRenderer, aMaterial, "the preview stopped");
            AssertBack(bRenderer, bMaterial, "the preview stopped");
            AssertBack(glowRenderer, glowMaterial, "the preview stopped");
            Assert.That(b.alpha, Is.EqualTo(0f), "the values themselves are the clip's, untouched");
        }

        [UnityTest]
        public IEnumerator In_play_mode_the_effect_plays_itself_whichever_inspector_is_open()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.GetComponent<Renderer>().sharedMaterial = Saved("Played_MAT");
            var made = body.AddComponent<Fade>();
            made.alpha = 0.5f;
            Assert.That(EditorSceneManager.SaveScene(scene, Folder + "/Play.unity"), Is.True);
            UnityEditor.Editor.CreateEditor(made);
            RenderEffectsPreview.Show(new Object[] { made });
            Assert.That(Drawn(made.GetComponent<Renderer>()).material.name, Does.EndWith("(Blended)"));

            yield return new EnterPlayMode();  // scripts may reload: no local or field from above is read past here
            var fade = Object.FindAnyObjectByType<Fade>();
            var renderer = fade.GetComponent<Renderer>();
            UnityEditor.Editor.CreateEditor(fade);
            RenderEffectsPreview.Show(new Object[] { fade });
            yield return null;
            yield return null;
            string worn = renderer.sharedMaterial.name;
            int held = RenderEffectsPreview.Count;
            fade.enabled = false;
            var written = new Material(renderer.sharedMaterial) { name = "A script's" };
            renderer.sharedMaterial = written;
            Material drawn = Drawn(renderer).material, after = renderer.sharedMaterial;
            bool stays = drawn == written && after == written;
            foreach (RenderEffectEditor open in Resources.FindObjectsOfTypeAll<RenderEffectEditor>()) Object.DestroyImmediate(open);

            yield return new ExitPlayMode();
            Assert.That(worn, Does.EndWith("(Blended)"), "it wears its twin between frames too: a player's");
            Assert.That(held, Is.EqualTo(0), "the preview holds nothing");
            Assert.That(stays, Is.True, "a script's material is drawn, and left");
            Assert.That(Object.FindAnyObjectByType<Fade>().GetComponent<Renderer>().sharedMaterial.name, Is.EqualTo("Played_MAT"),
                        "back in edit mode: as authored");
        }
    }
}
