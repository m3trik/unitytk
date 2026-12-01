using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine.UIElements;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.Manifests.Tests")]

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// The manifest windows' look: one style sheet they wear, a dark, muted panel style: its colours as
    /// variables a window's own sheet reads (<c>--unitytk-error</c> and the rest of the status palette,
    /// the menu's), and the menus <see cref="WindowMenu"/> draws. A window adds its own sheet after it for
    /// what is its alone. Internal to this tool, its only user: it moves down once a second part wears it.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's own editor sheets give a window the editor's skin, and a <c>ThemeStyleSheet</c>
    /// replaces a whole panel's theme (a runtime panel's). A window keeps Unity's controls as they are
    /// and adds this sheet for what the package draws itself: one file, read by path.
    /// </remarks>
    internal static class EditorLook
    {
        /// <summary>Where the look's style sheet is, as the asset database reads it.</summary>
        internal const string StylePath = "Packages/com.m3trik.unitytk/Tools/Manifests/EditorLook.uss";

        /// <summary>The class a window's root takes to wear the look.</summary>
        internal const string RootClass = "unitytk";

        /// <summary>The look's style sheet; null where the package is not installed by its name.</summary>
        internal static StyleSheet Sheet => AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);

        /// <summary>
        /// Each status level's colour as the sheet declares it (<c>--unitytk-error</c> and the rest; locked and off are its
        /// quiet grey): what a tooltip's rich text colours a glyph or a state with, where no style sheet reaches. A test holds
        /// it to the sheet.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> LevelColors = new Dictionary<string, string>
        {
            ["error"] = "#D4908F",
            ["warn"] = "#D4B878",
            ["info"] = "#88B8D0",
            ["valid"] = "#9CC69B",
            ["edit"] = "#B0A0D4",  // an edit's, beside a status (pythontk's StepStatus.EDIT_COLOR): no level of its own
            ["upstream"] = "#7EC4B6",
            ["locked"] = "#888888",
            ["off"] = "#888888",
        };

        /// <summary>A status level's colour (<see cref="LevelColors"/>); empty for none.</summary>
        /// <param name="level">A level (<see cref="M3trik.Unitytk.Manifests.ManifestStatus.Levels"/>, or <c>upstream</c>).</param>
        internal static string LevelColor(string level) => level != null && LevelColors.TryGetValue(level, out string color) ? color : "";

        /// <summary>
        /// Have <paramref name="root"/> (a window's root) wear the look, once: its sheet, and a button let go of under the pointer
        /// keeps no focus (<see cref="LetGo"/>).
        /// </summary>
        /// <param name="root">The window's root element.</param>
        /// <returns>Whether the look was found (it is added once however often this is called).</returns>
        internal static bool Apply(VisualElement root)
        {
            if (root == null) return false;
            if (!root.ClassListContains(RootClass)) root.RegisterCallback<PointerUpEvent>(_ => LetGo(root), TrickleDown.TrickleDown);
            root.AddToClassList(RootClass);
            StyleSheet sheet = Sheet;
            if (sheet == null) return false;
            if (!root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            return true;
        }

        /// <summary>
        /// A click's release: the button it pressed lets its focus go. A button takes the keyboard's focus as it is pressed, and
        /// Unity draws a focused one with a blue ring, which read as Assess still pressed, still running, once its run was done
        /// (Build lost it to its progress bar). Tab still reaches every button, and its key presses it.
        /// </summary>
        /// <param name="root">The window's root element.</param>
        internal static void LetGo(VisualElement root)
        {
            if (root?.focusController?.focusedElement is Button button) button.Blur();
        }
    }
}
