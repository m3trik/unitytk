using System;
using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Shots.Tests
{
    /// <summary>
    /// Adding a shot by picking a clip, held to the kernel's three checks: one Ctrl+Z
    /// after a menu run restores the scene, the dry run's plan names every change the
    /// run makes, and a second run plans nothing. A model no import hook reaches (a
    /// GLB's) gets its delivery's shots by another.
    /// </summary>
    public class ShotsActionsTests
    {
        GameObject _actor;
        AnimationClip _clip;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _actor = new GameObject("Actor");
            _clip = new AnimationClip { name = "Walk" };
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            UnityEngine.Object.DestroyImmediate(_clip);
            AssetDatabase.DeleteAsset(Folder);
        }

        // -- Attach -----------------------------------------------------------------------

        const string Folder = "Assets/UnitytkShotsActionsTests";

        // A GLB of two takes whose record describes their shots, placed in the scene; or a USDZ, whose one timeline the
        // record cuts into its shots where each plays.
        static GameObject Glb(string description, string format = ".glb")
        {
            bool timeline = format == ".usdz";
            return new GlbDelivery().Node("Box").Take("Intro", 2f).Take("Outro", 1f)
                .Record("animation", "{\"version\": 3, \"fps\": 30.0, \"shots\": [{\"clip\": \"Intro\", \"description\": \"" + description +
                                     "\", \"metadata\": {\"take\": 2}" + (timeline ? ", \"start\": 0, \"end\": 2" : "") + "}, " +
                                     "{\"clip\": \"Outro\"" + (timeline ? ", \"start\": 2, \"end\": 3" : "") + "}]}")
                .Import(Folder + "/two_shots" + format);
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_lists_another_importers_models_shots_and_brings_them_up_to_date(string format)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Glb("the door opens", format));
            var plan = new OpContext(dryRun: true);
            Assert.That(ShotsActions.Attach(model, plan), Is.True);
            Assert.That(model.GetComponent<ShotList>() == null, "a dry run adds nothing");

            Assert.That(OpContext.RunMenu("Attach", ctx => ShotsActions.Attach(model, ctx)), Is.True);
            ShotList shots = model.GetComponent<ShotList>();
            Assert.That(shots.entries.Select(s => (s.clip.name, s.description)), Is.EqualTo(new[] { ("Intro", "the door opens"), ("Outro", "") }));
            Assert.That(shots.entries[0].TryGetMetadata("take", out string json) ? json : null, Is.EqualTo("2"));
            var again = new OpContext(dryRun: true);
            Assert.That(ShotsActions.Attach(model, again), Is.False);
            Assert.That(again.Changes, Is.Empty);
            Assert.Throws<ArgumentException>(() => ShotsActions.AddEntry(model, _clip), "its entries are the delivery's");

            Glb("the door shuts", format);
            var live = new OpContext();
            Assert.That(ShotsActions.Attach(model, live), Is.True);
            Assert.That(live.Changes.Single().kind, Is.EqualTo("change"));
            Assert.That(shots.entries[0].description, Is.EqualTo("the door shuts"));
        }

        [TestCase(".glb")]
        [TestCase(".usdz")]
        public void Attach_is_undone_by_one_ctrl_z(string format)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Glb("the door opens", format));
            OpContext.RunMenu("Attach", ctx => ShotsActions.Attach(model, ctx));
            Undo.PerformUndo();
            Assert.That(model.GetComponent<ShotList>() == null);
        }

        // -- AddEntry ---------------------------------------------------------------------

        [Test]
        public void Add_entry_is_undone_by_one_ctrl_z()
        {
            bool added = OpContext.RunMenu("Add Shot", ctx => ShotsActions.AddEntry(_actor, _clip, "a walk", ctx));
            Assert.That(added, Is.True);
            var shots = _actor.GetComponent<ShotList>();
            Assert.That(shots.Entry(_clip).description, Is.EqualTo("a walk"));
            Undo.PerformUndo();
            Assert.That(_actor.GetComponent<ShotList>() == null, "one Ctrl+Z took the component and its entry away");
        }

        [Test]
        public void Add_entry_to_existing_shots_is_undone_by_one_ctrl_z()
        {
            var shots = _actor.AddComponent<ShotList>();
            OpContext.RunMenu("Add Shot", ctx => ShotsActions.AddEntry(_actor, _clip, ctx: ctx));
            Assert.That(shots.Entry(_clip), Is.Not.Null);
            Undo.PerformUndo();
            Assert.That(shots.entries, Is.Empty, "one Ctrl+Z took the entry away");
        }

        [Test]
        public void Add_entry_plans_what_it_then_does()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(ShotsActions.AddEntry(_actor, _clip, ctx: plan), Is.True);
            Assert.That(_actor.GetComponent<ShotList>() == null, "a dry run adds nothing");
            var live = new OpContext();
            ShotsActions.AddEntry(_actor, _clip, ctx: live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)),
                        Is.EqualTo(plan.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(plan.Changes.Select(c => c.kind), Is.EqualTo(new[] { "create", "change" }));
            Assert.That(plan.Changes[0].target, Is.EqualTo("Actor/ShotList"));
        }

        [Test]
        public void Add_entry_run_twice_plans_nothing()
        {
            ShotsActions.AddEntry(_actor, _clip, ctx: new OpContext());
            var again = new OpContext(dryRun: true);
            Assert.That(ShotsActions.AddEntry(_actor, _clip, ctx: again), Is.False);
            Assert.That(again.Changes, Is.Empty);
            Assert.That(_actor.GetComponent<ShotList>().entries, Has.Count.EqualTo(1));
        }

        [Test]
        public void With_no_context_it_adds_and_the_scene_saves_it()
        {
            Assert.That(ShotsActions.AddEntry(_actor, _clip), Is.True);
            Assert.That(_actor.GetComponent<ShotList>().Entry(_clip), Is.Not.Null);
            Assert.That(_actor.scene.isDirty, Is.True);
        }

        [Test]
        public void No_clip_or_no_target_is_refused()
        {
            Assert.Throws<ArgumentNullException>(() => ShotsActions.AddEntry(_actor, null));
            Assert.Throws<ArgumentNullException>(() => ShotsActions.AddEntry(null, _clip));
            Assert.That(_actor.GetComponent<ShotList>() == null, "refused before anything changed");
        }
    }
}
