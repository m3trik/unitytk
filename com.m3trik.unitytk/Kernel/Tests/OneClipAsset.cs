using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>What a director plays, at its simplest: one clip on one Animator, its output made with it as a Timeline's is.</summary>
    internal sealed class OneClipAsset : PlayableAsset
    {
        public AnimationClip clip;
        public Animator animator;

        public override double duration => clip.length;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            Playable playable = AnimationClipPlayable.Create(graph, clip);
            AnimationPlayableOutput.Create(graph, name, animator).SetSourcePlayable(playable);
            return playable;
        }
    }
}
