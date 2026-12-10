using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// Real imports of a two-take delivery (<see cref="EffectsFbx"/>): each node and material the render_effects record
    /// animates gets its component, and the model's root a player of the curves, each in the clip cut from its take
    /// (renamed or split in the Animation tab too); no clip and no import setting is changed; one twin per material and
    /// state is made into the model, and the instances the runtime wears are its templates'; a v2 record is refused with
    /// its fix; a node Unity folds into the model's root, or one of several of a name, is said and left out; and a file
    /// without a record keeps Unity's import.
    /// </summary>
    public class RenderEffectsImporterTests
    {
        const string Folder = "Assets/UnitytkRenderEffectsTests";
        const string Model = Folder + "/effects.fbx";

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Folder);

        static GameObject Import() => ImportFile(EffectsFbx.Write());

        static GameObject ImportFile(string fbx)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            File.WriteAllText(Model, fbx, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        }

        static AnimationClip Clip(string name)
            => AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Single(c => c.name == name);

        // The one curve the model plays of a value in a clip.
        static EffectCurve Curve(GameObject model, string clip, string path, EffectChannel channel)
        {
            var player = model.GetComponent<RenderEffectsPlayer>();
            Assert.That(player, Is.Not.Null, "the model's root plays them");
            Transform node = model.transform.Find(path);
            EffectCurve[] found = player.curves.Where(c => c.clip.name == clip && c.channel == channel && c.target.transform == node).ToArray();
            Assert.That(found.Length, Is.EqualTo(1), $"{clip}: {path} {channel}");
            return found[0];
        }

        static float At(GameObject model, string clip, string path, EffectChannel channel, float seconds)
            => Curve(model, clip, path, channel).curve.Evaluate(seconds);

        [Test]
        public void Each_effect_is_its_component_and_plays_in_the_clip_of_its_take()
        {
            GameObject model = Import();
            var highlight = model.transform.Find("glow").GetComponent<Highlight>();
            Stage.AssertRgb(highlight.color, MaterialColor.Encode(new Color(1f, 0.5f, 0f)), "the record's color, linear, as the field stores it");
            var track = model.transform.Find("data_export/hullMat_signal").GetComponent<EmissionTrack>();
            Assert.That(track.material.name, Is.EqualTo("hullMat_signal"));
            Assert.That(track.strength, Is.EqualTo(2f));
            Stage.AssertRgb(track.color, MaterialColor.Encode(new Color(1f, 0.5f, 0.25f)), "the record's color");
            Assert.That(model.transform.Find("crowd").GetComponent<RenderEffect>(), Is.Null, "a visibility is the node's own state");

            Assert.That(Curve(model, "TakeA", "box", EffectChannel.Opacity).target, Is.SameAs(model.transform.Find("box").GetComponent<Fade>()));
            Assert.That(At(model, "TakeA", "box", EffectChannel.Opacity, 0f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(At(model, "TakeA", "box", EffectChannel.Opacity, 0.25f), Is.EqualTo(0.75f).Within(1e-4f), "straight between its keys");
            Assert.That(At(model, "TakeA", "box", EffectChannel.Opacity, 1f), Is.EqualTo(0f).Within(1e-4f), "TakeA fades it out");
            Assert.That(At(model, "TakeB", "box", EffectChannel.Opacity, 0f), Is.EqualTo(0f).Within(1e-4f), "from its own clip's start");
            Assert.That(At(model, "TakeB", "box", EffectChannel.Opacity, 1f), Is.EqualTo(1f).Within(1e-4f), "TakeB fades it in");
            Assert.That(At(model, "TakeA", "glow", EffectChannel.Highlight, 1f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(At(model, "TakeA", "twoslot", EffectChannel.Opacity, 1f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(At(model, "TakeA", "data_export/hullMat_signal", EffectChannel.Emission, 1f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(At(model, "TakeA", "crowd", EffectChannel.Visibility, 0.499f), Is.EqualTo(1f), "on until its step");
            Assert.That(At(model, "TakeA", "crowd", EffectChannel.Visibility, 0.5f), Is.EqualTo(0f), "off from it, never ramped");
            Assert.That(At(model, "TakeB", "crowd", EffectChannel.Visibility, 0.5f), Is.EqualTo(1f));
            foreach (EffectCurve each in model.GetComponent<RenderEffectsPlayer>().curves)
                Assert.That(AssetDatabase.GetAssetPath(each.clip), Is.EqualTo(Model), "the model's own clip");
        }

        [Test]
        public void No_clip_and_no_import_setting_is_changed_and_unitys_own_visibility_curves_agree_with_the_record()
        {
            GameObject model = Import();
            Assert.That(((ModelImporter)AssetImporter.GetAtPath(Model)).resampleCurves, Is.True, "Unity's default, left as it was");
            foreach (string name in new[] { "TakeA", "TakeB" })
            {
                AnimationClip clip = Clip(name);
                Assert.That(clip.length, Is.EqualTo(1f).Within(1e-3f), "its take's, whatever its effects");
                EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
                Assert.That(bindings.Where(b => typeof(MonoBehaviour).IsAssignableFrom(b.type) || b.type == typeof(GameObject)), Is.Empty);
                EditorCurveBinding[] shown = bindings.Where(b => b.propertyName == "m_Enabled").ToArray();
                Assert.That(shown.Select(b => b.path), Is.EquivalentTo(new[] { "crowd/kidA", "crowd/kidB" }), "Unity's import of the node's FBX Visibility");
                foreach (EditorCurveBinding each in shown)
                    foreach (float at in new[] { 0f, 0.4f, 0.6f, 1f })
                        Assert.That(AnimationUtility.GetEditorCurve(clip, each).Evaluate(at) >= 0.5f,
                                    Is.EqualTo(At(model, name, "crowd", EffectChannel.Visibility, at) >= 0.5f), $"{name} {each.path} at {at} s");
            }
        }

        [Test]
        public void A_clip_renamed_or_split_in_the_animation_tab_plays_its_part_of_its_take()
        {
            Import();
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var cuts = importer.defaultClipAnimations.ToList();
            cuts.Single(c => c.takeName == "TakeA").name = "Away";
            var b = cuts.Single(c => c.takeName == "TakeB");
            float half = (b.firstFrame + b.lastFrame) / 2f;
            cuts.Add(new ModelImporterClipAnimation { name = "Back 2", takeName = "TakeB", firstFrame = half, lastFrame = b.lastFrame });
            b.name = "Back 1";
            b.lastFrame = half;
            importer.clipAnimations = cuts.ToArray();
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            Assert.That(At(model, "Away", "box", EffectChannel.Opacity, 1f), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(At(model, "Back 1", "box", EffectChannel.Opacity, 0.5f), Is.EqualTo(0.5f).Within(1e-3f), "the first half of the take");
            Assert.That(At(model, "Back 2", "box", EffectChannel.Opacity, 0f), Is.EqualTo(0.5f).Within(1e-3f), "on from there");
            Assert.That(At(model, "Back 2", "box", EffectChannel.Opacity, 0.5f), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(At(model, "Back 1", "crowd", EffectChannel.Visibility, 0.3f), Is.EqualTo(0f), "the step is the second half's");
        }

        [Test]
        public void A_tinted_material_takes_its_states_and_its_tint_plays_on_the_tracks_tint()
        {
            GameObject model = ImportFile(EffectsFbx.WriteStates(EffectsFbx.StatesRecord));
            const string at = "data_export/lensMat_led";
            var track = model.transform.Find(at).GetComponent<EmissionTrack>();
            Assert.That(track.states.Select(s => s.name), Is.EqualTo(new[] { "off", "green" }), "the record's states, in order");
            Stage.AssertRgb(track.states[1].tint, new Color(0f, 1f, 0f), "a state's tint, linear as the record states it");
            Assert.That(track.states[0].weight, Is.EqualTo(0f));
            Assert.That(track.strength, Is.EqualTo(3f));
            Assert.That(At(model, "TakeA", at, EffectChannel.Emission, 0.25f), Is.EqualTo(0f).Within(1e-4f), "off");
            Assert.That(At(model, "TakeA", at, EffectChannel.Emission, 0.75f), Is.EqualTo(1f).Within(1e-4f), "on");
            Assert.That(At(model, "TakeA", at, EffectChannel.TintRed, 0.25f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(At(model, "TakeA", at, EffectChannel.TintRed, 0.75f), Is.EqualTo(0f).Within(1e-4f), "green from 0.5 s");
            Assert.That(At(model, "TakeA", at, EffectChannel.TintGreen, 0.75f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(At(model, "TakeA", at, EffectChannel.TintBlue, 0.75f), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void An_entry_with_states_alone_gets_its_track_under_the_carrier_to_switch()
        {
            GameObject model = ImportFile(EffectsFbx.WriteStates(EffectsFbx.StatesAloneRecord));
            var track = model.transform.Find("data_export/lensMat_led")?.GetComponent<EmissionTrack>();
            Assert.That(track, Is.Not.Null, "under the node the record was read off, as a keyed one's");
            Assert.That(track.states.Select(s => s.name), Is.EqualTo(new[] { "off", "green" }));
            Assert.That(track.SetState("green"), Is.True);
            Stage.AssertRgb(track.tint, new Color(0f, 1f, 0f), "switched by name");
            Assert.That(model.GetComponent<RenderEffectsPlayer>(), Is.Null, "no take animates anything");
        }

        [Test]
        public void A_stated_tint_rests_the_track_at_the_weight_the_delivered_material_shows()
        {
            using (var stage = new Stage())
            {
                var material = stage.Lit("lens_led", new LitSurface { emission = new Color(0f, 1.5f, 0f) });
                var model = stage.Node("Board");
                model.AddComponent<Animator>();
                var lens = stage.Renderer("Lens", model.transform, material);
                var track = stage.Node("lens_led", model.transform).AddComponent<EmissionTrack>();
                var entry = new RenderEffectsRecord.Shape.Material
                {
                    material = "lens_led", emission_color = new[] { 1.0, 1.0, 1.0 }, emission_strength = 3.0, tint = new[] { 0.0, 1.0, 0.0 },
                };
                DeliveredEffects.Fill(track, material, entry, stage.Host);
                Stage.AssertRgb(track.tint, new Color(0f, 1f, 0f), "the record's tint");
                Assert.That(track.weight, Is.EqualTo(0.5f).Within(1e-4f), "green 1.5 over white x 3 x green");
                track.Apply();
                Assert.That(lens.sharedMaterial, Is.SameAs(material), "at rest: the delivered material, shared");

                entry.tint = null;
                DeliveredEffects.Fill(track, material, entry, stage.Host);
                Stage.AssertRgb(track.tint, Color.white, "no tint stated: white");
            }
        }

        [Test]
        public void The_import_makes_one_twin_per_material_and_state_into_the_model()
        {
            GameObject model = Import();
            var effects = model.GetComponentsInChildren<RenderEffect>(true);
            MaterialTwins table = effects[0].twins;
            Assert.That(table, Is.Not.Null);
            Assert.That(effects.Select(e => e.twins).Distinct(), Is.EqualTo(new[] { table }), "one table for the model's effects");
            Assert.That(AssetDatabase.GetAssetPath(table), Is.EqualTo(Model), "the model's own, rebuilt with it");
            var made = table.twins.Select(t => (t.original.name, t.state)).ToArray();
            Assert.That(made, Is.EquivalentTo(new[]
            {
                ("boxMat", TwinState.Blended), ("slotA", TwinState.Blended), ("slotB", TwinState.Blended),
                ("glowMat", TwinState.Glowing), ("hullMat_signal", TwinState.Emitting),
            }), "per material, each state its effects can ask for");
            foreach (var twin in table.twins)
                Assert.That(AssetDatabase.GetAssetPath(twin.template), Is.EqualTo(Model), $"{twin.template.name}: a sub-asset");
            var kid = model.transform.Find("crowd/kidA").GetComponent<Renderer>();
            Assert.That(table.twins.Select(t => t.original), Has.None.SameAs(kid.sharedMaterial), "nothing for a renderer no effect covers");
        }

        [Test]
        public void An_instance_the_runtime_wears_is_its_templates_and_the_model_rests_on_its_originals()
        {
            GameObject model = Import();
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                var box = instance.transform.Find("box");
                var renderer = box.GetComponent<Renderer>();
                Material original = renderer.sharedMaterial;
                var fade = box.GetComponent<Fade>();
                fade.alpha = 0.5f;
                fade.Apply();
                Material template = fade.twins.Template(original, TwinState.Blended);
                Assert.That(renderer.sharedMaterial, Is.Not.SameAs(template), "instanced, never worn itself");
                Assert.That(renderer.sharedMaterial.shaderKeywords, Is.EquivalentTo(template.shaderKeywords), "the template's variant");
                fade.alpha = 1f;
                fade.Apply();
                Assert.That(renderer.sharedMaterial, Is.SameAs(original));
                fade.Release();
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Over_the_imported_model_each_effect_shows_on_its_own_renderers_and_rests_on_the_originals()
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(Import());
            var made = new System.Collections.Generic.List<Object> { instance };
            try
            {
                Renderer Part(string path) => instance.transform.Find(path).GetComponent<Renderer>();
                Material[] slots = Part("twoslot").sharedMaterials;
                var twoslot = instance.transform.Find("twoslot").GetComponent<Fade>();
                twoslot.alpha = 0.5f;
                twoslot.Apply();
                Material[] faded = Part("twoslot").sharedMaterials;
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(faded[i].name, Is.EqualTo(slots[i].name + " (Blended)"), $"slot {i}: its own material's twin");
                    Stage.AssertRgb(faded[i].color, slots[i].color, $"slot {i} keeps its own color");
                    Assert.That(faded[i].color.a, Is.EqualTo(slots[i].color.a * 0.5f).Within(1e-4f));
                }
                twoslot.alpha = 0f;
                twoslot.Apply();
                Assert.That(Part("twoslot").forceRenderingOff, Is.True, "hidden at 0");
                twoslot.alpha = 1f;
                twoslot.Apply();
                Assert.That(Part("twoslot").sharedMaterials, Is.EqualTo(slots), "the shared originals at rest");
                Assert.That(Part("twoslot").forceRenderingOff, Is.False);

                Material glowMat = Part("glow").sharedMaterial;
                var glow = instance.transform.Find("glow").GetComponent<Highlight>();
                glow.intensity = 1f;
                glow.Apply();
                Assert.That(Part("glow").sharedMaterial.name, Is.EqualTo(glowMat.name + " (Glowing)"));
                glow.intensity = 0f;
                glow.Apply();
                Assert.That(Part("glow").sharedMaterial, Is.SameAs(glowMat));

                Material signal = Part("hull").sharedMaterials[0], hullMat = Part("hull").sharedMaterials[1];
                var track = instance.transform.Find("data_export/hullMat_signal").GetComponent<EmissionTrack>();
                track.weight = 0.5f;
                track.Apply();
                Material lit = Part("hull").sharedMaterials[0];
                Assert.That(lit.name, Is.EqualTo(signal.name + " (Emitting)"));
                var host = RenderPipelineHosts.Current;
                Stage.AssertRgb(MaterialColor.Get(lit, host.Lit.EmissionColor), new Color(1f, 0.5f, 0.25f),
                                "the record's color x strength 2 x weight 0.5");
                Assert.That(Part("hull").sharedMaterials[1], Is.SameAs(hullMat), "the other slot keeps its material");

                // A Fade a person adds over the delivered group: its two renderers share one twin.
                var crowd = instance.transform.Find("crowd").gameObject.AddComponent<Fade>();
                crowd.alpha = 0.5f;
                crowd.Apply();
                Assert.That(Part("crowd/kidA").sharedMaterial, Is.SameAs(Part("crowd/kidB").sharedMaterial),
                            "one twin per material, shared by every renderer the root covers");
                Assert.That(crowd.writer.InstanceCount, Is.EqualTo(1));
                foreach (RenderEffect effect in instance.GetComponentsInChildren<RenderEffect>(true)) effect.Release();
                Assert.That(Part("crowd/kidA").HasPropertyBlock(), Is.False);
            }
            finally
            {
                foreach (Object o in made) Object.DestroyImmediate(o);
            }
        }

        [Test]
        public void The_importer_writes_after_every_material_writer()
            => Assert.That(new RenderEffectsImporter().GetPostprocessOrder(), Is.EqualTo(Core.ImportOrder.AfterMaterialDescriptions));

        [Test]
        public void A_v2_record_is_refused_with_its_fix_and_nothing_is_added()
        {
            LogAssert.Expect(LogType.Warning, new Regex("render_effects record v2; unitytk reads v3 only.*export the delivery again"));
            GameObject model = ImportFile(EffectsFbx.Write("{\"version\": 2, \"tracks\": [{\"node\": \"box\", \"channels\": [\"opacity\"]}]}"));
            Assert.That(model.GetComponentsInChildren<RenderEffect>(true), Is.Empty);
            Assert.That(model.GetComponent<RenderEffectsPlayer>(), Is.Null);
        }

        [Test]
        public void A_key_of_another_shape_refuses_the_record_whole()
        {
            LogAssert.Expect(LogType.Warning, new Regex("render_effects.*\\[seconds, value, \"step\" or \"linear\"\\]"));
            string record = EffectsFbx.Record.Replace("\"step\"", "\"eased\"");
            GameObject model = ImportFile(EffectsFbx.Write(record));
            Assert.That(model.GetComponentsInChildren<RenderEffect>(true), Is.Empty);
        }

        [Test]
        public void A_model_that_imports_no_animation_says_so_and_keeps_its_components()
        {
            Import();
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.importAnimation = false;
            LogAssert.Expect(LogType.Warning, new Regex("carries 10 render effect curve\\(s\\) but imports no animation.*Import Animation on"));
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            Assert.That(model.GetComponent<RenderEffectsPlayer>(), Is.Null);
            Assert.That(model.transform.Find("box").GetComponent<Fade>(), Is.Not.Null, "for a game to set");
        }

        [Test]
        public void A_node_unity_folds_into_the_models_root_is_said()
        {
            // Measured: a file whose one top-level node holds the carrier imports with that node as the root.
            LogAssert.Expect(LogType.Warning, new Regex(
                "animates the node 'lamp', which the model has none of: its effects are left out.*put it under a group"));
            GameObject model = ImportFile(EffectsFbx.WriteSingle());
            Assert.That(model.GetComponent<MeshRenderer>(), Is.Not.Null, "the node is the root, named after the file");
            Assert.That(model.GetComponentsInChildren<RenderEffect>(true), Is.Empty, "no effect on the model's root");
            Assert.That(AnimationUtility.GetCurveBindings(Clip("TakeA")).Where(b => b.path.Length == 0 && b.propertyName == "m_Enabled"), Is.Not.Empty,
                        "Unity's own curve of the node's Visibility kept");
        }

        [Test]
        public void A_namespaced_delivery_joins_each_name_as_unity_imports_it()
        {
            GameObject model = ImportFile(EffectsFbx.Write(EffectsFbx.NamespacedRecord, "ns:"));
            Transform box = model.GetComponentsInChildren<Transform>(true).Single(t => M3trik.Unitytk.Core.RecordNames.Leaf(t.name) == "box");
            Assert.That(box.GetComponent<Fade>(), Is.Not.Null, $"the node's track, on '{box.name}'");
            Assert.That(At(model, "TakeA", box.name, EffectChannel.Opacity, 1f), Is.EqualTo(0f).Within(1e-4f));
            Transform holder = model.transform.Find("data_export/hullMat_signal");
            Assert.That(holder, Is.Not.Null, "the material's track, named by its leaf");
            Assert.That(holder.GetComponent<EmissionTrack>().material.name, Is.EqualTo("ns_hullMat_signal"),
                        "on the material Unity's import names 'ns:hullMat_signal' (measured)");
            Assert.That(At(model, "TakeA", "data_export/hullMat_signal", EffectChannel.Emission, 1f), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void Of_nodes_sharing_a_leaf_the_exact_name_is_joined_and_a_tie_is_said_never_guessed()
        {
            GameObject model = ImportFile(EffectsFbx.WriteSharedLeaves("a:box"));
            Assert.That(model.transform.Find("a:box").GetComponent<Fade>(), Is.Not.Null);
            Assert.That(model.transform.Find("b:box").GetComponent<Fade>(), Is.Null, "not its namesake");

            LogAssert.Expect(LogType.Warning, new Regex("animates the node 'box', and several are named so \\(a:box, b:box\\): its effects are left out"));
            model = ImportFile(EffectsFbx.WriteSharedLeaves("box"));
            Assert.That(model.GetComponentsInChildren<Fade>(true), Is.Empty);
        }

        [Test]
        public void Each_animated_node_name_binds_alone_as_the_format_says()
        {
            // The render_effects record is none of the format's lists of objects: 'box' joins the one node its leaf
            // names though 'a:box' names it exactly.
            var said = new System.Collections.Generic.List<string>();
            Application.LogCallback hear = (text, trace, type) => said.Add(text);
            Application.logMessageReceived += hear;
            GameObject model;
            try
            {
                model = ImportFile(EffectsFbx.WriteOneBox("a:box", "box"));
            }
            finally
            {
                Application.logMessageReceived -= hear;
            }
            Assert.That(said.Where(s => s.Contains("animates the node 'box'")), Is.Empty, "bound, not left out");
            Assert.That(model.transform.Find("a:box").GetComponent<Fade>(), Is.Not.Null);
        }

        [Test]
        public void A_file_without_the_record_keeps_unitys_import()
        {
            GameObject model = ImportFile(EffectsFbx.Write(null));
            Assert.That(model.GetComponentsInChildren<RenderEffect>(true), Is.Empty);
            Assert.That(model.GetComponent<RenderEffectsPlayer>(), Is.Null);
        }
    }
}
