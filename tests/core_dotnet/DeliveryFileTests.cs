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

        // An FBX media object that only refers to a file another embeds: no Content.
        static FbxNode Reference(string kind, long id, string name)
            => new FbxNode(kind, id, name + "\0\x01" + kind, "Clip")
                .Add(new FbxNode("Properties70").Add("P", "RelPath", "KString", "XRefUrl", "", name))
                .Add(new FbxNode("RelativeFilename", name));

        [Test]
        public void Two_fbx_objects_whose_files_join_one_name_hold_neither_their_bytes_alike_or_not()
        {
            DeliveryFile file = DeliveryFile.Read(Fbx(Model(10, "data_export", ("audio", Audio)),
                                                      Media("Audio", 11, "hum.wav", Hum), Media("Audio", 12, "sounds/HUM.wav", Hum),
                                                      Media("Audio", 13, "click.wav", Click), Media("Audio", 14, "Click.WAV", Hum),
                                                      Media("Audio", 15, "click.wav", Click),
                                                      Media("Audio", 16, "kept.wav", Click), Reference("Audio", 17, "kept.wav")));
            Assert.That(file.Bytes("hum.wav"), Is.Null, "two files of one name, their bytes alike");
            Assert.That(file.Bytes("click.wav"), Is.Null, "three, their bytes not alike");
            Assert.That(file.Files, Is.EqualTo(new[] { "kept.wav" }), "an object that only refers to a file holds none");
            Assert.That(file.Bytes("kept.wav"), Is.EqualTo(Click));
            Assert.That(file.Tied, Is.EqualTo(new[] { "hum.wav", "click.wav" }), "each tie once, as its first file spells it");
        }

        [Test]
        public void Two_glb_views_that_join_one_name_hold_neither()
        {
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 15}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"hum.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"sounds/Hum.WAV\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 10, \"byteLength\": 5, \"name\": \"click.wav\"}]}",
                Click, Click, Click));
            Assert.That(file.Bytes("hum.wav"), Is.Null);
            Assert.That(file.Files, Is.EqualTo(new[] { "click.wav" }));
        }

        [Test]
        public void A_glb_view_of_no_bytes_still_ties_its_name()
        {
            // Every reader counts every named view (pythontk's GlbMedia.views, the browser viewer), its length aside.
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 10}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"hum.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 0, \"name\": \"HUM.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"click.wav\"}]}",
                Click, Click));
            Assert.That(file.Bytes("hum.wav"), Is.Null);
            Assert.That(file.Files, Is.EqualTo(new[] { "click.wav" }));
            Assert.That(file.Tied, Is.EqualTo(new[] { "hum.wav" }), "named, so a reader can say it");
        }

        [Test]
        public void A_carriers_name_is_the_last_segment_of_its_path_as_the_guide_says()
        {
            // The guide: "A node's name is the last '|' segment of what names it", its namespace then aside for a module's.
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"scenes\": [{\"nodes\": [0, 1]}], \"nodes\": [" +
                "{\"name\": \"Grp|NS:data_export1\", \"extras\": {\"lightmaps\": \"module\", \"shadows\": \"module\"}}, " +
                "{\"name\": \"Module|data_export\", \"extras\": {\"lightmaps\": \"own\", \"handoff\": \"note\"}}]}"));
            Assert.That(file.Record("lightmaps"), Is.EqualTo("own"), "the scene's own carrier wins");
            Assert.That(file.Record("shadows"), Is.EqualTo("module"), "a module's where the scene's states none");
            Assert.That(file.Record("handoff"), Is.EqualTo("note"), "the scene's own note");
            Assert.That(file.AtRoot("own"), Is.True);
            Assert.That(DeliveryFile.IsSceneCarrier("|Module|data_export", true), Is.True);
            Assert.That(DeliveryFile.IsSceneCarrier("Module|NS:data_export", true), Is.False, "a namespace is a module's");
            Assert.That(DeliveryFile.IsCarrier("Module|NS:data_export.001"), Is.True);
            Assert.That(DeliveryFile.IsCarrier("NS:data_export|Mesh"), Is.False, "a node under a carrier");
        }

        [Test]
        public void A_glb_view_in_another_buffer_still_ties_its_name_though_its_bytes_are_out_of_reach()
        {
            // Every reader counts every view (the browser viewer, pythontk's GlbMedia.views): a tie in theirs is one here.
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 10}, {\"byteLength\": 10, \"uri\": \"more.bin\"}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"hum.wav\"}, " +
                "{\"buffer\": 1, \"byteLength\": 5, \"name\": \"Hum.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"click.wav\"}, " +
                "{\"buffer\": 1, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"far.wav\"}]}",
                Click, Click));
            Assert.That(file.Bytes("hum.wav"), Is.Null);
            Assert.That(file.Bytes("far.wav"), Is.Null, "a view outside the GLB's own binary chunk is read by no engine reader");
            Assert.That(file.Files, Is.EqualTo(new[] { "click.wav" }));
            Assert.That(file.Tied, Is.EqualTo(new[] { "hum.wav" }), "one view out of reach is no tie");
        }

        [Test]
        public void A_media_name_joins_lower_cased_as_the_format_guide_folds_it()
        {
            // The Kelvin sign lower-cases to 'k' (str.lower, toLowerCase), which no upper-casing compare joins.
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 5}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"\u212Aey.wav\"}]}", Click));
            Assert.That(file.Bytes("KEY.wav"), Is.EqualTo(Click));
            Assert.That(file.Bytes("audio/key.wav"), Is.EqualTo(Click), "by file name, a folder aside");
        }

        [Test]
        public void A_media_name_lower_cases_a_dotted_capital_i_and_a_final_sigma_as_python_and_javascript_do()
        {
            // str.lower and toLowerCase: U+0130 is "i" and U+0307; a capital sigma ending a word is the final sigma, U+03C2.
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"buffers\": [{\"byteLength\": 10}], \"bufferViews\": [" +
                "{\"buffer\": 0, \"byteLength\": 5, \"name\": \"İ.wav\"}, " +
                "{\"buffer\": 0, \"byteOffset\": 5, \"byteLength\": 5, \"name\": \"A\u03A3_1.wav\"}]}", Click, Click));
            Assert.That(file.Bytes("i̇.wav"), Is.EqualTo(Click));
            Assert.That(file.Bytes("i.wav"), Is.Null);
            Assert.That(file.Bytes("a\u03C2_1.wav"), Is.EqualTo(Click));
            Assert.That(file.Bytes("a\u03C3_1.wav"), Is.Null);
        }

        [Test]
        public void An_fbx_media_files_name_is_a_videos_relative_filename_or_an_audios_relpath_alone()
        {
            FbxNode Paths(string path, string relPath)
            {
                var rows = new FbxNode("Properties70");
                if (path != null) rows.Add("P", "Path", "KString", "XRefUrl", "", path);
                if (relPath != null) rows.Add("P", "RelPath", "KString", "XRefUrl", "", relPath);
                return rows;
            }
            DeliveryFile file = DeliveryFile.Read(Fbx(Model(10, "data_export", ("audio", Audio)),
                new FbxNode("Video", 11L, "Room\0\x01Video", "Clip").Add(Paths("C:\\src\\path.png", "relpath.png"))
                    .Add(new FbxNode("Filename", "C:\\src\\filename.png")).Add(new FbxNode("RelativeFilename", "maps\\Room.png"))
                    .Add(new FbxNode("Content", Click)),
                new FbxNode("Video", 12L, "Floor.png\0\x01Video", "Clip").Add(Paths("C:\\src\\floor.png", "floor.png"))
                    .Add(new FbxNode("Filename", "C:\\src\\floor.png")).Add(new FbxNode("Content", Click)),
                new FbxNode("Audio", 13L, "Hum\0\x01Audio", "Clip").Add(Paths("C:\\src\\path.wav", "sounds/hum.wav"))
                    .Add(new FbxNode("RelativeFilename", "relative.wav")).Add(new FbxNode("Content", Hum)),
                new FbxNode("Audio", 14L, "lone.wav\0\x01Audio", "Clip").Add(Paths("C:\\src\\lone.wav", null))
                    .Add(new FbxNode("Content", Click))));
            Assert.That(file.Files, Is.EquivalentTo(new[] { "Room.png", "hum.wav" }),
                        "a Video's RelativeFilename, an Audio's RelPath; never Path, Filename or the object's own name");
            Assert.That(file.Bytes("hum.wav"), Is.EqualTo(Hum));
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
        public void A_glb_names_each_glowing_material_that_states_an_emission_strength()
        {
            const string Strength = "\"extensions\": {\"KHR_materials_emissive_strength\": {\"emissiveStrength\": ";
            DeliveryFile file = DeliveryFile.Read(GlbBinary.Write(
                "{\"nodes\": [], \"materials\": [" +
                "{\"name\": \"Paint\", \"emissiveFactor\": [1, 0.5, 0], " + Strength + "2}}}, " +
                "{\"name\": \"Plain\", \"emissiveFactor\": [0.25, 0.25, 0.25]}, " +
                "{\"name\": \"Dark\", " + Strength + "5}}}, " +
                "{\"name\": \"Even\", \"emissiveFactor\": [1, 1, 1], " + Strength + "1}}}]}"));
            Assert.That(file.EmissionStrengths.Select(s => s.material), Is.EqualTo(new[] { "Paint" }),
                        "a strength of 1, none stated, or a black factor states nothing past the factor");
            Assert.That(file.EmissionStrengths[0].factor, Is.EqualTo(new[] { 1.0, 0.5, 0.0 }));
            Assert.That(file.EmissionStrengths[0].strength, Is.EqualTo(2.0));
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
