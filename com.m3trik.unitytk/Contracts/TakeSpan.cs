using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// What a clip plays of one of a delivery's takes: the whole of it, or the part it was cut to. A record states a
    /// time in seconds from its take's start (a sound cue's, a render effect's key); this is where that is in the clip.
    /// </summary>
    /// <remarks>
    /// Prior art: an imported clip keeps its name alone, and whether that is its take's is its importer's to say: the
    /// project may rename a clip or cut a take into several (Unity's FBX importer keeps the take's name beside, which
    /// <c>ModelTakes</c> reads in the Editor), and a USD holds one timeline, whose takes the record places on it.
    /// </remarks>
    public struct TakeSpan
    {
        /// <summary>The clip.</summary>
        public AnimationClip clip;

        /// <summary>The take it plays, by name; "" for the one take of a file whose record names none.</summary>
        public string take;

        /// <summary>Whether the file holds no other take: what a record means that names none.</summary>
        public bool only;

        /// <summary>Where in the clip it starts to play the take, in seconds.</summary>
        public float start;

        /// <summary>How far into the take that is, in seconds.</summary>
        public float from;

        /// <summary>How long it plays of it, in seconds.</summary>
        public float length;

        /// <summary>How far a time may miss the span and still be in it, in seconds: half a frame.</summary>
        public float slack;

        /// <summary>Whether it plays the take a record names <paramref name="name"/> (ignoring case; "" the file's one take).</summary>
        /// <param name="name">The take as the record names it.</param>
        public bool Plays(string name)
            => string.IsNullOrEmpty(name) ? only : string.Equals(take, name, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// What each of <paramref name="clips"/> plays, for a model whose importer says no more of a clip than its name:
        /// the take of that name, whole; where the record says when each shot plays (a USD's, whose one timeline is one
        /// clip), each shot's stretch of the one clip that has no shot's name; and the one clip of a file with no shots, its
        /// one take.
        /// </summary>
        /// <param name="clips">The model's clips.</param>
        /// <param name="record">Its <c>animation</c> record; null for none.</param>
        public static List<TakeSpan> Of(IEnumerable<AnimationClip> clips, AnimationRecord.Shape.Payload record)
        {
            List<AnimationClip> all = (clips ?? Enumerable.Empty<AnimationClip>()).Where(c => c != null).Distinct().ToList();
            List<AnimationRecord.Shape.Shot> shots = record?.shots ?? new List<AnimationRecord.Shape.Shot>();
            float slack = record?.fps > 0.0 ? (float)(0.5 / record.fps.Value) : 1e-4f;
            var spans = new List<TakeSpan>();
            if (shots.Count == 0)
            {
                foreach (AnimationClip clip in all) spans.Add(Whole(clip, clip.name, all.Count == 1, slack));
                return spans;
            }
            foreach (AnimationRecord.Shape.Shot shot in shots)
            {
                foreach (AnimationClip clip in all)
                    if (string.Equals(clip.name, shot.clip, StringComparison.OrdinalIgnoreCase))
                        spans.Add(Whole(clip, shot.clip, shots.Count == 1, slack));
            }
            List<AnimationClip> rest = all.Except(spans.Select(s => s.clip)).ToList();
            if (rest.Count != 1 || !shots.Exists(s => s.start.HasValue && s.end.HasValue)) return spans;
            // One timeline: its importer may start the clip at the timeline's zero or at its first frame, which the
            // clip's length tells.
            double begins = Math.Max(0.0, shots.Max(s => s.end ?? 0.0) - rest[0].length);
            if (begins <= slack) begins = 0.0;
            foreach (AnimationRecord.Shape.Shot shot in shots)
                if (shot.start.HasValue && shot.end > shot.start)
                    spans.Add(new TakeSpan
                    {
                        clip = rest[0], take = shot.clip, only = shots.Count == 1, slack = slack,
                        start = (float)(shot.start.Value - begins), length = (float)(shot.end.Value - shot.start.Value),
                    });
            return spans;
        }

        static TakeSpan Whole(AnimationClip clip, string take, bool only, float slack)
            => new TakeSpan { clip = clip, take = take, only = only, length = clip.length, slack = slack };
    }
}
