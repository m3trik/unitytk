using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

[assembly: ReadsRecord(UnitytkRecords.Audio, typeof(AudioRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.AnimationAudio.Tests")]

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>
    /// Puts a delivery's sound cues on its model as Unity imports it: reads the <c>audio</c> record
    /// (<see cref="UnitytkRecords.Audio"/>, on the <c>data_export</c> carrier) through its generated shape
    /// (<see cref="AudioRecord"/>) at the one version it declares -- another version, or a record that fails that
    /// shape, is refused with its fix (re-export) -- and gives the model's root an <see cref="AnimationAudioPlayer"/>
    /// whose <see cref="AnimationAudioPlayer.cues"/> are the record's, each in every clip that plays its take
    /// (<see cref="DeliveredCues"/>). The model another importer made (a GLB's, a USDZ's) is given the same by
    /// <see cref="AnimationAudioActions.Attach"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Whoever owns the animation owns its cues</b>, Unity's own rule for an imported asset: what the delivery
    /// holds is the source's, written afresh by every import, so a re-exported timing never drifts from its sound; what
    /// the project adds is kept beside it (<see cref="AnimationAudioPlayer.added"/>).</para>
    /// <para><b>The join</b> is the clip's take (<see cref="ModelTakes"/>), never its name: a clip renamed in the
    /// Animation tab still plays its take's cues, and a take split there into several clips gives each part the cues
    /// inside its range.</para>
    /// <para><b>The sound</b> is the audio file the record names, as the delivery embeds it
    /// (<see cref="DeliveredSounds"/>): extracted beside the model on the import that finds it missing. A cue whose
    /// sound is not found yet is left out and named, and lands on the reimport the extraction brings.</para>
    /// <para>Prior art: <c>AnimationEvent</c>s written into the imported clips, what this import did before, retired for
    /// the player's own clock (<see cref="AnimationAudioPlayer"/>'s remarks).</para>
    /// </remarks>
    public class AnimationAudioImporter : AssetPostprocessor
    {
        const string Tag = "AnimationAudio";

        static IRecordSource Records => Provided.One<IRecordSource>();

        // This model's import (one postprocessor per import): the record collected off its carrier, before the hierarchy is
        // parented, and the clips built of it; both read in OnPostprocessModel, where the root is final.
        readonly Dictionary<string, string> _collected = new Dictionary<string, string>();
        readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();

        /// <summary>
        /// What this import writes, versioned: Unity reimports every model it
        /// processed when the number changes, so a model imported by an earlier
        /// rule is never left with its cues. Raise it when what the import writes
        /// changes.
        /// </summary>
        public override uint GetVersion() => 3;

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] propNames, object[] values)
        {
            if (Imports.IsDelivery(assetPath) && Records.TryGetRecord(propNames, values, UnitytkRecords.Audio, out string json))
                Records.Collect(_collected, assetPath, go, json);
        }

        void OnPostprocessAnimation(GameObject root, AnimationClip clip) => _clips[clip.name] = clip;

        void OnPostprocessModel(GameObject root)
        {
            if (!_collected.TryGetValue(assetPath, out string json)) return;
            var record = Records.Read(UnitytkRecords.Audio, json, AudioRecord.CurrentVersion, AudioRecord.Shape.Payload.Read, Tag, assetPath);
            if (record == null || record.cues.Count == 0) return;
            if (assetImporter is ModelImporter off && !off.importAnimation)
            {
                ImportLog.Warning(assetPath, $"carries {record.cues.Count} audio cue(s) but imports no animation, so " +
                                             "no clip plays them -- turn Import Animation on in the model's Animation tab.");
                return;
            }
            List<TakeSpan> spans = ModelTakes.Of(assetImporter as ModelImporter,
                                                 name => _clips.TryGetValue(name, out AnimationClip clip) ? clip : null);
            var sounds = new DeliveredSounds(assetPath, record);
            List<AnimationCue> cues = DeliveredCues.Place(record, spans, sounds.Of);
            // The clips the cues bind: the model reimports when a sound's file changes or goes.
            foreach (string path in sounds.Paths)
                if (!path.Contains(".fbm/")) context.DependsOnSourceAsset(path);
            bool extracting = Provided.One<IModelMedia>().RequestEmbeddedFiles(assetPath, sounds.Embedded, sounds.Holds);
            if (cues.Count == 0 && sounds.Missing.Count == 0)
                ImportLog.Warning(assetPath, $"carries {record.cues.Count} audio cue(s) no clip plays: no clip is cut " +
                                             "from their takes over their times -- re-export the file, or add those clips " +
                                             "in the model's Animation tab.");
            foreach (string name in sounds.Missing)
                ImportLog.Warning(assetPath, $"no AudioClip found for '{name}', so its cues are left out -- " +
                                             (extracting
                                                 ? "extracting the file's embedded audio beside it and reimporting once."
                                                 : "add the file to the project (beside the model, or in an Audio folder) and reimport the model."));
            if (DeliveredCues.Attach(root, cues) != null)
                ImportLog.Info(assetPath, $"gave '{root.name}' {cues.Count} cue(s) over {cues.Select(c => c.clip).Distinct().Count()} clip(s)");
        }
    }
}
