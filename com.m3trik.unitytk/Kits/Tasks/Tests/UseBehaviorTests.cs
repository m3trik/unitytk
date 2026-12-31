using M3trik.Unitytk.Manifests;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks.Tests
{
    /// <summary>
    /// The <c>take</c>, <c>use</c> and <c>hold</c> builders on an imported delivery (a box keyed
    /// over two takes, Intro and Outro): a plan built into its instance, then played by a hand
    /// as a person would, and held to the kernel's three checks.
    /// </summary>
    public class UseBehaviorTests
    {
        const string Folder = "Assets/UnitytkTaskKitTests";
        const string Model = Folder + "/two_takes.fbx";
        GameObject _instance;
        GameObject _wrench;

        [OneTimeSetUp]
        public void Import()
        {
            AssetDatabase.CreateFolder("Assets", "UnitytkTaskKitTests");
            File.WriteAllText(Model, TwoTakeFbx.Write("audio", "{\"version\": 5, \"cues\": []}"));
            AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        [OneTimeTearDown]
        public void Remove() => TestAssets.Delete(Folder);

        [SetUp]
        public void SetUp()
        {
            _instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            // A tool on the table beside the box (the delivery's own would be a node of it).
            _wrench = new GameObject("WRENCH_GRP");
            _wrench.transform.SetParent(_instance.transform);
            _wrench.transform.localPosition = new Vector3(0, 0, 1);
        }

        [TearDown]
        public void TearDown()
        {
            if (_instance.TryGetComponent(out ClipPlayer player)) player.Clear();
            Object.DestroyImmediate(_instance);
            foreach (string made in new[] { "Task", "Placard", "Debug", M3trik.Unitytk.Panels.PanelsActions.InputName, M3trik.Unitytk.Viewpoints.ViewpointsActions.EyesName })
            {
                var node = GameObject.Find(made);
                if (node != null) Object.DestroyImmediate(node);
            }
        }

        static SheetPlan.Shape.Payload Plan(string actions)
        {
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [" + actions + "]}]}",
                                         "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            return plan;
        }

        const string TakeWrench = "{\"behavior\": \"take\", \"text\": \"Selecting the wrench places it in hand\", \"targets\": [\"WRENCH_GRP\"]}";
        const string UseBox = "{\"behavior\": \"use\", \"text\": \"Selecting the box with wrench in hand triggers Box Intro animation\", " +
                              "\"targets\": [\"Box\"], \"clip\": \"Intro\", \"fields\": {\"tool\": \"WRENCH_GRP\"}}";
        const string HoldWrench = "{\"behavior\": \"hold\", \"text\": \"Wrench returns to hand\", \"targets\": [\"WRENCH_GRP\"]}";

        // A persistent call runs in a player only (Unity's default); an Edit Mode test runs it here.
        static void Live(UnityEngine.Events.UnityEventBase when)
        {
            for (int i = 0; i < when.GetPersistentEventCount(); i++)
                when.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.EditorAndRuntime);
        }

        static void Live(GameObject node) => Live(node.GetComponent<Target>().onSelected);

        [Test]
        public void The_plan_is_ready_against_the_imported_delivery()
        {
            var scene = new ManifestScene(_instance);
            Assert.That(scene.ClipNames, Is.EqualTo(new[] { "Intro", "Outro" }), "the takes, found on the model asset");
            var assessment = ManifestsActions.Assess(Plan(TakeWrench + "," + UseBox + "," + HoldWrench), scene);
            Assert.That(assessment.rows.Select(r => r.state), Is.All.EqualTo(ManifestAssessment.State.Ready));
        }

        [Test]
        public void A_target_acted_on_otherwise_in_two_steps_asks_each_steps_own_as_it_starts()
        {
            // One step selects the box with nothing in hand, a later one with the wrench. A target asked for one thing in
            // every step, so the first asked for the wrench too, and was said (a sheet workaround: name another object).
            // Fixed 2026-11-27 (the course's B12, the solenoid taken out bare and the new one brought to it in C01): each
            // step sets what it asks for as it starts.
            const string selectBox = "{\"behavior\": \"use\", \"text\": \"Selecting the box triggers Box Intro animation\", " +
                                     "\"targets\": [\"Box\"], \"clip\": \"Intro\"}";
            const string wrenchBox = "{\"behavior\": \"use\", \"text\": \"Selecting the box with wrench in hand triggers Box Outro animation\", " +
                                     "\"targets\": [\"Box\"], \"clip\": \"Outro\", \"fields\": {\"tool\": \"WRENCH_GRP\"}}";
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [" + selectBox + "]}, " +
                                      "{\"id\": \"A02\", \"actions\": [" + TakeWrench + "," + wrenchBox + "]}]}", "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var ctx = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), ctx);
            Assert.That(ctx.Issues.Where(i => i.severity != "info"), Is.Empty, "nothing to say: each step asks its own");
            Target box = _instance.transform.Find("Box").GetComponent<Target>();
            Holdable wrench = _wrench.GetComponent<Holdable>();
            Object Asks(string id)
            {
                var step = Object.FindObjectsByType<M3trik.Unitytk.Steps.Step>(FindObjectsSortMode.None).Single(s => s.id == id);
                var calls = PersistentCalls.Of(step, step.onEnter).Where(c => c.Calls(box, nameof(Target.Require))).ToList();
                Assert.That(calls.Count, Is.EqualTo(1), $"{id} sets it once as it starts");
                return calls[0].Mode == UnityEngine.Events.PersistentListenerMode.Void ? null : calls[0].Argument as Object;
            }
            Assert.That(Asks("A01"), Is.Null, "A01: nothing in hand");
            Assert.That(Asks("A02"), Is.SameAs(wrench), "A02: the wrench");
            box.Require();
            Assert.That(box.Accepts(null), Is.True);
            box.Require(wrench);
            Assert.That(box.Accepts(null), Is.False);

            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_instance), again);
            Assert.That(again.Changes.Where(c => (c.action ?? "").Contains(nameof(Target.Require))), Is.Empty, "built again: wired once");
        }

        [Test]
        public void Rows_that_ask_the_same_of_a_target_say_nothing()
        {
            const string wrenchBox = "{\"behavior\": \"use\", \"text\": \"Selecting the box with wrench in hand triggers Box Outro animation\", " +
                                     "\"targets\": [\"Box\"], \"clip\": \"Outro\", \"fields\": {\"tool\": \"WRENCH_GRP\"}}";
            var ctx = new OpContext();
            ManifestsActions.Build(Plan(TakeWrench + "," + UseBox + "," + wrenchBox), new ManifestScene(_instance), ctx);
            Assert.That(ctx.Issues, Is.Empty);
        }

        [Test]
        public void A_built_plan_plays_as_its_sheet_says()
        {
            var plan = Plan(TakeWrench + "," + UseBox + "," + HoldWrench);
            ManifestsActions.Build(plan, new ManifestScene(_instance), new OpContext());
            // A selection's signal is named by its node's path under the delivery, never by the delivery's own name: a
            // re-export under a new (dated) file name renamed every signal, and each step then awaited the old one too.
            Assert.That(GameObject.Find("Task").transform.Find("A01").GetComponent<M3trik.Unitytk.Steps.Step>().awaits,
                        Has.Some.EqualTo("select:WRENCH_GRP").And.None.Contains(_instance.name));
            GameObject.Find("Task").GetComponent<M3trik.Unitytk.Steps.Sequence>().Begin();  // its step switches its triggers on
            Transform box = _instance.transform.Find("Box");
            Live(box.gameObject);
            Live(_wrench);
            var hand = new GameObject("HAND").AddComponent<Hand>();
            hand.transform.SetParent(_instance.transform);
            var player = _instance.GetComponent<ClipPlayer>();

            Assert.That(box.GetComponent<Target>().Select(hand), Is.False, "the box wants the wrench in hand");
            Assert.That(_wrench.GetComponent<Target>().Select(hand) && hand.Holds(_wrench.GetComponent<Holdable>()));
            float start = box.localPosition.x;
            Assert.That(box.GetComponent<Target>().Select(hand), Is.True);
            Assert.That(player.IsPlaying("Intro"));
            player.Finish();
            Assert.That(!player.Busy);
            Assert.That(box.localPosition.x, Is.Not.EqualTo(start).Within(1e-6), "Intro moved the box and left it at its end");
        }

        // The sheet's "Bringing {with} to {target} plays {clip}, once {after} has played" (use, trigger=near, after): the place
        // row it is built as lost its after, so the part went into a slot the take before it had not opened yet.
        [Test]
        public void A_part_brought_near_its_slot_waits_for_the_take_its_after_names()
        {
            var slot = new GameObject("SLOT");
            slot.transform.SetParent(_instance.transform);
            slot.transform.localPosition = new Vector3(0, 0, 3);
            var plan = Plan(TakeWrench + ", {\"behavior\": \"use\", \"text\": \"use\", \"targets\": [\"Box\"], \"clip\": \"Intro\"}, " +
                            "{\"behavior\": \"use\", \"chip\": \"Use Outro near after Intro\", \"text\": \"use\", \"targets\": [\"SLOT\"], \"clip\": \"Outro\", " +
                            "\"fields\": {\"with\": \"WRENCH_GRP\"}, \"settings\": {\"trigger\": \"near\", \"after\": \"Intro\"}}");
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_instance), dry);
            var live = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            ClipTrigger trigger = Interactions.TriggerOf(slot, "Outro");
            Assert.That(trigger.after, Is.EqualTo("Intro"));

            GameObject.Find("Task").GetComponent<M3trik.Unitytk.Steps.Sequence>().Begin();
            Transform box = _instance.transform.Find("Box");
            foreach (GameObject node in new[] { box.gameObject, _wrench, slot }) Live(node);
            var hand = new GameObject("HAND").AddComponent<Hand>();
            hand.transform.SetParent(_instance.transform);
            var player = _instance.GetComponent<ClipPlayer>();
            Assert.That(_wrench.GetComponent<Target>().Select(hand), Is.True);
            _wrench.transform.position = slot.transform.position;
            slot.GetComponent<SelectNear>().Check(hand);
            Assert.That(player.Busy, Is.False, "brought near before the take it waits for has played: nothing plays");

            Assert.That(box.GetComponent<Target>().Select(hand), Is.True);
            Assert.That(player.IsPlaying("Intro"));
            player.Finish();
            trigger.Finished("Intro");  // what its listener hears, enabled (Edit Mode calls no OnEnable)
            _wrench.transform.position = slot.transform.position;
            Assert.That(slot.GetComponent<SelectNear>().Check(hand), Is.True, "still held there as its turn comes: it goes in");
            Assert.That(player.IsPlaying("Outro"));
        }

        [Test]
        public void A_tool_the_clip_does_not_move_works_at_what_it_moves_by_its_rig_and_from_its_own_tip_offset()
        {
            // The ideal setup is the rig's: the tool's pivot at its tip, its axes the part's. A tool rigged otherwise (the
            // real task's screwdriver) is adjusted by hand after a build, on the tool, and the next build keeps it.
            var plan = Plan(TakeWrench + "," + UseBox);
            var ctx = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), ctx);
            Assert.That(ctx.Issues, Is.Empty);
            var wrench = _wrench.GetComponent<Holdable>();
            Assert.That((wrench.tipPosition, wrench.tipRotation), Is.EqualTo((Vector3.zero, Vector3.zero)), "as rigged: no offset is given it");
            Transform box = _instance.transform.Find("Box");
            ClipTrigger trigger = Interactions.TriggerOf(box.gameObject, "Intro");
            Assert.That(trigger.tool == wrench && trigger.workAt == box.Find(Interactions.WorkSpotName("WRENCH_GRP")),
                        "Intro moves the box, not the wrench: the wrench works at the box, at a spot of its own there");
            Assert.That((trigger.workAt.localPosition, trigger.workAt.localRotation), Is.EqualTo((Vector3.zero, Quaternion.identity)),
                        "its spot is the box's own pivot and axes: the rig's place for it");

            // A person's tip offset, on the tool: its tip, wherever the spot is, rests on the spot.
            wrench.tipPosition = new Vector3(0f, 0f, 0.1f);
            wrench.tipRotation = new Vector3(90f, 0f, 0f);
            trigger.workAt.localPosition = new Vector3(0f, 0.2f, 0f);  // and the spot, moved for this part alone
            wrench.WorkPose(trigger.WorkPoint, out Vector3 worksAt, out _);
            Assert.That(Vector3.Distance(worksAt, trigger.workAt.position - trigger.workAt.rotation * Quaternion.Inverse(Quaternion.Euler(wrench.tipRotation)) * wrench.tipPosition),
                        Is.LessThan(1e-4f), "the tool's tip on the spot");
            var again = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), again);
            Assert.That((wrench.tipPosition, wrench.tipRotation), Is.EqualTo((new Vector3(0f, 0f, 0.1f), new Vector3(90f, 0f, 0f))),
                        "a build gives the tool no offset of its own: the person's stays");
        }

        [Test]
        public void A_working_spot_two_rows_share_is_held_by_both()
        {
            // The real task's screwdriver works at each screw in two steps (out, then back in), at one spot on the screw:
            // the row that placed it held it, and the other showed nothing to select, edit or revert.
            var plan = Plan(TakeWrench + "," + UseBox + "," + UseBox);
            ManifestAssessment built = ManifestsActions.Build(plan, new ManifestScene(_instance), new OpContext());
            Transform spot = _instance.transform.Find("Box").Find(Interactions.WorkSpotName("WRENCH_GRP"));
            Assert.That(spot, Is.Not.Null);
            var placed = spot.GetComponent<Placement.PlacedSpot>();
            Assert.That(built.steps.SelectMany(s => s.rows).Count(r => r.parts.Contains(placed)), Is.EqualTo(2),
                        "each row that has the tool work there holds the spot");
        }

        [Test]
        public void A_tools_working_spot_is_adjusted_with_the_scene_standing_as_its_step_finds_it()
        {
            // User 2026-11-27: "a way to manually adjust this position ... against the actual state of the scene and position
            // of the screwdriver at this particular point", rather than only typed values. The kit lists the spot the row
            // placed (one for every step that works there) and poses the scene for it: the take under way, the tool drawn
            // at the spot; a person's move of the spot is kept, and everything posed is put back.
            var plan = SheetPlan.Read("{\"version\": 6, \"steps\": [{\"id\": \"A01\", \"actions\": [" + TakeWrench + "," + UseBox + "]}, " +
                                      "{\"id\": \"A02\", \"actions\": [" + UseBox + "]}]}", "test plan", out string refusal);
            Assert.That(refusal, Is.Null);
            var scene = new ManifestScene(_instance);
            ManifestsActions.Build(plan, scene, new OpContext());
            var kit = new TaskBuild();
            SheetPlan.Shape.PlanStep first = plan.steps[0];
            Transform box = _instance.transform.Find("Box");
            Transform spot = box.Find(Interactions.WorkSpotName("WRENCH_GRP"));
            ManifestSpot listed = kit.Spots(scene, first, first.actions[1]).Single();
            Assert.That((listed.Part, string.Join(",", listed.Steps)), Is.EqualTo((spot, "A01,A02")), "one spot, the steps that work there");
            Assert.That(kit.Spots(scene, first, first.actions[0]), Is.Empty, "taking the wrench places nothing to move");

            var wrench = _wrench.GetComponent<Holdable>();
            Vector3 boxRest = box.localPosition, wrenchRest = _wrench.transform.position;
            using (IManifestPose pose = kit.Pose(scene, first, first.actions[1]))
            {
                Assert.That(pose, Is.Not.Null);
                Assert.That(pose.Length, Is.GreaterThan(0f), "the row's take, to scrub");
                pose.At(pose.Length);
                Assert.That(box.localPosition, Is.Not.EqualTo(boxRest), "the box stands where its take leaves it");
                wrench.WorkPose(spot, out Vector3 works, out _);
                Assert.That(Vector3.Distance(_wrench.transform.position, works), Is.LessThan(1e-4f), "the wrench drawn at its spot");

                spot.localPosition = new Vector3(0f, 0.2f, 0f);  // a person's move
                pose.Follow();
                wrench.WorkPose(spot, out works, out _);
                Assert.That(Vector3.Distance(_wrench.transform.position, works), Is.LessThan(1e-4f), "and it follows the spot");
            }
            Assert.That(box.localPosition, Is.EqualTo(boxRest), "the posed box put back");
            Assert.That(Vector3.Distance(_wrench.transform.position, wrenchRest), Is.LessThan(1e-5f), "the wrench put back");
            Assert.That(spot.localPosition, Is.EqualTo(new Vector3(0f, 0.2f, 0f)), "the person's move kept");
        }

        [Test]
        public void A_next_after_a_take_waits_for_it_and_an_auto_highlight_glows_steady_on_a_part_only_pointed_out()
        {
            const string Next = "{\"behavior\": \"pause\", \"text\": \"Selecting 'Next' triggers step advancement\", \"fields\": {\"label\": \"Next\"}}";
            // Every highlight pulses by default; a row whose style is auto pulses only on what the task has the user act on.
            const string ShowBox = "{\"behavior\": \"highlight\", \"text\": \"Highlight the box\", \"targets\": [\"Box\"], \"settings\": {\"style\": \"auto\"}}";
            const string ShowSign = "{\"behavior\": \"highlight\", \"text\": \"Highlight the sign\", \"targets\": [\"SIGN\"], \"settings\": {\"style\": \"auto\"}}";
            new GameObject("SIGN").transform.SetParent(_instance.transform);  // a part the task only points out
            var plan = SheetPlan.Read(
                "{\"version\": 6, \"steps\": [" +
                "{\"id\": \"A01\", \"actions\": [" + ShowSign + "," + ShowBox + "," + Next + "]}," +
                "{\"id\": \"A02\", \"actions\": [" + TakeWrench + "," + Next + "]}," +
                "{\"id\": \"A03\", \"actions\": [" + ShowBox + "," + UseBox + "]}]}",
                "task", out string refusal);
            Assert.That(refusal, Is.Null);
            var ctx = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), ctx);
            Assert.That(ctx.Issues, Is.Empty);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_instance), dry);
            Assert.That(dry.Changes.Select(c => c.target), Is.Empty, "a second build changes nothing");

            Transform box = _instance.transform.Find("Box");
            Assert.That(_instance.transform.Find("SIGN").GetComponent<M3trik.Unitytk.RenderEffects.Highlight>().pulse, Is.False,
                        "auto: the task only points the sign out, a steady glow");
            Assert.That(box.GetComponent<M3trik.Unitytk.RenderEffects.Highlight>().pulse, Is.True, "A03 has the user act on the box: it pulses");
            var kit = ScriptableObject.CreateInstance<TaskSettings>();
            var boxGlow = box.GetComponent<M3trik.Unitytk.RenderEffects.Highlight>();
            var signGlow = _instance.transform.Find("SIGN").GetComponent<M3trik.Unitytk.RenderEffects.Highlight>();
            // The kit's default mark is the part itself glowing (the user, 2026-11-28: "on most things we want a full
            // highlight"); this held the earlier default, a mark around every part, and no floor on a look, and failed.
            Assert.That((boxGlow.halo, boxGlow.pulseFloor, boxGlow.intensity, boxGlow.On), Is.EqualTo((false, kit.highlightFloor, 1f, true)),
                        "the user's next act: the box itself glowing, its pulse's low point its settings'");
            Assert.That((signGlow.halo, signGlow.pulseFloor, signGlow.intensity), Is.EqualTo((false, kit.highlightFloor, 1f)),
                        "a part only pointed out is marked as plainly, by the same settings");
            UnityEngine.Object.DestroyImmediate(kit);
            var sequence = GameObject.Find("Task").GetComponent<M3trik.Unitytk.Steps.Sequence>();
            var page = GameObject.Find("Placard").transform.Find("A02").GetComponent<M3trik.Unitytk.Panels.PlacardPage>();
            Assert.That(page.waiting, Is.EqualTo(new[] { "Next" }));
            Assert.That(GameObject.Find("Placard").transform.Find("A01").GetComponent<M3trik.Unitytk.Panels.PlacardPage>().waiting, Is.Empty,
                        "A01 asks for nothing: its Next is there at once");
            Live(_wrench);
            var step = sequence.steps.Find(s => s.id == "A02");
            Live(step.onComplete);
            var hand = new GameObject("HAND").AddComponent<Hand>();
            hand.transform.SetParent(_instance.transform);

            sequence.Begin();
            Assert.That(sequence.Choose("Next"), Is.True);
            Assert.That(sequence.Current.id, Is.EqualTo("A02"));
            Assert.That(sequence.Choose("Next"), Is.False, "the wrench not taken: no Next yet");
            Assert.That(page.Offered, Is.Empty);
            Assert.That(_wrench.GetComponent<Target>().Select(hand), Is.True);
            Assert.That(page.Offered, Is.EqualTo(new[] { "Next" }), "taken: Next shows");
            Assert.That(sequence.Choose("Next"), Is.True);
            Assert.That(sequence.Current.id, Is.EqualTo("A03"));
        }

        [Test]
        public void A_built_task_runs_step_by_step_as_its_sheet_says()
        {
            var plan = SheetPlan.Read(
                "{\"version\": 6, \"steps\": [" +
                "{\"id\": \"A01\", \"name\": \"Wrench the box\", \"actions\": [" + TakeWrench + "," + UseBox + "," + HoldWrench + "," +
                "{\"behavior\": \"advance\", \"text\": \"Auto Advance\"}]}," +
                "{\"id\": \"A02\", \"name\": \"Send it back\", \"actions\": [" +
                "{\"behavior\": \"use\", \"text\": \"Selecting the box with wrench in hand triggers Box Outro animation\", \"targets\": [\"Box\"], " +
                "\"clip\": \"Outro\", \"fields\": {\"tool\": \"WRENCH_GRP\"}}," +
                "{\"behavior\": \"pause\", \"text\": \"Selecting 'Next' triggers step advancement\", \"fields\": {\"label\": \"Next\"}}]}]}",
                "task", out string refusal);
            Assert.That(refusal, Is.Null);
            var ctx = new OpContext();
            ManifestsActions.Build(plan, new ManifestScene(_instance), ctx);
            Assert.That(ctx.Issues, Is.Empty);
            Transform box = _instance.transform.Find("Box");
            var player = _instance.GetComponent<ClipPlayer>();
            var sequence = GameObject.Find("Task").GetComponent<M3trik.Unitytk.Steps.Sequence>();
            Live(box.gameObject);
            Live(_wrench);
            Live(player.onFinished);
            var hand = new GameObject("HAND").AddComponent<Hand>();
            hand.transform.SetParent(_instance.transform);

            sequence.Begin();
            Assert.That(sequence.Current.id, Is.EqualTo("A01"));
            Assert.That(_wrench.GetComponent<Target>().Select(hand), Is.True);
            Assert.That(box.GetComponent<Target>().Select(hand), Is.True);
            player.Finish();
            Assert.That(sequence.Current.id, Is.EqualTo("A01"), "complete, it runs long enough to be read");
            sequence.Tick(60f);
            Assert.That(sequence.Current.id, Is.EqualTo("A02"), "Intro's end completed A01, which went on by itself");
            Assert.That(_wrench.GetComponent<Target>().enabled, Is.False, "the wrench is A01's alone");
            Assert.That(box.GetComponent<Target>().Select(hand), Is.True);
            player.Finish();
            Assert.That(sequence.Current.id, Is.EqualTo("A02"), "A02 waits for its Next");
            Assert.That(sequence.Choose("Next") && sequence.Finished);
        }

        [Test]
        public void A_build_plans_what_it_then_does_is_one_undo_step_and_converges()
        {
            var plan = Plan(TakeWrench + "," + UseBox + "," + HoldWrench);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_instance), dry);
            Assert.That(_instance.GetComponent<ClipPlayer>() == null && _wrench.GetComponent<Holdable>() == null, "a dry run builds nothing");

            OpContext.RunMenu("Build Tasks", ctx =>
            {
                ManifestsActions.Build(plan, new ManifestScene(_instance), ctx);
                Assert.That(ctx.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            });
            Assert.That(_instance.GetComponent<ClipPlayer>().Find("Intro"), Is.Not.Null);

            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, new ManifestScene(_instance), again);
            Assert.That(again.Changes, Is.Empty);

            Undo.PerformUndo();
            Assert.That(_instance.GetComponent<ClipPlayer>() == null && _wrench.GetComponent<Holdable>() == null,
                        "one Ctrl+Z took the build away");
        }
    }
}
