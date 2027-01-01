using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Menus
{
    /// <summary>
    /// What the features' menus share: a run that first asks the person about what its plan
    /// takes away, and the selected objects a scene holds.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's own menus, which ask through <c>EditorUtility.DisplayDialog</c> before
    /// an edit no undo brings back; <see cref="OpContext.RunMenu{T}"/> runs what was confirmed.
    /// </remarks>
    public static class MenuRun
    {
        /// <summary>How many lines a question lists.</summary>
        const int Most = 12;

        /// <summary>
        /// Run <paramref name="run"/> as a menu runs an action, planned first: the same call in a
        /// dry run. Where <paramref name="question"/> finds in that plan what a person is asked
        /// about, it is put to <paramref name="confirm"/>, and declined, nothing changes. Confirmed, it is planned again:
        /// a plan that changed while the question was open is asked about anew, so what runs is what was confirmed.
        /// </summary>
        /// <param name="title">What the person chose, as the question and the undo step name it.</param>
        /// <param name="run">The action's call, given the context to pass it.</param>
        /// <param name="question">The message over the plan's changes; null: nothing to ask.</param>
        /// <param name="kept">What the Console says of a run declined ("the maps are left as they are").</param>
        /// <param name="confirm">Asks the person (a title and a message; true: go on).</param>
        /// <returns>What the action returned; 0 when declined.</returns>
        public static int Asking(string title, Func<OpContext, int> run, Func<IReadOnlyList<Change>, string> question,
                                 string kept, Func<string, string, bool> confirm)
        {
            OpContext plan = Planned(run);
            for (string message = question(plan.Changes); message != null; message = question(plan.Changes))
            {
                if (!confirm(title, message))
                {
                    plan.Log($"{title}: canceled; {kept}.");
                    return 0;
                }
                IEnumerable<string> confirmed = Said(plan);
                plan = Planned(run);
                if (Said(plan).SequenceEqual(confirmed)) break;
            }
            return OpContext.RunMenu(title, run);
        }

        static OpContext Planned(Func<OpContext, int> run)
        {
            var plan = new OpContext(dryRun: true);
            run(plan);
            return plan;
        }

        static IEnumerable<string> Said(OpContext plan) => plan.Changes.Select(c => $"{c.kind} {c.target}: {c.action}");

        /// <summary><paramref name="lines"/> as a question lists them: the first twelve, and how many more.</summary>
        public static string Listed(IReadOnlyCollection<string> lines)
            => string.Join("\n", lines.Take(Most).Select(line => "- " + line)) +
               (lines.Count > Most ? $"\n- and {lines.Count - Most} more" : "");

        /// <summary>The selected objects a scene holds: a prefab asset is in none.</summary>
        public static GameObject[] Selected() => Array.FindAll(Selection.gameObjects, go => go.scene.IsValid());
    }
}
