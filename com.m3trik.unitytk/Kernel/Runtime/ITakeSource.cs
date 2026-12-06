using System.Collections.Generic;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// What plays clips on an Animator by a graph of its own, and says which: <see cref="TakeClock"/> reads an
    /// Animator's controller, a Playable Director (Timeline) and a legacy Animation by itself, and nothing but its
    /// maker can reach another graph. It joins with <see cref="TakeClock.Add"/> while it plays, and leaves with
    /// <see cref="TakeClock.Remove"/>.
    /// </summary>
    /// <remarks>
    /// Prior art: <c>UnityEditor.Playables.Utility.GetAllGraphs</c> lists every graph, in the Editor alone, so a player
    /// has no such list to read.
    /// </remarks>
    public interface ITakeSource
    {
        /// <summary>The Animator it plays on.</summary>
        Animator Animator { get; }

        /// <summary>
        /// Add each clip it plays now to <paramref name="into"/>, layers numbered from 0; a plain graph's are
        /// <see cref="TakeClock.Read(UnityEngine.Playables.PlayableGraph, UnityEngine.Animator, List{PlayingTake}, int)"/>'s.
        /// Asked every frame: it allocates nothing.
        /// </summary>
        /// <param name="into">Where they go.</param>
        void Playing(List<PlayingTake> into);
    }
}
