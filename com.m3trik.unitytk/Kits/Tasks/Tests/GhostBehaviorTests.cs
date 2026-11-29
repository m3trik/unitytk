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
            foreach (string made in new[] { "Task", "Placard", "Viewpoints", Panels.PanelsActions.InputName, Viewpoints.ViewpointsActions.EyesName })
            {
                var node = GameObject.Find(made);
                if (node != null) Object.DestroyImmediate(node);
            }
        }

        [Test]
        public void A_ghosted_part_goes_see_through_for_its_span_and_comes_back_shown()
        {
            // Added 2026-11-27: the door made see-through while the filter behind it is highlighted, to explain the step.
            string json = "{\"version\": 2, \"steps\": [" +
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
            string json = "{\"version\": 2, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                "{\"behavior\": \"ghost\", \"text\": \"DOOR_GRP is ghosted until Z99\", \"targets\": [\"CABINET|DOOR_GRP\"], \"fields\": {\"until\": \"Z99\"}}]}]}";
            var plan = SheetPlan.Read(json, "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            ManifestAssessment assessed = ManifestsActions.Assess(plan, new ManifestScene(_root, new AnimationClip[0]));
            Assert.That(assessed.rows.SelectMany(r => r.problems), Has.Some.Contains("Z99"));
        }
    }
}
