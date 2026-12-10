using System;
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
        /// <summary>A record refused: written by a version this unitytk does not read, or not of its declared shape.</summary>
        public const string RefusedCode = "unity.records.refused";

        /// <summary>A file the delivery holds that no extraction writes: a map held as a picture Unity cannot make it of.</summary>
        public const string UnextractableCode = "unity.media.unextractable";

        /// <summary>
        /// Give the placed <paramref name="model"/> everything its delivery's records state that a feature of this project
        /// reads (<see cref="IPlacedRecord"/>): its shots, its sounds, its render effects, its lightmaps, its look, its shadow planes, its articulated rigs. A model Unity's own FBX import made has it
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
            // In each one's order: its shots first, the clips the others place what they give on.
            foreach (IPlacedRecord record in Provided.All<IPlacedRecord>().OrderBy(r => r.Order))
                changed |= record.Attach(root, ctx);
            return changed;
        }

        /// <summary>
        /// The record <paramref name="key"/> the delivery at <paramref name="assetPath"/> carries, for an action on its placed
        /// model: read through its shape at <paramref name="current"/> (<see cref="UnitytkRecords.Read{T}"/>). Null for none, and
        /// for one refused, whose refusal is an issue of the run (<see cref="RefusedCode"/>), raised once however many of its
        /// readers ask, so a dry run, the run and a repeat each say it once and the Console hears it only from a run with no
        /// context. An import says its refusals in its log instead (<see cref="IRecordSource.Read{T}"/>).
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="key">The record's key (<see cref="UnitytkRecords"/>).</param>
        /// <param name="current">The version its shape declares (its generated <c>CurrentVersion</c>).</param>
        /// <param name="read">Its generated <c>Shape.Payload.Read</c>.</param>
        /// <param name="ctx">The run's context; null writes a refusal to the Console.</param>
        /// <param name="records">Where its records come from; null: the project's provider.</param>
        public static T Read<T>(string assetPath, string key, int current, Func<object, T> read, OpContext ctx, IRecordSource records = null)
            where T : class
        {
            records = records ?? Provided.One<IRecordSource>();
            T record = UnitytkRecords.Read(key, records.Record(assetPath, key), current, read, assetPath, out string refusal);
            if (refusal != null) RaiseOnce(ctx, RefusedCode, refusal, "warning", assetPath);
            return record;
        }

        /// <summary>
        /// Raise an issue of a run once however many of its placements say it: one model placed twice, or a delivery read by
        /// several actions, says each thing once in the run's outcome. With no context it is written to the Console each time.
        /// </summary>
        /// <param name="ctx">The run's context; null writes to the Console.</param>
        /// <param name="code">The issue's code.</param>
        /// <param name="message">What happened and what to do.</param>
        /// <param name="severity">"warning" (default), "error" or "info".</param>
        /// <param name="location">The asset it is about.</param>
        public static void RaiseOnce(OpContext ctx, string code, string message, string severity = "warning", string location = null)
        {
            if (ctx != null && ctx.Issues.Exists(i => i.code == code && i.message == message)) return;
            ctx.Raise(code, message, severity, location);
        }

        /// <summary>
        /// Say once in the run's outcome which of the files <paramref name="names"/> an action needs the delivery at
        /// <paramref name="assetPath"/> holds as pictures no extraction writes (<see cref="IModelMedia.Unextractable"/>), and
        /// why (<see cref="UnextractableCode"/>); nothing where it holds none such.
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="names">The files the action needs and the model's media folder lacks.</param>
        /// <param name="ctx">The run's context; null writes to the Console.</param>
        /// <param name="media">Its media; null: the project's provider.</param>
        public static void Unextractable(string assetPath, IEnumerable<string> names, OpContext ctx, IModelMedia media = null)
        {
            if ((media ?? Provided.One<IModelMedia>()).Unextractable(assetPath, names) is string refused)
                RaiseOnce(ctx, UnextractableCode, $"'{assetPath}': {refused}", "warning", assetPath);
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
