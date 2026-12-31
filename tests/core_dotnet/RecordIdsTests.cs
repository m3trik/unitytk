using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Models.Tests;
using M3trik.Unitytk.Testing;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>
    /// Which objects an id of a record is (<see cref="RecordIds{T}"/>), held to pythontk's reference
    /// (<c>RecordIds.find</c>) by its golden cases (<c>ptk.Conformance.cases("record_ids")</c>); and those of a model
    /// another importer made of a file, which hands none of its properties on (<see cref="DeliveryFile.Objects{T}"/>).
    /// </summary>
    public class RecordIdsTests
    {
        sealed class Node
        {
            public Node(string name, Node parent = null)
            {
                Name = name;
                Parent = parent;
            }

            public string Name { get; }
            public Node Parent { get; }
        }

        [Test]
        public void Every_golden_case_finds_what_the_reference_does()
        {
            IDictionary<string, object> doc = Conformance.Cases("record_ids", 5, "{\"count\": 96}");
            var cases = ((IList<object>)doc["cases"]).Cast<IDictionary<string, object>>().ToList();
            Assert.That(cases, Is.Not.Empty, "the reference generated no case");
            foreach (var c in cases)
            {
                var given = (IDictionary<string, object>)c["input"];
                var all = new List<Node>();
                var held = new List<(Node, string)>();
                foreach (IDictionary<string, object> row in (IList<object>)given["objects"])
                {
                    all.Add(new Node(all.Count.ToString(), row["parent"] == null ? null : all[(int)(double)row["parent"]]));
                    held.Add((all[all.Count - 1], (string)row["id"]));
                }
                var ids = new RecordIds<Node>(held, n => n.Parent);
                List<List<int>> found = ((IList<object>)given["asks"]).Cast<IDictionary<string, object>>()
                    .Select(ask => ids.Find(ask["id"] as string, ask["beside"] == null ? null : all[(int)(double)ask["beside"]])
                                      .Select(n => all.IndexOf(n)).ToList()).ToList();
                Assert.That(found, Is.EqualTo(((IList<object>)c["expected"]).Select(e => ((IList<object>)e).Select(i => (int)(double)i).ToList())),
                            (string)c["name"]);
            }
        }

        // Two rooms with a lamp each, one more at the top, and a crate each of two referenced modules calls the same: as a
        // converter puts one node over all of them (glb), or nothing does (glb_top).
        static IEnumerable<TestCaseData> Files()
        {
            const string Id = "\"data_export_id\"";
            FbxNode Model(long id, string name, string held) => new FbxNode("Model", id, name + "\0\x01Model", "Null")
                .Add(new FbxNode("Properties70").Add("P", "data_export_id", "KString", "", "U", held));
            var objects = new FbxNode("Objects").Add(Model(1, "data_export", "aa")).Add(Model(2, "roomA", "")).Add(Model(3, "lamp", "aa.1"))
                .Add(Model(4, "roomB", "")).Add(Model(5, "lamp", "aa.2")).Add(Model(6, "lamp", "aa.3")).Add(Model(7, "a:crate", "aa.4")).Add(Model(8, "b:crate", "aa.5"));
            var links = new FbxNode("Connections");
            foreach (var (child, parent) in new[] { (1L, 0L), (2L, 0L), (3L, 2L), (4L, 0L), (5L, 4L), (6L, 0L), (7L, 4L), (8L, 4L) }) links.Add("C", "OO", child, parent);
            yield return new TestCaseData(FbxBinary.Write(new List<FbxNode> { new FbxNode("FileId", FbxBinary.FileId), objects, links })).SetName("{m}(fbx)");
            foreach (string scene in new[] { "[0, 1, 3, 5]", "[8]" })
                yield return new TestCaseData(GlbBinary.Write(
                    "{\"scenes\": [{\"nodes\": " + scene + "}], \"nodes\": [{\"name\": \"data_export\", \"extras\": {" + Id + ": \"aa\"}}, " +
                    "{\"name\": \"roomA\", \"children\": [2]}, {\"name\": \"lamp\", \"extras\": {" + Id + ": \"aa.1\"}}, " +
                    "{\"name\": \"roomB\", \"children\": [4, 6, 7]}, {\"name\": \"lamp\", \"extras\": {" + Id + ": \"aa.2\"}}, " +
                    "{\"name\": \"lamp\", \"extras\": {" + Id + ": \"aa.3\"}}, {\"name\": \"a:crate\", \"extras\": {" + Id + ": \"aa.4\"}}, " +
                    "{\"name\": \"b:crate\", \"extras\": {" + Id + ": \"aa.5\"}}" +
                    (scene == "[8]" ? ", {\"name\": \"RootNode\", \"children\": [0, 1, 3, 5]}" : "") + "]}")).SetName(scene == "[8]" ? "{m}(glb)" : "{m}(glb_top)");
            string Prim(string name, string held, string under = "")
                => $"def Xform \"{name}\"\n{{\n custom string userProperties:data_export_id = \"{held}\"\n{under}}}\n";
            // A skeleton's joints are no prims: it holds a table of theirs.
            string layer = "#usda 1.0\n(\n defaultPrim = \"Course\"\n)\ndef Xform \"Course\"\n{\n" + Prim("data_export", "aa") +
                           "def Xform \"roomA\"\n{\n" + Prim("lamp", "aa.1") + "}\n" +
                           "def Skeleton \"roomB\"\n{\n custom string userProperties:data_export_joints = \"\"\"{\"aa.2\": \"lamp\", " +
                           "\"aa.4\": \"a:crate\", \"aa.5\": \"b:crate\", \"aa.6\": 3}\"\"\"\n}\n" + Prim("lamp", "aa.3") + "}\n";
            yield return new TestCaseData(UsdzBinary(layer)).SetName("{m}(usdz)");
        }

        static byte[] UsdzBinary(string layer)
        {
            using var stream = new System.IO.MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
            using (System.IO.Stream entry = zip.CreateEntry("a.usda", System.IO.Compression.CompressionLevel.NoCompression).Open())
                entry.Write(Encoding.UTF8.GetBytes(layer));
            return stream.ToArray();
        }

        static RecordIds<Node> Objects(byte[] file, IEnumerable<Node> nodes)
            => new RecordIds<Node>(DeliveryFile.Read(file).Objects(nodes, n => n.Name, n => n.Parent), n => n.Parent);

        // The model an importer makes of those: a root it names as the file, or a person as the placed model, in a scene of
        // theirs or not, and over the file's own the file's one node or none.
        static Dictionary<string, Node> Model(string root, bool kept = false)
        {
            Node top = new Node(root, new Node("scene")), over = kept ? new Node("RootNode", top) : top;
            Node a = new Node("roomA", over), b = new Node("roomB", over);
            var model = new Dictionary<string, Node> { ["root"] = top, ["roomA"] = a, ["roomB"] = b };
            if (kept) model["over"] = over;
            model["aa"] = new Node("data_export", over);
            model["aa.1"] = new Node("lamp", a);
            model["aa.2"] = new Node("lamp", b);
            model["aa.3"] = new Node("lamp", over);
            model["aa.4"] = new Node("a:crate", b);
            model["aa.5"] = new Node("b:crate", b);
            return model;
        }

        [TestCaseSource(nameof(Files))]
        public void Another_importers_model_has_each_id_where_the_files_object_stands(byte[] bytes)
        {
            foreach (var model in new[] { Model("Room"), Model("Room (1)"), Model("Room", kept: true), Model("lamp") })
            {
                RecordIds<Node> ids = Objects(bytes, model.Values);
                foreach (string id in new[] { "aa", "aa.1", "aa.2", "aa.3", "aa.4", "aa.5" })
                    Assert.That(ids.Find(id), Is.EqualTo(new[] { model[id] }), $"{id} of '{model["root"].Name}'");
                Assert.That(ids.Find("aa.6").Concat(ids.Find("aa.9")), Is.Empty, "a joint with no path; an id the file does not hold");
            }
        }

        [TestCaseSource(nameof(Files))]
        public void An_object_the_model_has_no_more_is_none_and_no_other_of_its_name_loses_its_id(byte[] bytes)
        {
            foreach (string gone in new[] { "aa.1", "aa.2", "aa.3" })
            {
                var model = Model("Room");
                RecordIds<Node> ids = Objects(bytes, model.Where(n => n.Key != gone).Select(n => n.Value));
                foreach (string id in new[] { "aa.1", "aa.2", "aa.3" })
                    Assert.That(ids.Find(id), Is.EqualTo(id == gone ? new Node[0] : new[] { model[id] }), $"{id}, {gone} gone");
            }
        }

        [Test]
        public void The_one_object_that_carries_an_id_is_told_from_its_namesakes()
        {
            // One lamp of three is baked: the file gives the others no id, so none of them is said to be another's.
            byte[] Glb(string where) => GlbBinary.Write(
                "{\"nodes\": [{\"name\": \"RootNode\", \"children\": [1, 2, 4, 6]}, {\"name\": \"data_export\", \"extras\": {\"lightmaps\": \"{}\"}}, " +
                "{\"name\": \"roomA\", \"children\": [3]}, " + Lamp("roomA") + ", {\"name\": \"roomB\", \"children\": [5]}, " + Lamp("roomB") + ", " + Lamp("") + "]}");
            string baked = null;
            string Lamp(string where) => "{\"name\": \"lamp\"" + (where == baked ? ", \"extras\": {\"data_export_id\": \"aa.1\"}" : "") + "}";
            foreach (var (where, id) in new[] { ("roomA", "aa.1"), ("roomB", "aa.2"), ("", "aa.3") })
            {
                baked = where;
                var model = Model("Room");
                Assert.That(Objects(Glb(where), model.Values).Find("aa.1"), Is.EqualTo(new[] { model[id] }), $"the lamp of '{where}'");
                if (where != "") Assert.That(Objects(Glb(where), model.Values.Where(n => n != model[id])).Find("aa.1"), Is.Empty, "gone: no other is it");
            }
        }

        [Test]
        public void The_files_one_object_is_the_models_root()
        {
            // An importer names the root of a file's one tree as the file.
            byte[] file = UsdzBinary("#usda 1.0\n(\n defaultPrim = \"lamp\"\n)\ndef Xform \"lamp\"\n{\n custom string userProperties:data_export_id = \"aa.1\"\n" +
                                     "def Xform \"lamp\"\n{\n custom string userProperties:data_export_id = \"aa.2\"\n}\n}\n");
            Node root = new Node("Room"), under = new Node("lamp", root);
            RecordIds<Node> ids = Objects(file, new[] { root, under });
            Assert.That((ids.Find("aa.1").Single(), ids.Find("aa.2").Single()), Is.EqualTo((root, under)));
        }

        [Test]
        public void Two_objects_of_a_file_that_come_to_one_of_the_model_are_neither()
        {
            // The importer gave the second of two a name of its own: nothing says which the first is any more.
            byte[] file = GlbBinary.Write("{\"nodes\": [{\"name\": \"lamp\", \"extras\": {\"data_export_id\": \"aa.1\"}}, " +
                                          "{\"name\": \"lamp\", \"extras\": {\"data_export_id\": \"aa.2\"}}, {\"name\": \"crate\", \"extras\": {\"data_export_id\": \"aa.3\"}}]}");
            var root = new Node("Room");
            var nodes = new[] { root, new Node("lamp", root), new Node("lamp 1", root), new Node("crate", root) };
            RecordIds<Node> ids = Objects(file, nodes);
            Assert.That(ids.Find("aa.1").Concat(ids.Find("aa.2")), Is.Empty);
            Assert.That(ids.Find("aa.3"), Is.EqualTo(new[] { nodes[3] }));
        }
    }
}
