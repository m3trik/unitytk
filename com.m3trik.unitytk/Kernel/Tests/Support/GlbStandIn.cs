using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// Any importer but Unity's own FBX one, standing in for the GLB importer a project may have: it makes a
    /// <see cref="GlbDelivery"/>, or a GLB another writer made, a model of its nodes, lights, materials and clips (each
    /// mesh a cube, or the delivery's quad), and knows nothing of its records. It takes a
    /// <c>.glb</c> only where it is named for it, so a project's own GLB importer keeps the rest.
    /// </summary>
    [ScriptedImporter(2, new string[0], new[] { "glb" })]
    public sealed class GlbStandIn : ScriptedImporter
    {
        /// <summary>
        /// Whether it shows a material's emission at the strength the file states (<c>KHR_materials_emissive_strength</c>),
        /// as an importer that reads the extension does; else at its factor alone, as glTFast 6.21 does (measured).
        /// </summary>
        public static bool AppliesEmissionStrength { get; set; }

        /// <summary>Unity's: make the model.</summary>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            byte[] bytes = File.ReadAllBytes(ctx.assetPath);
            var file = (IDictionary<string, object>)Json.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)), false);
            List<IDictionary<string, object>> All(string key)
                => ((IList<object>)file[key]).Cast<IDictionary<string, object>>().ToList();

            var root = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
            root.AddComponent<Animator>();
            ctx.AddObjectToAsset("root", root);
            ctx.SetMainObject(root);
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            Material lit = pipeline != null ? pipeline.defaultMaterial : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            List<Material> materials = All("materials").Select(m => Made(lit, m)).ToList();
            foreach (Material material in materials) ctx.AddObjectToAsset("material " + material.name, material);

            List<IDictionary<string, object>> meshes = All("meshes"), nodes = All("nodes");
            List<Transform> placed = nodes.Select(n => new GameObject((string)n["name"]).transform).ToList();
            foreach (Transform t in placed) t.SetParent(root.transform, false);
            for (int i = 0; i < nodes.Count; i++)
            {
                IDictionary<string, object> node = nodes[i];
                GameObject made = placed[i].gameObject;
                if (node.TryGetValue("children", out object children))
                    foreach (object child in (IList<object>)children) placed[Convert.ToInt32(child)].SetParent(made.transform, false);
                // Its place as a GLB importer lands it (glTFast's, measured): glTF's right-handed frame mirrored in X.
                if (node.TryGetValue("translation", out object translation))
                {
                    float[] at = Numbers(translation);
                    var (x, y, z) = GltfFrame.Default.Point(at[0], at[1], at[2]);
                    made.transform.localPosition = new Vector3((float)x, (float)y, (float)z);
                }
                if (node.TryGetValue("rotation", out object rotation))
                {
                    float[] q = Numbers(rotation);
                    var (x, y, z, w) = GltfFrame.Default.Rotation(q[0], q[1], q[2], q[3]);
                    made.transform.localRotation = new Quaternion((float)x, (float)y, (float)z, (float)w);
                }
                if (node.TryGetValue("scale", out object scale))
                {
                    float[] s = Numbers(scale);
                    made.transform.localScale = new Vector3(s[0], s[1], s[2]);
                }
                if (node.TryGetValue("extensions", out object extensions)
                    && ((IDictionary<string, object>)extensions).TryGetValue("KHR_lights_punctual", out object punctual))
                {
                    var lights = (IList<object>)((IDictionary<string, object>)((IDictionary<string, object>)file["extensions"])["KHR_lights_punctual"])["lights"];
                    string type = (string)((IDictionary<string, object>)lights[Convert.ToInt32(((IDictionary<string, object>)punctual)["light"])])["type"];
                    made.AddComponent<Light>().type = type == "directional" ? LightType.Directional : type == "spot" ? LightType.Spot : LightType.Point;
                }
                if (!node.TryGetValue("mesh", out object index)) continue;
                IDictionary<string, object> mesh = meshes[Convert.ToInt32(index)];
                var slots = ((IList<object>)mesh["primitives"]).Cast<IDictionary<string, object>>().ToList();
                Mesh shape = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (mesh.TryGetValue("extras", out object extras))
                {
                    shape = Quad(Numbers(((IDictionary<string, object>)extras)["uv"]));
                    ctx.AddObjectToAsset("mesh " + made.name, shape);
                }
                made.AddComponent<MeshFilter>().sharedMesh = shape;
                made.AddComponent<MeshRenderer>().sharedMaterials = slots.Select(s => materials[Convert.ToInt32(s["material"])]).ToArray();
            }
            foreach (IDictionary<string, object> take in All("animations"))
            {
                var clip = new AnimationClip { name = (string)take["name"] };
                // Its length: the delivery's own word where it states one, else glTF's, the latest time its samplers key.
                float seconds = take.TryGetValue("extras", out object stated) && ((IDictionary<string, object>)stated).TryGetValue("seconds", out object length)
                    ? Convert.ToSingle(length)
                    : ((IList<object>)take["samplers"]).Cast<IDictionary<string, object>>().Max(s => Numbers(All("accessors")[Convert.ToInt32(s["input"])]["max"])[0]);
                clip.SetCurve((string)nodes[0]["name"], typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, seconds, 1f));
                ctx.AddObjectToAsset("clip " + clip.name, clip);
            }
        }

        static float[] Numbers(object list) => ((IList<object>)list).Select(Convert.ToSingle).ToArray();

        // The pipeline's Lit, named, in the glTF material's baseColorFactor (linear in glTF, as Unity's color properties
        // hold it: in sRGB), showing its emissiveFactor: alone, as a GLB importer that reads no
        // KHR_materials_emissive_strength shows it (glTFast 6.21, measured), or at its strength (AppliesEmissionStrength).
        static Material Made(Material lit, IDictionary<string, object> entry)
        {
            var material = new Material(lit) { name = (string)entry["name"] };
            if (entry.TryGetValue("pbrMetallicRoughness", out object pbr)
                && ((IDictionary<string, object>)pbr).TryGetValue("baseColorFactor", out object baseColor))
            {
                float[] c = Numbers(baseColor);
                material.color = new Color(c[0], c[1], c[2], c[3]).gamma;
            }
            if (!entry.TryGetValue("emissiveFactor", out object factor)) return material;
            float[] e = Numbers(factor);
            float strength = AppliesEmissionStrength && entry.TryGetValue("extensions", out object extensions)
                             && ((IDictionary<string, object>)extensions).TryGetValue("KHR_materials_emissive_strength", out object stated)
                ? Convert.ToSingle(((IDictionary<string, object>)stated)["emissiveStrength"])
                : 1f;
            // Stored as the property stores a color (the Built-in Standard's is no HDR one), so the material shows it.
            MaterialColor.Set(material, "_EmissionColor", new Color(e[0] * strength, e[1] * strength, e[2] * strength, 1f));
            material.EnableKeyword("_EMISSION");
            // Not EmissiveIsBlack, the pipeline default's: the editor's validation of the material turns its keyword off then.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return material;
        }

        // A unit quad lying in XZ, its UVs filling the rect (x0, y0, x1, y1).
        static Mesh Quad(float[] uv) => new Mesh
        {
            name = "Quad",
            vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) },
            uv = new[] { new Vector2(uv[0], uv[1]), new Vector2(uv[2], uv[1]), new Vector2(uv[2], uv[3]), new Vector2(uv[0], uv[3]) },
            triangles = new[] { 0, 2, 1, 0, 3, 2 },
        };
    }
}
