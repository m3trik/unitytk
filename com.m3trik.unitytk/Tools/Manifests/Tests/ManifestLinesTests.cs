using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Manifests;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// <see cref="ManifestLines"/>: a plan as the window's lines (a step, and under it each object its
    /// rows act on with its behaviors), with no status before an assessment; a behavior's name as a
    /// person reads it and its state as a glyph in its colour; what this project turned off or added
    /// beside what the sheet says; and the report of what waits on the sheet's owner. Its behaviors are this
    /// assembly's own (<see cref="ToolTestKit"/>), or names no builder has: no kit's but the test's.
    /// </summary>
    public class ManifestLinesTests
    {
        const string Json =
            "{\"version\": 6, \"source\": {\"sheet\": \"test.csv\"}, \"issues\": [\"no step plays the take Z99\"], \"steps\": [" +
            "{\"id\": \"S01\", \"actions\": [" +
            "{\"behavior\": \"test_fade\", \"text\": \"The lid fades in\", \"targets\": [\"BOX|LID\", \"BOX|HINGE\"]}," +
            "{\"behavior\": \"unread\", \"text\": \"Something else\", \"issues\": [\"row 2 (Step Contents): no phrase reads it: write an Action\"]}]}]}";

        // Revision 7 (2026-11-30), step 3: what a kit builds once for the whole task (a panel, a rig, a debug panel) was built
        // with no line: seen only as "what the steps share" with nothing selected, and set in Setup alone. The user
        // (2026-12-01): "the rig ... doesn't really feel like a behavior": each is a part the Settings model lists, marked by the
        // build; its tokens are the behaviors the plan uses. No line of the table: the table is the sheet.
        [Test]
        public void The_Settings_model_has_a_line_each_part_its_kits_build_once_marked_by_the_build_and_its_switch()
        {
            const string rows = "{\"version\": 6, \"source\": {\"sheet\": \"course v2.csv\"}, \"steps\": [{\"id\": \"S01\", \"actions\": [" +
                                "{\"behavior\": \"test_press\", \"text\": \"Pressing the button plays its take\", \"targets\": [\"BOX|BUTTON\"]}]}]}";
            SheetPlan.Shape.Payload plan = SheetPlan.Read(rows, "test", out _);
            ManifestLines.Line task = ManifestLines.SettingsLine(plan, null);
            Assert.That((task.IsTask, task.IsStep, task.description), Is.EqualTo((true, false, "course v2")), "the task, named by its sheet");
            Assert.That(task.rows.Select(r => (r.IsPart, r.IsStep, r.description, r.part.behavior, r.part.status, r.part.off)),
                        Is.EqualTo(new[] { (true, false, "Holder", "holder", "", false) }), "its kit's part, a line, unmarked before an assessment");
            Assert.That(task.tokens.Select(t => t.behavior), Is.EqualTo(new[] { "test_press" }), "its chips: the behaviors the plan uses");

            Assert.That(ManifestLines.SettingsLine(plan, new ManifestAssessment()).rows.Single().part.status, Is.EqualTo(ManifestStatus.Missing),
                        "nothing placed yet: a first build makes it");
            var assessed = new ManifestAssessment { placed = true };
            assessed.shared.changes.Add(new Change { kind = "create", target = "Tool Test Holder" });
            Assert.That(ManifestLines.SettingsLine(plan, assessed).rows.Single().status, Is.EqualTo(ManifestStatus.Missing), "to build: its line says so");
            var holder = new GameObject("Tool Test Holder");
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                assessed.shared.changes.Clear();
                assessed.shared.parts.Add(holder.transform);
                task = ManifestLines.SettingsLine(plan, assessed, manifest);
                Assert.That((task.rows.Single().part.status, task.status, task.label), Is.EqualTo((ManifestStatus.Valid, ManifestStatus.Valid, "")), "built: a held part of its kind");
                Assert.That(task.rows.Single().part.Edited, Is.False, "the kit's own values: no edit");

                Assert.That(ManifestsActions.SetSetting(manifest, typeof(ToolTestSettings), nameof(ToolTestSettings.holder), "false"));
                ManifestLines.Line offLine = ManifestLines.SettingsLine(plan, assessed, manifest).rows.Single();
                ManifestLines.Token off = offLine.part;
                Assert.That((off.off, off.Level, offLine.label), Is.EqualTo((true, "off", "off")), "its switch turns it off, and its line says so");
                Assert.That(ManifestsActions.SetSetting(manifest, typeof(ToolTestSettings), nameof(ToolTestSettings.holder), "false"), Is.False,
                            "set already: no change");
                Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetSetting(manifest, typeof(ToolTestSettings), "nothing", "1"));
                Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetSetting(manifest, typeof(ToolTestSettings), nameof(ToolTestSettings.pace), "fast"));
            }
            finally
            {
                foreach (ScriptableObject own in manifest.settings) Object.DestroyImmediate(own);
                Object.DestroyImmediate(manifest);
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void Two_rows_of_one_behavior_say_what_tells_them_apart_and_every_field_the_sheet_gives()
        {
            const string choices =
                "{\"version\": 6, \"steps\": [{\"id\": \"B03\", \"actions\": [" +
                "{\"behavior\": \"test_choice\", \"text\": \"Selecting YES goes to B03.5\", \"to\": \"B03_5\", \"fields\": {\"label\": \"YES\"}}," +
                "{\"behavior\": \"test_choice\", \"text\": \"Selecting NO goes to B04\", \"to\": \"B04\", \"fields\": {\"label\": \"NO\"}}," +
                "{\"behavior\": \"no_builder\", \"text\": \"A row no builder has\", \"fields\": {\"side_of\": \"LID\"}}]}]}";
            ManifestLines.Line step = ManifestLines.Of(SheetPlan.Read(choices, "test", out _), null).Single();
            var chips = ManifestWindow.Chips(step);
            Assert.That(chips.Select(c => c.label), Is.EqualTo(new[] { "Test Choice 'YES' → B03_5", "Test Choice 'NO' → B04", "No Builder" }),
                        "what tells a row apart is its behavior's own declaration (ChipFields)");
            Assert.That(TooltipFormat.Plain(chips[0].tooltip), Does.Contain("Choice: YES").And.Contain("Goes to: B03_5"), "every field the sheet's row gives it, as its behavior labels it");
            Assert.That(TooltipFormat.Plain(chips[2].tooltip), Does.Contain("Side of: LID"), "a field no behavior labels: its name in words");
            Assert.That(step.behaviors, Is.EqualTo("Test Choice 'YES' → B03_5, Test Choice 'NO' → B04, No Builder"), "what a search and an export read");
        }

        [Test]
        public void One_behavior_read_several_ways_says_which_beside_its_name()
        {
            // The user: consolidate, and keep chips readable with a suffix when a behavior is set a certain way.
            const string rows =
                "{\"version\": 6, \"steps\": [{\"id\": \"C01\", \"actions\": [" +
                "{\"behavior\": \"test_marker\", \"text\": \"Destination circle fades in\"}," +
                "{\"behavior\": \"test_marker\", \"text\": \"Destination circle fades away\", \"settings\": {\"show\": \"Hide\"}}," +
                "{\"behavior\": \"test_press\", \"text\": \"Pressing and holding the button plays its take\", \"targets\": [\"BOX|BUTTON\"], \"clip\": \"C01\", " +
                "\"fields\": {\"tool\": \"BOX|PLIERS\"}, \"settings\": {\"press\": \"HoldToPlay\"}}]}]}";
            ManifestLines.Line step = ManifestLines.Of(SheetPlan.Read(rows, "test", out _), null).Single();
            Assert.That(ManifestWindow.Chips(step).Select(c => c.label), Is.EqualTo(new[] { "Test Marker", "Test Marker hide" }), "the usual way says nothing");
            var press = ManifestWindow.Chips(step.rows.Single()).Single();
            Assert.That(press.label, Is.EqualTo("Test Press hold to play"));
            Assert.That(TooltipFormat.Plain(press.tooltip), Does.Contain("Take: C01").And.Contain("In hand: PLIERS"), "a field naming a node, by the node's own name");

            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                Assert.That(ManifestsActions.SetTune(manifest, "C01", "BOX|BUTTON", "test_press", "press", "TimedPress"), Is.True);
                ManifestLines.Line own = ManifestLines.Of(SheetPlan.Read(rows, "test", out _), null, manifest).Single().rows.Single();
                var chip = ManifestWindow.Chips(own).Single();
                Assert.That((chip.label, chip.level, chip.edited), Is.EqualTo(("Test Press timed press", "", true)),
                            "the object's own way: its state's colour (none before an assessment), marked as an edit beside it");
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        // A chip names the take its row plays (pythontk's chip, carried in the plan): a take given in this project names the
        // project's, where the plan's own chip still named the sheet's.
        [Test]
        public void A_row_given_a_take_of_its_own_names_that_take_on_its_chip()
        {
            const string rows =
                "{\"version\": 6, \"steps\": [{\"id\": \"D09\", \"actions\": [" +
                "{\"behavior\": \"play\", \"text\": \"D09 plays by itself\", \"clip\": \"D09\", \"chip\": \"Play D09\"}]}]}";
            SheetPlan.Shape.Payload plan = SheetPlan.Read(rows, "test", out _);
            Assert.That(ManifestWindow.Chips(ManifestLines.Of(plan, null).Single()).Single().label, Is.EqualTo("Play D09"), "premise: the sheet's take");
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                Assert.That(ManifestsActions.SetRowField(manifest, "D09", "", "play", "clip", "D10", row: 0), Is.True);
                var chip = ManifestWindow.Chips(ManifestLines.Of(plan, null, manifest).Single()).Single();
                Assert.That((chip.label, chip.edited), Is.EqualTo(("Play D10", true)), "the take it plays here, marked as an edit");
                // The take it follows, given here: a row field the kit reads where the sheet writes a setting (its after).
                Assert.That(ManifestsActions.SetRowField(manifest, "D09", "", "play", "after", "D08", row: 0), Is.True);
                Assert.That(ManifestWindow.Chips(ManifestLines.Of(plan, null, manifest).Single()).Single().label, Is.EqualTo("Play D10 after"));
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_plan_is_a_line_a_step_and_a_line_each_object_with_no_status_until_it_is_assessed()
        {
            var plan = SheetPlan.Read(Json, "test", out _);
            ManifestLines.Line step = ManifestLines.Of(plan, null).Single();
            Assert.That((step.step, step.description, step.acts, step.status, step.label), Is.EqualTo(("S01", "S01", "2 objects", "", "")));
            Assert.That(step.behaviors, Is.EqualTo("Unread"), "a step's own line holds the behaviors that name no object");
            Assert.That(step.rows.Select(r => (r.description, r.target, r.behaviors, r.row)), Is.EqualTo(new[]
            {
                ("LID", "BOX|LID", "Test Fade", 0), ("HINGE", "BOX|HINGE", "Test Fade", 1),
            }), "a row that names two objects stands on each one's line");
            Assert.That(step.Matches("hinge") && step.Matches("FADES") && !step.Matches("door"), "a search reads a step's objects and the sheet's words too");
            Assert.That(ManifestLines.BehaviorLabel("press_hold"), Is.EqualTo("Press Hold"));
            // A family reads as one behavior, a suffix saying how it is set (the Shot Manifest's Fade in). 2026-11-24
            Assert.That(ManifestLines.BehaviorLabel("test_swing_open"), Is.EqualTo("Test Swing open"));
            Assert.That(ManifestBehaviors.FamilyOf("test_swing_shut"), Is.EqualTo("test_swing"));
            Assert.That(ManifestBehaviors.Family("test_swing_shut"), Is.EqualTo(new[] { "test_swing_open", "test_swing_shut" }));
            Assert.That(ManifestBehaviors.Family("test_fade"), Is.EqualTo(new[] { "test_fade" }), "no family: itself alone");
            Assert.That(ManifestLines.Of(null, null), Is.Empty);
            Assert.That(ManifestWindow.Chips(step.rows[0]).Select(c => (c.label, c.level)), Is.EqualTo(new[] { ("Test Fade", "") }), "no state yet: a plain chip");

            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                manifest.off.Add("test_fade");
                ManifestLines.Line off = ManifestLines.Of(plan, null, manifest).Single().rows[0];
                Assert.That(off.tokens.Single().off && off.tokens.Single().offEverywhere, "what the manifest turned off shows before an assessment too");
                Assert.That(ManifestWindow.Chips(off).Select(c => c.level), Is.EqualTo(new[] { "off" }), "a grey chip");
                Assert.That(off.Quiet, Is.False, "an edit of this project's is something to say");
                Assert.That((off.status, off.label), Is.EqualTo((ManifestStatus.Off, "off")), "every behavior of an object off: its line says so");

                // What it takes from one object and gives another shows before an assessment too.
                manifest.off.Clear();
                manifest.edits.Add(new Manifest.Edit { step = "S01", target = "BOX|HINGE", behavior = "test_fade" });
                manifest.edits.Add(new Manifest.Edit { step = "S01", target = "BOX|LID", behavior = "test_pick", add = true });
                ManifestLines.Line edited = ManifestLines.Of(plan, null, manifest).Single();
                Assert.That(edited.rows.Single(r => r.target == "BOX|HINGE").tokens.Select(k => (k.label, k.off, k.offEverywhere)),
                            Is.EqualTo(new[] { ("Test Fade", true, false) }));
                Assert.That(edited.rows.Single(r => r.target == "BOX|LID").tokens.Select(k => (k.label, k.off, k.added)),
                            Is.EqualTo(new[] { ("Test Fade", false, false), ("Test Pick", false, true) }));
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        static ManifestAssessment Assessed(SheetPlan.Shape.Payload plan, params ManifestAssessment.Row[] rows)
        {
            var assessed = new ManifestAssessment();
            assessed.planIssues.AddRange(plan.issues);
            var step = new ManifestAssessment.Step { id = "S01" };
            step.rows.AddRange(rows);
            assessed.steps.Add(step);
            assessed.rows.AddRange(rows);
            return assessed;
        }

        static ManifestAssessment.Row Row(string behavior, string text, int source, params string[] targets)
        {
            var row = new ManifestAssessment.Row { step = "S01", index = source, source = source, behavior = behavior, text = text };
            row.targets.AddRange(targets);
            return row;
        }

        [Test]
        public void What_waits_on_a_person_is_a_report_for_the_sheets_owner()
        {
            var plan = SheetPlan.Read(Json, "test", out _);
            ManifestAssessment.Row unread = Row("unread", "Something else", 1);
            unread.state = ManifestAssessment.State.Unresolved;
            unread.cause = ManifestStatus.Sheet;
            unread.problems.Add("row 2 (Step Contents): no phrase reads it: write an Action");
            ManifestAssessment assessed = Assessed(plan, Row("test_fade", "The lid fades in", 0, "BOX|LID", "BOX|HINGE"), unread);

            string report = ManifestLines.IssuesReport(plan, assessed);
            Assert.That(report, Does.StartWith("# Manifest issues: test.csv"));
            Assert.That(report, Does.Contain("- no step plays the take Z99"), "the sheet's own issues first");
            Assert.That(report, Does.Contain("- **S01** row 2 (Unread): \"Something else\"\n  - row 2 (Step Contents): no phrase reads it: write an Action"));
            Assert.That(report, Does.Not.Contain("The lid fades in"), "a row in order is not in it");

            ManifestLines.Line line = ManifestLines.Of(plan, assessed).Single();
            Assert.That(line.label, Is.EqualTo("sheet issue"), "a step says its worst row");
            Assert.That(TooltipFormat.Plain(line.tooltip), Is.EqualTo("✖ Something else: sheet issue"));
            Assert.That(line.tooltip, Does.StartWith("<color=#D4908F>✖</color> "), "each issue led by its glyph in its colour, as the table draws it");
            ManifestLines.Token token = line.tokens.Single();
            Assert.That(TooltipFormat.Plain(token.tooltip), Does.StartWith("✖ Unread\nsheet issue\n✖ row 2 (Step Contents): no phrase reads it: write an Action\n\nSheet: Something else"),
                        "a behavior's tooltip: its state, its issues, the sheet's words");
            Assert.That(ManifestWindow.Chips(line).Select(c => (c.label, c.level)), Is.EqualTo(new[] { ("Unread", "error") }), "a chip in its state's colour");
            Assert.That(TooltipFormat.Plain(ManifestWindow.Chips(line)[0].tooltip), Does.StartWith("✖ Unread\nsheet issue").And.Contain("Click:"), "its own tooltip");
            Assert.That(token.tooltip, Does.Contain("<color=#D4908F>sheet issue</color>"), "its state in its colour");
            Assert.That(line.rows[0].Quiet && !line.Quiet);
            Assert.That(ManifestWindow.Chips(line.rows[0]).Select(c => c.level), Is.EqualTo(new[] { "valid" }), "built: a green chip");
        }

        [Test]
        public void What_this_project_turned_off_or_added_stands_on_its_objects_line_and_in_the_report()
        {
            var plan = SheetPlan.Read(Json, "test", out _);
            // The fade is left out for the lid alone; a glow of the lid is off; a pick of it is added here.
            ManifestAssessment.Row fade = Row("test_fade", "The lid fades in", 0, "BOX|HINGE");
            fade.dropped.Add("BOX|LID");
            ManifestAssessment.Row select = Row("test_pick", "test_pick LID (added in this project)", -1, "BOX|LID");
            select.added = true;
            ManifestAssessment assessed = Assessed(plan, fade, select);
            ManifestAssessment.Row highlight = Row("test_glow", "The lid glows", 1, "BOX|LID");
            highlight.off = true;
            assessed.steps[0].off.Add(highlight);

            ManifestLines.Line step = ManifestLines.Of(plan, assessed).Single();
            ManifestLines.Line lid = step.rows.Single(r => r.description == "LID"), hinge = step.rows.Single(r => r.description == "HINGE");
            Assert.That(hinge.tokens.Select(k => (k.label, k.off, k.added)), Is.EqualTo(new[] { ("Test Fade", false, false) }));
            Assert.That(lid.tokens.Select(k => (k.label, k.off, k.added)), Is.EqualTo(new[]
            {
                ("Test Fade", true, false), ("Test Glow", true, false), ("Test Pick", false, true),
            }), "in the sheet's order, what was added last");
            Assert.That(lid.tokens[0].tooltip, Does.Contain("off for this object"));
            Assert.That(ManifestWindow.Chips(lid).Select(c => (c.label, c.level, c.edited)),
                        Is.EqualTo(new[] { ("Test Fade", "off", false), ("Test Glow", "off", false), ("Test Pick", "valid", true) }),
                        "what this project left out grey; what it added green, as it stands, marked as an edit");
            Assert.That(lid.Quiet, Is.False);
            Assert.That(assessed.steps[0].off[0].Status, Is.EqualTo(ManifestStatus.Off));

            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                manifest.off.Add("test_glow");
                manifest.edits.Add(new Manifest.Edit { step = "S01", target = "BOX|LID", behavior = "test_fade" });
                manifest.edits.Add(new Manifest.Edit { step = "S01", target = "BOX|LID", behavior = "test_pick", add = true });
                select.warnings.Add("the pick's own warning");  // the project's row: nothing the sheet's owner sees as one of its rows
                string report = ManifestLines.IssuesReport(plan, assessed, manifest);
                Assert.That(report, Does.Not.Contain("row 0").And.Not.Contain("the pick's own warning"), "a row added here is no row of the sheet");
                Assert.That(report, Does.Contain("## Built otherwise than the sheet says"));
                Assert.That(report, Does.Contain("- Test Glow: off for every row").And.Contain("- **S01** LID: Test Fade left out").And.Contain("- **S01** LID: Test Pick added"));
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void An_edit_is_said_beside_a_rows_state_and_never_as_an_issue()
        {
            // Fixed: 2026-11-27 -- a spot moved in the scene, a row added here and an object's own values were an amber level
            // of their own, above valid: the row lost its check mark, read as a warning, and Steps with Issues and Hide Steps With
            // Nothing to Do took it as one. Routine: the row stays valid, the edit is said beside it (italic, the edit colour the
            // Shot Manifest's redlines wear), and Rows with Edits finds it.
            var plan = SheetPlan.Read(Json, "test", out _);
            var holder = new GameObject("LID");
            try
            {
                ManifestAssessment.Row moved = Row("test_fade", "The lid fades in", 0, "BOX|LID", "BOX|HINGE");
                moved.adjusted.Add(ManifestAdjustment.Of(holder.transform, "place", "0,0,1", "0,0,0"));
                Assert.That(moved.Status, Is.EqualTo(ManifestStatus.Adjusted), "the vocabulary still says so (an agent's report)");
                Assert.That((ManifestStatus.Level(moved.Status), ManifestStatus.IsEdit(moved.Status)), Is.EqualTo(("valid", true)));
                Assert.That(ManifestStatus.Levels, Does.Not.Contain("edit"), "no severity of its own");

                ManifestLines.Line step = ManifestLines.Of(plan, Assessed(plan, moved)).Single();
                ManifestLines.Line lid = step.rows.Single(r => r.description == "LID");
                Assert.That((lid.status, lid.label), Is.EqualTo((ManifestStatus.Valid, "")), "its check mark, no words");
                Assert.That((step.status, step.label), Is.EqualTo((ManifestStatus.Valid, "")));
                Assert.That(ManifestWindow.Chips(lid).Select(c => (c.level, c.edited)), Is.EqualTo(new[] { ("valid", true) }), "green, marked as an edit");
                Assert.That(lid.Quiet && step.Quiet, "nothing to do: an edit is no issue");
                Assert.That(lid.Edited && step.Edited, "Rows with Edits and Steps with Edits find it");
                Assert.That(ManifestLines.RowIssues(moved), Is.Empty);
                Assert.That(ManifestLines.StepIssues(Assessed(plan, moved).steps[0]), Is.Empty);
                Assert.That(lid.tokens.Single().tooltip, Does.Contain($"<i><color={EditorLook.LevelColor("edit")}>Adjusted in the scene: "), "said in the edit look");
                Assert.That(TooltipFormat.Plain(lid.tokens.Single().tooltip), Does.Not.Contain("✎").And.Not.Contain("✓ Adjusted"), "led by no severity's glyph");
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void Notes_stand_on_the_lines_the_shot_manifest_shows_them_on_and_a_note_written_here_is_an_edit()
        {
            // Revision 4.2 (2026-11-27): Notes are a column for people, never built: a step's line holds its own (and its rows'
            // that name no object), an object's those of the rows acting on it; one written here is an edit like any other.
            const string noted =
                "{\"version\": 6, \"source\": {\"sheet\": \"test.csv\"}, \"issues\": [], \"steps\": [{\"id\": \"S01\", \"notes\": \"Film the real latch.\", \"actions\": [" +
                "{\"behavior\": \"test_fade\", \"text\": \"The lid fades in\", \"targets\": [\"BOX|LID\", \"BOX|HINGE\"], \"notes\": \"Slow on site.\"}," +
                "{\"behavior\": \"test_glow\", \"text\": \"The lid glows\", \"targets\": [\"BOX|LID\"], \"notes\": \"Gold.\"}," +
                "{\"behavior\": \"test_pick\", \"text\": \"Pick the hinge\", \"targets\": [\"BOX|HINGE\"]}]}]}";
            var plan = SheetPlan.Read(noted, "test", out _);
            ManifestLines.Line step = ManifestLines.Of(plan, null).Single();
            Assert.That(step.notes, Is.EqualTo("Film the real latch."));
            Assert.That(step.rows.Select(r => (r.description, r.notes)),
                        Is.EqualTo(new[] { ("LID", "Slow on site.; Gold."), ("HINGE", "Slow on site.") }), "each row's, in the sheet's order");
            Assert.That(step.Matches("gold"), "a search reads the Notes too");
            Assert.That(step.Edited || step.rows.Any(r => r.NotesEdited), Is.False, "the sheet's Notes are no edit");
            Assert.That(ManifestLines.NotesTooltip(step.rows[0]), Is.EqualTo("Slow on site.; Gold."));
            Assert.That(ManifestLines.Of(SheetPlan.Read(Json, "test", out _), null).Single().notes, Is.EqualTo(""), "a plan written before Notes: none");

            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                const string notes = Manifest.Cell.Notes;
                Assert.That(ManifestsActions.SetCell(manifest, "S01", "BOX|LID", notes, "Gold, slow."), Is.True);
                Assert.That(ManifestsActions.SetCell(manifest, "S01", "BOX|LID", notes, "Gold, slow."), Is.False, "the same again changes nothing");
                Assert.That(ManifestsActions.SetCell(manifest, "S01", "", notes, ""), Is.True, "emptied: an edit too");
                Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetCell(manifest, "S01", "BOX|LID", Manifest.Cell.Name, "Lid"), "a name is a step's");
                Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetCell(manifest, "S01", "", Manifest.Cell.Object, "BOX"), "a node is an object's");
                Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetCell(manifest, "S01", "", "colour", "red"), "no such cell");
                ManifestLines.Line edited = ManifestLines.Of(plan, null, manifest).Single();
                ManifestLines.Line lid = edited.rows.Single(r => r.description == "LID");
                Assert.That((lid.notes, lid.sheet[notes], lid.NotesEdited, lid.OwnEdited), Is.EqualTo(("Gold, slow.", "Slow on site.; Gold.", true, true)));
                Assert.That((edited.notes, edited.sheet[notes], edited.OwnEdited, edited.Quiet), Is.EqualTo(("", "Film the real latch.", true, true)),
                            "an edit, never an issue");
                Assert.That(TooltipFormat.Plain(ManifestLines.NotesTooltip(lid)), Is.EqualTo("Gold, slow.\nSheet: Slow on site.; Gold."));
                Assert.That(ManifestLines.NotesTooltip(lid), Does.Contain($"<i><color={EditorLook.LevelColor("edit")}>Sheet: "), "the sheet's in the edit look");

                var assessed = Assessed(plan, Row("test_fade", "The lid fades in", 0, "BOX|LID", "BOX|HINGE"));
                Assert.That(ManifestLines.IssuesReport(plan, assessed, manifest),
                            Does.Contain("## Cells written here").And.Contain("- **S01** LID notes: \"Gold, slow.\"").And.Contain("- **S01** the step notes: \"\""),
                            "listed for the sheet's owner");

                Assert.That(ManifestsActions.Revert(manifest, "S01", "BOX|LID", new Kernel.OpContext(dryRun: true)), Is.EqualTo(1), "a dry run counts it");
                Assert.That(manifest.cells.Count, Is.EqualTo(2), "and keeps it");
                Assert.That(ManifestsActions.Revert(manifest), Is.EqualTo(2), "Revert All Edits drops every note written here");
                Assert.That(manifest.cells, Is.Empty);
                Assert.That(ManifestsActions.SetCell(manifest, "S01", "BOX|LID", notes, null), Is.False, "the sheet's already");
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_chip_says_its_word_and_its_settings_in_the_sheets_own_keywords()
        {
            // The maintainer (2026-11-27): "keep overall behavior chip text short: focus on concise keywords and symbols
            // to communicate its current settings". Revision 5 (2026-11-29): a row read as written carries pythontk's chip
            // (ManifestActions.chip: its block, the child its settings make, its Label and To), which says it whole; an old
            // sentence sheet's row, built by a part of its block, says its block and then the part.
            const string rows =
                "{\"version\": 6, \"steps\": [{\"id\": \"C10\", \"actions\": [" +
                "{\"behavior\": \"button\", \"chip\": \"Button at start 'Wait' → next\", \"text\": \"Wait\", \"fields\": {\"label\": \"Wait\", \"to\": \"next\"}, \"settings\": {\"when\": \"start\"}}," +
                "{\"behavior\": \"answer\", \"chip\": \"Answer '*' → C10\", \"text\": \"Any other\", \"to\": \"C10\", \"fields\": {\"label\": \"*\"}}," +
                "{\"behavior\": \"use\", \"chip\": \"Use rewinds\", \"text\": \"Hold it\", \"targets\": [\"BOX|LID\"], \"settings\": {\"trigger\": \"hold\", \"release\": \"rewind\"}}," +
                "{\"behavior\": \"use\", \"chip\": \"Use near\", \"text\": \"Bring it\", \"targets\": [\"BOX|LID\"], \"settings\": {\"trigger\": \"near\"}}," +
                "{\"behavior\": \"picture\", \"chip\": \"Picture\", \"text\": \"Far side\", \"settings\": {\"until\": \"C12\"}}," +
                "{\"behavior\": \"pause\", \"text\": \"Wait\", \"fields\": {\"label\": \"Wait\"}, \"settings\": {\"pauseWhen\": \"Start\"}}]}]}";
            ManifestLines.Line step = ManifestLines.Of(SheetPlan.Read(rows, "test", out _), null).Single();
            Assert.That(ManifestWindow.Chips(step).Select(c => c.label),
                        Is.EqualTo(new[] { "Button at start 'Wait' → next", "Answer '*' → C10", "Picture", "Button 'Wait' pause start" }),
                        "a chip says its row once: never its Label and To again beside it");
            Assert.That(ManifestWindow.Chips(step.rows.Single()).Select(c => c.label), Is.EqualTo(new[] { "Use rewinds", "Use near" }));
            Assert.That(ManifestWindow.Chips(step).Concat(ManifestWindow.Chips(step.rows.Single())).Select(c => c.label),
                        Has.None.Contains(" · "), "one space between parts, no dots");
            // The maintainer: "truncate long strings by default, but have the option to increase the truncated length".
            Assert.That(ManifestLines.Clip("Button 'The terminal board lights are not blinking' ?", ManifestWindow.DefaultChipLabel),
                        Is.EqualTo("Button 'The terminal…' ?"), "a long label cut, an ellipsis closing it");
            Assert.That(ManifestLines.Clip("Button 'YES' → D04", ManifestWindow.DefaultChipLabel), Is.EqualTo("Button 'YES' → D04"), "a short one whole");
            Assert.That(ManifestLines.Clip("Button 'The terminal board lights' ?", 0), Is.EqualTo("Button 'The terminal board lights' ?"), "Full: whole");
            Assert.That(ManifestWindow.ChipLabelLengths.Select(l => l.length), Is.EqualTo(new[] { ManifestWindow.TypeOnly, 10, 14, 24, 0 }));
            // The user (2026-12-01): chips ran past their borders. Type Only says the behavior alone; drawn, arrows close up.
            Assert.That(ManifestWindow.Chips(step, ManifestWindow.TypeOnly).First().label, Is.EqualTo("Button"));
            Assert.That(ManifestWindow.Shorthand("Button 'YES' → D04"), Is.EqualTo("Button 'YES'→D04"));
            Assert.That(ManifestLines.Clip("Button 'Press it and don't wait' → B05", 10), Is.EqualTo("Button 'Press it…' → B05"), "an apostrophe ends no label");
            Assert.That(ManifestWindow.Shorthand("Picture image C:/course/images/front.png 'Front'"), Is.EqualTo("Picture image front.png 'Front'"), "a path: its file's name");
            Assert.That(ManifestWindow.Shorthand("Button 'On/Off' → D04"), Is.EqualTo("Button 'On/Off'→D04"), "a label with a slash is no path");
            Assert.That(ManifestWindow.Chips(step, 3).First().label, Is.EqualTo("Button at start 'Wa…' → next"), "the window's length, on every chip");
        }

        [Test]
        public void A_row_added_here_says_the_children_it_is_as_pythontks_chip_says_a_sheets_row()
        {
            // Fixed: 2026-11-29 -- a child added with + said its block alone ("Ghost") where the Shot Manifest named the child.
            // The maintainer (2026-11-29): a row that is several children names each, between commas. SheetWords.Chip says a row
            // added here as pythontk's ManifestActions.chip says a sheet's: held to what pythontk says of each child of every
            // word, each two and every child that can stand together (the contract's cases).
            System.Collections.Generic.Dictionary<string, object> Of((string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => (object)p.Item2);
            Assert.That(SheetWords.ChipCases.Select(c => c.chip), Does.Contain("Ghost opacity, framed, shell, lasting").And.Contain("Travel after next, ring"));
            foreach (var (word, settings, cells, chip) in SheetWords.ChipCases)
                Assert.That(SheetWords.Chip(word, Of(settings), Of(cells)), Is.EqualTo(chip), $"{word} {string.Join("; ", settings)}");

            // A ghost's shell, as + adds it (a ready-made child: its block with the child's settings).
            var plan = SheetPlan.Read("{\"version\": 6, \"issues\": [], \"steps\": [{\"id\": \"S01\", \"actions\": []}]}", "test", out _);
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                var ghost = new Manifest.Edit
                {
                    step = "S01", target = "BOX|LID", behavior = "ghost", add = true,
                    settings = { new Manifest.Value { name = "inside", value = "off" } },
                };
                manifest.edits.Add(ghost);
                SheetPlan.Shape.PlanAction added = ManifestsActions.Added(manifest, ghost);
                Assert.That(added.chip, Is.EqualTo("Ghost shell"));
                Assert.That(ManifestWindow.Chips(ManifestLines.Of(plan, null, manifest).Single().rows.Single()).Select(c => c.label),
                            Is.EqualTo(new[] { "Ghost shell" }), "before an assessment");
                ManifestAssessment.Row row = Row("ghost", added.text, -1, "BOX|LID");
                (row.added, row.action) = (true, added);
                Assert.That(ManifestWindow.Chips(ManifestLines.Of(plan, Assessed(plan, row)).Single().rows.Single()).Select(c => c.label),
                            Is.EqualTo(new[] { "Ghost shell" }), "and after one");

                // A take added here, given its take (the row field a row added here needs): its chip names it.
                var play = new Manifest.Edit { step = "S01", target = "", behavior = "play", add = true };
                manifest.edits.Add(play);
                Assert.That(ManifestsActions.SetRowField(manifest, "S01", "", "play", "clip", "S01_2"), Is.True);
                Assert.That(ManifestsActions.Added(manifest, play).chip, Is.EqualTo("Play S01_2"));
                Assert.That(ManifestsActions.SetRowField(manifest, "S01", "", "play", "after", "S01_1"), Is.True);
                Assert.That(ManifestsActions.Added(manifest, play).chip, Is.EqualTo("Play S01_2 after"), "the take it follows, as a sheet's row of it says");
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_kit_builder_is_shown_as_the_sheets_word_it_folds_in_its_group()
        {
            // Revision 5 (2026-11-29): one vocabulary in both manifests. A block is its word; a part of one (a row of an old
            // sentence sheet, or one a block made) says its block, then the part (ManifestBehaviorAttribute.Of).
            Assert.That(new[] { "arrow", "display", "set", "pause", "exit", "place", "number_pad", "marker" }.Select(ManifestLines.BehaviorLabel),
                        Is.EqualTo(new[] { "Point arrow", "Picture display", "Set", "Button pause", "Button exit", "Use place", "Answer number pad",
                                           "Travel marker" }));
            Assert.That(new[] { "point", "picture", "use", "show" }.Select(b => SheetWords.Of(b)?.Group),
                        Is.EqualTo(new[] { "Hints", "Placard", "Interact", "Scene" }));
            Assert.That(SheetWords.Groups, Is.EqualTo(new[] { "Placard", "Interact", "Hints", "Scene" }));
            Assert.That(SheetWords.NoWord, Does.Contain("pause"), "an old sheet's, built and never offered");
            Assert.That(SheetWords.Of("advance")?.Made, Is.Not.Empty, "advance is a word now: a row its step makes, never written in Action");
            Assert.That(SheetWords.NoWord, Does.Not.Contain("note"), "a note is no action: the Notes of the row beside it");
            Assert.That(new[] { "press_hold", "debugTools", "_a__b_", "", null }.Select(SheetWords.InWords),
                        Is.EqualTo(new[] { "Press Hold", "DebugTools", "A B", "", "" }), "a name in words: the rest of each as written");
            Assert.That(ManifestLines.BehaviorLabel("test_press"), Is.EqualTo("Test Press"), "a builder no word folds keeps its own name");
        }

        [Test]
        public void A_tooltips_status_colors_are_the_style_sheets()
        {
            // A tooltip's rich text restates the look's status colors (EditorLook.LevelColors), where no style sheet reaches:
            // held to the sheet that declares them, so a glyph reads alike in the table and its tooltip.
            string sheet = File.ReadAllText(Path.GetFullPath(EditorLook.StylePath));

            string Declared(string name)
            {
                Match found = Regex.Match(sheet, $@"--unitytk-{name}:\s*([^;]+);");
                Assert.That(found.Success, Is.True, name);
                string value = found.Groups[1].Value.Trim();
                Match rgb = Regex.Match(value, @"rgb\((\d+),\s*(\d+),\s*(\d+)\)");
                return rgb.Success
                    ? $"#{int.Parse(rgb.Groups[1].Value):X2}{int.Parse(rgb.Groups[2].Value):X2}{int.Parse(rgb.Groups[3].Value):X2}"
                    : value.ToUpperInvariant();
            }

            foreach (string level in new[] { "error", "warn", "info", "valid", "edit", "upstream" })
                Assert.That(EditorLook.LevelColor(level), Is.EqualTo(Declared(level)), level);
            Assert.That((EditorLook.LevelColor("locked"), EditorLook.LevelColor("off")), Is.EqualTo((Declared("quiet"), Declared("quiet"))), "the quiet grey");
            Assert.That(ManifestLines.Mark("error"), Is.EqualTo("<color=#D4908F>✖</color>"));
            Assert.That(ManifestLines.Mark(""), Is.Empty, "no severity: no glyph");
        }
    }
}
