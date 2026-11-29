using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// A part that eases as whatever runs the scene switches it (a cue: an arrow, a highlight): switched on, it eases in by
    /// itself (its own <c>OnEnable</c>); asked to go (<see cref="EaseOff"/>), it eases out over its own seconds and then
    /// disables itself; switched on again before then, it eases back in from where it is (<see cref="Stay"/>). Switched
    /// off directly (<c>enabled = false</c>), it goes at once, as any part does.
    /// </summary>
    /// <remarks>
    /// Prior art: a CSS transition eases a property both ways and reverses from where it stands when the state flips
    /// back; Unity's components have no exit transition (disabling one stops it that frame), so a part that eases out
    /// keeps itself on until it has, and the switch (<see cref="Switching"/>) asks it to instead of disabling it.
    /// </remarks>
    public interface IEasedSwitch
    {
        /// <summary>Ease out, then disable itself; false where it goes at once (no seconds to ease over), and the caller disables it.</summary>
        bool EaseOff();

        /// <summary>Stay on: an ease out under way turns back and eases in from where it is.</summary>
        void Stay();
    }

    /// <summary>
    /// Switching a part on or off as whatever runs a scene does (a step, a cue waiting on what it needs): a part that eases
    /// (<see cref="IEasedSwitch"/>) eases out instead of going at once, and stays where it is switched on again.
    /// </summary>
    public static class Switching
    {
        /// <summary>
        /// Whether a part that eases eases now: in Play Mode, where a player moves it on each frame. Outside it every part
        /// switches at once, as nothing would move an ease on (an Edit Mode test, a build walking its steps). A test that
        /// drives a part's frames itself sets it, and puts it back.
        /// </summary>
        public static System.Func<bool> Eases = () => Application.isPlaying;

        /// <summary>Switch <paramref name="part"/> on, or off; a part that eases eases out first. Null: nothing.</summary>
        /// <param name="part">A component.</param>
        /// <param name="on">On, or off.</param>
        public static void Set(Behaviour part, bool on)
        {
            if (part == null) return;
            if (on)
            {
                if (part.enabled && part is IEasedSwitch staying) staying.Stay();
                part.enabled = true;
                return;
            }
            if (!part.enabled) return;
            if (part.isActiveAndEnabled && part is IEasedSwitch easing && easing.EaseOff()) return;
            part.enabled = false;
        }
    }
}
