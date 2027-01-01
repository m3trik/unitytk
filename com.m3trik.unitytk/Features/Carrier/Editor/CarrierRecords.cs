using System;
using System.Collections.Generic;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.Carrier
{
    /// <summary>
    /// The record carrier: the <c>data_export</c> node every DCC export writes,
    /// read during an import off its user properties and otherwise off the delivery's
    /// file itself (an FBX, a GLB or a USDZ), and the media the file embeds. Provides
    /// the records and media contracts every feature's importer and actions read through.
    /// </summary>
    /// <remarks>
    /// Over <see cref="CarrierImport"/> (a node's channels, the media) and
    /// <see cref="CarrierFile"/> (a record read off the file), beside it
    /// in this part, whose global names verifiers and project scripts call. Prior art:
    /// Unity's FBX importer hands user properties to
    /// <c>OnPostprocessGameObjectWithUserProperties</c> only during an import, so a
    /// reader outside one reads the file (<c>CarrierFile</c>);
    /// no Unity API reads an imported model's user properties back.
    /// </remarks>
    [Provides(typeof(IRecordSource))]
    [Provides(typeof(IModelMedia))]
    public sealed class CarrierRecords : IRecordSource, IModelMedia
    {
        /// <inheritdoc/>
        public bool TryGetRecord(string[] propertyNames, object[] values, string key, out string json)
            => CarrierImport.TryGetProp(propertyNames, values, key, out json);

        /// <inheritdoc/>
        public void Collect(Dictionary<string, string> pending, string assetPath, GameObject node, string json)
            => CarrierImport.Collect(pending, assetPath, node, json);

        /// <inheritdoc/>
        public T Read<T>(string key, string json, int current, Func<object, T> read, string tag, string assetPath) where T : class
            => CarrierImport.Read(key, json, current, read, tag, assetPath);

        /// <inheritdoc/>
        public string Record(string assetPath, string key) => CarrierFile.Record(assetPath, key);

        /// <inheritdoc/>
        public RecordIds<Transform> Objects(Transform root, string assetPath) => CarrierImport.Objects(root, assetPath);

        /// <inheritdoc/>
        public bool RequestEmbeddedFiles(string assetPath, IEnumerable<string> names, Func<string, bool> holds = null)
            => CarrierImport.RequestEmbeddedFiles(assetPath, names, holds);

        /// <inheritdoc/>
        public bool ExtractEmbeddedFiles(string assetPath, IEnumerable<string> names, Func<string, bool> holds = null, bool asked = false)
            => CarrierImport.ExtractEmbeddedFiles(assetPath, names, holds, asked);

        /// <inheritdoc/>
        public bool Embeds(string assetPath, string name) => CarrierImport.Embeds(assetPath, name);

        /// <inheritdoc/>
        public string Unextractable(string assetPath, IEnumerable<string> names) => CarrierImport.Unextractable(assetPath, names);

        /// <inheritdoc/>
        public bool HoldsCurrent(string assetPath, string name) => CarrierImport.HoldsCurrent(assetPath, name);

        /// <inheritdoc/>
        public string MediaFolder(string assetPath) => CarrierImport.MediaFolder(assetPath);

        /// <inheritdoc/>
        public string[] MediaFolders(string assetPath) => CarrierImport.MediaFolders(assetPath);

        /// <inheritdoc/>
        public bool IsOwnMedia(string modelAssetPath, string fileAssetPath) => CarrierImport.IsOwnMedia(modelAssetPath, fileAssetPath);

        /// <inheritdoc/>
        public bool InOwnMediaFolder(string modelAssetPath, string fileAssetPath)
            => CarrierImport.InOwnMediaFolder(modelAssetPath, fileAssetPath);

        /// <inheritdoc/>
        public bool IsReusableBy(string modelAssetPath, string fileAssetPath) => CarrierImport.IsReusableBy(modelAssetPath, fileAssetPath);

        /// <inheritdoc/>
        public IEnumerable<string> OwnMediaCopies(string assetPath, string name) => CarrierImport.OwnMediaCopies(assetPath, name);
    }
}
