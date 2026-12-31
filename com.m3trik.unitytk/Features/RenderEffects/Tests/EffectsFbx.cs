using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// A delivery as a DCC writes one for its render effects, as an ASCII FBX 7.4, which Unity's importer reads as it
    /// reads a binary one: its objects, the <c>data_export</c> carrier holding the record, and two takes, TakeA on 0-1 s
    /// and TakeB on 1-2 s of the timeline, whose effects the record alone states:
    /// <list type="bullet">
    /// <item><c>box</c> (<c>boxMat</c>): opacity 1 to 0 in TakeA, 0 to 1 in TakeB.</item>
    /// <item><c>crowd</c>, a group of <c>kidA</c> and <c>kidB</c> (<c>kidMat</c>): visibility stepped off half way through
    /// TakeA and on half way through TakeB, the node's own FBX Visibility keyed alike.</item>
    /// <item><c>glow</c> (<c>glowMat</c>): highlight 0 to 1, then 1 to 0.</item>
    /// <item><c>twoslot</c> (<c>slotA</c>, <c>slotB</c>): opacity 1 to 0.5, then 0.5 to 1.</item>
    /// <item><c>hull</c> (<c>hullMat_signal</c>, <c>hullMat</c>): <c>hullMat_signal</c>'s emission weight 0 to 1, then 1 to 0.</item>
    /// </list>
    /// </summary>
    internal static class EffectsFbx
    {
        const long Second = 46186158000L;  // FBX time units in a second
        const int Constant = 2;  // KeyAttrFlags: held to the next key (0x02, not 0x102: 'next')

        /// <summary>A record of <paramref name="curves"/> (<see cref="Curve"/>), its tracks and materials as given.</summary>
        public static string Stated(string[] curves, string tracks = "", string materials = "")
            => "{\"version\": 4, \"tracks\": [" + tracks + "], \"materials\": [" + materials + "], \"curves\": [" + string.Join(", ", curves) + "]}";

        /// <summary>A curve as the record states one: its keys in seconds from its take's start, held where <paramref name="step"/>, else
        /// straight; a node's channel by <paramref name="id"/> too (its name by default, the id every node of the file carries).</summary>
        public static string Curve(string clip, string target, string channel, bool step, params (float time, float value)[] keys)
            => CurveOf(clip, target, channel == "emission" || channel.StartsWith("tint") ? null : target, channel, step, keys);

        static string CurveOf(string clip, string target, string id, string channel, bool step, params (float time, float value)[] keys)
            => $"{{\"clip\": \"{clip}\", \"target\": \"{target}\", " + (id == null ? "" : $"\"target_id\": \"{id}\", ") + $"\"channel\": \"{channel}\", \"keys\": [" +
               string.Join(", ", System.Array.ConvertAll(keys, k => $"[{F(k.time)}, {F(k.value)}, \"{(step ? "step" : "linear")}\"]")) + "]}";

        /// <summary>The record the file's carrier holds by default: every channel above.</summary>
        public static readonly string Record = Stated(new[]
        {
            Curve("TakeA", "box", "opacity", false, (0f, 1f), (1f, 0f)),
            Curve("TakeA", "crowd", "visibility", true, (0f, 1f), (0.5f, 0f), (1f, 0f)),
            Curve("TakeA", "glow", "highlight", false, (0f, 0f), (1f, 1f)),
            Curve("TakeA", "twoslot", "opacity", false, (0f, 1f), (1f, 0.5f)),
            Curve("TakeA", "hullMat_signal", "emission", false, (0f, 0f), (1f, 1f)),
            Curve("TakeB", "box", "opacity", false, (0f, 0f), (1f, 1f)),
            Curve("TakeB", "crowd", "visibility", true, (0f, 0f), (0.5f, 1f), (1f, 1f)),
            Curve("TakeB", "glow", "highlight", false, (0f, 1f), (1f, 0f)),
            Curve("TakeB", "twoslot", "opacity", false, (0f, 0.5f), (1f, 1f)),
            Curve("TakeB", "hullMat_signal", "emission", false, (0f, 1f), (1f, 0f)),
        }, "{\"node\": \"glow\", \"node_id\": \"glow\", \"highlight_color\": [1.0, 0.5, 0.0], \"highlight_color_dim\": [0.0, 0.0, 0.0]}",
           "{\"material\": \"hullMat_signal\", \"emission_color\": [1.0, 0.5, 0.25], \"emission_strength\": 2.0}");

        /// <summary>
        /// A record as a delivery of a namespaced asset states it (<see cref="Write"/> with <c>ns: "ns:"</c>): <c>box</c>
        /// and <c>hullMat_signal</c> named with their namespace.
        /// </summary>
        public static readonly string NamespacedRecord = Stated(new[]
        {
            Curve("TakeA", "ns:box", "opacity", false, (0f, 1f), (1f, 0f)),
            Curve("TakeA", "ns:hullMat_signal", "emission", false, (0f, 0f), (1f, 1f)),
        }, "", "{\"material\": \"ns:hullMat_signal\", \"emission_strength\": 2.0}");

        sealed class Writer
        {
            public readonly StringBuilder objects = new StringBuilder();
            public readonly StringBuilder links = new StringBuilder();
            public int models, geometries, materials, stacks, layers, nodes, curves;
        }

        /// <summary>The file, its carrier holding <see cref="Record"/>.</summary>
        public static string Write() => Write(Record);

        /// <summary>
        /// The file, its carrier holding <paramref name="record"/> (none when null); <paramref name="ns"/> (<c>"ns:"</c>)
        /// names <c>box</c>, <c>hull</c> and their materials as a namespaced asset's.
        /// </summary>
        public static string Write(string record, string ns = "")
        {
            var w = new Writer();
            Mesh(w, 1000, ns + "box", 0, ns + "boxMat");
            Null(w, 2000, "crowd", 0, extra: "\t\t\tP: \"Visibility\", \"Visibility\", \"\", \"A\",1\n");
            Mesh(w, 2001, "kidA", 2000, "kidMat");
            Mesh(w, 2002, "kidB", 2000, new string[] { null });
            w.links.Append("\tC: \"OO\",2201,2002\n");  // kidB shares kidA's material
            Mesh(w, 3000, "glow", 0, "glowMat");
            Mesh(w, 4000, "twoslot", 0, "slotA", "slotB");
            Mesh(w, 5000, ns + "hull", 0, ns + "hullMat_signal", ns + "hullMat");
            Carrier(w, record);
            Take(w, 0, "TakeA", 0f, 1f, (2000L, new[] { (0f, 1f), (0.5f, 0f), (1f, 0f) }));
            Take(w, 1, "TakeB", 1f, 2f, (2000L, new[] { (1f, 0f), (1.5f, 1f), (2f, 1f) }));
            return Document(w, ("TakeA", 0f, 1f), ("TakeB", 1f, 2f));
        }

        const string LedSettings = "{\"material\": \"lensMat_led\", \"emission_color\": [1.0, 1.0, 1.0], \"emission_strength\": 3.0, " +
                                   "\"tint\": [1.0, 1.0, 1.0], \"states\": [{\"name\": \"off\", \"tint\": [1.0, 1.0, 1.0], \"weight\": 0.0}, " +
                                   "{\"name\": \"green\", \"tint\": [0.0, 1.0, 0.0], \"weight\": 1.0}]}";

        /// <summary>
        /// An indicator light's record: <c>lensMat_led</c>, white at strength 3, its two named states, and in TakeA off
        /// (weight 0, tint white) until 0.5 s, then green (weight 1, tint 0 1 0), each key held to the next.
        /// </summary>
        public static readonly string StatesRecord = Stated(new[]
        {
            Curve("TakeA", "lensMat_led", "emission", true, (0f, 0f), (0.5f, 1f), (1f, 1f)),
            Curve("TakeA", "lensMat_led", "tint_r", true, (0f, 1f), (0.5f, 0f), (1f, 0f)),
            Curve("TakeA", "lensMat_led", "tint_g", true, (0f, 1f), (1f, 1f)),
            Curve("TakeA", "lensMat_led", "tint_b", true, (0f, 1f), (0.5f, 0f), (1f, 0f)),
        }, "", LedSettings);

        /// <summary>The same with no curve: an indicator a game switches, keyed nowhere.</summary>
        public static readonly string StatesAloneRecord = Stated(new string[0], "", LedSettings);

        /// <summary>An indicator light: <c>lens</c> (<c>lensMat_led</c>) and the carrier beside it, in one take (TakeA, 0-1 s).</summary>
        public static string WriteStates(string record)
        {
            var w = new Writer();
            Mesh(w, 1000, "lens", 0, "lensMat_led");
            Carrier(w, record);
            Take(w, 0, "TakeA", 0f, 1f);
            return Document(w, ("TakeA", 0f, 1f));
        }

        /// <summary>
        /// A file whose one top-level node is <c>lamp</c> (<c>lampMat</c>), the carrier under it, in one take (TakeA, 0-1 s):
        /// opacity 1 to 0, and visibility stepped off at 0.5 s with the node's own FBX Visibility keyed alike.
        /// </summary>
        public static string WriteSingle()
        {
            var w = new Writer();
            Mesh(w, 1000, "lamp", 0, "lampMat");
            Carrier(w, Stated(new[]
            {
                Curve("TakeA", "lamp", "opacity", false, (0f, 1f), (1f, 0f)),
                Curve("TakeA", "lamp", "visibility", true, (0f, 1f), (0.5f, 0f), (1f, 0f)),
            }), 1000);
            Take(w, 0, "TakeA", 0f, 1f, (1000L, new[] { (0f, 1f), (0.5f, 0f), (1f, 0f) }));
            return Document(w, ("TakeA", 0f, 1f));
        }

        /// <summary>
        /// A file of two nodes that carry one id, <c>a:box</c> and its copy <c>b:box</c>, in one take (TakeA, 0-1 s) that
        /// fades the object of that id, and one no node carries.
        /// </summary>
        public static string WriteCopies()
        {
            var w = new Writer();
            Mesh(w, 1000, "a:box", 0, "aMat");
            Model(w, 2000, "b:box", "Mesh", 0, "", "a:box");
            w.links.Append("\tC: \"OO\",1100,2000\n\tC: \"OO\",1200,2000\n");  // the copy shares the mesh and its material
            Carrier(w, Stated(new[]
            {
                Curve("TakeA", "a:box", "opacity", false, (0f, 1f), (1f, 0f)),
                CurveOf("TakeA", "b:box", "gone", "opacity", false, (0f, 1f), (1f, 0f)),
            }));
            Take(w, 0, "TakeA", 0f, 1f);
            return Document(w, ("TakeA", 0f, 1f));
        }

        // The file around what the writer holds: header, settings, definitions, objects, links and takes.
        static string Document(Writer w, params (string name, float start, float stop)[] takes)
        {
            var info = new StringBuilder();
            foreach (var (name, start, stop) in takes) info.Append(TakeInfo(name, start, stop));
            float end = takes[takes.Length - 1].stop;
            int total = w.models + w.geometries + w.materials + w.stacks + w.layers + w.nodes + w.curves + 1;
            return "; FBX 7.4.0 project file\n" +
                   "FBXHeaderExtension:  {\n\tFBXHeaderVersion: 1003\n\tFBXVersion: 7400\n\tCreator: \"unitytk tests\"\n}\n" +
                   "GlobalSettings:  {\n\tVersion: 1000\n\tProperties70:  {\n" +
                   "\t\tP: \"UpAxis\", \"int\", \"Integer\", \"\",1\n\t\tP: \"UpAxisSign\", \"int\", \"Integer\", \"\",1\n" +
                   "\t\tP: \"FrontAxis\", \"int\", \"Integer\", \"\",2\n\t\tP: \"FrontAxisSign\", \"int\", \"Integer\", \"\",1\n" +
                   "\t\tP: \"CoordAxis\", \"int\", \"Integer\", \"\",0\n\t\tP: \"CoordAxisSign\", \"int\", \"Integer\", \"\",1\n" +
                   "\t\tP: \"UnitScaleFactor\", \"double\", \"Number\", \"\",1\n" +
                   "\t\tP: \"TimeMode\", \"enum\", \"\", \"\",6\n" +
                   $"\t\tP: \"TimeSpanStart\", \"KTime\", \"Time\", \"\",0\n\t\tP: \"TimeSpanStop\", \"KTime\", \"Time\", \"\",{Ticks(end)}\n" +
                   "\t}\n}\n" +
                   $"Definitions:  {{\n\tVersion: 100\n\tCount: {total}\n" +
                   "\tObjectType: \"GlobalSettings\" {\n\t\tCount: 1\n\t}\n" +
                   $"\tObjectType: \"Model\" {{\n\t\tCount: {w.models}\n\t}}\n" +
                   $"\tObjectType: \"Geometry\" {{\n\t\tCount: {w.geometries}\n\t}}\n" +
                   $"\tObjectType: \"Material\" {{\n\t\tCount: {w.materials}\n\t}}\n" +
                   $"\tObjectType: \"AnimationStack\" {{\n\t\tCount: {w.stacks}\n\t}}\n" +
                   $"\tObjectType: \"AnimationLayer\" {{\n\t\tCount: {w.layers}\n\t}}\n" +
                   $"\tObjectType: \"AnimationCurveNode\" {{\n\t\tCount: {w.nodes}\n\t}}\n" +
                   $"\tObjectType: \"AnimationCurve\" {{\n\t\tCount: {w.curves}\n\t}}\n}}\n" +
                   "Objects:  {\n" + w.objects + "}\n" +
                   "Connections:  {\n" + w.links + "}\n" +
                   $"Takes:  {{\n\tCurrent: \"{takes[0].name}\"\n" + info + "}\n";
        }

        static string F(float v) => v.ToString(CultureInfo.InvariantCulture);

        static string Ticks(float seconds) => ((long)System.Math.Round((double)seconds * Second)).ToString(CultureInfo.InvariantCulture);

        // A node, carrying as its id its own name unless another is given.
        static void Model(Writer w, long id, string name, string kind, long parent, string properties, string carries = null)
        {
            w.models++;
            properties += $"\t\t\tP: \"data_export_id\", \"KString\", \"\", \"U\", \"{carries ?? name}\"\n";
            w.objects.Append($"\tModel: {id}, \"Model::{name}\", \"{kind}\" {{\n\t\tVersion: 232\n\t\tProperties70:  {{\n{properties}\t\t}}\n" +
                             "\t\tShading: T\n\t\tCulling: \"CullingOff\"\n\t}\n");
            w.links.Append($"\tC: \"OO\",{id},{parent}\n");
        }

        static void Null(Writer w, long id, string name, long parent, string extra = "") => Model(w, id, name, "Null", parent, extra);

        static void Carrier(Writer w, string record, long parent = 0)
            => Null(w, 9000, "data_export", parent, extra: record == null ? "" :
                    $"\t\t\tP: \"render_effects\", \"KString\", \"\", \"U\", \"{record.Replace("\"", "&quot;")}\"\n");

        // One quad per material, side by side, the node at its own place along X.
        static void Mesh(Writer w, long id, string name, long parent, params string[] materials)
        {
            int quads = System.Math.Max(1, materials.Length);
            float x = (id / 1000) * 300f;
            Model(w, id, name, "Mesh", parent, $"\t\t\tP: \"Lcl Translation\", \"Lcl Translation\", \"\", \"A\",{F(x)},0,0\n");
            var vertices = new List<string>();
            var indices = new List<string>();
            var normals = new List<string>();
            var perPolygon = new List<string>();
            float[] corners = { 0, 0, 1, 0, 1, 1, 0, 1 };
            for (int q = 0; q < quads; q++)
            {
                for (int c = 0; c < 4; c++)
                {
                    vertices.Add(F((q * 1.5f + corners[c * 2]) * 100f));
                    vertices.Add(F(corners[c * 2 + 1] * 100f));
                    vertices.Add("0");
                    int v = q * 4 + c;
                    indices.Add((c == 3 ? -(v + 1) : v).ToString(CultureInfo.InvariantCulture));
                    normals.Add("0,0,1");
                }
                perPolygon.Add(q.ToString(CultureInfo.InvariantCulture));
            }
            long geometry = id + 100;
            w.geometries++;
            w.objects.Append(
                $"\tGeometry: {geometry}, \"Geometry::{name}\", \"Mesh\" {{\n" +
                $"\t\tVertices: *{vertices.Count} {{\n\t\t\ta: {string.Join(",", vertices)}\n\t\t}}\n" +
                $"\t\tPolygonVertexIndex: *{indices.Count} {{\n\t\t\ta: {string.Join(",", indices)}\n\t\t}}\n" +
                "\t\tGeometryVersion: 124\n" +
                "\t\tLayerElementNormal: 0 {\n\t\t\tVersion: 102\n\t\t\tName: \"\"\n" +
                "\t\t\tMappingInformationType: \"ByPolygonVertex\"\n\t\t\tReferenceInformationType: \"Direct\"\n" +
                $"\t\t\tNormals: *{normals.Count * 3} {{\n\t\t\t\ta: {string.Join(",", normals)}\n\t\t\t}}\n\t\t}}\n" +
                "\t\tLayerElementMaterial: 0 {\n\t\t\tVersion: 101\n\t\t\tName: \"\"\n" +
                "\t\t\tMappingInformationType: \"ByPolygon\"\n\t\t\tReferenceInformationType: \"IndexToDirect\"\n" +
                $"\t\t\tMaterials: *{perPolygon.Count} {{\n\t\t\t\ta: {string.Join(",", perPolygon)}\n\t\t\t}}\n\t\t}}\n" +
                "\t\tLayer: 0 {\n\t\t\tVersion: 100\n" +
                "\t\t\tLayerElement:  {\n\t\t\t\tType: \"LayerElementNormal\"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n" +
                "\t\t\tLayerElement:  {\n\t\t\t\tType: \"LayerElementMaterial\"\n\t\t\t\tTypedIndex: 0\n\t\t\t}\n\t\t}\n\t}\n");
            w.links.Append($"\tC: \"OO\",{geometry},{id}\n");
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                long material = id + 200 + i;
                w.materials++;
                w.objects.Append($"\tMaterial: {material}, \"Material::{materials[i]}\", \"\" {{\n\t\tVersion: 102\n" +
                                 "\t\tShadingModel: \"phong\"\n\t\tMultiLayer: 0\n\t\tProperties70:  {\n" +
                                 $"\t\t\tP: \"DiffuseColor\", \"Color\", \"\", \"A\",{F(0.2f + 0.3f * i)},{F(0.8f - 0.3f * i)},0.4\n" +
                                 "\t\t}\n\t}\n");
                w.links.Append($"\tC: \"OO\",{material},{id}\n");
            }
        }

        // A take: its stack and layer, the node Visibility curves given, each key held to the next, and one that holds the
        // carrier still over the whole of it, which a take whose effects only the record states has instead of motion.
        static void Take(Writer w, int index, string name, float start, float stop, params (long model, (float t, float v)[] keys)[] shown)
        {
            var curves = new List<(long model, string property, string node, string channel, (float t, float v)[] keys)>
            {
                (9000L, "Lcl Translation", "T", "X", new[] { (start, 0f), (stop, 0f) }),
            };
            foreach (var (model, keys) in shown) curves.Add((model, "Visibility", "Visibility", "Visibility", keys));
            long stack = 100000 * (index + 1), layer = stack + 1;
            w.stacks++;
            w.layers++;
            w.objects.Append($"\tAnimationStack: {stack}, \"AnimStack::{name}\", \"\" {{\n\t\tProperties70:  {{\n" +
                             $"\t\t\tP: \"LocalStart\", \"KTime\", \"Time\", \"\",{Ticks(start)}\n" +
                             $"\t\t\tP: \"LocalStop\", \"KTime\", \"Time\", \"\",{Ticks(stop)}\n" +
                             $"\t\t\tP: \"ReferenceStart\", \"KTime\", \"Time\", \"\",{Ticks(start)}\n" +
                             $"\t\t\tP: \"ReferenceStop\", \"KTime\", \"Time\", \"\",{Ticks(stop)}\n\t\t}}\n\t}}\n");
            w.objects.Append($"\tAnimationLayer: {layer}, \"AnimLayer::BaseLayer\", \"\" {{\n\t}}\n");
            w.links.Append($"\tC: \"OO\",{layer},{stack}\n");
            for (int c = 0; c < curves.Count; c++)
            {
                var (model, property, node, channel, keys) = curves[c];
                long curveNode = stack + 10 + c * 10, curve = curveNode + 1;
                w.nodes++;
                w.curves++;
                string first = F(keys[0].v);
                string defaults = channel == "X"
                    ? $"\t\t\tP: \"d|X\", \"Number\", \"\", \"A\",{first}\n\t\t\tP: \"d|Y\", \"Number\", \"\", \"A\",0\n\t\t\tP: \"d|Z\", \"Number\", \"\", \"A\",0\n"
                    : $"\t\t\tP: \"d|{channel}\", \"Visibility\", \"\", \"A\",{first}\n";
                w.objects.Append($"\tAnimationCurveNode: {curveNode}, \"AnimCurveNode::{node}\", \"\" {{\n\t\tProperties70:  {{\n" +
                                 defaults + "\t\t}\n\t}\n");
                var times = new List<string>();
                var values = new List<string>();
                foreach (var (t, v) in keys)
                {
                    times.Add(Ticks(t));
                    values.Add(F(v));
                }
                w.objects.Append($"\tAnimationCurve: {curve}, \"AnimCurve::\", \"\" {{\n\t\tDefault: {first}\n\t\tKeyVer: 4009\n" +
                                 $"\t\tKeyTime: *{times.Count} {{\n\t\t\ta: {string.Join(",", times)}\n\t\t}}\n" +
                                 $"\t\tKeyValueFloat: *{values.Count} {{\n\t\t\ta: {string.Join(",", values)}\n\t\t}}\n" +
                                 $"\t\tKeyAttrFlags: *1 {{\n\t\t\ta: {Constant}\n\t\t}}\n" +
                                 "\t\tKeyAttrDataFloat: *4 {\n\t\t\ta: 0,0,218434821,0\n\t\t}\n" +
                                 $"\t\tKeyAttrRefCount: *1 {{\n\t\t\ta: {keys.Length}\n\t\t}}\n\t}}\n");
                w.links.Append($"\tC: \"OO\",{curveNode},{layer}\n\tC: \"OP\",{curveNode},{model}, \"{property}\"\n" +
                               $"\tC: \"OP\",{curve},{curveNode}, \"d|{channel}\"\n");
            }
        }

        static string TakeInfo(string name, float start, float stop)
            => $"\tTake: \"{name}\" {{\n\t\tFileName: \"{name}.tak\"\n" +
               $"\t\tLocalTime: {Ticks(start)},{Ticks(stop)}\n\t\tReferenceTime: {Ticks(start)},{Ticks(stop)}\n\t}}\n";
    }
}
