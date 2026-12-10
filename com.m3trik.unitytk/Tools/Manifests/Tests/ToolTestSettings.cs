using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>A test-only kit's settings (<see cref="ToolTestKit.Settings"/>): the ways its behaviors are read.</summary>
    public sealed class ToolTestSettings : ScriptableObject
    {
        /// <summary>How a <c>test_marker</c> row shows its marker.</summary>
        public enum Show
        {
            /// <summary>It appears.</summary>
            Appear,
            /// <summary>It goes.</summary>
            Hide,
        }

        /// <summary>How a <c>test_press</c> row is pressed.</summary>
        public enum Press
        {
            /// <summary>A click.</summary>
            Click,
            /// <summary>Held while it plays.</summary>
            HoldToPlay,
            /// <summary>Held for a while.</summary>
            TimedPress,
        }

        /// <summary>A marker's way (<c>test_marker</c>'s own setting, said on its chip).</summary>
        public Show show = Show.Appear;

        /// <summary>A press's way (<c>test_press</c>'s own setting, said on its chip).</summary>
        public Press press = Press.Click;

        /// <summary>A color two behaviors list as their own (<c>test_press</c>, <c>test_swing</c>): one value for both, the task's.</summary>
        [Tooltip("The color both show.")]
        public Color tint = Color.cyan;

        /// <summary>The task's own, every behavior alike: no behavior lists it as its own.</summary>
        [Tooltip("How fast the task goes.")]
        [Min(0f)]
        public float pace = 1f;

        [Tooltip("The kit's holder is made (its part built once). Off: none.")]
        public bool holder = true;

        [Tooltip("The holder's name: the kit's own data, kept by the manifest.")]
        public string holderName = ToolTestKit.Holder;
    }
}
