// ----------------------------------------------------------------------------
// Lights: a delivery's point and spot lights, read at the scene's scale.
//
// Unity's FBX import converts a file's lengths to the scene's (its Convert Units
// and Scale Factor) and reads each light's intensity as the file states it. A
// point or spot light's light falls off with the square of the distance, in the
// file's unit in the file and in metres in Unity, so a light made in a
// centimetre file arrives ten thousand times too bright (measured 2026-11-27,
// Unity 6000.3: a spot of 17877.9 from a centimetre file imports at 17877.9).
// Each is read at the scale a file unit lands at, squared, so it gives what it
// lit in the file the light it gave it there. A file states only whether a
// light casts a shadow, which Unity's import reads as a hard one; a DCC draws
// it soft-edged (a depth map's filter, an area's samples), so it is read Soft.
// ----------------------------------------------------------------------------
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Lights.Tests")]

namespace M3trik.Unitytk.Lights
{
    /// <summary>
    /// AssetPostprocessor that reads a delivery's point and spot lights at the scale its import lands a file unit
    /// at (<see cref="GltfFrame"/>, through the kernel's <see cref="Imports.Frame"/>): each one's intensity times
    /// that scale squared, so its light falls off in the scene's metres as it did in the file's unit. Directional
    /// and area lights have no falloff by distance and stay as the file states them. A light that casts a shadow
    /// casts it soft-edged, as the file's renderer drew it (the import reads the file's switch as Hard).
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's model import brings a file's lights in (<c>ModelImporter.importLights</c>, on by default)
    /// and converts their places, not their intensities; it offers no setting for it. The FBX SDK's own unit
    /// conversion (<c>FbxSystemUnit.ConvertScene</c>) scales nodes, not a light's intensity. So the one reading is
    /// here, after Unity's: the lights stay Unity's own components, as the file made them.
    /// </remarks>
    public class LightsImporter : AssetPostprocessor
    {
        /// <summary>Bump to reimport every model when what the import makes changes.</summary>
        const uint VERSION = 2;

        /// <inheritdoc/>
        public override uint GetVersion() => VERSION;

        void OnPostprocessModel(GameObject root)
        {
            if (!Imports.IsDelivery(assetPath)) return;
            ToScene(root, Imports.Frame(assetImporter as ModelImporter));
        }

        /// <summary>
        /// Read the point and spot lights under <paramref name="root"/> at the scale <paramref name="frame"/> lands a
        /// file unit at (each intensity times that scale squared), and each light's shadow soft-edged.
        /// </summary>
        /// <param name="root">The imported model's root.</param>
        /// <param name="frame">The import's frame: its Convert Units, its file's unit, its Scale Factor.</param>
        /// <returns>How many lights it changed.</returns>
        internal static int ToScene(GameObject root, GltfFrame frame)
        {
            double unit = frame.Units(1.0, frame.FileScale);
            bool scaled = System.Math.Abs(unit - 1.0) >= 1e-9;
            int read = 0;
            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                bool changed = false;
                if (scaled && (light.type == LightType.Point || light.type == LightType.Spot))
                {
                    light.intensity = (float)(light.intensity * unit * unit);
                    changed = true;
                }
                if (light.shadows == LightShadows.Hard)
                {
                    light.shadows = LightShadows.Soft;
                    changed = true;
                }
                if (changed) read++;
            }
            return read;
        }
    }
}
