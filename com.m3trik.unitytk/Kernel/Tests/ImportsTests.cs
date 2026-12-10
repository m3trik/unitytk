using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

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

        [TestCase("Assets/Models/room.fbx", "Assets/Models/room_Media")]
        [TestCase("Assets/Models/room.glb", "Assets/Models/room_glb_Media")]
        [TestCase("Assets/room v2.1.USDZ", "Assets/room v2.1_usdz_Media")]
        public void One_scene_in_two_formats_keeps_what_is_made_of_each_apart(string assetPath, string beside)
            => Assert.That(Imports.Beside(assetPath, "_Media"), Is.EqualTo(beside));

        [Test]
        public void With_no_importer_a_record_lands_in_the_default_frame()
        {
            M3trik.Unitytk.Core.GltfFrame frame = Imports.Frame((ModelImporter)null);
            Assert.That(frame.Meters(1.0), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(frame.Length(1.0), Is.EqualTo(1.0));
        }

        [Test]
        public void A_model_another_importer_made_lands_its_records_in_meters_a_usdzs_turned()
        {
            foreach (string path in new[] { "Assets/none.glb", "Assets/none.usdz" })
            {
                M3trik.Unitytk.Core.GltfFrame frame = Imports.Frame(path);
                Assert.That(frame.Meters(1.0), Is.EqualTo(1.0).Within(1e-12), path);
                Assert.That(frame.Turned, Is.EqualTo(path.EndsWith("usdz")), path);
            }
        }

        [Test]
        public void An_object_of_a_model_imported_with_its_axes_baked_faces_the_other_way()
        {
            const string folder = "Assets/UnitytkImportsTests";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "UnitytkImportsTests");
            GameObject placed = null;
            try
            {
                string model = folder + "/axes.fbx";
                File.WriteAllText(model, M3trik.Unitytk.Testing.TwoTakeFbx.Write("animation", "{}", 1.0));
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
                placed = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
                Transform part = placed.transform.GetChild(0);
                var own = new GameObject("Own");
                own.transform.SetParent(part, false);
                Assert.That(Imports.Turned(part), Is.False, "Unity's own import keeps a node's forward");
                Assert.That(Quaternion.Angle(Imports.Facing(part), part.rotation), Is.EqualTo(0f).Within(1e-3f));

                var importer = (ModelImporter)AssetImporter.GetAtPath(model);
                importer.bakeAxisConversion = true;
                importer.SaveAndReimport();
                Assert.That(Imports.Frame(importer).Turned && Imports.Turned(part), Is.True, "Bake Axis Conversion turns it");
                Assert.That(Vector3.Angle(Imports.Facing(part) * Vector3.forward, part.rotation * Vector3.back), Is.EqualTo(0f).Within(1e-2f),
                            "its front is its back here");
                Assert.That(Imports.Turned(own.transform), Is.False, "a person's object under it faces as they set it");
                Assert.That(Imports.Turned(null), Is.False);
                part.gameObject.AddComponent<Camera>();
                Assert.That(Imports.Turned(part), Is.False, "a camera looks along its own forward, whichever importer made it");
            }
            finally
            {
                if (placed != null) Object.DestroyImmediate(placed);
                AssetDatabase.DeleteAsset(folder);
            }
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

        [Test]
        public void A_header_it_cannot_read_is_said_once_a_version_however_many_readers_ask()
        {
            const string folder = "Assets/UnitytkImportsTests";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "UnitytkImportsTests");
            try
            {
                string model = folder + "/unreadable.fbx";
                File.WriteAllText(model, M3trik.Unitytk.Testing.TwoTakeFbx.Write("unread", "{}", 1.0));  // a record no importer reads
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
                var importer = (ModelImporter)AssetImporter.GetAtPath(model);
                importer.useFileScale = false;
                importer.SaveAndReimport();
                // The file written again behind the import's back, its header's unit no length: it no longer reads.
                const string header = "; FBX 7.4.0 project file\nP: \"UnitScaleFactor\", \"double\", \"Number\", \"\",";
                File.WriteAllText(model, header + "0\n");
                var unreadable = new System.Text.RegularExpressions.Regex("header could not be read for its unit");
                LogAssert.Expect(LogType.Warning, unreadable);
                for (int reader = 0; reader < 4; reader++)  // the lights', the lightmaps', the shadows' and the rig's
                    Assert.That(Imports.Frame(importer).FileScale, Is.EqualTo(0.01).Within(1e-12), "read as centimeters");
                LogAssert.NoUnexpectedReceived();

                File.WriteAllText(model, header + "-1\n");  // another version of it
                File.SetLastWriteTimeUtc(model, System.DateTime.UtcNow.AddMinutes(1));
                LogAssert.Expect(LogType.Warning, unreadable);
                Imports.Frame(importer);
                Imports.Frame(importer);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
