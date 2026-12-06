using System;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>One clip a model plays at this moment, as <see cref="TakeClock"/> reads it: where in it, and how much of it shows.</summary>
    public struct PlayingTake
    {
        /// <summary>The clip.</summary>
        public AnimationClip clip;

        /// <summary>How far it has played, in seconds, a loop's rounds counted: what one moment is told from another by.</summary>
        public double seconds;

        /// <summary>Where in the clip that is, in seconds from its start, never past its end.</summary>
        public float time;

        /// <summary>How many times a looping clip has gone round; 0 where it does not loop.</summary>
        public int cycle;

        /// <summary>How much of it shows, above 0 to 1: its mix's weights and its layer's, multiplied.</summary>
        public float weight;

        /// <summary>Its layer: a higher one shows over those below it.</summary>
        public int layer;

        /// <summary>Whether it has reached its end and stands there (it does not loop).</summary>
        public bool ended;

        /// <summary>
        /// Whether what the clip only holds is left as the layers below have it: true of a player that lays its clips
        /// one over another in whatever order they come, each changing what it animates and nothing more.
        /// </summary>
        public bool overlaid;

        /// <summary><paramref name="clip"/>, <paramref name="seconds"/> into its play.</summary>
        /// <param name="clip">The clip.</param>
        /// <param name="seconds">How far it has played, a loop's rounds counted.</param>
        /// <param name="weight">How much of it shows.</param>
        /// <param name="layer">Its layer.</param>
        /// <param name="loops">Whether it starts again at its end.</param>
        public static PlayingTake At(AnimationClip clip, double seconds, float weight, int layer, bool loops)
        {
            double length = clip.length;
            var take = new PlayingTake { clip = clip, seconds = seconds, weight = Mathf.Min(weight, 1f), layer = layer };
            if (loops && length > 0.0)
            {
                take.cycle = (int)Math.Floor(seconds / length);
                take.time = (float)Math.Min(seconds - take.cycle * length, length);
            }
            else
            {
                take.time = (float)Math.Min(Math.Max(seconds, 0.0), length);
                take.ended = seconds >= length;
            }
            return take;
        }
    }
}
