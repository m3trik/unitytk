using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.AnimationAudio;
using M3trik.Unitytk.ArticulatedRig;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Lightmaps;
using M3trik.Unitytk.Looks;
using M3trik.Unitytk.RenderEffects;
using M3trik.Unitytk.ShadowPlane;
using M3trik.Unitytk.Shots;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Tools.Deliveries.Tests
{
    /// <summary>
    /// A GLB another writer made from the published format alone (<c>foreign.glb.bytes</c>, beside this file, written by
    /// <c>unitytk/tests/write_foreign_glb.py</c>, which imports nothing of the workspace), imported by the stand-in GLB
    /// importer, placed and given its records: a dry run, the run, and a repeat. Each record is built as the file states it,
    /// the dry run plans what the run makes, and the repeat changes nothing.
    /// </summary>
    public class ForeignDeliveryTests
    {
        const string Folder = "Assets/UnitytkForeignDeliveryTests";
        const string Glb = Folder + "/foreign.glb";
        const string Fixture = "Packages/com.m3trik.unitytk/Tools/Deliveries/Tests/foreign.glb.bytes";

        GameObject _placed;
        OpContext _dry, _live, _again;
        bool _planned, _made, _repeated;
        readonly List<(LogType type, string text)> _heard = new List<(LogType, string)>();

        void Hear(string text, string stack, LogType type) => _heard.Add((type, text));

        [OneTimeSetUp]
        public void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Folder + "/Scene.unity");
            byte[] glb = AssetDatabase.LoadAssetAtPath<TextAsset>(Fixture).bytes;
            Application.logMessageReceived += Hear;
            try
            {
                _placed = (GameObject)PrefabUtility.InstantiatePrefab(GlbDelivery.Import(Glb, glb));
                _planned = PlacedRecords.Attach(_placed, _dry = new OpContext(dryRun: true));
                _made = PlacedRecords.Attach(_placed, _live = new OpContext());
                _repeated = PlacedRecords.Attach(_placed, _again = new OpContext(dryRun: true));
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
        }

        [OneTimeTearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
        }

        Transform Node(string path) => _placed.transform.Find(path);

        static string Keys(AnimationCurve curve) => string.Join(" ", curve.keys.Select(k => $"{k.time:0.###}:{k.value:0.###}"));

        static string Plans(OpContext ctx) => string.Join("\n", ctx.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"));

        /// <summary>
        /// What the file states that the project does not build, said in each run's outcome: on a pipeline that lights
        /// by no rendering layer (Built-in), its lights also reach the renderers its maps light.
        /// </summary>
        static string[] Unbuilt => new[]
            {
                ShadowPlaneActions.UntargetedCode, LooksActions.UnknownToneMappingCode, RenderEffectsActions.UnappliedStrengthCode,
            }
            .Concat(RenderPipelineHosts.Current is { LightsByLayer: true } ? new string[0] : new[] { LightmapsActions.UnlayeredCode })
            .ToArray();

        [Test]
        public void The_dry_run_plans_what_the_run_makes_and_a_repeat_changes_nothing()
        {
            Assert.That((_planned, _made, _repeated), Is.EqualTo((true, true, false)));
            Assert.That(Plans(_live), Is.EqualTo(Plans(_dry)), "the plan names every change the run makes");
            Assert.That(_again.Changes, Is.Empty, Plans(_again));
            Assert.That(PlacedRecords.Of(Glb), Is.EquivalentTo(new[]
            {
                UnitytkRecords.Animation, UnitytkRecords.Audio, UnitytkRecords.RenderEffects, UnitytkRecords.Lightmaps,
                UnitytkRecords.Shadows, UnitytkRecords.Articulation, UnitytkRecords.Rendering,
            }), "the records the format defines, and no other");
            // What the file states that the project does not build is said in each run's outcome, never in the Console.
            foreach (OpContext ctx in new[] { _dry, _live, _again })
                Assert.That(ctx.Issues.Select(i => i.code), Is.EquivalentTo(Unbuilt));
            // Unity 6.7 says of the settings file it has just written for any scripted importer's asset that it is too old.
            Assert.That(_heard.Where(l => l.type != LogType.Log && !l.text.Contains("contains a ScriptedImporter object at version"))
                              .Select(l => l.text), Is.Empty);
        }

        [Test]
        public void Two_placements_in_one_run_say_each_thing_once()
        {
            // Both selected: each action reads the file once a placement, and says what it finds once in the run.
            var second = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Glb));
            try
            {
                var both = new OpContext(dryRun: true);
                PlacedRecords.Attach(_placed, both);
                PlacedRecords.Attach(second, both);
                Assert.That(both.Issues.Select(i => i.code), Is.EquivalentTo(Unbuilt), string.Join("\n", both.Issues.Select(i => i.code + ": " + i.message)));
            }
            finally
            {
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void Its_embedded_media_are_extracted_as_its_run_says_and_said_nowhere_else()
        {
            // Each action that needs a file the model holds asks to write it, the run's line of it: the extraction said
            // a line of its own in the Console beside it.
            List<string> asked = _live.Changes.Where(c => c.kind == "write" && c.action.StartsWith("extract the ")).Select(c => c.action).ToList();
            Assert.That(asked, Has.Exactly(1).Matches<string>(a => a.Contains("lightmap file")), string.Join("\n", asked));
            Assert.That(asked, Has.Exactly(1).Matches<string>(a => a.Contains("horizon map")), string.Join("\n", asked));
            Assert.That(_heard.Select(l => l.text).Where(t => t.Contains("embedded media")), Is.Empty);
        }

        [Test]
        public void Its_glowing_paint_is_said_to_show_the_strength_its_importer_did_not_apply()
        {
            // The stand-in shows the bare factor, as glTFast 6.21 does: the file's strength of 2 is named, once per outcome,
            // with the clips that rest on it (Close keys none of Paint's emission).
            foreach (OpContext ctx in new[] { _dry, _live, _again })
                Assert.That(ctx.Issues.Where(i => i.code == RenderEffectsActions.UnappliedStrengthCode).Select(i => i.message),
                            Has.Exactly(1).Matches<string>(m => m.Contains("'Paint' shows (1, 0.5, 0) where the file states (2, 1, 0), 50% of the light it states")
                                                                && m.Contains("The emission clips of 'Paint' rest at the shown value")));
        }

        [Test]
        public void A_record_key_the_format_does_not_define_is_ignored_without_a_word()
        {
            Assert.That(Provided.One<IRecordSource>().Record(Glb, "weather"), Does.Contain("overcast"), "the file carries it");
            Assert.That(PlacedRecords.Of(Glb), Has.No.Member("weather"), "no reader asks for it");
            Assert.That(new[] { _dry, _live, _again }.SelectMany(c => c.Issues).Select(i => i.message), Has.None.Contains("weather"));
            Assert.That(_heard.Select(l => l.text).Where(t => t.Contains("weather") || t.Contains("asked for by no reader")), Is.Empty);
        }

        [Test]
        public void Its_two_shots_are_joined_to_their_clips()
        {
            List<Shot> shots = _placed.GetComponent<ShotList>().entries;
            Assert.That(shots.Select(s => (s.clip != null ? s.clip.name : null, s.description)), Is.EqualTo(new[]
            {
                ("Open", "The cabinet door swings open; the crate glows and a chime sounds."),
                ("Close", "The door swings shut; the crate is taken away."),
            }));
            Assert.That(shots.Select(s => s.TryGetMetadata("section", out string section) && s.TryGetMetadata("step", out string step) ? section + " " + step : null),
                        Is.EqualTo(new[] { "\"A\" 1", "\"A\" 2" }));
        }

        [Test]
        public void Its_sound_plays_in_its_clip_at_its_times()
        {
            AnimationCue cue = _placed.GetComponent<AnimationAudioPlayer>().cues.Single();
            Assert.That(cue.clip, Is.SameAs(_placed.GetComponent<ShotList>().entries[0].clip), "the shot Open's clip");
            Assert.That((cue.sound.name, cue.sound is AudioClip), Is.EqualTo(("chime", true)));
            Assert.That((cue.time, cue.offset, cue.stop), Is.EqualTo((0.5f, 0f, 1.1f)));
        }

        [Test]
        public void Its_render_effects_play_their_curves_on_their_targets()
        {
            Highlight highlight = Node("Crate").GetComponent<Highlight>();
            EmissionTrack paint = _placed.GetComponentsInChildren<EmissionTrack>(true).Single();
            Assert.That((highlight != null, paint.material.name, paint.strength), Is.EqualTo((true, "Paint", 2f)));
            Assert.That(paint.states.Select(s => (s.name, s.weight)), Is.EqualTo(new[] { ("on", 1f), ("off", 0f) }));
            List<EffectCurve> curves = _placed.GetComponent<RenderEffectsPlayer>().curves;
            Assert.That(curves.Select(c => (c.clip.name, c.target, c.channel)), Is.EquivalentTo(new (string, Component, EffectChannel)[]
            {
                ("Open", highlight, EffectChannel.Highlight), ("Close", Node("Crate"), EffectChannel.Visibility),
                ("Open", paint, EffectChannel.Emission), ("Close", paint, EffectChannel.Emission),
            }));
            string Of(string clip, EffectChannel channel) => Keys(curves.Single(c => c.clip.name == clip && c.channel == channel).curve);
            Assert.That(Of("Open", EffectChannel.Highlight), Is.EqualTo("0:0 1:1 2:0"));
            Assert.That(Of("Close", EffectChannel.Visibility), Is.EqualTo("0:1 1:0 2:0"));
            Assert.That(Of("Open", EffectChannel.Emission), Is.EqualTo("0:0 2:1"));
            // The clip that keys no emission holds the material's resting weight, as the importer showed it and unchanged: the
            // file states Paint at strength 2 (its factor (1, 0.5, 0) x 2 over the record's color (1, 0.5, 0) x 2, weight 1),
            // which the stand-in, as glTFast 6.21, does not apply, so it rests at half (said: UnappliedStrengthCode).
            Keyframe rest = curves.Single(c => c.clip.name == "Close" && c.channel == EffectChannel.Emission).curve.keys.Single();
            Assert.That((rest.time, rest.value), Is.EqualTo((0f, paint.weight)), "the material's resting weight");
            Assert.That(paint.weight, Is.EqualTo(0.5f).Within(1e-4f), "the shown emission over the stated light, uncorrected");
        }

        [Test]
        public void Both_lightmapped_renderers_are_bound_and_its_reflection_probe_is_made()
        {
            LightmapSet set = _placed.GetComponent<LightmapSet>();
            Assert.That(set.maps.Select(m => m.color.name), Is.EqualTo(new[] { "floor_lightmap", "cabinet_lightmap" }));
            Assert.That(set.receivers.Select(r => (r.renderer.name, r.map, r.scaleOffset)), Is.EqualTo(new[]
            {
                ("Floor", 0, new Vector4(1f, 1f, 0f, 0f)), ("Cabinet", 1, new Vector4(1f, 1f, 0f, 0f)),
            }));
            string floor = AssetDatabase.GetAssetPath(set.maps[0].color);
            Assert.That(File.ReadAllBytes(floor).Take(4), Is.EqualTo(new byte[] { 0x76, 0x2f, 0x31, 0x01 }), "the PNG picture made the EXR its name says");

            ReflectionProbe probe = set.probe;
            ImportScaleCheck.Near(probe.transform.localPosition, new Vector3(0f, 1.2f, 0f), "the capture point");
            ImportScaleCheck.Near(probe.size, new Vector3(4f, 3f, 4f) * 1.0025f, "its box");
            ImportScaleCheck.Near(probe.center, new Vector3(0f, 0.3f, 0f), "the box's middle, from the probe");
            Assert.That((probe.mode, probe.boxProjection), Is.EqualTo((UnityEngine.Rendering.ReflectionProbeMode.Custom, true)));
            Assert.That(AssetDatabase.GetAssetPath(probe.customBakedTexture), Is.EqualTo(Folder + "/foreign_glb Probe.exr"), "made of the EXR panorama");
        }

        [Test]
        public void Its_shadow_plane_is_bound_to_its_source_and_contact_and_says_it_has_no_target()
        {
            var plane = Node("CrateShadow").GetComponent<M3trik.Unitytk.ShadowPlane.ShadowPlane>();
            Assert.That((plane.source, plane.contact), Is.EqualTo((Node("Lamp").GetComponent<Light>(), Node("Crate"))), "the file's light and the crate");
            Assert.That(plane.radius, Is.EqualTo(0.353553f).Within(1e-5f), "half the crate's footprint's diagonal, in meters");
            Assert.That(plane.height, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That((plane.horizonMap.name, plane.horizonMap.width, plane.horizonMap.height), Is.EqualTo(("crate_horizon", 48, 16)));
            ImportScaleCheck.Near(plane.horizonFrameA, Vector3.left, "the record's +X, mirrored as the GLB's import mirrors it");
            // The contact is the crate itself, at the model's root: the format names no target, so none is taken, and it is said.
            Assert.That(plane.target == null, "no target");
            Assert.That(_live.Issues.Single(i => i.code == ShadowPlaneActions.UntargetedCode).message,
                        Does.Contain("'CrateShadow' has no target").And.Contain("'Crate'").And.Contain("skip it"));
        }

        [Test]
        public void A_target_set_by_hand_on_its_shadow_plane_is_kept_by_the_next_run()
        {
            var second = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Glb));
            try
            {
                PlacedRecords.Attach(second, new OpContext());
                Transform crate = second.transform.Find("Crate");
                var plane = second.transform.Find("CrateShadow").GetComponent<M3trik.Unitytk.ShadowPlane.ShadowPlane>();
                plane.target = crate;  // the remedy the run gave
                var again = new OpContext();
                PlacedRecords.Attach(second, again);
                Assert.That(plane.target, Is.SameAs(crate), "a person's target, where the file names none");
                Assert.That(again.Issues.Select(i => i.code), Has.No.Member(ShadowPlaneActions.UntargetedCode));
            }
            finally
            {
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void Rebake_stale_says_the_plane_it_skips_for_want_of_a_target()
        {
            var plan = new OpContext(dryRun: true);
            ShadowPlaneActions.RebakeStale(plan);
            Assert.That(plan.Issues.Where(i => i.code == ShadowPlaneActions.NoTargetCode).Select(i => i.message),
                        Has.Exactly(1).Matches<string>(m => m.Contains("'CrateShadow'") && m.Contains("set each one's Target")));
        }

        [Test]
        public void Its_door_rests_where_the_file_puts_it_and_turns_within_its_limits()
        {
            var rig = Node("Cabinet").GetComponent<M3trik.Unitytk.ArticulatedRig.ArticulatedRig>();
            ArticulatedJoint door = Node("Cabinet/Door").GetComponent<ArticulatedJoint>();
            Assert.That(rig.joints, Is.EqualTo(new[] { door }));
            Assert.That(rig.grabs.Select(g => (g.part, g.joint)), Is.EqualTo(new[] { (Node("Cabinet/Door/Knob"), door) }));
            Assert.That(Node("Cabinet/Door/Knob").GetComponent<MeshCollider>(), Is.Not.Null, "a collider to grab it by");
            Assert.That(door.parent == null, "a root joint");
            ImportScaleCheck.Near(door.restPosition, new Vector3(0.3f, 0f, 0.2f), "its rest, X mirrored as the GLB's import mirrors it");
            ImportScaleCheck.Near(door.transform.localPosition, door.restPosition, "the node where its record puts it, both mirrored alike");
            Assert.That(door.channels.Select(c => (c.axis, c.hasMin, c.min, c.hasMax, c.max)),
                        Is.EqualTo(new[] { (ArticulatedJoint.Axis.Ry, true, 0f, true, 110f) }), "the record's -110..0 about Y, mirrored");
        }
    }
}
