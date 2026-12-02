using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Manifests;
using UnityEditor;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// A manifest's plan and its assessment as the lines a table shows: a line per step, and under it
    /// a line per object the step's rows act on, each line with its behaviors (<see cref="Token"/>:
    /// one a row of the sheet, or of this project's edits), its status in a few words and a tooltip
    /// saying every issue. The step's own line holds the behaviors that name no object (it goes on by
    /// itself, offers Next). Host-free of the window: the same lines serve a table, an export, a test.
    /// </summary>
    /// <remarks>
    /// Prior art: the producer's own manifest table, the other manifest of the same sheet, lists a
    /// step's objects under it with each object's behaviors in one cell, a glyph before a behavior
    /// that has an issue and one struck through where it is off; these are the same lines for a
    /// Unity scene, so one sheet reads alike in both tools.
    /// </remarks>
    public static class ManifestLines
    {
        /// <summary>One behavior of a line: a row of the sheet (or one this project added) as it stands for the line's object.</summary>
        public sealed class Token
        {
            /// <summary>The behavior's name, as the plan spells it.</summary>
            public string behavior = "";
            /// <summary>The behavior's name as a label (<see cref="BehaviorLabel"/>).</summary>
            public string label = "";
            /// <summary>Its status (<see cref="ManifestStatus"/>); empty before an assessment.</summary>
            public string status = "";
            /// <summary>The row's words in the sheet.</summary>
            public string text = "";
            /// <summary>What it says on a hover: its status, its issues, the sheet's words, what the behavior does.</summary>
            public string tooltip = "";
            /// <summary>Its row among its step's built rows (<see cref="ManifestAssessment.Step.rows"/>); -1 for one that is off.</summary>
            public int row = -1;
            /// <summary>Which of its step's rows in the sheet it is; -1 for one this project added.</summary>
            public int source = -1;
            /// <summary>Turned off in this project: for every row of its behavior, or for this object alone.</summary>
            public bool off;
            /// <summary>Added in this project: the sheet does not give the object this behavior.</summary>
            public bool added;
            /// <summary>Off because its behavior is off for the whole manifest (not this object's own edit).</summary>
            public bool offEverywhere;
            /// <summary>Whether the object has values of its own for it in the manifest (<see cref="Manifest.tunes"/>): its settings, its row's fields.</summary>
            public bool tuned;
            /// <summary>What tells its row from its behavior's others, shown beside its label (<see cref="ManifestBehaviorAttribute.ChipFields"/>: <c>'Yes' → B03_5</c>); empty for none.</summary>
            public string detail = "";
            /// <summary>How its behavior is set where its row or object says so (<see cref="ManifestBehaviorAttribute.Suffix"/>): <c>hide</c> for a marker taken away; empty: the usual way.</summary>
            public string variant = "";
            /// <summary>What the sheet's row gives it, a <c>Label: value</c> line a field (<see cref="ManifestBehaviorAttribute.FieldLabel"/>); empty for none.</summary>
            public string fields = "";
            // The sheet's row it says (null for a row its block made): its chip is said again over the object's own fields.
            internal SheetPlan.Shape.PlanAction sheetRow;

            /// <summary>A once-built part's line (<see cref="Line.part"/>): the part its kit builds once (<see cref="ManifestSharedPartAttribute"/>); null for a row's behavior.</summary>
            public ManifestSharedPartAttribute part;
            /// <summary>A once-built part's line: its kit's settings type (<see cref="IManifestKit.Settings"/>), whose fields set it; null where it has none.</summary>
            public Type settings;

            /// <summary>Its severity (<see cref="ManifestStatus.Levels"/>): off before whatever its row says.</summary>
            public string Level => off ? "off" : string.IsNullOrEmpty(status) ? "" : ManifestStatus.Level(status);

            /// <summary>
            /// Whether it holds an edit: added in this project, values of the object's own, or a part of it changed in the
            /// scene (<see cref="ManifestStatus.IsEdit"/>). Said beside its state (the edit colour: its chip's edge, its words italic), never as one: an
            /// edited behavior built as the plan says is valid. One that is off says so instead.
            /// </summary>
            public bool Edited => !off && (added || tuned || ManifestStatus.IsEdit(status));
        }

        /// <summary>One line of the table (a step, or one object of a step), or the Settings panel's model (<see cref="SettingsLine"/>).</summary>
        public sealed class Line
        {
            /// <summary>Whether it is the Settings panel's model: what the task builds once, and the manifest's own values.</summary>
            public bool task;

            /// <summary>The step's ID.</summary>
            public string step = "";
            /// <summary>The object's place among its step's objects, from 0; -1 for the step's own line.</summary>
            public int row = -1;
            /// <summary>The object, as the sheet's rows name it (a node's path in the delivery); empty for a step's own line.</summary>
            public string target = "";
            /// <summary>Its status (<see cref="ManifestStatus"/>): the worst of its behaviors'; empty before an assessment.</summary>
            public string status = "";
            /// <summary>Its status in a few words; empty when there is nothing to say.</summary>
            public string label = "";
            /// <summary>A step's section.</summary>
            public string section = "";
            /// <summary>A step's name; an object's own name (its path's last part).</summary>
            public string description = "";
            /// <summary>A step's description (its sheet's Description, or this project's own): for people, its tooltip and header say it.</summary>
            public string about = "";
            /// <summary>A step's own values as the plan carries them (its narration, its placard text, its sound: <c>voice</c>, <c>placard</c>, <c>sound</c>), this project's own over them; empty for an object's line.</summary>
            public readonly Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
            /// <summary>Its behaviors as plain words, comma separated (what a search and an export read).</summary>
            public string behaviors = "";
            /// <summary>A step: how many objects it acts on; an object: empty.</summary>
            public string acts = "";
            /// <summary>Every issue, a line each; empty when there is none.</summary>
            public string tooltip = "";
            /// <summary>Its behaviors: an object's, or (a step's own line) those that name no object.</summary>
            public List<Token> tokens = new List<Token>();
            /// <summary>A step's objects; empty for an object's line.</summary>
            public List<Line> rows = new List<Line>();

            /// <summary>A step's own line: a part the step itself holds (its page, its own object) was changed in the scene.</summary>
            public bool adjusted;

            /// <summary>
            /// Its Notes, for people and never built: the sheet's (a step's own and those of its rows that name no object, an
            /// object's those of the rows that act on it, <c>; </c> joined, as the Shot Manifest shows them), or this project's
            /// own over them (<see cref="Manifest.cells"/>).
            /// </summary>
            public string notes = "";

            /// <summary>
            /// The sheet's value of each cell this project writes over it (<see cref="Manifest.Cell.Fields"/>: a step's name and
            /// description, an object's node, Notes), by its field: an edit, as a behavior's is. Empty where it writes none.
            /// </summary>
            public readonly Dictionary<string, string> sheet = new Dictionary<string, string>(StringComparer.Ordinal);

            /// <summary>Whether this project writes the cell <paramref name="field"/> of it over the sheet's.</summary>
            /// <param name="field">A cell (<see cref="Manifest.Cell.Fields"/>).</param>
            public bool CellEdited(string field) => sheet.ContainsKey(field);

            /// <summary>Whether this project keeps Notes of its own for it.</summary>
            public bool NotesEdited => CellEdited(Manifest.Cell.Notes);

            /// <summary>
            /// A part the task builds once, under the Settings model (the rig; the placard panel, its behavior's): its state,
            /// switch and settings (<see cref="Token.part"/>, <see cref="Token.settings"/>); null for any other line. Never a chip.
            /// </summary>
            public Token part;

            /// <summary>Whether it is a step's own line.</summary>
            public bool IsStep => row < 0 && !task && part == null;

            /// <summary>Whether it is a once-built part, under the Settings model (<see cref="part"/>).</summary>
            public bool IsPart => part != null;

            /// <summary>Whether it is the Settings panel's model (<see cref="SettingsLine"/>).</summary>
            public bool IsTask => task;

            /// <summary>The Settings model: how many of the manifest's edits fit no row of its plan as read now (<see cref="ManifestsActions.Unfit"/>).</summary>
            public int unfit;

            /// <summary>Whether the line itself, its objects aside, holds an edit (<see cref="Token.Edited"/>, <see cref="adjusted"/>, a cell of its own (<see cref="sheet"/>), an edit that fits no row): what Rows with Edits selects.</summary>
            public bool OwnEdited => adjusted || sheet.Count > 0 || unfit > 0 || tokens.Exists(t => t.Edited);

            /// <summary>Whether it, or one of its objects, holds an edit (<see cref="OwnEdited"/>).</summary>
            public bool Edited => OwnEdited || rows.Exists(r => r.Edited);

            /// <summary>
            /// Whether nothing of it waits on anything: no words in its status (each issue gives some), nothing of it off, nor of
            /// any of its objects. An edit is no such thing: a line built as the plan says, with edits, is quiet.
            /// </summary>
            public bool Quiet
            {
                get
                {
                    if (label.Length > 0) return false;
                    foreach (Token token in tokens)
                        if (token.off) return false;
                    foreach (Line each in rows)
                        if (!each.Quiet) return false;
                    return true;
                }
            }

            /// <summary>Whether it, or one of its objects, mentions <paramref name="words"/> (in any column, any case).</summary>
            /// <param name="words">What is searched for; empty matches every line.</param>
            public bool Matches(string words)
            {
                if (string.IsNullOrEmpty(words)) return true;
                var all = new StringBuilder(string.Join(" ", step, label, section, description, behaviors, acts, target, notes));
                foreach (Token token in tokens) all.Append(' ').Append(token.text);
                if (all.ToString().IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                foreach (Line each in rows)
                    if (each.Matches(words)) return true;
                return false;
            }
        }

        /// <summary>The glyph of a severity: its shape says what its colour does. Empty for none.</summary>
        /// <param name="level">A severity (<see cref="ManifestStatus.Levels"/>).</param>
        public static string Glyph(string level)
        {
            switch (level)
            {
                case "error": return "✖";
                case "warn": return "▲";
                case "info": return "●";
                case "locked": return "■";
                case "off": return "–";
                case "valid": return "✓";
                default: return "";
            }
        }

        /// <summary>A severity's glyph in its colour, as a tooltip's rich text draws it (the table's own marks wear the style sheet's). Empty for none.</summary>
        /// <param name="level">A severity (<see cref="ManifestStatus.Levels"/>).</param>
        public static string Mark(string level) => TooltipFormat.Hl(Glyph(level), EditorLook.LevelColor(level));

        // A line led by a severity's coloured glyph, where it has one.
        static string Marked(string level, string text)
        {
            string mark = Mark(level);
            return mark.Length > 0 ? mark + " " + text : text;
        }

        /// <summary>An edit's words as a tooltip's rich text draws them: italic, in the edit colour (the Shot Manifest's redline's).</summary>
        /// <param name="text">What the edit is.</param>
        public static string EditText(string text)
            => string.IsNullOrEmpty(text) ? "" : $"<i>{TooltipFormat.Hl(text, EditorLook.LevelColor("edit"))}</i>";

        /// <summary>
        /// A behavior's name as a label, kept short: the word, then what picks it (<see cref="Named"/>): <c>press_hold</c> as
        /// <c>Press Hold</c>, <c>fade_in</c> as <c>Fade in</c> (as the Shot Manifest reads it), a block's part <c>pause</c> as
        /// <c>Button pause</c>.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        public static string BehaviorLabel(string behavior)
        {
            var (word, variant) = Named(behavior);
            return variant.Length > 0 ? word + " " + variant : word;
        }

        /// <summary>
        /// A behavior's word and what picks it, apart (a chip puts its row's label and To between them): one of a family
        /// (<see cref="ManifestBehaviors.FamilyOf"/>) its family's and how it sets it (<c>Fade</c>, <c>in</c>); a part of a block
        /// (<see cref="ManifestBehaviorAttribute.Of"/>) its block and the part in words (<c>Button</c>, <c>pause</c>); any other
        /// its name in words and nothing.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        public static (string word, string variant) Named(string behavior)
        {
            if (string.IsNullOrEmpty(behavior)) return ("", "");
            ManifestBehaviorAttribute mark = ManifestBehaviors.Mark(behavior);
            if (mark != null && !string.IsNullOrEmpty(mark.Family) && !string.IsNullOrEmpty(mark.Variant))
                return (Named(mark.Family).word, mark.Variant);
            // A part of a block (an old sheet's row, or one its block made): its block, then the part in words.
            if (mark != null && !string.IsNullOrEmpty(mark.Of)) return (Title(mark.Of), Words(behavior));
            return (Title(behavior), "");
        }

        // A name in words, each capitalised: press_hold as Press Hold.
        static string Title(string behavior)
        {
            var words = behavior.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
                words[i] = char.ToUpper(words[i][0], CultureInfo.InvariantCulture) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        /// <summary>The lines of <paramref name="plan"/>, marked by <paramref name="assessed"/> where there is one.</summary>
        /// <param name="plan">The sheet's plan; null: no lines.</param>
        /// <param name="assessed">Its assessment (<see cref="ManifestsActions.Assess(Manifest, Kernel.OpContext)"/>); null: unmarked.</param>
        /// <param name="manifest">The manifest, whose edits and switched-off behaviors show before an assessment too; null: none.</param>
        public static List<Line> Of(SheetPlan.Shape.Payload plan, ManifestAssessment assessed, Manifest manifest = null)
        {
            var lines = new List<Line>();
            if (plan == null || plan.steps == null) return lines;
            for (int s = 0; s < plan.steps.Count; s++)
            {
                var step = plan.steps[s];
                ManifestAssessment.Step entry = assessed != null && s < assessed.steps.Count ? assessed.steps[s] : null;
                var head = new Line
                {
                    step = step.id,
                    section = string.IsNullOrEmpty(step.section_title) ? step.section ?? "" : $"{step.section}: {step.section_title}",
                    description = string.IsNullOrEmpty(step.name) ? step.id : step.name,
                    about = step.description ?? "",
                };
                if (step.fields != null)
                    foreach (var pair in step.fields)
                        if (pair.Value is string value) head.fields[pair.Key] = value;
                var byTarget = new Dictionary<string, Line>(StringComparer.Ordinal);
                foreach (var (token, targets) in Tokens(step, entry, manifest))
                {
                    if (targets.Count == 0) head.tokens.Add(token);
                    foreach (string target in targets)
                    {
                        if (!byTarget.TryGetValue(target, out Line line))
                        {
                            line = new Line { step = step.id, row = head.rows.Count, target = target, description = Leaf(target) };
                            byTarget[target] = line;
                            head.rows.Add(line);
                        }
                        line.tokens.Add(Copy(token, target, manifest, step.id));
                    }
                }
                // Each behavior with values of the object's own (its settings, its row's fields), said on its chip, and those its
                // row keeps as a whole (a take's speed), which every object of it builds by, said on each of theirs.
                if (manifest != null && manifest.tunes.Count > 0)
                {
                    foreach (Token token in head.tokens) Own(token, manifest.TuneOf(step.id, "", token.behavior, token.source));
                    foreach (Line line in head.rows)
                        foreach (Token token in line.tokens)
                        {
                            Own(token, manifest.TuneOf(step.id, line.target, token.behavior, token.source));
                            if (ManifestsActions.Offered(manifest, step.id, line.target, token.behavior, token.source, wholeRow: true).Length > 0)
                                Own(token, manifest.TuneOf(step.id, "", token.behavior, token.source), "Its row's here");
                        }
                }
                Notes(head, step, manifest);
                foreach (Line line in head.rows) Mark(line);
                Mark(head);
                head.acts = head.rows.Count == 0 ? "" : head.rows.Count == 1 ? "1 object" : $"{head.rows.Count} objects";
                if (entry != null)
                {
                    // The step's own state leads its line: what its objects say is theirs, counted in its tooltip.
                    var issues = StepIssues(entry);
                    head.status = entry.Status;
                    head.label = ManifestStatus.Label(head.status);
                    head.adjusted = entry.adjusted.Count > 0;
                    var said = new List<string> { Text(issues) };
                    foreach (ManifestAdjustment each in entry.adjusted) said.Add(EditText($"Adjusted in the scene: {each.Text()}"));
                    head.tooltip = string.Join("\n", said.FindAll(t => t.Length > 0));
                }
                lines.Add(head);
            }
            return lines;
        }

        /// <summary>
        /// The Settings panel's model (no line of the table): a token each behavior the plan uses (off where the manifest turns
        /// it off everywhere, edited where it keeps values of its own for every row), and under it a line each part the plan's
        /// kits build once (<see cref="ManifestSharedPartAttribute"/>: <see cref="Line.part"/>), marked by <paramref name="assessed"/>'s
        /// shared parts (<see cref="ManifestAssessment.shared"/>): built where a held part is its, off where its switch is, to
        /// build where what the steps share waits on a build, else unmarked (nothing needs it, or the scene has its own). One
        /// that the manifest sets otherwise than its kit does carries an edit. Its own state is the shared parts': its notes,
        /// what a build would change.
        /// </summary>
        /// <param name="plan">The sheet's plan; null: an empty line.</param>
        /// <param name="assessed">Its assessment; null: unmarked.</param>
        /// <param name="manifest">The manifest, whose settings set each part; null: the kits' defaults.</param>
        public static Line SettingsLine(SheetPlan.Shape.Payload plan, ManifestAssessment assessed, Manifest manifest = null)
        {
            var line = new Line { task = true, description = TaskName(plan, manifest) };
            if (plan == null) return line;
            ManifestAssessment.Step shared = assessed?.shared;
            bool waits = shared != null && !shared.made && shared.changes.Count > 0;
            bool unplaced = assessed != null && !assessed.placed;  // a first build places the delivery and makes every part
            var names = new List<string>();
            foreach (string used in Used(plan))
            {
                string family = ManifestBehaviors.FamilyOf(used);
                var chip = new Token
                {
                    behavior = used, label = BehaviorLabel(family),
                    off = manifest != null && ManifestBehaviors.Family(used).Any(b => manifest.off.Contains(b)),
                    tuned = manifest != null && manifest.tunes.Exists(u => u != null && u.step == "" && ManifestBehaviors.FamilyOf(u.behavior) == family),
                };
                chip.offEverywhere = chip.off;
                chip.tooltip = TooltipFormat.Of(chip.label).Says(string.Join(" ", ManifestBehaviors.Family(used).Select(b => ManifestBehaviors.Mark(b)?.About ?? "").Where(a => a.Length > 0)))
                                            .Says(chip.off ? "Off for every row of this manifest." : chip.Edited ? EditText("Its own values for every row.") : "");
                line.tokens.Add(chip);
                names.Add(chip.label);
            }
            foreach (IManifestKit kit in ManifestBehaviors.Kits(plan))
                foreach (ManifestSharedPartAttribute part in ManifestBehaviors.SharedParts(kit))
                {
                    Type type = kit.Settings;
                    string switched = string.IsNullOrEmpty(part.Switch) || type == null ? null : ManifestsActions.SettingOf(manifest, type, part.Switch).value;
                    bool off = switched != null && ManifestSharedPartAttribute.IsOff(switched);
                    bool held = shared != null && part.Part != null && shared.parts.Exists(p => p != null && part.Part.IsInstanceOfType(p));
                    var token = new Token
                    {
                        behavior = part.Name, label = part.Title, part = part, settings = type, off = off,
                        status = off ? "" : held ? ManifestStatus.Valid : waits || unplaced ? ManifestStatus.Missing : "",
                    };
                    var own = new List<string>();
                    foreach (string name in type == null ? Array.Empty<string>() : part.Settings ?? Array.Empty<string>())
                    {
                        var (value, level) = ManifestsActions.SettingOf(manifest, type, name);
                        if (level == ManifestsActions.SettingLevel.Manifest) own.Add($"{Words(name)} {value}");
                    }
                    token.tuned = own.Count > 0 && !off;
                    string state = off ? "off: its settings turn it off" : held ? "built"
                                 : unplaced ? "not built: a build places the delivery and makes it where the task needs it"
                                 : waits ? "to build" : assessed == null ? "not assessed yet" : "none built: nothing needs it, or the scene has its own";
                    TooltipFormat tip = TooltipFormat.Of(Marked(token.Level, token.label))
                        .Says(token.Edited ? EditText(state) : TooltipFormat.Hl(state, EditorLook.LevelColor(token.Level)))
                        .Says(part.About);
                    if (own.Count > 0) tip.Says(EditText("This manifest's own: " + string.Join("; ", own)));
                    token.tooltip = tip;
                    // A part the task builds once: a line of its own under the Settings model, its state its status.
                    line.rows.Add(new Line
                    {
                        part = token, row = line.rows.Count, target = part.Name, description = part.Title, status = token.status,
                        label = off ? "off" : token.status == ManifestStatus.Missing ? ManifestStatus.Label(token.status) : "",
                        tooltip = token.tooltip,
                    });
                }
            line.behaviors = string.Join(", ", names);
            // An edit that fits no row is idle: no build reads it (a label the sheet renamed). Said here, where it is listed.
            line.unfit = manifest == null ? 0 : ManifestsActions.Unfit(manifest).Count;
            if (shared == null && line.unfit == 0) return line;
            line.status = shared == null ? ManifestStatus.Valid : shared.Status;
            if (line.unfit > 0 && ManifestStatus.Level(line.status) == "valid") line.status = ManifestStatus.Warned;
            line.label = line.unfit > 0 && ManifestStatus.Level(line.status) == "warn"
                ? $"{Counted.Of(line.unfit, "edit")} {(line.unfit == 1 ? "fits" : "fit")} no row" : ManifestStatus.Label(line.status);
            var said = new List<string>();
            if (line.unfit > 0)
                said.Add(Marked("warn", $"{Counted.Of(line.unfit, "edit")} this project keeps {(line.unfit == 1 ? "fits" : "fit")} no row the sheet writes now: open Settings to move or revert {(line.unfit == 1 ? "it" : "them")}."));
            if (shared == null)
            {
                line.tooltip = string.Join("\n", said);
                return line;
            }
            line.adjusted = shared.adjusted.Count > 0;
            if (waits) said.Add(Marked(ManifestStatus.Level(ManifestStatus.Missing), $"Build makes what the steps share ({Counted.Of(shared.changes.Count, "change")})."));
            foreach (string note in shared.notes) said.Add(Marked(ManifestStatus.Level(ManifestStatus.Warned), note));
            foreach (ManifestAdjustment each in shared.adjusted) said.Add(EditText($"Adjusted in the scene: {each.Text()}"));
            line.tooltip = string.Join("\n", said);
            return line;
        }

        // The behaviors the plan uses, one a family (a row's block, or the part that builds it), in the registry's order.
        static IEnumerable<string> Used(SheetPlan.Shape.Payload plan)
        {
            var families = new HashSet<string>();
            foreach (var step in plan?.steps ?? new List<SheetPlan.Shape.PlanStep>())
                foreach (var action in step.actions ?? new List<SheetPlan.Shape.PlanAction>())
                    if (action != null && !string.IsNullOrEmpty(action.behavior)) families.Add(ManifestBehaviors.FamilyOf(action.behavior));
            var seen = new HashSet<string>();
            foreach (string name in ManifestBehaviors.Names())
            {
                string family = ManifestBehaviors.FamilyOf(name);
                if (families.Contains(family) && seen.Add(family)) yield return name;
            }
        }

        /// <summary>The task's name as its line says it: its sheet's file name without its extension, else the manifest's name.</summary>
        /// <param name="plan">The sheet's plan; null: the manifest's name.</param>
        /// <param name="manifest">The manifest; null: "Task".</param>
        public static string TaskName(SheetPlan.Shape.Payload plan, Manifest manifest = null)
        {
            string sheet = plan?.source?.sheet;
            if (!string.IsNullOrEmpty(sheet)) return System.IO.Path.GetFileNameWithoutExtension(sheet);
            return manifest != null ? manifest.name : "Task";
        }

        // The Notes of a step's line and its objects': the step's own (and its rows' that name no object), each object's those
        // of the rows that act on it, in the sheet's order; this project's own over either. Then the other cells this project
        // writes (Manifest.cells): a step's name (the plan already says it) and description, an object's node (the plan already
        // acts on it), each with the sheet's value beside it.
        static void Notes(Line head, SheetPlan.Shape.PlanStep step, Manifest manifest)
        {
            Cells(head, step, manifest);
            head.notes = step.notes ?? "";
            for (int i = 0; step.actions != null && i < step.actions.Count; i++)
            {
                var action = step.actions[i];
                if (string.IsNullOrEmpty(action.notes) || action.targets == null) continue;
                foreach (Line line in head.rows)
                    if (action.targets.Contains(line.target)) line.notes = line.notes.Length == 0 ? action.notes : line.notes + "; " + action.notes;
            }
            if (manifest == null || manifest.cells.Count == 0) return;
            var lines = new List<Line> { head };
            lines.AddRange(head.rows);
            foreach (Line line in lines)
            {
                string own = manifest.CellOf(head.step, line.IsStep ? "" : line.target, Manifest.Cell.Notes);  // kept by its node, as its edits are
                if (own == null) continue;
                line.sheet[Manifest.Cell.Notes] = line.notes;
                line.notes = own;
            }
        }

        // A step's name and description, and each object's node, where this project writes its own: the sheet's beside it.
        static void Cells(Line head, SheetPlan.Shape.PlanStep step, Manifest manifest)
        {
            if (manifest == null || manifest.cells.Count == 0) return;
            SheetPlan.Shape.PlanStep written = null;
            bool read = false;
            SheetPlan.Shape.PlanStep Sheet()  // the step as the sheet writes it: the plan here carries the edits
            {
                if (!read) written = ManifestsActions.SheetPlanOf(manifest, out _)?.steps?.FirstOrDefault(s => s?.id == step.id);
                read = true;
                return written;
            }
            if (manifest.CellOf(step.id, "", Manifest.Cell.Name) != null)
                head.sheet[Manifest.Cell.Name] = Sheet() == null ? "" : string.IsNullOrEmpty(Sheet().name) ? step.id : Sheet().name;
            if (manifest.CellOf(step.id, "", Manifest.Cell.Placard) != null)
                head.sheet[Manifest.Cell.Placard] = Sheet()?.fields != null && Sheet().fields.TryGetValue(Manifest.Cell.Placard, out object page) ? page as string ?? "" : "";
            string about = manifest.CellOf(step.id, "", Manifest.Cell.Description);
            if (about != null)
            {
                head.sheet[Manifest.Cell.Description] = head.about;
                head.about = about;
            }
            foreach (Manifest.Cell cell in manifest.cells)
            {
                if (cell == null || cell.step != step.id || cell.Field != Manifest.Cell.Object || string.IsNullOrEmpty(cell.text)) continue;
                Line line = head.rows.Find(r => r.target == cell.text);
                if (line != null) line.sheet[Manifest.Cell.Object] = cell.target;
            }
        }

        /// <summary>The object of <paramref name="line"/> as the sheet's rows name it: its node's path, or the sheet's where this project re-bound it; empty for a step's own line.</summary>
        /// <param name="line">A line of the table.</param>
        public static string SheetTarget(Line line)
            => line == null || line.IsStep ? "" : line.sheet.TryGetValue(Manifest.Cell.Object, out string sheet) ? sheet : line.target;

        /// <summary>What a cell of <paramref name="line"/> says on a hover: its value, and where this project writes its own, the sheet's in the edit colour.</summary>
        /// <param name="line">A line of the table.</param>
        /// <param name="field">The cell (<see cref="Manifest.Cell.Fields"/>).</param>
        /// <param name="value">Its value as the line shows it.</param>
        public static string CellTooltip(Line line, string field, string value)
        {
            if (line == null) return "";
            if (!line.sheet.TryGetValue(field, out string was)) return value ?? "";
            string sheet = EditText($"Sheet: {(string.IsNullOrEmpty(was) ? "(empty)" : was.Replace("|", " > "))}");
            return string.IsNullOrEmpty(value) ? sheet : value + "\n" + sheet;
        }

        /// <summary>What the Notes of <paramref name="line"/> say on a hover: the Notes, and where this project keeps its own, the sheet's in the edit colour.</summary>
        /// <param name="line">A line of the table.</param>
        public static string NotesTooltip(Line line) => CellTooltip(line, Manifest.Cell.Notes, line?.notes);

        // Each behavior of a step with the objects it names: the rows a build builds (the sheet's, then this
        // project's own), and the sheet's rows this project turned off. Before an assessment: the sheet's rows.
        static IEnumerable<(Token token, List<string> targets)> Tokens(SheetPlan.Shape.PlanStep step, ManifestAssessment.Step entry, Manifest manifest)
        {
            if (entry == null)
            {
                for (int i = 0; step.actions != null && i < step.actions.Count; i++)
                {
                    var action = step.actions[i];
                    bool off = manifest != null && manifest.IsOff(action.behavior);
                    var token = new Token
                    {
                        behavior = action.behavior, label = BehaviorLabel(action.behavior), text = action.text ?? "", source = i,
                        off = off, offEverywhere = off,
                    };
                    Say(token, action);
                    token.tooltip = Tooltip(token, new List<(string, string)>());  // a step's own chip says as much as an object's
                    yield return (token, action.targets ?? new List<string>());
                }
                for (int i = 0; manifest != null && i < manifest.edits.Count; i++)
                {
                    Manifest.Edit edit = manifest.edits[i];
                    if (edit == null || !edit.add || edit.step != step.id) continue;
                    bool off = manifest.IsOff(edit.behavior);
                    var added = new Token
                    {
                        behavior = edit.behavior, label = BehaviorLabel(edit.behavior), added = true, off = off, offEverywhere = off,
                    };
                    Say(added, ManifestsActions.Added(manifest, edit));  // as a sheet's row of it says itself: the child it is
                    added.tooltip = Tooltip(added, new List<(string, string)>());
                    yield return (added, string.IsNullOrEmpty(edit.target) ? new List<string>() : new List<string> { edit.target });
                }
                yield break;
            }
            // In the sheet's order, the rows left out among those built.
            var all = new List<(int order, ManifestAssessment.Row row, int at)>();
            for (int i = 0; i < entry.rows.Count; i++) all.Add((entry.rows[i].source < 0 ? int.MaxValue : entry.rows[i].source, entry.rows[i], i));
            foreach (ManifestAssessment.Row row in entry.off) all.Add((row.source, row, -1));
            all.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.at.CompareTo(b.at));
            foreach (var (_, row, at) in all)
            {
                var token = new Token
                {
                    behavior = row.behavior, label = BehaviorLabel(row.behavior), text = row.text ?? "", row = at, source = row.source,
                    off = row.off, added = row.added, status = row.Status,
                    offEverywhere = row.off && manifest != null && manifest.IsOff(row.behavior),
                };
                // The sheet's row says itself (its chip, where a block's part builds it); a row its block made beside it (a ring,
                // the pad an answer brings, a span's end) says its part, as it is set.
                bool sheets = row.source >= 0 && !row.derived && step.actions != null && row.source < step.actions.Count;
                if (sheets && (string.IsNullOrEmpty(row.part) || !string.IsNullOrEmpty(row.action?.chip)))
                    Say(token, step.actions[row.source]);
                else if (row.added && !string.IsNullOrEmpty(row.action?.chip))
                    Say(token, row.action);  // a block's row added here says itself as a sheet's row of it does (ManifestsActions.Added)
                else if (!string.IsNullOrEmpty(row.part) && row.part != row.behavior)
                {
                    string set = Variant(row.part, row.action?.settings, null);
                    token.variant = set.Length > 0 ? set : Words(row.part);
                }
                token.tooltip = Tooltip(token, RowIssues(row), row.adjusted.ConvertAll(each => $"Adjusted in the scene: {each.Text()}"));
                yield return (token, row.targets);
                // The objects the delivery's own build made it on, where it builds the rest: they stand on their lines,
                // as the delivery's.
                if (row.state != ManifestAssessment.State.Upstream && row.upstream.Count > 0)
                {
                    var delivered = new Token
                    {
                        behavior = row.behavior, label = token.label, text = token.text, row = at, source = row.source, status = ManifestStatus.Upstream,
                        detail = token.detail, fields = token.fields, variant = token.variant, sheetRow = token.sheetRow,
                    };
                    delivered.tooltip = Tooltip(delivered, new List<(string, string)>());
                    yield return (delivered, row.upstream);
                }
                // The objects an edit left this row out for: it stands on their lines, off.
                if (row.off || row.dropped.Count == 0) continue;
                var dropped = new Token
                {
                    behavior = row.behavior, label = token.label, text = token.text, row = -1, source = row.source, off = true, status = ManifestStatus.Off,
                    detail = token.detail, fields = token.fields, variant = token.variant, sheetRow = token.sheetRow,
                };
                dropped.tooltip = Tooltip(dropped, new List<(string, string)>());
                yield return (dropped, row.dropped);
            }
        }

        // A token as it stands on one object's line: off there where the manifest takes it from that object
        // (an assessment lists those objects apart; before one, the sheet's row still names them).
        static Token Copy(Token token, string target, Manifest manifest, string step)
        {
            var own = new Token
            {
                behavior = token.behavior, label = token.label, status = token.status, text = token.text, tooltip = token.tooltip, row = token.row,
                source = token.source, off = token.off, added = token.added, offEverywhere = token.offEverywhere,
                detail = token.detail, fields = token.fields, tuned = token.tuned, variant = token.variant, sheetRow = token.sheetRow,
            };
            Manifest.Edit edit = manifest != null && !own.off && !own.added ? manifest.EditOf(step, target, own.behavior, own.source) : null;
            if (edit != null && !edit.add)
            {
                own.off = true;
                own.tooltip = "";
            }
            if (own.tooltip.Length == 0) own.tooltip = Tooltip(own, new List<(string, string)>());
            return own;
        }

        // What a behavior says on a hover (Core.TooltipFormat): its glyph and name, its state in its colour, its issues each
        // led by its own glyph, what it does; then the sheet's words and the fields its row gives it.
        static string Tooltip(Token token, List<(string status, string text)> issues, List<string> edits = null)
        {
            string level = token.Level;
            string name = token.label + (token.detail.Length > 0 ? " " + token.detail : "") + (token.variant.Length > 0 ? " · " + token.variant : "");
            string state = token.off ? (token.offEverywhere ? "off for every row: the window's menu" : "off for this object")
                         : token.added ? "added in this project"
                         : ManifestStatus.Label(token.status);
            TooltipFormat tip = TooltipFormat.Of(Marked(level, name))
                .Says(token.Edited ? EditText(state) : TooltipFormat.Hl(state, EditorLook.LevelColor(level)));
            foreach (var (code, said) in issues) tip.Says(Marked(ManifestStatus.Level(code), said));
            foreach (string edit in edits ?? new List<string>()) tip.Says(EditText(edit));
            tip.Says(ManifestBehaviors.Mark(token.behavior)?.About);
            if (!token.added) tip.Row("Sheet", token.text);
            foreach (string field in token.fields.Split('\n'))
            {
                int colon = field.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0) tip.Row(field.Substring(0, colon), field.Substring(colon + 2));
            }
            return tip;
        }

        // What token says of the sheet's row action: its fields, and beside its word either the row's chip, which says the row
        // whole, or (a row with none: an old sentence sheet's) what its builder's ChipFields and suffix settings say.
        static void Say(Token token, SheetPlan.Shape.PlanAction action)
        {
            (token.detail, token.fields) = Fields(action);
            string chipped = Chipped(action?.behavior, action?.chip);
            if (chipped != null) token.detail = "";
            token.variant = chipped ?? Variant(action.behavior, action.settings, null);
            token.sheetRow = action;
        }

        // What the sheet's row is beyond its block, as pythontk's chip says it (the plan's chip: "Use hold" is "hold", "Button
        // 'YES' → B05" is "'YES' → B05"): the child its settings make, its label and where it goes; empty where the row says
        // nothing beyond its block, null where it carries no chip (an old sentence sheet's).
        static string Chipped(string behavior, string chip)
        {
            if (chip == null) chip = "";
            string block = BehaviorLabel(behavior ?? "");
            if (chip.Length == 0 || block.Length == 0) return null;
            return chip.StartsWith(block, StringComparison.OrdinalIgnoreCase) ? chip.Substring(block.Length).Trim() : chip;
        }

        // How a behavior is set, in words, for its chip: each of its suffix settings (ManifestBehaviorAttribute.Suffix)
        // that the object's own values (tune) or else its row (row) set ("HoldToPlay": "hold to play"); was: the row's.
        static string Variant(string behavior, IDictionary<string, object> row, Manifest.Tune tune, string was = "")
        {
            string[] names = ManifestBehaviors.Mark(behavior)?.Suffix;
            if (names == null) return was;
            var said = new List<string>();
            string Value(string name)
            {
                string value = tune?.Get(name);
                if (value == null && row != null && row.TryGetValue(name, out object set)) value = Convert.ToString(set, CultureInfo.InvariantCulture);
                return value;
            }
            foreach (string name in names)
            {
                string value = Value(name);
                if (string.IsNullOrEmpty(value)) continue;
                // The sheet's own keywords for it (hold, @start, end), a {setting} filled from the row; else its value in words.
                said.Add(Words(value));
            }
            return said.Count > 0 ? string.Join(" ", said) : tune != null ? was : "";
        }

        // A token the object (or its row: whose) has values of its own for: so marked, and its tooltip says them.
        static void Own(Token token, Manifest.Tune tune, string whose = "Its own here")
        {
            if (tune == null || tune.Empty || token.off) return;
            token.tuned = true;
            // A row given its own take, label or To: its chip says the row as it builds (ManifestsActions.ChipOf).
            if (token.sheetRow != null && tune.fields.Count > 0)
                token.variant = Chipped(token.sheetRow.behavior, ManifestsActions.ChipOf(token.sheetRow, tune)) ?? token.variant;
            token.variant = Variant(token.behavior, null, tune, token.variant);
            var said = new List<string>();
            foreach (Manifest.Value value in tune.values)
                if (value != null) said.Add($"{Words(value.name)} {value.value}");
            ManifestBehaviorAttribute mark = ManifestBehaviors.Mark(token.behavior);
            foreach (Manifest.Value value in tune.fields)
                if (value != null) said.Add($"{(mark != null ? mark.FieldLabel(value.name) : ManifestBehaviorAttribute.DefaultLabel(value.name)).ToLowerInvariant()} {value.value}");
            token.tooltip += "\n" + EditText($"{whose}: " + string.Join("; ", said));
        }

        // A setting's name, a choice or a builder's ("HoldToPlay", "number_pad") in plain lower-case words ("hold to play", "number pad").
        static string Words(string name) => ObjectNames.NicifyVariableName((name ?? "").Replace('_', ' ')).ToLowerInvariant();

        // What the sheet's row gives its behavior, a "Label: value" line a field (the contract's take and jump, then the row's
        // own fields, each labelled as its behavior says: ManifestBehaviorAttribute.FieldLabel), and what its chip says beside
        // its name to tell it from its behavior's other rows (ManifestBehaviorAttribute.ChipFields).
        static (string detail, string fields) Fields(SheetPlan.Shape.PlanAction action)
        {
            if (action == null) return ("", "");
            ManifestBehaviorAttribute mark = ManifestBehaviors.Mark(action);
            var names = new List<string>(SheetPlan.DeclaredFields);
            if (action.fields != null) names.AddRange(action.fields.Keys);
            var lines = new List<string>();
            foreach (string name in names)
            {
                string value = Shown(action, name, mark);
                if (value.Length > 0) lines.Add((mark != null ? mark.FieldLabel(name) : ManifestBehaviorAttribute.DefaultLabel(name)) + ": " + value);
            }
            var chip = new List<string>();
            foreach (string template in mark?.ChipFields ?? Array.Empty<string>())
            {
                bool any = false;
                string said = Regex.Replace(template ?? "", @"\{(\w+)\}", hole =>
                {
                    string value = Shown(action, hole.Groups[1].Value, mark);
                    any |= value.Length > 0;
                    return value;
                });
                if (any) chip.Add(said);
            }
            return (string.Join(" ", chip), string.Join("\n", lines));
        }

        // A row's field as the manifest shows it: its values joined, a node field's each by its node's own name; empty for none.
        static string Shown(SheetPlan.Shape.PlanAction action, string name, ManifestBehaviorAttribute mark)
        {
            List<string> values = action.FieldValues(name);
            if (values == null) return "";
            if (mark != null && mark.NamesNode(name)) values = values.ConvertAll(Leaf);
            values.RemoveAll(string.IsNullOrEmpty);
            return string.Join(", ", values);
        }

        // A line's own words from its behaviors: their names, the worst status among them, and what each says.
        static void Mark(Line line)
        {
            var names = new List<string>();
            var statuses = new List<string>();
            var said = new StringBuilder();
            foreach (Token token in line.tokens)
            {
                names.Add(token.detail.Length > 0 ? token.label + " " + token.detail : token.label);
                if (!token.off && token.status.Length > 0) statuses.Add(token.status);
                bool speaks = token.off || token.Edited || (token.status.Length > 0 && token.status != ManifestStatus.Valid);
                if (!speaks || token.tooltip.Length == 0) continue;
                if (said.Length > 0) said.Append("\n\n");  // a behavior's tooltip has parts of its own: a blank line between two
                said.Append(token.tooltip);
            }
            line.behaviors = string.Join(", ", names);
            if (line.IsStep) return;  // a step's own line is marked by its step's state
            // Every behavior it has turned off: the object's line says so, where one still on speaks for it otherwise.
            bool allOff = line.tokens.Count > 0 && line.tokens.TrueForAll(k => k.off);
            line.status = statuses.Count > 0 ? ManifestStatus.Worst(statuses) : allOff ? ManifestStatus.Off : "";
            line.label = ManifestStatus.Label(line.status);
            line.tooltip = said.ToString();
        }

        static string Text(List<(string status, string text)> issues)
        {
            var text = new StringBuilder();
            foreach (var (code, said) in issues)
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(Marked(ManifestStatus.Level(code), said));
            }
            return text.ToString();
        }

        /// <summary>A row's issues, each with its status: what its tooltip lists and its detail shows.</summary>
        /// <param name="row">An assessed row.</param>
        public static List<(string status, string text)> RowIssues(ManifestAssessment.Row row)
        {
            var issues = new List<(string, string)>();
            string status = row.Status;
            if (row.off) return issues;
            if (row.state == ManifestAssessment.State.Unsupported)
                issues.Add((status, $"'{row.behavior}': {ManifestStatus.Help(status)}"));
            foreach (string problem in row.problems) issues.Add((status, problem));
            foreach (string warning in row.warnings) issues.Add((ManifestStatus.Warned, warning));
            foreach (string note in row.notes) issues.Add((ManifestStatus.Warned, note));
            if (status == ManifestStatus.Missing || status == ManifestStatus.Update || status == ManifestStatus.Locked)
                issues.Add((status, ManifestStatus.Help(status)));
            return issues;
        }

        /// <summary>A step's issues: its own (locked, its own parts to build), then each of its rows that has something to say.</summary>
        /// <param name="step">An assessed step.</param>
        public static List<(string status, string text)> StepIssues(ManifestAssessment.Step step)
        {
            var issues = new List<(string, string)>();
            if (step.locked) issues.Add((ManifestStatus.Locked, ManifestStatus.Help(ManifestStatus.Locked)));
            else if (!step.made && step.changes.Count > 0)
                issues.Add((ManifestStatus.Missing, $"Build makes the step's own parts ({Counted.Of(step.changes.Count, "change")})."));
            foreach (string note in step.notes) issues.Add((ManifestStatus.Warned, note));
            foreach (ManifestAssessment.Row row in step.rows)
            {
                string status = row.Status;
                if (status == ManifestStatus.Valid || status == ManifestStatus.Locked || ManifestStatus.IsEdit(status)) continue;
                string label = ManifestStatus.Label(status);
                issues.Add((status, $"{Short(row.text)}: {label}"));
            }
            return issues;
        }

        /// <summary>
        /// What waits on the sheet's or the delivery's owner, as a note to send them (Markdown): each row of
        /// the sheet that cannot be built with why, each warning, the sheet's own issues, and where this
        /// project builds otherwise than the sheet says (a row it added among them). Empty when there is nothing to send.
        /// </summary>
        /// <param name="plan">The sheet's plan.</param>
        /// <param name="assessed">Its assessment.</param>
        /// <param name="manifest">The manifest, whose edits are listed; null: none.</param>
        public static string IssuesReport(SheetPlan.Shape.Payload plan, ManifestAssessment assessed, Manifest manifest = null)
        {
            if (plan == null || assessed == null) return "";
            var text = new StringBuilder();
            foreach (string issue in assessed.planIssues) text.Append("- ").Append(issue).Append('\n');
            foreach (ManifestAssessment.Step step in assessed.steps)
                foreach (ManifestAssessment.Row row in step.rows)
                {
                    if (row.added) continue;  // the project's own row: said under what it builds otherwise
                    string status = row.Status;
                    bool waits = ManifestStatus.NeedsYou(status);
                    if (!waits && row.warnings.Count + row.notes.Count == 0) continue;
                    text.Append("- **").Append(step.id).Append("** row ").Append(row.source + 1).Append(" (").Append(BehaviorLabel(row.behavior))
                        .Append("): \"").Append(row.text).Append("\"\n");
                    foreach (var (_, said) in RowIssues(row))
                        if (said != ManifestStatus.Help(status) || waits) text.Append("  - ").Append(said).Append('\n');
                }
            if (manifest != null && (manifest.off.Count > 0 || manifest.edits.Count > 0))
            {
                text.Append("\n## Built otherwise than the sheet says\n\n");
                foreach (string behavior in manifest.off) text.Append("- ").Append(BehaviorLabel(behavior)).Append(": off for every row\n");
                foreach (Manifest.Edit edit in manifest.edits)
                    if (edit != null)
                        text.Append("- **").Append(edit.step).Append("** ").Append(Leaf(edit.target)).Append(": ").Append(BehaviorLabel(edit.behavior))
                            .Append(edit.add ? " added\n" : " left out\n");
            }
            List<Manifest.Entry> unfit = manifest == null ? new List<Manifest.Entry>() : ManifestsActions.Unfit(manifest);
            if (unfit.Count > 0)
            {
                text.Append("\n## Edits that fit no row\n\n");
                foreach (Manifest.Entry each in unfit)
                    text.Append("- **").Append(each.step).Append("** ").Append(string.IsNullOrEmpty(each.target) ? "the step" : Leaf(each.target)).Append(": ")
                        .Append(BehaviorLabel(each.behavior)).Append(string.IsNullOrEmpty(each.key) ? "" : $" '{each.key.Replace("\n", ", ")}'")
                        .Append(": the sheet writes no such row now\n");
            }
            if (manifest != null && manifest.cells.Count > 0)
            {
                text.Append("\n## Cells written here\n\n");
                foreach (Manifest.Cell cell in manifest.cells)
                    if (cell != null)
                        text.Append("- **").Append(cell.step).Append("** ").Append(cell.target.Length == 0 ? "the step" : Leaf(cell.target))
                            .Append(cell.Field == Manifest.Cell.Object ? ": acts on " : $" {cell.Field}: ")
                            .Append('"').Append(cell.text).Append("\"\n");
            }
            if (text.Length == 0) return "";
            string sheet = plan.source != null ? plan.source.sheet : "";
            return $"# Manifest issues{(string.IsNullOrEmpty(sheet) ? "" : $": {sheet}")}\n\n{text}";
        }

        /// <summary>
        /// <paramref name="text"/> with each quoted value longer than <paramref name="length"/> characters cut to that many,
        /// an ellipsis closing it: a chip's label ('The terminal board lights are not blinking') kept to a glance, the whole
        /// in its tooltip.
        /// </summary>
        /// <param name="text">A chip's words.</param>
        /// <param name="length">The most characters a quoted value keeps; 0 or less: every one.</param>
        public static string Clip(string text, int length)
        {
            if (string.IsNullOrEmpty(text) || length <= 0) return text ?? "";
            // A label ends at a quote a space, an arrow, a comma or the end follows: an apostrophe inside it (don't) does not end it.
            return Regex.Replace(text, "'(.*?)'(?=\\s|→|,|$)", m => m.Groups[1].Value.Length <= length ? m.Value
                                                            : "'" + m.Groups[1].Value.Substring(0, Math.Max(1, length - 1)).TrimEnd() + "…'");
        }

        /// <summary>A node's own name: its path's last part.</summary>
        /// <param name="path">A node's path in the delivery, as the sheet's rows name it.</param>
        public static string Leaf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int cut = path.LastIndexOf('|');
            return cut < 0 ? path : path.Substring(cut + 1);
        }

        static string Short(string text)
            => string.IsNullOrEmpty(text) ? "" : text.Length <= 60 ? text : text.Substring(0, 57) + "...";
    }
}
