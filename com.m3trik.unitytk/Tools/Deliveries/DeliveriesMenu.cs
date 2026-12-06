using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.Deliveries.Tests")]

namespace M3trik.Unitytk.Tools.Deliveries
{
    /// <summary>
    /// Tools ▸ unitytk ▸ Deliveries: a line per menu item over the actions on a placed delivery
    /// (<see cref="PlacedRecords"/>), run as a person's menu runs one: one undo step, progress with Cancel, and its
    /// issues in the Console.
    /// </summary>
    /// <remarks>Prior art: Unity's <c>MenuItem</c>, the convention every Unity tool follows.</remarks>
    static class DeliveriesMenu
    {
        const string Item = "Tools/unitytk/Deliveries/Attach Records";

        [MenuItem(Item)]
        static void AttachRecords() => Attach(Selection.gameObjects);

        /// <summary>Attach Records over <paramref name="selected"/>: each placed model among it, or that one of it is in, once.</summary>
        /// <returns>How many of them it changed.</returns>
        internal static int Attach(GameObject[] selected)
            => OpContext.RunMenu("Attach Records", ctx =>
            {
                GameObject[] models = Models(selected);
                int changed = models.Count(model => PlacedRecords.Attach(model, ctx));
                ctx.Log($"Attach Records: {Counted.Of(changed, "model")} of {models.Length} changed.");
                return changed;
            });

        [MenuItem(Item, true)]
        static bool CanAttachRecords() => Models(Selection.gameObjects).Length > 0;

        static GameObject[] Models(GameObject[] selected)
            => selected.Select(go => Imports.ModelOf(go, out _)).Where(model => model != null).Distinct().ToArray();
    }
}
