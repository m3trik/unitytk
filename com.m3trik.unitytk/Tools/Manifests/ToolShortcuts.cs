using System;
using System.Linq;
using UnityEditor;
using UnityEditor.ShortcutManagement;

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
        /// its first line where it runs over several (a control's summary, then its details); the text alone where it has none.
        /// </summary>
        /// <param name="text">What a tooltip says.</param>
        /// <param name="id">The shortcut that does what the tooltip's control does.</param>
        internal static string Tip(string text, string id)
        {
            string key = Key(id);
            if (key.Length == 0) return text;
            int line = (text ?? "").IndexOf('\n');
            return line < 0 ? $"{text} ({key})" : text.Insert(line, $" ({key})");
        }

        /// <summary>Open Unity's Shortcut Manager, where a key is changed.</summary>
        /// <returns>Whether it opened.</returns>
        internal static bool OpenManager()
            => EditorApplication.ExecuteMenuItem("Edit/Shortcuts...") || EditorApplication.ExecuteMenuItem("Unity/Shortcuts...");
    }
}
