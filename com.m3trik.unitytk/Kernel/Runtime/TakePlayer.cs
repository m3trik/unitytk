using System.Collections.Generic;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// A component that plays what a delivery's takes carry beside their motion (sounds, render effects), in time with
    /// whichever of them the model plays: each frame, after the animation, it is handed the clips that play now with
    /// their times and weights (<see cref="TakeClock"/>). It sits on the model, needs no change to a clip, and so works
    /// with any importer's model, in the Editor and in a built player.
    /// </summary>
    /// <remarks>
    /// Prior art: a Timeline track plays in time with a Timeline alone, and curves and events written into the clips need
    /// an importer that lets its clips be edited, which only Unity's own FBX importer does (measured:
    /// <c>OnPostprocessModel</c> never fires for a scripted importer's model).
    /// </remarks>
    public abstract class TakePlayer : MonoBehaviour
    {
        readonly List<PlayingTake> _playing = new List<PlayingTake>();
        TakeClock _clock;

        /// <summary>The clock it follows.</summary>
        public TakeClock Clock => _clock ??= new TakeClock(this);

        /// <summary>
        /// Act now on what plays, instead of at the end of the frame: for code that moves the animation outside the
        /// player loop.
        /// </summary>
        public void Follow()
        {
            Clock.Read(_playing);
            Follow(_playing);
        }

        /// <summary>Act on <paramref name="playing"/>, the clips that play now, the lower layers first.</summary>
        /// <param name="playing">What plays; empty where nothing does. The caller's own: read it, never keep it.</param>
        public abstract void Follow(List<PlayingTake> playing);

        /// <summary>
        /// Let go of everything it plays, as though nothing had played. A preview asks it of a destroyed player too, so in
        /// Edit Mode it reaches what it changed and nothing of its own object.
        /// </summary>
        public abstract void Rest();

        /// <summary>Read its own lists again: for a script that changed them.</summary>
        public abstract void Refresh();

        /// <summary>Whether it plays anything in <paramref name="clip"/>, one value held all along included.</summary>
        /// <param name="clip">A clip.</param>
        public abstract bool Plays(AnimationClip clip);

        /// <summary>Add each change it makes in <paramref name="clip"/> to <paramref name="into"/>: nothing for a value held all along.</summary>
        /// <param name="clip">A clip.</param>
        /// <param name="into">Where they go.</param>
        public abstract void Changes(AnimationClip clip, List<TakeChange> into);

        /// <summary>Unity's: the end of a frame, after the animation.</summary>
        protected virtual void LateUpdate() => Follow();

        /// <summary>Unity's: it plays nothing while it is off.</summary>
        protected virtual void OnDisable() => Rest();

#if UNITY_EDITOR
        /// <summary>Unity's: an edit in the inspector.</summary>
        protected virtual void OnValidate() => Refresh();
#endif
    }
}
