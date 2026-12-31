using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Manifests;
using NUnit.Framework;

namespace M3trik.Unitytk.Kits.Tasks.Tests
{
    /// <summary>
    /// <see cref="Blocks"/> and the blocks it serves (revision 5, 2026-11-29: "one builder per block reading the sheet as
    /// written"): a row as the reader hands it on (its word, its cells, its Settings by the sheet's names, its chip:
    /// unitytk/sheets/_cell_reading.py) is built as the rows of its block's parts, each in its step and where it stands
    /// there, read as pythontk's word files say (their children, their defaults). The plan alone, no scene:
    /// <see cref="ManifestsActions.Effective(SheetPlan.Shape.Payload, Manifest)"/>.
    /// </summary>
    public class BlocksTests
    {
        // A row as written: its word, its chip (pythontk's; the word where none is given: a row in cells carries one), then its
        // JSON members (single quotes for double).
        static string Row(string word, string members = "", string chip = null)
            => $"{{\"behavior\": \"{word}\", \"chip\": \"{chip ?? word}\", \"text\": \"{word}\"{(members.Length > 0 ? ", " + members.Replace('\'', '"') : "")}}}";

        // A plan of steps, each its ID and its rows.
        static SheetPlan.Shape.Payload Plan(params (string id, string[] rows)[] steps)
        {
            string json = "{\"version\": 6, \"steps\": [" +
                          string.Join(", ", steps.Select(s => $"{{\"id\": \"{s.id}\", \"actions\": [{string.Join(", ", s.rows)}]}}")) + "]}";
            SheetPlan.Shape.Payload plan = SheetPlan.Read(json, "blocks", out string refusal);
            Assert.That(refusal, Is.Null, json);
            return plan;
        }

        // Each row built, as "step block/part [targets] kit settings, then each named field", in the order its step runs them.
        static string[] Built(SheetPlan.Shape.Payload plan, params string[] fields) => Listed(ManifestsActions.Effective(plan, null), fields);

        // Each row of a plan as built already (Effective with a manifest), said as Built says it.
        static string[] Listed(SheetPlan.Shape.Payload built, params string[] fields)
            => built.steps.SelectMany(s => s.actions.Select(a => Said(s.id, a, fields))).ToArray();

        static string Said(string step, SheetPlan.Shape.PlanAction row, string[] fields)
        {
            var said = new List<string> { $"{step} {row.behavior}/{row.part}" };
            if (row.targets != null && row.targets.Count > 0) said.Add("[" + string.Join(",", row.targets) + "]");
            if (row.settings != null)  // a member a plan's JSON leaves out reads as null
                said.AddRange(row.settings.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));
            foreach (string name in fields)
            {
                string value = row.Field(name) ?? string.Join(",", row.FieldList(name) ?? new List<string>());
                if (value.Length > 0) said.Add($"{name}:{value}");
            }
            return string.Join(" ", said);
        }

        static List<SheetPlan.Shape.PlanAction> Rows(SheetPlan.Shape.Payload plan, string step)
            => ManifestsActions.Effective(plan, null).steps.Single(s => s.id == step).actions;

        [Test]
        public void A_button_is_the_choice_its_To_says_and_a_step_with_a_wrong_one_is_a_question()
        {
            var plan = Plan(("A01", new[]
            {
                Row("button", "'fields': {'label': 'Go', 'to': 'next'}"),
                Row("button", "'fields': {'label': 'Leave', 'to': 'exit'}, 'settings': {'when': 'start'}"),
                Row("button", "'to': 'A01', 'restart': true, 'fields': {'label': 'Again', 'to': 'restart'}"),
                Row("button", "'fields': {'label': 'Wait', 'to': 'next'}, 'settings': {'when': 'start'}"),
            }), ("Q01", new[]
            {
                Row("button", "'fields': {'label': 'Wrench', 'to': 'next'}, 'settings': {'when': 'start'}"),
                Row("button", "'fields': {'label': 'Key', 'to': 'retry'}, 'settings': {'reply': 'Not that one.'}"),
            }));
            Assert.That(Built(plan, "label", "value", "to"), Is.EqualTo(new[]
            {
                "A01 button/pause label:Go to:next", "A01 button/exit label:Leave to:exit", "A01 button/goto label:Again to:A01",
                "A01 button/pause pauseWhen=Start label:Wait to:next",
                "Q01 button/option label:Wrench value:correct to:next", "Q01 button/option reply=Not that one. label:Key to:retry",
            }));
            var rows = Rows(plan, "A01");
            Assert.That(rows[2].restart, Is.True, "restart: the first step again");
            Assert.That(rows[1].warnings, Is.EqualTo(new[]
            {
                "Settings when=start: a button row with To exit takes no when, so it does nothing here: remove it, or leave it as a note in Notes",
            }), "offered as its step starts is a Next's alone: said, never dropped");
            Assert.That(rows.Where(r => r != rows[1]).SelectMany(r => r.warnings), Is.Empty);
            Assert.That(Rows(plan, "Q01")[0].warnings, Is.EqualTo(new[]
            {
                "Settings when=start: a button row with To next in a step that asks a question takes no when, so it does nothing here: " +
                "remove it, or leave it as a note in Notes",
            }), "a question's right answer is offered with the wrong ones: said too");
            Assert.That(plan.steps[0].actions.Select(a => (a.behavior, a.part ?? "")).Distinct(), Is.EqualTo(new[] { ("button", "") }),
                        "the plan itself as written: a block's rows are made, never written back");
        }

        [Test]
        public void An_answer_brings_its_pad_once_and_any_other_value_is_its_own_kind()
        {
            var plan = Plan(("C10", new[]
            {
                Row("answer", "'to': 'C11', 'fields': {'label': '11', 'to': 'C11'}, 'notes': 'Ask the lead for the code.'"),
                Row("answer", "'to': 'C10', 'restart': true, 'fields': {'label': '*', 'to': 'C10'}"),
            }), ("C11", new string[0]));
            Assert.That(Built(plan, "value"), Is.EqualTo(new[] { "C10 answer/number_pad", "C10 answer/ value:11", "C10 answer/ answerKind=Otherwise" }));
            var rows = Rows(plan, "C10");
            Assert.That(rows.Select(r => r.notes ?? ""), Is.EqualTo(new[] { "", "Ask the lead for the code.", "" }),
                        "a row's Notes on its own action, never on the pad it brings");
        }

        [Test]
        public void A_use_is_set_by_its_trigger_as_the_formats_children_say_and_a_hold_its_trigger_takes_not_is_said()
        {
            // The user (2026-11-29) approved revision 5: a child is its block with settings ("held for a time": trigger=hold and
            // hold=, pythontk's use.json); a hold on a click or a part brought near was read by the old table as it pleased.
            var plan = Plan(("A01", new[]
            {
                Row("use", "'targets': ['CABINET|BUTTON_GRP'], 'clip': 'A01_1', 'settings': {'trigger': 'hold'}"),
                Row("use", "'targets': ['CABINET|BUTTON_GRP'], 'clip': 'A01_1', 'settings': {'trigger': 'hold', 'hold': '2'}"),
                Row("use", "'targets': ['CABINET|BUTTON_GRP'], 'clip': 'A01_1', 'settings': {'trigger': 'hold', 'release': 'rewind'}"),
                Row("use", "'targets': ['CABINET|DOOR_GRP'], 'clip': 'A01_2', 'fields': {'with': 'TABLE|KEY_GRP'}, 'settings': {'trigger': 'near', 'hold': '2'}"),
                Row("use", "'targets': ['CABINET|LID_GRP'], 'clip': 'A01_3', 'settings': {'hold': '2'}"),
            }));
            Assert.That(Built(plan, "tool"), Is.EqualTo(new[]
            {
                "A01 use/ [CABINET|BUTTON_GRP] useTrigger=HoldToPlay",
                "A01 use/ [CABINET|BUTTON_GRP] hold=2 useTrigger=TimedPress",
                "A01 use/ [CABINET|BUTTON_GRP] releaseRewinds=true useTrigger=HoldToPlay",
                "A01 use/place [CABINET|DOOR_GRP] tool:TABLE|KEY_GRP",
                "A01 use/ [CABINET|LID_GRP]",
            }));
            var rows = Rows(plan, "A01");
            Assert.That(rows[3].warnings, Is.EqualTo(new[]
            {
                "Settings hold=2: a use row with trigger=near takes no hold, so it does nothing here: remove it, or leave it as a note in Notes",
            }));
            Assert.That(rows[4].warnings, Is.EqualTo(new[]
            {
                "Settings hold=2: a use row with trigger=select takes no hold, so it does nothing here: write trigger=hold for a press held, or remove it",
            }), "a click with seconds: which press was meant is never guessed");
        }

        // The maintainer (2026-11-30): one object used twice in a step, in turn: a use row's after names the take of its step it
        // waits for, which its trigger then waits on (ClipTrigger.after).
        [Test]
        public void A_use_after_a_take_of_its_step_waits_for_it()
        {
            var plan = Plan(("B02", new[]
            {
                Row("use", "'targets': ['PUMP|HANDLE'], 'clip': 'B02_1'"),
                Row("use", "'targets': ['PUMP|HANDLE'], 'clip': 'B02_2', 'settings': {'after': 'B02_1'}"),
            }));
            Assert.That(Built(plan, "after"), Is.EqualTo(new[]
            {
                "B02 use/ [PUMP|HANDLE]",
                "B02 use/ [PUMP|HANDLE] after:B02_1",
            }), "the take it waits for rides in its field, as a play row's does, never a setting of the kit's");
        }

        [Test]
        public void A_travel_stands_where_its_where_says_its_ring_lasts_its_span_and_it_faces_one_target()
        {
            var plan = Plan(("A01", new[]
            {
                Row("select", "'targets': ['CABINET|BUTTON_GRP']"),
                Row("travel", "'targets': ['CABINET'], 'fields': {'where': 'VIEW_FRONT'}, 'settings': {'where': 'VIEW_FRONT', 'ring': 'step'}"),
                Row("travel", "'targets': ['CABINET'], 'settings': {'when': 'end'}"),
                Row("travel", "'targets': ['CABINET', 'CABINET|DOOR_GRP']"),
            }));
            // As its step starts: the ring, then the user brought there; after Next, the one written when=end. Never by its row's place.
            Assert.That(Built(plan, "faces", "facing"), Is.EqualTo(new[]
            {
                "A01 travel/marker [VIEW_FRONT]", "A01 travel/teleport [VIEW_FRONT] faces:CABINET", "A01 travel/teleport facing:CABINET",
                "A01 select/ [CABINET|BUTTON_GRP]",
                "A01 travel/marker [VIEW_FRONT] markerShow=Hide", "A01 travel/teleport teleportWhen=End facing:CABINET",
            }));
            Assert.That(Rows(plan, "A01")[2].issues, Is.EqualTo(new[] { "a travel faces one Target, not 2: keep one, and write each other on a row of its own" }),
                        "the second never dropped with nothing said");
            Assert.That(plan.steps[0].actions[3].issues ?? new List<string>(), Is.Empty,
                        "the issue is the row the block made's: the plan's own row is as written");
        }

        [Test]
        public void A_picture_lasts_its_step_a_list_until_its_last_check_and_either_its_until()
        {
            // Revision 4.2 (2026-11-27): a span left empty is its word's default (pythontk's word files: a picture's its step, a
            // list's done); a span's end is a row its block makes in the step it ends in, never a second row in the sheet.
            var plan = Plan(
                ("A01", new[] { Row("list", "'fields': {'label': 'Lights\\nPower'}"), Row("picture", "'targets': ['CABINET|DOOR_GRP']") }),
                ("A02", new[] { Row("check", "'fields': {'label': 'Lights'}") }),
                ("A03", new[] { Row("picture", "'targets': ['CABINET|LID_GRP'], 'settings': {'until': 'A05'}") }),
                ("A04", new[] { Row("select", "'targets': ['CABINET|BUTTON_GRP']") }),
                ("A05", new[] { Row("select", "'targets': ['CABINET|BUTTON_GRP']") }));
            Assert.That(Built(plan), Is.EqualTo(new[]
            {
                "A01 list/checklist", "A01 picture/display [CABINET|DOOR_GRP] captionFrom=Label", "A01 picture/display pipShow=Hide",
                "A02 check/",
                "A03 list/checklist checklistShow=Hide", "A03 picture/display [CABINET|LID_GRP] captionFrom=Label",
                "A04 select/ [CABINET|BUTTON_GRP]",
                "A05 picture/display pipShow=Hide", "A05 select/ [CABINET|BUTTON_GRP]",
            }));
            Assert.That(Checklists.Items(Rows(plan, "A01")[0].Field(TaskKit.Fields.Label)), Is.EqualTo(new[] { "Lights", "Power" }),
                        "a list's Label an item a line, as the format writes it");
            Assert.That(Checklists.Items("'Lights', 'Power'"), Is.EqualTo(new[] { "Lights", "Power" }), "an old sentence's, on one line, by its commas");
        }

        [Test]
        public void A_play_follows_the_take_its_after_names_wherever_its_row_is_written()
        {
            var plan = Plan(("B01", new[]
            {
                Row("play", "'clip': 'B01_2', 'fields': {'members': ['CABINET|LID_GRP']}, 'settings': {'after': 'B01_1'}"),
                Row("use", "'targets': ['CABINET|BOLT_GRP'], 'clip': 'B01_1'"),
            }));
            Assert.That(Built(plan, "after"), Is.EqualTo(new[] { "B01 play/ after:B01_1", "B01 use/ [CABINET|BOLT_GRP]" }),
                        "as written: its after says which take, its place nothing; what it moves is its take's, never a target");
            var none = Plan(("B01", new[] { Row("use", "'targets': ['CABINET|BOLT_GRP'], 'clip': 'B01_1'"), Row("play", "'clip': 'B01_2'") }));
            Assert.That(new PlayBehavior().Check(Rows(none, "B01")[1], null), Is.Empty,
                        "one naming no take to follow plays by itself as its step starts: nothing to say, and never chained to the row above by its place");
        }

        [Test]
        public void A_look_hands_on_its_settings_by_the_kits_names()
        {
            var plan = Plan(("A01", new[]
            {
                Row("highlight", "'targets': ['CABINET|LATCH_GRP'], 'settings': {'size': '0.05', 'style': 'steady'}"),
                Row("ghost", "'targets': ['CABINET|DOOR_GRP'], 'settings': {'until': 'A02', 'edge': '0.2'}"),
                Row("set", "'targets': ['CABINET|BUTTON_GRP'], 'settings': {'state': 'amber'}"),
                Row("point", "'targets': ['TABLE|KEY_GRP'], 'fields': {'where': 'ARROWS|KEY_ARROW'}"),
                Row("grab", "'targets': ['TABLE|KEY_GRP']"),
                Row("hide", "'targets': ['CABINET|BOLT_GRP'], 'settings': {'fade': '2.5'}"),
            }), ("A02", new string[0]));
            Assert.That(Built(plan, "until", "state", "arrows"), Is.EqualTo(new[]
            {
                "A01 highlight/ [CABINET|LATCH_GRP] ringSize=0.05 style=steady", "A01 ghost/ [CABINET|DOOR_GRP] ghostEdge=0.2 until:A02",
                "A01 set/ [CABINET|BUTTON_GRP] state:amber", "A01 point/arrow [TABLE|KEY_GRP] arrows:ARROWS|KEY_ARROW",
                "A01 grab/take [TABLE|KEY_GRP]", "A01 hide/fade_out [CABINET|BOLT_GRP] fade=2.5",
            }), "a ghost's span ends by its own builder (no closing row); the sheet's names the kit's where they differ");
        }

        [Test]
        public void The_window_says_a_sheets_row_by_its_chip_and_a_row_its_block_made_by_its_part()
        {
            // Found 2026-11-29 on the course in the Manifest window: IN_02's "button 'Next' -> next" read "Button pause" and
            // D08's two buttons "Button goto": an assessed row its block builds through a part said the part, never its chip.
            var root = new UnityEngine.GameObject("cabinet_2026");
            try
            {
                var cabinet = new UnityEngine.GameObject("CABINET").transform;
                cabinet.SetParent(root.transform);
                new UnityEngine.GameObject("DOOR_GRP").transform.SetParent(cabinet);
                new UnityEngine.GameObject("LID").transform.SetParent(cabinet);
                var scene = new ManifestScene(root, new UnityEngine.AnimationClip[0]);
                var plan = Plan(("A01", new[]
                {
                    Row("button", "'fields': {'label': 'Next', 'to': 'next'}", "Button 'Next' → next"),
                    Row("travel", "'targets': ['CABINET'], 'settings': {'ring': 'step'}", "Travel ring"),
                    Row("answer", "'to': 'A02', 'fields': {'label': '11', 'to': 'A02'}", "Answer '11' → A02"),
                    Row("picture", "'targets': ['CABINET|LID'], 'settings': {'until': 'A02'}"),
                }), ("A02", new[] { Row("select", "'targets': ['CABINET|DOOR_GRP']") }));
                var lines = M3trik.Unitytk.Tools.Manifests.ManifestLines.Of(plan, ManifestsActions.Assess(plan, scene));
                string[] Said(string step) => M3trik.Unitytk.Tools.Manifests.ManifestWindow.Chips(lines.Single(l => l.IsStep && l.step == step))
                                                                                         .Select(c => c.label).ToArray();
                Assert.That(Said("A01"), Is.EqualTo(new[]
                {
                    "Button 'Next' → next", "Travel marker", "Travel ring", "Travel hide", "Answer number pad", "Answer '11' → A02",
                }), "each sheet row its chip; what its block made beside it, its part as set");
                Assert.That(Said("A02"), Is.EqualTo(new[] { "Picture hide" }), "a span's end in the step it ends in");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // A manifest held by the test alone, upgraded as a manifest is first read.
        static Manifest Saved(Action<Manifest> fill)
        {
            var manifest = UnityEngine.ScriptableObject.CreateInstance<Manifest>();
            fill(manifest);
            ManifestsActions.Upgrade(manifest);
            return manifest;
        }

        [Test]
        public void A_sentence_sheets_rows_meet_what_a_manifest_saved_under_any_of_their_names()
        {
            // The fold's review (2026-11-29, S1): Upgrade saved block names (grab, point) while a sentence sheet's rows keep the
            // kit's part names (take, arrow), so a switch, an edit and an own value saved before were found by nothing.
            var plan = Plan(("A01", new[]
            {
                "{\"behavior\": \"take\", \"text\": \"Take the key\", \"targets\": [\"TABLE|KEY_GRP\"]}",
                "{\"behavior\": \"arrow\", \"text\": \"Arrow at the key\", \"targets\": [\"TABLE|KEY_GRP\"]}",
                "{\"behavior\": \"highlight\", \"text\": \"Highlight the key\", \"targets\": [\"TABLE|KEY_GRP\"]}",
            }));
            Manifest manifest = Saved(m =>
            {
                m.off.Add("take");
                m.edits.Add(new Manifest.Edit { step = "A01", target = "TABLE|KEY_GRP", behavior = "arrow", add = false, row = -1 });
                m.tunes.Add(new Manifest.Tune { step = "A01", target = "TABLE|KEY_GRP", behavior = "highlight", row = 2,
                                                values = new List<Manifest.Value> { new Manifest.Value { name = "color", value = "#FF0000" } } });
            });
            try
            {
                Assert.That((manifest.off.Single(), manifest.edits.Single().behavior), Is.EqualTo(("grab", "point")), "saved under the blocks");
                Assert.That(Listed(ManifestsActions.Effective(plan, manifest)), Is.EqualTo(new[] { "A01 highlight/ [TABLE|KEY_GRP]" }),
                            "the take still off, the arrow still taken away");
                Assert.That(manifest.TuneOf("A01", "TABLE|KEY_GRP", "take"), Is.Null);
                Assert.That(manifest.IsOff("take") && manifest.IsOff("grab") && !manifest.IsOff("highlight"));
                Assert.That(manifest.EditOf("A01", "TABLE|KEY_GRP", "arrow"), Is.SameAs(manifest.edits.Single()), "found by the row's own name");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_value_kept_for_the_fade_family_is_shows_and_hides_own()
        {
            // The fold's review (S1): fade_in and fade_out were the family fade; a value a person kept for it was read by nothing
            // once show and hide were blocks of their own.
            Manifest manifest = Saved(m => m.tunes.Add(new Manifest.Tune
            {
                step = "", target = "", behavior = "fade", row = -1,
                values = new List<Manifest.Value> { new Manifest.Value { name = "fade", value = "0.2" } },
            }));
            try
            {
                Assert.That(manifest.tunes.Select(t => (t.behavior, t.Get("fade"))).OrderBy(t => t.behavior),
                            Is.EqualTo(new[] { ("hide", "0.2"), ("show", "0.2") }), "each block's own, the family's gone");
                Assert.That(ManifestBehaviors.FamilyOf("fade_out"), Is.EqualTo("hide"), "a sentence sheet's fade_out reads hide's");
                Assert.That(ManifestsActions.IsLinked(manifest, "hide", "fade"), Is.False);
                Assert.That(M3trik.Unitytk.Tools.Manifests.ManifestLines.BehaviorLabel("fade_in"), Is.EqualTo("Fade in"), "a sentence row's label as it was");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_part_switched_off_widening_to_its_block_is_said()
        {
            // The fold's review (S2): "Teleport ring" off became every travel off, with nothing said; its re-review: so did a part
            // its block builds beside its own (place: every use).
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning,
                new System.Text.RegularExpressions.Regex("'marker' was switched off, and it is one way travel is built now"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning,
                new System.Text.RegularExpressions.Regex("'place' was switched off, and it is one way use is built now"));
            Manifest manifest = Saved(m =>
            {
                m.off.Add("marker");
                m.off.Add("place");
                m.off.Add("fade_in");  // show's own builder: one behavior, said by nothing
            });
            UnityEngine.Object.DestroyImmediate(manifest);
        }

        [Test]
        public void Two_parts_of_one_block_stay_two_while_the_block_meets_each()
        {
            // The fold's re-review (S2): matching by block made a sentence step's goto switch its pause off too.
            Assert.That(ManifestBehaviors.Same("pause", "goto"), Is.False);
            Assert.That(ManifestBehaviors.Same("button", "goto") && ManifestBehaviors.Same("take", "grab") && ManifestBehaviors.Same("indicate", "point"));
            var plan = Plan(("A01", new[]
            {
                "{\"behavior\": \"pause\", \"text\": \"Wait\", \"fields\": {\"label\": \"Wait\"}}",
                "{\"behavior\": \"goto\", \"text\": \"Again\", \"to\": \"A01\", \"fields\": {\"label\": \"Again\"}}",
            }));
            Manifest manifest = Saved(m => m.edits.Add(new Manifest.Edit { step = "A01", target = "", behavior = "goto", add = false, row = -1 }));
            try
            {
                Assert.That(Listed(ManifestsActions.Effective(plan, manifest)), Is.EqualTo(new[] { "A01 pause/" }), "the goto taken away, the pause kept");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_play_added_in_the_window_names_the_take_it_follows_as_its_own_field()
        {
            // The fold's re-review (S3): an added play row read as written, and nothing could give it an after.
            Assert.That(ManifestsActions.IsRowField("play", "after"), Is.True);
            var plan = Plan(("B01", new[] { Row("use", "'targets': ['CABINET|BOLT_GRP'], 'clip': 'B01_1'") }));
            Manifest manifest = Saved(m =>
            {
                m.edits.Add(new Manifest.Edit { step = "B01", target = "", behavior = "play", add = true, row = -1 });
                m.tunes.Add(new Manifest.Tune { step = "B01", target = "", behavior = "play", row = -1,
                                                fields = new List<Manifest.Value> { new Manifest.Value { name = "clip", value = "B01_2" },
                                                                                    new Manifest.Value { name = "after", value = "B01_1" } } });
            });
            try
            {
                SheetPlan.Shape.PlanAction play = ManifestsActions.Effective(plan, manifest).steps[0].actions.Single(a => a.behavior == "play");
                Assert.That(play.Field("after"), Is.EqualTo("B01_1"));
                Assert.That(new PlayBehavior().Check(play, null), Is.Empty, "it follows the take it names");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_persons_own_row_value_stands_over_what_its_block_derives_and_a_restart_added_here_goes_to_the_first_step()
        {
            // The fold's review (S2): a set's state, a use's tool and an answer's value given in the window were overwritten
            // by the block's reading of the sheet; a restart button added in the window went to a step named "restart".
            var plan = Plan(("A01", new[]
            {
                Row("set", "'targets': ['CABINET|BUTTON_GRP'], 'settings': {'state': 'amber'}"),
                Row("use", "'targets': ['CABINET|DOOR_GRP'], 'clip': 'A01', 'fields': {'with': 'TABLE|KEY_GRP'}"),
            }), ("A02", new string[0]));
            Manifest manifest = Saved(m =>
            {
                m.tunes.Add(new Manifest.Tune { step = "A01", target = "CABINET|BUTTON_GRP", behavior = "set", row = 0,
                                                fields = new List<Manifest.Value> { new Manifest.Value { name = "state", value = "green" } } });
                m.tunes.Add(new Manifest.Tune { step = "A01", target = "CABINET|DOOR_GRP", behavior = "use", row = 1,
                                                fields = new List<Manifest.Value> { new Manifest.Value { name = "tool", value = "TABLE|WRENCH_GRP" } } });
                m.edits.Add(new Manifest.Edit { step = "A02", target = "", behavior = "button", add = true, row = -1 });
                m.tunes.Add(new Manifest.Tune { step = "A02", target = "", behavior = "button", row = -1,
                                                fields = new List<Manifest.Value> { new Manifest.Value { name = "to", value = "restart" } } });
            });
            try
            {
                Assert.That(Listed(ManifestsActions.Effective(plan, manifest), "state", "tool", "to"), Is.EqualTo(new[]
                {
                    "A01 set/ [CABINET|BUTTON_GRP] state:green", "A01 use/ [CABINET|DOOR_GRP] tool:TABLE|WRENCH_GRP", "A02 button/goto to:A01",
                }));
                Assert.That(ManifestsActions.Effective(plan, manifest).steps[1].actions.Single().restart, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_sentence_sheets_row_named_like_a_block_builds_as_it_reads()
        {
            // The fold's review (S2, S3): a sentence sheet's use, answer and pad rows were read as rows written in cells: a timed
            // press lost its seconds with a stray warning, and an answer brought a second pad beside the sheet's own.
            var plan = Plan(("C10", new[]
            {
                "{\"behavior\": \"number_pad\", \"text\": \"A number pad appears\"}",
                "{\"behavior\": \"answer\", \"text\": \"Entering 11 triggers C11\", \"to\": \"C11\", \"fields\": {\"value\": \"11\"}}",
                "{\"behavior\": \"use\", \"text\": \"Pressing the lid a while\", \"targets\": [\"CABINET|LID\"], \"clip\": \"C10\", " +
                "\"settings\": {\"useTrigger\": \"TimedPress\", \"hold\": \"3\"}}",
            }), ("C11", new string[0]));
            Assert.That(Built(plan, "value"), Is.EqualTo(new[]
            {
                "C10 number_pad/", "C10 answer/ value:11", "C10 use/ [CABINET|LID] hold=3 useTrigger=TimedPress",
            }), "as its reading wrote it: no block reads a row not written in cells");
            Assert.That(ManifestsActions.Effective(plan, null).steps[0].actions.SelectMany(a => a.warnings ?? new List<string>()), Is.Empty);
            Assert.That(Checklists.Items("Open the lid, then close it", written: true), Is.EqualTo(new[] { "Open the lid, then close it" }),
                        "a list as written: an item a line, a comma in it its own");
        }

        [Test]
        public void An_old_sentence_sheets_row_builds_as_it_reads_and_a_manifests_part_names_become_their_blocks()
        {
            // A sentence's reading names the kit's parts (pause, teleport): no block expands them.
            var old = Plan(("A01", new[]
            {
                "{\"behavior\": \"pause\", \"text\": \"Wait\", \"fields\": {\"label\": \"Wait\"}, \"settings\": {\"pauseWhen\": \"Start\"}}",
                "{\"behavior\": \"teleport\", \"text\": \"Go\", \"targets\": [\"VIEW_FRONT\"]}",
            }));
            Assert.That(Built(old), Is.EqualTo(new[] { "A01 pause/ pauseWhen=Start", "A01 teleport/ [VIEW_FRONT]" }));
            Assert.That(TaskBehaviors.Traits(old.steps[0].actions[1]).Teleports, "a part's traits are its own");

            var manifest = UnityEngine.ScriptableObject.CreateInstance<Manifest>();
            try
            {
                manifest.off.Add("arrow");
                manifest.off.Add("indicate");
                manifest.edits.Add(new Manifest.Edit { step = "A01", target = "", behavior = "pause", add = true, row = -1 });
                manifest.tunes.Add(new Manifest.Tune { step = "A01", target = "TABLE|KEY_GRP", behavior = "take", row = 2 });
                Assert.That(ManifestsActions.Upgrade(manifest), Is.True);
                Assert.That(manifest.off, Is.EqualTo(new[] { "point" }), "a block's part and its former word switched off: the block, once");
                Assert.That((manifest.edits[0].behavior, manifest.edits[0].part), Is.EqualTo(("button", "pause")), "an added row keeps the part it was");
                Assert.That(manifest.tunes[0].behavior, Is.EqualTo("grab"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manifest);
            }
        }
    }
}
