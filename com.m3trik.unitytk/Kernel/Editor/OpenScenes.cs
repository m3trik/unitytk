using System;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// What stands in the open scenes: the one check that an object an action is handed is in a scene (a prefab
    /// asset is in none, and cannot hold what the action makes), whether a component stands in a scene a person works in
    /// rather than an editor preview, and every component of a kind there.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>EditorUtility.IsPersistent</c> tells an asset from a scene's object; an asset's object has no
    /// valid scene either, so the scene alone is asked. <c>EditorSceneManager.IsPreviewScene</c> names the scenes Prefab
    /// Mode and the editor's previews use.
    /// </remarks>
    public static class OpenScenes
    {
        /// <summary>Refuse <paramref name="node"/> unless it is in a scene, one open in Prefab Mode too.</summary>
        /// <param name="node">What an action was handed.</param>
        /// <param name="parameter">The action's parameter it came in.</param>
        /// <param name="what">What to name, said where it is null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="node"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="node"/> is in no scene: a prefab asset's.</exception>
        public static void Require(GameObject node, string parameter, string what = "name a scene object")
        {
            if (node == null) throw new ArgumentNullException(parameter, what);
            if (!node.scene.IsValid())
                throw new ArgumentException($"'{node.name}' is not in a scene (a prefab asset?): place it in a scene, or open it in " +
                                            "Prefab Mode, and name its instance there", parameter);
        }

        /// <summary>Whether <paramref name="part"/> stands in an open scene: no prefab asset's, nor in a preview (Prefab Mode's).</summary>
        /// <param name="part">A component.</param>
        public static bool Holds(Component part)
            => part.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewSceneObject(part.gameObject);

        /// <summary>Every <typeparamref name="T"/> the open scenes hold (<see cref="Holds"/>), inactive ones too, in no order.</summary>
        /// <typeparam name="T">The component's type.</typeparam>
        public static List<T> All<T>() where T : Component
        {
            var all = new List<T>();
            foreach (T part in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (part.gameObject.scene.isLoaded && Holds(part)) all.Add(part);
            return all;
        }
    }
}
