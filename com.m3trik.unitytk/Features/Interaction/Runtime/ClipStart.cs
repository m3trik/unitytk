using UnityEngine;

namespace M3trik.Unitytk.Interaction
{
    /// <summary>
    /// Plays its <see cref="clip"/> on its <see cref="player"/> as it is switched on: a take that plays by itself, with
    /// nobody selecting anything (a door that closes again once a check is done), started by whatever enables it (a
    /// step, as it starts or ends). Switched off, it stops nothing: the take plays on to its end, as one a selection
    /// set off does.
    /// </summary>
    /// <remarks>
    /// Prior art: a <see cref="ClipTrigger"/> plays a take when its target is selected, and
    /// <see cref="ClipPlayer.Entry.then"/> chains one take after another; neither starts a take with no selection and
    /// no take before it. A persistent call on the enabling step's own event would carry the clip's name as a string
    /// argument, a second way to switch a part on beside the one every other part is switched by (enabled while its step
    /// runs), and nothing the inspector lists with the delivery's other takes.
    /// </remarks>
    [AddComponentMenu("unitytk/Interaction/Clip Start")]
    public sealed class ClipStart : MonoBehaviour
    {
        [Tooltip("The clip player the clip plays on (the delivery's root's).")]
        public ClipPlayer player;

        [Tooltip("The clip it plays as it is switched on (its take's name).")]
        public string clip = "";

        /// <summary>Play the clip now (what switching it on does).</summary>
        public void Begin()
        {
            if (player != null && !string.IsNullOrEmpty(clip)) player.Play(clip);
        }

        void OnEnable() => Begin();
    }
}
