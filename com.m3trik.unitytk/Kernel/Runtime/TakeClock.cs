using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// The clips a model plays at this moment, each with its time and weight, whatever plays them: its Animator's
    /// controller, a Playable Director (Timeline, its Edit Mode preview too), another graph that says what it plays
    /// (<see cref="ITakeSource"/>), or a legacy Animation. What follows a take (<see cref="TakePlayer"/>) asks it once
    /// a frame, so it keeps time through a seek, a loop, a cross-fade, a paused or slowed state and a reversed one.
    /// </summary>
    /// <remarks>
    /// <para>Measured (6000.3, play mode and Edit Mode): the graph behind each of them holds one
    /// <see cref="AnimationClipPlayable"/> per clip it plays, at the clip's exact time, and the inputs' weights on the
    /// way to it multiply to what shows: a state's speed, <c>Play</c> at an offset, a cross-fade, a blend tree, a
    /// layer's weight, a Timeline clip's clip-in and mix. One reading costs 1.4 microseconds for a controller and 6.5
    /// for thirty layers, and allocates nothing.</para>
    /// <para>Prior art: <c>AnimationEvent</c>, weighed and not adopted: an importer that is not Unity's own FBX one
    /// gives no hook to write events into its clips, a seek into a cue fires it late from its start, and a seek out of
    /// one never ends it (measured). <see cref="Animator.GetCurrentAnimatorClipInfo(int)"/> knows no time of a blend
    /// tree's clips and nothing of a graph or a Timeline.</para>
    /// </remarks>
    public sealed class TakeClock
    {
        // How often what was not there is looked for again, in seconds.
        const float LookEvery = 0.25f;

        // What says it plays: each adds itself as it starts and leaves as it ends, or is dropped once it is destroyed.
        static readonly List<ITakeSource> Sources = new List<ITakeSource>();

        // The open scenes' directors, one list for every clock: found again by the next to read past LookEvery, so one that
        // is gone stays in it no longer.
        static PlayableDirector[] _directors;
        static float _looked = float.NegativeInfinity;

        readonly Component _on;
        readonly List<AnimationState> _states = new List<AnimationState>();
        Animator _animator;
        Animation _legacy;
        float _sought = float.NegativeInfinity;
        bool _bound;

        /// <summary>The clock of the model <paramref name="on"/> sits on.</summary>
        /// <param name="on">A component on the model.</param>
        public TakeClock(Component on) => _on = on;

        /// <summary>Count <paramref name="source"/> among what plays its Animator, until <see cref="Remove"/>.</summary>
        /// <param name="source">What plays clips by a graph of its own.</param>
        public static void Add(ITakeSource source)
        {
            if (source != null && !Sources.Contains(source)) Sources.Add(source);
        }

        /// <summary>Count <paramref name="source"/> no more.</summary>
        /// <param name="source">What <see cref="Add"/> was given.</param>
        public static void Remove(ITakeSource source) => Sources.Remove(source);

        /// <summary>
        /// The Animator read: on the component's object, else the first under it, else the nearest above it; null where
        /// there is none.
        /// </summary>
        public Animator Animator
        {
            get
            {
                if (_animator == null) Find();
                return _animator;
            }
        }

        /// <summary>Look again for what animates the model: for an Animator or an Animation swapped for another.</summary>
        public void Refresh()
        {
            _animator = null;
            _legacy = null;
            _states.Clear();
            _bound = false;
            Find();
        }

        /// <summary>Whether what animates the model sits at or under <paramref name="node"/>: switched off, it stops the animation with it.</summary>
        /// <param name="node">A node of the model.</param>
        public bool AnimatesFrom(Transform node)
        {
            if (_animator == null && _legacy == null) Find();
            return (_animator != null && _animator.transform.IsChildOf(node)) || (_legacy != null && _legacy.transform.IsChildOf(node));
        }

        /// <summary>Every clip that plays now, in <paramref name="into"/> (emptied first), the lower layers first.</summary>
        /// <param name="into">Where they go.</param>
        public void Read(List<PlayingTake> into)
        {
            into.Clear();
            if (_animator == null && _legacy == null && IsDue(ref _sought)) Find();
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                if (_animator.runtimeAnimatorController != null) Over(_animator.playableGraph, into);
                for (int i = 0; i < Sources.Count; i++)
                {
                    if (Sources[i] is Object made && made == null)
                    {
                        Sources.RemoveAt(i--);  // destroyed with no call to leave: Edit Mode gives a component none
                        continue;
                    }
                    if (Sources[i].Animator != _animator) continue;
                    int first = into.Count, above = Top(into);
                    Sources[i].Playing(into);
                    for (int j = first; j < into.Count; j++)
                    {
                        PlayingTake take = into[j];
                        take.layer += above;
                        into[j] = take;
                    }
                }
                PlayableDirector[] directors = Directors();
                for (int i = 0; i < directors.Length; i++)
                    if (directors[i] != null) Over(directors[i].playableGraph, into);
            }
            if (_legacy != null && _legacy.isActiveAndEnabled) Legacy(into);
            for (int i = 1; i < into.Count; i++)  // in order but for a legacy Animation's, or a source's own
            {
                PlayingTake take = into[i];
                int at = i;
                for (; at > 0 && into[at - 1].layer > take.layer; at--) into[at] = into[at - 1];
                into[at] = take;
            }
        }

        /// <summary>
        /// Add each clip <paramref name="graph"/> plays on <paramref name="animator"/> to <paramref name="into"/>, its
        /// layers numbered from <paramref name="layer"/>. Nothing for a graph that is not there, or plays elsewhere.
        /// </summary>
        /// <param name="graph">A playable graph.</param>
        /// <param name="animator">The Animator its outputs are read for.</param>
        /// <param name="into">Where they go.</param>
        /// <param name="layer">The number of its lowest layer.</param>
        public static void Read(PlayableGraph graph, Animator animator, List<PlayingTake> into, int layer = 0)
        {
            if (!graph.IsValid()) return;
            for (int i = 0, n = graph.GetOutputCountByType<AnimationPlayableOutput>(); i < n; i++)
            {
                var output = (AnimationPlayableOutput)graph.GetOutputByType<AnimationPlayableOutput>(i);
                if (output.GetTarget() != animator) continue;
                Walk(output.GetSourcePlayable(), output.GetSourceOutputPort(), output.GetWeight(), layer, into);
            }
        }

        void Over(PlayableGraph graph, List<PlayingTake> into) => Read(graph, _animator, into, Top(into));

        // The layer over every one read so far.
        static int Top(List<PlayingTake> takes)
        {
            int top = 0;
            for (int i = 0; i < takes.Count; i++) top = Mathf.Max(top, takes[i].layer + 1);
            return top;
        }

        static void Walk(Playable playable, int port, float weight, int layer, List<PlayingTake> into)
        {
            if (!playable.IsValid() || weight <= 0f) return;
            if (playable.IsPlayableOfType<AnimationClipPlayable>())
            {
                AnimationClip clip = ((AnimationClipPlayable)playable).GetAnimationClip();
                if (clip != null) into.Add(PlayingTake.At(clip, playable.GetTime(), weight, layer, clip.isLooping));
                return;  // a controller's graph holds one with no clip for a state with no motion
            }
            bool layers = playable.IsPlayableOfType<AnimationLayerMixerPlayable>();
            bool through = playable.GetTraversalMode() == PlayableTraversalMode.Passthrough;  // a Timeline's root: one input an output
            for (int i = 0, n = playable.GetInputCount(); i < n; i++)
                if (!through || i == port)
                    Walk(playable.GetInput(i), 0, weight * playable.GetInputWeight(i), layers ? layer + i : layer, into);
        }

        // The directors, looked for as the Animator comes to be driven, and now and then for one made since.
        PlayableDirector[] Directors()
        {
            bool bound = _animator.hasBoundPlayables;
            if (bound && !_bound) _looked = float.NegativeInfinity;
            _bound = bound;
            if (IsDue(ref _looked)) _directors = Object.FindObjectsByType<PlayableDirector>(FindObjectsSortMode.None);
            return _directors;
        }

        // Whether what was last looked for at `last` is to be looked for now.
        static bool IsDue(ref float last)
        {
            float now = Time.realtimeSinceStartup;
            if (now >= last && now - last < LookEvery) return false;
            last = now;
            return true;
        }

        void Legacy(List<PlayingTake> into)
        {
            if (_states.Count != _legacy.GetClipCount())
            {
                _states.Clear();
                foreach (AnimationState state in _legacy) _states.Add(state);
            }
            for (int i = 0; i < _states.Count; i++)
            {
                AnimationState state = _states[i];
                if (state == null)
                {
                    _states.Clear();  // a clip taken away and another added: read whole the next time
                    return;
                }
                if (!state.enabled || state.weight <= 0f || state.clip == null) continue;
                WrapMode wrap = state.wrapMode != WrapMode.Default ? state.wrapMode
                              : _legacy.wrapMode != WrapMode.Default ? _legacy.wrapMode : state.clip.wrapMode;
                into.Add(PlayingTake.At(state.clip, state.time, state.weight, state.layer, wrap == WrapMode.Loop));
            }
        }

        void Find()
        {
            if (_on == null) return;
            _animator = Nearest<Animator>();
            _legacy = Nearest<Animation>();
        }

        T Nearest<T>() where T : Component
        {
            T found = _on.GetComponentInChildren<T>(true);
            return found != null ? found : _on.GetComponentInParent<T>(true);
        }
    }
}
