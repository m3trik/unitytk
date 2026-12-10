using System.Collections.Generic;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// What is kept for each clip, found by the clip itself, else by its name, ignoring case as the format's guide does (<see cref="Core.NameCase"/>): a clip duplicated out of
    /// its model to be edited, or the same take imported again, is still the one its data was made for.
    /// </summary>
    /// <typeparam name="T">What is kept.</typeparam>
    /// <remarks>
    /// Prior art: a <c>Dictionary</c> by clip, or by <c>clip.name</c>, which makes a string each time it is read; a name
    /// is compared here once for each clip asked for.
    /// </remarks>
    public sealed class ClipLookup<T> where T : class
    {
        readonly Dictionary<AnimationClip, T> _kept = new Dictionary<AnimationClip, T>();
        readonly Dictionary<string, T> _named = new Dictionary<string, T>(Core.NameCase.Comparer);

        /// <summary>Keep <paramref name="of"/> for <paramref name="clip"/>.</summary>
        /// <param name="clip">A clip; null is left out.</param>
        /// <param name="of">What is kept for it.</param>
        public void Keep(AnimationClip clip, T of)
        {
            if (clip == null) return;
            _kept[clip] = of;
            _named[clip.name] = of;
        }

        /// <summary>What is kept for <paramref name="clip"/>; null for nothing. It allocates the first time alone.</summary>
        /// <param name="clip">A clip.</param>
        public T Of(AnimationClip clip)
        {
            if (clip == null) return null;
            if (_kept.TryGetValue(clip, out T of)) return of;
            _named.TryGetValue(clip.name, out of);
            _kept[clip] = of;
            return of;
        }
    }
}
