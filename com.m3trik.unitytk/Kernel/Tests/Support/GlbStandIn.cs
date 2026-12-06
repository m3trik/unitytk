using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Core;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// Any importer but Unity's own FBX one, standing in for the GLB importer a project may have: it makes a
    /// <see cref="GlbDelivery"/> a model of its nodes, materials and clips, and knows nothing of its records. It takes a
    /// <c>.glb</c> only where it is named for it, so a project's own GLB importer keeps the rest.
    /// </summary>
    [ScriptedImporter(1, new string[0], new[] { "glb" })]
    public sealed class GlbStandIn : ScriptedImporter
    {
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
            List<Material> materials = All("materials").Select(m => new Material(lit) { name = (string)m["name"] }).ToList();
            foreach (Material material in materials) ctx.AddObjectToAsset("material " + material.name, material);

            List<IDictionary<string, object>> meshes = All("meshes"), nodes = All("nodes");
            foreach (IDictionary<string, object> node in nodes)
            {
                var made = new GameObject((string)node["name"]);
                made.transform.SetParent(root.transform, false);
                if (!node.TryGetValue("mesh", out object index)) continue;
                var slots = ((IList<object>)meshes[Convert.ToInt32(index)]["primitives"]).Cast<IDictionary<string, object>>().ToList();
                made.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                made.AddComponent<MeshRenderer>().sharedMaterials = slots.Select(s => materials[Convert.ToInt32(s["material"])]).ToArray();
            }
            foreach (IDictionary<string, object> take in All("animations"))
            {
                var clip = new AnimationClip { name = (string)take["name"] };
                float seconds = Convert.ToSingle(((IDictionary<string, object>)take["extras"])["seconds"]);
                clip.SetCurve((string)nodes[0]["name"], typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, seconds, 1f));
                ctx.AddObjectToAsset("clip " + clip.name, clip);
            }
        }
    }
}
