using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using UnityEngine;
using Payload = AudioRecord.Shape.Payload;

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>
    /// A delivery's <c>audio</c> record put on its model: each cue a <see cref="AnimationCue"/> of the model's
    /// <see cref="AnimationAudioPlayer"/>, in each clip that plays its take. The Editor's import and actions call it; a
    /// built player that loads a delivery itself (a GLB by a runtime importer) calls
    /// <see cref="Attach(GameObject, DeliveryFile, IEnumerable{AnimationClip}, Func{string, AudioClip}, List{string})"/>.
    /// </summary>
    /// <remarks>
    /// Prior art: glTF's <c>KHR_audio</c> is a draft no Unity importer reads, and FBX's own audio tracks reach no Unity
    /// import; the record states the same cues in every format, so one reader serves them all.
    /// </remarks>
    public static class DeliveredCues
    {
        /// <summary>
        /// Give <paramref name="model"/>, the delivery <paramref name="file"/> as any importer made it, the cues the file
        /// carries.
        /// </summary>
        /// <param name="model">The model's root.</param>
        /// <param name="file">The delivery.</param>
        /// <param name="clips">The clips its importer made.</param>
        /// <param name="sound">The sound of a file name the record gives, made of the bytes the delivery holds
        /// (<see cref="DeliveryFile.Bytes"/>); null for one there is none of, whose cues are left out.</param>
        /// <param name="problems">Where what is left out is said, a sentence each; null: nowhere.</param>
        /// <returns>The player; null where the file carries no cue a clip plays.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="model"/>, <paramref name="file"/> or <paramref name="sound"/> is null.</exception>
        public static AnimationAudioPlayer Attach(GameObject model, DeliveryFile file, IEnumerable<AnimationClip> clips,
                                                  Func<string, AudioClip> sound, List<string> problems = null)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (file == null) throw new ArgumentNullException(nameof(file));
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            problems = problems ?? new List<string>();
            Payload record = UnitytkRecords.Read(UnitytkRecords.Audio, file.Record(UnitytkRecords.Audio), AudioRecord.CurrentVersion,
                                                 Payload.Read, model.name, out string refusal);
            if (refusal != null) problems.Add(refusal);
            if (record == null) return null;
            AnimationRecord.Shape.Payload shots = AnimationRecord.Read(file.Record(UnitytkRecords.Animation), model.name, out refusal);
            if (refusal != null) problems.Add(refusal);
            var missing = new HashSet<string>(NameCase.Comparer);
            List<AnimationCue> cues = Place(record, TakeSpan.Of(clips, shots), name =>
            {
                AudioClip found = sound(name);
                if (found == null && missing.Add(name)) problems.Add($"there is no sound '{name}': its cues are left out.");
                return found;
            });
            return Attach(model, cues);
        }

        /// <summary>Give <paramref name="model"/> a player of <paramref name="cues"/>, its own kept where it has one; null for none to play.</summary>
        internal static AnimationAudioPlayer Attach(GameObject model, List<AnimationCue> cues)
        {
            var player = model.GetComponent<AnimationAudioPlayer>();
            if (player == null)
            {
                if (cues.Count == 0) return null;
                bool had = model.GetComponent<AudioSource>() != null;
                player = model.AddComponent<AnimationAudioPlayer>();
                if (!had) AnimationAudioPlayer.Defaults(model.GetComponent<AudioSource>());
            }
            player.cues = cues;
            player.Refresh();
            return player;
        }

        /// <summary>
        /// The cues of <paramref name="record"/> as <paramref name="spans"/> play them, by clip and then by time: each in
        /// every clip that plays its take, re-timed from the clip's start. One that began before the clip's part of the
        /// take starts with it, that much further into the sound; one that runs past its end stops there; one heard
        /// nowhere in it (within half a frame) is left out, and so is one whose sound <paramref name="sound"/> has none of.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <param name="spans">What the model's clips play of its takes.</param>
        /// <param name="sound">A sound by the name the record gives.</param>
        internal static List<AnimationCue> Place(Payload record, IList<TakeSpan> spans, Func<string, AudioClip> sound)
        {
            var placed = new List<AnimationCue>();
            foreach (TakeSpan span in spans)
            {
                int first = placed.Count;
                foreach (AudioRecord.Shape.Cue cue in record.cues)
                {
                    if (!span.Plays(cue.clip.Trim())) continue;
                    float time = (float)cue.time.Value - span.from, stop = (float)cue.stop.Value - span.from;
                    if (stop <= span.slack || time >= span.length - span.slack) continue;
                    AudioClip heard = sound(cue.sound.Trim());
                    if (heard == null) continue;
                    float offset = Mathf.Max(0f, (float)cue.offset.Value) + Mathf.Max(0f, -time);
                    time = Mathf.Max(0f, time);
                    placed.Add(new AnimationCue
                    {
                        clip = span.clip, sound = heard, time = span.start + time, offset = offset,
                        stop = span.start + Mathf.Clamp(stop, time, span.length),
                    });
                }
                placed.Sort(first, placed.Count - first, Comparer<AnimationCue>.Create((a, b) => a.time.CompareTo(b.time)));
            }
            return placed;
        }

        /// <summary>The sounds <paramref name="record"/>'s cues name, each once, lower-cased as the media join compares them (<see cref="NameCase"/>).</summary>
        internal static List<string> Sounds(Payload record)
            => record.cues.Select(c => c.sound.Trim()).Where(n => n.Length > 0).Distinct(NameCase.Comparer).ToList();
    }
}
