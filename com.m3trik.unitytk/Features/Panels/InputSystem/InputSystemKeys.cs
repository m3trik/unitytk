// ----------------------------------------------------------------------------
// The Panels feature's Input System door: compiled only when the
// com.unity.inputsystem package is in the project (its asmdef's versionDefines
// set UNITYTK_INPUTSYSTEM and its defineConstraints require it), so a project
// without the package carries this folder inert.
// ----------------------------------------------------------------------------
using UnityEngine;
using UnityEngine.InputSystem;

namespace M3trik.Unitytk.Panels.InputSystem
{
    /// <summary>
    /// The Input System's keyboard as the keys every window reads (<see cref="WindowKeys"/>), registered as the player
    /// loads where the project's active input handling includes the Input System (<c>ENABLE_INPUT_SYSTEM</c>);
    /// elsewhere the runtime part's legacy keys stay. A key is found by its name (<c>KeyCode.F1</c> is <c>Key.F1</c>);
    /// one the Input System names otherwise reads as never pressed.
    /// </summary>
    /// <remarks>
    /// Prior art: the Input System's own keyboard (<c>Keyboard.current</c>) is adopted as it is. An actions asset with a
    /// <c>PlayerInput</c> was weighed and not adopted: a window's keys are a few fixed keys of its own, and an actions asset is
    /// the project's content to bind, not the package's. The legacy Input Manager stays the runtime part's reader where a
    /// project's active input handling is the old one.
    /// </remarks>
    sealed class InputSystemKeys : IKeyInput
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
#if ENABLE_INPUT_SYSTEM
            WindowKeys.UseKeys(new InputSystemKeys());
#endif
        }

        public bool Pressed(KeyCode key)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !System.Enum.TryParse(key.ToString(), true, out Key named) || named == Key.None) return false;
            return keyboard[named].wasPressedThisFrame;
        }
    }
}
