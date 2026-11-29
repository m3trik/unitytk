using UnityEngine;

namespace M3trik.Unitytk.Panels
{
    /// <summary>A keyboard as a window reads it: whether a key went down this frame.</summary>
    public interface IKeyInput
    {
        /// <summary>Whether <paramref name="key"/> went down this frame.</summary>
        /// <param name="key">A key.</param>
        bool Pressed(KeyCode key);
    }

    /// <summary>
    /// The keys every window reads (a debug panel's key, which hides it and shows it again): the ones last registered
    /// (<see cref="UseKeys"/>), else the legacy Input Manager's, which reads nothing where the project has the legacy
    /// handler off. The Input System door registers the Input System's keyboard as the player loads; a headset's
    /// controller button, or a test, registers its own.
    /// </summary>
    /// <remarks>
    /// Prior art: the pointer reaches a window through the EventSystem, under either input back end; a key has no such
    /// router (UI Toolkit sends key events to the focused panel alone, and a world-space panel is rarely focused), so
    /// it is read as the ArticulatedRig feature reads its pointer: one small interface, the back end's door behind it.
    /// </remarks>
    public static class WindowKeys
    {
        static IKeyInput _keys;

        /// <summary>The keys read: the ones registered, else the legacy Input Manager's.</summary>
        public static IKeyInput Keys => _keys ?? Legacy.Instance;

        /// <summary>Read keys from <paramref name="keys"/> from now on (null: the legacy Input Manager again).</summary>
        /// <param name="keys">What reads the keys.</param>
        public static void UseKeys(IKeyInput keys) => _keys = keys;

        /// <summary>Whether <paramref name="key"/> went down this frame (<c>KeyCode.None</c>: never).</summary>
        /// <param name="key">A key.</param>
        public static bool Pressed(KeyCode key) => key != KeyCode.None && Keys.Pressed(key);

        sealed class Legacy : IKeyInput
        {
            public static readonly Legacy Instance = new Legacy();

#if ENABLE_LEGACY_INPUT_MANAGER
            public bool Pressed(KeyCode key) => Input.GetKeyDown(key);
#else
            public bool Pressed(KeyCode key) => false;
#endif
        }
    }
}
