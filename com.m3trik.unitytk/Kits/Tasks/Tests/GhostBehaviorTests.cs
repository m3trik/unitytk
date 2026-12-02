using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.RenderEffects;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks.Tests
{
    /// <summary>
    /// <see cref="GhostBehavior"/>: <c>ghost | DOOR</c> makes the part see-through for its span and brings it back, shown
    /// throughout (it rests opaque, never hidden), its span its step or until a named step starts.
    /// </summary>
    public class GhostBehaviorTests
    {
        GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("cabinet_2026");
            var cabinet = new GameObject("CABINET").transform;
            cabinet.SetParent(_root.transform);
            foreach (string name in new[] { "DOOR_GRP", "LID", "FILTER" })
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = name;
                box.transform.SetParent(cabinet);
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            foreach (string made in new[] { "Task", "Placard", "Debug", "Viewpoints", Panels.PanelsActions.InputName, Viewpoints.ViewpointsActions.EyesName })
            {
                var node = GameObject.Find(made);
                if (node != null) Object.DestroyImmediate(node);
            }
        }

        [Test]
        public void A_ghosts_opacity_and_fade_are_its_rows_settings_over_the_recipes()
        {
            // User 2026-11-27: "ghost like any behavior needs to have settings defining default behavior that can be changed
            // to fit most needs". How see-through and how fast are the row's own where it says, the recipe's otherwise.
            string json = "{\"version\": 5, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                "{\"behavior\": \"ghost\", \"text\": \"DOOR_GRP is ghosted\", \"targets\": [\"CABINET|DOOR_GRP\"], \"settings\": {\"opacity\": 0.6, \"fade\": 0.2}}," +
                "{\"behavior\": \"ghost\", \"text\": \"LID is ghosted\", \"targets\": [\"CABINET|LID\"]}]}]}";
            var plan = SheetPlan.Read(json, "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            ManifestsActions.Build(plan, new ManifestScene(_root, new AnimationClip[0]), new OpContext());
            FadeTo Ghost(string name) => _root.transform.Find("CABINET/" + name).GetComponents<FadeTo>().Single(f => f.alpha < 1f);
            Assert.That((Ghost("DOOR_GRP").alpha, Ghost("DOOR_GRP").seconds), Is.EqualTo((0.6f, 0.2f)), "the row's own");
            Assert.That(Ghost("LID").alpha, Is.EqualTo(FadeTo.GhostAlpha), "the recipe's, by default");
            Assert.That(ManifestBehaviors.Mark("ghost").Settings,
                        Is.EqualTo(new[] { nameof(TaskSettings.opacity), nameof(TaskSettings.fade), nameof(TaskSettings.ghostEdge),
                                           nameof(TaskSettings.ghostFalloff), nameof(TaskSettings.ghostInside) }),
                        "each offered in its settings, in every manifest");
            Assert.That(Ghost("LID").Shaped, Is.False, "an even ghost by default, as before");
        }

        [Test]
        public void A_ghosts_edge_falloff_and_inside_shape_both_its_fades_and_a_second_build_plans_nothing()
        {
            // The user, 2026-11-28: "an optional effect where it ghosts from the center, and we can adjust the center
            // transparency and the falloff, so the edges of the door remain somewhat opaque ... optionally maybe we can
            // turn off the inner geo".
            string json = "{\"version\": 5, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                "{\"behavior\": \"ghost\", \"text\": \"DOOR_GRP is ghosted\", \"targets\": [\"CABINET|DOOR_GRP\"], " +
                "\"settings\": {\"opacity\": \"0.2\", \"ghostEdge\": \"0.8\", \"ghostFalloff\": \"0.6\", \"ghostInside\": \"off\"}}]}]}";
            var plan = SheetPlan.Read(json, "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var scene = new ManifestScene(_root, new AnimationClip[0]);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, scene, dry);
            var live = new OpContext();
            ManifestsActions.Build(plan, scene, live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)).ToList(), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action)).ToList()));
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, scene, again);
            Assert.That(again.Changes, Is.Empty, "a second build plans nothing");

            FadeTo[] fades = _root.transform.Find("CABINET/DOOR_GRP").GetComponents<FadeTo>();
            Assert.That(fades.Length, Is.EqualTo(2), "there and back");
            foreach (FadeTo fade in fades)
            {
                Assert.That((fade.rim, fade.falloff, fade.inside), Is.EqualTo((Fade.RimFor(0.2f, 0.8f), 0.6f, false)),
                            $"the fade to {fade.alpha} carries the ghost's shape: its rim at 0.8 as its middle reaches 0.2");
            }
            Assert.That(fades.Single(f => f.alpha < 1f).alpha, Is.EqualTo(0.2f));
        }

        [Test]
        public void A_ghosted_part_goes_see_through_for_its_span_and_comes_back_shown()
        {
            // Added 2026-11-27: the door made see-through while the filter behind it is highlighted, to explain the step.
            string json = "{\"version\": 5, \"steps\": [" +
                "{\"id\": \"A01\", \"actions\": [" +
                "{\"behavior\": \"ghost\", \"text\": \"DOOR_GRP is ghosted\", \"targets\": [\"CABINET|DOOR_GRP\"]}," +
                "{\"behavior\": \"ghost\", \"text\": \"LID is ghosted until A02\", \"targets\": [\"CABINET|LID\"], \"fields\": {\"until\": \"A02\"}}," +
                "{\"behavior\": \"highlight\", \"text\": \"FILTER is highlighted\", \"targets\": [\"CABINET|FILTER\"]}]}," +
                "{\"id\": \"A02\", \"actions\": [{\"behavior\": \"highlight\", \"text\": \"FILTER is highlighted\", \"targets\": [\"CABINET|FILTER\"]}]}]}";
            var plan = SheetPlan.Read(json, "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var scene = new ManifestScene(_root, new AnimationClip[0]);
            ManifestAssessment assessed = ManifestsActions.Assess(plan, scene);
            Assert.That(assessed.rows.Select(r => r.state), Is.All.EqualTo(ManifestAssessment.State.Ready),
                        string.Join("; ", assessed.rows.SelectMany(r => r.problems)));
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, scene, dry);
            var live = new OpContext();
            ManifestsActions.Build(plan, scene, live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)).ToList(), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action)).ToList()));
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, scene, again);
            Assert.That(again.Changes, Is.Empty, "a second build plans nothing");

            var sequence = GameObject.Find("Task").GetComponent<Steps.Sequence>();
            foreach (var (name, endsAt, during) in new[] { ("DOOR_GRP", "A01", false), ("LID", "A02", true) })
            {
                Transform part = _root.transform.Find("CABINET/" + name);
                Assert.That(part.GetComponent<Fade>().alpha, Is.EqualTo(1f), $"{name} rests shown, never hidden");
                FadeTo ghost = part.GetComponents<FadeTo>().Single(f => Mathf.Approximately(f.alpha, FadeTo.GhostAlpha));
                FadeTo back = part.GetComponents<FadeTo>().Single(f => f.alpha == 1f);
                Assert.That(FadeTo.GhostAlpha, Is.GreaterThan(0f).And.LessThan(1f), "see-through, and still shown");
                Assert.That(sequence.Find("A01").activates, Does.Contain(ghost), $"{name} goes see-through as its step starts");
                Assert.That(during ? sequence.Find(endsAt).activates : sequence.Find(endsAt).ends, Does.Contain(back),
                            $"{name} comes back as its span ends");
            }
        }

        [Test]
        public void A_span_naming_no_step_is_said()
        {
            string json = "{\"version\": 5, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                "{\"behavior\": \"ghost\", \"text\": \"DOOR_GRP is ghosted until Z99\", \"targets\": [\"CABINET|DOOR_GRP\"], \"fields\": {\"until\": \"Z99\"}}]}]}";
            var plan = SheetPlan.Read(json, "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            ManifestAssessment assessed = ManifestsActions.Assess(plan, new ManifestScene(_root, new AnimationClip[0]));
            Assert.That(assessed.rows.SelectMany(r => r.problems), Has.Some.Contains("Z99"));
        }
    }
}
