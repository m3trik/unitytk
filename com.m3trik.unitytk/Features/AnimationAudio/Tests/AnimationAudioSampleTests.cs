using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace M3trik.Unitytk.AnimationAudio.Tests
{
    /// <summary>
    /// The Animation Audio sample, imported as the Package Manager imports it: a box
    /// over two shots, Approach (frames 1-24) and Exit (25-48) at 24 fps, and a
    /// half-second chime keyed on frame 18, across the cut. Approach cues it from
    /// 17/24 s to its end, the cut; Exit plays it on from its start, 7/24 s into the
    /// sound, to 5/24 s, where it ends -- each a cue of the model's player, its sound the
    /// chime's AudioClip, extracted from the FBX beside it. The demo
    /// recipe builds its scene. The project these run in imports every sample of the
    /// package, so a sample that is not there fails: it is never skipped.
    /// </summary>
    public class AnimationAudioSampleTests
    {
        const string Package = "com.m3trik.unitytk";
        const string SampleName = "AnimationAudio";
        const string Recipe = "M3trik.Unitytk.Samples.AnimationAudio.AnimationAudioDemoRecipe, M3trik.Unitytk.Samples.AnimationAudio.Editor";
        const float Fps = 24f;

        static string Folder()
        {
            Sample sample = Sample.FindByPackage(Package, null).FirstOrDefault(s => s.displayName == SampleName);
            Assert.That(sample.displayName, Is.EqualTo(SampleName),
                        "the package lists no AnimationAudio sample: its package.json's samples are written by the workspace's sample sync");
            Assert.That(sample.isImported, Is.True,
                        $"the AnimationAudio sample is not imported at {sample.importPath}: import it from the Package Manager's " +
                        "Samples tab (the owned project's builder copies every sample in)");
            string full = Path.GetFullPath(sample.importPath).Replace('\\', '/');
            string assets = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            return "Assets" + full.Substring(assets.Length);
        }

        static string Model() => Folder() + "/AnimationAudio.fbx";

        static AnimationClip Clip(string model, string name)
            => AssetDatabase.LoadAllAssetsAtPath(model).OfType<AnimationClip>().Single(c => c.name == name);

        static (string clip, float time, float offset, float stop)[] Cues()
            => AssetDatabase.LoadAssetAtPath<GameObject>(Model()).GetComponent<AnimationAudioPlayer>().cues
                            .Select(c => (c.clip.name, R(c.time), R(c.offset), R(c.stop))).ToArray();

        static float R(float v) => Mathf.Round(v * 1e3f) / 1e3f;

        [Test]
        public void Approach_cues_the_chime_from_its_frame_to_the_cut_and_exit_plays_it_on()
        {
            Assert.That(Cues(), Is.EqualTo(new[]
            {
                ("Approach", R(17f / Fps), 0f, R(23f / Fps)),
                ("Exit", 0f, R(7f / Fps), R(5f / Fps)),
            }), "frame 18 is 17 frames into a clip starting on 1, the cut 23 frames in; on from seven frames after it began, " +
                "to frame 30, five into Exit");
            Assert.That(Clip(Model(), "Approach").length, Is.EqualTo(23f / Fps).Within(1e-3));
        }

        [Test]
        public void Every_cue_plays_the_chimes_own_clip()
        {
            string model = Model();
            var cues = AssetDatabase.LoadAssetAtPath<GameObject>(model).GetComponent<AnimationAudioPlayer>().cues;
            var chime = cues.Select(c => c.sound).Distinct().Single() as AudioClip;
            Assert.That(chime, Is.Not.Null, "the cue's sound is an AudioClip asset");
            Assert.That(Path.GetFileName(AssetDatabase.GetAssetPath(chime)), Is.EqualTo("chime.wav"),
                        "the delivered file, by the record's sound name");
            Assert.That(chime.length, Is.EqualTo(0.5f).Within(1e-3));
            Assert.That(new[] { "Approach", "Exit" }.SelectMany(n => AnimationUtility.GetAnimationEvents(Clip(model, n))), Is.Empty, "no clip is changed");
        }

        [Test]
        public void The_demo_recipe_builds_its_scene_with_no_errors()
        {
            string folder = Folder();
            Type recipe = Type.GetType(Recipe);
            Assert.That(recipe, Is.Not.Null, "the sample's editor assembly is missing: it did not compile, or the sample is not imported");
            try
            {
                var scene = (Scene)recipe.GetMethod("Build").Invoke(null, new object[] { folder });
                Assert.That(scene.path, Is.EqualTo(folder + "/AnimationAudioDemo.unity"), "saved beside the model");
                GameObject model = scene.GetRootGameObjects().Single(go => go.GetComponent<AnimationAudioPlayer>() != null);
                var animator = model.GetComponent<Animator>();
                Assert.That(animator.runtimeAnimatorController, Is.Not.Null, "an Animator Controller plays the clips");
                var machine = ((UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine;
                Assert.That(machine.states.Select(s => s.state.motion), Is.EqualTo(new[] { Clip(Model(), "Approach"), Clip(Model(), "Exit") }),
                            "a state per clip, in shot order, each playing the model's own clip");
                Assert.That(machine.defaultState.motion, Is.EqualTo(Clip(Model(), "Approach")));
                // An error logged fails the test (the Test Framework's own rule); the import's
                // lines, from the Rig switch's reimport, are information.
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
