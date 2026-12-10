using System;
using System.Collections.Generic;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// The clips of a delivery's shots where its importer made one clip of its whole timeline (a USD's, a format of one
    /// timeline): one per shot, named after it, in an asset beside the file. So a shot is a clip whichever format brought
    /// it, for every player, trigger and Timeline (<see cref="ModelTakes.Clips"/>). The import of the file writes them.
    /// </summary>
    /// <remarks>
    /// Prior art: <see cref="ModelImporterClipAnimation"/>, the clips Unity's own FBX importer cuts from a take, which no
    /// other importer offers.
    /// </remarks>
    [PreferBinarySerialization]  // a course's clips as text: 36 MB
    public sealed class ShotClips : ScriptableObject
    {
        [Tooltip("One clip per shot of the delivery beside this, cut from its one timeline. Each import of the file writes them again.")]
        public List<AnimationClip> clips = new List<AnimationClip>();

        /// <summary>Where the clips of the delivery at <paramref name="assetPath"/> are, there yet or not.</summary>
        /// <param name="assetPath">The delivery.</param>
        public static string PathOf(string assetPath) => Imports.Beside(assetPath, PersistedStrings.ShotClipsSuffix);

        /// <summary>The clips beside the delivery at <paramref name="assetPath"/>; none where its importer makes one per take.</summary>
        /// <param name="assetPath">The delivery.</param>
        public static IEnumerable<AnimationClip> Of(string assetPath)
        {
            var held = string.IsNullOrEmpty(assetPath) ? null : AssetDatabase.LoadAssetAtPath<ShotClips>(PathOf(assetPath));
            if (held == null) yield break;
            foreach (AnimationClip clip in held.clips)
                if (clip != null) yield return clip;
        }
    }
}
