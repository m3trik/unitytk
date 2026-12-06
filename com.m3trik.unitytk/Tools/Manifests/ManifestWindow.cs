using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// Tools > unitytk > Manifest: the launchpad for a scene a sheet sets up. It opens on a
    /// <see cref="Manifest"/> (its plan, delivery, scene and settings) and shows the plan step by
    /// step, each step's objects under it with the behaviors the sheet gives them and where each
    /// stands in the open scene and why; Assess checks, Build brings the scene in line (keeping what
    /// a person adjusted), a row leads its menu with its own fix, and what a behavior built opens in
    /// its own editor. A click on an object's behaviors gives it one, takes one away or opens one's
    /// settings; the window's menu turns a behavior off for the whole manifest. It changes nothing
    /// itself: every change is a <see cref="ManifestsActions"/> call, the ones an agent makes from code.
    /// </summary>
    /// <remarks>
    /// Prior art: the producer's own manifest panel, the other manifest of the same sheet, whose layout and
    /// words this window shares: the source at the top, Select / Expand / Collapse / Hide / Show
    /// above a table of steps with their objects on a darker ground, an object's behaviors in one
    /// cell (a click ticks them on and off), a row's state as an icon and a few words in its
    /// status's color with every issue in its tooltip, and the summary beside Assess and Build (N)
    /// at the foot. Its look is that panel's too (<c>ManifestWindow.uss</c>). Two things that panel
    /// does awkwardly are done otherwise here: which behaviors are off is the manifest's, shared with
    /// the project, not each person's own setting; and a behavior says itself what its settings are
    /// (<see cref="ManifestBehaviorAttribute.Settings"/>) and what it built, so the window names no
    /// behavior.
    /// Unity's own pieces do the rest: a multi-column tree view, the property editor a part opens
    /// in (<c>EditorUtility.OpenPropertyEditor</c>), and an inspector element for the manifest's
    /// own fields.
    /// </remarks>
    public sealed partial class ManifestWindow : EditorWindow
    {
        const string ManifestKey = "unitytk.Manifest.manifest";
        const string IssuesKey = "unitytk.Manifest.issuesOnly";
        const string AutoKey = "unitytk.Manifest.autoAssess";
        const string FollowKey = "unitytk.Manifest.followSelection";
        const string LongNamesKey = "unitytk.Manifest.longNames";
        const string ChipLabelKey = "unitytk.Manifest.chipLabel";
        const string ShownKey = "unitytk.Manifest.shown.";
        const string EditedShowKey = "unitytk.Manifest.editedShows";  // + a behavior's family: a person's own Show in Table, over its kit's

        /// <summary>
        /// What Options > Chip Labels offers: a chip's behavior alone (<see cref="TypeOnly"/>), or its quoted labels cut to so many
        /// characters (0: the whole; a behavior's several rows then say each, else its first and <c>+N</c>).
        /// </summary>
        public static readonly (string name, int length)[] ChipLabelLengths = { ("Type Only", TypeOnly), ("Short", 10), ("Medium", 14), ("Long", 24), ("Full", 0) };

        /// <summary>The Chip Labels length that shows a chip's behavior alone (<c>Answer</c>, <c>Answer ×2</c>).</summary>
        public const int TypeOnly = -1;

        /// <summary>How many characters a chip's quoted label shows by default (<see cref="ChipLabelLength"/>).</summary>
        public const int DefaultChipLabel = 14;
        const string WhenChangedKey = "unitytk.Manifest.whenSheetChanged";
        const string StylePath = "Packages/com.m3trik.unitytk/Tools/Manifests/ManifestWindow.uss";

        /// <summary>
        /// The longest an assessment may take, in seconds, for the window to run it by itself as the
        /// scene changes; past it the foot says the scene changed, and Assess is the person's to press.
        /// </summary>
        public const double AutoAssessBudget = 0.35;

        const double Settle = 0.6;  // seconds the scene rests before an assessment follows a change
        // Seconds after a run of the window's own in which a change is its own: Unity publishes a run's changes
        // (ObjectChangeEvents, hierarchyChanged, projectChanged) on a later editor update, after the run is done. A time,
        // not the event order: no test can show a call deferred past the run (EditorApplication.delayCall) comes after
        // them, since the batch-mode editor the tests run in published them and never ran the deferred call.
        const double Quiet = 0.3;

        [SerializeField] Manifest _manifest;  // serialized: kept over a domain reload, and held where a new scene unloads what nothing holds
        SheetPlan.Shape.Payload _plan;
        string _refusal;
        string _changed = "";  // what changed since the plan was read (ManifestsActions.Stale); empty: nothing
        string _unchecked = "";  // what of it could not be told, where nothing changed (a file held, settings unread); empty: all told
        ManifestAssessment _assessed;
        List<ManifestLines.Line> _lines = new List<ManifestLines.Line>();
        readonly List<ManifestLines.Line> _shown = new List<ManifestLines.Line>();
        readonly Dictionary<int, int> _owners = new Dictionary<int, int>();  // a scene object's instance ID -> its line's tree ID
        readonly Dictionary<ManifestLines.Line, int> _ids = new Dictionary<ManifestLines.Line, int>();
        bool _stale, _busy, _helpOpen;
        ManifestLines.Line _task;  // the Settings panel's model: what the task builds once, and the manifest's own values
        string _detailShown = "";  // what the detail was made for (DetailKey); empty: made again
        ToolbarButton _settingsButton;  // Settings: the panel's switch, lit while it shows
        readonly List<Issue> _said = new List<Issue>();  // what the last run said that no row says (a refusal): notices until the next
        double _assessSeconds, _touchedAt, _quietUntil;

        ObjectField _pick;
        ToolbarButton _reread;
        Label _source, _summary;
        VisualElement _notices, _body, _empty;
        HelpBox _help;
        MultiColumnTreeView _tree;
        ScrollView _detail;
        ToolbarSearchField _search;
        Button _build, _assess;
        string _buildTip = "", _rereadTip = "";  // Build's and Read Again's words as their state says, their keys added at each hover

        /// <summary>Open the manifest window.</summary>
        [MenuItem("Tools/unitytk/Manifest")]
        public static ManifestWindow Open()
        {
            var window = GetWindow<ManifestWindow>();
            window.titleContent = new GUIContent("Manifest");
            window.minSize = new Vector2(520, 320);
            return window;
        }

        /// <summary>The manifest it shows.</summary>
        public Manifest Manifest
        {
            get => _manifest;
            set
            {
                _manifest = value;
                _assessed = null;
                string path = value != null ? AssetDatabase.GetAssetPath(value) : "";
                Remembered = string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path);
                if (_pick != null) _pick.SetValueWithoutNotify(value);
                if (value != null) Assess();
                else
                {
                    Read();
                    Refresh();
                }
            }
        }

        /// <summary>The assessment it shows; null before one (no manifest, or a plan that cannot be read).</summary>
        public ManifestAssessment Assessed => _assessed;

        /// <summary>The lines its table shows now: the plan's steps (their rows under them) the search and the Issues view leave in.</summary>
        public IReadOnlyList<ManifestLines.Line> Lines => _shown;

        /// <summary>What its Settings panel shows (<see cref="ManifestLines.SettingsLine"/>); null with no plan.</summary>
        public ManifestLines.Line Settings => _task;

        /// <summary>
        /// Whether the detail shows the Settings panel (the toolbar's Settings): the manifest's files, the task's settings (the
        /// rig, the debug tools), what it builds once, each behavior's switch, eye and values for every row, and the edits that fit
        /// no row. Choosing a line in the table shows that line again.
        /// </summary>
        public bool SettingsOpen
        {
            get => _settingsOpen;
            set => OpenSettings(value);
        }

        /// <summary>Whether the table shows only the steps with something to say (Hide > Steps With Nothing to Do): a view alone, Assess and Build still take every step.</summary>
        public bool IssuesOnly
        {
            get => EditorPrefs.GetBool(IssuesKey, false);
            set
            {
                EditorPrefs.SetBool(IssuesKey, value);
                Refresh();
            }
        }

        /// <summary>Whether it assesses by itself as the scene changes (while an assessment is quick enough: <see cref="AutoAssessBudget"/>).</summary>
        public bool AutoAssess
        {
            get => EditorPrefs.GetBool(AutoKey, true);
            set => EditorPrefs.SetBool(AutoKey, value);
        }

        /// <summary>Whether selecting an object in the scene selects the row that holds it.</summary>
        public bool FollowSelection
        {
            get => EditorPrefs.GetBool(FollowKey, true);
            set => EditorPrefs.SetBool(FollowKey, value);
        }

        /// <summary>The most characters a chip's quoted label shows (<see cref="ManifestLines.Clip"/>; 0: the whole), the rest in its tooltip: Options > Chip Labels.</summary>
        public int ChipLabelLength
        {
            get => EditorPrefs.GetInt(ChipLabelKey, DefaultChipLabel);
            set
            {
                EditorPrefs.SetInt(ChipLabelKey, Math.Max(TypeOnly, value));
                _tree?.RefreshItems();
            }
        }

        /// <summary>Whether an object's row shows its whole path, read by its end: its parents faded (cut from the start where the
        /// column is narrow), its own name bold. Off: its own name alone, plain.</summary>
        public bool LongNames
        {
            get => EditorPrefs.GetBool(LongNamesKey, false);
            set
            {
                EditorPrefs.SetBool(LongNamesKey, value);
                _tree?.RefreshItems();
            }
        }

        /// <summary>
        /// Whether the table shows the chips of <paramref name="behavior"/>'s family: a person's choice on the Settings card of
        /// it, else its word's (<see cref="SheetWord.Hidden"/>: hidden until needed). A chip that needs a look shows whatever
        /// (<see cref="InTable"/>).
        /// </summary>
        /// <param name="behavior">A behavior, or its family.</param>
        public static bool ShowsInTable(string behavior)
        {
            string family = ManifestBehaviors.FamilyOf(behavior);
            if (EditorPrefs.HasKey(ShownKey + family)) return EditorPrefs.GetBool(ShownKey + family);
            return !ManifestBehaviors.Family(behavior).All(b => SheetWords.Of(b)?.Hidden == true);
        }

        /// <summary>Show or hide the chips of <paramref name="behavior"/>'s family in the table, for this person (a view alone: Build takes them all).</summary>
        /// <param name="behavior">A behavior, or its family.</param>
        /// <param name="shown">Shown.</param>
        public void ShowInTable(string behavior, bool shown)
        {
            EditorPrefs.SetBool(ShownKey + ManifestBehaviors.FamilyOf(behavior), shown);
            _tree?.RefreshItems();
        }

        /// <summary>
        /// Whether the table shows <paramref name="token"/>'s chip: its behavior shown (<see cref="ShowsInTable"/>), or a chip that
        /// needs a look whatever (a warning or an error said of it, an edit, turned off here, one going to a step it names).
        /// </summary>
        /// <param name="token">A behavior of a line.</param>
        public static bool InTable(ManifestLines.Token token)
            => (token.Edited && EditedShows) || token.off || token.Level == "warn" || token.Level == "error"
               || !string.IsNullOrEmpty(token.sheetRow?.to) || ShowsInTable(token.behavior);

        /// <summary>Whether a hidden behavior's chip shows where it holds an edit (Options > Show Edited Hidden Behaviors; on by default).</summary>
        public static bool EditedShows
        {
            get => EditorPrefs.GetBool(EditedShowKey, true);
            set => EditorPrefs.SetBool(EditedShowKey, value);
        }

        /// <summary>What Build does where the sheet, its settings or its delivery changed since the plan was read (<see cref="ManifestsActions.Stale"/>).</summary>
        public enum SheetChanged
        {
            /// <summary>Ask which to build.</summary>
            Ask,
            /// <summary>Read the sheet again (<see cref="ManifestsActions.ReadAgain"/>), then build what it says now.</summary>
            BuildUpdated,
            /// <summary>Build the plan as it was read.</summary>
            BuildLoaded,
        }

        /// <summary>
        /// What Build does where the sheet changed since its plan was read: kept per person on this machine, set by the question's
        /// "Don't ask again" and set back in the window's menu (When the Sheet Changed).
        /// </summary>
        public SheetChanged WhenSheetChanged
        {
            get => (SheetChanged)EditorPrefs.GetInt(WhenChangedKey, (int)SheetChanged.Ask);
            set => EditorPrefs.SetInt(WhenChangedKey, (int)value);
        }

        // -- the window's own life ------------------------------------------------------------

        void OnEnable()
        {
            ObjectChangeEvents.changesPublished += OnChanges;
            EditorApplication.hierarchyChanged += Touched;
            EditorApplication.projectChanged += Touched;
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorSceneManager.activeSceneChangedInEditMode += OnSceneChanged;
            Selection.selectionChanged += OnSceneSelection;
        }

        void OnDisable()
        {
            ObjectChangeEvents.changesPublished -= OnChanges;
            EditorApplication.hierarchyChanged -= Touched;
            EditorApplication.projectChanged -= Touched;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorSceneManager.activeSceneChangedInEditMode -= OnSceneChanged;
            Selection.selectionChanged -= OnSceneSelection;
            ForgetDetail();
        }

        void OnChanges(ref ObjectChangeEventStream stream) => Touched();

        void OnSceneChanged(Scene from, Scene to)
        {
            if (!ShowSceneOwn(to)) Touched();
        }

        // The manifest the window was last set to, by its GUID, kept with the project (its user settings): another
        // project has other manifests. It was an editor preference, one for every project on the machine, so a project
        // opened later came up showing whatever manifest of that GUID it had (a copy from weeks before), or none.
        static string Remembered
        {
            get => EditorUserSettings.GetConfigValue(ManifestKey) ?? "";
            set => EditorUserSettings.SetConfigValue(ManifestKey, value ?? "");
        }

        // Show the manifest whose scene the open one is, where the window shows another's or none: a scene a person
        // opens is the task they work on. False where it shows it already, no manifest names the scene, or two do (a
        // person picks).
        bool ShowSceneOwn(Scene open)
        {
            if (string.IsNullOrEmpty(open.path) || _manifest != null && _manifest.scene == open.path) return false;
            Manifest own = null;
            foreach (string guid in AssetDatabase.FindAssets($"t:{typeof(Manifest).FullName}"))
            {
                Manifest each = AssetDatabase.LoadAssetAtPath<Manifest>(AssetDatabase.GUIDToAssetPath(guid));
                if (each == null || each.scene != open.path) continue;
                if (own != null) return false;
                own = each;
            }
            if (own == null) return false;
            Manifest = own;
            return true;
        }

        void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode) Touched();
        }

        // Something the assessment reads changed (the scene, the plan's file, the manifest): it is stale from now.
        void Touched()
        {
            // A part adjusted in the scene: what moves there is the pose and the person's move, assessed as the session ends.
            if (_busy || _manifest == null || AdjustSession.Current != null || EditorApplication.timeSinceStartup < _quietUntil) return;
            _stale = true;
            _touchedAt = EditorApplication.timeSinceStartup;
        }

        // Each tick: a stale assessment is run again once the scene has rested, where the window does so by itself.
        void Tick()
        {
            if (!_stale || _busy || _manifest == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.timeSinceStartup - _touchedAt < Settle) return;
            if (AutoAssess && _assessSeconds <= AutoAssessBudget) Assess();
            else if (_summary != null && !_summary.text.EndsWith(StaleNote, StringComparison.Ordinal)) _summary.text += StaleNote;
        }

        const string StaleNote = "  •  the scene changed: Assess";

        // -- what a person does ---------------------------------------------------------------

        /// <summary>Check every row against the open scene (<see cref="ManifestsActions.Assess(Manifest, OpContext)"/>).</summary>
        public void Assess()
        {
            if (_closing) return;  // a value kept as the window goes: nobody is left to show an assessment to
            AdjustSession.Current?.Done();  // never assess a posed scene: the session keeps the move and puts the scene back first
            Restore();
            if (_manifest == null) return;
            var watch = Stopwatch.StartNew();
            _busy = true;
            try
            {
                Read();
                _assessed = ManifestsActions.Assess(_manifest, new OpContext());
            }
            finally
            {
                Done();
            }
            _assessSeconds = watch.Elapsed.TotalSeconds;
            Refresh();
        }

        /// <summary>
        /// Build the manifest in the open scene (<see cref="ManifestsActions.Build(Manifest, OpContext, IEnumerable{string})"/>),
        /// keeping what a person adjusted, as one undo step; then assess again. Where the sheet changed since its plan was read,
        /// it first reads it again or not, as <see cref="WhenSheetChanged"/> says or the person answers; a read that fails
        /// builds nothing, and its notices say why.
        /// </summary>
        /// <param name="only">The steps to build, by ID; null: every step.</param>
        public void Build(IEnumerable<string> only = null)
        {
            if (_manifest == null || !UpdatedAsChosen()) return;
            // A first build makes the manifest's scene and builds there, which replaces the open one: its changes saved first, as
            // the person says (built in the open scene, another's, it was never saved as the manifest's).
            if (ManifestsActions.MakesItsScene(_manifest))
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Reset(discard: false);
                return;
            }
            // A manifest with a scene of its own builds there: another open scene (the template's, which Unity opens again at its
            // start) is left, its changes saved as the person says. Built into that one, the course stood beside its realtime
            // light and volume, shadows over the delivery's baked light, and its own scene, the lit one, was never opened.
            if (!InItsScene()) return;
            List<string> steps = only == null ? null : only.ToList();
            _busy = true;
            try
            {
                Run(steps == null ? "Build Manifest" : $"Build {string.Join(", ", steps)}", run => ManifestsActions.Build(_manifest, run, steps));
            }
            finally
            {
                Done();
            }
            Assess();
        }

        // Where the sheet changed since its plan was read (and it can be read again from here), read it again or not, as
        // WhenSheetChanged says or the person answers. False: canceled, or the read failed.
        bool UpdatedAsChosen()
        {
            Read();
            if (!MayReadFirst()) return true;
            SheetChanged choice = WhenSheetChanged;
            if (choice == SheetChanged.Ask)
            {
                (SheetChanged answer, bool keep)? asked = AskWhenChanged(_changed);
                if (asked == null) return false;
                choice = asked.Value.answer;
                if (asked.Value.keep) WhenSheetChanged = choice;
            }
            if (choice != SheetChanged.BuildUpdated) return true;
            bool read;
            _busy = true;
            try
            {
                read = Run("Read the Sheet Again", run => ReadSheet(_manifest, run));
            }
            finally
            {
                Done();
            }
            if (!read) Assess();  // nothing built: the notices say why
            return read;
        }

        // Whether a build may read the sheet again first: it changed since its plan was read, it can be read from here, and the
        // person did not choose to build it as it was read.
        bool MayReadFirst() => _manifest != null && _changed.Length > 0 && WhenSheetChanged != SheetChanged.BuildLoaded
                               && ManifestsActions.Readable(_manifest);

        // What Build does with a changed sheet, in words: the notice and the Build button's tooltip say it.
        string WhatBuildDoes() => !MayReadFirst() ? "read it again, then Build"
            : WhenSheetChanged == SheetChanged.Ask ? "Build asks whether to read it again first"
            : "Build reads it again first";

        /// <summary>
        /// The question a build asks where the sheet changed (what changed, in a sentence): the answer, and whether to keep it;
        /// null: canceled. Tests stand in for the person; with nobody to ask (batch mode) the plan builds as it was read.
        /// </summary>
        internal static Func<string, (SheetChanged answer, bool keep)?> AskWhenChanged = AskPerson;

        /// <summary>How a build reads the sheet again: the feature's action. Tests stand in for the reader.</summary>
        internal static Func<Manifest, OpContext, bool> ReadSheet = (manifest, ctx) => ManifestsActions.ReadAgain(manifest, ctx);

        static (SheetChanged answer, bool keep)? AskPerson(string why)
        {
            if (Application.isBatchMode) return (SheetChanged.BuildLoaded, false);
            int answer = ChoiceDialog.Ask("The Sheet Changed",
                $"{char.ToUpper(why[0])}{why.Substring(1)}.\nThe updated sheet is read again before it builds.",
                new[] { "Build the Updated Sheet", "Build the Loaded Sheet" }, "Don't ask again",
                "Kept on this machine; the window's menu sets it back (When the Sheet Changed).", out bool keep);
            if (answer < 0) return null;
            return (answer == 0 ? SheetChanged.BuildUpdated : SheetChanged.BuildLoaded, keep);
        }

        /// <summary>
        /// Read the manifest's sheet again and stage it into this project (<see cref="ManifestsActions.ReadAgain"/>), then
        /// show it as it now reads: what a build would change. No terminal: the reader is run from here; where it cannot
        /// be, the notice says why and the command is there to copy.
        /// </summary>
        public void ReadAgain()
        {
            if (_manifest == null) return;
            _busy = true;
            try
            {
                Run("Read the Sheet Again", run => ManifestsActions.ReadAgain(_manifest, run));
            }
            finally
            {
                Done();
            }
            Assess();
        }

        /// <summary>
        /// Build the manifest anew in a new scene (<see cref="ManifestsActions.Reset"/>), as one undo step; then assess. What
        /// keeps it from being built (a locked step, no delivery, a setup that failed) is said in the window's notices
        /// (<see cref="Reported"/>) and the Console.
        /// </summary>
        /// <param name="discard">Discard a person's adjustments first.</param>
        public void Reset(bool discard)
        {
            if (_manifest == null) return;
            _busy = true;
            try
            {
                Run("Build in a New Scene", run => ManifestsActions.Reset(_manifest, discard, run));
            }
            finally
            {
                Done();
            }
            Assess();
        }

        /// <summary>Lock or unlock steps (<see cref="ManifestsActions.SetLocked"/>): a build leaves a locked step as it is.</summary>
        /// <param name="steps">Step IDs.</param>
        /// <param name="locked">Lock them (true) or unlock them.</param>
        public void SetLocked(IEnumerable<string> steps, bool locked)
        {
            if (_manifest == null) return;
            List<string> ids = steps.ToList();
            Run(locked ? "Lock Steps" : "Unlock Steps", run => ManifestsActions.SetLocked(_manifest, ids, locked, run));
            Assess();
        }

        /// <summary>Whether <paramref name="behavior"/> is off for the manifest (<see cref="Manifest.off"/>).</summary>
        /// <param name="behavior">A behavior's name.</param>
        public bool IsOff(string behavior) => _manifest != null && _manifest.IsOff(behavior);

        /// <summary>
        /// Turn <paramref name="behavior"/> and the rest of its family (<see cref="ManifestBehaviors.Family"/>: Fade's
        /// in and out) off for the manifest, or on again (<see cref="ManifestsActions.SetOff"/>); then assess.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        /// <param name="off">Turn it off (true) or on again.</param>
        public void SetOff(string behavior, bool off)
        {
            if (_manifest == null) return;
            string label = ManifestLines.BehaviorLabel(ManifestBehaviors.FamilyOf(behavior));
            IReadOnlyList<string> family = ManifestBehaviors.Family(behavior);
            Run(off ? $"Turn {label} Off" : $"Turn {label} On", run => ManifestsActions.SetOff(_manifest, family, off, run));
            Assess();
        }

        // The behaviors the plan uses, one per family (the first it uses, by name): what the menu and the Settings panel each
        // offer one switch for.
        IEnumerable<string> UsedFamilies()
        {
            var seen = new HashSet<string>();
            foreach (string name in ManifestBehaviors.Names())
                if (Uses(name) && seen.Add(ManifestBehaviors.FamilyOf(name))) yield return name;
        }

        // What a family's switch does: each of its behaviors' own words.
        static string AboutFamily(string behavior)
            => string.Join("\n", ManifestBehaviors.Family(behavior).Select(b => ManifestBehaviors.Mark(b)?.About ?? "").Where(a => a.Length > 0));

        /// <summary>
        /// Give the object of <paramref name="line"/> the behavior <paramref name="behavior"/> in its step, or
        /// take it away (<see cref="ManifestsActions.SetAssigned"/>: an edit the manifest keeps); then assess.
        /// </summary>
        /// <param name="line">An object's line.</param>
        /// <param name="behavior">A behavior's name.</param>
        /// <param name="on">The object has it (true) or not.</param>
        public void Assign(ManifestLines.Line line, string behavior, bool on)
            => Assign(line, new Dictionary<string, bool> { [behavior] = on });

        /// <summary>Give <paramref name="line"/>'s object one row of <paramref name="behavior"/>, or take it away (<paramref name="row"/>: its place among the step's rows in the sheet; -1: every row of it), as one edit; then assess.</summary>
        /// <param name="line">The line.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="on">The object has it.</param>
        /// <param name="row">Which of the step's rows of the sheet; -1: every row of it the object has.</param>
        public void Assign(ManifestLines.Line line, string behavior, bool on, int row)
        {
            if (_manifest == null || line == null) return;
            string target = line.IsStep ? "" : line.target;
            Run($"{(on ? "Give " : "Take ")}{ManifestLines.BehaviorLabel(behavior)} {(line.IsStep ? line.step : line.description)}",
                run => ManifestsActions.SetAssigned(_manifest, line.step, target, behavior, on, run, row));
            Assess();
        }

        /// <summary>
        /// Give the object of <paramref name="line"/> each behavior of <paramref name="behaviors"/> marked true and
        /// take away each marked false, as one edit (one undo); then assess.
        /// </summary>
        /// <param name="line">An object's line.</param>
        /// <param name="behaviors">Each behavior's name, and whether the object has it.</param>
        public void Assign(ManifestLines.Line line, IReadOnlyDictionary<string, bool> behaviors)
        {
            if (_manifest == null || line == null || behaviors == null || behaviors.Count == 0) return;
            string what = behaviors.Count == 1
                ? (behaviors.First().Value ? "Give " : "Take ") + ChoiceLabel(behaviors.First().Key)
                : $"Change {behaviors.Count} Behaviors of";
            string target = line.IsStep ? "" : line.target;  // a step's own: the behaviors that name no object
            Run($"{what} {(line.IsStep ? line.step : line.description)}", run =>
            {
                foreach (var pair in behaviors)
                {
                    // A child is its block with settings, as a sheet writes them (pythontk's children): the row given here
                    // carries them, and the cells it fills are its row's own fields; its block reads it as a sheet's row.
                    var (behavior, child) = Choice(pair.Key);
                    ManifestsActions.SetAssigned(_manifest, line.step, target, behavior, pair.Value, run, settings: child?.Settings);
                    if (!pair.Value || child == null) continue;
                    foreach (var (cell, value) in child.Cells)
                        ManifestsActions.SetRowField(_manifest, line.step, target, behavior, cell, value, run);
                }
            });
            Assess();
        }

        // What the + offers is a block, or one of its children: "block\nchild" (SheetWords' children of the block).
        const char ChildMark = '\n';

        // The block a + choice gives, and the child of it where one was chosen (null: the block as it is).
        static (string behavior, SheetChild child) Choice(string key)
        {
            int at = key.IndexOf(ChildMark);
            if (at < 0) return (key, null);
            string block = key.Substring(0, at), name = key.Substring(at + 1);
            return (block, SheetWords.Of(block)?.Children.FirstOrDefault(c => c.Name == name));
        }

        // A + choice as its chip says it: the block, then the child's name.
        static string ChoiceLabel(string key)
        {
            var (behavior, child) = Choice(key);
            return ManifestLines.BehaviorLabel(behavior) + (child != null ? " " + child.Name : "");
        }



        // Whether the plan, or an edit of the manifest's, has a row of behavior.
        bool Uses(string behavior)
        {
            if (_plan != null)
                foreach (var step in _plan.steps)
                    if (step.actions != null && step.actions.Exists(a => ManifestBehaviors.Same(a.behavior, behavior))) return true;
            return _manifest != null && _manifest.edits.Exists(e => e != null && ManifestBehaviors.Same(e.behavior, behavior));
        }

        // Run an action as a menu item does (one undo step, a progress bar, its issues in the Console), keeping what it said
        // that no row says as the window's notices until the next run: each issue but a row's own (unresolved, unsupported,
        // and whatever the run's assessment says on a row, a step or what the steps share: a kit's note on a spot or a fade).
        T Run<T>(string title, Func<OpContext, T> action)
        {
            AdjustSession.Current?.Done();  // never build or change a posed scene: the session keeps the move and puts the scene back first
            OpContext used = null;
            T result = OpContext.RunMenu(title, ctx =>
            {
                used = ctx;
                return action(ctx);
            });
            _said.Clear();
            var assessed = result as ManifestAssessment;  // a build's: what it says on its rows is theirs
            if (used != null)
                foreach (Issue issue in used.Issues)
                    if (issue.code != ManifestsActions.UnresolvedCode && issue.code != ManifestsActions.UnsupportedCode && issue.code != ManifestsActions.NoteCode
                        && (assessed == null || !assessed.Says(issue.message)) && !_said.Exists(said => said.message == issue.message))
                        _said.Add(issue);
            return result;
        }

        void Run(string title, Action<OpContext> action) => Run<object>(title, ctx =>
        {
            action(ctx);
            return null;
        });

        /// <summary>
        /// What the window's last run said that no row of the table says (a refusal, a setup that failed): shown as its notices until the
        /// next run, each with its severity's mark.
        /// </summary>
        public IReadOnlyList<Issue> Reported => _said;

        /// <summary>
        /// Stand the scene as a step that uses <paramref name="part"/> finds it, for its Edit in Scene (<see cref="PlacedSpotTool"/>):
        /// where a row of an open manifest placed it (<see cref="ManifestsActions.Placing"/>), at the step the window's
        /// selection is in where that is one of them, else the plan's first; assessed again as it ends, the move shown as an
        /// adjustment. Nothing where none did: the spot moves in the scene as it stands. A refusal shows in the Scene view.
        /// </summary>
        /// <param name="part">The spot.</param>
        /// <returns>The session; null where none began.</returns>
        internal static AdjustSession StageFor(Transform part)
        {
            if (part == null) return null;
            foreach (ManifestWindow window in Resources.FindObjectsOfTypeAll<ManifestWindow>())
            {
                if (window._manifest == null) continue;
                var picks = ManifestsActions.Placing(window._manifest, part);
                if (picks.Count == 0) continue;
                string at = window._tree == null ? null : window.Chosen().Select(l => l.step).FirstOrDefault();
                int chosen = Math.Max(0, picks.ToList().FindIndex(p => p.step == at));
                AdjustSession session = AdjustSession.Begin(window._manifest, picks, chosen, _ => { if (window != null) window.Assess(); }, out string refusal);
                if (session == null && SceneView.lastActiveSceneView != null)
                    SceneView.lastActiveSceneView.ShowNotification(new GUIContent($"Edit in Scene: {refusal}"));
                return session;
            }
            return null;
        }

        // What a part's Edit opens: its inspector, and what of it a person changed in the scene (kept by every build).
        string EditTip(Object part)
        {
            List<ManifestAdjustment> own = _assessed == null || !(part is Component) ? null : _assessed.adjusted.FindAll(each => each.part == part);
            return TooltipFormat.Of(PartName(part)).Says("Opens its inspector. Your changes to it survive every build.")
                .Note(own != null && own.Count > 0 ? "Changed in the scene: " + string.Join("; ", own.ConvertAll(each => each.Text())) : "");
        }

        // Whether behavior has settings for every row of it (its kit's, its suffix settings aside; a shared one with its link).
        static bool HasKitSettings(string behavior)
            => ManifestBehaviors.SettingsOf(behavior) != null && ManifestBehaviors.Mark(behavior)?.KitSettings().Length > 0;

        // What a line's behaviors offer in menu: each one ticked while the object has it, and what else it can be
        // given, as a checkbox list that stays open (what was ticked is one edit as it closes, as the producer's manifest's
        // local edit is); then what each built, to inspect (its values are its component's, in the detail).
        void BehaviorEntries(ManifestLines.Line line, WindowMenu menu)
        {
            if (_manifest == null || line == null) return;
            var seen = new HashSet<string>();
            {
                var wanted = new Dictionary<string, bool>();
                void Want(string behavior, bool had, bool on)
                {
                    if (on == had) wanted.Remove(behavior);
                    else wanted[behavior] = on;
                }
                foreach (ManifestLines.Token token in line.tokens)
                {
                    if (!seen.Add(token.behavior)) continue;
                    string behavior = token.behavior;
                    bool had = !token.off;
                    if (token.offEverywhere) menu.Item($"Behaviors/{token.label}", null, tooltip: "Turned off for every row: the window's menu, Build These Behaviors.", hint: "off everywhere");
                    else menu.Toggle($"Behaviors/{token.label}", had, on => Want(behavior, had, on), token.tooltip,
                                     token.added ? "added here" : token.off ? "taken away here" : ManifestStatus.Label(token.status));
                }
                AddEntries(menu, line, Unkeyed(seen), behavior => Want(behavior, false, true), behavior => Want(behavior, false, false), "Add · ");
                menu.Closed += () =>
                {
                    if (wanted.Count > 0) Assign(line, wanted);
                };
            }
            int own = ManifestsActions.Revert(_manifest, line.step, line.IsStep ? null : line.target, new OpContext(dryRun: true));  // what Revert drops
            if (own > 0)
                menu.Item($"Revert '{(line.IsStep ? line.step : line.description)}'", () => RevertEdits(line.step, line.IsStep ? null : line.target),
                          tooltip: line.IsStep ? "Drop this step's edits: its rows as the sheet writes them, no object's own values, the sheet's Notes."
                                               : "Drop this object's edits in its step: its behaviors as the sheet gives them, no values of its own, the sheet's Notes.",
                          hint: $"{own} edit{(own == 1 ? "" : "s")}");
            if (!line.IsStep)
            {
                var placed = Parts(line).OfType<Component>().ToList();
                int again = placed.Count == 0 ? 0 : ManifestsActions.PlaceAgain(_manifest, placed, new OpContext(dryRun: true));
                if (again > 0)
                    menu.Item("Place Again", () => PlaceAgain(placed),
                              tooltip: "Search anew for where what this row placed stands (a viewpoint, an arrow, a picture's camera), then build: " +
                                       "its first placement, and any move of it, go. Otherwise it keeps where it was first placed.",
                              hint: $"{again} spot{(again == 1 ? "" : "s")}");
            }
            menu.Separator();
            seen.Clear();
            foreach (ManifestLines.Token token in line.tokens)
            {
                if (!seen.Add(token.behavior)) continue;
                foreach (Object part in Parts(line, token).Take(6))
                {
                    Object each = part;
                    menu.Item($"Properties…/{token.label}", () => EditorUtility.OpenPropertyEditor(each),
                              tooltip: "Its own editor, in a window of its own.", hint: PartName(each));
                }
            }
        }

        /// <summary>
        /// Give <paramref name="target"/> its own setting <paramref name="name"/> for <paramref name="behavior"/> in <paramref name="step"/>
        /// (<see cref="ManifestsActions.SetTune"/>; null: its kit's again), as one undo; then assess.
        /// </summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object; empty: the step's own row.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="name">A setting's name.</param>
        /// <param name="value">Its value as text; null: its kit's again.</param>
        /// <param name="row">Which of the step's rows of the sheet; -1: every row, or one added here.</param>
        public void SetTune(string step, string target, string behavior, string name, string value, int row = -1)
        {
            if (_manifest == null) return;
            Run($"Set {ObjectNames.NicifyVariableName(name)}", run => ManifestsActions.SetTune(_manifest, step, target, behavior, name, value, run, row));
            Assess();
        }

        /// <summary>
        /// Give <paramref name="target"/>'s row of <paramref name="behavior"/> in <paramref name="step"/> its own field <paramref name="name"/>
        /// (<see cref="ManifestsActions.SetRowField"/>; null: the sheet's again), as one undo; then assess.
        /// </summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object; empty: the step's own row.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="name">A row field's name.</param>
        /// <param name="value">Its value as text; null: the sheet's again.</param>
        /// <param name="row">Which of the step's rows of the sheet; -1: every row, or one added here.</param>
        public void SetRowField(string step, string target, string behavior, string name, string value, int row = -1)
        {
            if (_manifest == null) return;
            Run($"Set {ObjectNames.NicifyVariableName(name)}", run => ManifestsActions.SetRowField(_manifest, step, target, behavior, name, value, run, row));
            Assess();
        }

        // What a line's component of a behavior offers (ManifestsActions.Offered): the object's own settings, or its row's as a whole.
        string[] Offered(ManifestLines.Line line, ManifestLines.Token token, bool wholeRow = false)
            => ManifestsActions.Offered(_manifest, line.step, line.IsStep ? "" : line.target, token.behavior, token.added ? -1 : token.source, wholeRow);

        /// <summary>Have what <paramref name="parts"/> placed by a search placed anew, then build (<see cref="ManifestsActions.PlaceAgain(Manifest, IEnumerable{Component}, OpContext)"/>).</summary>
        /// <param name="parts">Parts of the open scene a row holds.</param>
        public void PlaceAgain(IEnumerable<Component> parts)
        {
            Run("Place Again", run => ManifestsActions.PlaceAgain(_manifest, parts, run));
            Build();
        }

        /// <summary>Drop the manifest's edits of <paramref name="step"/>'s <paramref name="target"/> (null: all of the step's; both null: every edit), as one undo; then assess.</summary>
        /// <param name="step">The step's ID; null: every step.</param>
        /// <param name="target">The object, as the sheet's rows name it; null: every object of the step.</param>
        public void RevertEdits(string step, string target)
        {
            if (_manifest == null) return;
            Run("Revert to Sheet", run => ManifestsActions.Revert(_manifest, step, target, run));
            Assess();
        }

        // Show menu under element: its top left at the element's bottom left, or above it where there is no room below.
        void ShowUnder(WindowMenu menu, VisualElement element) => menu.Show(rootVisualElement, element.worldBound);

        // The manifest read again where it was unloaded under the window (a new scene unloads an asset nothing in it
        // holds): the one the window was last set to, by its remembered GUID.
        void Restore()
        {
            if (_manifest != null) return;
            string guid = Remembered;
            if (string.IsNullOrEmpty(guid)) return;
            _manifest = AssetDatabase.LoadAssetAtPath<Manifest>(AssetDatabase.GUIDToAssetPath(guid));
            if (_pick != null) _pick.SetValueWithoutNotify(_manifest);
        }

        // The manifest's plan, read again, and whether what it was read from has changed since.
        void Read()
        {
            _refusal = null;
            _plan = _manifest == null ? null : ManifestsActions.Plan(_manifest, out _refusal);
            string why = "";
            bool stale = _manifest != null && ManifestsActions.Stale(_manifest, out why);
            _changed = stale ? why : "";
            _unchecked = stale ? "" : why;
        }

        // A run of the window's own ended: the changes it published are its own, not a person's.
        void Done()
        {
            _busy = false;
            _stale = false;
            _quietUntil = EditorApplication.timeSinceStartup + Quiet;
        }

        // Build in a New Scene, asked first: what the menu's entry and its key do.
        internal void AskReset()
        {
            if (_manifest == null) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int choice = EditorUtility.DisplayDialogComplex("Build in a New Scene",
                "Build the manifest anew in a new scene. Keep what you adjusted in this one (the spots its kits placed), or discard it?",
                "Keep adjustments", "Cancel", "Discard adjustments");
            if (choice != 1) Reset(discard: choice == 2);
        }

        void NewFromPlan()
        {
            string picked = EditorUtility.OpenFilePanel("The plan (the JSON the sheet's reader writes)", "Assets", "json");
            if (string.IsNullOrEmpty(picked)) return;
            string full = Path.GetFullPath(picked).Replace('\\', '/');
            string assets = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            var plan = full.StartsWith(assets, StringComparison.OrdinalIgnoreCase)
                ? AssetDatabase.LoadAssetAtPath<TextAsset>("Assets" + full.Substring(assets.Length))
                : null;
            if (plan == null)
            {
                EditorUtility.DisplayDialog("New Manifest", "Pick a plan under this project's Assets folder: stage it there first, with its delivery.", "OK");
                return;
            }
            Manifest made = Run("New Manifest", run => ManifestsActions.Create(plan, run));
            if (made != null) Manifest = made;
        }

        // -- the layout -----------------------------------------------------------------------

        void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            EditorLook.Apply(root);
            root.AddToClassList("manifest");
            var look = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (look != null) root.styleSheets.Add(look);

            // The window's tab says what it is: its first row is the manifest, its actions, help and the menu.
            var source = new Toolbar();
            source.AddToClassList("manifest__bar");
            // Read Again, left of the field it brings up to date: shown only while the sheet changed since it was read, or
            // its plan will not load and reading it again may mend it (ShowSource).
            _reread = new ToolbarButton(ReadAgain) { name = "reread", text = "↻ Read Again" };
            ToolShortcuts.Name(_reread, ManifestShortcuts.ReadId, () => _rereadTip);
            _reread.AddToClassList("manifest__reread");
            _reread.style.display = DisplayStyle.None;
            source.Add(_reread);
            _pick = new ObjectField { objectType = typeof(Manifest), allowSceneObjects = false, tooltip = "The manifest: its plan (the sheet as read), its delivery, its scene and settings." };
            _pick.style.flexGrow = 1;
            _pick.RegisterValueChangedCallback(e => Manifest = e.newValue as Manifest);
            source.Add(_pick);
            source.Add(new ToolbarButton(NewFromPlan) { text = "New…", tooltip = "Make a manifest from a plan (the JSON the sheet's reader writes), beside it." });
            _settingsButton = new ToolbarButton(() => OpenSettings(!_settingsOpen))
            {
                name = "settings", text = "Settings",
                tooltip = "The manifest's files, the task's settings (the rig, the debug tools), what it builds once, and each behavior's " +
                          "switch, eye and values for every row. Choosing a line shows that line again.",
            };
            _settingsButton.AddToClassList("manifest__settings");
            source.Add(_settingsButton);
            source.Add(new ToolbarButton(() =>
            {
                _helpOpen = !_helpOpen;
                _help.style.display = _helpOpen ? DisplayStyle.Flex : DisplayStyle.None;
            })
            { text = "?", tooltip = "How the manifest is used, in short." });
            var menu = new ToolbarButton { text = "≡", tooltip = "The manifest's own actions, each behavior's switch and this window's options." };
            menu.clicked += () => ShowUnder(TitleMenu(), menu);
            source.Add(menu);
            root.Add(source);

            _help = new HelpBox(
                "1. Make a manifest (Create > unitytk > Manifest) and, in Settings, Read the Sheet With: its sheet, its template and " +
                "the delivery's files. Read Again reads the sheet into a plan and stages it, the delivery and the sounds beside the " +
                "manifest; read it again whenever the sheet or the delivery changes. New... makes one from a plan staged in a terminal.\n" +
                "2. Settings holds what the sheet is read with, its plan, delivery and scene, the task's settings, what it builds " +
                "once and each behavior's values for every row. The table is the sheet alone.\n" +
                "3. Each row shows where it stands in the open scene; hover it for why, select it for its parts. Assess checks again.\n" +
                "4. Build brings the scene in line with the sheet. Move what it placed and Build again: your adjustments are kept. " +
                "A row's right-click menu leads with its own fix; a locked step is left as it is.\n" +
                "It builds what the sheet and Settings outline, and nothing else: the delivery's content (models, " +
                "materials, bakes), the scene's own lights and cameras and the project's settings are out of its scope.",
                HelpBoxMessageType.Info);
            _help.style.display = DisplayStyle.None;
            root.Add(_help);

            _source = new Label { enableRichText = true };
            _source.AddToClassList("manifest__source");
            root.Add(_source);
            _notices = new VisualElement();
            root.Add(_notices);

            _empty = new Label("Pick a manifest above, or New... to make one from a plan (the JSON the sheet's reader writes, staged under Assets with its delivery).")
            {
                style = { whiteSpace = WhiteSpace.Normal, marginLeft = 8, marginTop = 12, marginRight = 8, opacity = 0.8f },
            };
            root.Add(_empty);

            _body = new VisualElement { style = { flexGrow = 1 } };
            root.Add(_body);

            var view = new Toolbar();
            view.Add(ViewMenu("Select", "Select rows in the table, or the rows' objects in the scene.",
                ("Rows with Issues", () => SelectLines(l => l.label.Length > 0 || !l.Quiet)),
                ("Rows with Edits", () => SelectLines(l => l.OwnEdited)),
                ("Rows to Build", () => SelectLines(l => l.status == ManifestStatus.Missing || l.status == ManifestStatus.Update)),
                ("All", () => SelectLines(_ => true)),
                ("None", () => _tree.ClearSelection()),
                (null, null),
                ("The Rows' Objects in the Scene", () => SelectInScene(Chosen(), frame: false))));
            view.Add(ViewMenu("Expand", "Expand every step, the steps with issues, or the selected ones.",
                ("All", () => _tree.ExpandAll()),
                ("Steps with Issues", () => Expand(l => !l.Quiet, true)),
                ("Steps with Edits", () => Expand(l => l.Edited, true)),
                ("Selected", () => ExpandChosen(true))));
            view.Add(ViewMenu("Collapse", "Collapse every step, the steps without issues, or the selected ones.",
                ("All", () => _tree.CollapseAll()),
                ("Steps without Issues", () => Expand(l => l.Quiet, false)),
                ("Selected", () => ExpandChosen(false))));
            view.Add(ViewMenu("Hide", "Hide the steps with nothing to do: a view alone, Assess and Build still take every step.",
                ("Steps With Nothing to Do", () => IssuesOnly = true)));
            view.Add(ViewMenu("Show", "Show every step again.",
                ("Every Step", () => IssuesOnly = false)));
            _search = new ToolbarSearchField { tooltip = "Show the steps and rows whose words match." };
            _search.RegisterValueChangedCallback(_ => Refresh());
            view.Add(_search);
            _body.Add(view);

            var split = new TwoPaneSplitView(1, 190, TwoPaneSplitViewOrientation.Vertical) { viewDataKey = "unitytk.Manifest.detail" };
            split.style.flexGrow = 1;
            _tree = new MultiColumnTreeView
            {
                fixedItemHeight = 20,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                selectionType = SelectionType.Multiple,
                viewDataKey = "unitytk.Manifest.table",
            };
            _tree.style.minHeight = 60;
            StepColumn();
            StatusColumn();
            Column("Section", 140, l => l.section, quiet: true);
            NameColumn();
            DescriptionColumn();
            BehaviorsColumn();
            Column("Objects", 80, l => l.acts, quiet: true);
            NotesColumn();
            _tree.selectionChanged += _ => OnLinesChosen();
            _tree.RegisterCallback<PointerDownEvent>(OnTablePointerDown, TrickleDown.TrickleDown);
            _tree.itemsChosen += _ =>
            {
                if (_cellEdit == null) SelectInScene(Chosen(), frame: true);  // a cell's double-click edits it instead
            };
            _tree.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button != 1) return;
                WindowMenu menu = RowMenu();
                if (menu == null) return;
                menu.Show(rootVisualElement, e.position);
                e.StopPropagation();
            });
            split.Add(_tree);
            _detail = new ScrollView();
            _detail.AddToClassList("manifest__detail");
            split.Add(_detail);
            _body.Add(split);

            var footer = Row();
            footer.AddToClassList("manifest__foot");
            _summary = new Label { name = "summary" };
            _summary.AddToClassList("manifest__summary");
            footer.Add(_summary);
            var export = new Button { text = "Export", tooltip = "Copy what waits on the sheet's or the delivery's owner, or the table as shown." };
            export.clicked += () => ExportMenu(export);
            footer.Add(export);
            const string assessTip = "Check every row against the open scene: what is built, what a build would change, what waits on a person. Changes nothing.";
            _assess = new Button(Assess) { name = "assess", text = "Assess" };
            // Each button's key as it is bound now, each time it is hovered: a person may change it in Unity's Shortcut Manager.
            ToolShortcuts.Name(_assess, ManifestShortcuts.AssessId, () => assessTip);
            footer.Add(_assess);
            _build = new Button(() => Build()) { name = "build", text = "Build" };
            ToolShortcuts.Name(_build, ManifestShortcuts.BuildId, () => _buildTip);
            _build.AddToClassList("manifest__build");
            footer.Add(_build);
            _body.Add(footer);

            root.schedule.Execute(Tick).Every(200);

            string guid = Remembered;
            if (_manifest == null && !string.IsNullOrEmpty(guid))
                _manifest = AssetDatabase.LoadAssetAtPath<Manifest>(AssetDatabase.GUIDToAssetPath(guid));
            _pick.SetValueWithoutNotify(_manifest);
            if (ShowSceneOwn(SceneManager.GetActiveScene())) return;  // the open scene's own, shown and assessed
            if (_manifest != null) Assess();
            else
            {
                Read();
                Refresh();
            }
        }

        static VisualElement Row() => new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };

        // The manifest's own actions, each behavior's switch for the whole manifest, and the window's options.
        WindowMenu TitleMenu()
        {
            var menu = new WindowMenu();
            bool has = _manifest != null;
            menu.Item("Build in a New Scene…", has ? AskReset : (Action)null, tooltip: "Build the manifest anew in a new scene.",
                      hint: ToolShortcuts.Key(ManifestShortcuts.NewSceneId));
            bool readable = has && ManifestsActions.Readable(_manifest);
            menu.Item("Read the Sheet Again", readable ? ReadAgain : (Action)null,
                      tooltip: "Read the manifest's sheet and its delivery's files again, with what Settings keeps to read them with, and stage them here, as its command does in a terminal. Then Build.",
                      hint: ToolShortcuts.Key(ManifestShortcuts.ReadId));
            menu.Item("Copy the Read Command", readable ? () => EditorGUIUtility.systemCopyBuffer = ManifestsActions.SyncCommand(_manifest) : (Action)null,
                      tooltip: "The same, to run in a terminal yourself (python -m pythontk ops apply sheet.sync --args @<file>: what Settings " +
                               "keeps to read it with, in a file in the project's Temp folder while the editor is open).");
            menu.Item("Open Scene", SceneAsset() != null ? OpenScene : (Action)null, tooltip: "Open the scene the manifest builds.");
            menu.Item("Show Asset", has ? () => EditorGUIUtility.PingObject(_manifest) : (Action)null, tooltip: "Show the manifest's asset in the Project window.");
            int edits = has ? ManifestsActions.Revert(_manifest, ctx: new OpContext(dryRun: true)) : 0;  // what Revert drops
            menu.Item("Revert All Edits", edits > 0 ? () => RevertEdits(null, null) : (Action)null,
                      tooltip: "Build every row as the sheet writes it again: drop each behavior given to or taken from an object here, " +
                               "and each object's own values.",
                      hint: edits > 0 ? $"{edits} edit{(edits == 1 ? "" : "s")}" : "none");
            // Each behavior the plan uses, ticked while the manifest builds it: a tick turns every row of it off, or on.
            foreach (string name in has ? UsedFamilies() : Enumerable.Empty<string>())
            {
                string behavior = name;
                menu.Toggle($"Build These Behaviors/{ManifestLines.BehaviorLabel(ManifestBehaviors.FamilyOf(behavior))}", !IsOff(behavior),
                            on => SetOff(behavior, !on), AboutFamily(behavior), IsOff(behavior) ? "off" : "");
            }
            menu.Item("Options/Shortcuts…", () => { if (!ToolShortcuts.OpenManager()) ShowNotification(new GUIContent(ToolShortcuts.ManagerUnopened)); },
                      tooltip: $"Change this window's keys in Unity's Shortcut Manager: they are listed under {ManifestShortcuts.Prefix.TrimEnd('/')}.",
                      hint: ToolShortcuts.Key(ManifestShortcuts.BuildId));
            menu.Toggle("Options/Assess as the Scene Changes", AutoAssess, on => AutoAssess = on);
            menu.Toggle("Options/Follow Scene Selection", FollowSelection, on => FollowSelection = on);
            menu.Toggle("Options/Show Edited Hidden Behaviors", EditedShows, on =>
                        {
                            EditedShows = on;
                            _tree?.RefreshItems();
                        },
                        "A behavior hidden in the table still shows its chip where it holds an edit.");
            menu.Toggle("Options/Long Names", LongNames, on => LongNames = on,
                        "Show each object's whole path: its parents faded, its own name bold.");
            var lengths = ChipLabelLengths.ToList();
            int labels = lengths.FindIndex(l => l.length == ChipLabelLength);
            menu.Choice("Options/Chip Labels", lengths.Select(l => l.name).ToList(), labels >= 0 ? labels : lengths.FindIndex(l => l.name == "Medium"),
                        i => ChipLabelLength = lengths[i].length,
                        "How much of its row a chip says: Type Only, the behavior alone; Short, Medium and Long cut a quoted label at 10, 14 " +
                        "and 24 characters; Full, every word. The whole is in its tooltip.");
            var changed = new[] { ("Ask", SheetChanged.Ask), ("Build the Updated Sheet", SheetChanged.BuildUpdated), ("Build the Loaded Sheet", SheetChanged.BuildLoaded) };
            menu.Choice("Options/When the Sheet Changed", changed.Select(c => c.Item1).ToList(), Math.Max(0, Array.FindIndex(changed, c => c.Item2 == WhenSheetChanged)),
                        i => WhenSheetChanged = changed[i].Item2,
                        "What Build does when the sheet changed since its plan was read: Ask; Build the Updated Sheet (read it again first); " +
                        "Build the Loaded Sheet (the plan as read; Read the Sheet Again updates it).");
            return menu;
        }

        // A toolbar button opening a menu of entries (a null label: a separator).
        // Each shares the row up to the search field, as the Shot Manifest's view combo boxes do: its name at the left, its
        // arrow at the right.
        ToolbarButton ViewMenu(string text, string tooltip, params (string label, Action run)[] entries)
        {
            var button = new ToolbarButton { tooltip = tooltip };
            button.AddToClassList("unitytk-menu-button");
            button.AddToClassList("manifest__view-menu");
            var name = new Label(text);
            name.AddToClassList("manifest__view-menu-text");
            button.Add(name);
            var arrow = new Label("▾");
            arrow.AddToClassList("manifest__view-menu-arrow");
            button.Add(arrow);
            button.clicked += () =>
            {
                var menu = new WindowMenu();
                foreach (var (label, run) in entries)
                {
                    if (label == null) menu.Separator();
                    else menu.Item(label, run);
                }
                ShowUnder(menu, button);
            };
            return button;
        }

        // The Step column: the line's icon (its state's shape) and, for a step, its ID.
        void StepColumn()
        {
            var column = new Column { name = "step", title = "Step", width = 110 };
            column.makeCell = () =>
            {
                var cell = Row();
                cell.Add(Mark(""));
                cell.Add(new Label { name = "text", style = { unityTextAlign = TextAnchor.MiddleLeft, overflow = Overflow.Hidden, flexShrink = 1 } });
                return cell;
            };
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                SetMark(element.Q<VectorIcon>("mark"), string.IsNullOrEmpty(line.status) ? "" : ManifestStatus.Level(line.status));
                Label text = element.Q<Label>("text");
                text.text = line.IsStep ? line.step : "";
                text.EnableInClassList("manifest-cell--step", line.IsStep);
                element.tooltip = line.tooltip;
                Tint(element, true);
                TreeBranches branches = TreeBranches.Of(element);
                if (branches != null) Branch(branches, index);
                // The row itself: an object's on a darker ground under its step's.
                for (VisualElement up = element.parent; up != null && up != _tree; up = up.parent)
                {
                    if (!up.ClassListContains("unity-multi-column-view__row-container")) continue;
                    up.EnableInClassList("manifest-row--object", !line.IsStep);
                    up.EnableInClassList("manifest-row--step", line.IsStep);
                    break;
                }
            };
            _tree.columns.Add(column);
        }

        // The row at index's place in the tree, as its branches draw it (TreeBranches.Layout): its level, whether it has
        // children and is open, and per cell left of its own whether that cell's line runs on down past it.
        void Branch(TreeBranches branches, int index)
        {
            var tree = _tree.viewController;
            int id = _tree.GetIdForIndex(index);
            int depth = Math.Max(tree.GetIndentationDepth(id), 0);
            var later = new bool[depth];
            int node = id;
            for (int c = depth - 1; c >= 0; c--)
            {
                int parent = tree.GetParentId(node);
                int last = node;
                foreach (int child in tree.GetChildrenIds(parent)) last = child;
                later[c] = last != node;
                node = parent;
            }
            branches.Set(depth, tree.HasChildren(id), _tree.IsExpanded(id), later);
        }

        // A column's cell on the darker ground the Step and Behaviors columns stand on.
        static void Tint(VisualElement cell, bool on)
        {
            if (cell.parent != null) cell.parent.EnableInClassList("manifest-cell--tint", on);
        }

        static Label Cell()
        {
            // Clipped short of the next column, with an ellipsis: a long cell never runs into its neighbor.
            var label = new Label();
            label.AddToClassList("manifest-cell");
            return label;
        }

        void Column(string title, float width, Func<ManifestLines.Line, string> text, bool stretch = false, bool quiet = false)
        {
            var column = new Column { name = title.ToLowerInvariant(), title = title, width = width, stretchable = stretch };
            column.makeCell = () => Cell();
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                var label = (Label)element;
                label.text = text(line);
                label.tooltip = line.tooltip.Length > 0 ? line.tooltip : label.text;
                label.EnableInClassList("manifest-cell--quiet", quiet);
            };
            _tree.columns.Add(column);
        }

        // The Notes column: the sheet's Notes, for people and never built; hidden until shown (the header's menu), as the Shot
        // Manifest's is. Notes this project keeps over the sheet's are an edit: in the edit color, the sheet's on a hover.
        void NotesColumn()
        {
            var column = new Column { name = "notes", title = "Notes", width = 220, stretchable = true, visible = false };
            column.makeCell = () =>
            {
                Label cell = Cell();
                InPlace(cell, _ => Manifest.Cell.Notes);
                return cell;
            };
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                var label = (Label)element;
                label.userData = line;
                label.text = line.notes.Replace('\n', ' ');
                label.tooltip = ManifestLines.NotesTooltip(line);
                label.EnableInClassList("manifest-cell--edited", line.NotesEdited);
            };
            _tree.columns.Add(column);
        }

        // The Status column: the line's state in a few words, in its severity's color.
        void StatusColumn()
        {
            var column = new Column { name = "status", title = "Status", width = 100 };
            column.makeCell = () => Cell();
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                var label = (Label)element;
                label.text = line.label;
                label.tooltip = line.tooltip.Length > 0 ? line.tooltip : ManifestStatus.Help(line.status);
                string level = string.IsNullOrEmpty(line.status) ? "" : ManifestStatus.Level(line.status);
                foreach (string each in ManifestStatus.Levels) label.EnableInClassList("manifest-status--" + each, each == level);
            };
            _tree.columns.Add(column);
        }

        // The Description column: a step's description (its sheet's Description, or this project's own), on one line, the whole on
        // a hover; an object's line holds none. A double-click edits it in place.
        void DescriptionColumn()
        {
            var column = new Column { name = "description", title = "Description", width = 260, stretchable = true };
            column.makeCell = () =>
            {
                Label cell = Cell();
                InPlace(cell, line => line.IsStep ? Manifest.Cell.Description : null);
                return cell;
            };
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                var label = (Label)element;
                label.userData = line;
                label.text = line.IsStep ? line.about.Replace('\n', ' ') : "";
                label.tooltip = line.IsStep ? ManifestLines.CellTooltip(line, Manifest.Cell.Description, line.about) : "";
                label.EnableInClassList("manifest-cell--edited", line.CellEdited(Manifest.Cell.Description));
            };
            _tree.columns.Add(column);
        }

        // The Name column: a step's name (none where its sheet gives it none: its ID is the Step column's); under it each object's
        // own name, set in, or (Long Names) its whole path read by its end: its parents faded and cut from the start where the
        // column is narrow, its own name bold. A double-click edits it in place (an object's: the node its rows act on).
        void NameColumn()
        {
            var column = new Column { name = "name", title = "Name", width = 180, stretchable = true };
            column.makeCell = () =>
            {
                var cell = Row();
                cell.AddToClassList("manifest-name");
                var parents = new Label { name = "parents" };
                parents.AddToClassList("manifest-name__parents");
                cell.Add(parents);
                var own = new Label { name = "own" };
                own.AddToClassList("manifest-name__own");
                cell.Add(own);
                InPlace(cell, line => line.IsStep ? Manifest.Cell.Name : Manifest.Cell.Object);
                return cell;
            };
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                int cut = line.IsStep || !LongNames ? -1 : line.target.LastIndexOf('|');
                var parents = element.Q<Label>("parents");
                parents.text = cut > 0 ? line.target.Substring(0, cut + 1) : "";
                parents.style.display = cut > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                var own = element.Q<Label>("own");
                own.text = line.IsStep && line.description == line.step ? "" : line.description;
                own.EnableInClassList("manifest-name__own--bold", cut > 0);
                element.userData = line;  // what a double-click edits in place
                string cell = line.IsStep ? Manifest.Cell.Name : Manifest.Cell.Object;
                own.EnableInClassList("manifest-cell--edited", line.CellEdited(cell));  // a name or a node written here
                parents.EnableInClassList("manifest-cell--edited", line.CellEdited(cell));
                element.tooltip = line.IsStep
                    ? string.Join("\n\n", new[] { line.CellEdited(cell) ? ManifestLines.CellTooltip(line, cell, line.description) : line.description, line.tooltip }
                                             .Where(s => !string.IsNullOrEmpty(s)).Distinct())
                    : ManifestLines.CellTooltip(line, cell, line.target.Replace("|", " > "));
                element.EnableInClassList("manifest-cell--object", !line.IsStep);
            };
            _tree.columns.Add(column);
        }

        // The Behaviors column: a chip a behavior (a step's own on its line, each object's on its), in its state's
        // color, with its own tooltip and its own menu; + gives the line one more. Every chip works alike.
        void BehaviorsColumn()
        {
            var column = new Column { name = "behaviors", title = "Behaviors", width = 340, stretchable = true };
            column.makeCell = () =>
            {
                var chips = new VisualElement();
                chips.AddToClassList("manifest-chips");
                return chips;
            };
            column.bindCell = (element, index) =>
            {
                ManifestLines.Line line = _tree.GetItemDataForIndex<ManifestLines.Line>(index);
                element.Clear();
                foreach (List<ManifestLines.Token> group in Groups(line.tokens.Where(InTable)))
                    element.Add(group.Count == 1 ? Chip(line, group[0]) : GroupChip(line, group));
                if (_manifest != null) element.Add(PlusChip(line));
                Tint(element, true);
            };
            _tree.columns.Add(column);
        }

        /// <summary>
        /// The chips of the Behaviors cell <paramref name="line"/> shows: a behavior each, then + (what a test reads). Each in
        /// its state's color; one that holds an edit (<see cref="ManifestLines.Token.Edited"/>) with the edit color's edge.
        /// </summary>
        /// <param name="line">A line of the table.</param>
        /// <param name="labelLength">The most characters a quoted label shows (<see cref="ManifestLines.Clip"/>); 0: the whole.</param>
        public static IReadOnlyList<(string label, string level, bool edited, string tooltip)> Chips(ManifestLines.Line line, int labelLength = 0)
            => line.tokens.Select(t => (ChipText(t, labelLength), ChipLevel(t), t.Edited, ChipTooltip(t))).ToList();

        // A chip's words, kept short: its word, what tells its row from the word's others ('Yes' → B03_5), its label cut to
        // labelLength, then the sheet's keywords for how it is set (→ next, near, hold=2, end): "Button 'Go' → next", "Use near".
        static string ChipText(ManifestLines.Token token, int labelLength = 0)
        {
            var (word, picked) = ManifestLines.Named(token.behavior);
            if (labelLength == TypeOnly) return word;
            return ManifestLines.Clip(string.Join(" ", new[] { word, token.detail, picked, token.variant }.Where(part => part.Length > 0)), labelLength);
        }

        /// <summary>A chip's words as the table draws them: its arrows closed up (<c>Button 'Yes'→B03_5</c>), a space a glance does without dropped; its words in full stay pythontk's (<c>ManifestActions.chip</c>).</summary>
        /// <param name="text">A chip's words.</param>
        public static string Shorthand(string text)
            => System.Text.RegularExpressions.Regex.Replace((text ?? "").Replace(" → ", "→"), @"(?:[A-Za-z]:)?[^\s']*[\\/][^\s']+\.[A-Za-z0-9]{1,5}\b",  // a file's path (On/Off is a label)
                                                            m => System.IO.Path.GetFileName(m.Value.Replace('\\', '/')));  // a path: its name

        // A chip's color, one rule for every behavior: the delivery's teal, else its state's (built and fine: green; an edit is
        // said beside it by its edge, never instead of it). A step's own rows were quiet while built and unedited, so a placard
        // whose spot a person accepted turned green beside white ones (the user, 2026-12-01): the eye hides what is noise.
        static string ChipLevel(ManifestLines.Token token)
            => token.status == ManifestStatus.Upstream ? "upstream" : token.Level;

        static string ChipTooltip(ManifestLines.Token token)
        {
            const string click = "Click: its component, below the table. Right-click: its menu.";
            return token.tooltip.Length > 0 ? token.tooltip + "\n\n" + TooltipFormat.Hl(click, TooltipFormat.Muted) : TooltipFormat.Of(token.label).Hint(click);
        }

        Label Chip(ManifestLines.Line line, ManifestLines.Token token)
        {
            string text = Shorthand(ChipText(token, ChipLabelLength));
            var chip = new Label { enableRichText = true, text = token.off ? $"<s>{text}</s>" : text, tooltip = ChipTooltip(token) };
            chip.AddToClassList("manifest-chip");
            string level = ChipLevel(token);
            if (level.Length > 0) chip.AddToClassList("manifest-chip--" + level);
            chip.EnableInClassList("manifest-chip--edited", token.Edited);
            // Unity's select-and-context idiom: a click selects its line and opens its component; a right-click is its menu.
            chip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                Focus(line, token);
                e.StopPropagation();
            });
            chip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button != 1) return;
                ShowUnder(ChipMenu(line, token), chip);
                e.StopPropagation();
            });
            return chip;
        }

        /// <summary>
        /// The behaviors of a line, a group each (its rows, in their order): one chip and one component each behavior, its rows
        /// (the sheet's, and the parts its block makes in the step, as an answer's key pad) the entries of its component.
        /// </summary>
        /// <param name="tokens">A line's tokens, as it shows them.</param>
        internal static List<List<ManifestLines.Token>> Groups(IEnumerable<ManifestLines.Token> tokens)
        {
            var groups = new List<List<ManifestLines.Token>>();
            foreach (ManifestLines.Token token in tokens)
            {
                List<ManifestLines.Token> group = groups.Find(g => g[0].behavior == token.behavior);
                if (group == null) groups.Add(group = new List<ManifestLines.Token>());
                group.Add(token);
            }
            return groups;
        }

        /// <summary>The words of a behavior's one chip whose rows are several: its word, then each row's own (its key's values), between commas.</summary>
        /// <param name="group">A behavior's rows on a line (<see cref="Groups"/>).</param>
        /// <param name="labelLength">The most characters a quoted label shows; 0: the whole.</param>
        internal static string GroupText(IReadOnlyList<ManifestLines.Token> group, int labelLength = 0)
        {
            string word = ManifestLines.Named(group[0].behavior).word;
            if (labelLength == TypeOnly) return $"{word} ×{group.Count}";
            var own = new List<string>();
            foreach (ManifestLines.Token token in group)
            {
                string text = ChipText(token, labelLength);
                string rest = text.StartsWith(word, StringComparison.Ordinal) ? text.Substring(word.Length).Trim() : text;
                if (rest.Length > 0 && !own.Contains(rest)) own.Add(rest);
            }
            if (own.Count == 0) return $"{word} ×{group.Count}";
            // Full: each row's own words; else the first, and how many more (the tooltip and its component say them all).
            return labelLength == 0 || own.Count == 1 ? $"{word} {string.Join(", ", own)}" : $"{word} {own[0]} +{own.Count - 1}";
        }

        // A behavior's one chip whose rows are several: its rows' words, the worst state of them, edged where any holds an edit,
        // struck where all are off; a click opens its component (every row an entry), a right-click each row's menu.
        Label GroupChip(ManifestLines.Line line, List<ManifestLines.Token> group)
        {
            string text = Shorthand(GroupText(group, ChipLabelLength));
            bool off = group.TrueForAll(t => t.off);
            var tip = new System.Text.StringBuilder();
            foreach (ManifestLines.Token token in group) tip.Append(tip.Length > 0 ? "\n\n" : "").Append(ChipTooltip(token));
            var chip = new Label { enableRichText = true, text = off ? $"<s>{text}</s>" : text, tooltip = tip.ToString() };
            chip.AddToClassList("manifest-chip");
            string level = "";
            foreach (ManifestLines.Token token in group)
            {
                string each = ChipLevel(token);
                if (ManifestStatus.Levels.ToList().IndexOf(each) > ManifestStatus.Levels.ToList().IndexOf(level)) level = each;  // the worst
            }
            if (level.Length > 0) chip.AddToClassList("manifest-chip--" + level);
            chip.EnableInClassList("manifest-chip--edited", group.Exists(t => t.Edited));
            chip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                Focus(line, group[0]);
                e.StopPropagation();
            });
            chip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button != 1) return;
                var menu = new WindowMenu();
                foreach (ManifestLines.Token token in group) ChipMenu(line, token, menu, settings: false);
                menu.Item("Settings\u2026", () => Focus(line, group[0]), tooltip: "Its component, below the table: an entry each row.");
                menu.Item("Every Row\u2026", () => OpenSettings(true, group[0].behavior), tooltip: "Its card in Settings: its switch, its eye and its values for every row.");
                ShowUnder(menu, chip);
                e.StopPropagation();
            });
            return chip;
        }

        Label PlusChip(ManifestLines.Line line)
        {
            var plus = new Label("+")
            {
                tooltip = line.IsStep ? $"Give step {line.step} a behavior the sheet does not (one that names no object: going on, a choice)."
                                      : $"Give '{line.description}' a behavior the sheet does not.",
            };
            plus.AddToClassList("manifest-chip");
            plus.AddToClassList("manifest-chip--plus");
            plus.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                ShowUnder(AddMenu(line), plus);
                e.StopPropagation();
            });
            return plus;
        }

        // One behavior's menu, the same for every chip: off or on here, off or on everywhere, its editors.
        WindowMenu ChipMenu(ManifestLines.Line line, ManifestLines.Token token, WindowMenu into = null, bool settings = true)
        {
            var menu = into ?? new WindowMenu();
            // Its words head its section (a slash would start another).
            string label = ChipText(token).Replace('/', '∕'), where = line.IsStep ? line.step : line.description, behavior = token.behavior;
            // Its fix first: a helper whose search found no spot wholly clear, kept where it stands, moved, or searched for anew.
            List<M3trik.Unitytk.Placement.PlacedSpot> unsettled = SpotsToSettle(line, token);
            if (unsettled.Count > 0)
            {
                menu.Item($"{label}/Accept Where It Stands", () => Accept(unsettled), tooltip: "Kept as a move is; the warning goes.");
                menu.Item($"{label}/Edit in Scene", () => EditInScene(unsettled[0]), tooltip: "Move it with the handle; the move is kept.");
                menu.Item($"{label}/Place Again", () => PlaceAgain(unsettled), tooltip: "Search anew for its spot, then build.");
            }
            if (token.status == ManifestStatus.Upstream)
                menu.Item($"{label}/In the Delivery", null, hint: "made in the delivery",
                          tooltip: "The delivery's own build made it on this object: left to it. Turn it off where the delivery is made to build it here.");
            else if (token.offEverywhere)
                menu.Item($"{label}/Turn On Everywhere", () => SetOff(behavior, false), hint: "off for every row",
                          tooltip: "Build every row of it in this manifest again.");
            else
            {
                bool on = !token.off;
                menu.Item(on ? $"{label}/Turn Off for '{where}'" : $"{label}/Turn On for '{where}'",
                          () => Assign(line, behavior, !on, token.added ? -1 : token.source),
                          hint: token.added ? "added here" : token.off ? "the sheet gives it" : "",
                          tooltip: on ? "Leave it out here: kept in the manifest, marked, undone in one click." : "Build it here again, as the sheet says.");
                menu.Item($"{label}/Turn Off Everywhere", () => SetOff(behavior, true), tooltip: "Leave every row of it out of this manifest's builds.");
            }
            foreach (Object part in Parts(line, token).Take(6))
            {
                Object each = part;
                menu.Item($"Properties…/{label}", () => EditorUtility.OpenPropertyEditor(each), hint: PartName(each), tooltip: EditTip(each));
            }
            if (settings)
                menu.Item("Settings\u2026", () => Focus(line, token), tooltip: "Its component, below the table: its values at this line's level, its row's fields.");
                menu.Item("Every Row\u2026", () => OpenSettings(true, token.behavior), tooltip: "Its card in Settings: its switch, its eye and its values for every row.");
            // What the sheet's row gives it, a field a line: read here, changed in the sheet.
            foreach (string field in token.fields.Split('\n'))
            {
                int colon = field.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0) menu.Item(into == null ? $"From the Sheet/{field.Substring(0, colon)}" : $"{label}/From the Sheet/{field.Substring(0, colon)}", null, hint: field.Substring(colon + 2),
                                         tooltip: TooltipFormat.Of(field.Substring(0, colon)).Says("From the sheet's row; change it there.")
                                                               .Row("Sheet", field.Substring(colon + 2)));
            }
            return menu;
        }

        /// <summary>
        /// Give the manifest its own value of the kit's setting <paramref name="name"/> (<see cref="ManifestsActions.SetSetting"/>),
        /// as one undo; then assess.
        /// </summary>
        /// <param name="type">The kit's settings type.</param>
        /// <param name="name">The setting's name.</param>
        /// <param name="value">Its value as text.</param>
        public void SetSetting(Type type, string name, string value)
        {
            if (_manifest == null || type == null) return;
            Run($"Set {ObjectNames.NicifyVariableName(name)}", run => ManifestsActions.SetSetting(_manifest, type, name, value, run));
            Assess();
        }

        // What a line has that it cannot be given again: a block that declares no key is one to an object in a step; one that does
        // (a button by its label, an arrow by its where) may stand several times, each row its own (ManifestsActions.HasKey).
        static HashSet<string> Unkeyed(IEnumerable<string> have) => new HashSet<string>(have.Where(b => !ManifestsActions.HasKey(b)));

        // What a line can be given: an object, what its node alone can build; a step, the behaviors that name no object. Titled
        // as the Shot Manifest's is, each group a heading, and searched by name and what each does.
        internal WindowMenu AddMenu(ManifestLines.Line line)
        {
            var menu = new WindowMenu();
            menu.Title($"Add to '{(line.IsStep ? line.step : line.description)}'");
            menu.Search();
            var wanted = new Dictionary<string, bool>();
            AddEntries(menu, line, Unkeyed(line.tokens.Select(t => t.behavior)), behavior => wanted[behavior] = true,
                       behavior => wanted.Remove(behavior), "");
            if (menu.Empty) menu.Item("Add/Nothing more to give", null);
            menu.Closed += () =>
            {
                if (wanted.Count > 0) Assign(line, wanted);
            };
            return menu;
        }

        // The Add sections of a line's menu: a box each behavior it can be given beyond have (an object: what its node alone can
        // build; a step: the behaviors that name no object), each tick saying so to add or drop, under its group's heading
        // (lead: what heads each group's, before its name); "Build first" where the delivery is not placed yet.
        void AddEntries(WindowMenu menu, ManifestLines.Line line, HashSet<string> have, Action<string> add, Action<string> drop, string lead)
        {
            IEnumerable<string> offer;
            if (line.IsStep) offer = ManifestBehaviors.Names().Where(n => ManifestBehaviors.Mark(n)?.NamesObjects == false);
            else
            {
                ManifestScene scene = ManifestsActions.SceneOf(_manifest);
                if (scene == null)
                {
                    menu.Item("Add/Build first", null, tooltip: "The delivery is not in the open scene: Build, then add.");
                    return;
                }
                offer = ManifestsActions.Assignable(scene, line.target);
            }
            // Each by the group its word falls in (SheetWords: Placard, Interact, Hints, Scene), a submenu each, in their
            // order; a builder no word folds (an old sheet's) is never offered.
            string GroupOf(string behavior) => SheetWords.Of(behavior)?.Group ?? "";
            int Order(string group) => group.Length == 0 ? int.MaxValue : Math.Max(0, SheetWords.Groups.ToList().IndexOf(group));
            foreach (string name in offer.Where(n => !have.Contains(n) && !IsOff(n) && !SheetWords.NoWord.Contains(n))
                                         .OrderBy(n => Order(GroupOf(n))).ToList())
            {
                string behavior = name, group = GroupOf(name);
                string section = group.Length > 0 ? lead + group : lead.Length > 0 ? lead.TrimEnd(' ', '·') : "Other";
                string label = ManifestLines.BehaviorLabel(behavior).Replace('/', '∕');
                menu.Toggle($"{section}/{label}", false, on =>
                {
                    if (on) add(behavior);
                    else drop(behavior);
                }, ManifestBehaviors.Mark(behavior)?.About ?? "");
                // Under it, its children a manifest adds as they are (revision 5: a child is its block with settings).
                foreach (SheetChild child in SheetWords.Of(behavior)?.Children ?? Array.Empty<SheetChild>())
                {
                    if (!child.ReadyMade) continue;  // a value its row must give (a step to go to): the sheet says it
                    string key = behavior + ChildMark + child.Name;
                    string said = string.Join(", ", child.Settings.Select(s => $"{s.setting}={s.value}").Concat(child.Cells.Select(c => $"{c.cell} {c.value}")));
                    menu.Toggle($"{section}/{label} · {child.Title.Replace('/', '∕')}", false, on =>
                    {
                        if (on) add(key);
                        else drop(key);
                    }, $"{ManifestLines.BehaviorLabel(behavior)}, {child.Title.ToLowerInvariant()}" + (said.Length > 0 ? $" ({said})" : ""));
                }
            }
        }

        // -- marks: a state's shape in its color, the one the table, the notices and the detail share --

        // The mark of a severity (ManifestStatus.Levels): its drawn icon (IconOf, the Shot Manifest's) in its
        // color (the style sheet's manifest-status--<level>); empty for none. Text keeps its glyph (ManifestLines.Glyph).
        static VectorIcon Mark(string level)
        {
            var mark = new VectorIcon { name = "mark" };
            mark.style.width = 14;
            mark.style.height = 14;
            mark.AddToClassList("manifest-mark");
            SetMark(mark, level);
            return mark;
        }

        static void SetMark(VectorIcon mark, string level)
        {
            mark.icon = IconOf(level);
            foreach (string each in ManifestStatus.Levels) mark.EnableInClassList("manifest-status--" + each, each == level);
        }

        /// <summary>
        /// The icon a severity's mark draws (<see cref="VectorIcons"/>), the one the Shot Manifest draws for the
        /// same state (a check for a row in order): null for none.
        /// </summary>
        /// <param name="level">A severity (<see cref="ManifestStatus.Levels"/>), or empty.</param>
        internal static string IconOf(string level)
        {
            switch (level)
            {
                case "error": return "error";
                case "warn": return "warning";
                case "info": return "info";
                case "locked": return "lock";
                case "valid": return "check";
                case "off": return "remove";
                default: return null;
            }
        }

        // -- refresh ----------------------------------------------------------------------------

        /// <summary>Show the manifest again: its plan's lines, the last assessment's marks, the view's filter.</summary>
        public void Refresh()
        {
            _lines = ManifestLines.Of(_plan, _assessed, _manifest);

            HashSet<(string, int)> chosen = new HashSet<(string, int)>(Chosen().Select(l => (l.step, l.row)));
            string words = _search?.value ?? "";
            bool issuesOnly = IssuesOnly && _assessed != null;
            _shown.Clear();
            _ids.Clear();
            _owners.Clear();
            var items = new List<TreeViewItemData<ManifestLines.Line>>();
            var again = new List<int>();
            int id = 0, hidden = 0;
            // What Settings shows: what the task builds once and the manifest's values. The table is the sheet alone.
            _task = _plan == null ? null : ManifestLines.SettingsLine(_plan, _assessed, _manifest);
            foreach (ManifestLines.Line step in _lines)
            {
                if (issuesOnly && step.Quiet)
                {
                    hidden++;
                    continue;
                }
                if (!step.Matches(words)) continue;
                var children = new List<TreeViewItemData<ManifestLines.Line>>();
                int stepId = ++id;
                Track(step, stepId, chosen, again);
                foreach (ManifestLines.Line row in step.rows)
                {
                    children.Add(new TreeViewItemData<ManifestLines.Line>(++id, row));
                    Track(row, id, chosen, again);
                }
                items.Add(new TreeViewItemData<ManifestLines.Line>(stepId, step, children));
                _shown.Add(step);
            }
            if (_tree == null) return;  // not laid out yet: what it shows is ready for when it is
            bool has = _manifest != null;
            _empty.style.display = has ? DisplayStyle.None : DisplayStyle.Flex;
            _body.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
            _refreshing = true;  // the selection a rebuild drops and restores is no person's choice: the detail is shown once, below
            try
            {
                _tree.SetRootItems(items);
                _tree.Rebuild();
                _tree.SetSelectionByIdWithoutNotify(again);
            }
            finally
            {
                _refreshing = false;
            }

            ShowSource();
            ShowNotices();
            ShowSettingsButton();
            ShowDetail();
            ShowFooter(hidden);
        }

        // A line's tree ID kept, its selection carried over a refresh, and its parts' objects known as its own.
        void Track(ManifestLines.Line line, int id, HashSet<(string, int)> chosen, List<int> again)
        {
            _ids[line] = id;
            if (chosen.Contains((line.step, line.row))) again.Add(id);
            foreach (Object part in Parts(line))
            {
                GameObject node = part is Component component ? component.gameObject : part as GameObject;
                if (node != null && !_owners.ContainsKey(node.GetInstanceID())) _owners[node.GetInstanceID()] = id;
            }
        }

        // The source row: the field red where what the plan is read from is gone or the plan will not load, sand where the
        // sheet changed since it was read; Read Again beside it while reading helps; and under it the plan's state in brief.
        void ShowSource()
        {
            SourceState state = Source();
            if (_pick != null)
            {
                _pick.EnableInClassList("manifest__pick--broken", state.level == "error");
                _pick.EnableInClassList("manifest__pick--stale", state.level == "warn");
                _pick.tooltip = state.why.Length > 0 ? $"{state.why}\n\n{PickTip}" : PickTip;
            }
            if (_reread != null)
            {
                _reread.style.display = state.reread ? DisplayStyle.Flex : DisplayStyle.None;
                _rereadTip = "Read the manifest's sheet and its delivery's files again, with what Settings keeps to read them with, and " +
                             $"stage them here, as its command does in a terminal. Then Build.\n\n{state.why}";
                _reread.tooltip = ToolShortcuts.Tip(_rereadTip, ManifestShortcuts.ReadId);
            }
            if (_source != null)
            {
                _source.text = state.line;
                _source.tooltip = state.tip;
            }
        }

        const string PickTip = "The manifest: its plan (the sheet as read), its delivery, its scene and settings.";

        /// <summary>Where the manifest's plan stands against what it was read from, as the source row shows it.</summary>
        public readonly struct SourceState
        {
            /// <summary>The field's state: <c>error</c> (what the plan is read from is gone, or the plan will not load), <c>warn</c> (the sheet changed since it was read) or empty.</summary>
            public readonly string level;
            /// <summary>Why, in a sentence; empty where all is current.</summary>
            public readonly string why;
            /// <summary>Whether Read Again shows: the sheet changed, or the plan will not load, and the manifest can be read again.</summary>
            public readonly bool reread;
            /// <summary>The line under the field (rich text): the sheet and its state, when it was read, its size, the delivery and the scene.</summary>
            public readonly string line;
            /// <summary>The line's tooltip: each file's whole path.</summary>
            public readonly string tip;

            internal SourceState(string level, string why, bool reread, string line, string tip)
            {
                this.level = level;
                this.why = why;
                this.reread = reread;
                this.line = line;
                this.tip = tip;
            }
        }

        /// <summary>Where the manifest's plan stands against what it was read from (<see cref="SourceState"/>): what the source row shows.</summary>
        public SourceState Source()
        {
            if (_manifest == null) return new SourceState("", "", false, "", "");
            bool readable = ManifestsActions.Readable(_manifest);
            string file = ManifestsActions.SheetFile(_manifest);
            bool gone = file.Length > 0 && !File.Exists(file);
            string Cap(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text.Substring(1);
            string level = "", why = "", state;
            if (gone)
            {
                level = "error";
                why = $"What its plan is read from is not found: {file}. Point the Sheet in Settings at where it is now.";
                state = "not found";
            }
            else if (_plan == null)
            {
                bool none = _manifest.plan == null;  // a new manifest, not a broken one
                level = none ? "warn" : "error";
                why = _refusal ?? "Its plan does not load.";
                state = none ? "not read yet" : "plan does not load";
            }
            else if (_changed.Length > 0)
            {
                level = "warn";
                why = $"{Cap(_changed)}: Read Again stages it anew, then Build.";
                state = "changed since read";
            }
            else state = _unchecked.Length > 0 ? "unchecked" : file.Length > 0 ? "current" : "";
            var parts = new List<string>();
            string sheet = _plan?.source != null && !string.IsNullOrEmpty(_plan.source.sheet) ? _plan.source.sheet : Path.GetFileName(file);
            if (sheet.Length > 0)
            {
                string color = EditorLook.LevelColor(level.Length > 0 ? level : state == "current" ? "valid" : "off");
                parts.Add($"<b>{sheet}</b>" + (state.Length > 0 ? " " + TooltipFormat.Hl(state, color) : ""));
            }
            string planPath = _manifest.plan != null ? AssetDatabase.GetAssetPath(_manifest.plan) : "";
            if (planPath.Length > 0 && File.Exists(planPath)) parts.Add("read " + Ago(DateTime.Now - File.GetLastWriteTime(planPath)));
            if (_plan != null)
            {
                int rows = _plan.steps.Sum(s => s.actions?.Count ?? 0);
                parts.Add($"{_plan.steps.Count} steps, {rows} rows");
            }
            if (_plan?.source != null && !string.IsNullOrEmpty(_plan.source.delivery)) parts.Add(Path.GetFileName(_plan.source.delivery));
            string scene = string.IsNullOrEmpty(_manifest.scene) ? "" : Path.GetFileNameWithoutExtension(_manifest.scene);
            if (scene.Length > 0) parts.Add(scene + (SceneManager.GetActiveScene().path == _manifest.scene ? "" : " " + TooltipFormat.Hl("not open", TooltipFormat.Muted)));
            string tip = string.Join("\n", new[] { file, planPath, _plan?.source?.delivery ?? "", _manifest.scene ?? "" }.Where(p => !string.IsNullOrEmpty(p)));
            return new SourceState(level, why, readable && !gone && (level == "warn" || _plan == null), string.Join("  ·  ", parts), tip);
        }

        // A time since, in the largest whole unit that says it: "just now", "5 min ago", "3 h ago", "2 days ago".
        static string Ago(TimeSpan since)
        {
            if (since.TotalMinutes < 1) return "just now";
            if (since.TotalHours < 1) return $"{(int)since.TotalMinutes} min ago";
            if (since.TotalDays < 1) return $"{(int)since.TotalHours} h ago";
            int days = (int)since.TotalDays;
            return days == 1 ? "a day ago" : $"{days} days ago";
        }

        void ShowNotices()
        {
            _notices.Clear();
            if (_manifest == null) return;
            if (_plan == null)
            {
                // The refusal names what to do; Settings sets the Plan. A notice offers only what the table has not.
                Notice("error", _refusal, null, null);  // Read Again: left of the field
                return;
            }
            if (_manifest.delivery == null)
                Notice("warn", "The manifest names no delivery: set its Delivery in Settings.", null, null);
            else if (ManifestsActions.Placed(_manifest.delivery) == null)
            {
                if (SceneAsset() != null && SceneManager.GetActiveScene().path != _manifest.scene)
                    Notice("info", $"Its scene is {_manifest.scene}; the open scene holds none of it.", "Open Its Scene", OpenScene);
                else if (ManifestsActions.MakesItsScene(_manifest))
                    Notice("info", $"It has no scene yet: Build makes {_manifest.scene} and builds every row there.", null, null);
                else
                    Notice("info", "Nothing of it is in the open scene yet: Build places its delivery here and builds every row.", null, null);
            }
            if (_changed.Length > 0)
                Notice("warn", $"{char.ToUpper(_changed[0])}{_changed.Substring(1)}: {WhatBuildDoes()}.", null, null);  // Read Again: left of the field
            else if (_unchecked.Length > 0)
                Notice("info", $"{char.ToUpper(_unchecked[0])}{_unchecked.Substring(1)}.", null, null);
            if (_assessed != null && _assessed.planIssues.Count > 0)
                Notice("warn", $"{Counted.Of(_assessed.planIssues.Count, "issue")} of the sheet as a whole: {_assessed.planIssues[0]}", "Copy",
                       () => EditorGUIUtility.systemCopyBuffer = string.Join("\n", _assessed.planIssues));
            foreach (Issue said in _said)
            {
                Issue each = said;
                // One that names its fix (an operation this editor has) offers it; any other is dismissed.
                bool fixable = OpContextEdits.CanFix(each.fix);
                Notice(ManifestStatus.Level(each), each.message, fixable ? "Fix" : "Dismiss", () =>
                {
                    string failed = fixable ? RunFix(each) : null;
                    _said.Remove(each);
                    if (failed != null)  // said where the person asked for it
                        _said.Add(new Issue { code = each.code, severity = "error", message = $"Its fix failed ({failed}): {each.message}" });
                    ShowNotices();
                });
            }
        }

        /// <summary>
        /// Run <paramref name="issue"/>'s fix (the operation it names, with its arguments), as its notice's Fix does: as a
        /// person's menu item runs an action (<see cref="OpContext.RunMenu(string, Action{OpContext})"/>: one undo step, its
        /// issues in the Console, its scene edits undone where it fails).
        /// </summary>
        /// <param name="issue">An issue that names a fix.</param>
        /// <returns>Null where it ran; else why it did not, for the notice that offered it.</returns>
        internal static string RunFix(Issue issue)
        {
            if (issue == null || !OpContextEdits.CanFix(issue.fix)) return "it names no fix this editor has";
            try
            {
                OpContext.RunMenu("Fix", ctx => { ctx.Fix(issue.fix); });
                return null;
            }
            catch (Exception e)  // the fix's own failure, its edits undone: said on the notice that offered it
            {
                return e.Message;
            }
        }

        void Notice(string level, string text, string action, Action run)
        {
            var row = Row();
            row.style.marginLeft = 4;
            row.style.marginRight = 4;
            row.style.marginTop = 2;
            row.Add(Mark(level));
            row.Add(new Label(text) { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal } });
            if (action != null) row.Add(new Button(run) { text = action });
            _notices.Add(row);
        }

        // A kit's settings that no behavior or once-built part says are its own (ManifestBehaviorAttribute.Settings,
        // ManifestSharedPartAttribute.Settings): the task's, every
        // behavior alike (its pace, its rig, its names), and the group's value of those several behaviors share (a cue's color,
        // a take's speed: ManifestBehaviors.SharedSettings), each saying which behaviors build by it and which keep their own
        // (each Settings window links or unlinks its own). A behavior's own alone are edited in its Settings window, each at its
        // level; their groups are the settings type's own (its [Header]s).
        internal static void AddTaskWide(VisualElement into, ScriptableObject settings, Manifest manifest = null, ManifestWindow owner = null)
        {
            IReadOnlyDictionary<string, IReadOnlyList<string>> shared = ManifestBehaviors.SharedSettings(settings.GetType());
            var claimed = new HashSet<string>(ManifestBehaviors.Names()
                .Where(n => ManifestBehaviors.SettingsOf(n) == settings.GetType())
                .SelectMany(n => ManifestBehaviors.Mark(n)?.Settings ?? Array.Empty<string>())
                .Where(s => !shared.ContainsKey(s)));
            foreach (IManifestKit kit in ManifestBehaviors.AllKits())  // a part the task builds once: set on its own card
                if (kit.Settings == settings.GetType())
                    foreach (ManifestSharedPartAttribute part in ManifestBehaviors.SharedParts(kit))
                        claimed.UnionWith(part.Settings ?? Array.Empty<string>());
            var serialized = new SerializedObject(settings);
            SerializedProperty property = serialized.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.name == "m_Script" || claimed.Contains(property.name)) continue;
                var field = new PropertyField(property.Copy());
                field.Bind(serialized);
                SettingTips.Put(field, SettingTips.For(settings.GetType(), property.name, ManifestsActions.SettingOf(manifest, settings.GetType(), property.name),
                                                       shared.TryGetValue(property.name, out IReadOnlyList<string> by) ? SharedNote(manifest, property.name, by) : null));
                if (manifest != null && manifest.Settings(settings.GetType()) == settings) TaskValue(field, settings.GetType(), property.name, manifest, owner);
                into.Add(field);
            }
        }

        // What a shared setting's tooltip adds: the behaviors that build by the task's value, which changing it changes, and those
        // with their own (each set in Settings' Behaviors, Every Row).
        internal static string SharedNote(Manifest manifest, string setting, IReadOnlyList<string> families)
        {
            List<string> linked = families.Where(f => ManifestsActions.IsLinked(manifest, f, setting)).Select(ManifestLines.BehaviorLabel).ToList();
            List<string> own = families.Where(f => !ManifestsActions.IsLinked(manifest, f, setting)).Select(ManifestLines.BehaviorLabel).ToList();
            string said = linked.Count == 0 ? "No behavior builds by it now" : $"The group's value: {Listed(linked)} build by it, one value";
            if (own.Count > 0) said += $"; {Listed(own)} {(own.Count == 1 ? "has its" : "have their")} own";
            return said + ". A behavior's own is set in Settings' Behaviors (Every Row), its Revert taking this one again.";
        }

        static string Listed(List<string> names)
            => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];

        void ShowFooter(int hidden)
        {
            if (_manifest == null || _plan == null)
            {
                _summary.text = "";
                _build.text = "Build";
                _build.SetEnabled(false);
                _assess.SetEnabled(_manifest != null);
                return;
            }
            _assess.SetEnabled(true);
            if (_assessed == null)
            {
                _summary.text = $"{Counted.Of(_plan.steps.Count, "step")}: not assessed yet.";
                _build.text = "Build";
                _build.SetEnabled(false);
                return;
            }
            ManifestAssessment.BuildPlan plan = _assessed.Plan();
            int edited = _lines.Sum(l => (l.OwnEdited ? 1 : 0) + l.rows.Count(r => r.OwnEdited));
            _summary.text = _assessed.Summary() + (edited > 0 ? $"  •  {Counted.Of(edited, "row")} with edits" : "")
                          + (hidden > 0 ? $"  •  {Counted.Of(hidden, "step")} with nothing to do hidden" : "");
            _build.text = plan.Any ? $"Build ({plan.Count})" : "Build";
            // A changed sheet may have more to build than the plan as read: Build stays on while it would read it again.
            bool reads = MayReadFirst();
            _build.SetEnabled((plan.Any || reads) && _manifest.delivery != null);
            var why = new StringBuilder(plan.Text());
            if (reads) why.Insert(0, TooltipFormat.Hl($"The sheet changed since it was read: {WhatBuildDoes()}.", EditorLook.LevelColor("warn")) + "\n");
            if (!_assessed.shared.made)
                foreach (Change change in _assessed.shared.changes.Take(6))
                    why.Append('\n').Append("• ").Append(change.kind).Append(' ').Append(change.target)
                       .Append(string.IsNullOrEmpty(change.action) ? "" : $": {change.action}");
            _buildTip = why.ToString();
            _build.tooltip = ToolShortcuts.Tip(_buildTip, ManifestShortcuts.BuildId);
        }

        // -- the detail: the selected line's words, issues, parts and what a build would do --------

        /// <summary>The lines selected in the table.</summary>
        public List<ManifestLines.Line> Chosen()
            => _tree == null ? new List<ManifestLines.Line>() : _tree.selectedItems.OfType<ManifestLines.Line>().ToList();

        /// <summary>Select the line of step <paramref name="step"/> (its row <paramref name="row"/>; -1: the step's own) in the table; a null step: open Settings.</summary>
        /// <param name="step">A step's ID; null: Settings.</param>
        /// <param name="row">The row's place in its step, or -1.</param>
        /// <returns>Whether the table shows that line (Settings: whether a plan is open).</returns>
        public bool Choose(string step, int row = -1)
        {
            if (_tree == null) return false;
            if (step == null)
            {
                OpenSettings(true);
                return _task != null;
            }
            foreach (var pair in _ids)
                if (pair.Key.step == step && pair.Key.row == row)
                {
                    _tree.SetSelectionById(pair.Value);
                    _tree.ScrollToItemById(pair.Value);
                    return true;
                }
            return false;
        }

        /// <summary>What <paramref name="line"/> holds in the scene, by the shown assessment: a row's parts, a step's own.</summary>
        /// <param name="line">A line of the table.</param>
        public IReadOnlyList<Object> Parts(ManifestLines.Line line)
        {
            if (line.IsPart) return Parts(_task, line.part);
            if (line.IsTask) return _assessed == null ? (IReadOnlyList<Object>)Array.Empty<Object>() : _assessed.shared.parts.Where(p => p != null).ToList();
            ManifestAssessment.Step step = _assessed?.Find(line.step);
            if (step == null) return Array.Empty<Object>();
            if (line.IsStep) return step.parts.Where(p => p != null).ToList();
            var parts = new List<Object>();
            foreach (ManifestLines.Token token in line.tokens)
                foreach (Object part in Parts(line, token))
                    if (!parts.Contains(part)) parts.Add(part);
            return parts;
        }

        /// <summary>
        /// What <paramref name="token"/> (a behavior of <paramref name="line"/>) holds in the scene: its
        /// row's parts, those on the line's object where the row names several.
        /// </summary>
        /// <param name="line">A line of the table.</param>
        /// <param name="token">One of its behaviors.</param>
        public IReadOnlyList<Object> Parts(ManifestLines.Line line, ManifestLines.Token token)
        {
            if (token.part != null)
                return _assessed == null || token.part.Part == null ? (IReadOnlyList<Object>)Array.Empty<Object>()
                     : _assessed.shared.parts.Where(p => p != null && token.part.Part.IsInstanceOfType(p)).ToList();
            ManifestAssessment.Step step = _assessed?.Find(line.step);
            if (step == null || token.row < 0 || token.row >= step.rows.Count) return Array.Empty<Object>();
            ManifestAssessment.Row row = step.rows[token.row];
            List<Object> all = row.parts.Where(p => p != null).ToList();
            if (line.IsStep || row.targets.Count < 2) return all;
            string leaf = ManifestLines.Leaf(line.target);
            List<Object> own = all.Where(p => On(p, leaf)).ToList();
            return own.Count > 0 ? own : all;
        }

        // Whether a part is on the object named leaf, or under it.
        static bool On(Object part, string leaf)
        {
            Transform at = part is Component component ? component.transform : part is GameObject node ? node.transform : null;
            for (; at != null; at = at.parent)
                if (at.name == leaf) return true;
            return false;
        }

        // The own parts of the step a line is in (its object in the sequence, its page, its sound).
        IReadOnlyList<Object> StepParts(ManifestLines.Line line)
        {
            ManifestAssessment.Step step = _assessed?.Find(line.step);
            return step == null ? (IReadOnlyList<Object>)Array.Empty<Object>() : step.parts.Where(p => p != null).ToList();
        }

        // What a line offers to edit: its parts, else (a row that only sets its step up) its step's own.
        IReadOnlyList<Object> Editable(ManifestLines.Line line)
        {
            IReadOnlyList<Object> parts = Parts(line);
            return parts.Count > 0 || line.IsStep ? parts : StepParts(line);
        }

        // What the Settings panel shows, as a key: the manifest, its settings, what is off, each part's state, what the build
        // said and holds, the behaviors used. A value typed into a bound field changes none of it.
        string SettingsShown(ManifestLines.Line line)
        {
            if (_manifest == null || line == null) return "settings|none";
            ManifestAssessment.Step shared = _assessed?.shared;
            return string.Join("|", "settings", _manifest.GetInstanceID(), line.label, line.unfit, string.Join(",", _manifest.settings.Select(s => s == null ? 0 : s.GetInstanceID())),
                               string.Join(",", _manifest.off), string.Join(",", line.tokens.Select(k => $"{k.behavior}:{k.off}:{k.tuned}")),
                               string.Join(",", line.rows.Select(r => $"{r.part.behavior}:{r.part.status}:{r.part.off}")), line.status,
                               shared == null ? "-" : $"{shared.notes.Count}:{shared.changes.Count}:{shared.parts.Count}:{shared.adjusted.Count}:{shared.made}",
                               string.Join(",", UsedFamilies()));
        }

        // The manifest's own fields, as its asset's inspector shows them: its files (its plan, delivery and scene), then what its
        // sheet is read with, kept by the manifest as a scene keeps its own (what Read Again hands its reader). Unread (no plan
        // that loads): that part open, to be set before the sheet is read; else open only while it names no sheet.
        VisualElement OwnFields(bool unread)
        {
            var header = new VisualElement { name = "task-header" };
            header.AddToClassList("manifest-detail__header");
            var own = new SerializedObject(_manifest);
            void Fields(VisualElement into, params string[] names)
            {
                foreach (string name in names)
                {
                    SerializedProperty property = own.FindProperty(name);
                    if (property == null) continue;
                    var field = new PropertyField(property.Copy()) { name = "task-" + name };
                    field.Bind(own);
                    into.Add(field);
                }
            }
            Fields(header, nameof(Manifest.plan), nameof(Manifest.delivery), nameof(Manifest.extras), nameof(Manifest.scene), nameof(Manifest.assetFolder));
            var readWith = new Foldout
            {
                name = "read-with", text = "Read the Sheet With", value = unread || string.IsNullOrEmpty(_manifest.sheet),
                viewDataKey = unread ? null : "unitytk.Manifest.readWith",  // unread: open, whatever was kept
                tooltip = "The sheet and what it is read with: its template, the template's options, the delivery's files and its own " +
                          "names. Kept in this manifest; Read Again reads the sheet with them.",
            };
            Fields(readWith, nameof(Manifest.sheet), nameof(Manifest.sheetFolder), nameof(Manifest.mapping), nameof(Manifest.options),
                   nameof(Manifest.sources), nameof(Manifest.extraSources), nameof(Manifest.names), nameof(Manifest.renamed), nameof(Manifest.retired));
            header.Add(readWith);
            return header;
        }

        // The detail of a manifest whose plan does not load (none yet, or one this editor no longer reads): its own fields, so
        // a course is set up here (its sheet and what it is read with) and read (Read Again) with no terminal.
        void Unread()
        {
            var top = Row();
            var said = new Label($"Settings  •  {_manifest.name}");
            said.AddToClassList("manifest-detail__head");
            top.Add(said);
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            top.Add(new Button(() => EditorGUIUtility.PingObject(_manifest)) { text = "Show Asset", tooltip = "Show the manifest's asset in the Project window." });
            _detail.Add(top);
            _detail.Add(OwnFields(unread: true));
        }

        // The Settings panel: its header (the manifest's own files: its plan, delivery and scene), what its build said, a card each
        // task setting the task builds once (the rig, the debug tools: its state, what it is, its settings, what it built), the
        // values the whole task builds by (each kit's), each behavior the plan uses with its switch, its eye, its settings for
        // every row and the part it builds once (the placard panel), and what else is built once with nothing to set (the sequence
        // the steps run in). Every value is the manifest's, kept in its asset.
        void SettingsDetail(ManifestLines.Line line)
        {
            string head = $"Settings  •  {line.description}" + (line.label.Length > 0 ? $"  —  {line.label}" : "");
            var top = Row();
            top.Add(Mark(string.IsNullOrEmpty(line.status) ? "" : ManifestStatus.Level(line.status)));
            var said = new Label(head);
            said.AddToClassList("manifest-detail__head");
            top.Add(said);
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            IReadOnlyList<Object> built = Parts(line);
            if (built.Count > 0)
                top.Add(new Button(() => SelectObjects(built, frame: false)) { name = "select", text = "Select", tooltip = "Select what the task builds once in the scene: its sequence, its panel, its rig, its debug tools." });
            if (_manifest != null)
                top.Add(new Button(() => EditorGUIUtility.PingObject(_manifest)) { text = "Show Asset", tooltip = "Show the manifest's asset in the Project window." });
            _detail.Add(top);
            if (_manifest == null) return;
            _detail.Add(OwnFields(unread: false));
            ManifestAssessment.Step shared = _assessed?.shared;
            if (shared != null)
            {
                foreach (string note in shared.notes) Issue(line, null, ManifestStatus.Warned, note);
                if (!shared.made && shared.changes.Count > 0) Would(_detail, shared.changes);
            }

            // The task's settings: a card each part it builds once that serves no behavior (a behavior's is in its card, below).
            var listed = new HashSet<Object>();
            foreach (ManifestLines.Line partLine in line.rows)
                foreach (Object part in Parts(line, partLine.part)) listed.Add(part);
            List<ManifestLines.Line> taskParts = line.rows.FindAll(r => string.IsNullOrEmpty(r.part.part.Behavior));
            if (taskParts.Count > 0) Heading("Task Settings");
            foreach (ManifestLines.Line partLine in taskParts) PartCard(line, partLine.part);
            foreach (IManifestKit kit in ManifestBehaviors.Kits(_plan))
            {
                Type type = kit.Settings;
                if (type == null) continue;
                string name = ObjectNames.NicifyVariableName(type.Name);
                ScriptableObject settings = _manifest.Settings(type);
                if (settings == null)
                {
                    _detail.Add(new Button(() =>
                    {
                        Run($"Keep {name}", run => ManifestsActions.AddSettings(_manifest, type, run));
                        Refresh();
                    })
                    { name = "customize", text = $"Customize {name}", tooltip = $"Give this manifest its own {name} (it builds by the kit's defaults until then)." });
                    continue;
                }
                var fold = new Foldout
                {
                    name = "task-wide", text = $"{name}: the Whole Task", value = true, viewDataKey = "unitytk.Manifest.task." + type.Name,
                    tooltip = "What the task builds by, every behavior alike. A behavior's own are its Settings... below.",
                };
                AddTaskWide(fold, settings, _manifest, this);
                _detail.Add(fold);
            }

            BehaviorDefaults();
            UnfitEdits();

            // What else the task holds once, with nothing to set: listed, to select and inspect.
            List<Object> rest = Parts(line).Where(p => !listed.Contains(p)).ToList();
            if (rest.Count > 0) Heading("Built once");
            foreach (Object part in rest) PartRow(_detail, part);
        }

        // One part the task builds once, as a card (into a behavior's card, or the panel): its switch (a tick where it has one),
        // its name and state, Select, what it is, its settings (the manifest's own, bound in place), and what it built.
        void PartCard(ManifestLines.Line line, ManifestLines.Token token, VisualElement into = null)
        {
            string level = token.Level;
            var card = new VisualElement { name = "part-" + token.behavior };
            card.AddToClassList("manifest-behavior");
            if (level.Length > 0) card.AddToClassList("manifest-behavior--" + level);
            var top = Row();
            ScriptableObject settings = token.settings == null ? null : _manifest.Settings(token.settings);
            if (token.part.Ticks(token.settings))
            {
                var on = new Toggle { name = "switch", value = !token.off, tooltip = "On: built as the task needs it. Off: left out of this task's builds (the manifest's own settings)." };
                ManifestLines.Token each = token;
                on.RegisterValueChangedCallback(e => SetSetting(each.settings, each.part.Switch, e.newValue ? "true" : "false"));
                top.Add(on);
            }
            else if (level.Length > 0) top.Add(Mark(level));
            string state = token.off ? "off" : token.status.Length > 0 ? ManifestStatus.Label(token.status) : "none built";
            var name = new Label(token.label + "   " + (token.Edited ? ManifestLines.EditText(state) : $"<i>{state}</i>")) { enableRichText = true, tooltip = token.tooltip };
            name.AddToClassList("manifest-behavior__name");
            top.Add(name);
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            IReadOnlyList<Object> built = Parts(line, token);
            if (built.Count > 0)
                top.Add(new Button(() => SelectObjects(built, frame: true)) { name = "select", text = "Select", tooltip = "Select what it built in the scene and frame it." });
            card.Add(top);
            if (!string.IsNullOrEmpty(token.part.About))
            {
                var what = new Label(token.part.About);
                what.AddToClassList("manifest-behavior__about");
                card.Add(what);
            }
            if (settings != null && token.part.Settings != null)
            {
                var serialized = new SerializedObject(settings);
                foreach (string setting in token.part.Settings)
                {
                    if (setting == token.part.Switch && token.part.Ticks(token.settings)) continue;  // the tick above
                    SerializedProperty property = serialized.FindProperty(setting);
                    if (property == null) continue;
                    var field = new PropertyField(property.Copy());
                    field.Bind(serialized);
                    SettingTips.Put(field, SettingTips.For(token.settings, setting, ManifestsActions.SettingOf(_manifest, token.settings, setting), null));
                    TaskValue(field, token.settings, setting, _manifest, this);
                    card.Add(field);
                }
            }
            foreach (Object part in built) PartRow(card, part);
            (into ?? _detail).Add(card);
        }

        // The parts the task builds once for behavior's rows (the placard panel for a placard's): a card each, into a component.
        void BehaviorParts(VisualElement into, string behavior)
        {
            if (_task == null || _manifest == null) return;
            string family = ManifestBehaviors.FamilyOf(behavior);
            foreach (ManifestLines.Line partLine in _task.rows)
                if (!string.IsNullOrEmpty(partLine.part.part.Behavior) && ManifestBehaviors.FamilyOf(partLine.part.part.Behavior) == family)
                    PartCard(_task, partLine.part, into);
        }

        // Show the Settings panel in the detail, or the chosen lines again; behavior: its card marked and scrolled to.
        void OpenSettings(bool open, string behavior = "")
        {
            _settingsOpen = open && _plan != null;
            _focusEvery = _settingsOpen ? behavior ?? "" : "";
            if (_settingsOpen) _tree?.SetSelectionByIdWithoutNotify(new List<int>());  // so choosing any line, the last too, shows it again
            _detailShown = "";
            ShowSettingsButton();
            ShowDetail();
        }

        // The Settings button lit while the panel shows, and offered only with a plan to set.
        void ShowSettingsButton()
        {
            if (_settingsButton == null) return;
            _settingsButton.SetEnabled(_plan != null);
            _settingsButton.EnableInClassList("manifest__settings--on", _settingsOpen);
        }

        // One cell of a line, written here over the sheet's as the Shot Manifest's Local Edits are (a step's name and description,
        // an object's node, Notes): a field kept as an edit (in the edit color, the sheet's on a hover, Sheet's to go back to it),
        // or the sheet's words where no manifest is open. An object's node takes the scene's selection too.
        void CellField(ManifestLines.Line line, string field, VisualElement into)
        {
            string label = ObjectNames.NicifyVariableName(field);
            string value = CellValue(line, field);
            if (_manifest == null)
            {
                if (!string.IsNullOrWhiteSpace(value)) into.Add(Text($"{label}: {value}"));
                return;
            }
            bool edited = line.CellEdited(field);
            string help = field == Manifest.Cell.Name ? "The step's name: its line's words and its page's heading. A change is kept here as an edit, built; the sheet is not changed."
                        : field == Manifest.Cell.Description ? "What happens in the step, for people: never built. A change is kept here as an edit; the sheet is not changed."
                        : field == Manifest.Cell.Object ? "The node its rows act on, as the sheet names it (its path where its name alone is not enough). Another, typed or the scene's selection, re-binds them: kept here as an edit, built."
                        : "For people, never built. A change is kept here as an edit; the sheet is not changed.";
            var row = Row();
            row.style.marginTop = 2;
            var text = new TextField(label)
            {
                name = "cell-" + field, multiline = field == Manifest.Cell.Notes || field == Manifest.Cell.Description,
                isDelayed = true, value = value,
                tooltip = edited ? ManifestLines.CellTooltip(line, field, value) : help,
            };
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.AddToClassList("manifest-detail__notes");
            text.AddToClassList("manifest-grid");
            text.EnableInClassList("manifest-detail__notes--edited", edited);
            text.RegisterValueChangedCallback(e => SetCell(line, field, e.newValue));
            row.Add(text);
            if (field == Manifest.Cell.Object)
                row.Add(new Button(() => RebindToSelection(line)) { name = "from-selection", text = "From Selection", tooltip = "Act on the node selected in the scene: kept here as an edit." });
            if (edited)
                row.Add(new Button(() => SetCell(line, field, null)) { name = "sheets-" + field, text = "Sheet's", tooltip = $"The sheet's {label.ToLowerInvariant()} again: drop this edit." });
            into.Add(row);
        }

        // A cell's value as the line shows it now.
        static string CellValue(ManifestLines.Line line, string field)
            => field == Manifest.Cell.Name ? (line.IsStep && line.description == line.step ? "" : line.description)
             : field == Manifest.Cell.Description ? line.about
             : field == Manifest.Cell.Object ? line.target : line.notes;

        /// <summary>
        /// Write <paramref name="text"/> as the cell <paramref name="field"/> of <paramref name="line"/> over the sheet's, as one edit
        /// (<see cref="ManifestsActions.SetCell"/>): a step's name or description, an object's node (its rows re-bound to it), Notes.
        /// The sheet's own value, or null, drops the edit. A name or a node is built: assessed again.
        /// </summary>
        /// <param name="line">A line of the table.</param>
        /// <param name="field">The cell (<see cref="Manifest.Cell.Fields"/>).</param>
        /// <param name="text">Its text; null: the sheet's again.</param>
        public void SetCell(ManifestLines.Line line, string field, string text)
        {
            if (_manifest == null || line == null) return;
            if ((field == Manifest.Cell.Name || field == Manifest.Cell.Object) && text != null && text.Trim().Length == 0)
                text = null;  // a step needs a name and an object a node: emptied, the sheet's again
            string now = CellValue(line, field);
            string sheet = line.sheet.TryGetValue(field, out string was) ? was : now;
            if (text == sheet) text = null;
            if (text == null && !line.CellEdited(field)) return;  // the sheet's already
            if (text != null && text == now) return;
            string target = field == Manifest.Cell.Object ? ManifestLines.SheetTarget(line) : line.IsStep ? "" : line.target;
            Run($"Edit the {(field == Manifest.Cell.Object ? "Object" : ObjectNames.NicifyVariableName(field))} of {(line.IsStep ? line.step : line.description)}",
                run => ManifestsActions.SetCell(_manifest, line.step, target, field, text, run));
            if (field == Manifest.Cell.Name || field == Manifest.Cell.Object) Assess();  // built
            else Refresh();
        }

        // The cell being edited in place; null while none is.
        TextField _cellEdit;

        // A cell a double-click edits in place (the line it shows bound as its userData): field says which cell of the line.
        void InPlace(VisualElement cell, Func<ManifestLines.Line, string> field)
        {
            cell.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || e.clickCount != 2 || _manifest == null || !(cell.userData is ManifestLines.Line line)) return;
                if (_cellEdit != null && cell.Contains(e.target as VisualElement)) return;  // a double-click inside the open editor: its own
                string which = field(line);
                if (which == null) return;  // nothing of this line to edit here (an object's description)
                EditInPlace(cell, line, which);
                e.StopPropagation();
            });
        }

        /// <summary>
        /// Edit the cell <paramref name="field"/> of <paramref name="line"/> in place, in <paramref name="cell"/> (a double-click
        /// on it): a text field over it, Enter or leaving it keeps the change (<see cref="SetCell"/>, as the header's field does),
        /// Escape drops it. Returns the field and what ends it (true: keep).
        /// </summary>
        /// <param name="cell">The table's cell.</param>
        /// <param name="line">The line it shows.</param>
        /// <param name="field">The cell (<see cref="Manifest.Cell.Fields"/>).</param>
        internal (TextField field, Action<bool> end) EditInPlace(VisualElement cell, ManifestLines.Line line, string field)
        {
            _cellEdit?.Blur();
            string was = CellValue(line, field);
            var edit = new TextField { name = "cell-edit", value = was };
            edit.AddToClassList("manifest-cell-edit");
            edit.style.position = Position.Absolute;
            edit.style.left = edit.style.right = edit.style.top = edit.style.bottom = 0;
            cell.Add(edit);
            _cellEdit = edit;
            bool done = false;
            void End(bool keep)
            {
                if (done) return;
                done = true;
                string text = edit.value;
                edit.RemoveFromHierarchy();
                if (_cellEdit == edit) _cellEdit = null;
                if (keep && text != was) SetCell(line, field, text);
            }
            edit.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) End(true);
                else if (e.keyCode == KeyCode.Escape) End(false);
                else return;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            edit.RegisterCallback<FocusOutEvent>(_ => End(true));
            edit.RegisterCallback<DetachFromPanelEvent>(_ => End(false));  // its cell rebuilt (an assessment): nothing half-typed is kept
            edit.schedule.Execute(() =>
            {
                edit.Focus();
                edit.SelectAll();
            });
            return (edit, End);
        }

        // An object's rows re-bound to the node selected in the scene.
        void RebindToSelection(ManifestLines.Line line)
        {
            string path = SelectedPath(out string why);
            if (path == null) ShowNotification(new GUIContent(why));
            else SetCell(line, Manifest.Cell.Object, path);
        }

        // How the sheet would name the node selected in the scene (ManifestScene.PathOf); null, and why, where none is selected
        // in the delivery or the delivery is not placed.
        string SelectedPath(out string why)
        {
            why = null;
            ManifestScene scene = _manifest == null ? null : ManifestsActions.SceneOf(_manifest);
            if (scene == null)
            {
                why = "Build first: the delivery is not in the open scene.";
                return null;
            }
            string path = scene.PathOf(Selection.activeTransform);
            if (path == null) why = "Select a node of the delivery in the scene first.";
            return path;
        }

        /// <summary>
        /// Give step <paramref name="step"/> an object the sheet does not: <paramref name="node"/> (a node of the delivery), with
        /// one row of <paramref name="behavior"/>, as one edit (a row added here, <see cref="ManifestsActions.SetAssigned"/>); then
        /// assess. Its line shows from then on, its row added.
        /// </summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="node">The node, in the open scene.</param>
        /// <param name="behavior">Its first behavior (what its node alone can build: <see cref="ManifestsActions.Assignable"/>).</param>
        /// <returns>Whether it was given (false: no manifest, the delivery not placed, or a node outside it).</returns>
        public bool AddObject(string step, Transform node, string behavior)
        {
            ManifestScene scene = _manifest == null ? null : ManifestsActions.SceneOf(_manifest);
            string path = scene?.PathOf(node);
            if (path == null) return false;
            Assign(ObjectLine(step, path), behavior, true);
            return true;
        }

        // An object's line in step, as the table shows it or (one the sheet does not give the step) as it will.
        ManifestLines.Line ObjectLine(string step, string path)
        {
            ManifestLines.Line head = _lines.FirstOrDefault(l => l.step == step);
            return head?.rows.Find(r => r.target == path)
                   ?? new ManifestLines.Line { step = step, row = head?.rows.Count ?? 0, target = path, description = ManifestLines.Leaf(path) };
        }

        // Add Object: the node selected in the scene, then the list of what it alone can build (its first behavior).
        void AddObjectMenu(ManifestLines.Line step, VisualElement under)
        {
            string path = SelectedPath(out string why);
            if (path == null)
            {
                ShowNotification(new GUIContent(why));
                return;
            }
            ShowUnder(AddMenu(ObjectLine(step.step, path)), under);
        }

        // One issue: its severity's icon, what it says, and Copy where its fix is another's.
        void Issue(ManifestLines.Line line, VisualElement into, string status, string text, string sheet = null)
        {
            var issue = Row();
            issue.style.marginTop = 2;
            issue.Add(Mark(ManifestStatus.Level(status)));
            issue.Add(new Label(text) { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal }, selection = { isSelectable = true } });
            if (ManifestStatus.NeedsYou(status))
                issue.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = $"{line.step}: \"{sheet ?? line.description}\": {text}")
                { text = "Copy", tooltip = "Copy it for whoever owns the sheet or the delivery: its fix is theirs." });
            (into ?? _detail).Add(issue);
        }

        // What a build would change, a line each (the first dozen).
        void Would(VisualElement into, List<Change> changes)
        {
            var heading = new Label("Build would");
            heading.AddToClassList("manifest-detail__heading");
            into.Add(heading);
            foreach (Change change in changes.Take(12))
                into.Add(new Label($"• {change.kind} {change.target}{(string.IsNullOrEmpty(change.action) ? "" : $": {change.action}")}")
                { style = { whiteSpace = WhiteSpace.Normal, marginLeft = 4 } });
            if (changes.Count > 12) into.Add(new Label($"  and {changes.Count - 12} more") { style = { marginLeft = 4, opacity = 0.7f } });
        }

        // Nothing selected: what a build would do as a whole, and what the steps share.
        void Overview()
        {
            if (_assessed == null) return;
            _detail.Add(new Label(_assessed.Plan().Text()) { style = { whiteSpace = WhiteSpace.Normal, unityFontStyleAndWeight = FontStyle.Bold } });
            IEnumerable<Object> shared = _assessed.shared.parts.Where(p => p != null);
            if (shared.Any()) Heading("What the steps share");
            foreach (Object part in shared) PartRow(_detail, part);
            foreach (string note in _assessed.shared.notes)
                _detail.Add(new Label($"▲ {note}") { style = { whiteSpace = WhiteSpace.Normal } });
        }

        void Heading(string text)
        {
            var heading = new Label(text);
            heading.AddToClassList("manifest-detail__heading");
            _detail.Add(heading);
        }

        /// <summary>A part's name as the window lists it: its kind, and the object it is on.</summary>
        /// <param name="part">A part a row holds.</param>
        public static string PartName(Object part)
            => part is Component component
                ? $"{ObjectNames.NicifyVariableName(component.GetType().Name)}  ({component.gameObject.name})"
                : part != null ? $"{ObjectNames.NicifyVariableName(part.GetType().Name)}  ({part.name})" : "";

        // One part: its kind and object, Select (in the scene) and Edit (its own editor, beside this window).
        void PartRow(VisualElement into, Object part)
        {
            var row = Row();
            row.AddToClassList("manifest-part");
            row.Add(new Image { image = AssetPreview.GetMiniThumbnail(part), style = { width = 16, height = 16, marginRight = 4, flexShrink = 0 } });
            row.Add(new Label(PartName(part)) { style = { flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden } });
            row.Add(new Button(() => SelectObjects(new[] { part }, frame: true)) { text = "Select", tooltip = "Select it in the scene and frame it." });
            row.Add(new Button(() => EditorUtility.OpenPropertyEditor(part)) { text = "Properties…", tooltip = EditTip(part) });
            // What a person adjusted on it in the scene: each field with what the build gave it, and Revert, which puts those back.
            List<ManifestAdjustment> own = _assessed == null || !(part is Component) ? null : _assessed.adjusted.FindAll(each => each.part == part);
            if (own != null && own.Count > 0)
                row.Add(new Button(() => RevertAdjusted((Component)part))
                {
                    text = "Revert",
                    tooltip = "Give it what the build gave it again: " + string.Join("; ", own.ConvertAll(each => each.Text())),
                });
            into.Add(row);
            if (own == null) return;
            foreach (ManifestAdjustment each in own)
            {
                var said = new Label($"Adjusted in the scene: {each.Text()}") { selection = { isSelectable = true } };
                said.AddToClassList("manifest-detail__text");
                said.AddToClassList("manifest-detail__edit");
                into.Add(said);
            }
        }

        /// <summary>Give what a person adjusted on <paramref name="part"/> in the scene what the build gave it again, as one undo; then assess.</summary>
        /// <param name="part">A part a row holds.</param>
        public void RevertAdjusted(Component part)
        {
            if (_manifest == null || part == null) return;
            Run("Revert Adjustments", run => ManifestsActions.RevertAdjustments(_manifest, part, run));
            Assess();
        }

        // -- selection, both ways -----------------------------------------------------------------

        // The lines' objects selected in the scene: their parts, else (nothing built) the nodes they name.
        void SelectInScene(List<ManifestLines.Line> lines, bool frame)
        {
            var objects = new List<Object>();
            ManifestScene scene = _manifest == null ? null : ManifestsActions.SceneOf(_manifest);
            foreach (ManifestLines.Line line in lines)
            {
                IReadOnlyList<Object> parts = Parts(line);
                if (parts.Count > 0)
                {
                    objects.AddRange(parts);
                    continue;
                }
                if (scene == null || line.IsStep) continue;
                Transform node = scene.Node(line.target);
                if (node != null) objects.Add(node.gameObject);
            }
            SelectObjects(objects, frame);
        }

        static void SelectObjects(IEnumerable<Object> parts, bool frame)
        {
            Object[] nodes = parts.Select(p => p is Component component ? component.gameObject : p).Where(p => p != null).Distinct().ToArray();
            if (nodes.Length == 0) return;
            Selection.objects = nodes;
            EditorGUIUtility.PingObject(nodes[0]);
            SceneView view = SceneView.lastActiveSceneView;
            if (frame && view != null) view.FrameSelected();
        }

        // The scene's selection changed: the row that holds the object is selected here.
        void OnSceneSelection()
        {
            if (_tree == null || !FollowSelection || _busy || focusedWindow == this) return;
            GameObject active = Selection.activeGameObject;
            if (active == null || !_owners.TryGetValue(active.GetInstanceID(), out int id)) return;
            _tree.SetSelectionById(id);
            _tree.ScrollToItemById(id);
        }

        void SelectLines(Func<ManifestLines.Line, bool> which)
        {
            var ids = new List<int>();
            foreach (var pair in _ids)
                if (which(pair.Key)) ids.Add(pair.Value);
            _tree.SetSelectionById(ids);
        }

        void Expand(Func<ManifestLines.Line, bool> which, bool open)
        {
            foreach (ManifestLines.Line step in _shown)
            {
                if (!which(step) || !_ids.TryGetValue(step, out int id)) continue;
                if (open) _tree.ExpandItem(id);
                else _tree.CollapseItem(id);
            }
        }

        void ExpandChosen(bool open)
        {
            foreach (ManifestLines.Line line in Chosen())
            {
                ManifestLines.Line step = line.IsStep ? line : _shown.FirstOrDefault(s => s.step == line.step);
                if (step == null || !_ids.TryGetValue(step, out int id)) continue;
                if (open) _tree.ExpandItem(id);
                else _tree.CollapseItem(id);
            }
        }

        // -- a row's menu: its own fix first ---------------------------------------------------------

        // The selected lines' menu; null with nothing selected.
        WindowMenu RowMenu()
        {
            List<ManifestLines.Line> chosen = Chosen();
            if (chosen.Count == 0 || _assessed == null) return null;
            var menu = new WindowMenu();
            List<string> steps = chosen.Select(l => l.step).Distinct().ToList();
            List<string> toBuild = steps.Where(id => _assessed.Find(id) != null && _assessed.Find(id).NeedsBuild).ToList();
            if (toBuild.Count > 0)
                menu.Item(toBuild.Count == 1 ? $"Build {toBuild[0]}" : $"Build {toBuild.Count} Steps", () => Build(toBuild),
                          tooltip: "Build only these steps (and what the steps share).");
            string fix = Fix(chosen);
            if (fix.Length > 0)
                menu.Item("Copy Fix", () => EditorGUIUtility.systemCopyBuffer = fix, tooltip: "What waits on the sheet's or the delivery's owner, as text for them.",
                          hint: "for the sheet's owner");
            menu.Separator();
            string them = chosen.Count == 1 ? $"'{(chosen[0].IsStep ? chosen[0].step : chosen[0].description)}'" : $"{chosen.Count} Rows";
            menu.Item($"Select {them} in Scene", () => SelectInScene(chosen, frame: false), tooltip: "Select what the rows act on in the scene (and show it in the Hierarchy).");
            menu.Item($"Frame {them} in Scene", () => SelectInScene(chosen, frame: true), tooltip: "Select it and frame it in the Scene view.", hint: "double-click");
            if (chosen.Count == 1)
            {
                // The line's behaviors: a tick gives or takes one, then each one's editors (what it built, its settings).
                menu.Separator();
                BehaviorEntries(chosen[0], menu);
            }
            else
                foreach (Object part in chosen.SelectMany(Editable).Distinct().Take(10))
                {
                    Object each = part;
                    menu.Item($"Edit/{PartName(each).Replace("/", "∕")}", () => EditorUtility.OpenPropertyEditor(each));
                }
            menu.Separator();
            bool anyLocked = steps.Any(id => _manifest.locked.Contains(id)), anyOpen = steps.Any(id => !_manifest.locked.Contains(id));
            string these = steps.Count == 1 ? $"'{steps[0]}'" : $"{steps.Count} Steps";
            if (anyOpen) menu.Item($"Lock {these}", () => SetLocked(steps, true), tooltip: "Locked: Build leaves the step as it is. Unlock to revise it.");
            if (anyLocked) menu.Item($"Unlock {these}", () => SetLocked(steps, false), tooltip: "Let Build bring the step in line with the sheet again.");
            menu.Item(chosen.Count == 1 ? $"Copy {them} to Clipboard" : $"Copy {chosen.Count} Names to Clipboard",
                      () => EditorGUIUtility.systemCopyBuffer = string.Join("\n", chosen.Select(l => l.IsStep ? l.step : l.description)),
                      tooltip: "The selected steps' IDs and objects' names, a line each.");
            return menu;
        }

        // What the chosen lines wait on a person for, as text for the sheet's or delivery's owner; empty when nothing.
        string Fix(List<ManifestLines.Line> chosen)
        {
            var text = new StringBuilder();
            foreach (ManifestLines.Line line in chosen)
            {
                ManifestAssessment.Step step = _assessed.Find(line.step);
                if (step == null) continue;
                IEnumerable<ManifestAssessment.Row> rows = line.IsStep
                    ? step.rows
                    : line.tokens.Where(k => k.row >= 0 && k.row < step.rows.Count).Select(k => step.rows[k.row]).Distinct();
                foreach (ManifestAssessment.Row row in rows)
                {
                    if (!ManifestStatus.NeedsYou(row.Status)) continue;
                    text.Append(row.step).Append(" row ").Append(row.source + 1).Append(": \"").Append(row.text).Append("\"\n");
                    foreach (string problem in row.problems) text.Append("  ").Append(problem).Append('\n');
                    if (row.state == ManifestAssessment.State.Unsupported)
                        text.Append("  ").Append(row.behavior).Append(": ").Append(ManifestStatus.Help(row.Status)).Append('\n');
                }
            }
            return text.ToString();
        }

        void ExportMenu(VisualElement under)
        {
            var menu = new WindowMenu();
            string report = ManifestLines.IssuesReport(_plan, _assessed, _manifest);
            menu.Item("Copy Issues", report.Length > 0 ? () => EditorGUIUtility.systemCopyBuffer = report : (Action)null,
                      tooltip: "What waits on the sheet's or the delivery's owner, and what this project changed, for them.", hint: "Markdown");
            menu.Item("Copy Table", () => EditorGUIUtility.systemCopyBuffer = Table(), tooltip: "The table as shown.", hint: "tab separated");
            // Above the button: it stands at the window's foot.
            menu.Show(rootVisualElement, new Vector2(under.worldBound.xMin, under.worldBound.yMin - 48f));
        }

        /// <summary>The table as shown, tab separated: a line a step and a line each of its objects, with its status and behaviors (and its Notes, where that column is shown).</summary>
        public string Table()
        {
            bool notes = _tree != null && _tree.columns["notes"] is Column column && column.visible;
            string Notes(ManifestLines.Line line) => notes ? "\t" + line.notes.Replace('\n', ' ').Replace('\t', ' ') : "";
            var text = new StringBuilder("Step\tStatus\tSection\tName\tDescription\tBehaviors\tObjects" + (notes ? "\tNotes" : "") + "\n");
            foreach (ManifestLines.Line step in _shown)
            {
                string name = step.description == step.step ? "" : step.description;
                text.Append(string.Join("\t", step.step, step.label, step.section, name, step.about.Replace('\n', ' ').Replace('\t', ' '), step.behaviors, step.acts))
                    .Append(Notes(step)).Append('\n');
                foreach (ManifestLines.Line row in step.rows)
                    text.Append(string.Join("\t", "", row.label, "", row.description, "", row.behaviors, "")).Append(Notes(row)).Append('\n');
            }
            return text.ToString();
        }

        // -- the manifest's scene ---------------------------------------------------------------------

        SceneAsset SceneAsset()
            => _manifest == null || string.IsNullOrEmpty(_manifest.scene) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(_manifest.scene);

        void OpenScene()
        {
            if (SceneAsset() == null || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(_manifest.scene);
            Assess();
        }

        /// <summary>
        /// Whether the open scene is where the manifest builds: its own scene, opened first where another is open (that one's changes
        /// saved as the person says; false where they cancel); a manifest with none builds in the open scene.
        /// </summary>
        internal bool InItsScene()
        {
            if (SceneAsset() == null || SceneManager.GetActiveScene().path == _manifest.scene) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(_manifest.scene, OpenSceneMode.Single);
            return SceneManager.GetActiveScene().path == _manifest.scene;
        }
    }
}
