using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// Where an importer says what it found: importers run outside any action, so
    /// they have no <see cref="OpContext"/> to report to. Each line names the asset,
    /// so the Console reads the same for every feature, and the kernel can route the
    /// lines elsewhere later (a per-import journal) without an edit to any importer.
    /// </summary>
    public static class ImportLog
    {
        /// <summary>What the import did, when it is worth a line.</summary>
        public static void Info(string assetPath, string message) => Debug.Log(Line(assetPath, message));

        /// <summary>Something the import skipped or could not read, with what to do.</summary>
        public static void Warning(string assetPath, string message) => Debug.LogWarning(Line(assetPath, message));

        /// <summary>Something that leaves the import wrong, with what to do.</summary>
        public static void Error(string assetPath, string message) => Debug.LogError(Line(assetPath, message));

        /// <summary>
        /// Whether <paramref name="what"/>, said of the file at <paramref name="assetPath"/>, is said of this version of it
        /// for the first time this session: a version's import runs again (its extraction's reimport, a forced one), and
        /// several importers read one record, so a warning of what the file states is said once a version.
        /// </summary>
        /// <param name="assetPath">The file; its version is its last write time.</param>
        /// <param name="what">What is said of it, the key it is said once by.</param>
        public static bool FirstSaid(string assetPath, string what)
            => Said.Add((assetPath, assetPath != null && File.Exists(assetPath) ? File.GetLastWriteTimeUtc(assetPath) : default, what));

        // What was said of each file, by its version.
        static readonly HashSet<(string, DateTime, string)> Said = new HashSet<(string, DateTime, string)>();

        static string Line(string assetPath, string message)
            => string.IsNullOrEmpty(assetPath) ? $"[unitytk] {message}" : $"[unitytk] {assetPath}: {message}";
    }
}
