// ----------------------------------------------------------------------------
// The ShadowPlane feature's editor part (M3trik.Unitytk.ShadowPlane.Editor): the
// import half of a delivery's ``shadows`` record (shadows v5), published by
// the producers' ShadowRig onto the shared ``data_export`` carrier. The record
// is read through its generated shape (ShadowRecord.g.cs, beside this file) at
// the version pythontk declares alone: another version, or a record that fails
// that shape, is refused and the file re-exported. Its optional ``silhouette``
// extension is the GLB's alone (the generated shape omits it): Unity plays the
// horizon map.
//
// On import:
//   * OnPostprocessGameObjectWithUserProperties collects the channel off the
//     ``data_export`` node (IRecordSource); OnPostprocessModel resolves each
//     plane record into a ShadowPlane component BY REFERENCE: its plane, its
//     source and its contact by the ids they carry (IRecordSource.Objects; one
//     no object carries is reported), a source
//     node holding a Light taken as that Light and a bare one given a switched-
//     off stand-in Light, the record's lengths (meters) as the import's locals, its
//     angles in degrees and its frame vectors in Unity's axes. The delivered
//     horizon map -- a file the FBX embeds, which the carrier (IModelMedia)
//     extracts beside the model and reimports once -- is bound from the model's
//     media folders, and each one bound is a source dependency, so the model
//     reimports when it changes. Where the render pipeline's host draws the
//     package shader (Built-in, and URP through its SRPDefaultUnlit pass), every
//     plane of the model shares ONE instanced material on ``m3trik/ShadowPlane``
//     (the first plane's imported material, mutated in place); else each falls
//     back to the host's unlit-transparent shader, and a pipeline no host serves
//     (HDRP) keeps Unity's material, said once. The plane stops casting and
//     receiving shadows and sampling probes (it IS a shadow).
//     NOTE: the material rewire lives in OnPostprocessModel -- not the
//     material hooks -- because Unity's ImportViaMaterialDescription pipeline
//     never calls the legacy OnAssignMaterialModel, and it applies its
//     description mapping AFTER OnPostprocessMaterial, overwriting anything set
//     there. At OnPostprocessModel the embedded materials are final sub-assets,
//     so in-place mutation sticks.
//   * OnPreprocessTexture pins `*_horizon` maps, numbered ones too, as DATA (sRGB off, alpha kept,
//     no mips, clamp, point, NPOT kept, RGBA32 on Standalone and Android) --
//     first import only, the lightmap carrier's precedent.
//
// The runtime never reads the record: the component holds what it resolved.
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using System.Runtime.CompilerServices;
using Shape = ShadowRecord.Shape;

[assembly: ReadsRecord(UnitytkRecords.Shadows, typeof(ShadowRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.ShadowPlane.Tests")]

namespace M3trik.Unitytk.ShadowPlane
{
    /// <summary>
    /// AssetPostprocessor that turns a delivery's shadow planes into
    /// <see cref="ShadowPlane"/> components on import, from the <c>shadows</c> record
    /// on <c>data_export</c>: each plane's nodes bound by reference, its delivered
    /// horizon map bound, one shared instanced material on the package shader (the
    /// pipeline's own unlit-transparent as the fallback), shadow casting and receiving
    /// and probes off.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's FBX import hands the record's string to every postprocessor
    /// as a user property and knows nothing of it; this reads it through the carrier
    /// (<see cref="IRecordSource"/>) as every unitytk importer does, asks the carrier
    /// (<see cref="IModelMedia"/>) to extract the maps the FBX embeds, since Unity holds
    /// embedded media only once extracted, and asks the render pipeline's host
    /// (<see cref="RenderPipelineHosts.Current"/>) whether it draws the package shader.
    /// Unity's material remapping (<c>ModelImporter.SearchAndRemapMaterials</c>) binds a
    /// project material by name, not a record's maps and per-plane values. A model another importer made (a GLB's, a USDZ's)
    /// is given the same once it is placed (<see cref="ShadowPlaneActions.Attach"/>).
    /// </remarks>
    public class ShadowPlaneImporter : AssetPostprocessor
    {
        /// <summary>The package shader every plane of a model shares (<c>ShadowPlane.shader</c>, the runtime part's).</summary>
        public const string ShaderName = "m3trik/ShadowPlane";

        /// <summary>The name of the switched-off Light the importer hangs under a bare source node.</summary>
        public const string StandInName = "ShadowSource";

        /// <summary>
        /// The way a light's node shines, in its own axes, where a file holds it as an FBX does and its Light did not come with
        /// it: an FBX imported with Import Lights off, and a GLB, which states no light (measured: the sample's sun).
        /// </summary>
        internal static readonly Vector3 LightAxis = Vector3.down;

        /// <summary>
        /// What a horizon map's file-name stem ends with, a number after it or none (<c>Box_horizon</c>,
        /// <c>Box_horizon_1</c>): its first import is pinned as data.
        /// </summary>
        public const string HorizonStemMarker = "_horizon";

        // By the name, not the record that names the map: one lying beside its model is imported before the record is read,
        // and pinning it then would take a second import, over whatever the person set since.
        static readonly Regex HorizonStem = new Regex(HorizonStemMarker + "(_[0-9]+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        const string Tag = "ShadowPlane";

        /// <summary>Bump to reimport every model when what the import makes changes.</summary>
        const uint VERSION = 5;

        /// <inheritdoc/>
        public override uint GetVersion() => VERSION;

        // Per-assetPath raw JSON, collected during
        // OnPostprocessGameObjectWithUserProperties (hierarchy not yet parented)
        // and consumed in OnPostprocessModel (root is final).
        static readonly Dictionary<string, string> _pending = new Dictionary<string, string>();

        static IRecordSource Records => Provided.One<IRecordSource>();

        bool ShouldProcess() => Imports.IsDelivery(assetPath);

        void OnPreprocessModel()
        {
            // Fresh-import reset: JSON stranded by an import that aborted between
            // the callbacks must not resurrect on a re-export without the carrier.
            _pending.Remove(assetPath);
        }

        void OnPreprocessTexture()
        {
            // First import only (no .meta yet): sensible DEFAULTS for a new map, not
            // an enforced policy -- re-pinning on every reimport would revert what the
            // user later set in the Inspector.
            if (!assetImporter.importSettingsMissing) return;
            if (HorizonStem.IsMatch(Path.GetFileNameWithoutExtension(assetPath)))
                PinHorizon((TextureImporter)assetImporter, true);
        }

        /// <summary>
        /// The horizon map is DATA (elevation intervals in R/G, a 16-bit sub-bin
        /// occupancy mask in B/A): linear, alpha kept as a channel, no mips (a tile
        /// must never blend into its neighbor), clamped, point (the shader loads
        /// texels itself and bit-tests them), its exact size (never downsized),
        /// uncompressed, and RGBA32 per platform. Returns whether <paramref name="ti"/>
        /// differs from that; <paramref name="apply"/> sets it so.
        /// </summary>
        internal static bool PinHorizon(TextureImporter ti, bool apply)
        {
            bool differs = ti.textureType != TextureImporterType.Default || ti.sRGBTexture
                || ti.alphaSource != TextureImporterAlphaSource.FromInput || ti.alphaIsTransparency
                || ti.mipmapEnabled || ti.wrapMode != TextureWrapMode.Clamp || ti.filterMode != FilterMode.Point
                || ti.npotScale != TextureImporterNPOTScale.None
                || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.maxTextureSize != 8192
                || PinPlatformFormat(ti, "Standalone", false) || PinPlatformFormat(ti, "Android", false);
            if (!apply || !differs) return differs;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Point;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 8192;
            PinPlatformFormat(ti, "Standalone", true);
            PinPlatformFormat(ti, "Android", true);
            return true;
        }

        static bool PinPlatformFormat(TextureImporter ti, string platform, bool apply)
        {
            var ps = ti.GetPlatformTextureSettings(platform);
            if (ps.overridden && ps.format == TextureImporterFormat.RGBA32 && ps.maxTextureSize == 8192) return false;
            if (!apply) return true;
            ps.overridden = true;
            ps.format = TextureImporterFormat.RGBA32;
            ps.maxTextureSize = 8192;
            ti.SetPlatformTextureSettings(ps);
            return true;
        }

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] propNames, object[] values)
        {
            if (!ShouldProcess()) return;
            IRecordSource records = Records;
            if (records.TryGetRecord(propNames, values, UnitytkRecords.Shadows, out string json))
                records.Collect(_pending, assetPath, go, json);
        }

        void OnPostprocessModel(GameObject root)
        {
            _pending.TryGetValue(assetPath, out string json);
            _pending.Remove(assetPath);
            Import(root, json, assetPath, dependsOn: path => context.DependsOnSourceAsset(path),
                   frame: Imports.Frame(assetImporter as ModelImporter));
        }

        /// <summary>
        /// The import's work on the model <paramref name="root"/> at
        /// <paramref name="assetPath"/>, where it is a delivery
        /// (<see cref="Imports.IsDelivery"/>): <see cref="Wire"/> through the providers
        /// (or the stand-ins given) and the render pipeline drawing now. Nothing for any
        /// other asset. Returns the planes wired.
        /// </summary>
        internal static int Import(GameObject root, string json, string assetPath,
                                   IRecordSource records = null, IModelMedia media = null, Action<string> dependsOn = null,
                                   GltfFrame? frame = null)
        {
            if (!Imports.IsDelivery(assetPath)) return 0;
            if (records == null) records = Records;
            if (media == null) media = Provided.One<IModelMedia>();
            return Wire(root, json, assetPath, records, media, RenderPipelineHosts.Current, Shader.Find(ShaderName), dependsOn,
                        frame);
        }

        /// <summary>
        /// Fill the planes of the model <paramref name="root"/> from the shadows record
        /// <paramref name="json"/> read through <paramref name="records"/>, the maps it
        /// names asked of <paramref name="media"/>, on <paramref name="shader"/> where
        /// <paramref name="host"/> draws it (else the host's unlit shader; with no host,
        /// Unity's material stays). With no current record, every stale plane goes.
        /// Returns the planes wired.
        /// </summary>
        /// <param name="assetPath">The model's file, for the import log and a refusal.</param>
        /// <param name="host">The render pipeline's host, or null for one no door serves (HDRP).</param>
        /// <param name="shader">The package shader, or null when it did not import.</param>
        /// <param name="dependsOn">Handed each map file the planes bind (the import's source
        /// dependency, so the model reimports when one changes or goes); null for none.</param>
        /// <param name="frame">The frame the import lands the record in (<see cref="Imports.Frame"/>: the
        /// model importer's scale and its axes); the default frame when null.</param>
        internal static int Wire(GameObject root, string json, string assetPath, IRecordSource records, IModelMedia media,
                                 IRenderPipelineHost host, Shader shader, Action<string> dependsOn = null,
                                 GltfFrame? frame = null)
        {
            Shape.Payload payload = Read(json, records, assetPath);
            if (payload == null || payload.planes.Count == 0)
            {
                // Channel absent, emptied or refused -- drop stale planes so the prefab
                // matches the re-exported source.
                foreach (var stale in root.GetComponentsInChildren<ShadowPlane>(true))
                    UnityEngine.Object.DestroyImmediate(stale, true);
                return 0;
            }

            bool useShared = shader != null && host != null && host.Draws(shader);
            if (host == null)
                ImportLog.Warning(assetPath, $"the {RenderPipelineHosts.NameOf(null)} render pipeline has no unitytk host (no door " +
                                             "serves it), so its shadow planes keep the material Unity imported, which may draw " +
                                             "opaque: the horizon march does not apply.");
            else if (shader == null)
                ImportLog.Warning(assetPath, $"shader '{ShaderName}' not found -- did ShadowPlane.shader import with the unitytk " +
                                             $"package? Each shadow plane falls back to the {host.Name} pipeline's unlit-transparent " +
                                             "shader (no horizon march).");
            else if (!useShared)
                ImportLog.Warning(assetPath, $"the {host.Name} render pipeline does not draw '{ShaderName}': each shadow plane " +
                                             "falls back to the pipeline's unlit-transparent shader (no horizon march).");

            // Every map rides inside the FBX, and Unity holds embedded media only once
            // extracted into the model's media folder, where the lookups below look, on
            // the one reimport the extraction brings.
            bool asked = media.RequestEmbeddedFiles(assetPath, Wanted(payload));
            string[] folders = media.MediaFolders(assetPath);
            var problems = new List<string>();
            var missing = new List<string>();
            Material shared = null;

            // One shared material on the package shader, else each plane's own on the pipeline's unlit one.
            Material Wear(Renderer renderer, Shape.Plane rec, Texture2D map)
            {
                Material mat = renderer.sharedMaterial;
                if (mat == null)
                {
                    problems.Add($"shadow plane '{rec.name}' has no imported material to rewire -- enable Material Creation " +
                                 "Mode on the model importer.");
                    return null;
                }
                if (useShared)
                {
                    if (shared == null) ConfigureShadowPlane(shared = mat, shader, map);
                    // The cache marches the plane's own UV square: the full unit square,
                    // whatever tile a producer's silhouette atlas remapped it into.
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null) NormalizeUv(filter.sharedMesh);
                    return shared;
                }
                if (host != null) ConfigureUnlitTransparent(mat, host, assetPath, Mathf.Clamp01((float)rec.intensity.Value));
                return mat;
            }

            List<ShadowPlane> planes = Place(root.transform, payload, records.Objects(root.transform, assetPath), frame ?? GltfFrame.Default, root.transform.localToWorldMatrix, LightAxis, name =>
            {
                string path = MediaFiles.Nearest<Texture2D>(folders, name);
                Texture2D map = path != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
                if (map == null) missing.Add(name);
                else if (dependsOn != null && !path.Contains(".fbm/")) dependsOn(path);
                return map;
            }, Wear, null, problems, out _);
            if (asked)
            {
                ImportLog.Info(assetPath, "shadows: its embedded horizon maps are asked of the extraction; the reimport that " +
                                          "follows binds them.");
                return planes.Count;
            }
            if (missing.Count > 0) problems.Add(Missing(missing));
            foreach (string problem in problems) ImportLog.Warning(assetPath, problem);
            ImportLog.Info(assetPath, $"shadows: {planes.Count} of {payload.planes.Count} shadow plane(s) bound.");
            return planes.Count;
        }

        /// <summary>The record <paramref name="json"/>, read through <paramref name="records"/>; null for none, and one refused (which it says).</summary>
        internal static Shape.Payload Read(string json, IRecordSource records, string assetPath)
            => records.Read(UnitytkRecords.Shadows, json, ShadowRecord.CurrentVersion, Shape.Payload.Read, Tag, assetPath);

        /// <summary>The horizon maps <paramref name="record"/> names, each once.</summary>
        internal static List<string> Wanted(Shape.Payload record)
        {
            var wanted = new List<string>();
            foreach (Shape.Plane plane in record.planes)
                if (!wanted.Contains(plane.horizon.texture)) wanted.Add(plane.horizon.texture);
            return wanted;
        }

        /// <summary>What is said of the maps <paramref name="names"/>, which the record names and the model's media lacks.</summary>
        internal static string Missing(ICollection<string> names)
            => $"shadows: {Core.Counted.Of(names.Count, "horizon map")} the record names {(names.Count == 1 ? "is" : "are")} not in the model's " +
               $"media: {string.Join(", ", names)}; their planes draw nothing. Re-export the file with its maps embedded.";

        const string Action = "the ground shadow its delivery states";
        const string StandInAction = "the light its shadow is cast by, switched off";

        /// <summary>
        /// Give the model <paramref name="root"/> the shadow planes of <paramref name="record"/>: each by reference, wearing what
        /// <paramref name="wear"/> gives it, its shadow casting and receiving and its probes off. A plane no renderer of the
        /// model is is left out and said.
        /// </summary>
        /// <param name="objects">The model's objects by their ids (<see cref="IRecordSource.Objects"/>).</param>
        /// <param name="frame">The frame the model's importer landed the record in.</param>
        /// <param name="rest">The root's matrix as its importer left it, which the record's ground and lengths are stated in.</param>
        /// <param name="shines">The way a directional light's bare node shines, in its own axes as they landed (<see cref="LightAxis"/>).</param>
        /// <param name="map">The texture a horizon map's name is, asked once each; null for one not found.</param>
        /// <param name="wear">The material a plane draws with, given its map; null to leave its own.</param>
        /// <param name="ctx">An action's context; null for an import, which just makes them.</param>
        /// <param name="problems">Each thing left out or left unbound, and what to do.</param>
        /// <param name="changed">Whether it changed anything (in a dry run, would).</param>
        /// <param name="delivered">For a model placed in a scene: each plane's hash for the geometry its file delivers
        /// (<see cref="ShadowPlaneActions.GeometryHash"/>), by its path under the root, so an edit of a target in the scene
        /// reads as stale. Null where <paramref name="root"/> is the delivery itself (an import, a copy of the asset): each
        /// plane made is then hashed from it.</param>
        /// <param name="brought">With <paramref name="delivered"/>: whether a map is one the file brought. Another on a
        /// plane is a bake made in the project (<see cref="ShadowPlaneActions.BakeHorizon"/>), a person's: the plane keeps
        /// it, and what it was baked at.</param>
        /// <param name="untargeted">Where a plane placed with no target is said (<see cref="Untargeted"/>); null: among the
        /// <paramref name="problems"/>.</param>
        /// <returns>The planes; one a dry run only planned is not among them.</returns>
        internal static List<ShadowPlane> Place(Transform root, Shape.Payload record, RecordIds<Transform> objects, GltfFrame frame, Matrix4x4 rest, Vector3 shines,
                                                Func<string, Texture2D> map, Func<Renderer, Shape.Plane, Texture2D, Material> wear,
                                                OpContext ctx, List<string> problems, out bool changed,
                                                IReadOnlyDictionary<string, string> delivered = null, Func<Texture2D, bool> brought = null,
                                                List<string> untargeted = null)
        {
            changed = false;
            Vector3 up = (root.localToWorldMatrix * rest.inverse).MultiplyVector(Vector3.up).normalized;
            var drawn = new List<(Shape.Plane rec, Renderer renderer)>();
            foreach (Shape.Plane rec in record.planes)
            {
                List<Transform> nodes = objects.Find(rec.name_id);
                List<Renderer> own = nodes.ConvertAll(n => n.GetComponent<Renderer>()).FindAll(r => r != null);
                if (nodes.Count == 0) problems.Add(UnitytkRecords.Unmet($"shadow plane '{rec.name}'", rec.name_id, "it is left out"));
                else if (own.Count == 0) problems.Add($"shadow plane '{rec.name}': its object has no mesh here, so it is left out.");
                drawn.AddRange(own.ConvertAll(r => (rec, r)));
            }
            var shadows = new HashSet<Renderer>(drawn.ConvertAll(d => d.renderer));
            var maps = new Dictionary<string, Texture2D>();
            var planes = new List<ShadowPlane>();
            var fresh = new List<ShadowPlane>();
            foreach (var (rec, renderer) in drawn)
            {
                Transform contact = Node(objects, rec.contact, rec.contact_id, "contact", rec.name, renderer.transform, problems);
                Transform target = TargetOf(contact, root, shadows);
                // A target set by hand where the file names none (the remedy Untargeted gives) is the plane's to keep.
                ShadowPlane had = renderer.GetComponent<ShadowPlane>();
                if (contact != null && target == null && (had == null || had.target == null))
                    (untargeted ?? problems).Add(Untargeted(rec.name, contact, root));
                Transform node = Node(objects, rec.source, rec.source_id, "source", rec.name, renderer.transform, problems);
                Light light = node != null ? SourceLight(node, rec.source_type, shines, ctx, problems, ref changed) : null;
                if (!maps.TryGetValue(rec.horizon.texture, out Texture2D horizon))
                    maps[rec.horizon.texture] = horizon = map(rec.horizon.texture);

                Material worn = wear(renderer, rec, horizon);
                // A shadow must not cast or receive engine shadows or probe light.
                ctx.Set(renderer, r =>
                {
                    if (worn != null) r.sharedMaterial = worn;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }, Action, ref changed);

                bool made = false;
                ShadowPlane plane = ctx.Give(renderer.gameObject, renderer.GetComponent<ShadowPlane>(), p =>
                {
                    Texture2D was = p.horizonMap;
                    bool own = brought != null && was != null && !brought(was);
                    Fill(p, rec, frame, contact, light, problems);
                    if (!own) FillMap(p, rec.horizon, frame, horizon);
                    p.contactAxes = ContactAxes(contact, up);
                    if (target != null) p.target = target;
                    p.BindSpace(root, rest);
                    if (own) return;
                    if (delivered == null)
                    {
                        if (p.horizonMap != was) p.horizonHash = "";
                        return;
                    }
                    Transform of = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer.transform);  // as its file names it
                    string at = of != null ? AnimationUtility.CalculateTransformPath(of, of.root) : AnimationUtility.CalculateTransformPath(p.transform, root);
                    p.horizonHash = p.target != null && p.horizonMap != null && delivered.TryGetValue(at, out string hash) ? hash : "";
                }, Action, ref made);
                changed |= made;
                if (plane == null) continue;
                planes.Add(plane);
                if (made) fresh.Add(plane);
            }
            if (delivered != null || (ctx != null && ctx.DryRun)) return planes;
            // The delivered map is current for the delivered geometry: its hash, so a
            // later edit of a target is what Rebake Stale finds.
            foreach (ShadowPlane plane in fresh)
            {
                if (plane.target == null || plane.horizonMap == null) continue;
                plane.horizonHash = ShadowPlaneActions.GeometryHash(plane) ?? "";
                ctx.Edited(plane);
            }
            return planes;
        }

        /// <summary>
        /// Copy the record into the plane, but for its map (<see cref="FillMap"/>): each length as <paramref name="frame"/>'s
        /// import lands a meter, the angle in degrees, the frame and the canvas in Unity's axes.
        /// </summary>
        static void Fill(ShadowPlane plane, Shape.Plane rec, GltfFrame frame, Transform contact, Light light, List<string> problems)
        {
            double u = frame.Meters(1.0);
            plane.contact = contact;
            plane.source = light;
            plane.sunFallback = false;  // a source that does not resolve draws at the intensity (the format's rule), never from the sun
            plane.radius = (float)(rec.radius.Value * u);
            plane.height = (float)(rec.height.Value * u);
            plane.ground = (float)(rec.ground.Value * u);
            plane.maxStretch = (float)rec.max_stretch.Value;
            plane.canvas = UnityCanvas(rec.canvas, plane.LiesInXY);
            plane.intensity = Mathf.Clamp01((float)rec.intensity.Value);
            plane.falloffPower = (float)rec.falloff_power.Value;
            plane.fadeHeight = (float)(rec.fade_height.Value * u);
            plane.unit = (float)u;
            double ramp = rec.source_ramp.Value;
            if (!(ramp > 0 && ramp < double.PositiveInfinity))
            {
                string problem = $"shadow plane '{rec.name}' states a source ramp of {ramp} (it must be over 0), so it fades in " +
                                 $"over {ShadowPlaneModel.SourceRamp} m -- re-export the file from a current DCC exporter.";
                if (!problems.Contains(problem)) problems.Add(problem);
                ramp = ShadowPlaneModel.SourceRamp;
            }
            plane.sourceRamp = (float)(ramp * u);
            plane.sourceSize = (float)(rec.source_size.Value * u);
            plane.sourceAngle = (float)(rec.source_angle.Value * 180.0 / Math.PI);
            plane.followSource = rec.follow_source.Value;

            // The frame a map is baked in is the record's, whoever baked the map: one baked in another reads as stale.
            plane.horizonFrameA = Direction(rec.horizon.frame_a, frame, Vector3.right);
            plane.horizonFrameB = Direction(rec.horizon.frame_b, frame, Vector3.forward);
        }

        /// <summary>Give the plane the delivered <paramref name="map"/> and what <paramref name="hz"/> says it was baked at: what a bake writes.</summary>
        static void FillMap(ShadowPlane plane, Shape.PlaneHorizon hz, GltfFrame frame, Texture2D map)
        {
            double u = frame.Meters(1.0);
            plane.horizonMap = map;
            plane.horizonSize = hz.size.Value;
            plane.horizonSpans = hz.spans.Value;
            plane.horizonBounds = new Vector4((float)(hz.bounds[0] * u), (float)(hz.bounds[1] * u),
                                              (float)(hz.bounds[2] * u), (float)(hz.bounds[3] * u));
            plane.horizonHeightScale = (float)(hz.height_scale.Value * u);
            plane.horizonRect = new Vector4((float)hz.rect[0], (float)hz.rect[1], (float)hz.rect[2], (float)hz.rect[3]);
        }

        /// <summary>The object a plane's <paramref name="role"/> is, the nearest to its node <paramref name="beside"/>; null
        /// where the record names none, or none of the model is it (said).</summary>
        static Transform Node(RecordIds<Transform> objects, string name, string id, string role, string plane, Transform beside,
                              List<string> problems)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Transform node = objects.Find(id, beside).FirstOrDefault();
            if (node == null)
                problems.Add(UnitytkRecords.Unmet($"shadow plane '{plane}''s {role} '{name}'", id,
                                                  "it is left unbound, and the plane draws at its intensity without moving"));
            return node;
        }

        /// <summary>
        /// The Light <paramref name="node"/> casts with: its own, or one an importer put on a child of it; else a
        /// switched-off stand-in Light of the record's type hung under it (named <see cref="StandInName"/>), shining the way
        /// <paramref name="shines"/> says the node does. Enable it to light the scene too. A stand-in already there is given
        /// the record's type and aim again.
        /// </summary>
        static Light SourceLight(Transform node, string sourceType, Vector3 shines, OpContext ctx, List<string> problems, ref bool changed)
        {
            bool directional = sourceType == "directional";
            Light own = node.GetComponent<Light>();
            for (int i = 0; own == null && i < node.childCount; i++) own = node.GetChild(i).GetComponent<Light>();
            if (own != null && own.name == StandInName && own.transform.parent == node)
            {
                // Its own stand-in, not a light the file brought: it follows the record.
                ctx.Set(own, l => l.type = directional ? LightType.Directional : LightType.Point, StandInAction, ref changed);
                ctx.Set(own.transform, t => t.localRotation = Quaternion.FromToRotation(Vector3.forward, shines), StandInAction, ref changed);
                return own;
            }
            if (own != null)
            {
                string problem = $"shadow source '{node.name}' is a {own.type} light, and the record states a {sourceType} source: " +
                                 "the plane casts as the Light does.";
                if ((own.type == LightType.Directional) != directional && !problems.Contains(problem)) problems.Add(problem);
                return own;
            }
            changed = true;
            GameObject made = ctx.Create(new PlannedObject(StandInName, node), StandInAction);
            if (made == null) return null;
            Light light = ctx.AddComponent<Light>(made);
            light.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, shines);
            light.type = directional ? LightType.Directional : LightType.Point;
            light.enabled = false;
            return light;
        }

        /// <summary>
        /// The occluder a contact stands for: the node it hangs on (the producers hang it
        /// on what moves every target with it), when that is neither the model's root nor
        /// a node with no mesh but the shadow planes'; else null, which the placing says
        /// (Bake Horizon then asks for one).
        /// </summary>
        static Transform TargetOf(Transform contact, Transform root, HashSet<Renderer> planes)
        {
            Transform parent = contact != null ? contact.parent : null;
            if (parent == null || parent == root) return null;
            foreach (MeshFilter filter in parent.GetComponentsInChildren<MeshFilter>(true))
            {
                Renderer r = filter.GetComponent<Renderer>();
                if (filter.sharedMesh != null && (r == null || !planes.Contains(r))) return parent;
            }
            foreach (SkinnedMeshRenderer skinned in parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skinned.sharedMesh != null) return parent;
            return null;
        }

        // That plane's contact stands for no occluder (TargetOf), and what the file's writer does about it: the format names
        // no target, so none is guessed.
        static string Untargeted(string plane, Transform contact, Transform root)
        {
            Transform parent = contact.parent;
            string on = parent == null || parent == root ? "the model's root" : $"'{parent.name}', which holds no mesh but the shadow planes'";
            return $"shadow plane '{plane}' has no target (the object its shadow is of: the node its contact hangs on); its contact " +
                   $"'{contact.name}' hangs on {on}. It draws its delivered map, and Bake Horizon and Rebake Stale, which bake from a " +
                   "target, skip it: set its Target by hand (the next Attach Records keeps it), or export the file with the contact hung " +
                   "under the object the shadow is of.";
        }

        // The turns from a contact's own axes to those the map's frame is written in: none for a Y-up producer's contact; a
        // Z-up producer's, where the import mirrors X, and where it mirrors Z.
        static readonly Quaternion[] ContactTurns = { Quaternion.identity, Quaternion.Euler(90f, 0f, 0f), Quaternion.Euler(-90f, 0f, 0f) };

        /// <summary>
        /// The turn from <paramref name="contact"/>'s own axes to those its map's frame is written in, +Y up
        /// (<see cref="ShadowPlane.contactAxes"/>): the one that puts their +Y along the model's up. A Z-up exporter turns only
        /// the root nodes upright, so a contact below them keeps its Z-up local frame (one that is itself a root is turned, and
        /// reads as Y-up, as it then is). Read off the contact's own frame, never the plane's mesh: how a quad is laid says
        /// nothing of the contact.
        /// </summary>
        static Quaternion ContactAxes(Transform contact, Vector3 modelUp)
        {
            Quaternion best = Quaternion.identity;
            float up = float.NegativeInfinity;
            if (contact != null)
                foreach (Quaternion turn in ContactTurns)
                {
                    float dot = Vector3.Dot(contact.rotation * turn * Vector3.up, modelUp);
                    if (dot <= up + 1e-3f) continue;
                    up = dot;
                    best = turn;
                }
            return best;
        }

        /// <summary>
        /// A record's canvas <c>(u0, u1, w0, w1)</c> in the component's terms, its sides along an XZ
        /// quad's local +X as Unity places it. A producer writes the sides along its own quad's local
        /// +X, in its ground frame (pythontk <c>ShadowModel.across</c>, one formula in both DCCs'
        /// frames). A Y-up producer's frame reaches Unity through the import's X mirror alone, which
        /// swaps the sides: <c>(u0, u1, -w1, -w0)</c>. A Z-up producer's quad lies in its local XY
        /// (<paramref name="quadInXY"/>), and its frame reaches Unity through the root's upright turn
        /// and that mirror together, which keep them. The far and near edges ride the bearing either way.
        /// </summary>
        internal static Vector4 UnityCanvas(double[] c, bool quadInXY)
            => quadInXY ? new Vector4((float)c[0], (float)c[1], (float)c[2], (float)c[3])
                        : new Vector4((float)c[0], (float)c[1], (float)-c[3], (float)-c[2]);

        /// <summary>
        /// A direction written in glTF's axes (right-handed Y-up), as <paramref name="frame"/>'s import lands it
        /// (<see cref="GltfFrame.Direction"/>), as a unit vector; <paramref name="fallback"/> for none.
        /// </summary>
        static Vector3 Direction(double[] v, GltfFrame frame, Vector3 fallback)
        {
            double[] d = frame.Direction(v);
            var u = new Vector3((float)d[0], (float)d[1], (float)d[2]);
            return u.sqrMagnitude > 1e-12f ? u.normalized : fallback;
        }

        /// <summary>Stretch a quad's UVs to 0..1 (undoing a producer's silhouette-atlas remap).</summary>
        static void NormalizeUv(Mesh mesh)
        {
            if (InUnitSquare(mesh, out Vector2 min, out Vector2 size)) return;
            Vector2[] uv = mesh.uv;
            for (int i = 0; i < uv.Length; i++)
                uv[i] = new Vector2((uv[i].x - min.x) / size.x, (uv[i].y - min.y) / size.y);
            mesh.uv = uv;
        }

        /// <summary>Whether <paramref name="mesh"/>'s UVs fill the unit square, as the cache marches them (a mesh with none is left as it is).</summary>
        internal static bool InUnitSquare(Mesh mesh, out Vector2 min, out Vector2 size)
        {
            Vector2[] uv = mesh.uv;
            min = Vector2.zero;
            size = Vector2.one;
            if (uv == null || uv.Length == 0) return true;
            min = uv[0];
            Vector2 max = uv[0];
            foreach (Vector2 p in uv)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            size = Vector2.Max(max - min, new Vector2(1e-6f, 1e-6f));
            return Mathf.Abs(size.x - 1f) < 1e-4f && Mathf.Abs(size.y - 1f) < 1e-4f && min.sqrMagnitude < 1e-8f;
        }

        /// <summary>
        /// Rewire an imported material (in place -- a sub-asset of the model) into the
        /// shared, instanced shadow material on the package shader, the first plane's
        /// map bound (a plane with another map binds its own through its block).
        /// </summary>
        internal static void ConfigureShadowPlane(Material mat, Shader shader, Texture2D map)
        {
            mat.shader = shader;
            mat.enableInstancing = true;
            // Nothing until a plane writes its own fade (its block): an unplaced plane would
            // otherwise march the material's map -- the first plane's -- in a frame at the origin.
            mat.SetFloat("_Fade", 0f);
            if (map != null) mat.SetTexture("_HorizonMap", map);
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>
        /// Rewire an imported material into the pipeline's own unlit, blended shader (in
        /// place), as its host names and switches it: the fallback where the package
        /// shader is absent or the pipeline does not draw it. It draws the texture the
        /// material already carries; it marches no horizon, and no per-frame fade reaches
        /// it (the fade is the component's, on the package shader): it draws at the
        /// plane's <paramref name="intensity"/>, a constant alpha, where the shader has a
        /// base color (URP's Unlit; Built-in's <c>Unlit/Transparent</c> has none).
        /// </summary>
        static void ConfigureUnlitTransparent(Material mat, IRenderPipelineHost host, string assetPath, float intensity)
        {
            Texture tex = mat.mainTexture;
            string name = host.UnlitShader(true);
            Shader unlit = Shader.Find(name);
            if (unlit == null)
            {
                ImportLog.Warning(assetPath, $"the {host.Name} pipeline's unlit shader '{name}' is not in the project, so " +
                                             $"shadow material '{mat.name}' keeps its imported shader.");
                return;
            }
            mat.shader = unlit;
            host.SetBlended(mat, true);
            if (tex != null && mat.HasProperty(host.BaseMapProperty)) mat.SetTexture(host.BaseMapProperty, tex);
            if (mat.HasProperty(host.BaseColorProperty)) mat.SetColor(host.BaseColorProperty, new Color(1f, 1f, 1f, intensity));
        }

        /// <summary>
        /// A map written over in place (a rebake, or a person's edit of the file) reimports
        /// into the same <c>Texture2D</c>, so the cache's key, which knows a map by that
        /// object, cannot see it: each open plane bound to a reimported texture forgets its
        /// cached march. The editor's alone -- a player never reimports.
        /// </summary>
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            HashSet<string> textures = null;
            foreach (string path in imported)
                if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(Texture2D))
                    (textures ?? (textures = new HashSet<string>(StringComparer.Ordinal))).Add(path);
            if (textures == null) return;
            foreach (ShadowPlane plane in UnityEngine.Object.FindObjectsByType<ShadowPlane>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (plane.horizonMap != null && textures.Contains(AssetDatabase.GetAssetPath(plane.horizonMap)))
                    plane.ForgetMap();
        }
    }
}
