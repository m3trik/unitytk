using System.IO;
using UnityEditor;

namespace M3trik.Unitytk.Testing
{
    /// <summary>The assets a test writes in the project's Assets folder.</summary>
    public static class TestAssets
    {
        /// <summary>
        /// Delete <paramref name="path"/>, a test's folder or file (none there: nothing). One that stays fails the test that leaves it: Unity
        /// says nothing of a delete it could not make, and the next test to write there imports by the settings left beside its files.
        /// </summary>
        /// <param name="path">Its path in the project (<c>Assets/...</c>).</param>
        /// <exception cref="IOException">It is still there.</exception>
        public static void Delete(string path)
        {
            if (!AssetDatabase.DeleteAsset(path) && (Directory.Exists(path) || File.Exists(path)))
                throw new IOException($"'{path}' could not be deleted, and the tests after this one would find it: a file in it is held open");
        }
    }
}
