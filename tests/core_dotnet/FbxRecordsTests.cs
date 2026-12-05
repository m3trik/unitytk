using System.Collections.Generic;
using System.IO;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>
    /// The unit a binary FBX's header states (<see cref="FbxRecords.TryFileUnit"/>), what an
    /// import's frame reads with Convert Units off: a meter file and an inch file land their
    /// records at their own unit, and a header that cannot be read is said to be.
    /// </summary>
    public class FbxRecordsTests
    {
        readonly List<string> _written = new List<string>();

        [TearDown]
        public void Remove()
        {
            foreach (string path in _written) File.Delete(path);
            _written.Clear();
        }

        string Write(byte[] bytes)
        {
            string path = Path.GetTempFileName();
            _written.Add(path);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        string Binary(double? unitScaleFactor)
        {
            var settings = new FbxNode("Properties70").Add("P", "UpAxis", "int", "Integer", "", 1);
            if (unitScaleFactor.HasValue)
                settings.Add("P", "UnitScaleFactor", "double", "Number", "", unitScaleFactor.Value);
            var root = new List<FbxNode>
            {
                new FbxNode("FileId", FbxBinary.FileId),
                new FbxNode("GlobalSettings").Add("Version", 1000).Add(settings),
                new FbxNode("Objects").Add(new FbxNode("Model", 1L, "Model::cube", "Mesh")),
            };
            return Write(FbxBinary.Write(root));
        }

        [TestCase(100.0, 1.0)]
        [TestCase(2.54, 0.0254)]
        [TestCase(1.0, 0.01)]
        public void A_binary_header_states_its_unit_in_meters(double unitScaleFactor, double meters)
        {
            Assert.That(FbxRecords.TryFileUnit(Binary(unitScaleFactor), out double unit), Is.True, "the header was read");
            Assert.That(unit, Is.EqualTo(meters).Within(1e-12));
            Assert.That(FbxRecords.FileUnit(Binary(unitScaleFactor)), Is.EqualTo(meters).Within(1e-12));
        }

        [Test]
        public void A_header_stating_no_unit_is_in_centimeters_as_fbx_says()
        {
            Assert.That(FbxRecords.TryFileUnit(Binary(null), out double unit), Is.True);
            Assert.That(unit, Is.EqualTo(FbxRecords.DefaultUnit));
        }

        [Test]
        public void A_header_that_cannot_be_read_is_said_to_be()
        {
            byte[] whole = File.ReadAllBytes(Binary(100.0));
            byte[] cut = new byte[FbxRecords.MAGIC.Length + 4 + 20];
            System.Array.Copy(whole, cut, cut.Length);
            Assert.That(FbxRecords.TryFileUnit(Write(cut), out double unit), Is.False, "a truncated file");
            Assert.That(unit, Is.EqualTo(FbxRecords.DefaultUnit), "read as the centimeter");
            Assert.That(FbxRecords.TryFileUnit(Path.Combine(Path.GetTempPath(), "unitytk_no_such.fbx"), out _), Is.False,
                        "a missing file");
        }
    }
}
