using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Lightmaps;
using M3trik.Unitytk.Tools.Menus;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.Lightmaps.Tests")]

namespace M3trik.Unitytk.Tools.Lightmaps
{
    /// <summary>
    /// Tools ▸ unitytk ▸ Lightmaps: a line per menu item over the feature's actions
    /// (<see cref="LightmapsActions"/>), run as a person's menu runs one: one undo step,
    /// progress with Cancel, and its issues in the Console. Apply, whose clear of
    /// Unity's bake no undo brings back, is planned first and asks before it deletes.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>MenuItem</c>, the convention every Unity tool follows;
    /// Unity Search already finds each item, so there is no palette to build. The ask is
    /// Unity's own <c>EditorUtility.DisplayDialog</c>.
    /// </remarks>
    static class LightmapsMenu
    {
        const string ApplyPath = "Tools/unitytk/Lightmaps/Apply Scene Lightmaps";
        const string CapturePath = "Tools/unitytk/Lightmaps/Capture Scene Lightmaps";
        const string ValidatePath = "Tools/unitytk/Lightmaps/Validate Scene Lightmaps";

        [MenuItem(ApplyPath)]
        static void Apply() => Apply((title, message) => EditorUtility.DisplayDialog(title, message, "Clear and Apply", "Cancel"));

        /// <summary>
        /// The menu's Apply: planned first (a dry run of <see cref="LightmapsActions.Apply"/>);
        /// where the plan deletes anything -- Unity's bake, which no undo brings back --
        /// those deletes are put to <paramref name="confirm"/> (a title and a message;
        /// true: go on), and declined, nothing changes. Then run as a menu runs an action.
        /// </summary>
        /// <returns>How many renderers the sets bind; 0 when declined.</returns>
        internal static int Apply(Func<string, string, bool> confirm)
            => MenuRun.Asking("Apply Scene Lightmaps", ctx => LightmapsActions.Apply(ctx), Question, "Unity's bake is left as it is", confirm);

        // What the clear of Unity's bake deletes; null: it holds none.
        static string Question(IReadOnlyList<Change> changes)
        {
            string[] deletes = changes.Where(c => c.kind == "delete").Select(c => $"{c.target} ({c.action})").ToArray();
            if (deletes.Length == 0) return null;
            Change probes = changes.FirstOrDefault(c => c.kind == "change" && c.target == "light probes");
            return $"Applying the scene lightmaps clears Unity's bake first, which deletes {deletes.Length} file(s):\n\n" +
                   MenuRun.Listed(deletes) + (probes != null ? $"\n\nIt also clears {probes.action.Replace("clear ", "")}." : "") +
                   "\n\nNo undo brings them back: re-bake (Generate Lighting) to return to Unity's bake.";
        }

        [MenuItem(CapturePath)]
        static void Capture()
            => OpContext.RunMenu("Capture Scene Lightmaps", ctx =>
            {
                GameObject[] roots = MenuRun.Selected();
                int count = 0;
                foreach (GameObject root in roots) count += LightmapsActions.Capture(root, ctx);
                ctx.Log($"Capture Scene Lightmaps: {Counted.Of(count, "renderer")} captured under the {Counted.Of(roots.Length, "selected object")}.");
            });

        [MenuItem(CapturePath, true)]
        static bool CanCapture() => MenuRun.Selected().Length > 0;

        [MenuItem(ValidatePath)]
        static void Validate()
            => OpContext.RunMenu("Validate Scene Lightmaps", ctx => ctx.Log(
                $"Validate Scene Lightmaps: {LightmapsActions.Validate(ctx)} problem(s) in the open scene(s)."));
    }
}
