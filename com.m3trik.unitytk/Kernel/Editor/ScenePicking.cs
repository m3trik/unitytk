using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// A click or a drop in the Scene view finds an object where a preview has it drawn: while any <see cref="FrameOverlay"/>
    /// is active, Unity's pick is made here with every one on, and its caller hears of it with each object its own again.
    /// Where nothing is drawn Unity looks again itself, with none on, and so finds an object where its scene holds it; a
    /// marquee selection, which Unity asks nobody about, does so everywhere.
    /// </summary>
    /// <remarks>
    /// The one use of a name of Unity's that is not public: <c>HandleUtility.pickClosestGameObjectDelegate</c>, which it asks
    /// before its own pick (seen in 6000.3, the package's lowest, and in 6000.7). Unity's public ones are asked too late:
    /// <c>pickGameObjectCustomPasses</c> once its pick found nothing, <c>RegisterRenderPickingCallback</c> for a pick among
    /// named objects alone. Held while nobody else holds it, and given back only while it is still ours. Where it is missing
    /// or of another type, or another package's, a click finds an object where its scene holds it and all else is as it was:
    /// a person is told nothing, and FrameOverlayTests fails in that Unity.
    /// </remarks>
    internal static class ScenePicking
    {
        static readonly FieldInfo First = typeof(HandleUtility).GetField("pickClosestGameObjectDelegate", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Delegate _pick = First == null || First.IsInitOnly || !First.FieldType.IsSubclassOf(typeof(MulticastDelegate)) ? null
            : Delegate.CreateDelegate(First.FieldType, typeof(ScenePicking), nameof(Pick), false, false);
        static bool _picking;

        /// <summary>Whether Unity asks this before it picks.</summary>
        internal static bool Held
        {
            set
            {
                if (_pick != null && Equals(First.GetValue(null), value ? null : _pick)) First.SetValue(null, value ? _pick : null);
            }
        }

        static GameObject Pick(Camera camera, int layers, Vector2 pixel, GameObject[] ignore, GameObject[] filter, out int materialIndex)
        {
            materialIndex = 0;
            if (_picking || EditorApplication.isPlayingOrWillChangePlaymode) return null;  // Unity picks: this one, asked for below, or in Play
            Vector2 origin = HandleUtility.GUIPointToScreenPixelCoordinate(Vector2.zero);
            Vector2 at = (pixel - origin) / (HandleUtility.GUIPointToScreenPixelCoordinate(Vector2.one) - origin);
            int slot = 0;
            _picking = true;
            try
            {
                GameObject found = FrameOverlay.AsDrawn(() => HandleUtility.PickGameObject(at, false, ignore, filter, out slot));
                // The pick made here empties the lists Unity would look again with, so a slot tells it to end. 6000.7 looks again
                // all the same: a script's pick finds what it left out there, where nothing is drawn but the scene holds it
                // (a click keeps lists of its own).
                materialIndex = found == null && (ignore?.Length > 0 || filter?.Length > 0) ? 1 : slot;
                return found;
            }
            finally
            {
                _picking = false;
            }
        }
    }
}
