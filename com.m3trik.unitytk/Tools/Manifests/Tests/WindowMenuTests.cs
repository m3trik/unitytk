using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// <see cref="WindowMenu"/> and <see cref="EditorLook"/>: a window wears the manifest windows' look once; its
    /// menu is drawn inside it, sections under their headings, an entry with nothing to do greyed; a toggle
    /// keeps it open and says its new state; it closes once, saying so.
    /// </summary>
    public class WindowMenuTests
    {
        [Test]
        public void A_window_wears_the_look_and_its_menu_is_drawn_inside_it()
        {
            var root = new VisualElement();
            Assert.That(EditorLook.Apply(root), Is.True, "the look is found in the package");
            EditorLook.Apply(root);
            Assert.That(root.ClassListContains(EditorLook.RootClass) && root.styleSheets.count == 1, "worn once");

            var menu = new WindowMenu();
            bool ran = false, ticked = false;
            int closed = 0;
            menu.Item("Build", () => ran = true);
            menu.Item("Nothing to do", null);
            menu.Toggle("Behaviors/Highlight", false, on => ticked = on);
            menu.Closed += () => closed++;
            menu.Show(root, Vector2.zero);
            VisualElement overlay = root.Q(className: "window-menu__overlay");
            Assert.That(overlay, Is.Not.Null, "drawn in the window, not by the system");
            var items = overlay.Query(className: "window-menu__item").ToList();
            Assert.That(items.Select(i => i.Q<Label>(className: "window-menu__text").text), Is.EqualTo(new[] { "Build", "Nothing to do", "Highlight" }));
            Assert.That(items[1].ClassListContains("window-menu__item--disabled"), "nothing to do: greyed");
            Assert.That(overlay.Q<Label>(className: "window-menu__heading").text, Is.EqualTo("Behaviors"), "a section under its heading");
            Assert.That(ran || ticked, Is.False, "nothing runs until clicked");

            menu.Close();
            menu.Close();
            Assert.That(closed, Is.EqualTo(1), "closed once, said once");
            Assert.That(root.Q(className: "window-menu__overlay"), Is.Null);
        }

        // The user (2026-12-01): a choice of one in a menu takes one line, a dropdown, not a line per option.
        [Test]
        public void A_choice_of_one_is_a_dropdown_on_one_line_and_its_pick_is_said()
        {
            var host = EditorWindow.GetWindow<Host>();
            VisualElement root = host.rootVisualElement;
            EditorLook.Apply(root);
            var menu = new WindowMenu();
            int picked = -1;
            menu.Choice("Options/Chip Labels", new[] { "Type Only", "Short", "Medium" }, 2, i => picked = i, "How much a chip says.");
            menu.Show(root, Vector2.zero);
            VisualElement overlay = root.Q(className: "window-menu__overlay");
            var rows = overlay.Query(className: "window-menu__item").ToList();
            Assert.That(rows, Has.Count.EqualTo(1), "one line");
            DropdownField field = rows[0].Q<DropdownField>("choice");
            Assert.That((field.value, field.choices.Count), Is.EqualTo(("Medium", 3)), "the option chosen now, among them all");
            field.value = "Short";  // as a pick sets it
            Assert.That(picked, Is.EqualTo(1), "its pick is said by its place");
            Assert.That(root.Q(className: "window-menu__overlay"), Is.Not.Null, "the menu stays open");
            menu.Close();
            host.Close();
        }

        [Test]
        public void A_search_shows_the_entries_whose_words_or_tooltip_hold_what_is_typed_under_their_headings()
        {
            // Revision 4.2 (2026-11-27): the + menu is searched by a word's name and what it does.
            var root = new VisualElement();
            EditorLook.Apply(root);
            var menu = new WindowMenu();
            menu.Title("Add to 'LID'");
            menu.Search();
            string picked = null;
            menu.Toggle("Placard/Button", false, on => picked = on ? "button" : null, "A choice that goes to a step.");
            menu.Toggle("Hints/Arrow", false, on => picked = on ? "arrow" : null, "<b>Points</b> at what to use.");
            menu.Toggle("Hints/Highlight", false, on => picked = on ? "highlight" : null, "Glows while the step waits.");
            Assert.That(menu.Empty, Is.False);
            Assert.That(new WindowMenu { }.Empty, Is.True);
            menu.Show(root, Vector2.zero);
            VisualElement overlay = root.Q(className: "window-menu__overlay");
            Assert.That(overlay.Q(className: "window-menu__search"), Is.Not.Null, "a search field leads it");
            Assert.That(menu.Showing(), Is.EqualTo(new[] { "Button", "Arrow", "Highlight" }), "nothing typed: every entry");

            menu.Find("points");
            Assert.That(menu.Showing(), Is.EqualTo(new[] { "Arrow" }), "what its tooltip says, its markup aside");
            var headings = overlay.Query<Label>(className: "window-menu__heading").ToList();
            Assert.That(headings.Where(h => h.style.display != DisplayStyle.None).Select(h => h.text), Is.EqualTo(new[] { "Add to 'LID'", "Hints" }),
                        "a heading over an entry shown; the title always");
            menu.Find("GLOWS step");
            Assert.That(menu.Showing(), Is.EqualTo(new[] { "Highlight" }), "every word typed, any case");
            menu.Find("");
            Assert.That(menu.Showing().Count, Is.EqualTo(3));
            menu.Close();
        }

        // The user (2026-11-30): "pressing the + button to add a behavior, automatically checks the 'test tick' checkbox on the
        // menu that pops up each time". It opens on a press; with no room below it stood over the +, and the release of that
        // same click ticked whatever entry it landed on.
        [Test]
        public void Only_a_release_that_follows_a_press_in_it_picks_an_entry()
        {
            var host = EditorWindow.GetWindow<Host>();
            try
            {
                VisualElement root = host.rootVisualElement;
                EditorLook.Apply(root);
                var menu = new WindowMenu();
                bool ticked = false, ran = false;
                menu.Toggle("Add/Tick", false, on => ticked = on);
                menu.Item("Build", () => ran = true);
                menu.Show(root, Vector2.zero);
                var items = root.Query(className: "window-menu__item").ToList();

                Send(items[0], EventType.MouseUp);
                Send(items[1], EventType.MouseUp);
                Assert.That(ticked || ran, Is.False, "the release of the click that opened it picks nothing");
                Send(items[0], EventType.MouseDown);
                Send(items[0], EventType.MouseUp);
                Assert.That(ticked, "a click on an entry ticks it");
                Send(items[1], EventType.MouseDown);
                Send(items[1], EventType.MouseUp);
                Assert.That(ran, "and runs one");

                menu.Show(root, new Rect(0f, 0f, 10f, 10f));
                Send(root.Q(className: "window-menu__item"), EventType.MouseUp);
                Assert.That(ticked, "opened again, it waits for a press of its own again");
                menu.Close();
            }
            finally
            {
                host.Close();
            }
        }

        // The user (2026-11-30): "the unity manifest's assess button stays in its visual pressed state making it appear that the
        // task is running, when it is not". A pressed button keeps the keyboard's focus, which Unity draws as a blue ring.
        [Test]
        public void A_button_let_go_of_keeps_no_focus()
        {
            var host = EditorWindow.GetWindow<Host>();
            try
            {
                VisualElement root = host.rootVisualElement;
                EditorLook.Apply(root);
                EditorLook.Apply(root);  // worn twice, one callback
                int clicks = 0;
                var button = new Button(() => clicks++) { text = "Assess" };
                var field = new TextField();
                root.Add(button);
                root.Add(field);
                button.Focus();
                Assert.That(root.focusController.focusedElement, Is.EqualTo(button), "premise: pressed, it has the focus");
                Send(button, EventType.MouseUp);
                Assert.That(root.focusController.focusedElement, Is.Not.EqualTo(button), "let go of, it lets the focus go");
                field.Focus();
                Focusable typing = root.focusController.focusedElement;
                Send(field, EventType.MouseUp);
                Assert.That(root.focusController.focusedElement, Is.EqualTo(typing), "a field clicked into keeps it");
            }
            finally
            {
                host.Close();
            }
        }

        // A pointer press or release on element, as the event system sends one.
        static void Send(VisualElement element, EventType type)
        {
            var source = new Event { type = type, button = 0, mousePosition = element.worldBound.center };
            using (EventBase sent = type == EventType.MouseDown ? (EventBase)PointerDownEvent.GetPooled(source) : PointerUpEvent.GetPooled(source))
            {
                sent.target = element;
                element.SendEvent(sent);
            }
        }

        // A window to show a menu in: a panel of its own, as the manifest windows have.
        sealed class Host : EditorWindow
        {
        }
    }
}
