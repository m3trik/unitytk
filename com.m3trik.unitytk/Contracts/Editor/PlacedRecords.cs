using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>The records a placed model is given by an action, where the importer that made it gives it none.</summary>
    /// <remarks>
    /// Prior art: an <c>AssetPostprocessor</c>, which gives an FBX's model its parts as it is imported; Unity calls none for
    /// the model a <c>ScriptedImporter</c> makes (measured, 6000.3), and what one makes takes no component from outside it.
    /// </remarks>
    public static class PlacedRecords
    {
        /// <summary>
        /// Give the placed <paramref name="model"/> everything its delivery's records state that a feature of this project
        /// reads (<see cref="IPlacedRecord"/>): its shots, its sounds, its render effects, its lightmaps, its look. A model Unity's own FBX import made has it
        /// all already. Run it again after the file is exported again; a second run plans nothing.
        /// </summary>
        /// <param name="model">A model placed in a scene or a prefab, or an object under it.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>Whether it changed anything (in a dry run, would change).</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="model"/> is null.</exception>
        /// <exception cref="System.ArgumentException"><paramref name="model"/> is no placed delivery's: place the FBX, GLB or USDZ first.</exception>
        public static bool Attach(GameObject model, OpContext ctx = null)
        {
            GameObject root = Imports.PlacedModel(model, out _);
            bool changed = false;
            // Its shots first: they are the clips the others place what they give on.
            foreach (IPlacedRecord record in Provided.All<IPlacedRecord>().OrderBy(r => r.Key == UnitytkRecords.Animation ? 0 : 1))
                changed |= record.Attach(root, ctx);
            return changed;
        }

        /// <summary>The records the delivery at <paramref name="assetPath"/> carries that only <see cref="Attach"/> gives its model, by key.</summary>
        /// <param name="assetPath">An imported asset.</param>
        /// <returns>Their keys; none for a model Unity's own import made, for a file no importer makes a model of, and for one
        /// that is no delivery.</returns>
        public static List<string> Of(string assetPath)
        {
            if (!Imports.IsDelivery(assetPath) || AssetDatabase.GetMainAssetTypeAtPath(assetPath) != typeof(GameObject)
                || AssetImporter.GetAtPath(assetPath) is ModelImporter) return new List<string>();
            var records = Provided.One<IRecordSource>();
            return Provided.All<IPlacedRecord>().Select(r => r.Key).Where(key => !string.IsNullOrEmpty(records.Record(assetPath, key))).ToList();
        }
    }
}
