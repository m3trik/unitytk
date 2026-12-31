using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks.Tests
{
    /// <summary>
    /// <see cref="ArrowBehavior"/>: its arrows are named one way (the step's, and a thing's of several), things of
    /// one target closer together than the object's merge distance share one arrow (two latches side by side), those
    /// further apart keep one each, and a build that merges them no longer takes the arrows it made before away.
    /// </summary>
    public class ArrowBehaviorTests
    {
        GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            foreach (string made in new[] { "Task", "Debug", Panels.PanelsActions.InputName, Viewpoints.ViewpointsActions.EyesName })
            {
                var node = GameObject.Find(made);
                if (node != null) Object.DestroyImmediate(node);
            }
        }

        [Test]
        public void An_arrow_is_drawn_as_long_as_the_room_kept_for_it()
        {
            Assert.That(Indicators.Indicator.DefaultSize, Is.EqualTo(Placement.Placer.DefaultArrowLength));
        }

        [Test]
        public void An_arrow_the_kit_made_is_known_by_its_key_whatever_its_name_and_by_the_names_builds_gave_before()
        {
            Assert.That(ArrowBehavior.ArrowName("A01"), Is.EqualTo("Indicator A01"));
            Assert.That(ArrowBehavior.ArrowName("A01", "LATCH_UPPER_GRP"), Is.EqualTo("Indicator A01 LATCH_UPPER_GRP"));
            _root = new GameObject("arrows");
            Transform Child(string name, string key = null)
            {
                var made = new GameObject(name);
                made.transform.SetParent(_root.transform);
                if (key != null) made.AddComponent<Placement.PlacedSpot>().key = key;
                return made.transform;
            }
            Assert.That(ArrowBehavior.IsArrow(Child("Indicator A01"), "A01") && ArrowBehavior.IsArrow(Child("Indicator A01 LATCH_UPPER_GRP"), "A01"),
                        "named as a build named them before");
            Assert.That(ArrowBehavior.IsArrow(Child("ARROW_A01_LATCH", "indicate/A01/CABINET|LATCH"), "A01"),
                        "named as every tool names a row's own helper: known by the key it was placed under");
            Assert.That(ArrowBehavior.IsArrow(Child("Indicator A015"), "A01") || ArrowBehavior.IsArrow(Child("Indicator A02"), "A01")
                        || ArrowBehavior.IsArrow(Child("ARROW_A02_LATCH", "indicate/A02/CABINET|LATCH"), "A01"), Is.False,
                        "another step's arrow is not this step's");
            Assert.That(ArrowBehavior.IsArrow(Child("ARROW_A01_LATCH", "where/CABINET|ARROW_A01_LATCH"), "A01"), Is.False,
                        "a helper the delivery brought is none of the kit's");
        }

        [Test]
        public void A_row_whose_where_is_an_empty_object_gets_the_kits_arrow_on_it_and_searches_for_no_spot()
        {
            // A nut shut inside a box: no spot beside it is both free and seen, so a search says so.
            _root = new GameObject("cabinet_2026");
            GameObject Cube(string name, Vector3 at, Vector3 size)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = name;
                cube.transform.SetParent(_root.transform);
                cube.transform.SetPositionAndRotation(at, Quaternion.identity);
                cube.transform.localScale = size;
                return cube;
            }
            Cube("FLOOR", new Vector3(0, -0.05f, 0), new Vector3(20, 0.1f, 20));
            Cube("BOX", new Vector3(0, 1f, 0), Vector3.one);
            GameObject nut = Cube("NUT", new Vector3(0, 1f, 0), Vector3.one * 0.02f);
            var place = new GameObject("ARROW_NUT").transform;
            place.SetParent(_root.transform);
            place.SetPositionAndRotation(new Vector3(0, 1.6f, -0.2f), Quaternion.LookRotation(Vector3.down));
            string Plan(string fields) => "{\"version\": 6, \"steps\": [{\"id\": \"B11\", \"actions\": [{\"behavior\": \"arrow\", " +
                                          "\"text\": \"Arrow points at the nut\", \"targets\": [\"NUT\"]" + fields + "}]}, " +
                                          "{\"id\": \"C02\", \"actions\": [{\"behavior\": \"arrow\", \"text\": \"Arrow points at the nut\", " +
                                          "\"targets\": [\"NUT\"]" + fields + "}]}]}";
            var searched = SheetPlan.Read(Plan(""), "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var first = new OpContext();
            ManifestsActions.Build(searched, new ManifestScene(_root), first);
            Assert.That(first.Issues.Count(i => i.code == TaskKit.SpotCode), Is.EqualTo(2), "no where: each step's arrow is searched for, and none is found");
            Assert.That(nut.GetComponentsInChildren<Indicators.Indicator>(true).Length, Is.EqualTo(2));
            Assert.That(nut.GetComponentsInChildren<Indicators.Indicator>(true).Select(a => a.GetComponent<RenderEffects.EffectExempt>() != null), Is.All.True,
                        "an arrow under a part is left out of the part's fades and highlights");

            var named = SheetPlan.Read(Plan(", \"fields\": {\"arrows\": [\"ARROW_NUT\"]}"), "test plan", out refusal);
            Assert.That(refusal, Is.Null);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(named, new ManifestScene(_root), dry);
            var live = new OpContext();
            ManifestsActions.Build(named, new ManifestScene(_root), live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(live.Issues.Where(i => i.code == TaskKit.SpotCode), Is.Empty, "its where is where it is: nothing is searched for");
            Assert.That(nut.GetComponentsInChildren<Indicators.Indicator>(true), Is.Empty, "the arrows a build searched for go");
            Indicators.Indicator arrow = place.GetComponentsInChildren<Indicators.Indicator>(true).Single();
            Assert.That(arrow.Target, Is.SameAs(nut.transform), "one arrow on the place, for both steps, pointing at the nut");
            Assert.That(arrow.GetComponent<RenderEffects.EffectExempt>(), Is.Not.Null, "no part of the look of what it sits under");
            Assert.That(place.position, Is.EqualTo(new Vector3(0, 1.6f, -0.2f)), "the place stands where it was put");
            var steps = GameObject.Find("Task").GetComponent<Steps.Sequence>();
            Assert.That(steps.steps.Select(s => s.activates.Contains(arrow)), Is.EqualTo(new[] { true, true }), "shown while each of its steps runs");

            var again = new OpContext();
            ManifestsActions.Build(named, new ManifestScene(_root), again);
            Assert.That(again.Changes, Is.Empty, "a second build changes nothing");
        }

        // The sheet's "Point solid 2" (shape=solid, where=): the kit's arrow on the placed spot was flat whatever its row said.
        [Test]
        public void An_arrow_on_the_object_its_where_names_has_the_shape_its_row_says()
        {
            _root = new GameObject("cabinet_2026");
            var nut = new GameObject("NUT");
            var place = new GameObject("ARROW_NUT");
            nut.transform.SetParent(_root.transform);
            place.transform.SetParent(_root.transform);
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [{\"behavior\": \"point\", " +
                                      "\"chip\": \"Point solid ARROW_NUT\", \"text\": \"point\", \"targets\": [\"NUT\"], \"fields\": {\"where\": \"ARROW_NUT\"}, " +
                                      "\"settings\": {\"shape\": \"solid\", \"where\": \"ARROW_NUT\"}}]}]}", "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_root), dry);
            var live = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_root), live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(place.GetComponentInChildren<Indicators.Indicator>(true).flat, Is.False);
            var again = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_root), again);
            Assert.That(again.Changes, Is.Empty, "a second build changes nothing");
        }

        // User 2026-11-28: "Making the black outline optional in the arrow is probably worth it": the task's setting (a row's or one
        // arrow's own over it) leaves its arrows' dark outline out.
        [Test]
        public void The_tasks_arrow_outline_setting_leaves_its_arrows_dark_outline_out()
        {
            _root = new GameObject("cabinet_2026");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "FLOOR";
            floor.transform.SetParent(_root.transform);
            floor.transform.SetPositionAndRotation(new Vector3(0, -0.05f, 0), Quaternion.identity);
            floor.transform.localScale = new Vector3(20, 0.1f, 20);
            var latch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            latch.name = "LATCH";
            latch.transform.SetParent(_root.transform);
            latch.transform.SetPositionAndRotation(new Vector3(0, 1f, 0), Quaternion.identity);
            latch.transform.localScale = Vector3.one * 0.05f;
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                                      "{\"behavior\": \"arrow\", \"text\": \"Arrow points at the latch\", \"targets\": [\"LATCH\"]}]}]}",
                                      "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var bare = ScriptableObject.CreateInstance<TaskSettings>();
            bare.arrowOutline = false;
            try
            {
                ManifestsActions.Build(plan, new ManifestScene(_root), new OpContext());
                Assert.That(latch.GetComponentInChildren<Indicators.Indicator>().outline, "with its dark outline by default");
                var dry = new OpContext(dryRun: true);
                ManifestsActions.Build(plan, new ManifestScene(_root).Use(bare), dry);
                var live = new OpContext();
                ManifestsActions.Build(plan, new ManifestScene(_root).Use(bare), live);
                Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
                Assert.That(latch.GetComponentInChildren<Indicators.Indicator>().outline, Is.False, "the task's setting: the arrow alone");
            }
            finally
            {
                Object.DestroyImmediate(bare);
            }
        }

        [Test]
        public void Things_close_together_share_an_arrow_and_an_arrow_no_longer_made_goes()
        {
            // Two latches 6 cm apart under one group, a floor below.
            _root = new GameObject("cabinet_2026");
            var latches = new GameObject("LATCHES_GRP").transform;
            latches.SetParent(_root.transform);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "FLOOR";
            floor.transform.SetParent(_root.transform);
            floor.transform.SetPositionAndRotation(new Vector3(0, -0.05f, 0), Quaternion.identity);
            floor.transform.localScale = new Vector3(20, 0.1f, 20);
            foreach (var (name, y) in new[] { ("LATCH_UPPER", 1.11f), ("LATCH_LOWER", 1f) })
            {
                var latch = GameObject.CreatePrimitive(PrimitiveType.Cube);
                latch.name = name;
                latch.transform.SetParent(latches);
                latch.transform.SetPositionAndRotation(new Vector3(0, y, 0), Quaternion.identity);
                latch.transform.localScale = Vector3.one * 0.05f;
            }
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                                      "{\"behavior\": \"arrow\", \"text\": \"Arrows point at both latches\", \"targets\": [\"LATCHES_GRP\"]}]}]}",
                                      "test plan", out string refusal);
            Assert.That(refusal, Is.Null);

            var apart = ScriptableObject.CreateInstance<TaskSettings>();
            apart.arrowMerge = 0f;  // an arrow at each
            try
            {
                ManifestsActions.Build(plan, new ManifestScene(_root).Use(apart), new OpContext());
                Assert.That(latches.GetComponentsInChildren<Indicators.Indicator>().Select(a => a.name),
                            Is.EquivalentTo(new[] { "Indicator A01 LATCH_UPPER", "Indicator A01 LATCH_LOWER" }), "merge 0: an arrow at each");

                // The task's merge distance (0.15 m): the two share one, and the arrows made apart go.
                var dry = new OpContext(dryRun: true);
                ManifestsActions.Build(plan, new ManifestScene(_root), dry);
                var live = new OpContext();
                ManifestsActions.Build(plan, new ManifestScene(_root), live);
                Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
                Assert.That(live.Changes.Count(c => c.kind == "delete"), Is.EqualTo(2), "the two arrows made apart are taken away");
                Assert.That(latches.GetComponentsInChildren<Indicators.Indicator>().Select(a => a.name), Is.EqualTo(new[] { "Indicator A01" }),
                            "one arrow, the target's own name");
            }
            finally
            {
                Object.DestroyImmediate(apart);
            }
        }
    }
}
