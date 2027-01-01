using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.Placement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Tools.Manifests
{
    // The detail pane as an inspector (revision 7): the selected line shown as Unity's Inspector shows a GameObject, its header (a
    // step's ID, name, where it goes, its lock and Notes; an object's path, Select and Notes) over a component each behavior (a
    // foldout, a tick that turns it off here, its state, its menu), whose values stand at the line's level of one chain (the kit's,
    // the task's, every row's, the row's, the object's): a value set at this level carries the edit color's bar, as Unity bars a
    // prefab override, and its menu reverts it to the level below or applies it to the row or every row. Several lines selected
    // show the components they share, edited together.
    public sealed partial class ManifestWindow
    {
        // The working copies the shown components edit (one line's settings over the levels below it), destroyed with them.
        readonly List<ScriptableObject> _copies = new List<ScriptableObject>();
        // What each shown component says of its state, set again in place by a refresh that keeps the detail.
        readonly List<Action> _restaters = new List<Action>();
        // What a shown component may have changed and not kept yet (whether it has, and its keep): kept before the detail goes.
        readonly List<(Func<bool> changed, Action keep)> _pending = new List<(Func<bool>, Action)>();
        // The window is going (closed, or its domain reloading): what was typed is kept, and nothing is assessed for it.
        bool _closing;
        // The component a chip's click asked for (ComponentKey): opened and scrolled to as it shows.
        string _focus = "";
        // The one component a chip's click shows of its line (ComponentKey), until a line is chosen; empty: every component.
        string _only = "";
        // Focus is choosing the chip's line: the selection that follows keeps the one component.
        bool _focusing;
        // A refresh is rebuilding the table: its selection events are its own.
        bool _refreshing;
        // The behavior whose Settings card was asked for: marked and scrolled to as it shows.
        string _focusEvery = "";
        // The detail shows the Settings panel (SettingsOpen), whatever the table's selection.
        bool _settingsOpen;
        // Components a person closed or opened, by their key, kept across refreshes (a row its step makes starts closed).
        readonly Dictionary<string, bool> _open = new Dictionary<string, bool>();

        // How long a pause in changing a value is, in milliseconds, before it is kept (an assessment each time).
        const long KeepDelay = 400;

        void ShowDetail()
        {
            if (_detail == null) return;
            if (_plan == null) _settingsOpen = false;
            List<ManifestLines.Line> chosen = _plan == null ? new List<ManifestLines.Line>() : Chosen();
            // A detail binds fields: made again only where what it shows changed, so a field being typed in keeps its focus
            // through the assessments its edits start; a state that changed is said again in place.
            string shown = DetailKey(chosen);
            if (shown.Length > 0 && shown == _detailShown)
            {
                foreach (Action restate in _restaters.ToList()) restate();
                return;
            }
            _detailShown = shown;
            ClearDetail();
            if (_plan == null)
            {
                if (_manifest != null) Unread();
                return;
            }
            if (_settingsOpen && _task != null)
            {
                SettingsDetail(_task);
                return;
            }
            if (chosen.Count == 0)
            {
                Overview();
                return;
            }
            LineDetail(chosen);
        }

        // The detail emptied: what its components changed and did not keep yet is kept first (once this refresh is done), and
        // their working copies go after it.
        void ClearDetail()
        {
            _detail.Clear();
            _restaters.Clear();
            List<Action> pending = _pending.Where(p => p.changed()).Select(p => p.keep).ToList();
            var copies = _copies.ToList();
            _pending.Clear();
            _copies.Clear();
            void Drop()
            {
                foreach (ScriptableObject copy in copies)
                    if (copy != null) DestroyImmediate(copy);
            }
            if (pending.Count == 0)
            {
                Drop();
                return;
            }
            EditorApplication.delayCall += () =>
            {
                foreach (Action keep in pending) keep();
                Drop();
            };
        }

        // What a selected line's detail shows, as a key: the lines, each behavior's row and switch, what is said of each, the
        // step's lock and the Notes. A value set, a state that changed with it (to update), changes none of it.
        string DetailKey(List<ManifestLines.Line> chosen)
        {
            if (_plan == null) return _manifest == null ? "" : "unread|" + _manifest.GetEntityId().ToString();  // its own fields, bound
            if (_settingsOpen && _task != null) return SettingsShown(_task);
            if (chosen.Count == 0 || _manifest == null) return "";
            var key = new StringBuilder().Append(_manifest.GetEntityId().ToString()).Append('|').Append(_only);
            foreach (ManifestLines.Line line in chosen)
            {
                key.Append('\n').Append(line.step).Append('|').Append(line.target).Append('|').Append(line.notes).Append('|').Append(line.description)
                   .Append('|').Append(line.about).Append('|').Append(string.Join(",", line.sheet.Keys)).Append('|')
                   .Append(_manifest.locked.Contains(line.step));
                ManifestAssessment.Step step = _assessed?.Find(line.step);
                if (line.IsStep && step != null) key.Append('|').Append(step.notes.Count).Append(step.parts.Count);
                foreach (ManifestLines.Token token in line.tokens)
                {
                    key.Append(';').Append(ComponentKey(line, token)).Append(token.off).Append(token.row);
                    ManifestAssessment.Row row = RowOf(line, token);
                    if (row != null) key.Append(':').Append(row.problems.Count + row.warnings.Count + row.notes.Count).Append('/').Append(row.parts.Count);
                }
            }
            return key.ToString();
        }

        // A component's key: its line and its row (its behavior, its place in the sheet, or added here).
        static string ComponentKey(ManifestLines.Line line, ManifestLines.Token token)
            => $"{line.step}|{line.target}|{token.behavior}|{token.source}|{token.added}";

        // The object a line's rows name; empty for a step's own.
        static string Target(ManifestLines.Line line) => line.IsStep ? "" : line.target;

        // Which of its step's rows of the sheet a token is; -1 for one added here.
        static int RowIndex(ManifestLines.Token token) => token.added ? -1 : token.source;

        // The assessed row a token stands for; null before an assessment, or for one that is off.
        ManifestAssessment.Row RowOf(ManifestLines.Line line, ManifestLines.Token token)
        {
            ManifestAssessment.Step step = _assessed?.Find(line.step);
            return step != null && token.row >= 0 && token.row < step.rows.Count ? step.rows[token.row] : null;
        }

        // A line as the table shows it now (a refresh makes it anew); null: no more of it.
        ManifestLines.Line Current(ManifestLines.Line was)
        {
            ManifestLines.Line step = _lines.FirstOrDefault(l => l.step == was.step);
            return step == null || was.IsStep ? step : step.rows.FirstOrDefault(r => r.target == was.target);
        }

        // The line and token as the table shows them now: the same line, the same row.
        (ManifestLines.Line line, ManifestLines.Token token) Current((ManifestLines.Line line, ManifestLines.Token token) was)
        {
            ManifestLines.Line line = Current(was.line);
            ManifestLines.Token token = line?.tokens.FirstOrDefault(t => t.behavior == was.token.behavior && t.source == was.token.source && t.added == was.token.added);
            return (line, token);
        }

        /// <summary>
        /// Select <paramref name="line"/> and show its component of <paramref name="token"/> alone, open, under the line's header
        /// (a chip's click: that behavior is the one wanted). Choosing a line (a click on it, the keys) shows its every component
        /// again.
        /// </summary>
        /// <param name="line">A line of the table.</param>
        /// <param name="token">One of its behaviors.</param>
        public void Focus(ManifestLines.Line line, ManifestLines.Token token)
        {
            if (_tree == null || line == null) return;
            _focus = token == null ? "" : ComponentKey(line, token);
            _only = _focus;
            _settingsOpen = false;  // a line's component: the line again
            ShowSettingsButton();
            if (_focus.Length > 0) _open[_focus] = true;
            _detailShown = "";  // made again: the component opened and scrolled to
            if (_ids.TryGetValue(line, out int id))
            {
                _focusing = true;
                try
                {
                    _tree.SetSelectionById(id);
                }
                finally
                {
                    _focusing = false;
                }
                _tree.ScrollToItemById(id);
            }
            ShowDetail();
        }

        // A line chosen in the table (a click, the keys; not a chip's Focus): its every component again.
        void OnLinesChosen()
        {
            if (_refreshing) return;  // a refresh's own rebuild: it shows the detail itself
            if (!_focusing) _only = "";
            if (_settingsOpen && Chosen().Count > 0)  // a line chosen: that line again, Settings closed
            {
                _settingsOpen = false;
                ShowSettingsButton();
            }
            ShowDetail();
        }

        // A click on a line already chosen, past its chips: its every component again (no selection change says so).
        void OnTablePointerDown(PointerDownEvent e)
        {
            if (e.button != 0 || _only.Length == 0) return;
            if (e.target is VisualElement hit && hit.ClassListContains("manifest-chip")) return;  // a chip: its own Focus
            _only = "";
            _tree.schedule.Execute(ShowDetail);  // after the selection the click makes, if any (then nothing is made twice)
        }

        /// <summary>Select <paramref name="lines"/> in the table (as shown now), edited together in the detail.</summary>
        /// <param name="lines">Lines the table shows.</param>
        internal void ChooseLines(IEnumerable<ManifestLines.Line> lines)
        {
            if (_tree == null) return;
            List<ManifestLines.Line> chosen = lines.Where(l => l != null && _ids.ContainsKey(l)).ToList();
            _tree.SetSelectionById(chosen.Select(l => _ids[l]).ToList());
        }

        // -- a line: its header, its components, Add Behavior ----------------------------------------------

        // The selected lines of one kind (steps, or objects; the first's): one line's header and every component, or the
        // components several share, each value set on all of them.
        void LineDetail(List<ManifestLines.Line> chosen)
        {
            ManifestLines.Line line = chosen[0];
            List<ManifestLines.Line> lines = chosen.Where(l => l.IsStep == line.IsStep).ToList();
            var components = Shared(lines);
            // A behavior a component, its rows the entries of it (one line's: several rows of one behavior, as C10's answers).
            var behaviors = new List<List<List<(ManifestLines.Line line, ManifestLines.Token token)>>>();
            foreach (var pairs in components)
            {
                var same = lines.Count == 1 ? behaviors.Find(b => b[0][0].token.behavior == pairs[0].token.behavior) : null;
                if (same == null) behaviors.Add(same = new List<List<(ManifestLines.Line, ManifestLines.Token)>>());
                same.Add(pairs);
            }
            // A chip's click: its one behavior's component, and a way back to the line's every one.
            var only = lines.Count == 1 && _only.Length > 0 ? behaviors.Find(b => b.Exists(p => ComponentKey(p[0].line, p[0].token) == _only)) : null;
            // A chip's click: its behavior alone, under a line naming it (no header: the line's cells are its own detail's),
            // and a way back to the whole line.
            if (only != null)
            {
                Breadcrumb(line, only[0][0].token);
                Behavior(only);
                var all = new Button(() =>
                {
                    _only = "";
                    ShowDetail();
                })
                {
                    name = "show-all", text = behaviors.Count > 1 ? $"Show All {behaviors.Count} Behaviors" : "Show the Whole Line",
                    tooltip = "The whole line: its cells, every behavior, Add Behavior and the step's own parts.",
                };
                all.AddToClassList("manifest-detail__add");
                _detail.Add(all);
                return;
            }
            LineHeader(line, lines);
            foreach (var each in behaviors) Behavior(each);
            if (lines.Count > 1) return;
            if (_manifest != null)
            {
                var adds = Row();
                var add = new Button { name = "add-behavior", text = "Add Behavior", tooltip = "Give this line a behavior the sheet does not: the + list." };
                add.clicked += () => ShowUnder(AddMenu(line), add);
                add.AddToClassList("manifest-detail__add");
                adds.Add(add);
                if (line.IsStep)
                {
                    var obj = new Button { name = "add-object", text = "Add Object",
                                           tooltip = "Give this step an object the sheet does not: the node selected in the scene, then its first behavior. Kept here as an edit (a row added here)." };
                    obj.clicked += () => AddObjectMenu(line, obj);
                    obj.AddToClassList("manifest-detail__add");
                    adds.Add(obj);
                }
                _detail.Add(adds);
            }
            if (!line.IsStep) return;
            ManifestAssessment.Step step = _assessed?.Find(line.step);
            IReadOnlyList<Object> parts = Parts(line);
            if (parts.Count > 0) Heading("The step's own parts");
            foreach (Object part in parts) PartRow(_detail, part);
            var would = new VisualElement { name = "step-would" };
            _detail.Add(would);
            Restated(() =>
            {
                would.Clear();
                ManifestAssessment.Step now = _assessed?.Find(line.step);
                if (now != null && now.changes.Count > 0 && !now.made) Would(would, now.changes);
            });
        }

        // What the detail says of a state: said now, and again in place by a refresh that keeps the detail (an edit's
        // assessment, a build).
        void Restated(Action say)
        {
            say();
            _restaters.Add(say);
        }

        // The line a chip's one behavior shows under: its step (or object) and the behavior, in its state's mark.
        void Breadcrumb(ManifestLines.Line line, ManifestLines.Token token)
        {
            var top = Row();
            var mark = Mark("");
            top.Add(mark);
            Restated(() => SetMark(mark, ChipLevel(Current((line, token)).token ?? token)));
            string where = line.IsStep ? $"{line.step}  •  {line.description}" : $"{line.description}  •  {line.step}";
            var said = new Label($"{where}  \u203a  {ManifestLines.BehaviorLabel(token.behavior)}") { name = "breadcrumb", tooltip = "Its behavior alone. Show the whole line below, or choose the line." };
            said.AddToClassList("manifest-detail__head");
            top.Add(said);
            _detail.Add(top);
        }

        // A line's header, above its components: its own cells as a property grid (a label column and a value column, one order:
        // a step's Step, Name, Description, Locked, Notes; an object's Object, Step, Notes), each it may change a field kept as an
        // edit; a step's issues; an object's Select. What its behaviors say (its voice, its page, where it goes) is theirs.
        void LineHeader(ManifestLines.Line line, List<ManifestLines.Line> lines)
        {
            var top = Row();
            var mark = Mark("");
            top.Add(mark);
            var said = new Label { name = "line-head" };
            said.AddToClassList("manifest-detail__head");
            top.Add(said);
            Restated(() =>
            {
                ManifestLines.Line now = Current(line) ?? line;
                SetMark(mark, string.IsNullOrEmpty(now.status) ? "" : ManifestStatus.Level(now.status));
                said.text = (now.IsStep ? $"{now.step}  •  {now.description}" : $"{now.description}  •  {now.step}")
                            + (now.label.Length > 0 ? $"  —  {now.label}" : "")
                            + (lines.Count > 1 ? $"   (+{lines.Count - 1} more, set together)" : "");
            });
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            if (!line.IsStep)
                top.Add(new Button(() => SelectInScene(lines, frame: true)) { name = "select", text = "Select", tooltip = "Select it in the scene and frame it." });
            _detail.Add(top);
            if (lines.Count > 1) return;

            var header = new VisualElement { name = "line-header" };
            header.AddToClassList("manifest-detail__header");
            if (line.IsStep)
            {
                GridText(header, "Step", line.step, "The step's ID, as the sheet writes it.");
                CellField(line, Manifest.Cell.Name, header);
                CellField(line, Manifest.Cell.Description, header);
                // Its voice, sound, page and where it goes are its behaviors' (Voice, Placard, Advance): their components say them.
                if (_manifest != null)
                {
                    var locked = new Toggle("Locked") { name = "locked", value = _manifest.locked.Contains(line.step), tooltip = "Locked: Build leaves the step as it is." };
                    locked.AddToClassList("manifest-grid");
                    locked.RegisterValueChangedCallback(e => SetLocked(new[] { line.step }, e.newValue));
                    header.Add(locked);
                }
            }
            else
            {
                CellField(line, Manifest.Cell.Object, header);
                ManifestLines.Line stepLine = _lines.FirstOrDefault(l => l.step == line.step);
                GridText(header, "Step", stepLine == null ? line.step : $"{line.step}  •  {stepLine.description}", "The step its rows are in.");
            }
            CellField(line, Manifest.Cell.Notes, header);
            if (line.IsStep)
            {
                var issues = new VisualElement { name = "step-issues" };
                header.Add(issues);
                Restated(() =>
                {
                    issues.Clear();
                    if (_assessed?.Find(line.step) is ManifestAssessment.Step assessed)
                        foreach (var (status, text) in ManifestLines.StepIssues(assessed)) Issue(line, issues, status, text);
                });
            }
            _detail.Add(header);
        }

        // One row of the header's grid this stage does not change: its label and its words, wrapping, why on a hover. None for an
        // empty value.
        static void GridText(VisualElement into, string label, string value, string why)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var row = Row();
            row.style.alignItems = Align.FlexStart;  // a wrapped value: its label at its top
            row.AddToClassList("manifest-grid");
            row.tooltip = why;
            var name = new Label(label);
            name.AddToClassList("manifest-grid__label");
            row.Add(name);
            var said = new Label(value) { selection = { isSelectable = true } };
            said.AddToClassList("manifest-grid__value");
            row.Add(said);
            into.Add(row);
        }

        static Label Text(string text)
        {
            var said = new Label(text) { selection = { isSelectable = true } };
            said.AddToClassList("manifest-detail__text");
            return said;
        }

        // The components the selected lines have in common: one line's every behavior; several lines' each behavior every one of
        // them has (its first row of it on each), in the first line's order.
        static List<List<(ManifestLines.Line line, ManifestLines.Token token)>> Shared(List<ManifestLines.Line> lines)
        {
            var shared = new List<List<(ManifestLines.Line, ManifestLines.Token)>>();
            var seen = new HashSet<string>();
            foreach (ManifestLines.Token token in lines[0].tokens)
            {
                if (lines.Count == 1)
                {
                    shared.Add(new List<(ManifestLines.Line, ManifestLines.Token)> { (lines[0], token) });
                    continue;
                }
                if (!seen.Add(token.behavior)) continue;
                var pairs = new List<(ManifestLines.Line, ManifestLines.Token)>();
                foreach (ManifestLines.Line each in lines)
                {
                    ManifestLines.Token own = each.tokens.FirstOrDefault(t => t.behavior == token.behavior);
                    if (own == null)
                    {
                        pairs = null;
                        break;
                    }
                    pairs.Add((each, own));
                }
                if (pairs != null) shared.Add(pairs);
            }
            return shared;
        }

        // One behavior of a line: its component; where it has several rows there (C10's answers, its key pad), one component whose
        // entries are its rows, each its own fold, tick, state, values and menu.
        void Behavior(List<List<(ManifestLines.Line line, ManifestLines.Token token)>> rows)
        {
            if (rows.Count == 1)
            {
                Component(rows[0]);
                return;
            }
            var (line, first) = rows[0][0];
            var card = new VisualElement { name = "behavior-" + first.behavior };
            card.AddToClassList("manifest-behavior");
            if (rows.Exists(r => ComponentKey(r[0].line, r[0].token) == _focus)) card.AddToClassList("manifest-behavior--focus");
            var head = new Label($"{ManifestLines.BehaviorLabel(first.behavior)}   <i>{Core.Counted.Of(rows.Count, "entry")}</i>") { enableRichText = true, name = "name" };
            head.AddToClassList("manifest-behavior__name");
            card.Add(head);
            string about = ManifestBehaviors.Mark(first.behavior)?.About;
            if (!string.IsNullOrEmpty(about))
            {
                var what = new Label(about);
                what.AddToClassList("manifest-behavior__about");
                card.Add(what);
            }
            var entries = new VisualElement { name = "entries" };
            entries.AddToClassList("manifest-entries");
            card.Add(entries);
            foreach (var row in rows) Component(row, entries);
            BehaviorParts(card, first.behavior);
            _detail.Add(card);
        }

        // One behavior of the selected lines, as a component: its fold, its tick (on here, or off), its name and state, its menu;
        // then what it does, what is said of it with each fix, the sheet's words, its values at this line's level, its row's
        // fields, what it built and what a build would change.
        void Component(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, VisualElement into = null)
        {
            var (line, token) = pairs[0];
            bool several = pairs.Count > 1;
            string key = ComponentKey(line, token);
            ManifestAssessment.Row row = several ? null : RowOf(line, token);
            var card = new VisualElement { name = "component-" + token.behavior };
            card.AddToClassList("manifest-behavior");
            card.EnableInClassList("manifest-behavior--focus", key == _focus);

            var top = Row();
            top.AddToClassList("manifest-behavior__top");
            bool open = _open.TryGetValue(key, out bool kept) ? kept : key == _focus || !QuietChip(token);
            var fold = new Label(open ? "▾" : "▸") { name = "fold", tooltip = "Show or hide its values." };
            fold.AddToClassList("manifest-behavior__fold");
            top.Add(fold);
            bool upstream = token.status == ManifestStatus.Upstream;
            var on = new Toggle { name = "on", value = pairs.All(p => !p.token.off) };
            on.tooltip = token.offEverywhere ? "Off for every row: Turn On Everywhere, or its switch in Settings."
                       : upstream ? "The delivery's own build made it on this object: left to it."
                       : "On: built here. Off: left out here, an edit the manifest keeps (the sheet is not changed).";
            on.SetEnabled(_manifest != null && !upstream && !token.offEverywhere);
            on.RegisterValueChangedCallback(e => SetOn(pairs, e.newValue));
            top.Add(on);
            var name = new Label(ChipText(token, ChipLabelLength == TypeOnly ? 0 : ChipLabelLength)) { name = "name", tooltip = token.tooltip, enableRichText = true };  // Type Only is the table's
            name.AddToClassList("manifest-behavior__name");
            top.Add(name);
            var state = new Label { name = "state", enableRichText = true };
            state.AddToClassList("manifest-behavior__state");
            top.Add(state);
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            if (token.offEverywhere)
                top.Add(new Button(() => SetOff(token.behavior, false)) { text = "Turn On Everywhere", tooltip = "Build every row of it in this manifest again." });
            if (!several)
            {
                var menu = new Button { name = "menu", text = "⋮", tooltip = "Its menu: its fix, off here or everywhere, what it built, what the sheet gives it." };
                menu.AddToClassList("manifest-behavior__menu");
                menu.clicked += () => ShowUnder(ChipMenu(line, token), menu);
                top.Add(menu);
            }
            card.Add(top);

            var body = new VisualElement { name = "body", style = { display = open ? DisplayStyle.Flex : DisplayStyle.None } };
            body.AddToClassList("manifest-behavior__body");
            card.Add(body);
            void Fold(bool now)
            {
                body.style.display = now ? DisplayStyle.Flex : DisplayStyle.None;
                fold.text = now ? "▾" : "▸";
                _open[key] = now;
            }
            fold.RegisterCallback<PointerDownEvent>(e =>
            {
                Fold(body.style.display == DisplayStyle.None);
                e.StopPropagation();
            });
            name.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                Fold(body.style.display == DisplayStyle.None);
                e.StopPropagation();
            });

            string about = ManifestBehaviors.Mark(token.behavior)?.About;
            if (!string.IsNullOrEmpty(about))
            {
                var what = new Label(about);
                what.AddToClassList("manifest-behavior__about");
                body.Add(what);
            }
            if (row != null)
                foreach (var (status, text) in ManifestLines.RowIssues(row)) Issue(line, body, status, text, token.text);
            SpotFixes(body, line, token);
            if (!several && !string.IsNullOrWhiteSpace(token.text) && !token.added)
            {
                var sheet = Text(token.text);
                sheet.tooltip = "The row as the sheet writes it.";
                body.Add(sheet);
            }
            if (!several && token.sheetRow?.fields != null && !string.IsNullOrEmpty(SheetWords.Of(token.behavior ?? "")?.Made))
            {
                // A row its step makes says the step's values it plays (the Voice row: its words, its file); what a person may set
                // of it is its fields, below.
                ManifestBehaviorAttribute mark = ManifestBehaviors.Mark(token.behavior);
                foreach (var pair in token.sheetRow.fields)
                    if (pair.Value is string said && said.Length > 0 && (mark?.Fields == null || Array.IndexOf(mark.Fields, pair.Key) < 0))
                        GridText(body, mark != null ? mark.FieldLabel(pair.Key) : ObjectNames.NicifyVariableName(pair.Key), said, "From the sheet: its step's own.");
            }
            if (!several && !string.IsNullOrWhiteSpace(token.sheetRow?.notes))
            {
                var notes = Text($"Notes: {token.sheetRow.notes}");
                notes.name = "row-notes";
                notes.tooltip = "This row's own Notes in the sheet: for people, never built.";
                body.Add(notes);
            }
            var bars = Values(body, pairs);
            if (!several)
            {
                bars.AddRange(RowFields(body, line, token));
                foreach (Object part in Parts(line, token)) PartRow(body, part);
                if (into == null) BehaviorParts(body, token.behavior);  // its once-built part (the placard panel); an entry's is its behavior's
            }
            var would = new VisualElement { name = "would" };
            body.Add(would);

            // What it says of its state, said again in place by a refresh that keeps the detail (an edit's assessment).
            void Restate()
            {
                var now = pairs.Select(Current).ToList();
                if (now.Any(p => p.token == null)) return;
                ManifestLines.Token first = now[0].token;
                string level = ChipLevel(first);
                foreach (string each in ManifestStatus.Levels) card.EnableInClassList("manifest-behavior--" + each, each == level);
                card.EnableInClassList("manifest-behavior--upstream", level == "upstream");
                string words = first.offEverywhere ? "off everywhere" : first.off ? "off here" : first.added ? "added here" : ManifestStatus.Label(first.status);
                if (words.Length == 0 && first.tuned) words = "its own values here";
                if (several)
                {
                    int off = now.Count(p => p.token.off);
                    words = $"{now.Count} lines" + (off > 0 && off < now.Count ? $", off on {off}" : "");
                }
                state.text = now.Any(p => p.token.Edited) ? ManifestLines.EditText(words) : $"<i>{words}</i>";
                on.SetValueWithoutNotify(now.All(p => !p.token.off));
                foreach (Action bar in bars) bar();
                would.Clear();
                ManifestAssessment.Row built = several ? null : RowOf(now[0].line, first);
                if (built != null && built.changes.Count > 0 && !built.made && built.state == ManifestAssessment.State.Ready) Would(would, built.changes);
            }
            Restated(Restate);
            (into ?? _detail).Add(card);
            if (key == _focus)
            {
                _focus = "";
                _detail.schedule.Execute(() => _detail.ScrollTo(card));
            }
        }

        // Whether a row's component starts folded: a row its step makes (its page, its voice, its going on), built as it reads
        // and unedited, has nothing to look at. Its chip takes its state's color as every chip does (ChipLevel).
        static bool QuietChip(ManifestLines.Token token)
            => !token.off && !token.Edited && token.Level == "valid" && !string.IsNullOrEmpty(SheetWords.Of(token.behavior ?? "")?.Made);

        // Turn a behavior on or off on each of the lines, one undo; then assess.
        void SetOn(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, bool on)
        {
            if (_manifest == null) return;
            Run($"{(on ? "Turn On" : "Turn Off")} {pairs[0].token.label}", run =>
            {
                foreach (var (line, token) in pairs)
                    if (token.off == on) ManifestsActions.SetAssigned(_manifest, line.step, Target(line), token.behavior, on, run, RowIndex(token));
            });
            Assess();
        }

        // -- a placed helper's fixes: what its search said, settled ------------------------------------------

        // The helpers a line's row placed by a search that could not find a spot wholly clear, and which no person settled yet (its
        // row says so, until one is moved, accepted where it stands, or placed again).
        List<PlacedSpot> SpotsToSettle(ManifestLines.Line line, ManifestLines.Token token)
        {
            ManifestAssessment.Row row = RowOf(line, token);
            if (_manifest == null || row == null || row.notes.Count == 0) return new List<PlacedSpot>();
            return Parts(line, token).OfType<PlacedSpot>().Where(s => s != null && !string.IsNullOrEmpty(s.report)
                                                                      && row.notes.Exists(n => n.Contains(s.name))).ToList();
        }

        // A component's fixes for its unsettled helpers: Accept, Edit in Scene, Place Again.
        void SpotFixes(VisualElement into, ManifestLines.Line line, ManifestLines.Token token)
        {
            List<PlacedSpot> spots = SpotsToSettle(line, token);
            if (spots.Count == 0) return;
            var fixes = Row();
            fixes.name = "fixes";
            fixes.AddToClassList("manifest-fixes");
            fixes.Add(new Button(() => Accept(spots)) { name = "accept", text = "Accept",
                tooltip = "Keep it where it stands: kept as a move is (listed with the adjustments; Revert undoes it), and the warning goes." });
            fixes.Add(new Button(() => EditInScene(spots[0])) { name = "edit-in-scene", text = "Edit in Scene",
                tooltip = "Move it with the handle, the scene standing as its step finds it: the move is kept, and the warning goes." });
            fixes.Add(new Button(() => PlaceAgain(spots)) { name = "place-again", text = "Place Again", tooltip = "Search anew for its spot, then build." });
            into.Add(fixes);
        }

        /// <summary>
        /// Keep what a search placed on <paramref name="parts"/> where it stands (<see cref="ManifestsActions.Accept"/>), as one
        /// undo; then assess: what its search said of it is settled.
        /// </summary>
        /// <param name="parts">Placed helpers a row holds.</param>
        public void Accept(IEnumerable<Component> parts)
        {
            if (_manifest == null) return;
            Run("Accept Where It Stands", run => ManifestsActions.Accept(_manifest, parts, run));
            Assess();
        }

        // Select spot and turn its Edit in Scene on (PlacedSpotTool, which brings the Scene view forward): the scene stands as its
        // step finds it.
        static void EditInScene(PlacedSpot spot)
        {
            if (spot == null) return;
            Selection.activeObject = spot.gameObject;
            // A component tool is offered for the selection: turned on once the selection has landed (the next editor update).
            EditorApplication.delayCall += () =>
            {
                if (spot == null || Selection.activeGameObject != spot.gameObject) return;
                if (ToolManager.activeToolType == typeof(PlacedSpotTool)) PlacedSpotTool.ShowSceneView(spot);  // on already: no activation shows it
                else ToolManager.SetActiveTool<PlacedSpotTool>();
            };
        }

        // -- values: one chain, each at its level --------------------------------------------------------

        // A value set at this level, over those below it: the edit color's bar beside it, as Unity bars a prefab override.
        static void Bar(VisualElement field, bool on) => field.EnableInClassList("manifest-value--own", on);  // its bar and its words in the edit color

        // Whether a line's row names several objects: only then is "its row" a level apart from "this object". Where it names one,
        // the two are one level (133 of the course's 133 rows that name an object), and no split is offered.
        internal bool SplitsRow(ManifestLines.Line line, ManifestLines.Token token)
            => line != null && token != null && !line.IsStep && token.sheetRow?.targets != null && token.sheetRow.targets.Count > 1;

        // The target a line's own value of a setting is kept under: its row (an empty target) for a step's own row and for a
        // setting that is its row's as a whole (a take's window and speed: one clip player entry whatever objects the row names);
        // else the line's object.
        string KeptUnder(ManifestLines.Line line, ManifestLines.Token token, string name)
            => line.IsStep || Array.IndexOf(Offered(line, token, wholeRow: true), name) >= 0 ? "" : line.target;

        // Whether a line has a value of its own for a setting, at the level it is kept (KeptUnder).
        bool HasOwn(ManifestLines.Line line, ManifestLines.Token token, string name)
            => _manifest != null && _manifest.TuneOf(line.step, KeptUnder(line, token, name), token.behavior, RowIndex(token))?.Get(name) != null;

        // The behavior's settings the lines are offered: the object's own and its row's as a whole (a take's window and speed),
        // one list, each kept where it belongs (KeptUnder). Bound to a working copy of the first line's (its kit's, the task's,
        // every row's, the row's words and own values under it): a value changed is kept for every line once a person pauses,
        // against the levels below each; its menu reverts it to them, or applies it to every row (and to its row, where the row
        // names several objects). A value the lines differ on says so. Returns what sets each value's bar again.
        List<Action> Values(VisualElement into, List<(ManifestLines.Line line, ManifestLines.Token token)> pairs)
        {
            var bars = new List<Action>();
            var (line, token) = pairs[0];
            Type type = ManifestBehaviors.SettingsOf(token.behavior);
            if (_manifest == null || type == null || token.status == ManifestStatus.Upstream) return bars;
            string[] offered = pairs.Select(p => Offered(p.line, p.token).Concat(p.line.IsStep ? Array.Empty<string>() : Offered(p.line, p.token, wholeRow: true))
                                                .Distinct().ToArray())
                                    .Aggregate((a, b) => a.Intersect(b).ToArray());
            if (offered.Length == 0) return bars;
            ScriptableObject own = ManifestsActions.OwnSettings(_manifest, type, line.step, Target(line), RowIndex(token), token.behavior);
            _copies.Add(own);
            var serialized = new SerializedObject(own);
            var values = new VisualElement { name = "values" };
            values.AddToClassList("manifest-values");
            // What each value was as shown: a binding reports its first value as it binds (on a later frame than any flag set
            // here could tell), so a change is a value that differs from it, never a callback alone.
            var shown = offered.ToDictionary(n => n, n => ManifestsActions.ValueOf(own, n));
            var changed = new HashSet<string>();
            IVisualElementScheduledItem keep = null;
            void Keep()
            {
                keep?.Pause();
                if (changed.Count == 0) return;
                List<string> names = changed.ToList();
                changed.Clear();
                foreach (string n in names) shown[n] = ManifestsActions.ValueOf(own, n);
                KeepValues(pairs, type, own, names);
            }
            bool splits = pairs.Any(p => SplitsRow(p.line, p.token));
            string[] suffix = ManifestBehaviors.Mark(token.behavior)?.Suffix ?? Array.Empty<string>();
            foreach (string name in offered)
            {
                SerializedProperty property = serialized.FindProperty(name);
                if (property == null) continue;
                var field = new PropertyField(property.Copy()) { name = "value-" + name };
                field.Bind(serialized);
                bool rowWide = KeptUnder(line, token, name).Length == 0 && !line.IsStep;
                var said = pairs.Select(p => ManifestsActions.SettingOf(_manifest, type, name, p.line.step, Target(p.line), RowIndex(p.token), p.token.behavior).value)
                                .Distinct().ToList();
                string note = Array.IndexOf(suffix, name) >= 0 ? "Its row's words set it; a value here is this one's alone."
                            : rowWide && splits ? "Its row's as a whole: every object of the row builds by it." : null;
                if (said.Count > 1)
                {
                    field.label = ObjectNames.NicifyVariableName(name) + " (differs)";
                    note = $"The lines differ: {string.Join(", ", said)}. A value set here is set on each.";
                }
                SettingTips.Put(field, SettingTips.For(type, name, ManifestsActions.SettingOf(_manifest, type, name, line.step, Target(line), RowIndex(token), token.behavior), note));
                void SetBar() => Bar(field, pairs.Any(p => HasOwn(p.line, p.token, name)));
                SetBar();
                bars.Add(SetBar);
                field.RegisterValueChangeCallback(_ =>
                {
                    if (ManifestsActions.ValueOf(own, name) == shown[name]) return;  // bound, or set back: nothing to keep
                    changed.Add(name);
                    keep ??= values.schedule.Execute(Keep);
                    keep.ExecuteLater(KeepDelay);
                });
                // With one object to a row, "this object" and "its row" are one level: said as the row's, and no split offered.
                string where = line.IsStep || rowWide || !splits ? "this row's own" : "this object's own";
                field.AddManipulator(new ContextualMenuManipulator(e =>
                {
                    Keep();  // what was just typed first
                    e.menu.AppendSeparator();
                    e.menu.AppendAction($"Revert to the Level Below ({where} goes)", _ => RevertValue(pairs, name),
                                        pairs.Any(p => HasOwn(p.line, p.token, name)) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                    if (splits && !rowWide)
                        e.menu.AppendAction("Apply to Its Row", _ => ApplyToRow(pairs, name), DropdownMenuAction.Status.Normal);
                    // A setting its row's words read several ways (its chip's suffix) has no value for every row.
                    bool everyRow = Array.IndexOf(ManifestBehaviors.Mark(token.behavior)?.KitSettings() ?? Array.Empty<string>(), name) >= 0;
                    e.menu.AppendAction("Apply to Every Row", _ => ApplyToEveryRow(pairs, name),
                                        everyRow ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                }));
                values.Add(field);
            }
            values.RegisterCallback<FocusOutEvent>(_ => Keep());
            _pending.Add((() => changed.Count > 0, Keep));
            into.Add(values);
            return bars;
        }

        // Keep what own holds of names as each line's own value, each where it belongs (KeptUnder: its row, or its object),
        // against the levels below it there, one undo; then assess.
        void KeepValues(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, Type type, ScriptableObject own, List<string> names)
        {
            if (_manifest == null || own == null) return;
            Run($"Set {string.Join(", ", names.Select(ObjectNames.NicifyVariableName))}", run =>
            {
                foreach (var (line, token) in pairs)
                    foreach (IGrouping<string, string> kept in names.GroupBy(n => KeptUnder(line, token, n)))
                    {
                        ScriptableObject copy = ManifestsActions.OwnSettings(_manifest, type, line.step, kept.Key, RowIndex(token), token.behavior);
                        try
                        {
                            using (var from = new SerializedObject(own))
                            using (var to = new SerializedObject(copy))
                            {
                                foreach (string name in kept)
                                {
                                    SerializedProperty property = from.FindProperty(name);
                                    if (property != null) to.CopyFromSerializedProperty(property);
                                }
                                to.ApplyModifiedPropertiesWithoutUndo();
                            }
                            ManifestsActions.SetTunes(_manifest, line.step, kept.Key, token.behavior, copy, kept.ToList(), run, RowIndex(token));
                        }
                        finally
                        {
                            DestroyImmediate(copy);
                        }
                    }
            });
            Assess();
        }

        /// <summary>
        /// Give a line's row of a behavior its own value of <paramref name="name"/>, kept where it belongs: under its row for a
        /// setting that is the row's as a whole (a take's window and speed) and for a step's own row, else under the line's
        /// object (<see cref="ManifestsActions.SetTune"/>; null: the level below's again). One undo; then assess.
        /// </summary>
        /// <param name="line">A step's or an object's line.</param>
        /// <param name="token">Its row of a behavior.</param>
        /// <param name="name">A setting's name.</param>
        /// <param name="value">Its value as text; null: the level below's.</param>
        public void SetValue(ManifestLines.Line line, ManifestLines.Token token, string name, string value)
        {
            if (_manifest == null || line == null || token == null) return;
            SetTune(line.step, KeptUnder(line, token, name), token.behavior, name, value, RowIndex(token));
        }

        /// <summary>
        /// Drop each line's own value of <paramref name="name"/> for its behavior, where it is kept (the level below's again: its
        /// row's, every row's, the task's), one undo; then assess.
        /// </summary>
        /// <param name="pairs">The lines and their row of the behavior.</param>
        /// <param name="name">A setting's name.</param>
        public void RevertValue(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, string name)
        {
            if (_manifest == null || pairs == null || pairs.Count == 0) return;
            Run($"Revert {ObjectNames.NicifyVariableName(name)}", run =>
            {
                foreach (var (line, token) in pairs)
                    ManifestsActions.SetTune(_manifest, line.step, KeptUnder(line, token, name), token.behavior, name, null, run, RowIndex(token));
            });
            Assess();
        }

        /// <summary>
        /// Give each object line's row its object's value of <paramref name="name"/>, every object of the row building by it, and
        /// drop the object's own (one undo); then assess. Offered where a row names several objects: with one, the object's value
        /// is the row's already.
        /// </summary>
        /// <param name="pairs">Object lines and their row of the behavior.</param>
        /// <param name="name">A setting's name.</param>
        public void ApplyToRow(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, string name)
        {
            if (_manifest == null || pairs == null || pairs.Count == 0) return;
            Type type = ManifestBehaviors.SettingsOf(pairs[0].token.behavior);
            if (type == null) return;
            Run($"Apply {ObjectNames.NicifyVariableName(name)} to Its Row", run =>
            {
                foreach (var (line, token) in pairs)
                {
                    if (line.IsStep || KeptUnder(line, token, name).Length == 0) continue;  // the row's already
                    string value = ManifestsActions.SettingOf(_manifest, type, name, line.step, line.target, RowIndex(token), token.behavior).value;
                    ManifestsActions.SetTune(_manifest, line.step, "", token.behavior, name, value, run, RowIndex(token));
                    ManifestsActions.SetTune(_manifest, line.step, line.target, token.behavior, name, null, run, RowIndex(token));
                }
            });
            Assess();
        }

        /// <summary>
        /// Give every row of the behavior the first line's value of <paramref name="name"/> (<see cref="ManifestsActions.SetEveryRow"/>),
        /// and drop each line's own (one undo); then assess.
        /// </summary>
        /// <param name="pairs">The lines and their row of the behavior.</param>
        /// <param name="name">A setting's name.</param>
        public void ApplyToEveryRow(List<(ManifestLines.Line line, ManifestLines.Token token)> pairs, string name)
        {
            if (_manifest == null || pairs == null || pairs.Count == 0) return;
            var (first, token) = pairs[0];
            Type type = ManifestBehaviors.SettingsOf(token.behavior);
            if (type == null) return;
            string value = ManifestsActions.SettingOf(_manifest, type, name, first.step, Target(first), RowIndex(token), token.behavior).value;
            Run($"Apply {ObjectNames.NicifyVariableName(name)} to Every Row", run =>
            {
                ManifestsActions.SetEveryRow(_manifest, token.behavior, name, value, run);
                foreach (var (line, each) in pairs)
                {
                    ManifestsActions.SetTune(_manifest, line.step, Target(line), each.behavior, name, null, run, RowIndex(each));
                    if (!line.IsStep) ManifestsActions.SetTune(_manifest, line.step, "", each.behavior, name, null, run, RowIndex(each));
                }
            });
            Assess();
        }

        // The row's fields the behavior lets a line set (the take it plays, the step it goes to), each over the sheet's: kept as typed
        // once a person pauses, as they leave it, and before the detail goes; barred where set here. Returns what sets each bar again.
        List<Action> RowFields(VisualElement into, ManifestLines.Line line, ManifestLines.Token token)
        {
            var bars = new List<Action>();
            ManifestBehaviorAttribute mark = ManifestBehaviors.Mark(token.behavior);
            if (_manifest == null || mark?.Fields == null || mark.Fields.Length == 0 || token.status == ManifestStatus.Upstream) return bars;
            int row = RowIndex(token);
            string target = Target(line);
            SheetPlan.Shape.PlanAction sheet = token.added ? null : _plan.Row(line.step, token.source);
            var typed = new Dictionary<string, string>();
            IVisualElementScheduledItem keep = null;
            void Keep()
            {
                keep?.Pause();
                if (typed.Count == 0 || _manifest == null) return;
                var each = typed.ToList();
                typed.Clear();
                Run("Set the Row's Fields", run =>
                {
                    foreach (var pair in each) ManifestsActions.SetRowField(_manifest, line.step, target, token.behavior, pair.Key, pair.Value, run, row);
                });
                Assess();
            }
            foreach (string field in mark.Fields)
            {
                string said = sheet?.Field(field) ?? "";
                string mine = _manifest.TuneOf(line.step, target, token.behavior, row)?.Field(field);
                string label = mark.FieldLabel(field);
                var text = new TextField(label)
                {
                    name = "row-" + field, value = mine ?? said,
                    tooltip = TooltipFormat.Of(label).Says("Its row's own value, over the sheet's.").Row("Sheet", said.Length > 0 ? said : "none: a row added here needs one"),
                };
                void SetBar() => Bar(text, _manifest != null && _manifest.TuneOf(line.step, target, token.behavior, row)?.Field(field) != null);
                SetBar();
                bars.Add(SetBar);
                // Kept as typed (once a person pauses), as they leave the field and before the detail goes: never only on Enter.
                text.RegisterValueChangedCallback(e =>
                {
                    typed[field] = e.newValue == said ? null : e.newValue;
                    keep ??= text.schedule.Execute(Keep);
                    keep.ExecuteLater(KeepDelay);
                });
                text.RegisterCallback<FocusOutEvent>(_ => Keep());
                text.AddManipulator(new ContextualMenuManipulator(e =>
                {
                    typed.Remove(field);
                    bool set = _manifest.TuneOf(line.step, target, token.behavior, row)?.Field(field) != null;
                    e.menu.AppendAction("Revert to the Sheet's", _ => SetRowField(line.step, target, token.behavior, field, null, row),
                                        set ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                }));
                into.Add(text);
            }
            _pending.Add((() => typed.Count > 0, Keep));
            return bars;
        }

        // -- the Settings panel's levels: the task's values, every row's --------------------------------------

        // A value of the task's, bound in place to the manifest's own kit settings: barred where the manifest sets it otherwise than
        // the kit's default, its menu's Revert taking the default again.
        internal static void TaskValue(PropertyField field, Type type, string name, Manifest manifest, ManifestWindow owner)
        {
            if (manifest == null || type == null) return;
            void SetBar() => Bar(field, ManifestsActions.SettingOf(manifest, type, name).level == ManifestsActions.SettingLevel.Manifest);
            SetBar();
            field.RegisterValueChangeCallback(_ => SetBar());
            field.AddManipulator(new ContextualMenuManipulator(e =>
            {
                bool set = ManifestsActions.SettingOf(manifest, type, name).level == ManifestsActions.SettingLevel.Manifest;
                e.menu.AppendSeparator();
                e.menu.AppendAction("Revert to the Kit's Default", _ =>
                {
                    if (owner != null) owner.SetSetting(type, name, ManifestsActions.SettingOf(null, type, name).value);
                    else ManifestsActions.SetSetting(manifest, type, name, ManifestsActions.SettingOf(null, type, name).value);
                }, set ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            }));
        }

        // Each behavior the plan uses, as a card in Settings: its switch for the whole manifest, its eye, what it does, the part it
        // builds once (the placard panel: its look its values), and its
        // values for every row (a working copy of the task's with the behavior's own over them): a value changed is kept for every
        // row once a person pauses, barred where the behavior's own (one it shares with others, unlinked from the task's; one only
        // it reads, set otherwise than the kit's default), its menu's Revert taking the level below.
        void BehaviorDefaults()
        {
            var behaviors = new Foldout
            {
                name = "task-behaviors", text = "Behaviors", value = true, viewDataKey = "unitytk.Manifest.task.behaviors",
                tooltip = "Each behavior the plan uses: its switch for every row, and its values for every row.",
            };
            foreach (string name in UsedFamilies())
            {
                string behavior = name;
                var card = new VisualElement { name = "every-" + behavior };
                card.AddToClassList("manifest-behavior");
                var top = Row();
                var on = new Toggle { name = "on", value = !IsOff(behavior), tooltip = "On: every row of it is built. Off: a build leaves them out, and a step that had one is built anew without it." };
                on.RegisterValueChangedCallback(e => SetOff(behavior, !e.newValue));
                top.Add(on);
                top.Add(ShownToggle(behavior));
                top.Add(new Label(ManifestLines.BehaviorLabel(ManifestBehaviors.FamilyOf(behavior))) { style = { width = 110, unityFontStyleAndWeight = FontStyle.Bold } });
                var about = new Label(AboutFamily(behavior));
                about.AddToClassList("manifest-behavior__about");
                about.style.flexGrow = 1;
                about.style.flexShrink = 1;
                top.Add(about);
                card.Add(top);
                // A family's settings are its member's that has them (Fade · out's, Fade · in having none).
                string settled = ManifestBehaviors.Family(behavior).FirstOrDefault(HasKitSettings);
                if (settled != null) EveryRowValues(card, settled);
                BehaviorParts(card, behavior);
                behaviors.Add(card);
                if (_focusEvery.Length > 0 && ManifestBehaviors.FamilyOf(_focusEvery) == ManifestBehaviors.FamilyOf(behavior))
                {
                    _focusEvery = "";
                    card.AddToClassList("manifest-behavior--focus");
                    _detail.schedule.Execute(() => _detail.ScrollTo(card));
                }
            }
            if (behaviors.childCount > 0) _detail.Add(behaviors);
        }

        // A behavior's eye, beside its build switch: its chips shown in the table, or hidden until one needs a look (a view alone).
        VisualElement ShownToggle(string behavior)
        {
            var eye = new VisualElement { name = "shown" };
            eye.AddToClassList("manifest-eye");
            void Show()
            {
                bool shown = ShowsInTable(behavior);
                eye.style.backgroundImage = new StyleBackground((Texture2D)EditorGUIUtility.IconContent(shown ? "scenevis_visible" : "scenevis_hidden").image);
                eye.EnableInClassList("manifest-eye--hidden", !shown);
                eye.tooltip = shown ? "Shown in the table. Click: hide its chips until one needs a look (a warning, an edit, turned off)."
                                    : "Hidden in the table until one needs a look (a warning, an edit, turned off). Click: show its chips.";
            }
            Show();
            eye.AddManipulator(new Clickable(() =>
            {
                ShowInTable(behavior, !ShowsInTable(behavior));
                Show();
            }));
            return eye;
        }

        void EveryRowValues(VisualElement into, string behavior)
        {
            Type type = ManifestBehaviors.SettingsOf(behavior);
            if (_manifest == null || type == null) return;
            ScriptableObject copy = ManifestsActions.FamilySettings(_manifest, type, behavior);
            _copies.Add(copy);
            var serialized = new SerializedObject(copy);
            IReadOnlyDictionary<string, IReadOnlyList<string>> shared = ManifestBehaviors.SharedSettings(type);
            var fold = new Foldout { name = "every-row", text = "Every Row", value = false, viewDataKey = "unitytk.Manifest.every." + behavior };
            string[] kitSettings = ManifestBehaviors.Mark(behavior).KitSettings();
            var shown = kitSettings.ToDictionary(n => n, n => ManifestsActions.ValueOf(copy, n));  // a change differs from it
            var changed = new HashSet<string>();
            IVisualElementScheduledItem keep = null;
            void Keep()
            {
                keep?.Pause();
                if (changed.Count == 0 || _manifest == null) return;
                List<string> names = changed.ToList();
                changed.Clear();
                foreach (string n in names) shown[n] = ManifestsActions.ValueOf(copy, n);
                Run($"Set {string.Join(", ", names.Select(ObjectNames.NicifyVariableName))} for Every Row", run =>
                {
                    foreach (string n in names) ManifestsActions.SetEveryRow(_manifest, behavior, n, ManifestsActions.ValueOf(copy, n), run);
                });
                Assess();
            }
            foreach (string name in kitSettings)
            {
                SerializedProperty property = serialized.FindProperty(name);
                if (property == null) continue;
                bool isShared = shared.TryGetValue(name, out IReadOnlyList<string> by);
                var field = new PropertyField(property.Copy()) { name = "every-" + name };
                field.Bind(serialized);
                SettingTips.Put(field, SettingTips.For(type, name, ManifestsActions.SettingOf(_manifest, type, name, behavior: behavior),
                                                       isShared ? SharedNote(_manifest, name, by) : null));
                bool Own() => isShared ? !ManifestsActions.IsLinked(_manifest, behavior, name)
                                       : ManifestsActions.SettingOf(_manifest, type, name).level == ManifestsActions.SettingLevel.Manifest;
                void SetBar() => Bar(field, _manifest != null && Own());
                Restated(SetBar);
                field.RegisterValueChangeCallback(_ =>
                {
                    if (ManifestsActions.ValueOf(copy, name) == shown[name]) return;  // bound, or set back: nothing to keep
                    changed.Add(name);
                    keep ??= fold.schedule.Execute(Keep);
                    keep.ExecuteLater(KeepDelay);
                });
                field.AddManipulator(new ContextualMenuManipulator(e =>
                {
                    Keep();
                    e.menu.AppendSeparator();
                    e.menu.AppendAction(isShared ? "Revert to the Task's" : "Revert to the Kit's Default", _ => SetEveryRow(behavior, name, null),
                                        Own() ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
                }));
                fold.Add(field);
            }
            fold.RegisterCallback<FocusOutEvent>(_ => Keep());
            _pending.Add((() => changed.Count > 0, Keep));
            if (fold.childCount > 0) into.Add(fold);
        }

        /// <summary>
        /// Give every row of <paramref name="behavior"/> the value <paramref name="value"/> of its setting <paramref name="name"/>
        /// (<see cref="ManifestsActions.SetEveryRow"/>; null: the level below's again), one undo; then assess.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        /// <param name="name">One of its settings.</param>
        /// <param name="value">Its value as text; null: the level below's.</param>
        public void SetEveryRow(string behavior, string name, string value)
        {
            if (_manifest == null) return;
            Run($"Set {ObjectNames.NicifyVariableName(name)} for Every Row", run => ManifestsActions.SetEveryRow(_manifest, behavior, name, value, run));
            Assess();
        }

        // -- edits that fit no row -----------------------------------------------------------------------

        // The manifest's edits that fit no row of its plan as read now (a renamed label left one idle): each said, with Move To
        // (a row of its block on its line) and Revert.
        void UnfitEdits()
        {
            List<Manifest.Entry> unfit = ManifestsActions.Unfit(_manifest);
            if (unfit.Count == 0) return;
            var box = new VisualElement { name = "unfit" };
            var heading = new Label($"Edits that fit no row ({unfit.Count})");
            heading.AddToClassList("manifest-detail__heading");
            box.Add(heading);
            foreach (Manifest.Entry each in unfit)
            {
                Manifest.Entry entry = each;
                var line = Row();
                line.AddToClassList("manifest-part");
                line.Add(Mark("warn"));
                line.Add(new Label(UnfitText(entry)) { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal } });
                List<int> rows = ManifestsActions.RowsFor(_manifest, entry);
                if (rows.Count > 0)
                {
                    var move = new Button { text = "Move To ▾", tooltip = "Keep it for a row of its behavior on its line, as the sheet writes it now." };
                    move.clicked += () =>
                    {
                        var menu = new WindowMenu();
                        foreach (int row in rows)
                        {
                            int at = row;
                            SheetPlan.Shape.PlanAction action = _plan.Row(entry.step, at);
                            string label = action == null ? $"row {at + 1}" : !string.IsNullOrEmpty(action.chip) ? action.chip : action.text ?? $"row {at + 1}";
                            menu.Item(label.Replace('/', '∕'), () => MoveEntry(entry, at), hint: $"row {at + 1}");
                        }
                        ShowUnder(menu, move);
                    };
                    line.Add(move);
                }
                line.Add(new Button(() => DropEntry(entry)) { text = "Revert", tooltip = "Drop it: the sheet's row builds as the sheet writes it." });
                box.Add(line);
            }
            _detail.Add(box);
        }

        // An edit that fits no row, in words: where it was kept, what it does, and the key of the row it was kept for.
        static string UnfitText(Manifest.Entry entry)
        {
            string where = string.IsNullOrEmpty(entry.target) ? entry.step : $"{entry.step} {ManifestLines.Leaf(entry.target)}";
            string what = entry is Manifest.Edit edit ? (edit.add ? "added" : "left out")
                        : entry is Manifest.Tune tune ? "own values: " + string.Join("; ", tune.values.Concat(tune.fields).Where(v => v != null).Select(v => $"{v.name} {v.value}"))
                        : "";
            string key = string.IsNullOrEmpty(entry.key) ? "" : $" '{entry.key.Replace("\n", ", ")}'";
            return $"{where}: {ManifestLines.BehaviorLabel(entry.behavior)}{key} {what}. The sheet writes no such row now.";
        }

        /// <summary>Keep <paramref name="entry"/> for the row at <paramref name="row"/> of its step (<see cref="ManifestsActions.MoveEntry"/>), one undo; then assess.</summary>
        /// <param name="entry">One of the manifest's edits.</param>
        /// <param name="row">A row of its block on its line.</param>
        public void MoveEntry(Manifest.Entry entry, int row)
        {
            if (_manifest == null) return;
            Run("Move Edit", run => ManifestsActions.MoveEntry(_manifest, entry, row, run));
            Assess();
        }

        /// <summary>Drop <paramref name="entry"/> (<see cref="ManifestsActions.DropEntry"/>), one undo; then assess.</summary>
        /// <param name="entry">One of the manifest's edits.</param>
        public void DropEntry(Manifest.Entry entry)
        {
            if (_manifest == null) return;
            Run("Revert Edit", run => ManifestsActions.DropEntry(_manifest, entry, run));
            Assess();
        }

        // What shown components changed and did not keep, and their working copies, as the window closes.
        void ForgetDetail()
        {
            _closing = true;  // kept without an assessment: the window is going, and a reload must not start one
            try
            {
                foreach (var (changed, keep) in _pending.ToList())
                    if (changed()) keep();
            }
            finally
            {
                _closing = false;
            }
            _pending.Clear();
            foreach (ScriptableObject copy in _copies)
                if (copy != null) DestroyImmediate(copy);
            _copies.Clear();
        }
    }
}
