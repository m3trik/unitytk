using System.Linq;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Shots.Tests
{
    /// <summary>
    /// A delivery that is one timeline (a USD's, which its importer makes one clip of) gets a clip per shot beside it as it
    /// is imported, each keeping its place through the next import: what an FBX's takes are, for everything that plays a
    /// clip. One with a clip per take gets none.
    /// </summary>
    public class ShotClipsImporterTests
    {
        const string Folder = "Assets/UnitytkShotClipsImporterTests";
        const string File = Folder + "/course.glb";
        const string Beside = Folder + "/course_glb Shots.asset";

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
        }

        static string Shot(string clip, float start, float end)
            => $"{{\"clip\": \"{clip}\", \"start\": {start.ToString(System.Globalization.CultureInfo.InvariantCulture)}, " +
               $"\"end\": {end.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}";

        // One clip of a whole timeline, its box moving a meter over it, and where its shots play on it.
        static GameObject Timeline(float seconds, params string[] shots)
            => new GlbDelivery().Node("Box").Take("course", seconds)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [" + string.Join(", ", shots) + "]}").Import(File);

        static float X(AnimationClip clip, float time)
        {
            EditorCurveBinding binding = AnimationUtility.GetCurveBindings(clip).Single(b => b.propertyName == "m_LocalPosition.x");
            return AnimationUtility.GetEditorCurve(clip, binding).Evaluate(time);
        }

        [Test]
        public void A_clip_is_a_takes_by_its_name_lower_cased_as_the_formats_guide_does()
        {
            // The Kelvin sign lower-cases to 'k' (str.lower, toLowerCase); upper-casing, as OrdinalIgnoreCase does, parts them.
            var clip = new AnimationClip { name = "Key" };
            try
            {
                Assert.That(ShotClipsImporter.Named(clip, "KEY"), Is.True);
                Assert.That(ShotClipsImporter.Named(clip, "kex"), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void A_timelines_shots_are_clips_of_their_own_beside_it()
        {
            GameObject model = Timeline(6f, Shot("Intro", 1f, 3f), Shot("Outro", 3f, 6f));
            AnimationClip[] clips = ShotClips.Of(File).ToArray();
            Assert.That(clips.Select(c => c.name), Is.EqualTo(new[] { "Intro", "Outro" }));
            Assert.That(clips.Select(AssetDatabase.GetAssetPath), Is.All.EqualTo(Beside));
            Assert.That(clips.Select(c => c.length), Is.EqualTo(new[] { 2f, 3f }).Within(1e-3f));
            Assert.That(new[] { X(clips[0], 0f), X(clips[1], 1.5f) }, Is.EqualTo(new[] { 1f / 6f, 0.75f }).Within(1e-3f), "where the timeline has it");

            Assert.That(ModelTakes.Clips(File).Select(c => c.name), Is.EquivalentTo(new[] { "course", "Intro", "Outro" }));
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(model);
            Assert.That(ShotsActions.Attach(placed), Is.True);
            Assert.That(placed.GetComponent<ShotList>().entries.Select(s => s.clip), Is.EqualTo(clips));
            // Sounds and effects play in each, and in the timeline itself.
            Assert.That(ModelTakes.Of(File).Select(s => (s.clip.name, s.take, s.start)),
                        Is.EquivalentTo(new[] { ("Intro", "Intro", 0f), ("Outro", "Outro", 0f), ("course", "Intro", 1f), ("course", "Outro", 3f) }));
        }

        [Test]
        public void A_clip_keeps_its_place_through_the_next_export()
        {
            Timeline(6f, Shot("Intro", 1f, 3f), Shot("Outro", 3f, 6f), Shot("Gone", 0f, 1f));
            AnimationClip intro = ShotClips.Of(File).First();
            byte[] written = System.IO.File.ReadAllBytes(Beside);
            AssetDatabase.ImportAsset(File, ImportAssetOptions.ForceUpdate);
            Assert.That(System.IO.File.ReadAllBytes(Beside), Is.EqualTo(written), "the same file again changes nothing");

            Timeline(8f, Shot("Intro", 2f, 7f), Shot("Extra", 7f, 8f), Shot("Outro", 3f, 6f));
            Assert.That(intro != null && intro.length > 4.9f, "the same clip, as the file now has it");
            Assert.That(ShotClips.Of(File).Select(c => c.name), Is.EqualTo(new[] { "Intro", "Extra", "Outro" }));
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(Beside).OfType<AnimationClip>().Count(), Is.EqualTo(3), "the shot that is gone left none");
        }

        [Test]
        public void One_whose_clips_are_gone_gets_them_again_with_its_shots()
        {
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(Timeline(6f, Shot("Intro", 1f, 3f), Shot("Outro", 3f, 6f)));
            AssetDatabase.DeleteAsset(Beside);
            var plan = new OpContext(dryRun: true);
            Assert.That(ShotsActions.Attach(placed, plan), Is.True);
            Assert.That(plan.Changes.Last().action, Does.Contain("2 shots"));
            Assert.That(ShotClips.Of(File), Is.Empty, "a dry run writes nothing");
            var live = new OpContext();
            Assert.That(ShotsActions.Attach(placed, live), Is.True);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(plan.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(placed.GetComponent<ShotList>().entries.Select(s => s.clip.name), Is.EqualTo(new[] { "Intro", "Outro" }));
            var again = new OpContext();
            Assert.That(ShotsActions.Attach(placed, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
        }

        [Test]
        public void One_with_a_clip_per_take_gets_none()
        {
            new GlbDelivery().Node("Box").Take("Intro", 2f).Take("Outro", 1f)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [{\"clip\": \"Intro\"}, {\"clip\": \"Outro\"}]}").Import(File);
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Beside), Is.Null);
        }

        [Test]
        public void A_clip_beside_the_shots_own_is_no_timeline_to_cut_them_from_again()
        {
            new GlbDelivery().Node("Box").Take("Intro", 2f).Take("Outro", 1f).Take("Idle", 3f)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [" + Shot("Intro", 0f, 2f) + ", " + Shot("Outro", 2f, 3f) + "]}").Import(File);
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Beside), Is.Null);
            Assert.That(ModelTakes.Clips(File).Select(c => c.name), Is.EquivalentTo(new[] { "Intro", "Outro", "Idle" }));
        }

        [Test]
        public void One_exported_again_with_no_shots_keeps_no_clips_of_them()
        {
            Timeline(6f, Shot("Intro", 1f, 3f));
            Assert.That(ShotClips.Of(File), Is.Not.Empty, "premise");
            Timeline(6f);
            Assert.That(ShotClips.Of(File), Is.Empty);
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Beside), Is.Null);
        }

        [Test]
        public void The_clips_go_where_their_file_goes()
        {
            Timeline(6f, Shot("Intro", 1f, 3f));
            GlobalObjectId intro = GlobalObjectId.GetGlobalObjectIdSlow(ShotClips.Of(File).Single());
            Assert.That(AssetDatabase.RenameAsset(File, "lesson"), Is.Empty);
            Assert.That(GlobalObjectId.GetGlobalObjectIdSlow(ShotClips.Of(Folder + "/lesson.glb").Single()), Is.EqualTo(intro),
                        "the clip a scene plays is the file's still");
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Beside), Is.Null);
        }

        [Test]
        public void A_persons_asset_of_that_name_is_left_and_said()
        {
            AssetDatabase.CreateFolder("Assets", System.IO.Path.GetFileName(Folder));
            AssetDatabase.CreateAsset(new AnimationClip(), Beside);
            LogAssert.Expect(LogType.Warning, new Regex("its shots .1. get no clips: '.*course_glb Shots.asset' is another asset"));
            Timeline(2f, Shot("Intro", 0f, 1f));
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(Beside), Is.EqualTo(typeof(AnimationClip)));
        }
    }
}
