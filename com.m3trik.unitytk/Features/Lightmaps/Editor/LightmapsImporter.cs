// ----------------------------------------------------------------------------
// The Lightmaps feature's editor part (M3trik.Unitytk.Lightmaps.Editor): the import
// of a delivery's lightmaps record into a LightmapSet on the model's root, built of
// references (the renderers, the map textures, the probe), so the runtime never
// reads the record. The record is collected off the carrier's user properties; the
// maps and the probe's panorama ride inside the FBX and are asked of the carrier's
// extraction (IModelMedia), each given its import settings on its first import
// (LightmapsTextureRoles); nothing here writes the model's import settings.
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Payload = LightmapRecord.Shape.Payload;

[assembly: ReadsRecord(UnitytkRecords.Lightmaps, typeof(LightmapRecord))]
[assembly: ReadsRecord(UnitytkRecords.Rendering, typeof(RenderingRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.Lightmaps.Tests")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.Lightmaps.URP.Tests")]

namespace M3trik.Unitytk.Lightmaps
{
    /// <summary>
    /// The importer of a delivery's <c>lightmaps</c> record (<see cref="UnitytkRecords.Lightmaps"/>,
    /// read through <see cref="LightmapRecord"/> at its one version): it gives the
    /// model's root a <see cref="LightmapSet"/> holding each object's renderer -- by the
    /// id it carries (<see cref="IRecordSource.Objects"/>), one no object carries left
    /// unbound and said -- with its map and rect, every map the record names (a texture
    /// imported as a lightmap, read through UV set 1, Unity's uv2, applied as stored:
    /// linear, any factor already folded in by the producer) and the bake's reflection
    /// probe: a native <see cref="ReflectionProbe"/>, custom, on a child of the root at
    /// the capture point, projected onto the record's box, in meters (glTF's frame),
    /// reading a cubemap the import makes of the record's panorama. The probe's panorama
    /// already holds the bake's highlights as the capture point sees them, so this reads
    /// neither the highlight copies nor the environment-only map (the record's Unity
    /// types leave them out): Unity picks a renderer's probe by volume, never per
    /// renderer, and has no light that adds its specular alone. A file with no record,
    /// or one the records provider refuses (a v3 record: re-export it), gets no set.
    /// <para>The file's <c>rendering</c> record, where it carries one, sets how the set holds the scene
    /// (<see cref="Hold"/>: its environment rule and level, its lights rule; a file with none leaves
    /// each at the set's own default), and, where it states its lightmapped materials, how each surface
    /// its maps light reflects (<see cref="Reflection"/>, <see cref="Reflect"/>): the reflection's scale is
    /// the delivery's own probe's intensity, which Unity hands each renderer it reaches per draw, and each
    /// material its maps light is put on the pipeline's shader for a baked surface (its door's: URP's Baked
    /// Lit, made on import from its Lit), reflecting by its bake where the rule says (a material keyword,
    /// <see cref="ReflectByBakeKeyword"/>). So two deliveries in one scene each draw their own. A file that
    /// states none keeps its materials on the pipeline's Lit, as does a pipeline with no such shader (Built-in).</para>
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's own lightmapper bakes and binds its own lightmaps only, and
    /// keeps none it did not bake across a scene load (the set binds them again whenever
    /// it is enabled). Unity's FBX import extracts embedded media only on request, and
    /// imports a lightmap it did not bake as a color texture; the carrier's extraction
    /// and the texture roles answer both. The cube is made by Unity's own texture pipeline
    /// (<c>TextureGenerator</c>), which convolves it as a cube texture's import does.
    /// </remarks>
    public class LightmapsImporter : AssetPostprocessor
    {
        const string Tag = "Lightmaps";

        /// <summary>Bump to reimport every model when what the import makes changes.</summary>
        const uint VERSION = 12;

        /// <inheritdoc/>
        public override uint GetVersion() => VERSION;

        /// <summary>The name of the child of the model's root holding the bake's reflection probe.</summary>
        public const string ProbeName = "Reflection Probe";

        /// <summary>
        /// The material keyword of a surface that reflects by its bake (the record's <c>reflectionNormalization</c>
        /// lightmapLuma), on the shader a pipeline's door draws a set's surfaces with (URP's Baked Lit): its
        /// reflection scaled per texel by the bake over the light its probe gives it about its normal.
        /// </summary>
        internal const string ReflectByBakeKeyword = "_UNITYTK_REFLECT_BY_BAKE";

        static IRecordSource Records => Provided.One<IRecordSource>();
        static IModelMedia Media => Provided.One<IModelMedia>();

        // This model's import, OnPreprocessModel to OnPostprocessModel (one postprocessor
        // per import): the records collected off its carrier.
        readonly Dictionary<string, string> _collected = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _rendering = new Dictionary<string, string>(StringComparer.Ordinal);

        void OnPreprocessModel()
        {
            _collected.Clear();
            _rendering.Clear();
        }

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] names, object[] values)
        {
            if (!Imports.IsDelivery(assetPath)) return;
            if (Records.TryGetRecord(names, values, UnitytkRecords.Lightmaps, out string json))
                Records.Collect(_collected, assetPath, go, json);
            if (Records.TryGetRecord(names, values, UnitytkRecords.Rendering, out string rendering))
                Records.Collect(_rendering, assetPath, go, rendering);
        }

        void OnPostprocessModel(GameObject root)
        {
            _collected.TryGetValue(assetPath, out string json);
            _rendering.TryGetValue(assetPath, out string rendering);
            _collected.Clear();
            _rendering.Clear();
            if (json == null || !Imports.IsDelivery(assetPath)) return;
            LightmapSet set = Assemble(root, json, assetPath, Records, Media,
                                       (id, made) => context.AddObjectToAsset(id, made),
                                       path => context.DependsOnSourceAsset(path), PlayerSettings.colorSpace,
                                       Imports.Frame(assetImporter as ModelImporter));
            RenderingRecord.Shape.Payload record = set != null && rendering != null
                ? Records.Read(UnitytkRecords.Rendering, rendering, RenderingRecord.CurrentVersion, RenderingRecord.Shape.Payload.Read, Tag, assetPath)
                : null;
            Hold(set, record);
            // Said once a version: the extraction's reimport reads the same lights again.
            if (Unlayered(set, RenderPipelineHosts.Current) is string limit && ImportLog.FirstSaid(assetPath, limit))
                ImportLog.Warning(assetPath, limit);
            if (set != null && Reflection(record, assetPath, out bool byBake, out float scale))
            {
                RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;  // one pipeline: its host and its door's shader
                Reflect(set, byBake, scale, assetPath, RenderPipelineHosts.For(pipeline), BakedLit(pipeline),
                        path => context.DependsOnArtifact(path));
            }
            // The DCC supplies the lightmap UVs on the mesh's second set; Unity's own
            // generation would overwrite them: said (once a version), never overridden.
            const string generated = "'Generate Lightmap UVs' is enabled: Unity overwrites the DCC's lightmap UVs " +
                                     "(the second UV set) with its own. Turn it off on this model.";
            if (set != null && assetImporter is ModelImporter mi && mi.generateSecondaryUV && ImportLog.FirstSaid(assetPath, generated))
                ImportLog.Warning(assetPath, generated);
        }

        /// <summary>
        /// The shader the render pipeline <paramref name="pipeline"/> (null: none) draws a set's lightmapped surfaces
        /// with, by the asset path its door names (<see cref="ILightmapRenderers.BakedLit"/>: URP's Baked Lit); null where
        /// no door names one (Built-in): their materials stay on its Lit.
        /// </summary>
        internal static string BakedLit(RenderPipelineAsset pipeline)
        {
            foreach (ILightmapRenderers door in Provided.All<ILightmapRenderers>())
                if (door.BakedLit(pipeline) is string path) return path;
            return null;
        }

        /// <summary>
        /// Give <paramref name="set"/>'s surfaces the reflection rule its record states (<see cref="Reflection"/>): its
        /// scale <paramref name="scale"/> the set's probe's intensity, and, where the pipeline has a shader for a baked
        /// surface (at <paramref name="bakedLit"/>, its door's), each material its maps light on it, reflecting by its
        /// bake as <paramref name="byBake"/> says (<see cref="Baked"/>). The import depends on that shader
        /// (<paramref name="dependsOn"/>), so it runs again once the shader is made or remade. What it leaves undrawn is
        /// said: a scale with no probe to carry it, a shader not made, a project material, no material on the
        /// pipeline's Lit.
        /// </summary>
        /// <param name="set">The model's set.</param>
        /// <param name="byBake">Reflect by the bake (the record's <c>reflectionNormalization</c> lightmapLuma).</param>
        /// <param name="scale">The reflection's scale (its <c>envMapIntensity</c>).</param>
        /// <param name="assetPath">The model, as the import log names it.</param>
        /// <param name="host">The render pipeline's host.</param>
        /// <param name="bakedLit">The asset path of the pipeline's shader for a baked surface (<see cref="BakedLit(RenderPipelineAsset)"/>); null: none.</param>
        /// <param name="dependsOn">The import's dependency on an asset's import result, given that shader's path.</param>
        /// <returns>How many materials draw on that shader now.</returns>
        internal static int Reflect(LightmapSet set, bool byBake, float scale, string assetPath, IRenderPipelineHost host,
                                    string bakedLit, Action<string> dependsOn)
        {
            if (set.probe != null) set.probe.intensity = scale;
            else if (!Mathf.Approximately(scale, 1f))
                ImportLog.Warning(assetPath, $"lightmaps: the rendering record scales its lightmapped materials' reflection by {scale}, and the " +
                                             "file has no reflection probe to carry it: they reflect the scene's environment at its own " +
                                             "level. Re-export it with its probe.");
            if (bakedLit == null || host == null) return 0;
            dependsOn(bakedLit);
            var baked = AssetDatabase.LoadAssetAtPath<Shader>(bakedLit);
            if (baked == null)
            {
                ImportLog.Warning(assetPath, $"lightmaps: the {host.Name} pipeline's shader for a baked surface ({bakedLit}) is not made, " +
                                             $"so the materials its maps light stay on {host.LitShader} and draw none of the rendering record's " +
                                             "reflection rule: that shader's import says why. This model imports again once it is made.");
                return 0;
            }
            var projects = new List<string>();
            int count = Baked(set, host, baked, byBake, projects);
            if (projects.Count > 0)
                ImportLog.Warning(assetPath, $"lightmaps: {projects.Count} material(s) its maps light are project materials " +
                                             $"({string.Join(", ", projects)}), which a model's import does not write: put each on " +
                                             $"{baked.name}" + (byBake ? $" with its keyword {ReflectByBakeKeyword}" : "") +
                                             ", or remove the remap.");
            if (count > 0)
                ImportLog.Info(assetPath, $"lightmaps: {count} material(s) its maps light draw on {baked.name}, reflecting their " +
                                          $"probe at {scale}" + (byBake ? ", scaled by the bake" : ""));
            else if (projects.Count == 0 && Lit(set))
                ImportLog.Warning(assetPath, $"lightmaps: no material its maps light is on {host.LitShader}, so none draws the " +
                                             $"rendering record's reflection rule ({baked.name}): put them on {host.LitShader} and reimport.");
            return count;
        }

        // Whether a receiver of set draws with any material.
        static bool Lit(LightmapSet set)
        {
            foreach (LightmapSet.Receiver receiver in set.receivers)
                if (receiver != null && receiver.renderer != null)
                    foreach (Material material in receiver.renderer.sharedMaterials)
                        if (material != null) return true;
            return false;
        }

        /// <summary>
        /// Put each material a receiver of <paramref name="set"/> draws with on <paramref name="baked"/>, the pipeline's
        /// shader for a baked surface, where it is on <paramref name="host"/>'s Lit and the host draws
        /// <paramref name="baked"/> (<see cref="RenderPipelineHosts.SwapLit"/>: its values and queue kept), reflecting by
        /// its bake as <paramref name="byBake"/> says (<see cref="ReflectByBakeKeyword"/>), each once. A material a renderer
        /// no map lights shares draws as before on that renderer (the shader changes only a lightmapped draw). A project
        /// material (one the model's import is remapped to, with an asset path of its own) is not the import's to write:
        /// it is left, its path added to <paramref name="projects"/>.
        /// </summary>
        /// <param name="set">The model's set; null: none.</param>
        /// <param name="host">The render pipeline's host.</param>
        /// <param name="baked">The shader for a baked surface; null: none.</param>
        /// <param name="byBake">Reflect by the bake (the keyword on), or not (off).</param>
        /// <param name="projects">Where each project material left is named; null: nowhere.</param>
        /// <returns>How many materials draw with it now.</returns>
        internal static int Baked(LightmapSet set, IRenderPipelineHost host, Shader baked, bool byBake, ICollection<string> projects = null)
        {
            if (set == null || host == null || baked == null) return 0;
            var done = new HashSet<Material>();
            foreach (LightmapSet.Receiver receiver in set.receivers)
            {
                if (receiver == null || receiver.renderer == null) continue;
                foreach (Material material in receiver.renderer.sharedMaterials)
                {
                    if (material == null || done.Contains(material)) continue;
                    string path = AssetDatabase.GetAssetPath(material);
                    if (!string.IsNullOrEmpty(path))
                    {
                        if (projects != null && !projects.Contains(path)) projects.Add(path);
                        continue;
                    }
                    if (!RenderPipelineHosts.SwapLit(host, material, baked)) continue;
                    done.Add(material);
                    if (byBake) material.EnableKeyword(ReflectByBakeKeyword);
                    else material.DisableKeyword(ReflectByBakeKeyword);
                }
            }
            return done.Count;
        }

        /// <summary>
        /// Set <paramref name="set"/> as the file's <c>rendering</c> record <paramref name="record"/> states how it holds
        /// the scene (<see cref="RenderingPolicy"/>; a setting it leaves out takes the policy's value): its environment
        /// rule (<c>environment.source</c> the probe) and level (<c>probeIntensity</c>), and its lights rule
        /// (<c>keyLight.disabledWhen</c> lightmapped). Null (no set, no record, or one refused): the set keeps its own
        /// defaults.
        /// </summary>
        internal static void Hold(LightmapSet set, RenderingRecord.Shape.Payload record)
        {
            if (set == null || record == null) return;
            const string env = RenderingPolicy.Environment.Section;
            set.environment = RenderingRecord.States(record, env)
                              && RenderingRecord.Text(record, env, RenderingPolicy.Environment.Source, RenderingPolicy.Environment.SourceDefault) == "probe";
            set.environmentIntensity = Mathf.Max(0f, RenderingRecord.Number(record, env, RenderingPolicy.Environment.ProbeIntensity,
                                                                            RenderingPolicy.Environment.ProbeIntensityDefault));
            set.lightsOff = LightsOff(record);
        }

        /// <summary>
        /// Whether the file's <c>rendering</c> record <paramref name="record"/> switches its lights off where its maps light
        /// (<c>keyLight.disabledWhen</c> lightmapped): what <see cref="Hold"/> makes a set's <see cref="LightmapSet.lightsOff"/>.
        /// False for no record, as a set keeps it then.
        /// </summary>
        internal static bool LightsOff(RenderingRecord.Shape.Payload record)
        {
            const string key = RenderingPolicy.KeyLight.Section;
            return RenderingRecord.States(record, key)
                   && RenderingRecord.Text(record, key, RenderingPolicy.KeyLight.DisabledWhen, RenderingPolicy.KeyLight.DisabledWhenDefault) == "lightmapped";
        }

        /// <summary>
        /// The limit said where <paramref name="set"/> keeps its delivery's lights off its maps
        /// (<see cref="LightmapSet.lightsSkipMaps"/>) and <paramref name="host"/>'s pipeline lights by no rendering layer (the
        /// Built-in pipeline; URP with its Rendering Layers off; null: none serves it): the lights under the set's root
        /// that light at run time (<see cref="LightmapSet.LightsAtRunTime"/>) light its mapped renderers too, save one that
        /// lights them alone where the set switches such a light off (<see cref="LightmapSet.lightsOff"/>). Null where it
        /// lights by layer, the switch is off or no light of the file lights at run time.
        /// </summary>
        /// <param name="set">The model's set; null: none.</param>
        /// <param name="host">The render pipeline's host.</param>
        internal static string Unlayered(LightmapSet set, IRenderPipelineHost host)
            => set == null ? null : Unlayered(set.transform, set.lightsSkipMaps, set.lightsOff, host);

        /// <summary>
        /// The same limit for a set at <paramref name="root"/> with these switches, made or still to be made (what a dry
        /// run's set would hold).
        /// </summary>
        /// <param name="root">The set's root; null: none.</param>
        /// <param name="lightsSkipMaps">The set's <see cref="LightmapSet.lightsSkipMaps"/>.</param>
        /// <param name="lightsOff">The set's <see cref="LightmapSet.lightsOff"/>.</param>
        /// <param name="host">The render pipeline's host.</param>
        internal static string Unlayered(Transform root, bool lightsSkipMaps, bool lightsOff, IRenderPipelineHost host)
        {
            if (root == null || !lightsSkipMaps || host != null && host.LightsByLayer) return null;
            var names = new List<string>();
            foreach (Light light in root.GetComponentsInChildren<Light>(true))
                if (LightmapSet.LightsAtRunTime(light, root)) names.Add(light.name);
            if (names.Count == 0) return null;
            string alone = lightsOff ?" (save by one that lights them alone: the set switches it off as it binds)" : "";
            return $"lightmaps: the {RenderPipelineHosts.NameOf(host)} pipeline lights by no rendering layer, so the renderers the " +
                   $"file's maps light are lit by its {Counted.Of(names.Count, "light")} ({string.Join(", ", names)}) too, over " +
                   $"the light the maps hold{alone}: draw it with URP, its Rendering Layers on, or switch those lights off.";
        }

        /// <summary>
        /// The reflection rule the file's <c>rendering</c> record <paramref name="record"/> states for the surfaces its
        /// maps light (its <c>lightmappedMaterials</c>; a setting it leaves out takes the policy's value): whether they
        /// reflect by their bake (<paramref name="byBake"/>: <c>reflectionNormalization</c> lightmapLuma) and its scale
        /// (<paramref name="scale"/>: <c>envMapIntensity</c>). False where the record states no lightmapped materials (or
        /// there is none): their materials stay as they are. What the package does not draw is said (a warning for a
        /// value other than the ones it draws).
        /// </summary>
        internal static bool Reflection(RenderingRecord.Shape.Payload record, string assetPath, out bool byBake, out float scale)
        {
            byBake = false;
            scale = 1f;
            const string mats = RenderingPolicy.LightmappedMaterials.Section;
            if (!RenderingRecord.States(record, mats)) return false;
            scale = Mathf.Max(0f, RenderingRecord.Number(record, mats, RenderingPolicy.LightmappedMaterials.EnvMapIntensity,
                                                         RenderingPolicy.LightmappedMaterials.EnvMapIntensityDefault));
            string normalization = RenderingRecord.Text(record, mats, RenderingPolicy.LightmappedMaterials.ReflectionNormalization,
                                                        RenderingPolicy.LightmappedMaterials.ReflectionNormalizationDefault);
            byBake = normalization == "lightmapLuma";
            var undrawn = new List<string>();
            if (normalization != "lightmapLuma" && normalization != "none") undrawn.Add($"reflectionNormalization '{normalization}'");
            string terms = RenderingRecord.Text(record, mats, RenderingPolicy.LightmappedMaterials.EnvMapTerms,
                                                RenderingPolicy.LightmappedMaterials.EnvMapTermsDefault);
            if (terms != "specular") undrawn.Add($"envMapTerms '{terms}' (a lightmapped surface reflects its environment's specular alone)");
            if (undrawn.Count > 0)
                ImportLog.Warning(assetPath, $"lightmaps: the rendering record's lightmapped materials state what unitytk does not draw: " +
                                             $"{string.Join("; ", undrawn)}. They draw as its policy says.");
            return true;
        }

        /// <summary>
        /// The model under <paramref name="root"/> given the set the lightmaps record
        /// <paramref name="json"/> states (read through <paramref name="records"/>), its
        /// files found in <paramref name="media"/>'s folders and asked of its extraction,
        /// the probe's cubemap handed to <paramref name="add"/> (the import's sub-asset)
        /// and each file it reads to <paramref name="dependsOn"/>, in a project of the
        /// color space <paramref name="space"/>, its lengths landed in <paramref name="frame"/>
        /// (<see cref="Imports.Frame"/>: the model importer's scale; the default frame when null).
        /// Returns the set, or null for no record, an empty one or one refused.
        /// </summary>
        internal static LightmapSet Assemble(GameObject root, string json, string assetPath, IRecordSource records,
                                             IModelMedia media, Action<string, UnityEngine.Object> add, Action<string> dependsOn,
                                             ColorSpace space, GltfFrame? frame = null)
        {
            Payload record = records.Read(UnitytkRecords.Lightmaps, json, LightmapRecord.CurrentVersion, Payload.Read, Tag, assetPath);
            if (record == null || record.objects == null || record.objects.Count == 0) return null;

            // The files ride inside the FBX: each noted for its first import, and asked of
            // the extraction in the one request a model version gets.
            bool asked = media.RequestEmbeddedFiles(assetPath, DeliveredLightmaps.Wanted(record, assetPath));
            string[] folders = media.MediaFolders(assetPath);

            var delivered = new DeliveredLightmaps(records.Objects(root.transform, assetPath), record, folders, dependsOn);
            var set = root.AddComponent<LightmapSet>();
            set.mode = LightmapsMode.NonDirectional;  // the maps are direction-free irradiance
            set.lightsSkipMaps = true;  // the delivery's own lights light what no map lights, never a mapped surface twice
            set.maps = delivered.maps;
            set.receivers = delivered.receivers;
            if (record.probe != null) Probe(root.transform, set, record, folders, assetPath, asked, add, dependsOn, space, frame ?? GltfFrame.Default);
            // Said once, on the import that binds (not the one that asks for the maps).
            if (asked)
            {
                ImportLog.Info(assetPath, "lightmaps: its embedded maps are asked of the extraction; the reimport that " +
                                          "follows binds them.");
                return set;
            }
            foreach (var (_, message) in delivered.Problems(space)) ImportLog.Warning(assetPath, message);
            ImportLog.Info(assetPath, delivered.Bound(root.name, set.probe != null ? record.probe.map : null));
            return set;
        }

        /// <summary>
        /// Give <paramref name="set"/> the probe the record states, on a child of <paramref name="root"/>
        /// (<see cref="DeliveredLightmaps.Place"/>, <see cref="DeliveredLightmaps.Put"/>), its cubemap made of the record's
        /// panorama and handed to <paramref name="add"/>; its panorama kept on the set (Apply repairs its import). None,
        /// said, where the record cannot place it or the panorama cannot be read.
        /// </summary>
        static void Probe(Transform root, LightmapSet set, Payload record, string[] folders, string assetPath,
                          bool asked, Action<string, UnityEngine.Object> add, Action<string> dependsOn, ColorSpace space,
                          GltfFrame frame)
        {
            var probe = record.probe;
            if (!DeliveredLightmaps.Place(root, record, frame, out DeliveredLightmaps.ProbePlace place, out string why))
            {
                ImportLog.Warning(assetPath, $"lightmaps: {why}, so no reflection probe is made. Re-export the file.");
                return;
            }
            // The set names the file whether or not it loads now: an import its own settings'
            // change brings can run before the file's (measured), and Apply repairs those.
            string source = MediaFiles.OnDisk(folders, probe.map);
            if (source != null) set.probeSource = AssetDatabase.AssetPathToGUID(source);
            string path = MediaFiles.Nearest(folders, probe.map);
            Texture2D panorama = path != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
            if (panorama == null)
            {
                if (!asked)
                    ImportLog.Warning(assetPath, $"lightmaps: the probe's panorama '{probe.map}' is not among the model's extracted media, " +
                                                 "so no reflection probe is made. Export the file again with it embedded as an EXR.");
                return;
            }
            dependsOn(path);
            set.probeSource = AssetDatabase.AssetPathToGUID(path);
            Cubemap cube = ProbeCube.Make(panorama, Path.GetFileNameWithoutExtension(probe.map), space, frame.Turned, out float[] ambient, out why);
            if (cube == null)
            {
                ImportLog.Warning(assetPath, $"lightmaps: the probe's panorama '{path}' makes no cubemap: {why}. No reflection " +
                                             "probe is made: turn its Read/Write on and its sRGB off (its import settings).");
                return;
            }
            add("unitytk/" + cube.name, cube);
            set.ambient = ambient;  // the room's light on what no map lights (the set's environment)
            DeliveredLightmaps.Put(root, set, place, cube);
        }
    }
}
