using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Core;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// A GLB as a DCC delivers one: nodes, each with a material or none, a clip per take, the records its carrier holds
    /// and the files it embeds. <see cref="Import"/> has the stand-in importer (<see cref="GlbStandIn"/>) make it a model.
    /// </summary>
    public sealed class GlbDelivery
    {
        readonly List<(string name, string[] materials)> _nodes = new List<(string, string[])>();
        readonly List<(string name, float seconds)> _takes = new List<(string, float)>();
        readonly Dictionary<string, object> _records = new Dictionary<string, object>();
        readonly List<(string name, byte[] bytes, Dictionary<string, object> extras)> _files = new List<(string, byte[], Dictionary<string, object>)>();

        /// <summary>A node at the file's root, a mesh with a slot per material where there are any; this delivery.</summary>
        public GlbDelivery Node(string name, params string[] materials)
        {
            _nodes.Add((name, materials));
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

        /// <summary>A file it embeds, its bytes the file's own or, with a <paramref name="scale"/>, an 8-bit picture of it; this delivery.</summary>
        public GlbDelivery File(string name, byte[] bytes, string mediaType = null, double scale = 0)
        {
            Dictionary<string, object> extras = mediaType == null ? null : new Dictionary<string, object> { ["mimeType"] = mediaType };
            if (scale > 0) extras["scale"] = scale;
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
            foreach (var (name, worn) in _nodes)
            {
                Dictionary<string, object> node = Named(name);
                if (worn.Length > 0)
                {
                    node["mesh"] = (long)meshes.Count;
                    meshes.Add(new Dictionary<string, object>
                    {
                        ["primitives"] = worn.Select(m => (object)new Dictionary<string, object> { ["material"] = (long)materials.IndexOf(m) }).ToList(),
                    });
                }
                nodes.Add(node);
            }
            Dictionary<string, object> carrier = Named(PersistedStrings.Carrier);
            carrier["extras"] = _records;
            nodes.Add(carrier);
            var views = new List<object>();
            long at = 0;
            foreach (var (name, bytes, extras) in _files)
            {
                Dictionary<string, object> view = Named(name);
                view["buffer"] = 0L;
                view["byteOffset"] = at;
                view["byteLength"] = (long)bytes.Length;
                if (extras != null) view["extras"] = extras;
                views.Add(view);
                at += bytes.Length;
            }
            return GlbBinary.Write(Json.Write(new Dictionary<string, object>
            {
                ["asset"] = new Dictionary<string, object> { ["version"] = "2.0" },
                ["scenes"] = new List<object> { new Dictionary<string, object> { ["nodes"] = nodes.Select((n, i) => (object)(long)i).ToList() } },
                ["nodes"] = nodes,
                ["meshes"] = meshes,
                ["materials"] = materials.Select(m => (object)Named(m)).ToList(),
                ["animations"] = _takes.Select(t =>
                {
                    Dictionary<string, object> take = Named(t.name);
                    take["extras"] = new Dictionary<string, object> { ["seconds"] = (double)t.seconds };
                    return (object)take;
                }).ToList(),
                ["buffers"] = new List<object> { new Dictionary<string, object> { ["byteLength"] = at } },
                ["bufferViews"] = views,
            }), _files.Select(f => f.bytes).ToArray());
        }

        /// <summary>Write it at <paramref name="assetPath"/> (its folder made where missing) and import it by the stand-in; the model.</summary>
        public GameObject Import(string assetPath)
        {
            string folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            System.IO.File.WriteAllBytes(assetPath, Write());
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(assetPath) is GlbStandIn)) AssetDatabase.SetImporterOverride<GlbStandIn>(assetPath);
            return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        }
    }
}
