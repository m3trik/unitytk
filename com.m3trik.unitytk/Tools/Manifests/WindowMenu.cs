using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// A menu drawn inside its window, in the manifest windows' look (<see cref="EditorLook"/>, the
    /// <c>window-menu</c> classes): a dark menu, never the system's white one. It holds actions (one closes
    /// it), toggles (it stays open while they are ticked, as a checkbox menu does) and sections (an entry
    /// named <c>Section/Entry</c> is listed under a heading), and may lead with a title and a search field
    /// (<see cref="Search"/>: typing shows only the entries that hold what is typed, Enter picks the first).
    /// It closes on a click outside it, on Escape, or once the pointer has left it.
    /// </summary>
    /// <remarks>
    /// Prior art: <c>GenericMenu</c> and a <c>ContextualMenuManipulator</c>'s menu are the operating
    /// system's (white on Windows, no style sheet reaches them); UI Toolkit's <c>GenericDropdownMenu</c>
    /// closes on every pick, so a checkbox list would reopen after each tick, and its parts are styled by
    /// Unity's own classes. A small overlay in the window is all of it.
    /// </remarks>
    internal sealed class WindowMenu
    {
        // How far (pixels) the pointer may stray from the menu before it closes.
        const float Leave = 28f;

        readonly List<VisualElement> _entries = new List<VisualElement>();
        readonly HashSet<string> _sections = new HashSet<string>();
        readonly Dictionary<VisualElement, Action> _picks = new Dictionary<VisualElement, Action>();
        VisualElement _overlay, _box;
        ToolbarSearchField _search;
        // Whether a press began inside it since it opened: an entry is picked by a release that follows one. The release of the
        // click that opened it is none (it opens on a press), and where it opened over its opener (no room below) that release
        // ticked whatever entry it landed on, every time (the + menu's last).
        bool _pressed;

        /// <summary>Whether it holds no entry yet (a title is none).</summary>
        public bool Empty => !_entries.Exists(e => e.ClassListContains("window-menu__item"));

        /// <summary>Raised once as it closes, however it was closed.</summary>
        public event Action Closed;

        /// <summary>Add an action: a click runs it and closes the menu. A null <paramref name="run"/> is said, not done.</summary>
        /// <param name="path">Its text; <c>Section/Text</c> lists it under the section's heading.</param>
        /// <param name="run">What a click does; null: shown greyed.</param>
        /// <param name="on">Whether it is shown ticked.</param>
        /// <param name="tooltip">What a hover says.</param>
        /// <param name="hint">A few quiet words at its right (a count, a state, a name); empty: none.</param>
        public void Item(string path, Action run, bool on = false, string tooltip = "", string hint = "")
        {
            VisualElement row = Row(path, tooltip, run != null);
            row.Add(Check(on, false));
            row.Add(Text(path));
            AddHint(row, hint);
            if (run != null)
            {
                void Pick()
                {
                    Close();
                    run();
                }
                _picks[row] = Pick;
                row.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (e.button == 0 && _pressed) Pick();
                });
            }
            _entries.Add(row);
        }

        /// <summary>Add a toggle: a click ticks it or clears it and the menu stays open.</summary>
        /// <param name="path">Its text; <c>Section/Text</c> lists it under the section's heading.</param>
        /// <param name="on">Whether it starts ticked.</param>
        /// <param name="changed">Called with its new state on each click; null: shown greyed.</param>
        /// <param name="tooltip">What a hover says.</param>
        /// <param name="hint">A few quiet words at its right (a state); empty: none.</param>
        public void Toggle(string path, bool on, Action<bool> changed, string tooltip = "", string hint = "")
        {
            VisualElement row = Row(path, tooltip, changed != null);
            VisualElement check = Check(on, true);
            row.Add(check);
            row.Add(Text(path));
            AddHint(row, hint);
            if (changed != null)
            {
                void Pick()
                {
                    on = !on;
                    check.EnableInClassList("window-menu__check--on", on);
                    changed(on);
                }
                _picks[row] = Pick;
                row.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (e.button == 0 && _pressed) Pick();
                });
            }
            _entries.Add(row);
        }

        /// <summary>
        /// Add a choice of one among <paramref name="options"/> on one line: its name, and a dropdown of the options (Unity's
        /// <see cref="DropdownField"/>); a pick calls <paramref name="changed"/> and leaves the menu open (it closes as any entry does,
        /// the pointer leaving it).
        /// </summary>
        /// <param name="path">Its name; <c>Section/Name</c> lists it under the section's heading.</param>
        /// <param name="options">The options' words, in order.</param>
        /// <param name="index">The option chosen now.</param>
        /// <param name="changed">Called with the picked option's place.</param>
        /// <param name="tooltip">What a hover says.</param>
        public void Choice(string path, IReadOnlyList<string> options, int index, Action<int> changed, string tooltip = "")
        {
            VisualElement row = Row(path, tooltip, changed != null);
            row.AddToClassList("window-menu__choice");
            row.Add(Text(path));
            var field = new DropdownField(options.ToList(), Mathf.Clamp(index, 0, Math.Max(0, options.Count - 1))) { name = "choice", tooltip = tooltip ?? "" };
            field.AddToClassList("window-menu__dropdown");
            field.SetEnabled(changed != null);
            field.RegisterValueChangedCallback(e =>
            {
                int picked = options.ToList().IndexOf(e.newValue);
                if (picked >= 0) changed?.Invoke(picked);
            });
            row.Add(field);
            _entries.Add(row);
        }

        /// <summary>Add a title: a heading of its own that no section starts and a search never hides.</summary>
        /// <param name="text">What it says.</param>
        public void Title(string text)
        {
            var title = new Label(text);
            title.AddToClassList("window-menu__heading");
            title.AddToClassList("window-menu__title");
            _entries.Add(title);
        }

        /// <summary>
        /// Lead it with a search field, focused as it opens: typing shows only the entries whose words, or what a hover on
        /// them says, hold every word typed (any case), each under its heading; Enter picks the first one shown.
        /// </summary>
        /// <param name="tooltip">What a hover on the field says.</param>
        public void Search(string tooltip = "Type to find an entry by its name or what it does; Enter picks the first.")
        {
            if (_search != null) return;
            _search = new ToolbarSearchField { tooltip = tooltip };
            _search.AddToClassList("window-menu__search");
            _search.RegisterValueChangedCallback(e => Filter(e.newValue));
            _search.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                Pick(Shown());
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
        }

        /// <summary>The words of the entries a search shows now, in order (every entry's before one is typed).</summary>
        public IReadOnlyList<string> Showing()
        {
            var shown = new List<string>();
            foreach (VisualElement entry in _entries)
                if (entry.ClassListContains("window-menu__item") && entry.style.display != DisplayStyle.None)
                    shown.Add(entry.Q<Label>(className: "window-menu__text")?.text ?? "");
            return shown;
        }

        /// <summary>Search for <paramref name="words"/>, as typing them in the search field does (<see cref="Search"/>).</summary>
        /// <param name="words">What is searched for; empty shows every entry.</param>
        public void Find(string words)
        {
            _search?.SetValueWithoutNotify(words ?? "");
            Filter(words);
        }

        // Show the entries that hold every word of words (all of them where it is empty), each heading over one shown, the
        // separators only while nothing is typed.
        void Filter(string words)
        {
            string[] wanted = (words ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool all = wanted.Length == 0;
            VisualElement heading = null;
            bool any = false;
            foreach (VisualElement entry in _entries)
            {
                if (entry.ClassListContains("window-menu__title")) continue;
                if (entry.ClassListContains("window-menu__heading"))
                {
                    Show(heading, all || any);
                    heading = entry;
                    any = false;
                    continue;
                }
                if (entry.ClassListContains("window-menu__separator"))
                {
                    Show(entry, all);
                    continue;
                }
                string said = entry.userData as string ?? "";
                bool shown = all || Array.TrueForAll(wanted, w => said.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
                Show(entry, shown);
                any |= shown;
            }
            Show(heading, all || any);
        }

        static void Show(VisualElement entry, bool shown)
        {
            if (entry != null) entry.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The first entry a search shows that does something; null where none does.
        VisualElement Shown()
        {
            foreach (VisualElement entry in _entries)
                if (_picks.ContainsKey(entry) && entry.style.display != DisplayStyle.None) return entry;
            return null;
        }

        void Pick(VisualElement entry)
        {
            if (entry != null && _picks.TryGetValue(entry, out Action pick)) pick();
        }

        /// <summary>Add a line between entries (none at its top, none twice).</summary>
        public void Separator()
        {
            if (_entries.Count == 0 || _entries[_entries.Count - 1].ClassListContains("window-menu__separator")) return;
            var line = new VisualElement();
            line.AddToClassList("window-menu__separator");
            _entries.Add(line);
        }

        /// <summary>Show it in <paramref name="window"/> (the window's root), its top left at <paramref name="at"/> (panel coordinates), kept inside.</summary>
        /// <param name="window">The window's root, wearing <see cref="EditorLook"/>.</param>
        /// <param name="at">Where its top left goes, in panel coordinates (an element's <c>worldBound</c>, a pointer's position).</param>
        public void Show(VisualElement window, Vector2 at) => Show(window, at, at.y);

        /// <summary>
        /// Show it in <paramref name="window"/> (the window's root) under <paramref name="opener"/>, its top left at the opener's bottom
        /// left; where there is no room below, above it, its bottom at the opener's top, so it never covers what opened it.
        /// </summary>
        /// <param name="window">The window's root, wearing <see cref="EditorLook"/>.</param>
        /// <param name="opener">What opened it, in panel coordinates (its <c>worldBound</c>).</param>
        public void Show(VisualElement window, Rect opener) => Show(window, new Vector2(opener.xMin, opener.yMax), opener.yMin);

        // Its top left at at, or its bottom at above where it does not fit below (panel coordinates).
        void Show(VisualElement window, Vector2 at, float above)
        {
            if (window == null || _entries.Count == 0) return;
            if (_entries[_entries.Count - 1].ClassListContains("window-menu__separator")) _entries.RemoveAt(_entries.Count - 1);
            _pressed = false;
            _overlay = new VisualElement { focusable = true };
            _overlay.AddToClassList("window-menu__overlay");
            _box = new VisualElement();
            _box.AddToClassList("window-menu");
            _box.RegisterCallback<PointerDownEvent>(_ => _pressed = true, TrickleDown.TrickleDown);
            if (_search != null) _box.Add(_search);
            foreach (VisualElement entry in _entries) _box.Add(entry);
            _overlay.Add(_box);
            window.Add(_overlay);
            Vector2 local = window.WorldToLocal(at);
            float top = window.WorldToLocal(new Vector2(at.x, above)).y;
            _box.style.left = local.x;
            _box.style.top = local.y;
            // Inside the window: moved back once its size is known.
            _box.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                Rect room = window.contentRect;
                float x = Mathf.Clamp(local.x, 0f, Mathf.Max(0f, room.width - _box.layout.width - 2f));
                float y = local.y + _box.layout.height > room.height ? Mathf.Max(0f, top - _box.layout.height) : local.y;
                _box.style.left = x;
                _box.style.top = y;
            });
            _overlay.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == _overlay) Close();
            });
            _overlay.RegisterCallback<PointerMoveEvent>(e =>
            {
                Rect near = _box.worldBound;
                near.xMin -= Leave;
                near.yMin -= Leave;
                near.xMax += Leave;
                near.yMax += Leave;
                if (!near.Contains(e.position)) Close();
            });
            _overlay.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape) Close();
            });
            VisualElement overlay = _overlay;
            ToolbarSearchField search = _search;
            overlay.schedule.Execute(() =>
            {
                if (search != null) search.Q<TextField>()?.Focus();
                else overlay.Focus();
            });
        }

        /// <summary>Close it, if it is open.</summary>
        public void Close()
        {
            if (_overlay == null) return;
            _overlay.RemoveFromHierarchy();
            _overlay = null;
            Closed?.Invoke();
            Closed = null;
        }

        // A row for an entry, under its section's heading where its path names one.
        VisualElement Row(string path, string tooltip, bool enabled)
        {
            int slash = path.IndexOf('/');
            if (slash > 0 && _sections.Add(path.Substring(0, slash)))
            {
                Separator();
                var heading = new Label(path.Substring(0, slash));
                heading.AddToClassList("window-menu__heading");
                _entries.Add(heading);
            }
            var row = new VisualElement { tooltip = tooltip ?? "" };
            // What a search reads: its words, and what a hover on it says (its tooltip's plain words).
            row.userData = (slash > 0 ? path.Substring(slash + 1) : path) + "\n" + Regex.Replace(tooltip ?? "", "<[^>]+>", "");
            row.AddToClassList("window-menu__item");
            if (!enabled) row.AddToClassList("window-menu__item--disabled");
            return row;
        }

        static void AddHint(VisualElement row, string hint)
        {
            if (string.IsNullOrEmpty(hint)) return;
            var quiet = new Label(hint);
            quiet.AddToClassList("window-menu__hint");
            row.Add(quiet);
        }

        static Label Text(string path)
        {
            int slash = path.IndexOf('/');
            var text = new Label(slash > 0 ? path.Substring(slash + 1) : path);
            text.AddToClassList("window-menu__text");
            return text;
        }

        // A toggle's box, or an action's tick where it is on: the drawn check (VectorIcons), coloured by the style sheet.
        static VisualElement Check(bool on, bool box)
        {
            var check = new M3trik.Unitytk.Kernel.VectorIcon("check");
            check.style.width = 13;
            check.style.height = 13;
            check.AddToClassList("window-menu__check");
            if (box) check.AddToClassList("window-menu__check--box");
            check.EnableInClassList("window-menu__check--on", on);
            return check;
        }
    }
}
