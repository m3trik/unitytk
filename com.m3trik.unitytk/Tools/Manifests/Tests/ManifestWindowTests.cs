using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.Manifests.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// The Manifest window over the feature's stand-in behavior and kit: it shows a line a step and a
    /// line each of its objects, each with its behaviors and its status in words; its Build button
    /// counts what a build would change; Build, a scoped build, a lock, a behavior turned off and one
    /// given to an object go through the feature's actions; the Issues view hides only what has
    /// nothing to say; and a line lists the parts it holds.
    /// </summary>
    public class ManifestWindowTests
    {
        const string PrefabPath = "Assets/ManifestWindowTests delivery.prefab";

        const string Json =
            "{\"version\": 6, \"source\": {\"sheet\": \"test.csv\", \"delivery\": \"delivery.fbx\"}, \"steps\": [" +
            "{\"id\": \"S01\", \"name\": \"One\", \"section\": \"A\", \"section_title\": \"Access\", \"actions\": [" +
            "{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}]}," +
            "{\"id\": \"S02\", \"name\": \"Two\", \"actions\": [" +
            "{\"behavior\": \"test_part\", \"text\": \"Part B\", \"targets\": [\"GROUP|B\"]}," +
            "{\"behavior\": \"nothing_builds_this\", \"text\": \"Unknown\"}]}]}";

        Manifest _manifest;
        ManifestWindow _window;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("delivery");
            new GameObject("A").transform.SetParent(root.transform);
            var group = new GameObject("GROUP");
            group.transform.SetParent(root.transform);
            new GameObject("B").transform.SetParent(group.transform);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            _manifest = ScriptableObject.CreateInstance<Manifest>();
            _manifest.hideFlags = HideFlags.HideAndDontSave;
            _manifest.plan = new TextAsset(Json) { hideFlags = HideFlags.HideAndDontSave };
            _manifest.delivery = prefab;
            _window = ManifestWindow.Open();
            _window.IssuesOnly = false;
            _window.Manifest = _manifest;
        }

        [TearDown]
        public void TearDown()
        {
            _window.IssuesOnly = false;
            _window.Manifest = null;
            _window.Close();
            Object.DestroyImmediate(_manifest.plan);
            Object.DestroyImmediate(_manifest);
            AssetDatabase.DeleteAsset(PrefabPath);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // The play project made from scratch (2026-11-28): the window's first Build of a manifest made from its plan built the
        // course into the template's open scene and saved no scene of its own. A first Build makes its scene and builds there.
        [Test]
        public void Its_first_Build_makes_the_manifests_scene_and_builds_there()
        {
            const string Own = "Assets/ManifestWindowTests.unity";
            _manifest.scene = Own;
            try
            {
                Assert.That(ManifestsActions.MakesItsScene(_manifest), "premise: no scene of its own yet, nothing of it open");
                _window.Build();
                Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(Own), Is.Not.Null, "its scene made and saved");
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(Own), "the course built there");
                Assert.That(ManifestsActions.Placed(_manifest.delivery).transform.Find("A").GetComponent<BoxCollider>(), Is.Not.Null);
                _window.Build();
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(Own), "the next Build builds in it");
            }
            finally
            {
                _manifest.scene = "";
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Own);
            }
        }

        // The user (2026-11-30): "I am seeing real time shadows in the scene (on what should be baked lighted objects) and baked
        // lighting is broken overall". Unity had opened the template's SampleScene again at its start; the window, showing the
        // course's manifest, built the course there, beside that scene's realtime light. A manifest with a scene builds in it.
        [Test]
        public void Build_opens_the_manifests_own_scene_where_another_is_open()
        {
            const string Own = "Assets/ManifestWindowTests own.unity";
            try
            {
                EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single), Own);
                _manifest.scene = Own;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);  // another scene open, as the template's was
                Assert.That(ManifestsActions.MakesItsScene(_manifest), Is.False, "premise: its scene exists");
                _window.Build();
                Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(Own), "built in its own scene");
                Assert.That(ManifestsActions.Placed(_manifest.delivery).transform.Find("A").GetComponent<BoxCollider>(), Is.Not.Null);
            }
            finally
            {
                _manifest.scene = "";
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Own);
            }
        }

        // The user (2026-11-30): "behavior settings text fields seem to require an enter press to take effect, make sure their
        // values are set when they lose focus (or on value changed)". Revision 7: the settings windows are retired; a behavior's
        // values are its component's, below the table, a value set at the line's level barred.
        [Test]
        public void A_row_field_typed_is_kept_without_Enter_and_its_bar_follows_what_is_kept()
        {
            Assert.That(_window.Choose("S01", 0), "the object's line");
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            TextField Field() => detail.Q("component-test_part").Q<TextField>("row-value");
            void Leave(TextField field)
            {
                using (FocusOutEvent left = FocusOutEvent.GetPooled(field, null, FocusChangeDirection.unspecified, field.focusController))
                    field.SendEvent(left);
            }
            TextField value = Field();
            Assert.That(value.isDelayed, Is.False, "each keystroke is its value: no Enter needed");
            Assert.That(value.ClassListContains("manifest-value--own"), Is.False, "nothing of its own yet");
            value.value = "7";
            Assert.That(_manifest.TuneOf("S01", "A", "test_part", 0), Is.Null, "kept once a person pauses, not at each keystroke");
            Leave(value);
            Assert.That(_manifest.TuneOf("S01", "A", "test_part", 0)?.Field("value"), Is.EqualTo("7"), "kept as it loses the focus");
            Assert.That(Field().ClassListContains("manifest-value--own"), "set at this line's level: barred");

            value = Field();
            value.value = "";  // the sheet's again
            Leave(value);
            Assert.That(_manifest.TuneOf("S01", "A", "test_part", 0), Is.Null, "the sheet's value again: nothing of its own");
            Assert.That(Field().ClassListContains("manifest-value--own"), Is.False, "and no bar");
        }

        // Revision 7 (2026-11-30): one chain, kit -> task -> every row -> the row -> the object. A value set on an object is its
        // own (barred); Apply to Its Row gives it to the row, which every object of it builds by; Apply to Every Row to the
        // behavior; Revert takes the level below. Several lines selected show the components they share, set together.
        [Test]
        public void A_value_stands_at_its_lines_level_and_moves_up_the_chain_and_several_lines_are_set_together()
        {
            _manifest.plan = new TextAsset(Json.Replace("\"targets\": [\"A\"]", "\"targets\": [\"A\", \"GROUP|B\"]")) { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = _manifest;
            System.Type kit = typeof(TestSettings);
            ManifestLines.Line A() => _window.Lines[0].rows.Single(r => r.target == "A");
            ManifestLines.Line B() => _window.Lines[0].rows.Single(r => r.target == "GROUP|B");
            (ManifestLines.Line, ManifestLines.Token) Pair(ManifestLines.Line line) => (line, line.tokens.Single(t => t.behavior == "test_part"));
            string Box(string target) => ManifestsActions.SettingOf(_manifest, kit, nameof(TestSettings.box), "S01", target, 0, "test_part").value;

            // Hindsight (2026-12-01): "its row" is a level apart from "this object" only where the row names several objects.
            Assert.That(_window.SplitsRow(A(), Pair(A()).Item2), "a row of two objects: the split is offered");
            ManifestLines.Line lone = _window.Lines[1].rows[0];
            Assert.That(_window.SplitsRow(lone, lone.tokens[0]), Is.False, "a row of one object: the two are one level, no split");

            _window.SetTune("S01", "A", "test_part", nameof(TestSettings.box), "2,2,2", 0);
            Assert.That(_window.Choose("S01", A().row));
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            Assert.That(detail.Q("component-test_part").Q("value-box").ClassListContains("manifest-value--own"), "the object's own: barred");
            Assert.That((Box("A"), Box("GROUP|B")), Is.EqualTo(("2,2,2", "1,1,1")), "its own alone");

            _window.ApplyToRow(new List<(ManifestLines.Line, ManifestLines.Token)> { Pair(A()) }, nameof(TestSettings.box));
            Assert.That(_manifest.TuneOf("S01", "", "test_part", 0)?.Get(nameof(TestSettings.box)), Is.EqualTo("2,2,2"), "the row's now");
            Assert.That(_manifest.TuneOf("S01", "A", "test_part", 0), Is.Null, "the object's own goes");
            Assert.That(Box("GROUP|B"), Is.EqualTo("2,2,2"), "every object of the row builds by the row's own");

            _window.ApplyToEveryRow(new List<(ManifestLines.Line, ManifestLines.Token)> { Pair(A()) }, nameof(TestSettings.box));
            Assert.That(_manifest.Settings<TestSettings>().box, Is.EqualTo(new Vector3(2, 2, 2)), "every row's: the manifest's own settings");
            Assert.That(_manifest.TuneOf("S01", "", "test_part", 0), Is.Null, "the row's own goes");

            _window.SetTune("S01", "A", "test_part", nameof(TestSettings.box), "3,3,3", 0);
            _window.ChooseLines(new[] { A(), B() });
            VisualElement shared = detail.Q("component-test_part");
            Assert.That(detail.Query("component-test_part").ToList(), Has.Count.EqualTo(1), "one component the two lines share");
            Assert.That(shared.Q<UnityEditor.UIElements.PropertyField>("value-box").label, Does.Contain("differs"), "a value they differ on says so");
            _window.RevertValue(new List<(ManifestLines.Line, ManifestLines.Token)> { Pair(A()), Pair(B()) }, nameof(TestSettings.box));
            Assert.That((Box("A"), Box("GROUP|B")), Is.EqualTo(("2,2,2", "2,2,2")), "Revert: both by every row's again");
        }

        // Hindsight (2026-12-01): an object's line joins the Notes of every row acting on it ("; "); each row's own show on its
        // card, one to one with the sheet.
        [Test]
        public void A_rows_own_Notes_show_on_its_card()
        {
            _manifest.plan = new TextAsset(Json.Replace("\"text\": \"Part B\"", "\"text\": \"Part B\", \"notes\": \"Check the latch first\""))
            { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = _manifest;
            Assert.That(_window.Choose("S02", 0), "the object's line");
            Label notes = _window.rootVisualElement.Q(className: "manifest__detail").Q("component-test_part").Q<Label>("row-notes");
            Assert.That(notes?.text, Is.EqualTo("Notes: Check the latch first"));
        }

        // Revision 7 (2026-11-30): a chip's click selects its line and opens its component; a row a step makes (its page, voice,
        // going on), built and unedited, is quiet: no color, its component closed until needed.
        [Test]
        public void A_chips_click_opens_its_component_and_every_built_chip_takes_its_states_color()
        {
            ManifestLines.Line part = _window.Lines[0].rows[0];
            _window.Focus(part, part.tokens.Single());
            Assert.That(_window.Chosen().Single().target, Is.EqualTo("A"), "its line selected");
            VisualElement component = _window.rootVisualElement.Q(className: "manifest__detail").Q("component-test_part");
            Assert.That(component.ClassListContains("manifest-behavior--focus") && component.Q("body").resolvedStyle.display != DisplayStyle.None || component.Q("body").style.display == DisplayStyle.Flex,
                        "its component, open");

            var made = new ManifestLines.Token { behavior = "voice", status = ManifestStatus.Valid };
            Assert.That(ManifestWindow.Chips(new ManifestLines.Line { tokens = { made } }).Single().level, Is.EqualTo("valid"),
                        "a voice row built as it reads: green, as every built chip (the user, 2026-12-01: one predictable rule)");
            made.tuned = true;
            Assert.That(ManifestWindow.Chips(new ManifestLines.Line { tokens = { made } }).Single().level, Is.EqualTo("valid"), "edited: it takes its state's color");
            made.tuned = false;
            made.status = ManifestStatus.Warned;
            Assert.That(ManifestWindow.Chips(new ManifestLines.Line { tokens = { made } }).Single().level, Is.EqualTo("warn"), "warned: its state's color");
        }

        // The user (2026-12-01): a chip's click wants that one behavior, so the detail shows it alone under its line's header;
        // Show All, or choosing a line, brings back every component.
        [Test]
        public void A_chips_click_shows_its_one_component_and_choosing_the_line_shows_them_all()
        {
            _manifest.plan = new TextAsset(Json.Replace("{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}",
                                                        "{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}," +
                                                        "{\"behavior\": \"test_press\", \"text\": \"Pressing A plays it\", \"targets\": [\"A\"]}"))
            { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = _manifest;
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            ManifestLines.Line part = _window.Lines[0].rows[0];
            Assert.That(part.tokens, Has.Count.EqualTo(2), "two behaviors on one object");

            _window.Focus(part, part.tokens[1]);
            Assert.That(detail.Query(className: "manifest-behavior").ToList(), Has.Count.EqualTo(1), "the chip's one component");
            // The user (2026-12-01): a chip's click shows its behavior alone, never the line's name, words, voice or Notes.
            Assert.That(detail.Q("line-header"), Is.Null, "no header");
            Assert.That(detail.Q<Label>("breadcrumb")?.text, Does.Contain("S01").And.Contain("Test Press"), "a line naming its step and behavior");
            Button all = detail.Q<Button>("show-all");
            Assert.That(all?.text, Is.EqualTo("Show All 2 Behaviors"));
            Assert.That(detail.Q<Button>("add-behavior"), Is.Null, "the line's own tools wait for Show All");

            using (NavigationSubmitEvent click = NavigationSubmitEvent.GetPooled())  // a button's submit: its click
            {
                click.target = all;
                all.SendEvent(click);
            }
            Assert.That(detail.Query(className: "manifest-behavior").ToList(), Has.Count.EqualTo(2), "Show All: every component");

            _window.Focus(part, part.tokens[0]);
            Assert.That(detail.Query(className: "manifest-behavior").ToList(), Has.Count.EqualTo(1));
            Assert.That(_window.Choose("S02", 0) && _window.Choose("S01", 0), "another line chosen, then this one");
            Assert.That(detail.Query(className: "manifest-behavior").ToList(), Has.Count.EqualTo(2), "a line chosen: every component");
            Assert.That(detail.Q("line-header"), Is.Not.Null, "under its header, a property grid");
            Assert.That(detail.Q("line-header").Query(className: "manifest-grid").ToList(), Is.Not.Empty);
        }

        // The user (2026-12-01): "C10, three answer chips for a single answer behavior? ... consolidated where all the specifics
        // are handled in the behaviors settings". A behavior is one chip on its line and one component, its rows the entries.
        [Test]
        public void A_behaviors_rows_on_one_line_are_one_chip_and_one_component_an_entry_each()
        {
            _manifest.plan = new TextAsset(Json.Replace("{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}",
                                                        "{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}," +
                                                        "{\"behavior\": \"test_part\", \"text\": \"Part A again\", \"targets\": [\"A\"]}"))
            { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = _manifest;
            ManifestLines.Line part = _window.Lines[0].rows[0];
            Assert.That(part.tokens, Has.Count.EqualTo(2), "two rows: each kept, keyed and edited as its own");
            Assert.That(ManifestWindow.Groups(part.tokens).Select(g => g.Count), Is.EqualTo(new[] { 2 }), "one behavior: one chip");
            Assert.That(ManifestWindow.GroupText(ManifestWindow.Groups(part.tokens)[0], ManifestWindow.TypeOnly), Does.EndWith("×2"),
                        "Type Only: the behavior, and how many rows");

            _window.Focus(part, part.tokens[1]);
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            VisualElement card = detail.Q("behavior-test_part");
            Assert.That(card, Is.Not.Null, "one component");
            Assert.That(card.Q("entries").Query(className: "manifest-behavior").ToList(), Has.Count.EqualTo(2), "an entry each row");
            Assert.That(detail.Q<Button>("show-all")?.text, Is.EqualTo("Show the Whole Line"), "its only behavior: the line's cells wait behind it");
        }

        [Test]
        public void A_behavior_hidden_in_the_table_shows_its_chip_only_where_it_needs_a_look()
        {
            const string key = "unitytk.Manifest.shown.test_part";
            bool had = EditorPrefs.HasKey(key), was = EditorPrefs.GetBool(key);
            try
            {
                EditorPrefs.DeleteKey(key);
                Assert.That(ManifestWindow.ShowsInTable("test_part"), "shown unless its kit hides it");
                Assert.That(SheetWords.Of("advance").Hidden, "Advance: its word hides it until needed");
                Assert.That(!ManifestWindow.ShowsInTable("advance") || EditorPrefs.HasKey("unitytk.Manifest.shown.advance"),
                            "hidden, unless a person showed it");

                _window.ShowInTable("test_part", false);
                var quiet = new ManifestLines.Token { behavior = "test_part", status = ManifestStatus.Valid };
                Assert.That(ManifestWindow.InTable(quiet), Is.False, "hidden");
                Assert.That(ManifestWindow.InTable(new ManifestLines.Token { behavior = "test_part", status = ManifestStatus.Warned }), "a warning: shown");
                Assert.That(ManifestWindow.InTable(new ManifestLines.Token { behavior = "test_part", status = ManifestStatus.Valid, off = true }), "off here: shown");
                var edited = new ManifestLines.Token { behavior = "test_part", status = ManifestStatus.Valid, tuned = true };
                bool showed = ManifestWindow.EditedShows;
                try
                {
                    ManifestWindow.EditedShows = true;
                    Assert.That(ManifestWindow.InTable(edited), "edited: shown (Show Edited Hidden Behaviors, on by default)");
                    ManifestWindow.EditedShows = false;
                    Assert.That(ManifestWindow.InTable(edited), Is.False, "the option off: hidden though edited");
                }
                finally
                {
                    ManifestWindow.EditedShows = showed;
                }
                Assert.That(_window.Choose(null), "Settings");
                VisualElement eye = _window.rootVisualElement.Q(className: "manifest__detail").Q("every-test_part")?.Q("shown");
                Assert.That(eye != null && eye.ClassListContains("manifest-eye--hidden"), "its card's eye says so");
                _window.ShowInTable("test_part", true);
                Assert.That(ManifestWindow.InTable(quiet), "shown again");
            }
            finally
            {
                if (had) EditorPrefs.SetBool(key, was);
                else EditorPrefs.DeleteKey(key);
            }
        }

        // Revision 7 (2026-11-30): an edit kept for a row the sheet no longer writes (a label renamed) was silently idle. It is
        // listed in Settings, with Move To (a row of its block on its line) and Revert, and Settings warns.
        [Test]
        public void An_edit_that_fits_no_row_is_listed_in_Settings_to_move_or_revert()
        {
            // Kept for the sheet's third row of the step, which it no longer writes (a word's row would go by its key, a label renamed).
            _manifest.tunes.Add(new Manifest.Tune { step = "S01", target = "A", behavior = "test_part", row = 2,
                                                    fields = { new Manifest.Value { name = "value", value = "7" } } });
            _manifest.tunes.Add(new Manifest.Tune { step = "S09", target = "A", behavior = "test_part", row = 0,
                                                    values = { new Manifest.Value { name = "box", value = "2,2,2" } } });
            _window.Manifest = _manifest;
            List<Manifest.Entry> unfit = ManifestsActions.Unfit(_manifest);
            Assert.That(unfit.Select(e => e.step), Is.EqualTo(new[] { "S01", "S09" }), "a row the sheet no longer writes, and a step it dropped");
            Assert.That((_window.Settings.unfit, _window.Settings.label), Is.EqualTo((2, "2 edits fit no row")), "Settings says so");
            _manifest.tunes.Add(new Manifest.Tune { step = "", target = "", behavior = "test_part", values = { new Manifest.Value { name = "box", value = "2,2,2" } } });
            Assert.That(ManifestsActions.Unfit(_manifest), Has.Count.EqualTo(2), "a behavior's values for every row are no row's: never unfit");
            _manifest.tunes.RemoveAt(_manifest.tunes.Count - 1);
            // The user (2026-12-01): E02's values for a row once added here stayed after the add went, listed nowhere.
            _manifest.tunes.Add(new Manifest.Tune { step = "S01", target = "A", behavior = "test_part", row = -1,
                                                    fields = { new Manifest.Value { name = "value", value = "9" } } });
            Assert.That(ManifestsActions.Unfit(_manifest), Has.Count.EqualTo(3), "kept for a row added here that is gone: unfit");
            _manifest.tunes.RemoveAt(_manifest.tunes.Count - 1);
            Assert.That(_window.Choose(null));
            VisualElement listed = _window.rootVisualElement.Q(className: "manifest__detail").Q("unfit");
            Assert.That(listed.Query<Button>().ToList().Select(b => b.text), Is.EqualTo(new[] { "Move To \u25be", "Revert", "Revert" }),
                        "the first can move onto its block's row on its line; the dropped step's can only go");

            _window.MoveEntry(unfit[0], 0);
            Assert.That(_manifest.TuneOf("S01", "A", "test_part", 0)?.Field("value"), Is.EqualTo("7"), "kept for the row now");
            _window.DropEntry(unfit[1]);
            Assert.That(ManifestsActions.Unfit(_manifest), Is.Empty);
            Assert.That(_window.Settings.unfit, Is.EqualTo(0));
        }

        [Test]
        public void It_shows_each_step_and_row_with_its_status_and_builds_what_is_to_build()
        {
            Assert.That(_window.Assessed, Is.Not.Null, "opened on a manifest, it assesses");
            Assert.That(_window.Lines.Select(l => (l.step, l.section, l.description, l.acts)), Is.EqualTo(new[]
            {
                ("S01", "A: Access", "One", "1 object"), ("S02", "", "Two", "1 object"),
            }));
            ManifestLines.Line part = _window.Lines[0].rows[0];
            Assert.That((part.description, part.behaviors, part.target, part.label), Is.EqualTo(("A", "Test Part", "A", "not built")));
            Assert.That((_window.Lines[1].rows[0].description, _window.Lines[1].rows[0].target), Is.EqualTo(("B", "GROUP|B")), "a node by its own name; its path kept");
            Assert.That(_window.Lines[1].tokens.Single().status, Is.EqualTo(ManifestStatus.UnknownBehavior), "a row naming no object stands on its step's line");
            Assert.That(_window.Lines[1].label, Is.EqualTo("unknown behavior"), "a step says its worst row");
            Assert.That(TooltipFormat.Plain(_window.Lines[1].tooltip), Does.Contain("▲ Unknown: unknown behavior"), "its tooltip lists every issue, each led by its glyph");

            _window.Build();
            Assert.That(ManifestsActions.Placed(_manifest.delivery).transform.Find("A").GetComponent<BoxCollider>(), Is.Not.Null, "built through the feature's action");
            Assert.That(_window.Lines[0].rows[0].label, Is.EqualTo(""), "built: nothing to say");
            Assert.That(_window.Lines[0].Quiet && !_window.Lines[1].Quiet);
            Assert.That(_window.Parts(_window.Lines[0].rows[0]).Single(), Is.InstanceOf<BoxCollider>(), "a row lists the parts it holds");
            Assert.That(ManifestWindow.PartName(_window.Parts(_window.Lines[0].rows[0]).Single()), Is.EqualTo("Box Collider  (A)"));
            Assert.That(_window.Parts(_window.Lines[0]).Single().name, Is.EqualTo("S01"), "a step lists its own");

            _window.IssuesOnly = true;
            Assert.That(_window.Lines.Select(l => l.step), Is.EqualTo(new[] { "S02" }), "the Issues view hides what has nothing to say");
            Assert.That(_window.Table(), Does.StartWith("Step\tStatus").And.Contain("\tunknown behavior\t"));
        }

        // Revision 7 (2026-11-30), step 3: the manifest's own values had two homes beside the table (Setup, the toolbar's; the
        // overview with nothing selected) and what the task builds once had no line. Then a Task line headed the table; the user
        // (2026-12-01): no Task line, the table is the sheet alone. Settings (the toolbar's) holds the manifest's files, each part's
        // card, the task's values and each behavior's switch; choosing a line shows that line again.
        [Test]
        public void The_table_is_the_sheet_and_Settings_holds_the_manifests_own_values()
        {
            _manifest.plan = new TextAsset(Json.Replace("\"test_part\", \"text\": \"Part A\"", "\"test_press\", \"text\": \"Pressing A plays it\""))
            { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = _manifest;
            Assert.That(_window.Lines.All(l => l.IsStep && !l.IsTask), "the table's lines: the sheet's steps alone");
            ManifestLines.Line task = _window.Settings;
            Assert.That((task.IsTask, task.description), Is.EqualTo((true, "test")), "Settings: the task, named by its sheet");
            Assert.That(task.rows.Select(r => (r.description, r.part.status)), Is.EqualTo(new[] { ("Holder", ManifestStatus.Missing) }),
                        "what its kit builds once, to build");
            Assert.That(task.tokens.Select(t => t.behavior), Does.Contain("test_press"), "the behaviors the plan uses");
            var buttons = _window.rootVisualElement.Query<UnityEditor.UIElements.ToolbarButton>().ToList().Select(b => b.text).ToList();
            Assert.That(buttons, Has.None.EqualTo("Setup"), "Setup goes: its values are Settings'");
            Assert.That(buttons, Has.Some.EqualTo("Settings"), "the toolbar's Settings");

            _window.Build();
            task = _window.Settings;
            ManifestLines.Line holder = task.rows.Single();
            Assert.That(holder.part.status, Is.EqualTo(ManifestStatus.Valid));
            Assert.That(_window.Parts(holder).Single().name, Is.EqualTo(ToolTestKit.Holder), "it holds what it built");

            Assert.That(_window.Choose("S01"), "a line chosen first: choosing it again after Settings shows it (the review)");
            Assert.That(_window.Choose(null) && _window.SettingsOpen, "Settings opens");
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            Assert.That(detail.Q("task-plan"), Is.Not.Null, "its header: the manifest's own files");
            Assert.That(detail.Q("task-scene"), Is.Not.Null);
            VisualElement card = detail.Q("part-holder");
            Assert.That(card, Is.Not.Null, "a task setting's card");
            Assert.That(card.Q<Button>("select"), Is.Not.Null, "with Select");
            Toggle on = card.Q<Toggle>("switch");
            Assert.That(on.value, "its switch, a tick: on");
            _window.Refresh();
            Assert.That(detail.Q("part-holder"), Is.SameAs(card),
                        "a refresh that changes nothing it shows leaves it as it is: a field being typed in keeps its focus, as Setup's did");

            on.value = false;  // as a person unticks it
            Assert.That(_manifest.Settings<ToolTestSettings>().holder, Is.False, "kept in the manifest's own settings");
            Assert.That(_window.Settings.rows.Single().part.off, "and its card says so");
            Assert.That(detail.Q<Foldout>("task-behaviors").Query<Toggle>().ToList(), Is.Not.Empty, "each behavior the plan uses, with its switch");
            Assert.That(_window.Choose("S01") && !_window.SettingsOpen, "a line chosen: that line, Settings closed");
            Assert.That(detail.Q("part-holder"), Is.Null);
        }

        // The demo's film (2026-12-26): a step built again with its line chosen read built in the table, and "to update" in the
        // detail under it.
        [Test]
        public void A_chosen_lines_detail_says_its_state_again_when_a_build_changes_it()
        {
            _window.Build();
            Object.DestroyImmediate(ManifestsActions.Placed(_manifest.delivery).transform.Find("A").GetComponent<BoxCollider>());
            _window.Assess();
            string state = _window.Lines[0].label;
            Assert.That(state, Is.Not.Empty, "a part of it deleted in the scene: to build again");
            Assert.That(_window.Choose("S01"));
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail"), header = detail.Q("line-header");
            string Said() => string.Join("\n", detail.Query<Label>().ToList().Select(l => l.text));
            Assert.That(detail.Q<Label>(className: "manifest-detail__head").text, Does.EndWith(state));
            Assert.That(Said(), Does.Contain("Part A: " + state), "and which row it is");

            _window.Build();
            Assert.That(_window.Lines[0].label, Is.Empty, "the table: built");
            Assert.That(detail.Q("line-header"), Is.SameAs(header), "said in place: a field being typed in keeps its focus");
            Assert.That(detail.Q<Label>(className: "manifest-detail__head").text, Is.EqualTo("S01  \u2022  One"), "the detail says so too");
            Assert.That(Said(), Does.Not.Contain(state));
        }

        [Test]
        public void Its_source_row_says_where_the_plan_stands_and_offers_read_again_only_where_it_helps()
        {
            // The maintainer (2026-11-27): color the field for a broken link or an outdated sheet, Read Again left of it only
            // when it shows, and a more useful line under it.
            ManifestWindow.SourceState state = _window.Source();
            Assert.That((state.level, state.reread), Is.EqualTo(("", false)), "a plan that says nothing of where it was read from: nothing to tell");
            Assert.That(TooltipFormat.Plain(state.line), Does.Contain("test.csv").And.Contain("2 steps, 3 rows").And.Contain("delivery.fbx"));
            var reread = _window.rootVisualElement.Q<UnityEditor.UIElements.ToolbarButton>("reread");
            Assert.That(reread.resolvedStyle.display == DisplayStyle.None || reread.style.display == DisplayStyle.None, "hidden while reading helps nothing");

            _manifest.sheet = "Assets/ManifestWindowTests gone.csv";
            _window.Manifest = _manifest;
            state = _window.Source();
            Assert.That((state.level, state.reread), Is.EqualTo(("error", false)), "gone: red, and reading again cannot mend it");
            Assert.That(state.why, Does.StartWith("What its plan is read from is not found"));
            Assert.That(TooltipFormat.Plain(state.line), Does.Contain("not found"));
            Assert.That(_window.rootVisualElement.Q<UnityEditor.UIElements.ObjectField>().ClassListContains("manifest__pick--broken"), "the field says so");

            // A plan this editor no longer reads (an older version): the manifest still names its sheet, so Read Again mends it;
            // and a new manifest, its sheet named and no plan yet, is not broken: reading it stages one.
            string sheet = Path.Combine(Path.GetTempPath(), "ManifestWindowTests old.csv").Replace(Path.DirectorySeparatorChar, '/');
            File.WriteAllText(sheet, "Step,Step Contents\nS01,Part A\n");
            TextAsset current = _manifest.plan, old = new TextAsset("{\"version\": 2, \"steps\": []}") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                _manifest.sheet = sheet;
                _manifest.plan = old;
                _window.Manifest = _manifest;
                state = _window.Source();
                Assert.That((state.level, state.reread), Is.EqualTo(("error", true)), "red, and reading it again is offered");
                _manifest.plan = null;
                _window.Manifest = _manifest;
                state = _window.Source();
                Assert.That((state.level, state.reread), Is.EqualTo(("warn", true)), "not read yet: reading it stages one");
                Assert.That(TooltipFormat.Plain(state.line), Does.Contain("not read yet"));
                VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
                Assert.That((detail.Q("task-sheet") != null, detail.Q("task-plan") != null, detail.Q<Foldout>("read-with")?.value == true),
                            Is.EqualTo((true, true, true)),
                            "with no plan its Settings are shown, what it is read with open: set there, then read (no terminal)");
            }
            finally
            {
                Object.DestroyImmediate(old);
                _manifest.plan = current;
                File.Delete(sheet);
            }

            // The view row's menus share the row up to the search field, as the Shot Manifest's combo boxes do (2026-11-27).
            var menus = _window.rootVisualElement.Query<UnityEditor.UIElements.ToolbarButton>(className: "manifest__view-menu").ToList();
            Assert.That(menus.Select(m => m.Q<Label>(className: "manifest__view-menu-text").text), Is.EqualTo(new[] { "Select", "Expand", "Collapse", "Hide", "Show" }));
            VisualElement row = menus[0].parent;
            Assert.That(row.IndexOf(row.Q<UnityEditor.UIElements.ToolbarSearchField>()), Is.EqualTo(row.IndexOf(menus.Last()) + 1), "no dead space before the search field");
        }

        [Test]
        public void Notes_are_a_column_hidden_until_shown_and_one_written_here_is_an_edit()
        {
            // Revision 4.2 (2026-11-27): the Shot Manifest's Notes column, here too: hidden by default, editable as an edit.
            Column notes = _window.rootVisualElement.Q<MultiColumnTreeView>().columns["notes"];
            Assert.That(notes.visible, Is.False, "hidden until shown");
            Assert.That(_window.Table(), Does.Not.Contain("Notes"), "the table as shown");

            _window.SetCell(_window.Lines[0].rows[0], Manifest.Cell.Notes, "Check the latch.");
            Assert.That(_manifest.CellOf("S01", "A", Manifest.Cell.Notes), Is.EqualTo("Check the latch."), "kept by the manifest; the sheet is not changed");
            ManifestLines.Line part = _window.Lines[0].rows[0];
            Assert.That((part.notes, part.sheet[Manifest.Cell.Notes], part.OwnEdited, part.label), Is.EqualTo(("Check the latch.", "", true, "not built")),
                        "an edit; its state as it was");

            notes.visible = true;
            Assert.That(_window.Table(), Does.StartWith("Step\tStatus\tSection\tName\tDescription\tBehaviors\tObjects\tNotes\n").And.Contain("\tCheck the latch.\n"));
            _window.SetCell(part, Manifest.Cell.Notes, "");
            Assert.That(_manifest.cells, Is.Empty, "the sheet's own words again: no edit");
        }

        // The user (2026-12-01): every cell editable as in the Shot Manifest (a step's name, its description, an object's node,
        // Notes), each an edit in the edit look with the sheet's to go back to; and an object added to a step.
        [Test]
        public void A_steps_name_and_description_and_an_objects_node_are_edits_and_Add_Object_gives_a_step_a_node()
        {
            _window.Build();
            _window.SetCell(_window.Lines[0], Manifest.Cell.Name, "Open the box");
            ManifestLines.Line s01 = _window.Lines[0];
            Assert.That((s01.description, s01.sheet[Manifest.Cell.Name], s01.OwnEdited), Is.EqualTo(("Open the box", "One", true)), "the step's name, an edit");
            Assert.That(ManifestsActions.Plan(_manifest, out _).steps[0].name, Is.EqualTo("Open the box"), "built: what a build reads");
            Assert.That(ManifestsActions.SheetPlanOf(_manifest, out _).steps[0].name, Is.EqualTo("One"), "the sheet's plan as it was");
            _window.SetCell(s01, Manifest.Cell.Description, "The user opens the box.");
            s01 = _window.Lines[0];
            Assert.That((s01.about, s01.sheet[Manifest.Cell.Description]), Is.EqualTo(("The user opens the box.", "")), "its description, an edit");
            Assert.That(_window.Choose("S01"));
            VisualElement detail = _window.rootVisualElement.Q(className: "manifest__detail");
            Assert.That(detail.Q<TextField>("cell-name").ClassListContains("manifest-detail__notes--edited"), "in the edit look");
            Assert.That(detail.Q<Button>("sheets-name"), Is.Not.Null, "with the sheet's to go back to");
            Assert.That(ManifestLines.IssuesReport(ManifestsActions.Plan(_manifest, out _), _window.Assessed, _manifest),
                        Does.Contain("- **S01** the step name: \"Open the box\""), "listed in Export");
            _window.SetCell(_window.Lines[0], Manifest.Cell.Name, null);
            Assert.That((_window.Lines[0].description, _window.Lines[0].CellEdited(Manifest.Cell.Name)), Is.EqualTo(("One", false)), "the sheet's again");

            // An object re-bound: S02's B acts on A, its Notes with it; Revert goes back to the sheet.
            _window.SetCell(_window.Lines[1].rows[0], Manifest.Cell.Notes, "Check it.");
            _window.SetCell(_window.Lines[1].rows[0], Manifest.Cell.Object, "A");
            ManifestLines.Line b = _window.Lines[1].rows[0];
            Assert.That((b.target, b.sheet[Manifest.Cell.Object], b.notes), Is.EqualTo(("A", "GROUP|B", "Check it.")), "acts on A; its Notes go with it");
            Assert.That(ManifestsActions.Plan(_manifest, out _).steps[1].actions[0].targets, Is.EqualTo(new[] { "A" }), "built on A");
            Assert.That(ManifestsActions.Revert(_manifest, "S02", "A"), Is.EqualTo(2), "its node and its Notes go");
            _window.Assess();  // the plan read again: the sheet's node
            Assert.That(_window.Lines[1].rows[0].target, Is.EqualTo("GROUP|B"), "the sheet's node again");
            // The review: an emptied node is the sheet's, never a move of the object's edits onto its step; a step needs a name.
            Assert.That(ManifestsActions.SetCell(_manifest, "S02", "GROUP|B", Manifest.Cell.Object, "  "), Is.False, "nothing to change");
            Assert.Throws<System.ArgumentException>(() => ManifestsActions.SetCell(_manifest, "S02", "", Manifest.Cell.Name, " "));
            _window.SetCell(_window.Lines[0], Manifest.Cell.Name, "");
            Assert.That(_window.Lines[0].description, Is.EqualTo("One"), "emptied in the window: the sheet's");

            // The user (2026-12-01): the header is the line's own cells; its voice, sound and page are its behaviors'.
            Assert.That(_window.Choose("S01"));
            Assert.That(detail.Q("line-header").Query<Label>(className: "manifest-grid__label").ToList().Select(l => l.text), Has.None.EqualTo("Voice").And.None.EqualTo("Sound"));
            // The table: a Name column beside a Description column, each its own (the user: never the name under Description).
            MultiColumnTreeView table = _window.rootVisualElement.Q<MultiColumnTreeView>();
            Assert.That(table.columns["name"]?.title, Is.EqualTo("Name"));
            Assert.That(table.columns["description"]?.title, Is.EqualTo("Description"));
            Assert.That(_window.Table(), Does.StartWith("Step\tStatus\tSection\tName\tDescription\t").And.Contain("\tOne\tThe user opens the box.\t"),
                        "a step's name, then its description");

            // In place: a double-click's field keeps its change on Enter, as the header's field does; Escape drops it.
            var (cell, end) = _window.EditInPlace(new VisualElement(), _window.Lines[0], Manifest.Cell.Notes);
            cell.value = "Typed in the table.";
            end(false);
            Assert.That(_manifest.CellOf("S01", "", Manifest.Cell.Notes), Is.Null, "Escape: nothing kept");
            (cell, end) = _window.EditInPlace(new VisualElement(), _window.Lines[0], Manifest.Cell.Notes);
            cell.value = "Typed in the table.";
            end(true);
            Assert.That(_manifest.CellOf("S01", "", Manifest.Cell.Notes), Is.EqualTo("Typed in the table."), "kept as an edit");

            // Add Object: a node the sheet does not give the step, with its first behavior.
            Transform a = ManifestsActions.Placed(_manifest.delivery).transform.Find("A");
            Assert.That(_window.AddObject("S02", a, "test_part"));
            Assert.That(_window.Lines[1].rows.Select(r => r.target), Is.EqualTo(new[] { "GROUP|B", "A" }), "its line, its row added");
            Assert.That(_manifest.edits.Single(e => e.add).target, Is.EqualTo("A"), "an edit: a row added here");
        }

        // The review (2026-12-01): Manifest.notes became cells; a manifest saved before keeps its Notes.
        [Test]
        public void A_manifest_saved_before_its_Notes_were_cells_reads_them_as_cells()
        {
            const string path = "Assets/ManifestWindowTests old manifest.asset";
            File.WriteAllLines(path, new[]
            {
                "%YAML 1.1",
                "%TAG !u! tag:unity3d.com,2011:",
                "--- !u!114 &11400000",
                "MonoBehaviour:",
                "  m_ObjectHideFlags: 0",
                "  m_CorrespondingSourceObject: {fileID: 0}",
                "  m_PrefabInstance: {fileID: 0}",
                "  m_PrefabAsset: {fileID: 0}",
                "  m_GameObject: {fileID: 0}",
                "  m_Enabled: 1",
                "  m_EditorHideFlags: 0",
                "  m_Script: {fileID: 11500000, guid: 7903f23f877e4b9419519c34c0d90d45, type: 3}",
                "  m_Name: old manifest",
                "  m_EditorClassIdentifier: ",
                "  notes:",
                "  - step: S01",
                "    target: A",
                "    text: Check the latch.",
            });
            AssetDatabase.ImportAsset(path);
            try
            {
                var old = AssetDatabase.LoadAssetAtPath<Manifest>(path);
                Assert.That(old, Is.Not.Null);
                Assert.That(old.CellOf("S01", "A", Manifest.Cell.Notes), Is.EqualTo("Check the latch."), "its Notes, a cell");
                Assert.That(old.cells.Single().Field, Is.EqualTo(Manifest.Cell.Notes));
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void A_scoped_build_and_a_lock_go_through_the_features_actions()
        {
            _window.Build(new[] { "S02" });
            Transform delivery = ManifestsActions.Placed(_manifest.delivery).transform;
            Assert.That(delivery.Find("A").GetComponent<BoxCollider>(), Is.Null, "S01 was not asked for");
            Assert.That(delivery.Find("GROUP/B").GetComponent<BoxCollider>(), Is.Not.Null);
            Assert.That(_window.Lines[0].rows[0].label, Is.EqualTo("not built"));

            _window.SetLocked(new[] { "S01" }, true);
            Assert.That(_window.Lines[0].label, Is.EqualTo("locked"));
            _window.Build();
            Assert.That(delivery.Find("A").GetComponent<BoxCollider>(), Is.Null, "a build leaves a locked step as it is");
            _window.SetLocked(new[] { "S01" }, false);
            _window.Build();
            Assert.That(delivery.Find("A").GetComponent<BoxCollider>(), Is.Not.Null);
        }

        [Test]
        public void Edit_in_scene_poses_the_step_that_placed_a_spot_keeps_the_move_and_reverts_it_when_told()
        {
            // User 2026-11-27: adjust what a row placed against the scene as its step finds it, not only by typed values, the
            // result kept as the row's; its home is the spot's own inspector (Edit in Scene, its component tool), never a
            // separate entry. On, the scene stands posed as the step that placed the spot finds it (its kit's pose); off, or
            // Done, keeps the move and puts the pose back; Revert puts the move back too; nothing assesses a posed scene.
            Object.DestroyImmediate(_manifest.plan);
            _manifest.plan = new TextAsset(Json.Replace("{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}",
                                                        "{\"behavior\": \"test_swing_open\", \"text\": \"Swing A open\", \"targets\": [\"A\"]}"))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            _window.Manifest = _manifest;
            _window.Build();
            Transform part = ManifestsActions.Placed(_manifest.delivery).transform.Find("A");
            var spot = new GameObject(ToolTestKit.SpotName).transform;
            spot.SetParent(part, false);
            Assert.That(ManifestsActions.Placing(_manifest, spot).Select(p => (p.step, p.row, p.spot.Part)), Is.EqualTo(new[] { ("S01", 0, spot) }),
                        "the row that placed it, found by the spot alone");
            Assert.That(ManifestsActions.Placing(_manifest, part), Is.Empty, "a part no row offers to move");
            Assert.That(ManifestWindow.StageFor(part), Is.Null, "nothing to stage: it moves in the scene as it stands");
            Vector3 rest = part.localPosition;

            AdjustSession session = ManifestWindow.StageFor(spot);
            Assert.That((AdjustSession.Current, session.Step, session.Steps.Count), Is.EqualTo((session, "S01", 1)));
            session.At(1.5f);
            Assert.That(part.localPosition.y, Is.EqualTo(rest.y + 1.5f).Within(1e-5f), "the step's take under way");
            spot.localPosition = new Vector3(0f, 0.3f, 0f);  // a person's drag
            session.Release();  // the tool turned off
            Assert.That((AdjustSession.Current, ToolTestKit.TestPose.Held), Is.EqualTo(((AdjustSession)null, 0)));
            Assert.That(part.localPosition, Is.EqualTo(rest), "the pose put back");
            Assert.That(spot.localPosition, Is.EqualTo(new Vector3(0f, 0.3f, 0f)), "the move kept");

            session = ManifestWindow.StageFor(spot);
            spot.localPosition = new Vector3(0f, 0.9f, 0f);
            session.Revert();
            Assert.That((AdjustSession.Current, spot.localPosition), Is.EqualTo(((AdjustSession)null, new Vector3(0f, 0.3f, 0f))), "reverted: put back");

            ManifestWindow.StageFor(spot);
            _window.Assess();
            Assert.That((AdjustSession.Current, ToolTestKit.TestPose.Held), Is.EqualTo(((AdjustSession)null, 0)),
                        "an assessment ends it first: a posed scene is never assessed");
        }

        [Test]
        public void A_build_of_a_changed_sheet_asks_which_to_build_and_keeps_the_answer_when_told()
        {
            // User 2026-11-27: Build built the plan as it was read though the sheet's settings named a new delivery, and with
            // nothing left in that plan it was off; it asks now, the updated sheet read again first, and keeps an answer when told.
            string folder = FileUtil.GetUniqueTempPathInProject();
            Directory.CreateDirectory(folder);
            string sheet = Path.GetFullPath(Path.Combine(folder, "test.csv")).Replace('\\', '/');
            File.WriteAllText(sheet, "Step,Step Contents\nS01,Part A\n");
            Object.DestroyImmediate(_manifest.plan);
            _manifest.plan = new TextAsset(Json.Replace("\"sheet\": \"test.csv\"", "\"sheet\": \"test.csv\", \"sheet_digest\": \"read before it changed\""))
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            string named = _manifest.sheet;
            _manifest.sheet = sheet;
            var asked = new List<string>();
            (ManifestWindow.SheetChanged answer, bool keep)? answer = null;
            int reads = 0;
            bool readWorks = false;
            var ask = ManifestWindow.AskWhenChanged;
            var reader = ManifestWindow.ReadSheet;
            ManifestWindow.SheetChanged was = _window.WhenSheetChanged;
            ManifestWindow.AskWhenChanged = why =>
            {
                asked.Add(why);
                return answer;
            };
            ManifestWindow.ReadSheet = (manifest, ctx) =>
            {
                reads++;
                return readWorks;
            };
            Button build = _window.rootVisualElement.Q<Button>("build");
            try
            {
                _window.WhenSheetChanged = ManifestWindow.SheetChanged.Ask;
                _window.Build();
                Assert.That(asked.Single(), Does.Contain("sheet (test.csv)"), "asked, saying what changed");
                Assert.That(ManifestsActions.Placed(_manifest.delivery), Is.Null, "cancelled: nothing built");

                answer = (ManifestWindow.SheetChanged.BuildUpdated, false);
                _window.Build();
                Assert.That(reads, Is.EqualTo(1));
                Assert.That(ManifestsActions.Placed(_manifest.delivery), Is.Null, "a read that failed builds nothing");

                readWorks = true;
                answer = (ManifestWindow.SheetChanged.BuildUpdated, true);
                _window.Build();
                Assert.That(reads, Is.EqualTo(2));
                Assert.That(ManifestsActions.Placed(_manifest.delivery), Is.Not.Null, "read, then built");
                Assert.That(_window.WhenSheetChanged, Is.EqualTo(ManifestWindow.SheetChanged.BuildUpdated), "Don't ask again: kept");
                Assert.That(_window.Assessed.Plan().Any, Is.False, "nothing left in the plan as read");
                Assert.That(build.enabledSelf, Is.True, "on while the sheet changed: reading it again may give it more");
                Assert.That(TooltipFormat.Plain(build.tooltip), Does.StartWith("The sheet changed since it was read: Build reads it again first."));

                _window.Build();
                Assert.That((asked.Count, reads), Is.EqualTo((3, 3)), "not asked again; read first, as kept");

                _window.WhenSheetChanged = ManifestWindow.SheetChanged.BuildLoaded;
                _window.Build();
                Assert.That((asked.Count, reads), Is.EqualTo((3, 3)), "built as it was read");
                Assert.That(build.enabledSelf, Is.False, "nothing to build in the plan as read");
            }
            finally
            {
                ManifestWindow.AskWhenChanged = ask;
                ManifestWindow.ReadSheet = reader;
                _window.WhenSheetChanged = was;
                _manifest.sheet = named;
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void A_manifest_kept_as_an_asset_is_still_shown_after_a_build_in_a_new_scene()
        {
            const string planPath = "Assets/ManifestWindowTests.plan.json";
            System.IO.File.WriteAllText(planPath, Json);
            AssetDatabase.ImportAsset(planPath);
            try
            {
                Manifest asset = ManifestsActions.Create(AssetDatabase.LoadAssetAtPath<TextAsset>(planPath));
                asset.delivery = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                asset.scene = "";  // the new scene stays unsaved
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                _window.Manifest = asset;

                _window.Reset(discard: true);  // a new scene unloads an asset nothing in it holds
                Assert.That(_window.Manifest != null, "the window still holds its manifest");
                Assert.That(_window.Assessed, Is.Not.Null);
                Assert.That(_window.Lines[0].rows[0].label, Is.EqualTo(""), "built in the new scene, and shown so");
            }
            finally
            {
                _window.Manifest = _manifest;
                AssetDatabase.DeleteAsset("Assets/ManifestWindowTests.manifest.asset");
                AssetDatabase.DeleteAsset(planPath);
            }
        }

        [Test]
        public void A_behavior_turned_off_and_one_given_to_an_object_are_the_manifests_and_a_build_goes_by_them()
        {
            _window.Assign(_window.Lines[0].rows[0], "test_part", false);  // S01 leaves Part A out
            Assert.That(_manifest.edits.Select(e => (e.step, e.target, e.behavior, e.add)), Is.EqualTo(new[] { ("S01", "A", "test_part", false) }));
            ManifestLines.Token left = _window.Lines[0].rows[0].tokens.Single();
            Assert.That(left.off && !left.offEverywhere, "shown on its object's line, off");
            _window.Build();
            Transform delivery = ManifestsActions.Placed(_manifest.delivery).transform;
            Assert.That(delivery.Find("A").GetComponent<BoxCollider>(), Is.Null, "a build leaves it out");
            Assert.That(delivery.Find("GROUP/B").GetComponent<BoxCollider>(), Is.Not.Null);

            _window.Assign(_window.Lines[0].rows[0], "test_part", true);  // back as the sheet says: the edit goes
            Assert.That(_manifest.edits, Is.Empty);
            ManifestsActions.SetAssigned(_manifest, "S02", "A", "test_part", true);  // S02 gets a part the sheet does not give it
            _window.Assess();
            ManifestLines.Line added = _window.Lines[1].rows.Single(r => r.target == "A");
            Assert.That(added.tokens.Single().added, "what this project added stands on the object's line");
            Assert.That(ManifestsActions.Assignable(ManifestsActions.SceneOf(_manifest), "A"), Does.Contain("test_part"), "a behavior its object alone can build is offered");

            _window.SetOff("test_part", true);
            Assert.That(_window.IsOff("test_part") && _manifest.off.Contains("test_part"));
            Assert.That(_window.Lines.SelectMany(l => l.rows).SelectMany(r => r.tokens).All(k => k.off && k.offEverywhere), "every row of it, off");
            Assert.That(_window.Assessed.Plan().Any, Is.False, "nothing of it is left to build");
            _window.SetOff("test_part", false);
            Assert.That(_window.Lines[0].rows[0].tokens.Single().off, Is.False);
        }

        [Test]
        public void A_states_mark_is_the_Shot_Manifests_drawn_icon()
        {
            // The user, 2026-11-24: "copy/use the same for the unity manifest" -- the Shot Manifest's icons, not glyphs.
            foreach (string level in ManifestStatus.Levels)
            {
                string icon = ManifestWindow.IconOf(level);
                Assert.That(icon, Is.Not.Null, level);
                Assert.That(VectorIcons.Has(icon), $"{level}: its icon '{icon}' is in the package");
            }
            Assert.That(ManifestWindow.IconOf(""), Is.Null, "no state: no mark");
            _window.Assess();
            var marks = _window.rootVisualElement.Query<VectorIcon>("mark").ToList();
            Assert.That(marks.Any(m => m.vectorImage != null), "the assessed rows' marks are drawn");
        }

        [Test]
        public void One_switch_turns_a_whole_family_off_and_on()
        {
            // As the Shot Manifest's one Key / Marker / Off for Fade: a family is one behavior. 2026-11-24
            _window.SetOff("test_swing_shut", true);
            Assert.That(_manifest.off, Is.SupersetOf(new[] { "test_swing_open", "test_swing_shut" }));
            _window.SetOff("test_swing_open", false);
            Assert.That(_manifest.off, Has.None.StartsWith("test_swing_"));
        }

        [Test]
        public void A_build_in_a_new_scene_that_cannot_run_says_why_in_the_window()
        {
            _manifest.locked.Add("S01");
            LogAssert.Expect(LogType.Error, new Regex("locked"));  // the run's issue, in the Console too
            _window.Reset(discard: false);
            Assert.That(_window.Reported.Single().message, Does.Contain("1 step is locked (S01)"), "said in the window, never silently");
            Assert.That(ManifestStatus.Level(_window.Reported.Single()), Is.EqualTo("error"), "marked as the refusal it is");
            _manifest.locked.Clear();
            _window.Build();
            Assert.That(_window.Reported, Is.Empty, "until the next run");
        }

        [Test]
        public void A_note_a_row_says_as_it_builds_is_said_on_its_row_and_never_again_above_the_table()
        {
            // Measured 2026-11-25 on a production task: the kit's notes (an arrow with no free spot seen, a fade its step's
            // return leaves out) each stood above the table with an error's cross as well as on its row as a warning, which
            // read as a build with errors.
            Object.DestroyImmediate(_manifest.plan);
            _manifest.plan = new TextAsset(
                "{\"version\": 6, \"source\": {\"sheet\": \"test.csv\", \"delivery\": \"delivery.fbx\"}, \"steps\": [" +
                "{\"id\": \"S01\", \"name\": \"One\", \"actions\": [" +
                "{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"], \"fields\": {\"value\": \"note\"}}]}]}")
            { hideFlags = HideFlags.HideAndDontSave };
            _window.Manifest = null;
            _window.Manifest = _manifest;
            _window.Build();
            Assert.That(_window.Reported, Is.Empty, "its row says it");
            ManifestAssessment.Row row = _window.Assessed.rows.Single();
            Assert.That(row.notes.Single(), Does.Contain(TestPartBehavior.NoteWords), "said on its row");
            Assert.That(row.Status, Is.EqualTo(ManifestStatus.Warned));
        }

        [Test]
        public void An_issue_is_marked_by_its_own_severity()
        {
            Assert.That(ManifestStatus.Level(new Core.Issue { severity = "error" }), Is.EqualTo("error"));
            Assert.That(ManifestStatus.Level(new Core.Issue { severity = "warning" }), Is.EqualTo("warn"));
            Assert.That(ManifestStatus.Level(new Core.Issue { severity = "info" }), Is.EqualTo("info"));
            Assert.That(ManifestStatus.Level(new Core.Issue()), Is.EqualTo("warn"), "one that names none is the kernel's default");
        }

        [Test]
        public void Its_build_button_counts_what_a_build_would_change()
        {
            var build = _window.rootVisualElement.Q<Button>("build");
            if (build == null) Assert.Inconclusive("this editor lays no window out (no graphics): the button is not made");
            Assert.That(build.text, Is.EqualTo("Build (2)"), "the steps a build would change");
            Assert.That(build.tooltip, Does.Contain("builds 2 rows").And.Contain("1 row waits"));
            _window.Build();
            Assert.That(build.text, Is.EqualTo("Build"));
            Assert.That(build.enabledSelf, Is.False, "nothing left to build");
            Assert.That(_window.rootVisualElement.Q<Label>("summary").text, Does.Contain("2 built").And.Contain("1 needs you"));
        }
    }
}
