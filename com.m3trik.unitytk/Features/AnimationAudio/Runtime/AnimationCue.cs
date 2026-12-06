using System;
using UnityEngine;
using UnityEngine.Audio;

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>A sound played while a clip plays: from a time in it, and to one.</summary>
    [Serializable]
    public struct AnimationCue
    {
        [Tooltip("The clip it plays in.")]
        public AnimationClip clip;

        [Tooltip("The sound: an AudioClip, or another audio resource (an Audio Random Container), which plays from its start.")]
        public AudioResource sound;

        [Tooltip("When it starts, in seconds from the clip's start.")]
        [Min(0f)]
        public float time;

        [Tooltip("Where in the sound it starts, in seconds (a sound a cut divides, or one trimmed at its head).")]
        [Min(0f)]
        public float offset;

        [Tooltip("When it stops, in seconds from the clip's start; 0: it plays to the sound's own end, past the clip's too.")]
        [Min(0f)]
        public float stop;

        /// <summary>
        /// When it is heard no more, in seconds from the clip's start: at its stop, or where the sound ends by itself;
        /// infinite where neither says.
        /// </summary>
        internal float End
        {
            get
            {
                float ends = sound is AudioClip heard ? time + Mathf.Max(0f, heard.length - offset) : float.PositiveInfinity;
                return stop > time ? Mathf.Min(stop, ends) : ends;
            }
        }
    }
}
