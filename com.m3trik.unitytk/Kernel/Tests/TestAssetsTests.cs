using System.IO;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>A test's assets are gone after it, or it is the one that fails.</summary>
    public class TestAssetsTests
    {
        const string Folder = "Assets/UnitytkTestAssetsTests";

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(Folder);

        [Test, UnityPlatform(RuntimePlatform.WindowsEditor)]  // where a file held open cannot be deleted
        public void A_folder_that_stays_fails_the_test_that_leaves_it()
        {
            const string file = Folder + "/held.txt";
            AssetFolders.Ensure(Folder);
            File.WriteAllText(file, "held");
            AssetDatabase.ImportAsset(file);
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                Assert.That(() => TestAssets.Delete(Folder), Throws.TypeOf<IOException>().With.Message.Contains(Folder));
            TestAssets.Delete(Folder);
            Assert.That(Directory.Exists(Folder), Is.False);
            Assert.That(() => TestAssets.Delete(Folder), Throws.Nothing, "none there: nothing to delete");
        }
    }
}
