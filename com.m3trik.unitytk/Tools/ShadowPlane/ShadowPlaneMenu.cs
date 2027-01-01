using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.ShadowPlane;
using M3trik.Unitytk.Tools.Menus;
using UnityEditor;
using UnityEngine;
using ShadowPlaneComponent = M3trik.Unitytk.ShadowPlane.ShadowPlane;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.ShadowPlane.Tests")]

namespace M3trik.Unitytk.Tools.ShadowPlane
{
    /// <summary>
    /// Tools ▸ unitytk ▸ Shadow Plane: a line per menu item over the feature's actions
    /// (<see cref="ShadowPlaneActions"/>), run as a person's menu runs one: one undo step,
    /// progress with Cancel, and its issues in the Console. A bake that writes over a map
    /// already on disk, which no undo brings back, is planned first and asks before it
    /// overwrites.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>MenuItem</c>, the convention every Unity tool follows;
    /// Unity Search already finds each item, so there is no palette to build. The ask is
    /// Unity's own <c>EditorUtility.DisplayDialog</c>.
    /// </remarks>
    static class ShadowPlaneMenu
    {
        const string CreatePath = "Tools/unitytk/Shadow Plane/Create Shadow Plane";
        const string BakePath = "Tools/unitytk/Shadow Plane/Bake Horizon";
        const string RebakePath = "Tools/unitytk/Shadow Plane/Rebake Stale Planes";

        static bool Ask(string title, string message) => EditorUtility.DisplayDialog(title, message, "Overwrite", "Cancel");

        [MenuItem(CreatePath)]
        static void Create()
            => OpContext.RunMenu("Create Shadow Plane", ctx =>
            {
                GameObject[] targets = MenuRun.Selected();
                for (int i = 0; i < targets.Length; i++)
                {
                    ctx.Progress((double)i / targets.Length, $"'{targets[i].name}' ({i + 1} of {targets.Length})");
                    ShadowPlaneActions.Create(targets[i], null, ctx);
                }
            });

        [MenuItem(CreatePath, true)]
        static bool CanCreate() => MenuRun.Selected().Length > 0;

        [MenuItem(BakePath)]
        static void Bake() => Bake(SelectedPlanes(), Ask);

        [MenuItem(BakePath, true)]
        static bool CanBake() => SelectedPlanes().Length > 0;

        [MenuItem(RebakePath)]
        static void RebakeStale() => RebakeStale(Ask);

        /// <summary>
        /// The menu's Bake Horizon over <paramref name="planes"/>: planned first (a dry run
        /// of <see cref="ShadowPlaneActions.BakeHorizon"/>, forced); where the plan writes over
        /// a file already there, those files are put to <paramref name="confirm"/> (a title
        /// and a message; true: go on), and declined, nothing changes. Then run as a menu runs
        /// an action.
        /// </summary>
        /// <returns>How many planes it baked; 0 when declined.</returns>
        internal static int Bake(ShadowPlaneComponent[] planes, Func<string, string, bool> confirm)
            => Run("Bake Horizon", ctx =>
            {
                int baked = 0;
                for (int i = 0; i < planes.Length; i++)
                {
                    ctx.Progress((double)i / planes.Length, $"'{planes[i].name}' ({i + 1} of {planes.Length})");
                    if (ShadowPlaneActions.BakeHorizon(planes[i], force: true, ctx: ctx)) baked++;
                }
                return baked;
            }, confirm);

        /// <summary>
        /// The menu's Rebake Stale Planes: planned first (a dry run of
        /// <see cref="ShadowPlaneActions.RebakeStale"/>), its overwrites put to
        /// <paramref name="confirm"/> as <see cref="Bake"/>'s are, then run.
        /// </summary>
        /// <returns>How many planes it rebaked; 0 when declined.</returns>
        internal static int RebakeStale(Func<string, string, bool> confirm)
            => Run("Rebake Stale Planes", ctx => ShadowPlaneActions.RebakeStale(ctx), confirm);

        static int Run(string title, Func<OpContext, int> bake, Func<string, string, bool> confirm)
            => MenuRun.Asking(title, bake, changes => Question(title, changes), "the maps are left as they are", confirm);

        // The maps the plan writes over; null: none. A plane whose map another plane holds too
        // (a duplicate's) is never written over: it gets a new file, which the question names
        // beside the overwrites (and asks nothing of alone).
        static string Question(string title, IReadOnlyList<Change> changes)
        {
            string[] Writes(Func<Change, bool> which)
                => changes.Where(c => c.kind == "write" && which(c)).Select(c => $"{c.target} ({c.action})").ToArray();
            string[] overwrites = Writes(c => File.Exists(c.target));
            string[] forks = Writes(c => !File.Exists(c.target) && c.action.Contains(ShadowPlaneActions.NewFileNote));
            if (overwrites.Length == 0) return null;
            return $"{title} writes over {Counted.Of(overwrites.Length, "horizon map")} already on disk:\n\n{MenuRun.Listed(overwrites)}\n\n" +
                   "No undo brings the old maps back." +
                   (forks.Length == 0 ? "" : $"\n\n{forks.Length} plane(s) get a new map, since another plane holds theirs too (that map is " +
                                             $"left as it is):\n\n{MenuRun.Listed(forks)}");
        }

        static ShadowPlaneComponent[] SelectedPlanes()
            => MenuRun.Selected().Select(go => go.GetComponent<ShadowPlaneComponent>()).Where(p => p != null).ToArray();
    }
}
