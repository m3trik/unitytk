using System.IO;
using NUnit.Framework;
using UnityEditor;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// The import gate: an FBX, a GLB or a USDZ, in any case, is a delivery; any other
    /// asset, or none, is not.
    /// </summary>
    public class ImportsTests
    {
        [TestCase("Assets/Models/shot.fbx")]
        [TestCase("Assets/Models/SHOT.FBX")]
        [TestCase("Assets/Models/shot.Fbx")]
        [TestCase("Assets/Models/shot.glb")]
        [TestCase("Assets/Models/shot.USDZ")]
        public void A_file_that_carries_its_records_is_a_delivery(string assetPath)
            => Assert.That(Imports.IsDelivery(assetPath), Is.True);

        [TestCase("Assets/Models/shot.obj")]
        [TestCase("Assets/Textures/mask_EMask.png")]
        [TestCase("Assets/Models/shot.fbx.meta")]
        [TestCase("")]
        [TestCase(null)]
        public void Anything_else_is_not(string assetPath)
            => Assert.That(Imports.IsDelivery(assetPath), Is.False);

        [Test]
        public void With_no_importer_a_record_lands_in_the_default_frame()
        {
            M3trik.Unitytk.Core.GltfFrame frame = Imports.Frame(null);
            Assert.That(frame.Meters(1.0), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(frame.Length(1.0), Is.EqualTo(1.0));
        }

        [Test]
        public void The_frame_reads_a_model_importers_own_scale()
        {
            const string folder = "Assets/UnitytkImportsTests";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "UnitytkImportsTests");
            try
            {
                // A meter file (UnitScaleFactor 100) at Scale Factor 2: a file unit lands as 2.
                string model = folder + "/metres.fbx";
                File.WriteAllText(model, M3trik.Unitytk.Testing.TwoTakeFbx.Write("animation", "{}", 100.0));
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(model);
                importer.globalScale = 2f;
                importer.SaveAndReimport();
                M3trik.Unitytk.Core.GltfFrame frame = Imports.Frame(importer);
                Assert.That(frame.ConvertsUnits, Is.True);
                Assert.That(frame.FileScale, Is.EqualTo(1.0).Within(1e-6), "a metre file's unit, as the importer states it");
                Assert.That(frame.GlobalScale, Is.EqualTo(2.0).Within(1e-6));
                Assert.That(frame.Meters(1.0), Is.EqualTo(2.0).Within(1e-6), "a meter of the record");
                Assert.That(frame.Length(0.01), Is.EqualTo(2.0).Within(1e-6), "a local: the file's value 1");
                importer.useFileScale = false;
                importer.SaveAndReimport();
                frame = Imports.Frame(importer);
                Assert.That(frame.ConvertsUnits, Is.False, "Convert Units off");
                // Unity states no unit then (its fileScale reads 1): the header's is read.
                Assert.That(frame.FileScale, Is.EqualTo(1.0).Within(1e-9), "the header's UnitScaleFactor 100");
                Assert.That(frame.Meters(1.0), Is.EqualTo(2.0).Within(1e-6), "a meter is one file unit, landed as 2");
                File.WriteAllText(model, M3trik.Unitytk.Testing.TwoTakeFbx.Write("animation", "{}", 1.0));
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
                frame = Imports.Frame((ModelImporter)AssetImporter.GetAtPath(model));
                Assert.That(frame.FileScale, Is.EqualTo(0.01).Within(1e-12), "a centimeter file's header");
                Assert.That(frame.Meters(1.0), Is.EqualTo(200.0).Within(1e-4), "a meter is 100 file units, each landed as 2");
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
