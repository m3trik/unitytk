using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>One change a <see cref="TakePlayer"/> makes in a clip: what a player of part of a clip must not cut off.</summary>
    public struct TakeChange
    {
        /// <summary>The object it changes; null where it changes none (a sound).</summary>
        public Transform node;

        /// <summary>When it starts, in seconds into the clip.</summary>
        public float from;

        /// <summary>When it is done, in seconds into the clip; <see cref="from"/> for one made at once.</summary>
        public float until;
    }
}
