using System.Linq;
using M3trik.Unitytk.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Looks.Tests
{
    /// <summary>A delivery's rendering record read into its model's look.</summary>
    public class LooksImporterTests
    {
        GameObject _root;

        [SetUp]
        public void SetUp() => _root = new GameObject("delivery");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        // The rendering record stating the sections of the JSON object sections.
        static string Record(string sections) => "{\"version\": " + RenderingRecord.CurrentVersion + ", " + sections.TrimStart('{');

        [Test]
        public void The_records_renderer_is_the_models_look_and_a_setting_left_out_takes_the_policys()
        {
            SceneLook look = LooksImporter.Assemble(_root, Record("{\"renderer\": {\"toneMapping\": \"Linear\", \"toneMappingExposure\": 0.8}}"),
                                                    "Assets/delivery.fbx", new PureRecordSource());
            Assert.That(look, Is.SameAs(_root.GetComponent<SceneLook>()));
            Assert.That((look.toneMapping, look.exposure), Is.EqualTo((LookCurve.Linear, 0.8f)));

            Object.DestroyImmediate(look);
            look = LooksImporter.Assemble(_root, Record("{\"renderer\": {}}"), "Assets/delivery.fbx", new PureRecordSource());
            Assert.That((look.toneMapping, look.exposure),
                        Is.EqualTo((RenderingPolicy.Renderer.ToneMappingDefault, RenderingPolicy.Renderer.ToneMappingExposureDefault)));
        }

        [Test]
        public void A_delivery_with_no_rendering_record_gives_no_look()
        {
            // A file written before the record (its lighting in its note alone) is read as stating none.
            Assert.That(LooksImporter.Assemble(_root, null, "Assets/delivery.fbx", new PureRecordSource()), Is.Null);
            Assert.That(_root.GetComponent<SceneLook>(), Is.Null);
        }

        [Test]
        public void Each_section_the_policy_names_is_read_off_a_record_stating_it()
        {
            string[] sections = typeof(RenderingPolicy).GetNestedTypes()
                .Select(type => (string)type.GetField("Section").GetRawConstantValue()).ToArray();
            Assert.That(sections, Is.Not.Empty);
            string json = Record("{" + string.Join(", ", sections.Select(s => "\"" + s + "\": {\"probe\": 0.5}")) + "}");
            RenderingRecord.Shape.Payload record = RenderingRecord.Read(json, "Assets/delivery.fbx", out string refusal);
            Assert.That(refusal, Is.Null);
            foreach (string section in sections)
                Assert.That(RenderingRecord.Number(record, section, "probe", 0f), Is.EqualTo(0.5f), section);
            Assert.That(RenderingRecord.States(record, "version"), Is.False);
            Assert.That(RenderingRecord.States(record, "unnamed"), Is.False);
        }

        [Test]
        public void A_tone_mapping_it_does_not_show_is_said_once_a_version_however_often_it_imports()
        {
            // An FBX holding media imports twice, its extraction's reimport the second time: that said it again.
            string path = $"Assets/delivery_{System.Guid.NewGuid():N}.fbx";
            var heard = new System.Collections.Generic.List<string>();
            void Hear(string text, string stack, LogType type)
            {
                if (type == LogType.Warning && text.Contains(path)) heard.Add(text);
            }
            Application.logMessageReceived += Hear;
            try
            {
                for (int import = 0; import < 2; import++)
                    Assert.That(LooksImporter.Assemble(_root, Record("{\"renderer\": {\"toneMapping\": \"neutral\"}}"), path, new PureRecordSource()),
                                Is.Null);
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
            Assert.That(heard, Has.Exactly(1).Matches<string>(t => t.Contains("'neutral' is not one unitytk shows")), string.Join(" | ", heard));
        }

        [Test]
        public void A_record_stating_no_renderer_gives_no_look()
        {
            Assert.That(LooksImporter.Assemble(_root, Record("{\"environment\": {\"intensity\": 1.0}}"), "Assets/delivery.fbx", new PureRecordSource()),
                        Is.Null);
            Assert.That(_root.GetComponent<SceneLook>(), Is.Null);
        }
    }
}
