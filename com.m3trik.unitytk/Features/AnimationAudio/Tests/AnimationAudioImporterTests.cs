using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.AnimationAudio.Tests
{
    /// <summary>
    /// The importer gives the model a player of its delivery's cues, each in the clip cut from its take at the cue's
    /// seconds from the clip's start: a real import of a two-take ASCII FBX (contiguous shots, a sound across the cut
    /// stopped at it and played on from its offset in the next, a sound trimmed at the head), through a reimport, a
    /// renamed and a split clip; no clip is changed, what the project adds stays, and a v2 record is refused with its fix.
    /// </summary>
    public class AnimationAudioImporterTests
    {
        const string Folder = "Assets/UnitytkAnimationAudioTests";
        const string Model = Folder + "/two_shots.fbx";

        // Intro is 0-2 s of the timeline, Outro 2-4 s, at 30 samples a second.
        // door.wav (1 s) plays 0.25-0.75 s into Intro from 0.1 s into the file;
        // chime.wav (1.5 s) starts 1.5 s into Intro and runs 1 s past the cut: Intro
        // stops it at its end, Outro plays it on from 0.5 s in, to 1 s.
        const string Record =
            "{\"version\": 3, \"cues\": [" +
            "{\"clip\": \"Intro\", \"sound\": \"door.wav\", \"time\": 0.25, \"offset\": 0.1, \"stop\": 0.75}, " +
            "{\"clip\": \"Intro\", \"sound\": \"chime.wav\", \"time\": 1.5, \"offset\": 0.0, \"stop\": 2.0}, " +
            "{\"clip\": \"outro\", \"sound\": \"chime.wav\", \"time\": 0.0, \"offset\": 0.5, \"stop\": 1.0}]}";

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Folder);

        static void Import(string record)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "UnitytkAnimationAudioTests");
            Wav.Write(Folder + "/door.wav", 1f);
            Wav.Write(Folder + "/chime.wav", 1.5f);
            AssetDatabase.ImportAsset(Folder + "/door.wav", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(Folder + "/chime.wav", ImportAssetOptions.ForceSynchronousImport);
            File.WriteAllText(Model, TwoTakeFbx.Write("audio", record), new UTF8Encoding(false));
            Reimport();
        }

        static void Reimport() => AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

        static AnimationAudioPlayer Player() => AssetDatabase.LoadAssetAtPath<GameObject>(Model).GetComponent<AnimationAudioPlayer>();

        static AudioClip Sound(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "/" + file);

        // The model's cues as (clip, sound, time, offset, stop), times rounded to a thousandth.
        static (string clip, string sound, float time, float offset, float stop)[] Cues()
            => Player().cues.Select(Plain).ToArray();

        static (string, string, float, float, float) Plain(AnimationCue cue)
            => (cue.clip.name, cue.sound.name, Round(cue.time), Round(cue.offset), Round(cue.stop));

        static float Round(float v) => Mathf.Round(v * 1000f) / 1000f;

        static readonly (string, string, float, float, float)[] Delivered =
        {
            ("Intro", "door", 0.25f, 0.1f, 0.75f), ("Intro", "chime", 1.5f, 0f, 2f), ("Outro", "chime", 0f, 0.5f, 1f),
        };

        [Test]
        public void Each_cue_lands_in_its_takes_clip_at_its_seconds_with_its_sound()
        {
            Import(Record);
            Assert.That(Cues(), Is.EqualTo(Delivered),
                        "the take named ignoring case; a sound across the cut stops at Intro's end and plays on in Outro from " +
                        "its offset; one trimmed at the head starts 0.1 s in");
            Assert.That(Player().cues[2].sound, Is.EqualTo(Sound("chime.wav")), "the project's AudioClip asset");
            foreach (AnimationCue cue in Player().cues)
                Assert.That(AssetDatabase.GetAssetPath(cue.clip), Is.EqualTo(Model), "the model's own clip");
            Assert.That(Player().GetComponent<AudioSource>().playOnAwake, Is.False);
            Assert.That(Player().GetComponent<AudioSource>().spatialBlend, Is.EqualTo(1f), "heard where the model is");
        }

        [Test]
        public void No_clip_is_changed_and_a_reimport_writes_the_cues_afresh()
        {
            Import(Record);
            Reimport();
            Assert.That(Cues(), Is.EqualTo(Delivered), "not doubled");
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().SelectMany(AnimationUtility.GetAnimationEvents), Is.Empty);
            Assert.That(((ModelImporter)AssetImporter.GetAtPath(Model)).clipAnimations, Is.Empty, "the import wrote no clip list into the .meta");
        }

        [Test]
        public void What_the_project_adds_to_a_placed_model_stays_through_a_reimport_that_retimes_the_delivered()
        {
            Import(Record);
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            try
            {
                var player = placed.GetComponent<AnimationAudioPlayer>();
                Assert.That(AnimationAudioActions.AddCue(player, player.cues[0].clip, Sound("door.wav"), 1f), Is.True);
                Import("{\"version\": 3, \"cues\": [{\"clip\": \"Outro\", \"sound\": \"door.wav\", \"time\": 0.5, \"offset\": 0, \"stop\": 1}]}");
                Assert.That(player.cues.Select(Plain), Is.EqualTo(new[] { ("Outro", "door", 0.5f, 0f, 1f) }), "the source's, as it states them now");
                Assert.That(player.added.Select(Plain), Is.EqualTo(new[] { ("Intro", "door", 1f, 0f, 0f) }));
            }
            finally
            {
                Object.DestroyImmediate(placed);
            }
        }

        [Test]
        public void A_renamed_clip_still_plays_its_takes_cues()
        {
            Import(Record);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var cuts = importer.defaultClipAnimations;
            cuts.Single(c => c.takeName == "Outro").name = "Outro Loop";
            importer.clipAnimations = cuts;
            importer.SaveAndReimport();
            Assert.That(Cues().Last(), Is.EqualTo(("Outro Loop", "chime", 0f, 0.5f, 1f)));
        }

        [Test]
        public void A_split_clip_gives_each_part_the_cues_inside_it_retimed_from_its_start()
        {
            Import(Record);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var cuts = importer.defaultClipAnimations.ToList();
            var outro = cuts.Single(c => c.takeName == "Outro");
            float first = outro.firstFrame;  // 60: the take's start at 30 samples a second
            cuts.Remove(outro);
            cuts.Add(Copy(outro, "Outro A", first, first + 15f));        // 0-0.5 s of the take
            cuts.Add(Copy(outro, "Outro B", first + 15f, first + 60f));  // 0.5-2 s
            importer.clipAnimations = cuts.ToArray();
            importer.SaveAndReimport();
            Assert.That(Cues().Skip(2), Is.EqualTo(new[] { ("Outro A", "chime", 0f, 0.5f, 0.5f), ("Outro B", "chime", 0f, 1f, 0.5f) }),
                        "the part the sound runs past stops it at its end; the next plays it on from where it had reached");
        }

        static ModelImporterClipAnimation Copy(ModelImporterClipAnimation from, string name, float first, float last)
            => new ModelImporterClipAnimation
            {
                name = name, takeName = from.takeName, firstFrame = first, lastFrame = last, loopTime = from.loopTime,
            };

        [Test]
        public void A_version_2_record_is_refused_with_its_fix_and_gives_no_player()
        {
            LogAssert.Expect(LogType.Warning, new Regex("audio record v2; unitytk reads v3 only.*export the delivery again"));
            Import("{\"version\": 2, \"fps\": 30.0, \"events\": [{\"clip\": \"Intro\", \"frame\": 12, \"name\": \"door\"}]}");
            Assert.That(Player() == null);
        }

        [Test]
        public void A_model_that_imports_no_animation_says_so_and_gets_no_player()
        {
            Import(Record);
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.importAnimation = false;
            LogAssert.Expect(LogType.Warning, new Regex("carries 3 audio cue\\(s\\) but imports no animation.*Import Animation on"));
            importer.SaveAndReimport();
            Assert.That(Player() == null);
        }

        [Test]
        public void A_sound_the_project_lacks_is_named_and_its_cues_left_out()
        {
            LogAssert.Expect(LogType.Warning, new Regex("no AudioClip found for 'gone.wav'"));
            Import("{\"version\": 3, \"cues\": [{\"clip\": \"Intro\", \"sound\": \"gone.wav\", \"time\": 0.5, \"offset\": 0, \"stop\": 1}," +
                   " {\"clip\": \"Intro\", \"sound\": \"door.wav\", \"time\": 1, \"offset\": 0, \"stop\": 1.5}]}");
            Assert.That(Cues(), Is.EqualTo(new[] { ("Intro", "door", 1f, 0f, 1.5f) }));
        }

        // -- the sound a cue binds, and the extraction it asks for ----------------------

        // The record's media digest of a file the test wrote: the SHA-256 of its bytes, hex.
        static string DigestOf(string assetPath)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return System.BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(assetPath))).Replace("-", "").ToLowerInvariant();
        }

        // A v3 audio record: one cue per sound in Intro, its media digests as given.
        static string MediaRecord(string doorDigest, string chimeDigest)
            => "{\"version\": 3, \"cues\": [" +
               "{\"clip\": \"Intro\", \"sound\": \"door.wav\", \"time\": 0.25, \"offset\": 0, \"stop\": 0.75}, " +
               "{\"clip\": \"Intro\", \"sound\": \"chime.wav\", \"time\": 1.0, \"offset\": 0, \"stop\": 1.5}], " +
               $"\"media\": {{\"door.wav\": \"{doorDigest}\", \"chime.wav\": \"{chimeDigest}\"}}}}";

        // Whether the extraction memo (PersistedStrings.EmbeddedRequestedMemo, in the
        // project's Library) holds the model's current version: it asked of that version.
        static bool Asked()
        {
            var model = new FileInfo(Model);
            string version = Model + "|" + model.LastWriteTimeUtc.Ticks + "|" + model.Length;
            return File.Exists(PersistedStrings.EmbeddedRequestedMemo)
                   && File.ReadAllLines(PersistedStrings.EmbeddedRequestedMemo).Any(l => l.Split('\t')[0] == version);
        }

        [Test]
        public void A_same_named_clip_stands_in_only_when_it_hashes_to_the_records_digest()
        {
            // The project's door.wav is the delivered one, byte for byte; its chime.wav is
            // another sound of the same name, which never stands in for the delivered file.
            Import(Record);  // writes the project's clips
            LogAssert.Expect(LogType.Warning, new Regex("no AudioClip found for 'chime.wav'"));
            Import(MediaRecord(DigestOf(Folder + "/door.wav"), new string('0', 64)));
            Assert.That(Cues(), Is.EqualTo(new[] { ("Intro", "door", 0.25f, 0f, 0.75f) }),
                        "door.wav hashes to its digest and binds; chime.wav does not, and its cue is left out");
        }

        [Test]
        public void A_clip_found_elsewhere_is_not_extracted_again_and_the_memo_outlives_a_session()
        {
            // Every sound found by its digest: nothing is asked of the file.
            Import(Record);
            Import(MediaRecord(DigestOf(Folder + "/door.wav"), DigestOf(Folder + "/chime.wav")));
            Assert.That(Cues().Length, Is.EqualTo(2), "both sounds bound");
            Assert.That(Asked(), Is.False, "a sound the project holds is never extracted again");

            // A sound it lacks is asked for once per version of the model, and the ask is
            // kept in the project's Library -- a later session's reimport asks no more.
            LogAssert.Expect(LogType.Warning, new Regex("no AudioClip found for 'chime.wav'.*extracting the file's embedded audio"));
            Import(MediaRecord(DigestOf(Folder + "/door.wav"), new string('0', 64)));
            Assert.That(Asked(), Is.True, "the version asked, in the Library memo");
            LogAssert.Expect(LogType.Warning, new Regex("no AudioClip found for 'chime.wav'.*add the file to the project"));
            Reimport();
            Assert.That(Asked(), Is.True, "the same version asks no more, its ask kept");
        }

        // -- names, lower-cased as the format's guide does ---------------------------------

        // The Kelvin sign lower-cases to 'k' (str.lower, toLowerCase); upper-casing, as OrdinalIgnoreCase does, parts them.
        static AudioRecord.Shape.Payload Kelvin(IDictionary<string, object> media = null)
            => new AudioRecord.Shape.Payload
            {
                cues = new List<AudioRecord.Shape.Cue>
                {
                    new AudioRecord.Shape.Cue { clip = "", sound = "Key.wav", time = 0, offset = 0, stop = 1 },
                    new AudioRecord.Shape.Cue { clip = "", sound = "KEY.wav", time = 1, offset = 0, stop = 2 },
                },
                media = media,
            };

        [Test]
        public void A_records_sounds_are_each_once_by_their_name_lower_cased()
            => Assert.That(DeliveredCues.Sounds(Kelvin()), Is.EqualTo(new[] { "Key.wav" }));

        [Test]
        public void A_sounds_digest_is_found_by_its_name_lower_cased()
        {
            var sounds = new DeliveredSounds(Model, Kelvin(new Dictionary<string, object> { ["key.WAV"] = "9f86d0" }), new PureModelMedia());
            Assert.That(sounds.Embedded, Is.EqualTo(new[] { "Key.wav" }), "the delivery carries the file its digest names");
        }

        // -- the placement ----------------------------------------------------------------

        static (float time, float offset, float stop)[] Placed(TakeSpan span, string clip, float time, float offset, float stop)
        {
            var sound = AudioClip.Create("s", 8000 * 4, 1, 8000, false);
            span.clip = new AnimationClip { name = "Clip" };
            try
            {
                var record = new AudioRecord.Shape.Payload
                {
                    cues = new List<AudioRecord.Shape.Cue>
                    {
                        new AudioRecord.Shape.Cue { clip = clip, sound = "s.wav", time = time, offset = offset, stop = stop },
                    },
                };
                return DeliveredCues.Place(record, new[] { span }, _ => sound)
                                    .Select(c => (Round(c.time), Round(c.offset), Round(c.stop))).ToArray();
            }
            finally
            {
                Object.DestroyImmediate(span.clip);
                Object.DestroyImmediate(sound);
            }
        }

        [Test]
        public void A_cue_naming_no_take_plays_in_a_files_one_take_and_in_none_of_several()
        {
            var one = new TakeSpan { take = "Take 001", only = true, length = 2f, slack = 1f / 60f };
            Assert.That(Placed(one, "", 0.5f, 0f, 1f), Is.EqualTo(new[] { (0.5f, 0f, 1f) }));
            one.only = false;
            Assert.That(Placed(one, "", 0.5f, 0f, 1f), Is.Empty);
        }

        [Test]
        public void A_trimmed_clip_plays_a_cue_on_from_where_it_had_reached_and_leaves_out_one_heard_nowhere_in_it()
        {
            // The take's 0.5-1 s, trimmed in the Animation tab: a cue over 1.2-1.6 s misses it.
            var trim = new TakeSpan { take = "Take 001", only = true, from = 0.5f, length = 0.5f, slack = 1f / 60f };
            Assert.That(Placed(trim, "Take 001", 1.2f, 0f, 1.6f), Is.Empty);
            Assert.That(Placed(trim, "Take 001", 0.2f, 0.1f, 0.9f), Is.EqualTo(new[] { (0f, 0.4f, 0.4f) }),
                        "it began 0.3 s before the clip: 0.3 s further into the sound, stopped 0.4 s in");
        }

        [Test]
        public void A_take_that_is_a_stretch_of_a_longer_clip_plays_its_cue_inside_that_stretch()
        {
            // A USD's one timeline: the take is its 3-5 s.
            var stretch = new TakeSpan { take = "Outro", start = 3f, length = 2f, slack = 1f / 60f };
            Assert.That(Placed(stretch, "outro", 0.5f, 0f, 2.5f), Is.EqualTo(new[] { (3.5f, 0f, 5f) }), "and no further than it");
        }
    }
}
