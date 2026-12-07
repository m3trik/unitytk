using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using Payload = M3trik.Unitytk.Contracts.RenderingRecord.Shape.Payload;

[assembly: ReadsRecord(UnitytkRecords.Rendering, typeof(RenderingRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.Looks.Tests")]

namespace M3trik.Unitytk.Looks
{
    /// <summary>
    /// The importer of a delivery's look: its <c>rendering</c> record's <c>renderer</c> section
    /// (<see cref="UnitytkRecords.Rendering"/>, <see cref="RenderingPolicy.Renderer"/>: the tone mapping and
    /// exposure the file was approved under) as a <see cref="SceneLook"/> on the model's root, so the
    /// model shows as approved in any scene it is placed in. A setting the record leaves out takes the
    /// policy's value; a tone mapping unitytk does not show is said, and the project's own look stands.
    /// </summary>
    public class LooksImporter : AssetPostprocessor
    {
        const string Tag = "Looks";

        /// <summary>Bump to reimport every model when what the import makes changes.</summary>
        const uint VERSION = 1;

        /// <inheritdoc/>
        public override uint GetVersion() => VERSION;

        static IRecordSource Records => Provided.One<IRecordSource>();

        // This model's import, OnPreprocessModel to OnPostprocessModel: the record collected off its carrier.
        readonly Dictionary<string, string> _collected = new Dictionary<string, string>(StringComparer.Ordinal);

        void OnPreprocessModel() => _collected.Clear();

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] names, object[] values)
        {
            if (!Imports.IsDelivery(assetPath)) return;
            if (Records.TryGetRecord(names, values, UnitytkRecords.Rendering, out string json))
                Records.Collect(_collected, assetPath, go, json);
        }

        void OnPostprocessModel(GameObject root)
        {
            _collected.TryGetValue(assetPath, out string json);
            _collected.Clear();
            if (json == null || !Imports.IsDelivery(assetPath)) return;
            Assemble(root, json, assetPath, Records);
        }

        /// <summary>
        /// The look the rendering record <paramref name="json"/> states, on <paramref name="root"/>; null for a
        /// record refused, one stating no renderer, or one naming a tone mapping unitytk does not show.
        /// </summary>
        internal static SceneLook Assemble(GameObject root, string json, string assetPath, IRecordSource records)
        {
            if (!Stated(json, assetPath, records, out string toneMapping, out float exposure)) return null;
            SceneLook look = root.GetComponent<SceneLook>();
            if (look == null) look = root.AddComponent<SceneLook>();
            LooksActions.Fill(look, toneMapping, exposure);
            ImportLog.Info(assetPath, $"look: {toneMapping} at exposure {exposure}, the rendering record's, on '{root.name}' (a Scene Look).");
            if (Unshown() is string unshown) ImportLog.Warning(assetPath, unshown);
            return look;
        }

        /// <summary>
        /// Whether the rendering record <paramref name="json"/> of the model at <paramref name="assetPath"/> states a look
        /// unitytk shows: <paramref name="toneMapping"/> at <paramref name="exposure"/>. A tone mapping it does not show is said.
        /// </summary>
        internal static bool Stated(string json, string assetPath, IRecordSource records, out string toneMapping, out float exposure)
        {
            toneMapping = null;
            exposure = 1f;
            Payload record = records.Read(UnitytkRecords.Rendering, json, RenderingRecord.CurrentVersion, Payload.Read, Tag, assetPath);
            const string renderer = RenderingPolicy.Renderer.Section;
            if (!RenderingRecord.States(record, renderer)) return false;
            toneMapping = RenderingRecord.Text(record, renderer, RenderingPolicy.Renderer.ToneMapping,
                                               RenderingPolicy.Renderer.ToneMappingDefault);
            exposure = RenderingRecord.Number(record, renderer, RenderingPolicy.Renderer.ToneMappingExposure,
                                              RenderingPolicy.Renderer.ToneMappingExposureDefault);
            if (LookCurve.Knows(toneMapping)) return true;
            ImportLog.Warning(assetPath, $"look: the rendering record's tone mapping '{toneMapping}' is not one unitytk shows ({LookCurve.Names}); " +
                                         "the project's own look stands.");
            return false;
        }

        /// <summary>That the pipeline drawing now shows no look, in words; null where it shows one.</summary>
        internal static string Unshown()
        {
            IRenderPipelineHost host = RenderPipelineHosts.Current;
            return host == null || host.DisplaySize > 0 ? null
                : $"look: the {host.Name} pipeline shows no look (it reads no color lookup table), so the project's own stands; a URP project shows it.";
        }
    }
}
