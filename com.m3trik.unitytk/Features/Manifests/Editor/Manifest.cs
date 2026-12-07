using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// What a sheet builds in this project, as one asset: what the sheet is read with (the sheet, its
    /// template's choice, the delivery's files and its own names: kept here, as a scene keeps its own,
    /// never in a file beside the sheet), its plan (the sheet as read), the delivery the plan is built
    /// into (the model and any extra files beside it), the scene that holds the result, the steps a
    /// person locked, and each kit's own settings. The built scene is made from it (and made anew on a
    /// reset), so what a person sets is kept here, not in that scene. The Manifest
    /// window (Tools > unitytk > Manifest) opens on one; Create > unitytk > Manifest makes one, as
    /// <see cref="ManifestsActions.Create"/> does from a plan.
    /// </summary>
    [CreateAssetMenu(menuName = "unitytk/Manifest", fileName = "Manifest")]
    public sealed class Manifest : ScriptableObject
    {
        [Tooltip("The plan: the JSON the sheet's reader writes (the sheet's steps and rows, each read as a behavior).")]
        public TextAsset plan;

        [Tooltip("The delivery's model (an imported FBX), placed in the scene once.")]
        public GameObject delivery;

        [Tooltip("Files whose nodes join the delivery (anchors, viewpoints a delivery authors in files of their own), placed beside it.")]
        public List<GameObject> extras = new List<GameObject>();

        [Tooltip("Where the built scene is saved (a .unity path under Assets); empty: the open scene, unsaved.")]
        public string scene = "";

        [Tooltip("The asset folder the files the plan's steps name are found under, at their paths (a step's sound; empty: the plan's folder).")]
        [FormerlySerializedAs("soundFolder")]
        public string assetFolder = "";

        [Tooltip("The sheet: a CSV's path (from the project's folder, or a full one) or its URL. What the plan is read from again when " +
                 "the sheet changes (Read Again). Empty: not known here.")]
        public string sheet = "";

        [Tooltip("Where the files the sheet names are read from (its recordings, its narration, the project's own clause templates in " +
                 "clauses/), a folder's path from the project's folder or a full one. Empty: the sheet's folder (a URL's: the project's).")]
        public string sheetFolder = "";

        /// <summary>The template a sheet is read with where <see cref="mapping"/> names none: the reader's own default.</summary>
        public const string DefaultMapping = "interactive";

        [Tooltip("The sheet's mapping template, by name: a built-in one (interactive, linear, default) or one of your own mapping " +
                 "presets. Empty: interactive.")]
        public string mapping = DefaultMapping;

        [Tooltip("The template's option values, by name (audio: narrate).")]
        public List<Value> options = new List<Value>();

        [Tooltip("The delivery's files the sheet is read against (FBX, GLB or USD), in order, where they are written (a path from the " +
                 "project's folder, or a full one): what reading the sheet again stages into the project beside the plan.")]
        public List<string> sources = new List<string>();

        [Tooltip("Files whose nodes join the delivery but whose takes no step plays (an older delivery's arrows, its viewpoints), " +
                 "where they are written: staged beside the delivery's.")]
        public List<string> extraSources = new List<string>();

        [Tooltip("The delivery's own name rules over the template's reading's: inline, viewpoint and arrow (regular expressions), " +
                 "and suffixes (the node-name endings its builds use, apart by commas).")]
        public List<Value> names = new List<Value>();

        [Tooltip("Nodes renamed since the sheet was written: the old name, then the new one. A row naming the old reads the new.")]
        public List<Value> renamed = new List<Value>();

        [Tooltip("Step IDs retired, as the sheet writes them: no step carries one again, no jump goes to one.")]
        public List<string> retired = new List<string>();

        [Tooltip("The steps a build leaves as they are, by ID (locked in the Manifest window).")]
        public List<string> locked = new List<string>();

        [Tooltip("Each kit's own settings (what its behaviors build by); a kit with none here builds by its defaults.")]
        public List<ScriptableObject> settings = new List<ScriptableObject>();

        [Tooltip("The behaviors a build leaves out, by name: every row of one is off (turned off in the Manifest window).")]
        public List<string> off = new List<string>();

        [Tooltip("Where this project differs from the sheet, an object of a step at a time: a behavior the sheet gives it left out, " +
                 "or one the sheet does not give it added. Listed for the sheet's owner in the window's Export.")]
        public List<Edit> edits = new List<Edit>();

        /// <summary>What an edit or an object's own values are kept for: a behavior of one object in one step, one row of it or every row.</summary>
        [System.Serializable]
        public abstract class Entry
        {
            [Tooltip("The step's ID.")]
            public string step = "";

            [Tooltip("The object, as the sheet's rows name it (a node's path in the delivery); empty: the step's own row.")]
            public string target = "";

            [Tooltip("The behavior's name.")]
            public string behavior = "";

            [Tooltip("Which of the step's rows it is, by its place among them in the sheet as it was kept (from 0); -1: every row of the " +
                     "behavior the object has, or a row added here. Where the row's key is kept, the key says which row it is.")]
            public int row = -1;

            [Tooltip("The row's key as the sheet writes it (the values its block declares distinct: a button's label, an arrow's where), " +
                     "one a line: which row of the behavior on the object it is, wherever the sheet moves it. Empty: a block that declares " +
                     "none (one to an object in a step), or every row.")]
            public string key = "";

            /// <summary>
            /// The name it is matched to a row by (<see cref="ManifestBehaviors.Same"/>): its behavior, or the part of one it was
            /// saved under (an edit a manifest kept before its builders were folded into blocks: <c>goto</c>, of <c>button</c>).
            /// </summary>
            public virtual string Keyed => behavior;
        }

        /// <summary>One difference from the sheet: a behavior of one object in one step, left out or added.</summary>
        [System.Serializable]
        public sealed class Edit : Entry
        {
            /// <inheritdoc/>
            public override string Keyed => string.IsNullOrEmpty(part) ? behavior : part;

            [Tooltip("Added here (the sheet does not give the object this behavior in this step); off: left out (the sheet does).")]
            public bool add;

            [Tooltip("The part of its behavior an added row is built by, where the behavior has more than one (a button's pause, goto " +
                     "or exit), kept for a row a manifest added before its builders were folded into blocks; empty: its block's.")]
            public string part = "";

            [Tooltip("An added row's Settings, by the sheet's names, as a sheet would write them (a child of its block: trigger hold): " +
                     "its block reads them as it reads a sheet's row.")]
            public List<Value> settings = new List<Value>();
        }

        [Tooltip("An object's own values for a behavior in a step: its settings over its kit's (an arrow's colour, a button held to play), " +
                 "and its row's fields over the sheet's (the take it plays, the step it goes to: what a row this project added needs). " +
                 "Kept, marked and reverted as edits.")]
        public List<Tune> tunes = new List<Tune>();

        [Tooltip("What the last build gave the parts a behavior builds from its settings (an arrow's size), so the next tells a person's " +
                 "change in the scene from a change of the settings. Written by every build.")]
        public List<Value> built = new List<Value>();

        [Tooltip("What a person changed in the scene on a part a build made (where a page comes up, how long a press is held), by the " +
                 "part's place in the scene and its field. Kept over what every later build gives the part; listed and reverted with the edits.")]
        public List<Value> adjusted = new List<Value>();

        [Tooltip("The helpers a person moved from where a build placed them (a viewpoint, a picture's camera, an arrow), each by the key " +
                 "its kit placed it under, its place as that kit writes it. Every build puts them back, in this scene or one built anew; " +
                 "listed and reverted with the other adjustments.")]
        public List<Value> moved = new List<Value>();

        [Tooltip("The cells this project writes over the sheet's, a line of the Manifest window at a time: a step's name (its page's " +
                 "heading: built), its description and Notes (for people, never built), an object's node (its rows re-bound to another) " +
                 "and its Notes. Kept, listed and reverted as edits; the sheet is not changed.")]
        [FormerlySerializedAs("notes")]
        public List<Cell> cells = new List<Cell>();

        /// <summary>One cell of a line written here over the sheet's.</summary>
        [System.Serializable]
        public sealed class Cell
        {
            /// <summary>A line's Notes: for people, never built.</summary>
            public const string Notes = "notes";
            /// <summary>A step's name: its line's words and its page's heading.</summary>
            public const string Name = "name";
            /// <summary>A step's description: for people, never built.</summary>
            public const string Description = "description";
            /// <summary>An object's node: the path its rows act on in place of the sheet's (<see cref="target"/>).</summary>
            public const string Object = "object";

            /// <summary>The cells a line may write: <see cref="Notes"/>, <see cref="Name"/>, <see cref="Description"/>, <see cref="Object"/>.</summary>
            public static readonly string[] Fields = { Notes, Name, Description, Object };

            [Tooltip("The step's ID.")]
            public string step = "";

            [Tooltip("The object, as the sheet's rows name it (a node's path in the delivery); empty: the step's own line.")]
            public string target = "";

            [Tooltip("Which cell: notes, name or description (a step's), or object (an object's node). Empty: notes.")]
            public string field = Notes;

            [Tooltip("Its text: the Notes, the name, the description, or the node's path the object's rows act on.")]
            public string text = "";

            /// <summary>Which cell it is: <see cref="field"/>, its Notes where empty (a manifest kept before a line wrote more).</summary>
            public string Field => string.IsNullOrEmpty(field) ? Notes : field;
        }

        /// <summary>The cell <paramref name="field"/> kept here for <paramref name="target"/> in <paramref name="step"/> over the sheet's; null where none is.</summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object, as the sheet names it; empty: the step's own line.</param>
        /// <param name="field">Which cell (<see cref="Cell.Fields"/>).</param>
        public string CellOf(string step, string target, string field)
        {
            foreach (Cell each in cells)
                if (each != null && each.step == step && each.target == (target ?? "") && each.Field == field) return each.text;
            return null;
        }

        /// <summary>One object's own values for a behavior in a step: its settings over its kit's, and its row's fields over the sheet's.</summary>
        [System.Serializable]
        public sealed class Tune : Entry
        {
            [Tooltip("Its own settings, each by its name in its kit's settings, as text.")]
            public List<Value> values = new List<Value>();

            [Tooltip("Its row's own fields, each by the plan's name for it (the take it plays, the step it goes to), as text.")]
            public List<Value> fields = new List<Value>();

            /// <summary>Its own setting named <paramref name="name"/>; null where it keeps none.</summary>
            /// <param name="name">A setting's name.</param>
            public string Get(string name) => Value.Find(values, name);

            /// <summary>Keep <paramref name="value"/> as its own setting named <paramref name="name"/>; null: keep none.</summary>
            /// <param name="name">A setting's name.</param>
            /// <param name="value">Its value, as text; null drops it.</param>
            public void Set(string name, string value) => Value.Put(values, name, value);

            /// <summary>Its row's own field named <paramref name="name"/>; null where it keeps none.</summary>
            /// <param name="name">A row field's name.</param>
            public string Field(string name) => Value.Find(fields, name);

            /// <summary>Keep <paramref name="value"/> as its row's own field named <paramref name="name"/>; null: keep none.</summary>
            /// <param name="name">A row field's name.</param>
            /// <param name="value">Its value, as text; null drops it.</param>
            public void SetField(string name, string value) => Value.Put(fields, name, value);

            /// <summary>Whether it keeps nothing: neither a setting nor a field.</summary>
            public bool Empty => values.Count == 0 && fields.Count == 0;
        }

        /// <summary>A named value, as text.</summary>
        [System.Serializable]
        public sealed class Value
        {
            [Tooltip("Its name.")]
            public string name = "";

            [Tooltip("Its value, as text (a number in invariant form, a color as its four numbers r,g,b,a, or #RRGGBBAA; a choice by its name).")]
            public string value = "";

            // The value named name in list; null where it has none.
            internal static string Find(List<Value> list, string name)
            {
                foreach (Value each in list)
                    if (each != null && each.name == name) return each.value;
                return null;
            }

            // Keep value under name in list (null: drop it).
            internal static void Put(List<Value> list, string name, string value)
            {
                list.RemoveAll(each => each == null || each.name == name);
                if (value != null) list.Add(new Value { name = name, value = value });
            }
        }

        /// <summary>The object's own values for <paramref name="behavior"/> in <paramref name="step"/>; null where it keeps none.</summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object, as the sheet names it; empty: the step's own row.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="row">Which of the step's rows (<see cref="Entry.row"/>): its own, else one kept for every row; -1: the one kept for every row.</param>
        public Tune TuneOf(string step, string target, string behavior, int row = -1) => Find(tunes, step, target, behavior, row);

        /// <summary>The edit of <paramref name="behavior"/> on <paramref name="target"/> in <paramref name="step"/>; null where it keeps none.</summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object, as the sheet names it; empty: the step's own row.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="row">Which of the step's rows (<see cref="Entry.row"/>): its own, else one kept for every row; -1: the one kept for every row.</param>
        public Edit EditOf(string step, string target, string behavior, int row = -1) => Find(edits, step, target, behavior, row);

        /// <summary>
        /// Whether <paramref name="behavior"/> is switched off here (<see cref="off"/>), by whatever name it was saved or a row
        /// says it (<see cref="ManifestBehaviors.Same"/>).
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        public bool IsOff(string behavior) => off.Exists(name => ManifestBehaviors.Same(name, behavior));

        // The entry of list for one object's behavior in a step: row's own, else the one kept for every row.
        T Find<T>(List<T> list, string step, string target, string behavior, int row) where T : Entry
        {
            T every = null;
            foreach (T each in list)
            {
                if (Is(each, step, target, behavior, row)) return each;
                if (each != null && each.row == -1 && Is(each, step, target, behavior, -1)) every = each;
            }
            return every;
        }

        /// <summary>
        /// Whether <paramref name="each"/> is kept for <paramref name="target"/>'s <paramref name="behavior"/> in
        /// <paramref name="step"/>, for the sheet's row at <paramref name="row"/> (-1: for every row, or a row added here). A row is
        /// told by its key (<see cref="Entry.key"/>, <see cref="ManifestsActions.KeyOf"/>), never its place: a row written above it
        /// in the sheet leaves its edits on it. An entry kept with no key for a block that declares one, and a row of a behavior that
        /// is no sheet word, go by its place.
        /// </summary>
        /// <param name="each">An edit or an object's own values.</param>
        /// <param name="step">The step's ID.</param>
        /// <param name="target">The object, as the sheet names it; empty: the step's own row.</param>
        /// <param name="behavior">The behavior's name.</param>
        /// <param name="row">The row's place among the step's rows of the plan as read now; -1: every row, or one added here.</param>
        public bool Is(Entry each, string step, string target, string behavior, int row)
        {
            if (each == null || each.step != step || each.target != (target ?? "") || !ManifestBehaviors.Same(each.Keyed, behavior)) return false;
            if (row < 0 || each.row < 0) return each.row == row;
            // A sheet word's row is told by its key; a behavior that is no word (an old sentence sheet's builder, a project's
            // own) declares none, and goes by its place.
            bool keyed = SheetWords.Of(behavior ?? "") != null && (!string.IsNullOrEmpty(each.key) || !ManifestsActions.HasKey(behavior));
            string wanted = keyed ? ManifestsActions.KeyAt(this, step, row) : null;
            return wanted != null ? (each.key ?? "") == wanted : each.row == row;
        }

        /// <summary>The settings of type <typeparamref name="T"/> it keeps; null where it keeps none (the kit's defaults apply).</summary>
        /// <typeparam name="T">A kit's settings type.</typeparam>
        public T Settings<T>() where T : ScriptableObject => Settings(typeof(T)) as T;

        /// <summary>The settings of <paramref name="type"/> it keeps; null where it keeps none.</summary>
        /// <param name="type">A kit's settings type.</param>
        public ScriptableObject Settings(System.Type type)
        {
            foreach (ScriptableObject each in settings)
                if (each != null && type.IsInstanceOfType(each)) return each;
            return null;
        }
    }
}
