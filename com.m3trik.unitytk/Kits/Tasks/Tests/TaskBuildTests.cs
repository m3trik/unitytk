using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Placement;
using M3trik.Unitytk.Tools.Manifests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks.Tests
{
    /// <summary>
    /// <see cref="ManifestsActions"/> over the package's Tasks sample as a task: a rebuild places the delivery and builds it, a second plans
    /// nothing, an adjusted spot survives a rebuild, a reset that discards puts it back where the build
    /// puts it.
    /// </summary>
    public class TaskBuildTests
    {
        Manifest _task;
        TaskSettings _settings;
        string _twins;
        static int _setups;  // how many times a reset ran this test assembly's own setup

        // A project's own setup of a task's fresh scene, as a [ManifestSceneSetup] method is found and run.
        [ManifestSceneSetup(typeof(TaskBuild))]
        static void CountSetup(Manifest task, ManifestScene scene, OpContext ctx)
        {
            if (scene != null && scene.Root != null) _setups++;
        }

        [SetUp]
        public void SetUp()
        {
            Sample sample = Sample.FindByPackage("com.m3trik.unitytk", null).First(s => s.displayName == "Tasks");
            string full = Path.GetFullPath(sample.importPath).Replace('\\', '/');
            string folder = "Assets" + full.Substring(Path.GetFullPath(Application.dataPath).Replace('\\', '/').Length);
            _task = ScriptableObject.CreateInstance<Manifest>();
            _task.hideFlags = HideFlags.HideAndDontSave;  // kept across the new scenes a reset opens, as a task asset is
            _task.plan = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/cabinet.plan.json");
            _task.delivery = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/cabinet.fbx");
            _settings = ScriptableObject.CreateInstance<TaskSettings>();
            _settings.hideFlags = HideFlags.HideAndDontSave;
            _settings.debugTools = true;  // the sample's own choice, as its demo recipe sets it (its page a step is its plan's)
            _task.settings.Add(_settings);
            _twins = TaskScene.TwinsPath(_task);
            Assert.That(_task.plan != null && _task.delivery != null, "the Tasks sample is imported");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_task);
            Object.DestroyImmediate(_settings);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(_twins);  // the twins a build prepared beside the sample's plan
        }

        // An arrow the build placed for the sample's first step.
        static PlacedSpot Arrow() => Object.FindObjectsByType<PlacedSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                                           .First(s => s.key.StartsWith("indicate/"));

        // Walked 2026-11-28 (the maintainer: "the tools are now being held too far away"): the hand's place set anew, a
        // rebuild of the scene left the hand where its first build had put it: a rig in the scene was the scene's own, the
        // build's own included. Where the rig stands stays a person's to keep (the test below).
        [Test]
        public void A_rebuild_brings_the_hand_of_the_rig_it_made_where_the_tasks_settings_say()
        {
            ManifestsActions.Build(_task, new OpContext());
            Camera eyes = Camera.main;
            var hand = eyes.GetComponentInChildren<M3trik.Unitytk.Interaction.Hand>();
            Assert.That(hand.transform.localPosition, Is.EqualTo(_settings.handInView), "premise: the hand where the settings put it");
            Vector3 start = eyes.transform.position;
            _settings.handInView = new Vector3(0.1f, -0.1f, 0.3f);
            _settings.startBack += 1f;
            var plan = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, plan);
            Assert.That(hand.transform.localPosition, Is.Not.EqualTo(_settings.handInView), "a dry run moves nothing");
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(hand.transform.localPosition, Is.EqualTo(_settings.handInView), "its hand, where the settings now say");
            Assert.That(eyes.transform.position, Is.EqualTo(start), "the rig stays where it stood: its start is set as it is made");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes, Is.Empty, "and a build after that changes nothing");
        }

        // scripts-a6's frame review (2026-11-28): every cue popped, an arrow and a highlight there in one frame and gone in the
        // next, a page's text swapped in one. The task's cue ease reaches each cue it builds (its arrows, its highlights, its
        // placard), one setting, its default the arrow's own; 0 takes every ease away (a user who wants no motion); a dry run
        // plans what its live run makes, and a build after that changes nothing.
        [Test]
        public void The_tasks_cue_ease_reaches_every_arrow_highlight_and_page_it_builds()
        {
            Assert.That(_settings.cueEase, Is.EqualTo(M3trik.Unitytk.Indicators.Indicator.DefaultEase), "the arrow's own, by default");
            ManifestAssessment built = ManifestsActions.Build(_task, new OpContext());
            M3trik.Unitytk.Indicators.Indicator[] arrows() => built.rows.SelectMany(r => r.parts).OfType<M3trik.Unitytk.Indicators.Indicator>().ToArray();
            M3trik.Unitytk.RenderEffects.Highlight[] glows() => built.rows.SelectMany(r => r.parts).OfType<M3trik.Unitytk.RenderEffects.Highlight>().ToArray();
            Assume.That(arrows().Length > 0 && glows().Length > 0, "premise: the sample points with arrows and highlights");
            Assert.That(arrows().All(a => Mathf.Approximately(a.ease, _settings.cueEase)), "each arrow eases as the task says");
            Assert.That(glows().All(h => Mathf.Approximately(h.ease, _settings.cueEase)), "each highlight too");
            var placard = Object.FindAnyObjectByType<M3trik.Unitytk.Panels.Placard>();
            Assert.That(placard.fade, Is.EqualTo(_settings.cueEase), "and its pages");

            _settings.cueEase = 0f;  // no motion
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, dry);
            var live = new OpContext();
            built = ManifestsActions.Build(_task, live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))),
                        "a dry run plans what its live run makes");
            Assert.That(arrows().All(a => a.ease == 0f) && glows().All(h => h.ease == 0f) && placard.fade == 0f, "every cue at once");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes, Is.Empty, "a build after that changes nothing");
        }

        [Test]
        public void A_rebuild_places_and_builds_the_task_converges_and_keeps_what_was_adjusted()
        {
            ManifestAssessment built = ManifestsActions.Build(_task, new OpContext());
            Assert.That(built.rows.All(r => r.state == ManifestAssessment.State.Ready), built.Summary());
            Assert.That(ManifestsActions.Placed(_task.delivery), Is.Not.Null, "its delivery placed in the open scene");
            Assert.That(Object.FindAnyObjectByType<M3trik.Unitytk.Steps.SequenceDebugCommands>(), Is.Not.Null, "with its debug tools");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes, Is.Empty, "built already: nothing to do");

            PlacedSpot arrow = Arrow();
            arrow.transform.position += Vector3.up * 0.2f;  // a person moves it
            Vector3 moved = arrow.transform.position;
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(Vector3.Distance(Arrow().transform.position, moved), Is.LessThan(1e-4f), "kept where it was moved");
            Assert.That(_task.moved.Select(v => v.name), Has.Some.StartsWith("indicate/"), "the adjustment kept in the task's manifest");

            _settings.debugTools = false;  // the switch, off: a build takes the debug tools away
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(Object.FindAnyObjectByType<M3trik.Unitytk.Steps.SequenceDebugCommands>() == null, "debug tools off: none left in the scene");
            _settings.debugTools = true;

            int before = _setups;
            ManifestsActions.Reset(_task, discard: true, new OpContext());
            Assert.That(_setups, Is.EqualTo(before + 1), "a project's own setup runs once on a reset, with the task built");
            Assert.That(_task.moved, Is.Empty, "discarded");
            Assert.That(Vector3.Distance(Arrow().transform.position, moved), Is.GreaterThan(0.1f), "back where the build puts it, in a new scene");
        }

        [Test]
        public void A_highlights_style_and_color_a_fades_seconds_and_a_played_takes_speed_reach_what_they_build()
        {
            // The sheet's format declares all four, and no builder took them: a row that wrote one built as if it had not.
            ManifestsActions.Build(_task, new OpContext());
            const string latches = "CABINET|CABINET_LATCHES_GRP", bolt = "CABINET|BOLT_GRP";
            // The row names the pair; the step has the user work each latch, so each is marked by itself (the user, 2026-11-29:
            // "after one plug is clicked both plugs remain highlighted ... it should only be the remaining plug"), by the row's settings.
            var glow = ManifestsActions.SceneOf(_task).Node(latches + "|LATCH_UPPER_GRP").GetComponent<M3trik.Unitytk.RenderEffects.Highlight>();
            Assert.That(ManifestsActions.SceneOf(_task).Node(latches).GetComponent<M3trik.Unitytk.RenderEffects.Highlight>(), Is.Null, "the pair is not marked as one");
            // The maintainer (2026-11-28): "Do all highlight types (ring, outline, etc) pulse (they should by default)?"
            Assert.That(glow.pulse, Is.True, "by default it pulses");
            Assert.That(glow.pulseFloor, Is.EqualTo(_settings.highlightFloor), "its low point its settings', as every pulsing highlight's is");
            // The maintainer (2026-11-29), asked which blue and which pulse, chose the defaults of the authoring tool's
            // highlight, for the rings, outlines and arrows too ("#0054DD for everything"), and the rings
            // fading fully as its glow does. That tool keys pythontk's effect recipe: its bright color added whole, falling to
            // its dim (black: nothing) between beats, at the recipe's cadence, which a plain Highlight takes by default.
            var fresh = ScriptableObject.CreateInstance<TaskSettings>();
            var plain = new GameObject("plain").AddComponent<M3trik.Unitytk.RenderEffects.Highlight>();
            try
            {
                Assert.That((fresh.highlightFloor, fresh.highlightStrength), Is.EqualTo((plain.pulseFloor, 1f)),
                            "a pulse that falls to nothing between beats, its color added whole: the DCC tool's");
                Assert.That(TaskSettings.DefaultHighlightFloor, Is.EqualTo(fresh.highlightFloor), "its default the kit's own constant");
                var near = new UnityEngine.TestTools.Utils.ColorEqualityComparer(0.002f);
                Assert.That(fresh.color, Is.EqualTo(plain.color).Using(near), "every cue's default is the DCC tool's highlight color (#0054DD)");
                Assert.That(fresh.color, Is.EqualTo(M3trik.Unitytk.Indicators.Indicator.DefaultColor), "an arrow's alike: one color");
                Assert.That(glow.color, Is.EqualTo(plain.color).Using(near), "a part glowing on its own surfaces glows as a delivery's highlight does");
                Assert.That((glow.colorDim, glow.pulsePeriod, glow.pulseDuty, glow.pulseRamp),
                            Is.EqualTo((plain.colorDim, plain.pulsePeriod, plain.pulseDuty, plain.pulseRamp)),
                            "falling to the recipe's dim color, at the recipe's cadence");
            }
            finally
            {
                Object.DestroyImmediate(plain.gameObject);
                Object.DestroyImmediate(fresh);
            }
            // The user (2026-11-28): "the border highlights are a nice option, but it shouldn't be default. on most things we
            // want a full highlight"; rings "there might be one or two actual cases where we need them".
            Assert.That(glow.halo, Is.False, "by default the part itself glows (a full highlight): no ring, no border");
            Assert.That(glow.neutral, Is.False, "over its own colours by default");
            var own = new OpContext();
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.style), "steady", own);  // as a sheet writes it
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.color), "#3399FF", own);
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.highlightEdge), "true", own);
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.mark), "ring", own);  // as a sheet writes it
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.ringSize), "0.05", own);  // the sheet's size
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.highlightNeutral), "true", own);
            ManifestsActions.SetTune(_task, "B01", bolt, "hide", nameof(TaskSettings.fade), "2.5", own);
            ManifestsActions.SetTune(_task, "B01", "", "play", nameof(TaskSettings.speed), "2", own);
            Assert.That(own.Issues.Select(i => i.message), Is.Empty);
            ManifestsActions.Build(_task, new OpContext());

            Assert.That(glow.pulse, Is.False, "steady, as its style says");
            Assert.That(ColorUtility.ToHtmlStringRGB(glow.color), Is.EqualTo("3399FF"));
            Assert.That(glow.colorDim, Is.EqualTo(M3trik.Unitytk.RenderEffects.Highlight.DimOf(glow.color)), "its dim colour with it");
            Assert.That(glow.ringEdge, "its ring's dark edge, as its own setting says (highlightEdge)");
            Assert.That((glow.halo, glow.shape), Is.EqualTo((true, M3trik.Unitytk.RenderEffects.MarkShape.Ring)), "a ring, as its row's mark says, whatever its size");
            Assert.That(glow.ringSize, Is.EqualTo(0.05f), "at least as wide as its row's size");
            Assert.That(glow.neutral, Is.True, "drawn neutral while it glows, as its row asks");
            ManifestsActions.SetTune(_task, "A01", latches, "highlight", nameof(TaskSettings.mark), "border", own);
            ManifestsActions.Build(_task, new OpContext());
            Assert.That((glow.halo, glow.shape), Is.EqualTo((true, M3trik.Unitytk.RenderEffects.MarkShape.Outline)), "a border: an outline along its edges");
            var fade = ManifestsActions.SceneOf(_task).Node(bolt).GetComponents<M3trik.Unitytk.RenderEffects.FadeTo>().Single(f => f.alpha == 0f);
            Assert.That(fade.seconds, Is.EqualTo(2.5f));
            var player = ManifestsActions.Placed(_task.delivery).GetComponent<M3trik.Unitytk.Interaction.ClipPlayer>();
            Assert.That(player.Find("B01_2").speed, Is.EqualTo(2f));
            Assert.That(player.Find("B01_1").speed, Is.EqualTo(1f), "the take before it plays as it was animated");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "and a second build changes nothing");
        }

        // A person's change of a plain field, by its kind: a value no build gives it.
        static object Changed(object value)
        {
            switch (value)
            {
                case float f: return f + 0.37f;
                case int i: return i + 3;
                case bool b: return !b;
                case string s: return s + " (edited)";
                case Color c: return new Color(1f - c.r, c.g, 0.25f, c.a);
                case Vector2 v: return v + new Vector2(0.11f, 0.07f);
                case Vector3 v: return v + new Vector3(0.11f, 0.07f, 0.05f);
                default:
                    System.Array names = System.Enum.GetValues(value.GetType());
                    return names.GetValue((System.Array.IndexOf(names, value) + 1) % names.Length);
            }
        }

        [Test]
        public void What_a_person_changes_on_any_part_a_build_made_is_kept_listed_and_reverted()
        {
            // A page's text and spot and a press's seconds were put back by the next build with nothing said; what
            // survived (a stand-off, a reach) was unknown to the manifest, so a new scene lost it and nothing reverted it.
            _settings.debugTools = false;
            ManifestAssessment built = ManifestsActions.Build(_task, new OpContext());
            Assert.That(ManifestsActions.Adjustments(_task), Is.Empty, "a build's own work is no adjustment");

            // Every plain field of every part the build holds, changed as an inspector changes it.
            var parts = built.shared.parts.Concat(built.steps.SelectMany(s => s.parts.Concat(s.rows.SelectMany(r => r.parts))))
                             .OfType<MonoBehaviour>().Where(p => p != null).Distinct().ToList();
            Assert.That(parts.Select(p => p.GetType().Name).Distinct().Count(), Is.GreaterThan(6), "the task's parts, of many kinds");
            var set = new System.Collections.Generic.List<(MonoBehaviour part, System.Reflection.FieldInfo field, object value)>();
            foreach (MonoBehaviour part in parts)
                foreach (System.Reflection.FieldInfo field in part.GetType().GetFields())
                {
                    System.Type kind = field.FieldType;
                    bool plain = kind == typeof(float) || kind == typeof(int) || kind == typeof(bool) || kind == typeof(string) || kind.IsEnum
                                 || kind == typeof(Color) || kind == typeof(Vector2) || kind == typeof(Vector3);
                    if (!plain || field.IsStatic || field.IsLiteral || field.IsInitOnly || field.IsNotSerialized) continue;
                    if (System.Attribute.IsDefined(field, typeof(HideInInspector))) continue;
                    object value = Changed(field.GetValue(part));
                    field.SetValue(part, value);
                    set.Add((part, field, value));
                }
            Assert.That(set.Count, Is.GreaterThan(40), "many fields of many parts");

            var quiet = ManifestsActions.Assess(_task);
            var busy = quiet.steps.SelectMany(s => s.rows).Where(r => r.NeedsBuild)
                            .Select(r => $"{r.step} {r.behavior}: {string.Join(" | ", r.changes.Select(c => c.action))}").ToList();
            Assert.That(busy.Where(row => !row.Contains(" point: ") && !row.Contains(" grab: ")), Is.Empty,
                        "what a person adjusted is no work for a build; only a field a behavior keeps as its object's own setting " +
                        "(an arrow's size, a take's held pose) waits on one, which keeps it as that");
            Assert.That(quiet.adjusted.Count, Is.GreaterThan(40), "each is listed, before any build keeps it");

            var kept = new OpContext();
            ManifestsActions.Build(_task, kept);
            // (A field a behavior keeps as its object's setting is kept as text: a color to the nearest of 255 steps.)
            bool Same(object now, object was) => now is Color a && was is Color b
                ? Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < 0.02f : Equals(now, was);
            var lost = set.Where(each => each.part == null || !Same(each.field.GetValue(each.part), each.value))
                          .Select(each => $"{(each.part == null ? "(gone)" : each.part.GetType().Name)}.{each.field.Name}").Distinct().ToList();
            Assert.That(lost, Is.Empty, "a build keeps every one");
            Assert.That(kept.Changes.Select(c => c.action), Has.Some.StartsWith("keep what was adjusted in the scene"));
            Assert.That(_task.adjusted.Count, Is.GreaterThan(40), "kept in the manifest");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "and a second build changes nothing");

            // A new scene built with the adjustments kept has them; a revert gives each part what the build gave it.
            ManifestsActions.Reset(_task, discard: false, new OpContext());
            System.Collections.Generic.List<ManifestAdjustment> carried = ManifestsActions.Adjustments(_task);
            Assert.That(carried.Count(a => a.part != null), Is.GreaterThan(40), "carried into the new scene");
            ManifestAdjustment page = carried.First(a => a.part is M3trik.Unitytk.Panels.PlacardPage && a.field == nameof(M3trik.Unitytk.Panels.PlacardPage.text));
            Assert.That(((M3trik.Unitytk.Panels.PlacardPage)page.part).text, Does.EndWith(" (edited)"));
            Assert.That(ManifestsActions.RevertAdjustments(_task, page.part, new OpContext()), Is.GreaterThan(0));
            Assert.That(((M3trik.Unitytk.Panels.PlacardPage)page.part).text, Is.EqualTo(page.built), "one part's, put back");
            Assert.That(ManifestsActions.Revert(_task, ctx: new OpContext()), Is.GreaterThan(40), "Revert All Edits takes the rest");
            Assert.That(ManifestsActions.Adjustments(_task), Is.Empty);
            Assert.That(_task.adjusted, Is.Empty);
            ManifestsActions.Build(_task, new OpContext());  // an arrow's own size and color were settings of its object: a build gives it the kit's again
            var settled = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, settled);
            Assert.That(settled.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "the scene stands as built again");
            Assert.That(ManifestsActions.Adjustments(_task), Is.Empty, "with nothing adjusted");
        }

        [Test]
        public void A_takes_window_and_speed_set_on_the_clip_player_are_its_rows_kept_into_a_new_scene_and_reverted()
        {
            // The real task (2026-11-26): a take given Auto off, From 0.1 and Speed 2 on the clip player was listed nowhere,
            // and a scene built anew played it from 0 at 1.
            _settings.debugTools = false;
            ManifestsActions.Build(_task, new OpContext());
            M3trik.Unitytk.Interaction.ClipPlayer.Entry Entry()
                => ManifestsActions.Placed(_task.delivery).GetComponent<M3trik.Unitytk.Interaction.ClipPlayer>().Find("B01_1");
            float found = Entry().from, until = Entry().until;
            Assert.That(Entry().auto, Is.True, "its window found from its motion");
            Entry().auto = false;  // as the inspector sets them
            Entry().from = found + 0.1f;
            Entry().speed = 2f;

            ManifestAssessment quiet = ManifestsActions.Assess(_task);
            Assert.That(quiet.steps.SelectMany(s => s.rows).Where(r => r.NeedsBuild).Select(r => $"{r.step} {r.behavior}"),
                        Is.EqualTo(new[] { "B01 use" }), "said on its row, which a build keeps them for");
            ManifestsActions.Build(_task, new OpContext());
            string[] kept = _task.tunes.Where(t => t.step == "B01").SelectMany(t => t.values).Select(v => v.name).ToArray();
            Assert.That(kept, Is.SupersetOf(new[] { nameof(TaskSettings.playFrom), nameof(TaskSettings.speed) }), "kept as the row's own");
            Assert.That(kept, Has.No.Member(nameof(TaskSettings.playUntil)), "what was not changed is not kept");
            Assert.That(_task.tunes.Where(t => t.step == "B01").Select(t => (t.target, t.behavior, t.row)), Is.EqualTo(new[] { ("", "use", 4) }),
                        "under the row itself, never its object: the take is the row's whatever objects it names");
            var settled = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, settled);
            Assert.That(settled.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "and a second build changes nothing");

            ManifestsActions.Reset(_task, discard: false, new OpContext());
            Assert.That((Entry().auto, Entry().speed), Is.EqualTo((false, 2f)), "a scene built anew gives them again");
            Assert.That(Entry().from, Is.EqualTo(found + 0.1f).Within(1e-5f));
            Assert.That(Entry().until, Is.EqualTo(until).Within(1e-5f), "its end found from its motion, as before");

            Assert.That(ManifestsActions.Revert(_task, "B01", ctx: new OpContext()), Is.GreaterThan(0));
            ManifestsActions.Build(_task, new OpContext());
            Assert.That((Entry().auto, Entry().speed), Is.EqualTo((true, 1f)), "reverted: found from its motion, at its speed");
            Assert.That(Entry().from, Is.EqualTo(found).Within(1e-5f));
        }

        [Test]
        public void A_rows_take_is_set_on_the_row_never_on_one_of_its_objects_and_reaches_its_clip()
        {
            // A Use row offered its take's window and speed on every object it names (Settings for 'X'), and the build read them
            // for its first object alone: a value set on any other did nothing. The clip player keeps one entry a take. (B01's
            // rows as its sheet writes them: its Use is its fifth, its Play its sixth.)
            const string bolt = "CABINET|BOLT_GRP";
            string[] take = { nameof(TaskSettings.speed), nameof(TaskSettings.playFrom), nameof(TaskSettings.playUntil) };
            string[] offered = ManifestsActions.Offered(_task, "B01", bolt, "use", 4);
            Assert.That(offered, Is.Not.Empty, "an object of a use row is offered settings of its own");
            Assert.That(offered.Intersect(take), Is.Empty, "but never its row's take");
            Assert.That(offered, Does.Contain(nameof(TaskSettings.placedStays)), "and its parts': a use brought near is built by place");
            Assert.That(ManifestsActions.Offered(_task, "B01", bolt, "use", 4, wholeRow: true), Is.EquivalentTo(take), "its row is");
            Assert.That(ManifestsActions.Offered(_task, "B01", bolt, "use", 4), Does.Contain(nameof(TaskSettings.useTrigger)), "how one object plays it stays its own");
            Assert.That(ManifestsActions.Offered(_task, "B01", "", "play", 5), Is.EquivalentTo(take), "a Play row, which names no object, is offered its own");
            var refused = new OpContext();
            Assert.That(ManifestsActions.SetTune(_task, "B01", bolt, "use", nameof(TaskSettings.speed), "3", refused, 4), Is.False);
            Assert.That(refused.Issues.Select(i => i.code), Is.EqualTo(new[] { ManifestsActions.SettingCode }), "refused for one object, and said");

            var own = new OpContext();
            Assert.That(ManifestsActions.SetTune(_task, "B01", "", "use", nameof(TaskSettings.speed), "2", own, 4), Is.True);
            Assert.That(ManifestsActions.SetTune(_task, "B01", "", "play", nameof(TaskSettings.speed), "3", own), Is.True, "every Play row of the step");
            Assert.That(own.Issues, Is.Empty);
            ManifestsActions.Build(_task, new OpContext());
            M3trik.Unitytk.Interaction.ClipPlayer Player() => ManifestsActions.Placed(_task.delivery).GetComponent<M3trik.Unitytk.Interaction.ClipPlayer>();
            Assert.That(Player().Find("B01_1").speed, Is.EqualTo(2f), "the row's take, at its row's speed");
            Assert.That(Player().Find("B01_2").speed, Is.EqualTo(3f), "a row of the step's own beside it under the same empty target keeps its own");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "a second build changes nothing");

            // An object whose row is its own (a take of its own) keeps its take as its own: it is that row.
            Assert.That(ManifestsActions.SetRowField(_task, "B01", bolt, "use", "clip", "B01_1", row: 4), Is.True);
            Assert.That(ManifestsActions.Offered(_task, "B01", bolt, "use", 4), Is.SupersetOf(take), "its row is the object's own");
            Assert.That(ManifestsActions.Offered(_task, "B01", bolt, "use", 4, wholeRow: true), Is.Empty);
            Assert.That(ManifestsActions.SetTune(_task, "B01", bolt, "use", nameof(TaskSettings.speed), "4", row: 4), Is.True);
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(Player().Find("B01_1").speed, Is.EqualTo(4f), "its own row's take, at its own speed");
        }

        [Test]
        public void A_helper_a_person_moves_is_kept_listed_on_its_row_and_put_back_by_a_revert()
        {
            // A moved arrow was kept by the next build (then in a tuning file of its own), but the manifest listed no adjustment for
            // it and offered no way back short of forgetting every one.
            _settings.debugTools = false;
            ManifestsActions.Build(_task, new OpContext());
            PlacedSpot spot = Object.FindObjectsByType<PlacedSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                                    .First(each => each.key.StartsWith("indicate/"));
            Vector3 placed = spot.transform.position;
            spot.transform.position += Vector3.up * 0.25f;

            Assert.That(ManifestsActions.Adjustments(_task).Select(a => (a.part, a.field)), Is.EqualTo(new[] { ((Component)spot, "place") }),
                        "listed, before any build keeps it");
            ManifestAssessment quiet = ManifestsActions.Assess(_task);
            Assert.That(quiet.steps.SelectMany(s => s.rows).Where(r => r.NeedsBuild), Is.Empty, "a moved helper is no work for a build");
            var rows = quiet.steps.SelectMany(s => s.rows).Where(r => r.adjusted.Any(a => a.part == spot)).ToList();
            Assert.That(rows.Select(r => (r.behavior, r.part)), Is.EqualTo(new[] { ("point", "arrow") }), "said on the row that placed it: its block's, built by its arrow");
            Assert.That(rows[0].Status, Is.EqualTo(ManifestStatus.Adjusted));
            Assert.That(rows[0].parts, Does.Contain(spot), "and held by it: Select, Edit and Revert reach it");

            ManifestsActions.Build(_task, new OpContext());
            Assert.That(Vector3.Distance(spot.transform.position, placed + Vector3.up * 0.25f), Is.LessThan(1e-4f), "a build keeps it there");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "and a second build changes nothing");

            Assert.That(ManifestsActions.RevertAdjustments(_task, spot, new OpContext()), Is.EqualTo(1));
            Assert.That(Vector3.Distance(spot.transform.position, placed), Is.LessThan(1e-4f), "a revert puts it back where the build placed it");
            Assert.That(ManifestsActions.Adjustments(_task), Is.Empty);
            var settled = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, settled);
            Assert.That(settled.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "the scene stands as built again");
        }

        [Test]
        public void Place_again_drops_a_moved_spots_keep_and_its_first_placement_and_the_next_build_searches_anew()
        {
            // Place Again was tested only for a spot no one had moved: that the move its manifest kept goes with it, so the
            // next build puts the spot where the search finds it and not back where the person had it, was never seen.
            _settings.debugTools = false;
            ManifestsActions.Build(_task, new OpContext());
            PlacedSpot spot = Arrow();
            Transform arrow = spot.transform;
            string key = spot.key;
            Vector3 placed = arrow.position;
            arrow.position += Vector3.up * 0.25f;  // a person moves it
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(_task.moved.Select(v => v.name), Does.Contain(key), "premise: its manifest keeps the move");

            var dry = new OpContext(dryRun: true);
            Assert.That(ManifestsActions.PlaceAgain(_task, spot, dry), Is.EqualTo(1));
            Assert.That(_task.moved.Select(v => v.name), Does.Contain(key), "a dry run plans it, and changes nothing");
            Assert.That(ManifestsActions.PlaceAgain(_task, spot, new OpContext()), Is.EqualTo(1));
            Assert.That(_task.moved.Select(v => v.name), Has.No.Member(key), "the move a person made of it goes");
            Assert.That(arrow.GetComponent<PlacedSpot>() == null, "and its first placement");

            ManifestsActions.Build(_task, new OpContext());
            PlacedSpot again = arrow.GetComponent<PlacedSpot>();
            Assert.That(again != null && again.key == key, "placed anew, under its key");
            Assert.That(again.Adjusted, Is.False, "where the search put it");
            Assert.That(Vector3.Distance(arrow.position, placed), Is.LessThan(1e-3f), "found as first found, the scene as it was: not where it was moved");
            Assert.That(_task.moved.Select(v => v.name), Has.No.Member(key), "and nothing of the move comes back");
        }

        [Test]
        public void A_pictures_field_of_view_set_on_its_own_camera_is_its_rows_kept_into_a_new_scene()
        {
            // The picture's camera was bound to its row's field of view, but no test set one on the camera and built again:
            // that the next build keeps a person's angle as the row's, and a scene built anew gives it again, was never seen.
            _settings.debugTools = false;
            const string door = "CABINET|DOOR_GRP";
            Assert.That(ManifestsActions.SetAssigned(_task, "A02", door, "display", true, new OpContext()), Is.True, "a picture of the door, added here");
            ManifestsActions.Build(_task, new OpContext());
            string pip = TaskKit.PipName(ManifestsActions.Plan(_task, out _), _settings);
            Camera Lens() => GameObject.Find(pip).transform.Find("A02").GetComponent<M3trik.Unitytk.Panels.PipShot>().from.GetComponent<Camera>();
            Assert.That(Lens().fieldOfView, Is.EqualTo(M3trik.Unitytk.Panels.PipView.DefaultFieldOfView).Within(1e-4f), "premise: the view's");
            Lens().fieldOfView = 35f;  // as its inspector sets it

            ManifestsActions.Build(_task, new OpContext());
            Assert.That(_task.TuneOf("A02", door, "display")?.Get(nameof(TaskSettings.pipFieldOfView)), Is.EqualTo("35"), "kept as the row's own");
            Assert.That(Lens().fieldOfView, Is.EqualTo(35f).Within(1e-4f), "and the camera keeps it");
            var settled = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, settled);
            Assert.That(settled.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "a second build changes nothing");

            ManifestsActions.Reset(_task, discard: false, new OpContext());
            Assert.That(Lens().fieldOfView, Is.EqualTo(35f).Within(1e-4f), "a scene built anew gives it again");
        }

        [Test]
        public void A_tools_fit_set_on_the_tool_after_a_build_is_kept_listed_on_its_rows_carried_and_put_back()
        {
            // The real task's screwdriver was rigged across its screws, its pivot at its middle: a rig's fault no build can
            // know, so a person's to set, and after a build that is the tool's own tip fields. Set there, they stood in the
            // scene, but no row held the tool: the manifest listed nothing, offered no way back, and a scene built anew
            // lost them.
            _settings.debugTools = false;
            ManifestsActions.Build(_task, new OpContext());
            Interaction.Holdable tool = Object.FindObjectsByType<Interaction.Holdable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                                              .OrderBy(each => each.name).First();
            string name = tool.name;
            Vector3 tip = new Vector3(0f, 0f, 0.111f), turn = new Vector3(0f, -90f, 0f);
            Assert.That((tool.tipPosition, tool.tipRotation), Is.EqualTo((Vector3.zero, Vector3.zero)), "as rigged: nothing fits it yet");
            tool.tipPosition = tip;  // as its inspector sets them
            tool.tipRotation = turn;

            Assert.That(ManifestsActions.Adjustments(_task).Where(a => a.part == tool).Select(a => a.field),
                        Is.EquivalentTo(new[] { nameof(Interaction.Holdable.tipPosition), nameof(Interaction.Holdable.tipRotation) }),
                        "listed, before any build keeps it");
            ManifestAssessment quiet = ManifestsActions.Assess(_task);
            Assert.That(quiet.steps.SelectMany(s => s.rows).Where(r => r.NeedsBuild), Is.Empty, "a fitted tool is no work for a build");
            var rows = quiet.steps.SelectMany(s => s.rows).Where(r => r.adjusted.Any(a => a.part == tool)).ToList();
            Assert.That(rows, Is.Not.Empty, "said on the rows that put it in hand or work with it");
            Assert.That(rows.Select(r => r.Status).Distinct(), Is.EqualTo(new[] { ManifestStatus.Adjusted }));

            ManifestsActions.Build(_task, new OpContext());
            Assert.That((tool.tipPosition, tool.tipRotation), Is.EqualTo((tip, turn)), "a build keeps it");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "and a second build changes nothing");

            ManifestsActions.Reset(_task, discard: false, new OpContext());
            tool = Object.FindObjectsByType<Interaction.Holdable>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(each => each.name == name);
            Assert.That((tool.tipPosition, tool.tipRotation), Is.EqualTo((tip, turn)), "carried into a scene built anew");
            Assert.That(ManifestsActions.RevertAdjustments(_task, tool, new OpContext()), Is.EqualTo(2));
            Assert.That((tool.tipPosition, tool.tipRotation), Is.EqualTo((Vector3.zero, Vector3.zero)), "a revert gives it what the build gave it");
            Assert.That(ManifestsActions.Adjustments(_task), Is.Empty);
        }

        [Test]
        public void A_manifests_build_prepares_the_twins_of_the_fades_and_highlights_it_makes_as_planned_and_once()
        {
            Assert.That(_twins, Does.EndWith("/cabinet.twins.asset"), "named for the plan, beside it");
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, dry);
            Assert.That(File.Exists(_twins), Is.False, "a dry run writes nothing");
            var live = new OpContext();
            ManifestsActions.Build(_task, live);
            // The twins' part of the plan: what it writes into the table, and the effects it hands the table to.
            System.Func<OpContext, string[]> twinsOf = ctx => ctx.Changes
                .Where(c => c.target == _twins || c.action.StartsWith("give it the twins", System.StringComparison.Ordinal))
                .Select(c => $"{c.kind} {c.target}: {c.action}").ToArray();
            Assert.That(twinsOf(live), Is.Not.Empty);
            Assert.That(twinsOf(live), Is.EqualTo(twinsOf(dry)), "the plan is the run, the twins of the effects it only planned with it");
            var table = AssetDatabase.LoadAssetAtPath<RenderEffects.MaterialTwins>(_twins);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.twins, Is.Not.Empty);
            var made = ManifestsActions.Placed(_task.delivery).GetComponentsInChildren<RenderEffects.SubtreeEffect>(true);
            Assert.That(made, Is.Not.Empty, "the task glows or fades something");
            Assert.That(made.Where(e => e.twins == null).Select(e => e.name), Is.Empty, "every effect it made has its twins");
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes, Is.Empty, "a second build changes nothing");
        }

        [Test]
        public void A_manifests_build_gives_a_scene_with_no_rig_its_user_as_planned_and_once()
        {
            var plan = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, plan);  // the delivery is not placed yet: the plan is to place it
            ManifestsActions.Build(_task, new OpContext());
            Camera eyes = Camera.main;
            Assert.That(eyes, Is.Not.Null, "an empty scene: the user's eyes made");
            var traveler = eyes.GetComponent<Viewpoints.Traveler>();
            Assert.That(traveler, Is.Not.Null, "the steps' viewpoints move it");
            Assert.That(traveler.eyeHeight, Is.EqualTo(_settings.eyeHeight));
            Interaction.Hand hand = Object.FindObjectsByType<Interaction.Hand>(FindObjectsSortMode.None).Single();
            Assert.That(hand.transform.parent, Is.SameAs(eyes.transform), "a hand in its view");
            Assert.That(hand.transform.localPosition, Is.EqualTo(_settings.handInView));
            Assert.That(eyes.nearClipPlane, Is.EqualTo(Interaction.Interactions.HeldNearClip), "near enough to see what it holds");
            // It starts before the task's first viewpoint, facing the way that does.
            Transform front = ManifestsActions.Placed(_task.delivery).GetComponentsInChildren<Transform>(true).First(t => t.name == "VIEW_FRONT");
            Vector3 back = front.position - front.forward * _settings.startBack;
            Assert.That(new Vector2(eyes.transform.position.x, eyes.transform.position.z),
                        Is.EqualTo(new Vector2(back.x, back.z)).Using(UnityEngine.TestTools.Utils.Vector2EqualityComparer.Instance));
            Assert.That(Vector3.Dot(eyes.transform.forward, front.forward), Is.GreaterThan(0.99f));

            eyes.transform.position += Vector3.right;  // a person moves their camera
            Vector3 moved = eyes.transform.position;
            var again = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, again);
            Assert.That(again.Changes, Is.Empty, "the scene has its rig: nothing to do");
            ManifestsActions.Build(_task, new OpContext());
            Assert.That(eyes.transform.position, Is.EqualTo(moved), "and it stays where it was put");
        }

        [Test]
        public void The_rig_is_planned_as_it_is_made_and_a_scene_with_its_own_or_asking_for_none_gets_none()
        {
            GameObject placed = (GameObject)PrefabUtility.InstantiatePrefab(_task.delivery);

            // No camera in the scene: the plan is the run's, name for name.
            var dry = new OpContext(dryRun: true);
            Assert.That(TaskKit.MakeRig(Scene(placed), dry), Is.Null, "a dry run makes nothing");
            Assert.That(Camera.main, Is.Null);
            Assert.That(dry.Changes.Select(c => c.target).Take(3), Is.EqualTo(new[] { Viewpoints.ViewpointsActions.EyesName, "Main Camera/Traveler", "Main Camera/HAND" }));
            var live = new OpContext();
            Camera eyes = TaskKit.MakeRig(Scene(placed), live);
            Assert.That(eyes, Is.SameAs(Camera.main));
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(TaskKit.MakeRig(Scene(placed), new OpContext()), Is.Null, "the scene has its rig now");

            // A scene with a rig of its own: left as it is.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            placed = (GameObject)PrefabUtility.InstantiatePrefab(_task.delivery);
            new GameObject("XR Origin").AddComponent<Viewpoints.Traveler>();
            var own = new OpContext(dryRun: true);
            Assert.That(TaskKit.MakeRig(Scene(placed), own), Is.Null);
            Assert.That(own.Changes, Is.Empty);

            // And one whose settings ask for none.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            placed = (GameObject)PrefabUtility.InstantiatePrefab(_task.delivery);
            _settings.rig = TaskRig.None;
            var none = new OpContext(dryRun: true);
            Assert.That(TaskKit.MakeRig(Scene(placed), none), Is.Null);
            Assert.That(none.Changes, Is.Empty);
        }

        ManifestScene Scene(GameObject placed)
            => new ManifestScene(placed) { Manifest = _task };

        [Test]
        public void A_build_with_its_rig_and_debug_tools_plans_what_it_then_does()
        {
            // The rig's start was asked by the camera's name, which its near clip's change had planned already: a dry run
            // took it as planned and left it out. Added: 2026-11-24
            GameObject placed = (GameObject)PrefabUtility.InstantiatePrefab(_task.delivery);
            SheetPlan.Shape.Payload plan = ManifestsActions.Plan(_task, out string refusal);
            Assert.That(plan, Is.Not.Null, refusal);
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(plan, Scene(placed), dry);
            Assert.That(Camera.main, Is.Null, "a dry run makes nothing");
            var live = new OpContext();
            ManifestsActions.Build(plan, Scene(placed), live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(dry.Changes.Select(c => (c.kind, c.target, c.action))));
            Assert.That(Camera.main.transform.position, Is.Not.EqualTo(Vector3.zero), "the rig made, and stood before the first viewpoint");
        }

        // The first build's plan stood the delivery in a scene of its own, where no camera of the open scene was found (it
        // planned one more) and nothing blocked a page's view (four pages were planned elsewhere). Added: 2026-12-25
        [Test]
        public void A_first_build_in_a_scene_with_a_camera_plans_what_it_then_does()
        {
            new GameObject("Main Camera", typeof(Camera)).tag = "MainCamera";
            UnityEngine.SceneManagement.Scene open = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool dirty = open.isDirty;
            var dry = new OpContext(dryRun: true);
            ManifestsActions.Build(_task, dry);
            Assert.That(open.GetRootGameObjects().Select(g => g.name), Is.EqualTo(new[] { "Main Camera" }), "a dry run leaves nothing");
            Assert.That(open.isDirty, Is.EqualTo(dirty), "nor marks the scene changed");
            Assert.That(ManifestsActions.Placed(_task.delivery), Is.Null);
            var live = new OpContext();
            ManifestsActions.Build(_task, live);
            Assert.That(live.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.EqualTo(dry.Changes.Select(c => $"{c.kind} {c.target}: {c.action}")));
        }

        [Test]
        public void A_task_kept_as_an_asset_resets_though_the_new_scene_unloads_it()
        {
            const string asset = "Assets/TaskBuildTests task.asset";
            var saved = Object.Instantiate(_task);
            saved.hideFlags = HideFlags.None;  // an ordinary asset: a new scene unloads it, nothing in that scene holding it
            AssetDatabase.CreateAsset(saved, asset);
            try
            {
                ManifestAssessment built = ManifestsActions.Reset(AssetDatabase.LoadAssetAtPath<Manifest>(asset), discard: true, new OpContext());
                Assert.That(built, Is.Not.Null, "read again after the new scene");
                Assert.That(built.rows.All(r => r.state == ManifestAssessment.State.Ready), built.Summary());
            }
            finally
            {
                AssetDatabase.DeleteAsset(asset);
            }
        }

        // The maintainer (2026-11-30, revision 7): "no behind the scenes magic that can't be adjusted". A step's page, voice and
        // going on were built for it with no row behind them, so nothing on its line could be seen, set or turned off, and E01's
        // placard warning sat on the step with nothing to act on. They are rows its sheet's reader makes, each built by its row
        // and gone with it; a step left with no way on is said.
        [Test]
        public void A_steps_own_rows_build_its_page_and_going_on_and_go_with_them()
        {
            SheetPlan.Shape.PlanStep step = ManifestsActions.Plan(_task, out _).steps.Single(s => s.id == "A02");
            int placard = step.actions.FindIndex(a => a.behavior == "placard"), advance = step.actions.FindIndex(a => a.behavior == "advance");
            Assume.That(placard >= 0 && advance >= 0 && !step.actions.Exists(a => a.behavior == "button"),
                        "premise: the sample's A02 has its page and goes on by itself");

            ManifestAssessment built = ManifestsActions.Build(_task, new OpContext());
            M3trik.Unitytk.Steps.Step Own() => Object.FindObjectsByType<M3trik.Unitytk.Steps.Step>(FindObjectsSortMode.None).Single(s => s.id == "A02");
            // Its page shows while the step runs (the step switches it on); a part of a row turned off is wired to no step.
            bool Paged() => Own().activates.OfType<M3trik.Unitytk.Panels.PlacardPage>().Any(p => p != null && p.name == "A02");
            ManifestAssessment.Row page = built.Find("A02").rows.Single(r => r.behavior == "placard");
            Assert.That(page.parts.OfType<M3trik.Unitytk.Panels.PlacardPage>().Select(p => p.name), Is.EqualTo(new[] { "A02" }), "its placard row holds its page");
            Assert.That(Own().autoAdvance, "its advance row: it goes on by itself");

            Assert.That(ManifestsActions.SetAssigned(_task, "A02", "", "placard", false, row: placard), "its page turned off");
            Assert.That(ManifestsActions.SetAssigned(_task, "A02", "", "advance", false, row: advance), "its going on turned off");
            built = ManifestsActions.Build(_task, new OpContext());
            Assert.That(Paged(), Is.False, "no page shows where its row is off");
            Assert.That(Own().autoAdvance, Is.False, "it waits where its advance is off");
            Assert.That(built.Find("A02").notes, Has.Some.Contains("nothing moves it on"), "and, offering no choice either, says so on the step");

            ManifestsActions.Revert(_task, "A02", null);
            built = ManifestsActions.Build(_task, new OpContext());
            Assert.That(Paged() && Own().autoAdvance, "both back as the sheet says");
            Assert.That(built.Find("A02").notes, Has.None.Contains("nothing moves it on"));
        }

        // Revision 7 (2026-11-30), step 3: what the kit builds once (its placard, its rig, its debug tools) had no line in the
        // Manifest: seen with nothing selected, set in Setup alone. The user (2026-12-01): no Task line; everything built comes
        // from a row or a setting. The rig and the debug tools are task settings in Settings; the placard panel is the Placard
        // behavior's, its component listing what it built.
        [Test]
        public void What_the_task_builds_once_is_listed_in_Settings_or_its_behavior_its_switch_honored()
        {
            ManifestAssessment built = ManifestsActions.Build(_task, new OpContext());
            SheetPlan.Shape.Payload plan = ManifestsActions.Plan(_task, out _);
            ManifestLines.Line task = ManifestLines.SettingsLine(plan, built, _task);
            Assert.That(task.rows.Select(r => (r.description, r.part.status, r.part.part.Behavior)), Is.EqualTo(new[]
            {
                ("Placard Panel", ManifestStatus.Valid, "placard"), ("Rig", ManifestStatus.Valid, ""), ("Debug Tools", ManifestStatus.Valid, ""),
            }), "each built, held by the task: the panel the Placard behavior's, the others task settings");
            Assert.That(task.tokens.Exists(t => t.part != null), Is.False, "no chip is a part: chips are behaviors");
            Assert.That(ManifestsActions.Assess(_task).shared.parts.OfType<Camera>().Count(), Is.EqualTo(1), "a rig made before is the task's still");

            Assert.That(ManifestsActions.SetSetting(_task, typeof(TaskSettings), nameof(TaskSettings.debugTools), "false", new OpContext()));
            try
            {
                built = ManifestsActions.Build(_task, new OpContext());
                ManifestLines.Token debug = ManifestLines.SettingsLine(plan, built, _task).rows.Single(r => r.part.behavior == "debug_tools").part;
                Assert.That((debug.off, debug.Level), Is.EqualTo((true, "off")), "its switch, off: its chip says so");
                Assert.That(built.shared.parts.OfType<M3trik.Unitytk.Steps.SequenceDebugCommands>(), Is.Empty, "and the build leaves it out");
            }
            finally
            {
                _settings.debugTools = true;
            }
        }

        // Revision 7, step 5 (2026-11-30): a page spot no search could place wholly clear warned at every build, kept or moved, and
        // nothing cleared it. Its search's report is said on its placard row until a person moves it, accepts it where it stands
        // (kept as a move is, listed and reverted with the moves), or has it placed again.
        [Test]
        public void A_spots_search_report_is_said_on_its_row_until_it_is_accepted_or_moved()
        {
            ManifestsActions.Build(_task, new OpContext());
            PlacedSpot spot = Object.FindObjectsByType<PlacedSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                                    .FirstOrDefault(s => s.name.StartsWith("PLACARD_", System.StringComparison.Ordinal));
            Assume.That(spot != null, "premise: the sample places a page spot");
            string step = spot.name.Substring("PLACARD_".Length);
            spot.report = $"{step}: no spot beside the user is wholly clear for the placard: move {spot.name} in the scene, or accept it where it stands";
            ManifestAssessment.Row Page(ManifestAssessment assessed) => assessed.Find(step).rows.Single(r => r.behavior == "placard");

            Assert.That(Page(ManifestsActions.Assess(_task)).notes, Has.Some.Contains(spot.name), "said on its placard row");
            Assert.That(ManifestsActions.Accept(_task, new Component[] { spot }, new OpContext()), Is.EqualTo(1));
            ManifestAssessment accepted = ManifestsActions.Assess(_task);
            Assert.That(Page(accepted).notes, Has.None.Contains(spot.name), "accepted: settled");
            Assert.That(accepted.adjusted.Select(a => a.Text()), Has.Some.Contains("accepted"), "listed with the moves");
            Assert.That(_task.moved.Select(v => v.name), Has.Some.Contains(step), "kept in the manifest as a move is");

            ManifestsActions.Build(_task, new OpContext());
            Assert.That(Page(ManifestsActions.Assess(_task)).notes, Has.None.Contains(spot.name), "a build keeps the acceptance");
            ManifestsActions.RevertAdjustments(_task, spot, new OpContext());
            Assert.That(Page(ManifestsActions.Assess(_task)).notes, Has.Some.Contains(spot.name), "reverted: said again");

            spot.transform.position += Vector3.up * 0.1f;  // a person moves it
            Assert.That(Page(ManifestsActions.Assess(_task)).notes, Has.None.Contains(spot.name), "moved: settled");
        }

        // The user (2026-12-01): no Task line. The table is the sheet alone; Settings lists the rig and the debug tools as task
        // settings and each behavior's card; the placard panel is a card in the Placard behavior, with Select, in Settings and on
        // a step's placard component.
        [Test]
        public void The_placard_panel_is_the_Placard_behaviors_and_the_rig_a_task_setting()
        {
            ManifestsActions.Build(_task, new OpContext());
            ManifestWindow window = ManifestWindow.Open();
            try
            {
                window.IssuesOnly = false;
                window.Manifest = _task;
                Assert.That(window.Lines.All(l => l.IsStep && !l.IsTask), "the table is the sheet's steps alone");
                UnityEngine.UIElements.VisualElement detail = UnityEngine.UIElements.UQueryExtensions.Q(window.rootVisualElement, null, "manifest__detail");
                Assert.That(window.Choose(null) && window.SettingsOpen, "Settings opens");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(detail, "part-rig"), Is.Not.Null, "the rig: a task setting");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(detail, "part-debug_tools"), Is.Not.Null);
                UnityEngine.UIElements.VisualElement every = UnityEngine.UIElements.UQueryExtensions.Q(detail, "every-placard");
                Assert.That(every, Is.Not.Null, "the Placard behavior's card");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(every, "part-placard_panel"), Is.Not.Null, "the panel: in its behavior's card");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(UnityEngine.UIElements.UQueryExtensions.Q(every, "part-placard_panel"), "select"), Is.Not.Null, "with Select");

                ManifestLines.Line paged = window.Lines.First(l => l.tokens.Exists(t => t.behavior == "placard" && !t.off));
                Assert.That(window.Choose(paged.step) && !window.SettingsOpen, "a line chosen: Settings closes");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(detail, "part-placard_panel"), Is.Not.Null, "a step's placard component lists the panel");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(detail, "part-rig"), Is.Null, "and no task setting");
            }
            finally
            {
                window.Manifest = null;
                window.Close();
            }
        }

        // The review (2026-12-01): a placard's words written in the Manifest changed the step's field alone; the page is its
        // placard row's, which carries its own copy, so the edit built nothing.
        [Test]
        public void A_placard_written_in_the_manifest_is_its_pages_words()
        {
            SheetPlan.Shape.Payload plan = ManifestsActions.Plan(_task, out _);
            SheetPlan.Shape.PlanStep paged = plan.steps.First(s => s.actions != null && s.actions.Exists(a => a != null && a.behavior == "placard"));
            // The page's words are its Placard behavior's row field (its component's Placard), never a step cell (the user, 2026-12-01).
            Assert.That(ManifestsActions.SetRowField(_task, paged.id, "", "placard", TaskKit.Fields.Placard, "Read this first.", new OpContext()));
            try
            {
                ManifestsActions.Build(_task, new OpContext());
                ManifestAssessment assessed = ManifestsActions.Assess(_task);
                var pages = assessed.rows.Where(r => r.step == paged.id && r.behavior == "placard")
                                    .SelectMany(r => r.parts).OfType<M3trik.Unitytk.Panels.PlacardPage>().ToList();
                Assert.That(pages, Is.Not.Empty, "premise: the step's page");
                Assert.That(pages.Select(p => p.text), Is.All.EqualTo("Read this first."), "built: the page's words");
            }
            finally
            {
                ManifestsActions.SetRowField(_task, paged.id, "", "placard", TaskKit.Fields.Placard, null);
            }
        }

        // The review (2026-12-01): a page's words written on its placard row set the page, and its step's dwell read the
        // sheet's words still.
        [Test]
        public void A_steps_dwell_reads_its_placard_rows_words()
        {
            var settings = ScriptableObject.CreateInstance<TaskSettings>();
            try
            {
                settings.wordsPerSecond = 2f;
                settings.minimumDwell = 1f;
                string forty = string.Join(" ", Enumerable.Repeat("word", 40));
                var step = new SheetPlan.Shape.PlanStep
                {
                    id = "S01", fields = new Dictionary<string, object> { [TaskKit.Fields.Placard] = "Two words" },
                    actions = new List<SheetPlan.Shape.PlanAction>
                    {
                        new SheetPlan.Shape.PlanAction { behavior = "placard", fields = new Dictionary<string, object> { [TaskKit.Fields.Placard] = forty } },
                    },
                };
                Assert.That(TaskKit.DwellOf(step, settings), Is.EqualTo(20f), "its row's forty words at two a second");
                step.actions.Clear();
                Assert.That(TaskKit.DwellOf(step, settings), Is.EqualTo(1f), "no row: the step's two words, at least the minimum");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }

        // Hindsight (2026-12-01): retiring "Settings > For Its Row" (revision 7, step 4) left a take's speed, its row's as a whole,
        // with no editor on its object's line. An object's card shows its row's every value, each kept where it belongs.
        [Test]
        public void A_takes_speed_is_set_on_its_objects_card_and_kept_under_its_row()
        {
            ManifestWindow window = ManifestWindow.Open();
            try
            {
                window.IssuesOnly = false;
                window.Manifest = _task;
                ManifestLines.Line line = window.Lines.SelectMany(l => l.rows).FirstOrDefault(r => r.tokens.Exists(t => t.behavior == "use" && !t.added));
                Assume.That(line != null, "premise: the sample has a Use row on an object");
                ManifestLines.Token use = line.tokens.First(t => t.behavior == "use");
                Assert.That(window.Choose(line.step, line.row));
                UnityEngine.UIElements.VisualElement detail = UnityEngine.UIElements.UQueryExtensions.Q(window.rootVisualElement, null, "manifest__detail");
                UnityEngine.UIElements.VisualElement card = UnityEngine.UIElements.UQueryExtensions.Q(detail, "component-use");
                Assert.That(card, Is.Not.Null, "its component");
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(card, "value-" + nameof(TaskSettings.speed)), Is.Not.Null,
                            "its row's speed is on its object's card");

                window.SetValue(line, use, nameof(TaskSettings.speed), "2");
                Assert.That(_task.TuneOf(line.step, "", "use", use.source)?.Get(nameof(TaskSettings.speed)), Is.EqualTo("2"), "kept under its row");
                Assert.That(_task.TuneOf(line.step, line.target, "use", use.source)?.Get(nameof(TaskSettings.speed)), Is.Null, "never under the object");
            }
            finally
            {
                window.Manifest = null;
                window.Close();
            }
        }

        [Test]
        public void A_built_task_says_what_each_row_step_and_the_task_holds()
        {
            ManifestsActions.Build(_task, new OpContext());
            ManifestAssessment assessed = ManifestsActions.Assess(_task);

            Assert.That(assessed.Plan().Any, Is.False, assessed.Plan().Text());
            Assert.That(assessed.rows.Select(r => r.Status).Distinct(), Is.SubsetOf(new[] { ManifestStatus.Valid, ManifestStatus.Warned }));
            foreach (ManifestAssessment.Row row in assessed.rows.Where(r => r.behavior == "highlight"))
                Assert.That(row.parts.OfType<M3trik.Unitytk.RenderEffects.Highlight>(), Is.Not.Empty, $"{row.step}: a highlight row holds its highlight");
            foreach (ManifestAssessment.Row row in assessed.rows.Where(r => r.behavior == "point"))
                Assert.That(row.parts.OfType<M3trik.Unitytk.Indicators.Indicator>(), Is.Not.Empty, $"{row.step}: a point row holds its arrow");
            Assert.That(assessed.rows.Any(r => r.behavior == "highlight") && assessed.rows.Any(r => r.behavior == "point"), "the sample has both");
            foreach (ManifestAssessment.Step step in assessed.steps)
            {
                Assert.That(step.parts.OfType<M3trik.Unitytk.Steps.Step>().Select(s => s.id), Is.EqualTo(new[] { step.id }), "a step holds its own step");
                // Revision 7 (2026-11-30): a step's page is its placard row's, a chip a person sees, sets and turns off.
                Assert.That(step.parts.OfType<M3trik.Unitytk.Panels.PlacardPage>(), Is.Empty, $"{step.id}: its page is its placard row's, not the step's");
            }
            var placards = assessed.rows.Where(r => r.behavior == "placard").ToList();
            Assert.That(placards, Is.Not.Empty, "the sample's steps make placard rows");
            foreach (ManifestAssessment.Row row in placards)
                Assert.That(row.parts.OfType<M3trik.Unitytk.Panels.PlacardPage>(), Is.Not.Empty, $"{row.step}: a placard row holds its step's page");
            Assert.That(assessed.shared.parts.OfType<M3trik.Unitytk.Steps.Sequence>().Count(), Is.EqualTo(1), "the task holds its sequence");
            Assert.That(assessed.shared.parts.OfType<M3trik.Unitytk.Panels.Placard>().Count(), Is.EqualTo(1), "its placard");
            Assert.That(assessed.shared.parts.OfType<M3trik.Unitytk.Steps.SequenceDebugCommands>().Count(), Is.EqualTo(1), "and its debug tools");

            PlacedSpot arrow = Arrow();
            arrow.transform.position += Vector3.up * 0.2f;  // a person moves it
            ManifestAssessment moved = ManifestsActions.Assess(_task);
            Assert.That(moved.rows.Select(r => r.Status), Has.None.EqualTo(ManifestStatus.Update), "an adjustment is kept, never to rebuild");
            Assert.That(moved.shared.changes.Select(c => c.action), Is.EqualTo(new[] { "keep 1 moved helper" }),
                        "the build would keep it in the manifest: " + string.Join("; ", moved.shared.changes.Select(c => $"{c.kind} {c.target}: {c.action}")));
            Assert.That(_task.moved, Is.Empty, "an assessment keeps nothing");
        }

        [Test]
        public void An_arrow_at_a_tool_goes_once_the_tool_is_taken()
        {
            ManifestsActions.Build(_task, new OpContext());
            var taken = Object.FindObjectsByType<M3trik.Unitytk.Interaction.Holdable>(FindObjectsSortMode.None)
                              .Where(h => h.GetComponentsInChildren<M3trik.Unitytk.Indicators.Indicator>(true).Length > 0).ToList();
            Assert.That(taken, Is.Not.Empty, "the sample points an arrow at a tool");
            foreach (var held in taken)
            {
                var arrow = held.GetComponentsInChildren<M3trik.Unitytk.Indicators.Indicator>(true).First();
                bool wired = Enumerable.Range(0, held.onTaken.GetPersistentEventCount())
                                       .Any(i => held.onTaken.GetPersistentTarget(i) == arrow && held.onTaken.GetPersistentMethodName(i) == "set_enabled");
                Assert.That(wired, $"{held.name}: taking it switches its arrow off");
            }
        }

        [Test]
        public void Two_plans_built_into_one_scene_each_keep_only_their_own_adjustments()
        {
            // Two tasks with the same step IDs in one scene: a spot's key names its step, not its plan, so each task's
            // manifest must keep only the spots its own build made. Added: 2026-11-24
            var made = new System.Collections.Generic.List<Object>();
            (Manifest manifest, ManifestScene scene) Task(string name, float x)
            {
                var root = new GameObject($"cabinet_{name}");
                root.transform.position = new Vector3(x, 0f, 0f);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "FLOOR";
                floor.transform.SetParent(root.transform, false);
                floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
                floor.transform.localScale = new Vector3(8f, 0.1f, 8f);
                var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
                door.name = "DOOR_GRP";
                door.transform.SetParent(root.transform, false);
                door.transform.localPosition = new Vector3(0f, 1f, 0f);
                door.transform.localScale = Vector3.one * 0.4f;
                var settings = ScriptableObject.CreateInstance<TaskSettings>();
                settings.rig = TaskRig.None;
                var manifest = ScriptableObject.CreateInstance<Manifest>();
                manifest.settings.Add(settings);
                made.AddRange(new Object[] { root, settings, manifest });
                var plan = SheetPlan.Read("{\"version\": 6, \"source\": {\"sheet\": \"" + name + ".csv\"}, \"steps\": [{\"id\": \"A01\", \"actions\": [" +
                                          "{\"behavior\": \"teleport\", \"text\": \"User is teleported facing the door\", \"fields\": {\"facing\": \"DOOR_GRP\"}}]}]}",
                                          name, out string refusal);
                Assert.That(refusal, Is.Null);
                var scene = new ManifestScene(root) { Manifest = manifest };
                ManifestsActions.Build(plan, scene, new OpContext());
                return (manifest, scene);
            }
            PlacedSpot Spot(ManifestScene scene)
                => SceneRoots.Find(TaskKit.ViewpointsName(scene)).transform.Find(TaskKit.ViewpointName("A01")).GetComponent<PlacedSpot>();
            var a = Task("a", 0f);
            var b = Task("b", 20f);
            try
            {
                PlacedSpot spotA = Spot(a.scene), spotB = Spot(b.scene);
                Assert.That((spotA.key, spotB.key), Is.EqualTo(("teleport/A01", "teleport/A01")), "one key in both tasks");
                spotA.transform.position += Vector3.right * 0.5f;  // a person moves each
                spotB.transform.position += Vector3.forward * 1f;
                new TaskBuild().Keep(a.manifest, a.scene, new OpContext());
                Placements.Tuning kept = TaskScene.Kept(a.manifest, out _);
                Assert.That(b.manifest.moved, Is.Empty, "b's manifest untouched");
                Assert.That(kept.spots.Select(s => s.key), Is.EqualTo(new[] { "teleport/A01" }));
                Assert.That(Vector3.Distance(kept.spots[0].position, spotA.Relative.position), Is.LessThan(1e-4f), "task a's own spot, not b's");
            }
            finally
            {
                foreach (var scene in new[] { a.scene, b.scene })
                {
                    GameObject views = SceneRoots.Find(TaskKit.ViewpointsName(scene)), sequence = SceneRoots.Find(TaskKit.SequenceName(scene));
                    if (views != null) Object.DestroyImmediate(views);
                    if (sequence != null) Object.DestroyImmediate(sequence);
                }
                foreach (Object each in made) Object.DestroyImmediate(each);
            }
        }
    }
}
