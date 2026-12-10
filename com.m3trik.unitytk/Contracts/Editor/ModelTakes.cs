using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// Which of a delivery's takes each clip of its model plays (<see cref="TakeSpan"/>), in the Editor, where Unity's
    /// own FBX importer says which take each clip is cut from: a clip renamed in the model's Animation tab still plays
    /// its take, and a take cut there into several clips gives each its part. Another importer's clips join by name.
    /// </summary>
    /// <remarks>
    /// Prior art: <see cref="ModelImporterClipAnimation.takeName"/> and <see cref="ModelImporter.importedTakeInfos"/>,
    /// Unity's own record of what each clip was cut from, read here once for every importer that joins by it.
    /// </remarks>
    public static class ModelTakes
    {
        /// <summary>
        /// What each clip <paramref name="importer"/> cuts plays, in the order of its clip list; empty for a model
        /// importing no animation. During an import, when the clips are no assets yet.
        /// </summary>
        /// <param name="importer">The model's importer.</param>
        /// <param name="built">The clip it made of each entry of its list, by the entry's name; one it made none of is left out.</param>
        public static List<TakeSpan> Of(ModelImporter importer, Func<string, AnimationClip> built)
        {
            var spans = new List<TakeSpan>();
            if (importer == null || !importer.importAnimation) return spans;
            TakeInfo[] takes = importer.importedTakeInfos ?? new TakeInfo[0];
            ModelImporterClipAnimation[] cuts = importer.clipAnimations;
            if (cuts == null || cuts.Length == 0) cuts = importer.defaultClipAnimations ?? new ModelImporterClipAnimation[0];
            foreach (ModelImporterClipAnimation cut in cuts)
            {
                AnimationClip clip = built(cut.name);
                if (clip == null) continue;
                var span = new TakeSpan { clip = clip, take = cut.takeName, only = takes.Length <= 1, length = clip.length, slack = 1e-4f };
                foreach (TakeInfo take in takes)
                {
                    if (!NameCase.Same(take.name, cut.takeName) || !(take.sampleRate > 0f)) continue;
                    span.from = cut.firstFrame / take.sampleRate - take.startTime;
                    span.slack = 0.5f / take.sampleRate;
                    break;
                }
                spans.Add(span);
            }
            return spans;
        }

        /// <summary>
        /// The clips of the imported model at <paramref name="assetPath"/>, whichever importer made it: its own, and those of
        /// its shots where it made one clip of its whole timeline (<see cref="ShotClips"/>).
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        public static List<AnimationClip> Clips(string assetPath) => Own(assetPath).Concat(ShotClips.Of(assetPath)).ToList();

        /// <summary>The clips the importer of the model at <paramref name="assetPath"/> made, its previews left out.</summary>
        /// <param name="assetPath">The delivery.</param>
        public static List<AnimationClip> Own(string assetPath)
            => AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToList();

        /// <summary>
        /// What each clip of the imported model at <paramref name="assetPath"/> plays, whichever importer made it, for a
        /// query: another importer's clips join by its animation record; one refused leaves them joined by name, and says
        /// nothing (an action reads it through <see cref="Of(string, OpContext, IRecordSource)"/>, which says it).
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="records">Where its records come from; null: the project's provider.</param>
        public static List<TakeSpan> Of(string assetPath, IRecordSource records = null)
        {
            List<AnimationClip> clips = Clips(assetPath);
            if (AssetImporter.GetAtPath(assetPath) is ModelImporter importer)
                return Of(importer, name => clips.Find(c => string.Equals(c.name, name, StringComparison.Ordinal)));
            records = records ?? Provided.One<IRecordSource>();
            return TakeSpan.Of(clips, UnitytkRecords.Read(UnitytkRecords.Animation, records.Record(assetPath, UnitytkRecords.Animation),
                                                          AnimationRecord.CurrentVersion, AnimationRecord.Shape.Payload.Read, assetPath, out _));
        }

        /// <summary>
        /// <see cref="Of(string, IRecordSource)"/>, for an action: an animation record refused is said once in its run's
        /// outcome (<see cref="PlacedRecords.Read{T}"/>; the Console for a run with no context), so an action run alone
        /// says it as the shots' action does.
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="ctx">The action's context; null writes a refusal to the Console.</param>
        /// <param name="records">Where its records come from; null: the project's provider.</param>
        public static List<TakeSpan> Of(string assetPath, OpContext ctx, IRecordSource records = null)
        {
            List<AnimationClip> clips = Clips(assetPath);
            if (AssetImporter.GetAtPath(assetPath) is ModelImporter importer)
                return Of(importer, name => clips.Find(c => string.Equals(c.name, name, StringComparison.Ordinal)));
            return TakeSpan.Of(clips, PlacedRecords.Read(assetPath, UnitytkRecords.Animation, AnimationRecord.CurrentVersion,
                                                         AnimationRecord.Shape.Payload.Read, ctx, records));
        }

        /// <summary>Whether the file <paramref name="importer"/> reads holds a take named <paramref name="take"/>, a clip cut from it or not.</summary>
        /// <param name="importer">The model's importer.</param>
        /// <param name="take">A take's name, ignoring case.</param>
        public static bool Holds(ModelImporter importer, string take)
            => importer != null && Array.Exists(importer.importedTakeInfos ?? new TakeInfo[0],
                                                t => NameCase.Same(t.name, take));
    }
}
