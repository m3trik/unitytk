using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// Any importer but Unity's own FBX one, standing in for the USD importer a project may have: it makes the USDZ a
    /// <see cref="GlbDelivery"/> writes (<see cref="GlbDelivery.WriteUsdz"/>) a model of its prims, materials and its one
    /// timeline, landed as Unity's USD importer lands one (measured, 6000.3): Z mirrored, X kept (a
    /// <see cref="GltfFrame"/> turned), and one clip of the whole timeline, named after the file. Each mesh is a cube, or
    /// the delivery's quad. It reads the text layer that builder writes, line by line, and knows nothing of its records.
    /// It takes a <c>.usdz</c> only where it is named for it, so a project's own USD importer keeps the rest.
    /// </summary>
    [ScriptedImporter(1, new string[0], new[] { "usdz" })]
    public sealed class UsdzStandIn : ScriptedImporter
    {
        // One prim of the layer, as it states it.
        sealed class Prim
        {
            public string type, name, binding;
            public double[] at, st, emission;
            public readonly List<Prim> children = new List<Prim>();
        }

        static readonly Regex Def = new Regex("^def (\\w+) \"([^\"]+)\"$");
        static readonly Regex Numbers = new Regex("-?[0-9][0-9.eE+-]*");

        /// <summary>Unity's: make the model.</summary>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string layer = RootLayer(File.ReadAllBytes(ctx.assetPath));
            var top = new Prim();
            double end = 0, perSecond = 24;
            var open = new List<Prim> { top };
            Prim pending = null;
            bool metadata = false;
            foreach (string line in layer.Split('\n'))
            {
                string t = line.Trim();
                if (t == "(" && open.Count == 1 && top.children.Count == 0) metadata = true;
                else if (metadata && t == ")") metadata = false;
                else if (metadata && t.StartsWith("endTimeCode =", StringComparison.Ordinal)) end = Number(t);
                else if (metadata && t.StartsWith("timeCodesPerSecond =", StringComparison.Ordinal)) perSecond = Number(t);
                else if (Def.Match(t) is Match def && def.Success)
                {
                    pending = new Prim { type = def.Groups[1].Value, name = def.Groups[2].Value };
                    open[open.Count - 1].children.Add(pending);
                }
                else if (t == "{")
                {
                    open.Add(pending);
                    pending = null;
                }
                else if (t == "}") open.RemoveAt(open.Count - 1);
                else if (open.Count > 1) Read(open[open.Count - 1], open[open.Count - 2], t);
            }

            var root = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
            root.AddComponent<Animator>();
            ctx.AddObjectToAsset("root", root);
            ctx.SetMainObject(root);
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            Material lit = pipeline != null ? pipeline.defaultMaterial : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            var materials = new Dictionary<string, Material>();
            foreach (Prim made in All(top).Where(p => p.type == "Material"))
            {
                var material = new Material(lit) { name = made.name };
                double[] e = made.emission;
                if (e != null)
                {
                    material.SetColor("_EmissionColor", new Color((float)e[0], (float)e[1], (float)e[2], 1f));
                    material.EnableKeyword("_EMISSION");
                    material.globalIlluminationFlags = MaterialWriter.Emitting;
                }
                materials[made.name] = material;
                ctx.AddObjectToAsset("material " + made.name, material);
            }
            var frame = new GltfFrame(true, 0.01, 1.0, turned: true);
            foreach (Prim prim in top.children) Make(prim, root.transform, frame, materials, ctx);

            Prim first = top.children.FirstOrDefault(p => p.type == "Xform" || p.type == "Mesh");
            if (end <= 0 || first == null) return;
            var clip = new AnimationClip { name = root.name };
            clip.SetCurve(first.name, typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, (float)(end / perSecond), 1f));
            ctx.AddObjectToAsset("clip " + clip.name, clip);
        }

        // A property line of prim (its parent's, for a shader's emission).
        static void Read(Prim prim, Prim parent, string t)
        {
            if (t.StartsWith("double3 xformOp:translate = ", StringComparison.Ordinal)) prim.at = Values(t);
            else if (t.StartsWith("texCoord2f[] primvars:st = ", StringComparison.Ordinal)) prim.st = Values(t);
            else if (t.StartsWith("color3f inputs:emissiveColor = ", StringComparison.Ordinal)) parent.emission = Values(t);
            else if (t.StartsWith("rel material:binding = </Materials/", StringComparison.Ordinal))
                prim.binding = t.Substring(t.LastIndexOf('/') + 1).TrimEnd('>');
        }

        // The numbers a property's value states, in order.
        static double[] Values(string t)
            => Numbers.Matches(t.Substring(t.IndexOf('=') + 1)).Cast<Match>().Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();

        static double Number(string t) => double.Parse(t.Substring(t.IndexOf('=') + 1).Trim(), CultureInfo.InvariantCulture);

        static IEnumerable<Prim> All(Prim prim) => prim.children.SelectMany(c => new[] { c }.Concat(All(c)));

        // A transform or a mesh, landed in the frame; any other prim makes no object.
        static void Make(Prim prim, Transform under, GltfFrame frame, Dictionary<string, Material> materials, AssetImportContext ctx)
        {
            if (prim.type != "Xform" && prim.type != "Mesh") return;
            var made = new GameObject(prim.name);
            made.transform.SetParent(under, false);
            if (prim.at != null)
            {
                var (x, y, z) = frame.Point(prim.at[0], prim.at[1], prim.at[2]);
                made.transform.localPosition = new Vector3((float)x, (float)y, (float)z);
            }
            if (prim.type == "Mesh")
            {
                List<string> slots = prim.binding != null
                    ? new List<string> { prim.binding }
                    : prim.children.Where(c => c.type == "GeomSubset" && c.binding != null).Select(c => c.binding).ToList();
                Mesh shape = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (prim.st != null)
                {
                    shape = Quad(prim.st);
                    ctx.AddObjectToAsset("mesh " + made.name, shape);
                }
                made.AddComponent<MeshFilter>().sharedMesh = shape;
                made.AddComponent<MeshRenderer>().sharedMaterials = slots.Select(s => materials[s]).ToArray();
            }
            foreach (Prim child in prim.children) Make(child, made.transform, frame, materials, ctx);
        }

        // A unit quad lying in XZ, its UVs filling the corners the layer states (x0, y0, x1, y0, x1, y1, x0, y1).
        static Mesh Quad(double[] st) => new Mesh
        {
            name = "Quad",
            vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) },
            uv = Enumerable.Range(0, 4).Select(i => new Vector2((float)st[2 * i], (float)st[2 * i + 1])).ToArray(),
            triangles = new[] { 0, 2, 1, 0, 3, 2 },
        };

        /// <summary>The text of the package's first entry, its root layer: stored whole, as a USDZ holds every entry.</summary>
        /// <exception cref="FormatException">No ZIP, or a first entry that is compressed.</exception>
        public static string RootLayer(byte[] usdz)
        {
            if (usdz.Length < 30 || BitConverter.ToUInt32(usdz, 0) != 0x04034b50u || BitConverter.ToUInt16(usdz, 8) != 0)
                throw new FormatException("no USDZ: its first entry is not stored whole");
            int size = (int)BitConverter.ToUInt32(usdz, 22), start = 30 + BitConverter.ToUInt16(usdz, 26) + BitConverter.ToUInt16(usdz, 28);
            return Encoding.UTF8.GetString(usdz, start, size);
        }

        /// <summary>Write the USDZ <paramref name="usdz"/> at <paramref name="assetPath"/> (its folder made where missing) and import it by the stand-in; the model.</summary>
        public static GameObject Import(string assetPath, byte[] usdz)
        {
            string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            File.WriteAllBytes(assetPath, usdz);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(assetPath) is UsdzStandIn)) AssetDatabase.SetImporterOverride<UsdzStandIn>(assetPath);
            return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        }
    }
}
