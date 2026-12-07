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
                .Record("render_effects", "{\"version\": 3, \"tracks\": [], \"curves\": [{\"clip\": \"Open\", \"target\": \"Door\", " +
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
                .Record("render_effects", "{\"version\": 3, \"tracks\": [], \"curves\": [{\"clip\": \"Open\", \"target\": \"Door\", " +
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

        [Test]
        public void Only_a_model_another_importer_made_is_said_to_need_it()
        {
            Assert.That(PlacedRecords.Of(Glb), Is.EquivalentTo(new[] { "animation", "audio", "render_effects" }));
            Assert.That(PlacedRecords.Of(Folder), Is.Empty);
            Assert.That(DeliveriesMenu.Attach(new[] { new GameObject("Mine") }), Is.Zero, "no delivery's");
        }
    }
}
