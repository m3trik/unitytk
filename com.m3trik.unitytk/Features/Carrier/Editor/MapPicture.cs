using System;
using M3trik.Unitytk.Core;
using Unity.Collections;
using UnityEngine;

namespace M3trik.Unitytk.Carrier
{
    /// <summary>
    /// An HDR map a GLB holds as an 8-bit sRGB picture and the factor that gives its range back
    /// (<see cref="DeliveryFile.IsPicture"/>), made the OpenEXR file its name says it is: one map to the
    /// project, whichever format delivered it.
    /// </summary>
    /// <remarks>
    /// Prior art: a glTF importer decodes the pictures its materials sample and no other, and no Unity importer takes a
    /// picture with a range of its own; Unity's own decoder and EXR writer do the work here.
    /// </remarks>
    internal static class MapPicture
    {
        /// <summary>Whether the file <paramref name="name"/> can be made of a picture of <paramref name="mediaType"/>: Unity decodes PNG and JPEG alone, and writes EXR.</summary>
        internal static bool Reads(string name, string mediaType)
            => (mediaType == "image/png" || mediaType == "image/jpeg") && name.EndsWith(".exr", StringComparison.OrdinalIgnoreCase);

        /// <summary>The map the picture <paramref name="image"/> is of, as an EXR of half floats: its linear texels times <paramref name="scale"/>.</summary>
        /// <param name="image">A PNG's or a JPEG's bytes.</param>
        /// <param name="scale">The picture's factor.</param>
        /// <exception cref="FormatException">The bytes are no picture Unity decodes.</exception>
        internal static byte[] ToExr(byte[] image, double scale)
        {
            var levels = new ushort[256];
            for (int i = 0; i < levels.Length; i++)
                levels[i] = Mathf.FloatToHalf((float)(Mathf.GammaToLinearSpace(i / 255f) * scale));
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D map = null;
            try
            {
                if (!picture.LoadImage(image)) throw new FormatException("a lightmap's picture that does not decode");
                map = new Texture2D(picture.width, picture.height, TextureFormat.RGBAHalf, false, true);
                Color32[] texels = picture.GetPixels32();
                NativeArray<ushort> halves = map.GetRawTextureData<ushort>();
                ushort one = Mathf.FloatToHalf(1f);
                for (int i = 0, at = 0; i < texels.Length; i++, at += 4)
                {
                    halves[at] = levels[texels[i].r];
                    halves[at + 1] = levels[texels[i].g];
                    halves[at + 2] = levels[texels[i].b];
                    halves[at + 3] = one;
                }
                return map.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture);
                if (map != null) UnityEngine.Object.DestroyImmediate(map);
            }
        }
    }
}
