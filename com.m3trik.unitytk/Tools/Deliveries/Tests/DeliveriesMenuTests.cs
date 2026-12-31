using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using M3trik.Unitytk.AnimationAudio;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.RenderEffects;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Tools.Deliveries.Tests
{
    /// <summary>
    /// A delivery another importer made a model of: its import says what it carries, and the menu gives its placed model
    /// all of it, the sounds and the effects at once, in one undo step; a second run changes nothing.
    /// </summary>
    public class DeliveriesMenuTests
    {
        const string Folder = "Assets/UnitytkDeliveriesMenuTests";
        const string Glb = Folder + "/door.glb";

        GameObject _model;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            string sound = Path.Combine(Folder, "knock.wav");
            Wav.Write(sound, 0.5f);
            byte[] knock = File.ReadAllBytes(sound);
            string digest;
            using (SHA256 sha = SHA256.Create()) digest = string.Concat(sha.ComputeHash(knock).Select(b => b.ToString("x2")));
            File.Delete(sound);
            LogAssert.Expect(LogType.Log, new Regex("door.glb: carries records its importer does not read .*animation.*Attach Records"));
            _model = new GlbDelivery().Node("Door", "doorMat").Take("Open", 1f).File("knock.wav", knock)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [{\"clip\": \"Open\"}]}")
                .Record("audio", "{\"version\": 3, \"cues\": [{\"clip\": \"Open\", \"sound\": \"knock.wav\", \"time\": 0.25, \"offset\": 0, \"stop\": 0.75}], " +
                                 "\"media\": {\"knock.wav\": \"" + digest + "\"}}")
                .Record("render_effects", "{\"version\": 4, \"tracks\": [], \"curves\": [{\"clip\": \"Open\", \"target\": \"Door\", \"target_id\": \"Door\", " +
                                          "\"channel\": \"opacity\", \"keys\": [[0, 1, \"linear\"], [1, 0, \"linear\"]]}]}")
                .Import(Glb);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
        }

        [Test]
        public void A_placed_model_gets_all_its_delivery_carries_in_one_undo_step()
        {
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(_model);
            var plan = new OpContext(dryRun: true);
            Assert.That(PlacedRecords.Attach(placed, plan), Is.True);
            Assert.That(plan.Changes, Is.Not.Empty);
            Assert.That(placed.GetComponents<TakePlayer>(), Is.Empty, "a dry run adds nothing");

            // Named twice, by its root and by a part of it: one model.
            Assert.That(DeliveriesMenu.Attach(new[] { placed, placed.transform.Find("Door").gameObject }), Is.EqualTo(1));
            Assert.That(placed.GetComponent<AnimationAudioPlayer>().cues.Single().sound.name, Is.EqualTo("knock"));
            Assert.That(placed.GetComponent<RenderEffectsPlayer>().curves.Single().channel, Is.EqualTo(EffectChannel.Opacity));
            Assert.That(placed.GetComponentInChildren<Fade>(true), Is.Not.Null);
            Assert.That(AssetDatabase.FindAssets("t:MaterialTwins").Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("door")),
                        Is.EqualTo(new[] { Folder + "/door_glb Twins.asset" }), "beside the file");

            Assert.That(DeliveriesMenu.Attach(new[] { placed }), Is.Zero, "it has them");
            Undo.PerformUndo();
            Assert.That(placed.GetComponentsInChildren<TakePlayer>(true), Is.Empty);
        }

        [Test]
        public void One_timeline_whose_shot_clips_are_gone_is_whole_again_after_one_run()
        {
            // The sounds and effects are placed on the clips of the shots: placed before those were cut again, they took a second run.
            LogAssert.Expect(LogType.Log, new Regex("door.glb: carries records its importer does not read"));
            GameObject model = new GlbDelivery().Node("Door", "doorMat").Take("timeline", 2f)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [{\"clip\": \"Open\", \"start\": 1, \"end\": 2}]}")
                .Record("render_effects", "{\"version\": 4, \"tracks\": [], \"curves\": [{\"clip\": \"Open\", \"target\": \"Door\", \"target_id\": \"Door\", " +
                                          "\"channel\": \"opacity\", \"keys\": [[0, 1, \"linear\"], [1, 0, \"linear\"]]}]}")
                .Import(Glb);
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(model);
            Assert.That(PlacedRecords.Attach(placed), Is.True);
            AssetDatabase.DeleteAsset(ShotClips.PathOf(Glb));
            Assert.That(PlacedRecords.Attach(placed), Is.True);
            Assert.That(placed.GetComponent<RenderEffectsPlayer>().curves.Select(c => c.clip != null ? c.clip.name : "a clip that is gone"),
                        Is.EquivalentTo(new[] { "Open", "timeline" }));
            var again = new OpContext(dryRun: true);
            Assert.That(PlacedRecords.Attach(placed, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
        }

        // The warnings and errors the Console hears while it runs.
        static List<string> Heard(System.Action run)
        {
            var heard = new List<string>();
            void Hear(string text, string stack, LogType type)
            {
                if (type != LogType.Log) heard.Add(text);
            }
            Application.logMessageReceived += Hear;
            try
            {
                run();
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
            return heard;
        }

        // A dry run, the run and a repeat of Attach Records on the placed model.
        static OpContext[] Runs(GameObject placed, out List<string> heard)
        {
            var runs = new[] { new OpContext(dryRun: true), new OpContext(), new OpContext(dryRun: true) };
            heard = Heard(() =>
            {
                foreach (OpContext run in runs) PlacedRecords.Attach(placed, run);
            });
            return runs;
        }

        [Test]
        public void A_record_this_unitytk_does_not_read_is_said_once_in_each_runs_outcome_and_nowhere_else()
        {
            // Each reader that read it said it in the Console, in a dry run and a repeat too.
            const string old = Folder + "/old.glb";
            string[] keys =
            {
                UnitytkRecords.Animation, UnitytkRecords.Audio, UnitytkRecords.RenderEffects, UnitytkRecords.Lightmaps,
                UnitytkRecords.Rendering, UnitytkRecords.Shadows, UnitytkRecords.Articulation,
            };
            GlbDelivery delivery = new GlbDelivery().Node("Door", "doorMat").Take("Open", 1f);
            foreach (string key in keys) delivery.Record(key, "{\"version\": 99}");
            GameObject model = delivery.Import(old);
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (OpContext run in Runs(placed, out List<string> heard))
            {
                List<string> refused = run.Issues.Where(i => i.code == PlacedRecords.RefusedCode).Select(i => i.message).ToList();
                string said = string.Join("\n", refused);
                Assert.That(refused, Has.Count.EqualTo(keys.Length), said);
                foreach (string key in keys)
                    Assert.That(refused, Has.Exactly(1).Matches<string>(m => m.Contains($"'{old}' carries the {key} record v99")), said);
                Assert.That(heard, Is.Empty, "nothing in the Console");
            }

            // Two placements of it in one run (both selected): each record is said once.
            var both = new OpContext(dryRun: true);
            PlacedRecords.Attach(placed, both);
            PlacedRecords.Attach((GameObject)PrefabUtility.InstantiatePrefab(model), both);
            Assert.That(both.Issues.Count(i => i.code == PlacedRecords.RefusedCode), Is.EqualTo(keys.Length));
        }

        [Test]
        public void An_emission_strength_its_importer_did_not_apply_is_named_once_in_each_runs_outcome()
        {
            const string lamp = Folder + "/lamp.glb";
            // A strength above 1, none (1), 0, below 1, and one on a factor of a thousandth.
            GlbDelivery Delivery() => new GlbDelivery().Node("Bulb", "Glow", "Plain", "Off", "Soft", "Faint")
                .Emission("Glow", new Color(1f, 0.5f, 0f), 4f).Emission("Plain", new Color(0.25f, 0.25f, 0.25f))
                .Emission("Off", new Color(1f, 1f, 1f), 0f).Emission("Soft", new Color(0.5f, 0.5f, 0.5f), 0.5f)
                .Emission("Faint", new Color(0.001f, 0.001f, 0.001f), 2f);
            GameObject model = Delivery().Import(lamp);
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (OpContext run in Runs(placed, out List<string> heard))
            {
                List<string> named = run.Issues.Where(i => i.code == RenderEffectsActions.UnappliedStrengthCode).Select(i => i.message).ToList();
                Assert.That(named, Has.Count.EqualTo(1), string.Join("\n", run.Issues.Select(i => i.code + ": " + i.message)));
                Assert.That(named[0], Does.Contain("4 materials state")
                                          .And.Contain("'Glow' shows (1, 0.5, 0) where the file states (4, 2, 0), 25% of the light it states")
                                          .And.Contain("'Off' shows (1, 1, 1) where the file states (0, 0, 0), light where it states none")
                                          .And.Contain("'Soft' shows (0.5, 0.5, 0.5) where the file states (0.25, 0.25, 0.25), 200% of the light it states")
                                          .And.Contain("'Faint' shows (0.001, 0.001, 0.001) where the file states (0.002, 0.002, 0.002), 50%")
                                          .And.Contain("FBX or USD").And.Not.Contain("Plain").And.Not.Contain("Infinity").And.Not.Contain("dimmer"));
                // No render effects record: no clip rests on its emission.
                Assert.That(named[0], Does.Not.Contain("clips"));
                Assert.That(heard, Is.Empty, "nothing in the Console");
            }

            // Two placements of it in one run (both selected): the file is said once.
            var both = new OpContext(dryRun: true);
            PlacedRecords.Attach(placed, both);
            PlacedRecords.Attach((GameObject)PrefabUtility.InstantiatePrefab(model), both);
            Assert.That(both.Issues.Count(i => i.code == RenderEffectsActions.UnappliedStrengthCode), Is.EqualTo(1));

            // An importer that applies the strength shows what the file states, the thousandth's too: nothing to say.
            GlbStandIn.AppliesEmissionStrength = true;
            try
            {
                placed = (GameObject)PrefabUtility.InstantiatePrefab(Delivery().Import(lamp));
                var applied = new OpContext(dryRun: true);
                PlacedRecords.Attach(placed, applied);
                Assert.That(applied.Issues.Where(i => i.code == RenderEffectsActions.UnappliedStrengthCode).Select(i => i.message), Is.Empty);
            }
            finally
            {
                GlbStandIn.AppliesEmissionStrength = false;
            }
        }

        [Test]
        public void An_unapplied_strength_names_the_emission_clips_that_rest_on_it()
        {
            const string lamp = Folder + "/clipped.glb";
            LogAssert.Expect(LogType.Log, new Regex("clipped.glb: carries records its importer does not read"));
            GameObject model = new GlbDelivery().Node("Bulb", "Glow", "Plain").Take("On", 1f)
                .Emission("Glow", new Color(1f, 0.5f, 0f), 4f).Emission("Plain", new Color(0.5f, 0.5f, 0.5f), 2f)
                .Record("render_effects", "{\"version\": 4, \"tracks\": [], \"curves\": [{\"clip\": \"On\", \"target\": \"Glow\", " +
                                          "\"channel\": \"emission\", \"keys\": [[0, 0, \"linear\"], [1, 1, \"linear\"]]}]}")
                .Import(lamp);
            var run = new OpContext(dryRun: true);
            PlacedRecords.Attach((GameObject)PrefabUtility.InstantiatePrefab(model), run);
            string named = run.Issues.Single(i => i.code == RenderEffectsActions.UnappliedStrengthCode).message;
            Assert.That(named, Does.Contain("The emission clips of 'Glow' rest at the shown value").And.Not.Contain("of 'Plain'"));
        }

        [Test]
        public void An_action_run_alone_says_the_animation_record_it_refuses()
        {
            // The sounds' action joins its cues to the clips by the animation record: run without the shots', it says it.
            const string old = Folder + "/alone.glb";
            LogAssert.Expect(LogType.Log, new Regex("alone.glb: carries records its importer does not read"));
            GameObject model = new GlbDelivery().Node("Door", "doorMat").Take("Open", 1f)
                .Record("animation", "{\"version\": 99}")
                .Record("audio", "{\"version\": 3, \"cues\": [{\"clip\": \"Open\", \"sound\": \"knock.wav\", \"time\": 0.25, \"offset\": 0, \"stop\": 0.75}], " +
                                 "\"media\": {}}")
                .Import(old);
            var run = new OpContext(dryRun: true);
            AnimationAudioActions.Attach((GameObject)PrefabUtility.InstantiatePrefab(model), run);
            Assert.That(run.Issues.Where(i => i.code == PlacedRecords.RefusedCode).Select(i => i.message),
                        Has.Exactly(1).Matches<string>(m => m.Contains($"'{old}' carries the animation record v99")));
        }

        [Test]
        public void Only_a_model_another_importer_made_is_said_to_need_it()
        {
            Assert.That(PlacedRecords.Of(Glb), Is.EquivalentTo(new[] { "animation", "audio", "render_effects" }));
            Assert.That(PlacedRecords.Of(Folder), Is.Empty);
            Assert.That(DeliveriesMenu.Attach(new[] { new GameObject("Mine") }), Is.Zero, "no delivery's");
        }
    }
}
