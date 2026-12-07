using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Shots
{
    /// <summary>
    /// Gives a delivery whose importer made one clip of its whole timeline (a USD's) a clip per shot, as the import of an
    /// FBX does: cut where its <c>animation</c> record says each shot plays, into an asset beside the file
    /// (<see cref="ShotClips"/>). Each import of the file writes them again; a clip keeps its place, so what plays it does
    /// too, and they go where the file goes. A file whose clips are named after its shots gets none.
    /// </summary>
    /// <remarks>
    /// Prior art: the model callbacks of an <see cref="AssetPostprocessor"/>, which Unity calls for no model a
    /// <c>ScriptedImporter</c> makes; its callback for every asset is called for those too, when the model is done.
    /// </remarks>
    internal sealed class ShotClipsImporter : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            // Moved with it, or the clips a scene plays would be no file's, and the next import cut others.
            for (int i = 0; i < moved.Length; i++)
            {
                string was = Imports.IsDelivery(movedFrom[i]) ? ShotClips.PathOf(movedFrom[i]) : null;
                if (was == null || AssetDatabase.LoadAssetAtPath<ShotClips>(was) == null) continue;
                string error = AssetDatabase.MoveAsset(was, ShotClips.PathOf(moved[i]));
                if (!string.IsNullOrEmpty(error)) ImportLog.Warning(moved[i], $"its shots' clips stay in '{was}': {error}");
            }
            foreach (string path in imported) Write(path);
        }

        /// <summary>The shots of the delivery at <paramref name="assetPath"/> that its importer made no clip of, each a stretch of the one it made.</summary>
        internal static List<TakeSpan> Uncut(string assetPath)
        {
            var uncut = new List<TakeSpan>();
            if (!Imports.IsDelivery(assetPath) || AssetImporter.GetAtPath(assetPath) is ModelImporter) return uncut;
            var records = Provided.One<IRecordSource>();
            AnimationRecord.Shape.Payload record = UnitytkRecords.Read(UnitytkRecords.Animation, records.Record(assetPath, UnitytkRecords.Animation),
                                                                       AnimationRecord.CurrentVersion, AnimationRecord.Shape.Payload.Read, assetPath, out _);
            if (record?.shots == null || !record.shots.Exists(s => s.start.HasValue)) return uncut;
            List<AnimationClip> own = ModelTakes.Own(assetPath);
            foreach (TakeSpan span in TakeSpan.Of(own, record))
                if (!own.Exists(c => Named(c, span.take)) && !uncut.Exists(s => s.take == span.take)) uncut.Add(span);
            return uncut;
        }

        /// <summary>Whether a clip is the take's by its name, as every reader of the record joins the two.</summary>
        internal static bool Named(AnimationClip clip, string take) => string.Equals(clip.name, take, StringComparison.OrdinalIgnoreCase);

        /// <summary>Write the clips of the shots <see cref="Uncut"/> in the delivery at <paramref name="assetPath"/> beside it; whether any changed.</summary>
        internal static bool Write(string assetPath)
        {
            if (!Imports.IsDelivery(assetPath)) return false;
            List<TakeSpan> shots = Uncut(assetPath);
            string at = ShotClips.PathOf(assetPath);
            var held = AssetDatabase.LoadAssetAtPath<ShotClips>(at);
            if (shots.Count == 0) return held != null && AssetDatabase.DeleteAsset(at);  // exported again with none
            if (held == null)
            {
                if (AssetDatabase.GetMainAssetTypeAtPath(at) != null)
                {
                    ImportLog.Warning(assetPath, $"its shots ({shots.Count}) get no clips: '{at}' is another asset. Rename it, and import the file again.");
                    return false;
                }
                held = ScriptableObject.CreateInstance<ShotClips>();
                AssetDatabase.CreateAsset(held, at);
            }
            var source = new ClipCut(shots[0].clip);
            List<AnimationClip> was = held.clips.Where(c => c != null).ToList(), clips = new List<AnimationClip>();
            bool changed = false;
            foreach (TakeSpan shot in shots)
            {
                AnimationClip cut = source.Of(shot.take, shot.start, shot.length), clip = was.Find(c => c.name == shot.take);
                if (clip == null)
                {
                    AssetDatabase.AddObjectToAsset(cut, held);
                    clips.Add(cut);
                    changed = true;
                    continue;
                }
                if (!ClipCut.Same(clip, cut))
                {
                    EditorUtility.CopySerialized(cut, clip);
                    EditorUtility.SetDirty(clip);
                    changed = true;
                }
                UnityEngine.Object.DestroyImmediate(cut);
                clips.Add(clip);
            }
            foreach (AnimationClip gone in was.Except(clips))
            {
                UnityEngine.Object.DestroyImmediate(gone, true);
                changed = true;
            }
            if (!changed && held.clips.SequenceEqual(clips)) return false;
            held.clips = clips;
            EditorUtility.SetDirty(held);
            AssetDatabase.SaveAssetIfDirty(held);
            ImportLog.Info(assetPath, $"is one timeline: the clips of its {Counted.Of(clips.Count, "shot")} are cut from it, in '{at}'");
            return true;
        }
    }
}
