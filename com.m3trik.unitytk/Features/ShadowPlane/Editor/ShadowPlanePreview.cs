using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.ShadowPlane
{
    /// <summary>
    /// The one keeper of what shadow planes show outside play mode, where a plane gets no LateUpdate. Each inspector that
    /// shows one (<see cref="Open"/>) hands it here, and while any of them is open the plane is drawn placed and faded from
    /// where its source and contact stand: placed as a camera starts, so dragging the light moves its shadow, and back
    /// where its scene holds it once the camera has drawn (the kernel's <see cref="FrameOverlay"/>). So nothing a preview
    /// placed can be saved, copied or undone. A plane that does not follow its source is only faded. As the last inspector
    /// closes, the plane is disabled or deactivated, play mode starts or scripts reload, its renderer's block is cleared
    /// and its cache slot freed. A plane in a prefab or model asset shows nothing (open the prefab, or place it in a scene).
    /// </summary>
    /// <remarks>
    /// The registry the C# rules allow is the planes that show, each held only while it does: empty after every domain
    /// reload (each is let go first, and Unity opens its inspectors again after).
    /// </remarks>
    [InitializeOnLoad]
    internal static class ShadowPlanePreview
    {
        // After what moves the objects a plane is placed from, before what reads where the plane stands.
        static readonly FrameOverlay _overlay = new FrameOverlay(PutOn, order: -10);
        // The planes drawn: each holds a block on its renderer, and may hold a cache slot.
        static readonly List<ShadowPlane> _shown = new List<ShadowPlane>();

        static ShadowPlanePreview()
        {
            AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        /// <summary><paramref name="inspector"/> opened: its planes show while any inspector of theirs is open.</summary>
        internal static void Open(UnityEditor.Editor inspector) => _overlay.Open(inspector);

        /// <summary><paramref name="inspector"/> closed: every plane no other open inspector shows is let go.</summary>
        internal static void Close(UnityEditor.Editor inspector)
        {
            _overlay.Close(inspector);
            LetGo(plane => !Shows(plane));
        }

        /// <summary>
        /// Whether <paramref name="plane"/> is drawn as it plays: an open inspector's, enabled on an active object of a
        /// loaded scene, outside play mode (where it places itself).
        /// </summary>
        internal static bool Shows(ShadowPlane plane)
            => plane != null && !EditorApplication.isPlayingOrWillChangePlaymode && plane.enabled && plane.gameObject.activeInHierarchy
               && OpenScenes.Holds(plane) && _overlay.Inspected.Contains(plane);

        static void PutOn()
        {
            LetGo(plane => !Shows(plane));
            foreach (Object o in _overlay.Inspected)
                if (o is ShadowPlane plane && !_shown.Contains(plane) && Shows(plane)) _shown.Add(plane);
            foreach (ShadowPlane plane in _shown)
            {
                if (plane.Places) _overlay.Keep(plane.transform);
                plane.Stage();
            }
            // Every plane marched now, while all of them stand where they are drawn: one left for a later frame's budget,
            // or marched again as the atlas grows for another, would be marched where its scene holds it.
            ShadowPlaneCache.Flush(int.MaxValue);
        }

        /// <summary>
        /// Before scripts reload: every plane let go, and the cache's atlas freed
        /// (<see cref="ShadowPlaneCache.Dispose"/>), which the reload would orphan: no static
        /// holds it after.
        /// </summary>
        internal static void BeforeReload()
        {
            LetGo(plane => true);
            ShadowPlaneCache.Dispose();
        }

        internal static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) LetGo(plane => true);
        }

        // Each plane drawn that which names: its cache slot freed (a destroyed one's too), its renderer's block cleared.
        static void LetGo(Predicate<ShadowPlane> which)
        {
            for (int i = _shown.Count - 1; i >= 0; i--)
            {
                ShadowPlane plane = _shown[i];
                if (!which(plane)) continue;
                _shown.RemoveAt(i);
                ShadowPlaneCache.Release(plane);
                if (plane != null && plane.TryGetComponent(out Renderer renderer)) renderer.SetPropertyBlock(null);
            }
        }
    }
}
