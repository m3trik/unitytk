using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// What a component does with the scene's objects while it runs: find the switched-on component of a kind it acts for
    /// where none is named (<see cref="FirstEnabled{T}"/>, so "switched on" means the same everywhere: on an active object and
    /// enabled), and free what it made for itself (<see cref="Destroy"/>).
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>Object.FindAnyObjectByType</c> finds a component on an active object, enabled
    /// or not; this adds the enabled test. Which of several switched-on ones is found is unspecified, as
    /// with <c>FindObjectsByType</c>'s unsorted order.
    /// </remarks>
    public static class SceneObjects
    {
        /// <summary>The first switched-on <typeparamref name="T"/> found in the loaded scenes; null when none.</summary>
        /// <typeparam name="T">The component's type.</typeparam>
        public static T FirstEnabled<T>() where T : Behaviour
        {
            foreach (T each in Object.FindObjectsByType<T>(FindObjectsSortMode.None))
                if (each.isActiveAndEnabled) return each;
            return null;
        }

        /// <summary>
        /// Free an object a component made for itself and nothing saves (a material, a mesh, a part it added), as Unity asks for
        /// it: at the frame's end in play mode, at once outside it. One gone already is passed over. For a runtime component's own
        /// clean-up: an editor action deletes a scene's object by <c>ctx.Destroy</c>, which undo restores.
        /// </summary>
        /// <param name="made">What it made. Not a component or an object of the scene from <c>OnValidate</c>, where Unity refuses
        /// to destroy one outside play mode.</param>
        /// <remarks>Unity's <c>CoreUtils.Destroy</c> does the same, in SRP Core, which a Built-in pipeline project lacks.</remarks>
        public static void Destroy(Object made)
        {
            if (made == null) return;
            if (Application.isPlaying) Object.Destroy(made);
            else Object.DestroyImmediate(made);
        }
    }
}
