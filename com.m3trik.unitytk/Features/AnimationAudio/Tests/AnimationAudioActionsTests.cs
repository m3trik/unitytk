using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.AnimationAudio.Tests
{
    /// <summary>
    /// The Animation Audio actions held to the kernel's three checks: one Ctrl+Z after
    /// a run restores what it changed, the dry run's plan names every change the run
    /// makes, and a second run plans nothing. A model no import hook reaches (a GLB's)
    /// gets its delivery's cues by one of them, its sounds extracted with it.
    /// </summary>
    public class AnimationAudioActionsTests
    {
        AnimationClip _clip;
        AudioClip _sound;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _clip = new AnimationClip { name = "Walk" };
            _clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 2f, 1f));
            _sound = AudioClip.Create("step", 8000, 1, 8000, false);
        }

        [Test]
        public void A_sound_cue_is_planned_then_made_off_and_flat_and_plays_its_sound_once_on()
        {
            var dry = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, ctx: dry), Is.Null, "a dry run makes nothing");
            Assert.That(AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, ctx: dry), Is.Null, "planned once");
            var live = new OpContext();
            SoundCue cue = AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, ctx: live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(dry.Changes.Select(c => c.target), Is.EqualTo(new[] { "Voices", "Voices/A01/SoundCue" }), "the holder and the cue, by their paths");
            Assert.That(cue.transform.parent.name, Is.EqualTo("Voices"));
            Assert.That((cue.enabled, cue.clip, cue.Length), Is.EqualTo((false, _sound, 1f)), "made off, for a step to switch on");
            Assert.That(cue.Source.spatialBlend, Is.Zero, "a voice in the ears, not in the room");
            Assert.That(cue.Source.playOnAwake, Is.False, "its source waits for it (the cue sets it up, not the action)");
            Assert.That(AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, ctx: new OpContext(dryRun: true)), Is.SameAs(cue));
            Assert.That(cue.Play(), Is.True);
            Assert.That((cue.Source.clip, cue.Source.loop), Is.EqualTo((_sound, false)));
        }

        [Test]
        public void Two_cues_of_one_name_under_two_holders_are_planned_apart_as_they_are_made()
        {
            void Run(OpContext ctx)
            {
                AnimationAudioActions.AddSoundCue("Left", "A01", _sound, ctx: ctx);
                AnimationAudioActions.AddSoundCue("Right", "A01", _sound, ctx: ctx);
            }
            var dry = new OpContext(dryRun: true);
            Run(dry);
            var live = new OpContext();
            Run(live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(dry.Changes.Count, Is.EqualTo(4), "each holder and its own cue");
        }

        [Test]
        public void A_sound_cue_switched_on_plays_its_sound_and_switched_off_stops_it()
        {
            SoundCue cue = AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, spatialBlend: 1f);
            Assert.That(cue.Play(), Is.True, "what switching it on does");
            Assert.That((cue.Source.isPlaying, cue.Source.clip, cue.Source.spatialBlend), Is.EqualTo((true, _sound, 1f)), "its sound, set on its source as it plays");
            cue.Stop();
            Assert.That(cue.Source.isPlaying, Is.False, "what switching it off does");
            cue.clip = null;
            Assert.That(cue.Play(), Is.False, "no sound: nothing plays");
        }

        [Test]
        public void A_sound_cue_plays_placed_looping_or_as_its_source_is_set_up_as_asked()
        {
            SoundCue cue = AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, startEnabled: true, spatialBlend: 1f, loop: true);
            Assert.That((cue.enabled, cue.spatialBlend, cue.loop), Is.EqualTo((true, 1f, true)), "switched on from the start, placed, looping");
            cue.Play();
            Assert.That((cue.Source.spatialBlend, cue.Source.loop), Is.EqualTo((1f, true)));

            var plan = new OpContext(dryRun: true);
            AnimationAudioActions.AddSoundCue("Voices", "A01", _sound, ctx: plan);
            Assert.That(plan.Changes.Single().kind, Is.EqualTo("change"), "played another way: brought up to date");

            var own = AudioClip.Create("own", 4000, 1, 8000, false);
            try
            {
                cue.setSource = false;
                cue.clip = null;
                cue.Source.clip = own;
                cue.Source.loop = false;
                cue.Source.spatialBlend = 0.5f;
                Assert.That(cue.Play(), Is.True);
                Assert.That((cue.Source.clip, cue.Source.loop, cue.Source.spatialBlend), Is.EqualTo((own, false, 0.5f)),
                            "the source played as it is set up");
                Assert.That(cue.Length, Is.EqualTo(0.5f), "the source's own clip's length");
            }
            finally
            {
                Object.DestroyImmediate(own);
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_clip);
            Object.DestroyImmediate(_sound);
            AssetDatabase.DeleteAsset(Folder);
        }

        const string Folder = "Assets/UnitytkAnimationAudioActionsTests";

        static string Plans(OpContext ctx) => string.Join("\n", ctx.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"));

        // -- AddCue -----------------------------------------------------------------------

        AnimationAudioPlayer Player()
        {
            var actor = new GameObject("Actor");
            AnimationAudioActions.AddPlayer(actor);
            return actor.GetComponent<AnimationAudioPlayer>();
        }

        [Test]
        public void Add_cue_is_undone_by_one_ctrl_z()
        {
            AnimationAudioPlayer player = Player();
            bool added = OpContext.RunMenu("Add Cue", ctx => AnimationAudioActions.AddCue(player, _clip, _sound, 0.5f, 1f, 0.25f, ctx));
            Assert.That(added, Is.True);
            AnimationCue cue = player.added.Single();
            Assert.That((cue.clip, cue.sound, cue.time, cue.stop, cue.offset), Is.EqualTo((_clip, (UnityEngine.Audio.AudioResource)_sound, 0.5f, 1f, 0.25f)));
            Assert.That(player.Plays(_clip), Is.True, "at once");
            Undo.PerformUndo();
            Assert.That(player.added, Is.Empty, "one Ctrl+Z took the cue away");
        }

        [Test]
        public void Add_cue_plans_what_it_then_does_and_a_second_run_plans_nothing()
        {
            AnimationAudioPlayer player = Player();
            var plan = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.AddCue(player, _clip, _sound, 0.5f, ctx: plan), Is.True);
            Assert.That(player.added, Is.Empty, "a dry run adds nothing");
            var live = new OpContext();
            AnimationAudioActions.AddCue(player, _clip, _sound, 0.5f, ctx: live);
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            Assert.That(player.added.Single().stop, Is.Zero, "no stop: it plays to its end or its clip's");

            var again = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.AddCue(player, _clip, _sound, 0.5f, ctx: again), Is.False);
            Assert.That(again.Changes, Is.Empty);
            player.cues.Add(new AnimationCue { clip = _clip, sound = _sound, time = 1f });
            Assert.That(AnimationAudioActions.AddCue(player, _clip, _sound, 1f, ctx: again), Is.False, "delivered there already");
        }

        [Test]
        public void Add_cue_refuses_a_time_outside_the_clip_or_a_stop_before_it()
        {
            AnimationAudioPlayer player = Player();
            Assert.Throws<ArgumentOutOfRangeException>(() => AnimationAudioActions.AddCue(player, _clip, _sound, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnimationAudioActions.AddCue(player, _clip, _sound, 1f, 0.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnimationAudioActions.AddCue(player, _clip, _sound, 1f, offset: 2f));
            Assert.That(player.added, Is.Empty, "refused before anything changed");
        }

        [Test]
        public void Add_cue_refuses_an_imported_models_own_player_which_its_next_import_writes_again()
        {
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            Wav.Write(Folder + "/door.wav", 1f);
            AssetDatabase.ImportAsset(Folder + "/door.wav", ImportAssetOptions.ForceSynchronousImport);
            const string model = Folder + "/two_shots.fbx";
            File.WriteAllText(model, TwoTakeFbx.Write("audio",
                "{\"version\": 3, \"cues\": [{\"clip\": \"Intro\", \"sound\": \"door.wav\", \"time\": 0, \"offset\": 0, \"stop\": 1}]}"), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
            var own = AssetDatabase.LoadAssetAtPath<GameObject>(model).GetComponent<AnimationAudioPlayer>();
            var refused = Assert.Throws<ArgumentException>(() => AnimationAudioActions.AddCue(own, own.cues[0].clip, own.cues[0].sound, 1f));
            StringAssert.Contains("place it in a scene or a prefab", refused.Message);

            var placed = (GameObject)PrefabUtility.InstantiatePrefab(own.gameObject);
            Assert.That(AnimationAudioActions.Attach(placed), Is.False, "an FBX's has them by its import");
        }

        // -- Attach -----------------------------------------------------------------------

        // The delivery's place in the format its extension names (a GLB, a USDZ).
        static string At(string format) => Folder + "/two_shots" + format;

        // The asset its shots' clips are in: a GLB's own, where its importer made a clip per take; a USDZ's, cut beside it
        // from its one timeline.
        static string ClipsAt(string format) => format == ".usdz" ? Folder + "/two_shots_usdz Shots.asset" : At(format);

        static byte[] WavBytes(string name, float seconds)
        {
            string path = Path.Combine(Path.GetTempPath(), "unitytk_" + Guid.NewGuid().ToString("N") + name);
            try
            {
                Wav.Write(path, seconds);
                return File.ReadAllBytes(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        static string Sha(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // A GLB of two takes cueing its own two sounds, placed in the scene; without digests, a raw export's (no 'media').
        // tiedDoor: a second file joins door.wav's name, so the delivery holds neither. A USDZ's record cuts its one
        // timeline into the two.
        static GameObject Placed(string chimeTime = "0.5", bool holdsChime = true, bool digests = true, bool tiedDoor = false, string format = ".glb")
        {
            byte[] door = WavBytes("door", 1f), chime = WavBytes("chime", 1.5f);
            GlbDelivery delivery = new GlbDelivery().Node("Box", "boxMat").Take("Intro", 2f).Take("Outro", 2f).File("door.wav", door);
            if (tiedDoor) delivery.File("DOOR.wav", door);
            if (holdsChime) delivery.File("chime.wav", chime);
            bool timeline = format == ".usdz";
            GameObject model = delivery
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [{\"clip\": \"Intro\"" + (timeline ? ", \"start\": 0, \"end\": 2" : "") +
                                     "}, {\"clip\": \"Outro\"" + (timeline ? ", \"start\": 2, \"end\": 4" : "") + "}]}")
                .Record("audio", "{\"version\": 3, \"cues\": [" +
                    "{\"clip\": \"Intro\", \"sound\": \"door.wav\", \"time\": 0.25, \"offset\": 0.1, \"stop\": 0.75}, " +
                    "{\"clip\": \"outro\", \"sound\": \"chime.wav\", \"time\": " + chimeTime + ", \"offset\": 0, \"stop\": 2.0}]" +
                    (digests ? ", \"media\": {\"door.wav\": \"" + Sha(door) + "\", \"chime.wav\": \"" + Sha(chime) + "\"}" : "") + "}")
                .Import(At(format));
            return model;
        }

        // What each shot's cues give, and a USDZ's one timeline the same again after them.
        static T[] Each<T>(string format, params T[] perShot) => format == ".usdz" ? perShot.Concat(perShot).ToArray() : perShot;

        static (string, string, float, float, float)[] Cues(GameObject model)
            => model.GetComponent<AnimationAudioPlayer>().cues.Select(c => (c.clip.name, c.sound.name, c.time, c.offset, c.stop)).ToArray();

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_gives_another_importers_model_its_deliverys_cues_and_extracts_their_sounds(string format)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(format: format));
            Assert.That(model.GetComponent<AnimationAudioPlayer>() == null, "its importer knows nothing of them");

            var plan = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.Attach(model, plan), Is.True);
            Assert.That(model.GetComponent<AnimationAudioPlayer>() == null, "a dry run adds nothing");
            Assert.That(File.Exists(Folder + "/door.wav"), Is.False, "and extracts nothing");
            Assert.That(plan.Changes.Select(c => c.kind), Is.EqualTo(new[] { "write", "create" }), "the sounds, then the player");

            var live = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model.transform.Find("Box").gameObject, live), Is.True, "named by a part of it");
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            var shots = new[] { ("Intro", "door", 0.25f, 0.1f, 0.75f), ("Outro", "chime", 0.5f, 0f, 2f) };
            // A USDZ's sounds play in its one timeline too, each where its shot plays on it (Outro from 2 s).
            Assert.That(Cues(model), Is.EqualTo(format == ".usdz"
                ? shots.Concat(new[] { ("two_shots", "door", 0.25f, 0.1f, 0.75f), ("two_shots", "chime", 2.5f, 0f, 4f) }).ToArray()
                : shots));
            foreach (AnimationCue cue in model.GetComponent<AnimationAudioPlayer>().cues)
            {
                Assert.That(AssetDatabase.GetAssetPath(cue.sound), Does.StartWith(Folder + "/"), "extracted beside the model");
                Assert.That(AssetDatabase.GetAssetPath(cue.clip), Is.EqualTo(cue.clip.name == "two_shots" ? At(format) : ClipsAt(format)));
            }

            var again = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.Attach(model, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_is_undone_by_one_ctrl_z_and_brings_an_exported_again_models_cues_up_to_date(string format)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(format: format));
            Assert.That(OpContext.RunMenu("Attach", ctx => AnimationAudioActions.Attach(model, ctx)), Is.True);
            Undo.PerformUndo();
            Assert.That(model.GetComponent<AnimationAudioPlayer>() == null);

            AnimationAudioActions.Attach(model);
            model.GetComponent<AnimationAudioPlayer>().added.Add(new AnimationCue { clip = _clip, sound = _sound });
            Placed("1.5", format: format);
            var live = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model, live), Is.True);
            Assert.That(live.Changes.Single().kind, Is.EqualTo("change"), "its sounds are there");
            Assert.That(Cues(model)[1], Is.EqualTo(("Outro", "chime", 1.5f, 0f, 2f)));
            Assert.That(model.GetComponent<AnimationAudioPlayer>().added.Single().sound, Is.EqualTo(_sound), "the project's own stays");
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_leaves_an_extracted_sound_edited_in_the_project_as_it_is(string format)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(format: format));
            AnimationAudioActions.Attach(model);
            byte[] edited = WavBytes("edited", 0.5f);
            File.WriteAllBytes(Folder + "/door.wav", edited);
            AssetDatabase.ImportAsset(Folder + "/door.wav");

            var again = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.Attach(model, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
            AnimationAudioActions.Attach(model);
            Assert.That(File.ReadAllBytes(Folder + "/door.wav"), Is.EqualTo(edited));
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_plans_no_extraction_of_a_sound_the_file_no_longer_holds(string format)
        {
            // Its record still names it: another tool wrote the file again and dropped the bytes.
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(holdsChime: false, format: format));
            var live = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model, live), Is.True);
            Assert.That(live.Issues.Select(i => i.code), Is.EqualTo(new[] { "unity.audio.no-sound" }));
            Assert.That(Cues(model).Select(c => c.Item2), Is.EqualTo(Each(format, "door")));

            var again = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_takes_the_sounds_a_file_embeds_with_no_digest_over_a_same_named_clip_elsewhere(string format)
        {
            // A raw export: its sounds embedded, no 'media' digest. The project's other door.wav, in an Audio folder beside
            // the model, has nothing to hash against, so it never stands in for the delivery's own.
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            AssetDatabase.CreateFolder(Folder, "Audio");
            Wav.Write(Folder + "/Audio/door.wav", 0.5f);
            AssetDatabase.ImportAsset(Folder + "/Audio/door.wav", ImportAssetOptions.ForceSynchronousImport);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(digests: false, format: format));

            var live = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model, live), Is.True);
            Assert.That(live.Issues, Is.Empty);
            Assert.That(model.GetComponent<AnimationAudioPlayer>().cues.Select(c => AssetDatabase.GetAssetPath(c.sound)),
                        Is.EqualTo(Each(format, Folder + "/door.wav", Folder + "/chime.wav")), "extracted beside the model: the delivery's own");
            Assert.That(AnimationAudioActions.Attach(model, new OpContext(dryRun: true)), Is.False, "held: a second run plans nothing");
        }

        // A GLB's alone: a USDZ's entries never tie, the first of a name standing (the format states no tie).
        [Test]
        public void Attach_takes_no_same_named_clip_for_a_sound_two_of_the_files_files_join_and_names_the_tie()
        {
            // The guide: two files that join one name hold neither, and a same-named file found elsewhere stands in for one
            // only when its bytes hash alike. A raw export states no digest, so the project's other door.wav never does.
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            AssetDatabase.CreateFolder(Folder, "Audio");
            Wav.Write(Folder + "/Audio/door.wav", 0.5f);
            AssetDatabase.ImportAsset(Folder + "/Audio/door.wav", ImportAssetOptions.ForceSynchronousImport);
            LogAssert.Expect(LogType.Warning, new Regex("'door\\.wav' is the name of more than one file it carries"));
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Placed(digests: false, tiedDoor: true));

            var live = new OpContext();
            Assert.That(AnimationAudioActions.Attach(model, live), Is.True);
            Assert.That(Cues(model).Select(c => c.Item2), Is.EqualTo(new[] { "chime" }), "the door's cue is left out");
            Assert.That(live.Issues.Where(i => i.code == "unity.media.unextractable").Select(i => i.message).Single(),
                        Does.Contain("'door.wav' is the name of more than one file it carries"), "said in the run, as a file it cannot write");
            Assert.That(File.Exists(Folder + "/door.wav"), Is.False);
        }

        [Test]
        public void Attach_refuses_what_is_no_placed_delivery()
            => Assert.That(() => AnimationAudioActions.Attach(new GameObject("Own")),
                           Throws.ArgumentException.With.Message.Contains("put the FBX, GLB or USDZ in a scene or a prefab first"));

        // -- AddPlayer --------------------------------------------------------------------

        [Test]
        public void Add_player_is_undone_by_one_ctrl_z_and_sets_a_new_source_to_3d()
        {
            var actor = new GameObject("Actor");
            Assert.That(OpContext.RunMenu("Add Player", ctx => AnimationAudioActions.AddPlayer(actor, ctx)), Is.True);
            Assert.That(actor.GetComponent<AnimationAudioPlayer>(), Is.Not.Null);
            Assert.That(actor.GetComponent<AudioSource>().spatialBlend, Is.EqualTo(1f));
            Undo.PerformUndo();
            Assert.That(actor.GetComponent<AnimationAudioPlayer>() == null, "one Ctrl+Z took the player away");
        }

        [Test]
        public void Add_player_plans_what_it_then_does_and_a_second_run_plans_nothing()
        {
            var actor = new GameObject("Actor");
            var plan = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.AddPlayer(actor, plan), Is.True);
            Assert.That(actor.GetComponent<AnimationAudioPlayer>() == null, "a dry run adds nothing");
            var live = new OpContext();
            AnimationAudioActions.AddPlayer(actor, live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(plan.Changes.Select(c => (c.kind, c.target, c.action))));
            var again = new OpContext(dryRun: true);
            Assert.That(AnimationAudioActions.AddPlayer(actor, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
        }
    }
}
