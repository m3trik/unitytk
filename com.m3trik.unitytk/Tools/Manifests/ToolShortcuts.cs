using System;
using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// A tool's keys as its window says them: each is a shortcut Unity's Shortcut Manager keeps (declared with
    /// <c>[Shortcut]</c>, under <c>unitytk/&lt;Tool&gt;/</c>), so a person changes one where every editor key is changed
    /// (Edit ▸ Shortcuts), a clash is Unity's to say, and a profile carries it between projects. This reads the key a
    /// shortcut is bound to now, for a control's tooltip and a menu entry's hint, and opens that manager.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>UnityEditor.ShortcutManagement</c> is the editor's own key store (bindings, profiles, the
    /// clash dialog, a window's keys over the global ones while it has focus): adopted whole, with no key table of our
    /// own. What it lacks is saying a key where its control is: a tooltip is a fixed text, so each is built here from
    /// the live binding.
    /// </remarks>
    static class ToolShortcuts
    {
        /// <summary>The key <paramref name="id"/> is bound to now, as Unity writes it (<c>Ctrl+Enter</c>); empty where it has none, or no such shortcut is declared.</summary>
        /// <param name="id">A shortcut's ID (<c>unitytk/Manifest/Build</c>).</param>
        internal static string Key(string id)
        {
            if (string.IsNullOrEmpty(id) || !ShortcutManager.instance.GetAvailableShortcutIds().Contains(id)) return "";
            ShortcutBinding bound = ShortcutManager.instance.GetShortcutBinding(id);
            return bound.keyCombinationSequence.Any() ? bound.ToString() : "";
        }

        /// <summary>
        /// <paramref name="text"/> with the key of <paramref name="id"/> after it (<c>Check every row. (F5)</c>), at the end of
        /// its first line where it runs over several (a control's summary, then its details); the text alone where it has none,
        /// and nothing for no text.
        /// </summary>
        /// <param name="text">What a tooltip says.</param>
        /// <param name="id">The shortcut that does what the tooltip's control does.</param>
        internal static string Tip(string text, string id)
        {
            if (string.IsNullOrEmpty(text)) return "";  // words not said yet (Build before an assessment): no key alone
            string key = Key(id);
            if (key.Length == 0) return text;
            int line = (text ?? "").IndexOf('\n');
            return line < 0 ? $"{text} ({key})" : text.Insert(line, $" ({key})");
        }

        /// <summary>
        /// Keep <paramref name="control"/>'s tooltip naming the key <paramref name="id"/> is bound to as it is hovered (a person
        /// may rebind it while the window is open): <paramref name="text"/> says the control's words now, which may follow its state.
        /// </summary>
        /// <param name="control">A button the shortcut does the work of.</param>
        /// <param name="id">The shortcut's ID.</param>
        /// <param name="text">What its tooltip says, read at each hover.</param>
        internal static void Name(VisualElement control, string id, Func<string> text)
        {
            control.tooltip = Tip(text(), id);
            control.RegisterCallback<MouseEnterEvent>(_ => control.tooltip = Tip(text(), id));
        }

        /// <summary>What a window says where <see cref="OpenManager"/> found no menu to open the manager by.</summary>
        internal const string ManagerUnopened = "Unity's Shortcut Manager did not open: open it from Edit > Shortcuts (Unity > Shortcuts on macOS).";

        /// <summary>Open Unity's Shortcut Manager, where a key is changed.</summary>
        /// <returns>Whether it opened: false where this editor has no such menu (the caller says <see cref="ManagerUnopened"/>).</returns>
        internal static bool OpenManager()
            => EditorApplication.ExecuteMenuItem("Edit/Shortcuts...") || EditorApplication.ExecuteMenuItem("Unity/Shortcuts...");
    }
}
