using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Entry = LightmapRecord.Shape.Entry;
using Payload = LightmapRecord.Shape.Payload;

namespace M3trik.Unitytk.Lightmaps
{
    /// <summary>
    /// What a delivery's <c>lightmaps</c> record comes to on its model: the maps, each renderer they light with its map
    /// and rect, where its probe stands, and what it could not bind. Read off the model and the files there, nothing
    /// written: the import of an FBX (<see cref="LightmapsImporter"/>) and the action on a placed model
    /// (<see cref="LightmapsActions.Attach"/>) each put it on a set, and say its problems, their own way.
    /// </summary>
    internal sealed class DeliveredLightmaps
    {
        /// <summary>The maps the project holds, each once.</summary>
        internal readonly List<LightmapSet.Map> maps = new List<LightmapSet.Map>();

        /// <summary>Each renderer a map lights.</summary>
        internal readonly List<LightmapSet.Receiver> receivers = new List<LightmapSet.Receiver>();

        readonly List<string> _tied = new List<string>(), _missing = new List<string>(), _unencoded = new List<string>(),
                              _noUv2 = new List<string>();
        readonly int _objects, _absent;

        /// <summary>
        /// Bind <paramref name="record"/> to the renderers under <paramref name="root"/> and to its maps in
        /// <paramref name="folders"/>, each file it reads named to <paramref name="dependsOn"/>.
        /// </summary>
        internal DeliveredLightmaps(Transform root, Payload record, string[] folders, Action<string> dependsOn = null)
        {
            _objects = record.objects.Count;
            RecordNames.Match<Transform>[] matches = Receivers(root, record.objects.ConvertAll(e => new RecordNames.Entry(e.name, e.hierarchy)));
            for (int i = 0; i < matches.Length; i++)
            {
                Entry entry = record.objects[i];
                RecordNames.Match<Transform> match = matches[i];
                if (match.Outcome == RecordNames.Outcome.Ambiguous)
                {
                    _tied.Add(RecordNamesLog.Message($"lightmaps: '{entry.name}'", match.Outcome, match.Candidates, "it is left unbound"));
                    continue;
                }
                if (match.Outcome == RecordNames.Outcome.Absent)
                {
                    _absent++;
                    continue;
                }
                Renderer receiver = match.Item.GetComponent<Renderer>();
                if (!HasLightmapUvs(receiver))
                {
                    _noUv2.Add(entry.name);
                    continue;
                }
                string path = MediaFiles.Nearest(folders, entry.map);
                Texture2D map = path != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
                if (map == null)
                {
                    if (!_missing.Contains(entry.map)) _missing.Add(entry.map);
                    continue;
                }
                dependsOn?.Invoke(path);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.Lightmap
                    && !_unencoded.Contains(path))
                    _unencoded.Add(path);
                int index = maps.FindIndex(m => m.color == map);
                if (index < 0)
                {
                    maps.Add(new LightmapSet.Map { color = map });
                    index = maps.Count - 1;
                }
                receivers.Add(new LightmapSet.Receiver { renderer = receiver, map = index, scaleOffset = Rect(entry.scaleOffset) });
            }
        }

        /// <summary>
        /// The files of <paramref name="record"/> Unity reads, each once, its maps then its probe's panorama, and each noted
        /// for its first import (<see cref="LightmapsTextureRoles"/>) as the model at <paramref name="assetPath"/>'s.
        /// </summary>
        internal static List<string> Wanted(Payload record, string assetPath)
        {
            List<string> wanted = record.objects.Select(e => e.map).Distinct().ToList();
            foreach (string map in wanted) LightmapsTextureRoles.Note(map, LightmapsTextureRoles.Role.Lightmap, assetPath);
            if (record.probe == null) return wanted;
            LightmapsTextureRoles.Note(record.probe.map, LightmapsTextureRoles.Role.Panorama, assetPath);
            wanted.Add(record.probe.map);
            return wanted;
        }

        /// <summary>What of the record is not bound, or reads wrong, in a project of <paramref name="space"/>: each with its code.</summary>
        internal IEnumerable<(string code, string message)> Problems(ColorSpace space)
        {
            foreach (string tied in _tied) yield return (LightmapsActions.UnboundCode, tied);
            if (_noUv2.Count > 0)
                yield return (LightmapsActions.UnboundCode,
                              $"lightmaps: {Counted.Of(_noUv2.Count, "object")} {(_noUv2.Count == 1 ? "has" : "have")} no second UV set (uv2), which a " +
                              $"lightmap is read through, and are left unbound: {string.Join(", ", _noUv2)}. " +
                              "Export with the lightmap UVs as the second set.");
            if (_missing.Count > 0)
                yield return (LightmapsActions.UnboundCode,
                              $"lightmaps: {Counted.Of(_missing.Count, "map")} the record names {(_missing.Count == 1 ? "is" : "are")} not among the " +
                              $"model's extracted media: {string.Join(", ", _missing)}; their objects are left unbound. Embed each map as an EXR " +
                              "or a PNG (a GLB's HDR map as a PNG or JPEG picture named as the map, '.exr'), and export the file again.");
            if (_unencoded.Count > 0)
                yield return (LightmapsActions.MisreadCode,
                              $"lightmaps: {Counted.Of(_unencoded.Count, "map")} {(_unencoded.Count == 1 ? "is" : "are")} not imported as lightmaps, so Unity " +
                              $"does not encode them for the project's lightmap encoding: {string.Join(", ", _unencoded)}. " +
                              "Set each one's Texture Type to Lightmap in its import settings.");
            if (space != ColorSpace.Linear)
                yield return (LightmapsActions.MisreadCode,
                              "lightmaps: the project's color space is Gamma, and the maps are linear: they " +
                              "read wrong. Switch to Linear (Project Settings > Player > Other Settings).");
        }

        /// <summary>What is bound, in a line: on <paramref name="root"/>, with the probe made of <paramref name="probe"/> (null: none).</summary>
        internal string Bound(string root, string probe)
            => $"lightmaps: a Lightmap Set on '{root}' binds {receivers.Count} of " +
               $"{Counted.Of(_objects, "object")} to {Counted.Of(maps.Count, "map")}" +
               (_absent > 0 ? $" ({_absent} not in this file)" : "") +
               (probe != null ? $", with the reflection probe '{probe}'." : ".");

        /// <summary>Where a record's probe stands under its model's root, at a scale of 1.</summary>
        internal struct ProbePlace
        {
            /// <summary>The capture point, and the turn its box is square to, in the root's space.</summary>
            internal Vector3 position;
            internal Quaternion rotation;

            /// <summary>The middle of its box, from the capture point, and the box's size.</summary>
            internal Vector3 center, size;

            /// <summary>Whether its reflection is projected onto the box: the room it was captured in. False: an open scene's, distant.</summary>
            internal bool boxed;
        }

        /// <summary>
        /// Where <paramref name="record"/>'s probe stands under <paramref name="model"/>'s root: the capture point and the
        /// record's box (an open scene's reaches the model's bounds), its meters and axes landed as <paramref name="frame"/>'s
        /// import lands the meshes (<see cref="GltfFrame"/>). False, with <paramref name="why"/>, where the record cannot place it.
        /// </summary>
        /// <param name="model">The model as its importer left it, no placed instance: a file whose up axis is not Unity's can
        /// come in with a turned root (Unity's USD importer, measured), and a record's places are the stood model's.</param>
        internal static bool Place(Transform model, Payload record, GltfFrame frame, out ProbePlace place, out string why)
        {
            place = default;
            why = null;
            var probe = record.probe;
            if (!Point(probe.position, frame, out Vector3 at))
            {
                why = "the record's probe has no finite position";
                return false;
            }
            Bounds box;
            place.boxed = probe.box != null;
            if (place.boxed)
            {
                if (!Point(probe.box.min, frame, out Vector3 a) || !Point(probe.box.max, frame, out Vector3 b))
                {
                    why = "the probe's box has a corner that is no finite point";
                    return false;
                }
                box = new Bounds(a, Vector3.zero);
                box.Encapsulate(b);
            }
            else if (!SceneBounds.TryOfMeshes(model, out box))
                box = new Bounds(at, Vector3.one * 10f);  // nothing to light: Unity's default reach
            place.position = model.InverseTransformPoint(at);
            place.rotation = Quaternion.Inverse(model.rotation);
            place.center = box.center - at;
            place.size = box.size;
            return true;
        }

        /// <summary>
        /// The native probe at <paramref name="place"/> reading <paramref name="cube"/>, on a new child of
        /// <paramref name="root"/> (<see cref="LightmapsImporter.ProbeName"/>), given to <paramref name="set"/>: custom, projected
        /// onto the room it was captured in; its box kept on the set, whose bind sizes it by the instance's scale.
        /// </summary>
        internal static GameObject Put(Transform root, LightmapSet set, ProbePlace place, Cubemap cube)
        {
            var go = new GameObject(LightmapsImporter.ProbeName);
            go.transform.SetParent(root, false);
            go.transform.localPosition = place.position;
            go.transform.localRotation = place.rotation;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Custom;
            rp.customBakedTexture = cube;
            rp.hdr = true;
            rp.intensity = 1f;
            rp.importance = 1;
            rp.blendDistance = 0f;
            rp.boxProjection = place.boxed;
            rp.center = set.probeCenter = place.center;
            rp.size = set.probeSize = place.size;
            set.probe = rp;
            return go;
        }

        /// <summary>Whether <paramref name="probe"/> is one <see cref="Put"/> made under <paramref name="root"/>, never a person's own.</summary>
        internal static bool Made(Transform root, ReflectionProbe probe)
            => probe != null && probe.transform.parent == root && probe.name == LightmapsImporter.ProbeName;

        /// <summary>Whether <paramref name="set"/>'s probe reads <paramref name="cube"/> and stands at <paramref name="place"/>.</summary>
        internal static bool Stands(LightmapSet set, ProbePlace place, Cubemap cube)
            => set.probe != null && set.probe.customBakedTexture == cube && set.probe.boxProjection == place.boxed
               && set.probe.transform.localPosition == place.position && set.probe.transform.localRotation == place.rotation
               && set.probeCenter == place.center && set.probeSize == place.size;

        /// <summary>
        /// Which renderer under <paramref name="root"/> (inactive ones included) each of
        /// <paramref name="entries"/> lights, as ONE assignment by the one rule every reader
        /// of a record follows (<see cref="RecordNames"/>: exact name, then leaf; the entry's
        /// hierarchy against where each renderer sits; a tie never guessed): each bound
        /// match's <c>Item</c> is the renderer's transform. One per entry, in order.
        /// </summary>
        internal static RecordNames.Match<Transform>[] Receivers(Transform root, IList<RecordNames.Entry> entries)
        {
            var receivers = new List<Transform>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) receivers.Add(r.transform);
            return RecordNames.Resolve(receivers, entries, t => t.name, t => t.parent, root);
        }

        /// <summary>Whether <paramref name="r"/>'s mesh carries a second UV set (or it has no mesh to ask).</summary>
        static bool HasLightmapUvs(Renderer r)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            else if (r.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
            return mesh == null || mesh.HasVertexAttribute(VertexAttribute.TexCoord1);
        }

        // The shape requires four numbers (LightmapRecord: Wire.Nums(..., 4)).
        static Vector4 Rect(double[] so) => new Vector4((float)so[0], (float)so[1], (float)so[2], (float)so[3]);

        // A record point (glTF's axes, meters) as frame's import lands it; false for no finite point.
        static bool Point(double[] xyz, GltfFrame frame, out Vector3 point)
        {
            point = default;
            if (xyz == null || xyz.Length != 3) return false;
            double[] p = frame.Point(xyz);
            for (int i = 0; i < 3; i++)
            {
                if (double.IsNaN(p[i]) || double.IsInfinity(p[i])) return false;
                point[i] = (float)frame.Meters(p[i]);
            }
            return true;
        }
    }
}
