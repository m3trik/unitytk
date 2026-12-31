using UnityEngine;

namespace M3trik.Unitytk.Interaction
{
    /// <summary>
    /// Selects its <see cref="Target"/> by itself once what the target requires, held in a hand,
    /// comes within <see cref="reach"/> of it: a part brought to its slot. It selects for the hand
    /// that holds it (<see cref="Holdable.Holder"/>), whichever hand that is, and acts while enabled
    /// (a step enables it as it runs), once each time, and once more as the turn of a clip its target plays
    /// after another comes (<see cref="ClipTrigger.after"/>): at once for a part brought before anything here was
    /// to play, else as it is brought again, so what its first selection played never sets off the next by itself. A part a clip has (<see cref="Holdable.IsLent"/>:
    /// the slot's own clip seating it, the target selected already) is the clip's to move, not the
    /// hand's to bring: it selects nothing, so the clip is never set off again from its start.
    /// </summary>
    /// <remarks>
    /// Prior art: the XR Interaction Toolkit's socket interactor snaps a grab interactable into
    /// place by its own physics and grab rules, which a <see cref="Holdable"/> (posed each frame,
    /// lent to clips) does not use; a slot here is a target, so coming near it is a selection, and
    /// what a selection plays is the target's own wiring.
    /// </remarks>
    [AddComponentMenu("unitytk/Interaction/Select Near")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Target))]
    public sealed class SelectNear : MonoBehaviour
    {
        [Tooltip("How near what the target requires must come, in meters, from its origin to the target's.")]
        [Min(0f)]
        public float reach = 0.15f;

        bool _done;
        bool _played;  // its last selection had a clip to play
        bool _away;  // it selects again once what it selected for has left
        Target _target;

        Target Owner => _target != null ? _target : _target = GetComponent<Target>();

        /// <summary>Whether <paramref name="hand"/> holds what the target requires within reach of it, brought there by the
        /// hand (not carried by a clip).</summary>
        /// <param name="hand">A hand (null: none).</param>
        public bool InReach(Hand hand)
        {
            Target target = Owner;
            if (hand == null || target.requires == null || !hand.Holds(target.requires) || target.requires.IsLent) return false;
            return Vector3.Distance(target.requires.transform.position, transform.position) <= reach;
        }

        /// <summary>Select the target once what it requires is in reach in <paramref name="hand"/>.</summary>
        /// <param name="hand">The hand holding it.</param>
        /// <returns>Whether it selected the target now.</returns>
        public bool Check(Hand hand)
        {
            if (_away && !Stands(hand)) _done = _away = false;
            if (_done || !InReach(hand)) return false;
            bool plays = Plays();
            _done = Owner.Select(hand);
            if (_done) _played = plays;
            return _done;
        }

        /// <summary>
        /// <see cref="Check(Hand)"/> for the hand holding what the target requires, whichever hand that is (a player
        /// checks each frame); none holds it: nothing to check.
        /// </summary>
        /// <returns>Whether it selected the target now.</returns>
        public bool Check()
        {
            Holdable needed = Owner.requires;
            return needed != null && (needed.Holder != null || _away) && Check(needed.Holder);
        }

        // Let it select once more (a clip trigger here whose turn has come): now, or where its last selection played, once
        // what it requires has been taken from here.
        internal void Again()
        {
            if (_done && _played) _away = true;
            else _done = false;
        }

        // Whether a selection now has a clip to play (a press's waits for the press).
        bool Plays()
        {
            foreach (ClipTrigger trigger in GetComponents<ClipTrigger>())
                if (trigger.isActiveAndEnabled && trigger.Ready && !trigger.PlaysOnPress) return true;
            return false;
        }

        // Whether what the target requires is here still: near it in the hand, or a clip's for now.
        bool Stands(Hand hand) => InReach(hand) || (Owner.requires != null && Owner.requires.IsLent);

        void OnEnable() => _done = _played = _away = false;

        void Update() => Check();
    }
}
