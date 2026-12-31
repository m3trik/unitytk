using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Core;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// A GLB as a DCC delivers one: nodes, each carrying its own name as its id, with a material or none, a clip per take, the
    /// records its carrier holds and the files it embeds; or the same delivery as a USDZ (<see cref="WriteUsdz"/>). <see cref="Import"/> has the
    /// stand-in importer of the format its path names (<see cref="GlbStandIn"/>, <see cref="UsdzStandIn"/>) make it a model.
    /// </summary>
    public sealed class GlbDelivery
    {
        readonly List<(string name, string parent, Vector3 at, Rect? quad, string[] materials)> _nodes
            = new List<(string, string, Vector3, Rect?, string[])>();
        readonly List<(string name, float seconds)> _takes = new List<(string, float)>();
        readonly Dictionary<string, object> _records = new Dictionary<string, object>();
        readonly List<(string name, byte[] bytes, Dictionary<string, object> extras)> _files = new List<(string, byte[], Dictionary<string, object>)>();
        readonly Dictionary<string, (Color factor, float strength)> _emissions = new Dictionary<string, (Color, float)>();

        /// <summary>A node at the file's root, a mesh with a slot per material where there are any; this delivery.</summary>
        public GlbDelivery Node(string name, params string[] materials)
        {
            _nodes.Add((name, null, Vector3.zero, null, materials));
            return this;
        }

        /// <summary>A node <paramref name="at"/> its place under <paramref name="parent"/> (an earlier node; null: at the file's root),
        /// stated in glTF's frame as the file states it (an importer lands it mirrored in X); this delivery.</summary>
        public GlbDelivery Under(string parent, string name, Vector3 at, params string[] materials)
        {
            _nodes.Add((name, parent, at, null, materials));
            return this;
        }

        /// <summary>A node at the file's root whose mesh is a unit quad lying in XZ, its UVs filling <paramref name="uv"/>; this delivery.</summary>
        public GlbDelivery Quad(string name, Rect uv, string material)
        {
            _nodes.Add((name, null, Vector3.zero, uv, new[] { material }));
            return this;
        }

        /// <summary>A take, whose clip moves the first node over its length; this delivery.</summary>
        public GlbDelivery Take(string name, float seconds)
        {
            _takes.Add((name, seconds));
            return this;
        }

        /// <summary>The record <paramref name="channel"/> on its carrier, replacing one there; this delivery.</summary>
        public GlbDelivery Record(string channel, string json)
        {
            _records[channel] = json;
            return this;
        }

        /// <summary>
        /// The emission of the material <paramref name="material"/> a node wears: its <c>emissiveFactor</c>, and a
        /// <paramref name="strength"/> other than 1 as <c>KHR_materials_emissive_strength</c> states it; this delivery.
        /// </summary>
        public GlbDelivery Emission(string material, Color factor, float strength = 1f)
        {
            _emissions[material] = (factor, strength);
            return this;
        }

        /// <summary>A file it embeds, its bytes the file's own or, with a <paramref name="scale"/>, an 8-bit picture of it; this delivery.</summary>
        public GlbDelivery File(string name, byte[] bytes, string mediaType = null, double scale = 0)
        {
            Dictionary<string, object> extras = mediaType == null && !(scale > 0) ? null : new Dictionary<string, object>();
            if (mediaType != null) extras[UnitytkRecords.GlbMediaType] = mediaType;
            if (scale > 0) extras[UnitytkRecords.GlbScale] = scale;
            _files.Add((name, bytes, extras));
            return this;
        }

        /// <summary>The file's bytes.</summary>
        public byte[] Write()
        {
            List<string> materials = _nodes.SelectMany(n => n.materials).Distinct().ToList();
            Dictionary<string, object> Named(string name) => new Dictionary<string, object> { ["name"] = name };
            var nodes = new List<object>();
            var meshes = new List<object>();
            List<object> Numbers(params float[] values) => values.Select(v => (object)(double)v).ToList();
            foreach (var (name, parent, at, quad, worn) in _nodes)
            {
                Dictionary<string, object> node = Named(name);
                node["extras"] = new Dictionary<string, object> { [UnitytkRecords.ObjectId] = name };
                if (at != Vector3.zero) node["translation"] = Numbers(at.x, at.y, at.z);
                List<object> children = _nodes.Select((n, i) => (n.parent, i)).Where(n => n.parent == name).Select(n => (object)(long)n.i).ToList();
                if (children.Count > 0) node["children"] = children;
                if (worn.Length > 0)
                {
                    node["mesh"] = (long)meshes.Count;
                    var mesh = new Dictionary<string, object>
                    {
                        ["primitives"] = worn.Select(m => (object)new Dictionary<string, object> { ["material"] = (long)materials.IndexOf(m) }).ToList(),
                    };
                    if (quad is Rect uv) mesh["extras"] = new Dictionary<string, object> { ["uv"] = Numbers(uv.xMin, uv.yMin, uv.xMax, uv.yMax) };
                    meshes.Add(mesh);
                }
                nodes.Add(node);
            }
            Dictionary<string, object> carrier = Named(PersistedStrings.Carrier);
            carrier["extras"] = _records;
            nodes.Add(carrier);
            var views = new List<object>();
            long offset = 0;
            foreach (var (name, bytes, extras) in _files)
            {
                Dictionary<string, object> view = Named(name);
                view["buffer"] = 0L;
                view["byteOffset"] = offset;
                view["byteLength"] = (long)bytes.Length;
                if (extras != null) view["extras"] = extras;
                views.Add(view);
                offset += bytes.Length;
            }
            const string Strength = "KHR_materials_emissive_strength";
            Dictionary<string, object> Material(string name)
            {
                Dictionary<string, object> material = Named(name);
                if (!_emissions.TryGetValue(name, out (Color factor, float strength) e)) return material;
                material["emissiveFactor"] = Numbers(e.factor.r, e.factor.g, e.factor.b);
                if (e.strength != 1f)
                    material["extensions"] = new Dictionary<string, object> { [Strength] = new Dictionary<string, object> { ["emissiveStrength"] = (double)e.strength } };
                return material;
            }
            var gltf = new Dictionary<string, object>
            {
                ["asset"] = new Dictionary<string, object> { ["version"] = "2.0" },
                ["scenes"] = new List<object> { new Dictionary<string, object> { ["nodes"] = Enumerable.Range(0, nodes.Count).Where(i => i == _nodes.Count || _nodes[i].parent == null)
                                                                                                          .Select(i => (object)(long)i).ToList() } },
                ["nodes"] = nodes,
                ["meshes"] = meshes,
                ["materials"] = materials.Select(m => (object)Material(m)).ToList(),
                ["animations"] = _takes.Select(t =>
                {
                    Dictionary<string, object> take = Named(t.name);
                    take["extras"] = new Dictionary<string, object> { ["seconds"] = (double)t.seconds };
                    return (object)take;
                }).ToList(),
                ["buffers"] = new List<object> { new Dictionary<string, object> { ["byteLength"] = offset } },
                ["bufferViews"] = views,
            };
            if (_emissions.Values.Any(e => e.strength != 1f)) gltf["extensionsUsed"] = new List<object> { Strength };
            return GlbBinary.Write(Json.Write(gltf), _files.Select(f => f.bytes).ToArray());
        }

        // The frames a second of a USDZ's timeline holds.
        const int Fps = 24;

        /// <summary>
        /// The file's bytes as a USDZ, as a DCC delivers one: a text layer of its nodes (a mesh each with a material, bound
        /// per slot past one), their materials (an emission's strength folded into its color, which USD states unbounded),
        /// its records on the carrier as <c>userProperties</c> and its takes laid end to end on its one timeline, then each
        /// file it embeds, stored whole and 64-byte aligned. A file it embeds as a picture with a scale is a GLB's form
        /// alone. <see cref="UsdzStandIn"/> makes it a model.
        /// </summary>
        /// <exception cref="InvalidOperationException">A file embedded as a picture with a scale, which a USDZ cannot state.</exception>
        public byte[] WriteUsdz()
        {
            string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            var text = new StringBuilder("#usda 1.0\n(\n");
            text.Append($"    endTimeCode = {F(_takes.Sum(t => (double)t.seconds) * Fps)}\n    metersPerUnit = 1\n    startTimeCode = 0\n");
            text.Append($"    timeCodesPerSecond = {Fps}\n    upAxis = \"Y\"\n)\n");
            void Prim(int i, string indent)
            {
                var (name, _, at, quad, worn) = _nodes[i];
                string inner = indent + "    ";
                text.Append($"\n{indent}def {(worn.Length > 0 ? "Mesh" : "Xform")} \"{name}\"\n{indent}{{\n");
                text.Append($"{inner}custom string userProperties:{UnitytkRecords.ObjectId} = \"{name}\"\n");
                if (at != Vector3.zero)
                    text.Append($"{inner}double3 xformOp:translate = ({F(at.x)}, {F(at.y)}, {F(at.z)})\n{inner}uniform token[] xformOpOrder = [\"xformOp:translate\"]\n");
                if (quad is Rect uv)
                    text.Append($"{inner}texCoord2f[] primvars:st = [({F(uv.xMin)}, {F(uv.yMin)}), ({F(uv.xMax)}, {F(uv.yMin)}), " +
                                $"({F(uv.xMax)}, {F(uv.yMax)}), ({F(uv.xMin)}, {F(uv.yMax)})]\n");
                if (worn.Length == 1) text.Append($"{inner}rel material:binding = </Materials/{worn[0]}>\n");
                for (int s = 0; worn.Length > 1 && s < worn.Length; s++)
                    text.Append($"\n{inner}def GeomSubset \"slot{s}\"\n{inner}{{\n{inner}    uniform token familyName = \"materialBind\"\n" +
                                $"{inner}    rel material:binding = </Materials/{worn[s]}>\n{inner}}}\n");
                for (int c = 0; c < _nodes.Count; c++)
                    if (_nodes[c].parent == name) Prim(c, inner);
                text.Append($"{indent}}}\n");
            }
            for (int i = 0; i < _nodes.Count; i++)
                if (_nodes[i].parent == null) Prim(i, "");
            List<string> materials = _nodes.SelectMany(n => n.materials).Distinct().ToList();
            if (materials.Count > 0)
            {
                text.Append("\ndef Scope \"Materials\"\n{\n");
                foreach (string material in materials)
                {
                    text.Append($"    def Material \"{material}\"\n    {{\n        def Shader \"PreviewSurface\"\n        {{\n");
                    text.Append("            uniform token info:id = \"UsdPreviewSurface\"\n");
                    if (_emissions.TryGetValue(material, out (Color factor, float strength) e))
                        text.Append($"            color3f inputs:emissiveColor = ({F(e.factor.r * e.strength)}, {F(e.factor.g * e.strength)}, {F(e.factor.b * e.strength)})\n");
                    text.Append("        }\n    }\n");
                }
                text.Append("}\n");
            }
            text.Append($"\ndef Xform \"{PersistedStrings.Carrier}\"\n{{\n");
            foreach (KeyValuePair<string, object> record in _records)
                text.Append($"    custom string userProperties:{record.Key} = \"{((string)record.Value).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")}\"\n");
            text.Append("}\n");

            var entries = new List<(string name, byte[] bytes)> { ("layer.usda", Encoding.UTF8.GetBytes(text.ToString())) };
            foreach (var (name, bytes, extras) in _files)
            {
                if (extras != null && extras.ContainsKey("scale"))
                    throw new InvalidOperationException($"'{name}' is a picture with a scale: a GLB's form alone");
                entries.Add((name, bytes));
            }
            return Stored(entries);
        }

        // A ZIP of entries, each stored whole, its data 64-byte aligned (the USDZ format's rule) by its extra field's padding.
        static byte[] Stored(List<(string name, byte[] bytes)> entries)
        {
            var file = new MemoryStream();
            var w = new BinaryWriter(file);
            var central = new List<(byte[] name, uint crc, uint size, uint offset)>();
            foreach (var (name, bytes) in entries)
            {
                byte[] named = Encoding.UTF8.GetBytes(name);
                long offset = file.Position;
                int pad = (int)((64 - (offset + 34 + named.Length) % 64) % 64);
                uint crc = Crc(bytes);
                w.Write(0x04034b50u);
                w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0x21);  // version, flags, stored, time, date
                w.Write(crc); w.Write((uint)bytes.Length); w.Write((uint)bytes.Length);
                w.Write((ushort)named.Length); w.Write((ushort)(4 + pad));
                w.Write(named);
                w.Write((ushort)0x1986); w.Write((ushort)pad); w.Write(new byte[pad]);
                w.Write(bytes);
                central.Add((named, crc, (uint)bytes.Length, (uint)offset));
            }
            long start = file.Position;
            foreach (var (named, crc, size, offset) in central)
            {
                w.Write(0x02014b50u);
                w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0x21);
                w.Write(crc); w.Write(size); w.Write(size);
                w.Write((ushort)named.Length); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
                w.Write(0u); w.Write(offset);
                w.Write(named);
            }
            long length = file.Position - start;
            w.Write(0x06054b50u);
            w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)central.Count); w.Write((ushort)central.Count);
            w.Write((uint)length); w.Write((uint)start); w.Write((ushort)0);
            w.Flush();
            return file.ToArray();
        }

        // The ZIP format's CRC-32 of bytes.
        static uint Crc(byte[] bytes)
        {
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in bytes)
            {
                crc ^= b;
                for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return ~crc;
        }

        /// <summary>
        /// Write it at <paramref name="assetPath"/> (its folder made where missing) as its extension says -- a GLB, or a USDZ
        /// (<see cref="WriteUsdz"/>) -- and import it by that format's stand-in; the model.
        /// </summary>
        public GameObject Import(string assetPath)
            => assetPath.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase) ? UsdzStandIn.Import(assetPath, WriteUsdz()) : Import(assetPath, Write());

        /// <summary>Write the GLB <paramref name="glb"/> (this builder's, or another writer's) at <paramref name="assetPath"/> (its
        /// folder made where missing) and import it by the stand-in; the model.</summary>
        public static GameObject Import(string assetPath, byte[] glb)
        {
            string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            System.IO.File.WriteAllBytes(assetPath, glb);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(assetPath) is GlbStandIn)) AssetDatabase.SetImporterOverride<GlbStandIn>(assetPath);
            return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        }
    }
}
