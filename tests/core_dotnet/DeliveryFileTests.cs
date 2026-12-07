using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using M3trik.Unitytk.Testing;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>
    /// One reader over a delivery's own bytes (<see cref="DeliveryFile"/>): the same records and the same
    /// files whether it is an FBX, a GLB or a USDZ, by the one carrier precedence; a file it cannot read is
    /// said, never half read.
    /// </summary>
    public class DeliveryFileTests
    {
        const string Audio = "{\"version\": 3, \"cues\": [{\"clip\": \"It's \\\"A\\\"\", \"sound\": \"hum.wav\"}]}";
        static readonly byte[] Hum = Enumerable.Range(0, 70000).Select(i => (byte)(i * 7)).ToArray();
        static readonly byte[] Click = { 1, 2, 3, 0, 255 };

        static FbxNode Model(long id, string name, params (string key, string value)[] rows)
        {
            var properties = new FbxNode("Properties70");
            foreach (var row in rows) properties.Add("P", row.key, "KString", "", "U", row.value);
            return new FbxNode("Model", id, name + "\0\x01Model", "Null").Add(properties);
        }

        static FbxNode Media(string kind, long id, string name, byte[] content)
            => new FbxNode(kind, id, name + "\0\x01" + kind, "Clip")
                .Add(new FbxNode("Properties70").Add("P", "Path", "KString", "XRefUrl", "", "C:\\src\\" + name)
                                                .Add("P", "RelPath", "KString", "XRefUrl", "", name))
                .Add(new FbxNode("Content", content));

        static byte[] Fbx(params FbxNode[] objects) => Fbx(new[] { (10L, 0L) }, objects);

        static byte[] Fbx((long child, long parent)[] wired, params FbxNode[] objects)
        {
            var all = new FbxNode("Objects");
            foreach (FbxNode node in objects) all.Add(node);
            var links = new FbxNode("Connections");
            foreach (var (child, parent) in wired) links.Add("C", "OO", child, parent);
            return FbxBinary.Write(new List<FbxNode> { new FbxNode("FileId", FbxBinary.FileId), all, links });
        }

        static byte[] Usdz(params (string name, byte[] bytes)[] entries)
        {
            using var stream = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
                foreach (var (name, bytes) in entries)
                    using (Stream entry = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.NoCompression).Open())
                        entry.Write(bytes, 0, bytes.Length);
            return stream.ToArray();
        }

        static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        static IEnumerable<TestCaseData> Formats()
        {
            yield return new TestCaseData(Fbx(Model(10, "data_export", ("audio", Audio), ("rendering", "{}")),
                                              Media("Audio", 11, "hum.wav", Hum), Media("Audio", 12, "click.wav", Click),
                                              Media("Audio", 13, "hum.wav", new byte[0]))).SetName("{m}(fbx)");
            string extras = "{\"audio\": " + Json.Write(Audio) + ", \"rendering\": \"{}\"}";
            yield return new TestCaseData(GlbBinary.Write(
                "{\"asset\": {\"version\": \"2.0\"}, \"scenes\": [{\"nodes\": [0]}], \"nodes\": [{\"name\": \"RootNode\", \"children\": [1]}, " +
                "{\"name\": \"data_export\", \"extras\": " + extras + "}], \"buffers\": [{\"byteLength\": " + (Hum.Length + Click.Length) + "}], " +
                "\"bufferViews\": [{\"buffer\": 0, \"byteLength\": " + Hum.Length + ", \"name\": \"hum.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": " + Hum.Length + ", \"byteLength\": " + Click.Length + ", \"name\": \"click.wav\"}]}",
                Hum, Click)).SetName("{m}(glb)");
            string layer = "#usda 1.0\n(\n    customLayerData = {\n        string handoff = \"{ a } def Xform \\\"data_export\\\"\"\n    }\n" +
                           "    defaultPrim = \"Course\"\n    subLayers = [\n        @./Course.usdc@\n    ]\n)\n\nover \"Course\"\n{\n" +
                           "    def Xform \"data_export\"\n    {\n        custom string userProperties:audio = '" +
                           Audio.Replace("\\", "\\\\").Replace("'", "\\'") + "'\n" +
                           "        custom string userProperties:rendering = \"\"\"{}\"\"\"\n    }\n}\n";
            yield return new TestCaseData(Usdz(("Course.usda", Encoding.UTF8.GetBytes(layer)), ("Course.usdc", new byte[] { 9 }),
                                               ("audio/hum.wav", Hum), ("audio/click.wav", Click))).SetName("{m}(usdz)");
        }

        [TestCaseSource(nameof(Formats))]
        public void Every_format_gives_the_same_records_and_files(byte[] bytes)
        {
            DeliveryFile file = DeliveryFile.Read(bytes);
            Assert.That(file.Record("audio"), Is.EqualTo(Audio));
            Assert.That(file.Record("rendering"), Is.EqualTo("{}"));
            Assert.That(file.Record("shadows"), Is.Null);
            Assert.That(file.Files, Does.Contain("hum.wav").And.Contain("click.wav"));
            Assert.That(file.Bytes("hum.wav"), Is.EqualTo(Hum));
            Assert.That(file.Bytes("CLICK.wav"), Is.EqualTo(Click), "by name, ignoring case");
            Assert.That(file.Bytes("gone.wav"), Is.Null);
        }

        [TestCaseSource(nameof(Formats))]
        public void A_path_reads_as_the_bytes_do(byte[] bytes)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, bytes);
                DeliveryFile file = DeliveryFile.Read(path);
                Assert.That(file.Record("audio"), Is.EqualTo(Audio));
                Assert.That(file.Bytes("hum.wav"), Is.EqualTo(Hum));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void The_scenes_own_carrier_wins_over_a_modules_whatever_the_order()
        {
            byte[] bytes = Fbx(new[] { (10L, 0L), (11L, 20L), (20L, 0L), (12L, 0L) },
                               Model(11, "data_export", ("audio", "grouped"), ("lods", "grouped"), ("handoff", "a module's")),
                               Model(12, "NS:data_export", ("audio", "referenced"), ("shadows", "referenced")),
                               Model(20, "Module"),
                               Model(10, "data_export", ("audio", "own")),
                               Model(30, "artist", ("rendering", "no record")));
            DeliveryFile file = DeliveryFile.Read(bytes);
            Assert.That(file.Record("audio"), Is.EqualTo("own"));
            Assert.That(file.Record("lods"), Is.EqualTo("grouped"), "a module's, where the scene's states none");
            Assert.That(file.Record("shadows"), Is.EqualTo("referenced"));
            Assert.That(file.Record("handoff"), Is.Null, "a module's note never describes the file");
            Assert.That(file.Record("rendering"), Is.Null, "a node that is no carrier holds no record");
            Assert.That(file.AtRoot("own"), Is.True);
            Assert.That(file.AtRoot("grouped"), Is.False);
        }

        [Test]
        public void A_glb_reads_its_scenes_own_carrier_and_a_record_stated_as_an_object()
        {
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"scenes\": [{\"nodes\": [2, 0]}], \"nodes\": [{\"name\": \"data_export\", \"extras\": {\"audio\": {\"version\": 3}}}, " +
                "{\"name\": \"data_export\", \"extras\": {\"audio\": \"module\", \"lods\": \"module\"}}, {\"name\": \"Module\", \"children\": [1]}]}"));
            Assert.That(Json.Parse(file.Record("audio"), false), Is.EqualTo(new Dictionary<string, object> { ["version"] = 3.0 }));
            Assert.That(file.Record("lods"), Is.EqualTo("module"));
        }

        [Test]
        public void A_glb_says_which_of_its_files_are_a_picture_of_an_hdr_map()
        {
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 10}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"Room_Lightmap.exr\", \"extras\": {\"mimeType\": \"image/png\", \"scale\": 1.5}}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"Probe.exr\", \"extras\": {\"mimeType\": \"image/x-exr\"}}]}",
                Click, Click));
            Assert.That(file.IsPicture("room_lightmap.exr", out string mediaType, out double scale), Is.True);
            Assert.That((mediaType, scale), Is.EqualTo(("image/png", 1.5)));
            Assert.That(file.IsPicture("Probe.exr", out _, out _), Is.False, "its own bytes");
            Assert.That(file.IsPicture("gone.exr", out _, out _), Is.False);
            Assert.That(file.IsPicture(null, out _, out _), Is.False);
        }

        [Test]
        public void A_usd_string_reads_every_escape_its_writer_makes()
        {
            string layer = "#usda 1.0\n# def Xform \"data_export\" { }\ndef Xform \"data_export\" (\n    doc = \"\"\"a } \" b\"\"\"\n)\n{\n" +
                           "    custom string userProperties:a = \"tab\\tline\\nquote\\\"back\\\\slash\\x41\"\n" +
                           "    custom string userProperties:b = '''two\nlines'''\n" +
                           "    custom string other = \"no record\"\n    def Scope \"under\"\n    {\n        custom string userProperties:c = \"another prim's\"\n    }\n}\n";
            DeliveryFile file = DeliveryFile.Read(Usdz(("a.usda", Encoding.UTF8.GetBytes(layer))));
            Assert.That(file.Record("a"), Is.EqualTo("tab\tline\nquote\"back\\slashA"));
            Assert.That(file.Record("b"), Is.EqualTo("two\nlines"));
            Assert.That(file.Record("other"), Is.Null);
            Assert.That(file.Record("c"), Is.Null);
        }

        [Test]
        public void A_file_that_is_no_delivery_is_refused_by_name()
        {
            Assert.That(() => DeliveryFile.Read(Encoding.ASCII.GetBytes("; FBX 7.4.0 project file\n")),
                        Throws.InstanceOf<FormatException>().With.Message.Contains("binary FBX"));
            byte[] cut = Formats().First().Arguments[0] as byte[];
            Assert.That(() => DeliveryFile.Read(cut.Take(60000).ToArray()), Throws.InstanceOf<FormatException>());
            Assert.That(() => DeliveryFile.Read(Usdz(("a.usdc", new byte[] { 1 }))),
                        Throws.InstanceOf<FormatException>().With.Message.Contains("root layer"));
        }

        [Test]
        public void A_file_cut_short_after_its_objects_still_carries_its_records()
        {
            byte[] whole = Fbx(Model(10, "data_export", ("audio", Audio)));
            int links = Encoding.ASCII.GetString(whole).IndexOf("Connections", StringComparison.Ordinal);
            DeliveryFile file = DeliveryFile.Read(whole.Take(links + 14).ToArray());
            Assert.That(file.Record("audio"), Is.EqualTo(Audio));
            Assert.That(file.AtRoot(Audio), Is.True);
        }
    }
}
