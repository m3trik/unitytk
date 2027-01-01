using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

[assembly: ReadsRecord(UnitytkRecords.RenderEffects, typeof(RenderEffectsRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.RenderEffects.Tests")]

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// Puts a delivery's render effects on its model as Unity imports it: reads the <c>render_effects</c> record
    /// (<see cref="UnitytkRecords.RenderEffects"/>, on the <c>data_export</c> carrier) through its generated shape
    /// (<see cref="RenderEffectsRecord"/>) at the one version it declares, and gives the nodes and materials it animates
    /// their components and the model's root a <see cref="RenderEffectsPlayer"/> of its curves, each in every clip that
    /// plays its take (<see cref="DeliveredEffects"/>). The twins every effect can ask for are made once per material and
    /// state, added to the model with the table its effects reference (<see cref="MaterialTwins"/>). A file with no
    /// record, or one the records provider refuses, keeps Unity's import. The model another importer made (a GLB's, a
    /// USDZ's) is given the same by <see cref="RenderEffectsActions.Attach"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>No clip is changed</b>, so the clips stay as Unity made them: its own curves of an FBX node's Visibility
    /// (a <c>Renderer.m_Enabled</c> per renderer under it, measured) switch the renderers at the times the record switches
    /// their node, and a take's other curves play under any controller, Timeline or graph.</para>
    /// <para><b>The join</b> is the clip's take (<see cref="ModelTakes"/>), never its name: a clip renamed in the Animation
    /// tab still plays its take's effects, and a take split there into several clips gives each its part.</para>
    /// <para>Prior art: each curve rebound in the imported clips from a helper node the file carried it on, what this
    /// import did before, retired: only Unity's own FBX importer lets its clips be changed, and every other reader of the
    /// file met the helper nodes.</para>
    /// </remarks>
    public class RenderEffectsImporter : AssetPostprocessor
    {
        const string Tag = "RenderEffects";

        static IRecordSource Records => Provided.One<IRecordSource>();

        // This model's import (one postprocessor per import): the record collected off its carrier, before the hierarchy is
        // parented, and the clips built of it; both read in OnPostprocessModel, where the root is final.
        readonly Dictionary<string, string> _collected = new Dictionary<string, string>();
        readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();

        /// <summary>
        /// What this import writes, versioned: Unity reimports every model it processed when the number changes. Raise it
        /// when what the import writes changes.
        /// </summary>
        public override uint GetVersion() => 6;

        /// <summary>
        /// After every importer that writes or swaps a model's materials (the material
        /// description rewriters, and any importer at the default order that swaps a
        /// renderer's material in its own <c>OnPostprocessModel</c>): a twin's template is a
        /// copy of the material the import keeps.
        /// </summary>
        public override int GetPostprocessOrder() => ImportOrder.AfterMaterialDescriptions;

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] propNames, object[] values)
        {
            if (Imports.IsDelivery(assetPath) && Records.TryGetRecord(propNames, values, UnitytkRecords.RenderEffects, out string json))
                Records.Collect(_collected, assetPath, go, json);
        }

        void OnPostprocessAnimation(GameObject root, AnimationClip clip) => _clips[clip.name] = clip;

        void OnPostprocessModel(GameObject root)
        {
            if (!_collected.TryGetValue(assetPath, out string json)) return;
            var record = Records.Read(UnitytkRecords.RenderEffects, json, RenderEffectsRecord.CurrentVersion, DeliveredEffects.Parse, Tag, assetPath);
            if (record == null) return;
            var importer = assetImporter as ModelImporter;
            IRenderPipelineHost host = RenderPipelineHosts.Current;
            var parts = new EffectParts();
            var problems = new List<string>();
            List<EffectCurve> curves = DeliveredEffects.Place(
                root.transform, record, Records.Objects(root.transform, assetPath), ModelTakes.Of(importer, name => _clips.TryGetValue(name, out AnimationClip clip) ? clip : null),
                host, parts, problems);
            foreach (string problem in problems) ImportLog.Warning(assetPath, problem);
            if (record.curves.Count > 0 && importer != null && !importer.importAnimation)
                ImportLog.Warning(assetPath, $"carries {record.curves.Count} render effect curve(s) but imports no animation, so no clip " +
                                             "plays them -- turn Import Animation on in the model's Animation tab.");
            DeliveredEffects.Attach(root, curves);
            int twins = Twins(root.transform, parts.effects, assetPath, host, (name, made) => context.AddObjectToAsset(name, made));
            if (parts.effects.Count > 0 || curves.Count > 0)
                ImportLog.Info(assetPath, $"render effects: {parts.effects.Count} component(s), {twins} twin(s) and {curves.Count} curve(s) " +
                                          $"over {curves.Select(c => c.clip).Distinct().Count()} clip(s)");
        }

        /// <summary>
        /// Make the twins <paramref name="effects"/> under <paramref name="root"/> can ask
        /// for (<see cref="TwinPlan"/>), each handed to <paramref name="add"/> with a table
        /// listing them, and give every effect the table. Returns how many it made.
        /// </summary>
        internal static int Twins(Transform root, List<RenderEffect> effects, string assetPath, IRenderPipelineHost host,
                                  Action<string, UnityEngine.Object> add)
        {
            if (effects.Count == 0) return 0;
            if (host == null)
            {
                ImportLog.Warning(assetPath, $"the {RenderPipelineHosts.NameOf(null)} render pipeline has no unitytk host (no " +
                                             "door serves it), so no twins are made: its fades, highlights and emission tracks " +
                                             "show only as hidden at 0.");
                return 0;
            }
            var table = ScriptableObject.CreateInstance<MaterialTwins>();
            table.name = "Render Effects Twins";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var losses = new List<string>();
            foreach (var (material, state) in TwinPlan.Needed(root))
            {
                Material twin = MaterialWriter.Twin(material, state, host, losses);
                if (twin == null) continue;
                string id = "RenderEffects/" + twin.name;
                for (int n = 2; !ids.Add(id); n++) id = "RenderEffects/" + twin.name + " " + n;
                add(id, twin);
                table.twins.Add(new MaterialTwins.Twin { original = material, state = state, template = twin });
            }
            add("RenderEffects/twins", table);
            foreach (RenderEffect effect in effects) effect.twins = table;
            foreach (string loss in new HashSet<string>(losses)) ImportLog.Warning(assetPath, loss + ".");
            return table.twins.Count;
        }
    }
}
