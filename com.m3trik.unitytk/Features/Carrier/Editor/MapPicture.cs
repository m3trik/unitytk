using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Core;
using Unity.Collections;
using UnityEngine;

namespace M3trik.Unitytk.Carrier
{
    /// <summary>
    /// An HDR map a GLB holds as an 8-bit sRGB picture and the factor that gives its range back
    /// (<see cref="DeliveryFile.IsPicture"/>), or a probe a file written before holds as Radiance RGBE under its
    /// OpenEXR name, made the OpenEXR file its name says it is: one map to the project, whichever format delivered it.
    /// </summary>
    /// <remarks>
    /// Prior art: a glTF importer decodes the pictures its materials sample and no other, and no Unity importer takes a
    /// picture with a range of its own; Unity's own decoder and EXR writer do the work here. Unity reads Radiance bytes
    /// only in its importer, which goes by a file's extension, so their rows are read here, as Radiance's format states
    /// them.
    /// </remarks>
    internal static class MapPicture
    {
        /// <summary>Whether the file <paramref name="name"/> can be made of a picture of <paramref name="mediaType"/>: Unity decodes PNG and JPEG alone, and writes EXR.</summary>
        internal static bool Reads(string name, string mediaType)
            => Decodes(mediaType) && name.EndsWith(".exr", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Why the files <paramref name="pictures"/>, each a picture of its media type that is not made the map
        /// (<see cref="Reads"/>), are not extracted, in one sentence naming every one by its cause, with what the file's writer
        /// does about it.
        /// </summary>
        internal static string Refusal(IReadOnlyCollection<(string name, string mediaType)> pictures)
        {
            string Map(string name) => Path.GetFileNameWithoutExtension(name) + ".exr";
            var misnamed = pictures.Where(p => Decodes(p.mediaType)).ToList();
            var undecoded = pictures.Where(p => !Decodes(p.mediaType)).ToList();
            var causes = new List<string>();
            if (misnamed.Count > 0)
                causes.Add(string.Join(", ", misnamed.Select(p => $"'{p.name}' (a {Type(p.mediaType)})")) +
                           $" {(misnamed.Count == 1 ? "is" : "are")} made the map only under the map's own name: rename " +
                           string.Join(", ", misnamed.Select(p => $"'{p.name}' to '{Map(p.name)}'")) +
                           ", in the file and in the records that name it");
            if (undecoded.Count > 0)
                causes.Add(string.Join(", ", undecoded.Select(p => $"'{p.name}' (a {Type(p.mediaType)})")) +
                           $" {(undecoded.Count == 1 ? "is" : "are")} held as a picture Unity does not decode (it decodes PNG and JPEG): embed " +
                           string.Join(", ", undecoded.Select(p => $"'{Map(p.name)}'")) + " as a PNG or JPEG");
            return $"{Counted.Of(pictures.Count, "picture")} of an HDR map {(pictures.Count == 1 ? "is" : "are")} not extracted: " +
                   $"{string.Join("; ", causes)}; then export the file again.";
        }

        static string Type(string mediaType) => mediaType == null ? "picture of no stated type" : mediaType.Replace("image/", "").ToUpperInvariant();

        static bool Decodes(string mediaType) => mediaType == "image/png" || mediaType == "image/jpeg";

        /// <summary>The media type a file written before the probe rode as OpenEXR states its probe's bytes in: Radiance RGBE.</summary>
        internal const string Radiance = "image/vnd.radiance";

        /// <summary>
        /// Whether the file <paramref name="name"/>, whose view states its bytes are <paramref name="mediaType"/>, is a
        /// Radiance probe under an OpenEXR name (<see cref="RadianceToExr"/> makes it the EXR the name says).
        /// </summary>
        internal static bool IsRadianceExr(string name, string mediaType)
            => mediaType == Radiance && name.EndsWith(".exr", StringComparison.OrdinalIgnoreCase);

        /// <summary>The map the Radiance RGBE file <paramref name="hdr"/> holds, as an EXR of half floats: its texels as stored, its top row on top.</summary>
        /// <param name="hdr">A Radiance file's bytes: its header, a "-Y height +X width" resolution, then its rows, flat or run-length encoded.</param>
        /// <exception cref="FormatException">The bytes are no Radiance file it reads.</exception>
        internal static byte[] RadianceToExr(byte[] hdr)
        {
            int at = 0;
            string Line()
            {
                int end = Array.IndexOf(hdr, (byte)'\n', at);
                if (end < 0) throw new FormatException("a Radiance file cut short in its header");
                string line = System.Text.Encoding.ASCII.GetString(hdr, at, end - at).TrimEnd('\r');
                at = end + 1;
                return line;
            }
            if (!Line().StartsWith("#?", StringComparison.Ordinal)) throw new FormatException("no Radiance file");
            while (Line().Length > 0) { }
            string[] size = Line().Split(' ');
            if (size.Length != 4 || size[0] != "-Y" || size[2] != "+X" || !int.TryParse(size[1], out int height)
                || !int.TryParse(size[3], out int width) || width <= 0 || height <= 0)
                throw new FormatException("a Radiance file in an orientation other than -Y +X");
            var map = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true);
            try
            {
                NativeArray<ushort> halves = map.GetRawTextureData<ushort>();
                var row = new byte[width * 4];
                ushort one = Mathf.FloatToHalf(1f);
                for (int y = 0; y < height; y++)
                {
                    RadianceRow(hdr, ref at, row, width);
                    for (int x = 0, to = ((height - 1 - y) * width) * 4; x < width; x++, to += 4)
                    {
                        int e = row[x * 4 + 3];
                        float f = e == 0 ? 0f : (float)Math.Pow(2, e - 136);
                        halves[to] = Half(row[x * 4] * f);
                        halves[to + 1] = Half(row[x * 4 + 1] * f);
                        halves[to + 2] = Half(row[x * 4 + 2] * f);
                        halves[to + 3] = one;
                    }
                }
                return map.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        /// <summary>The largest finite half float: an EXR's 16-bit texel holds no more, and writes a value past it as infinity.</summary>
        internal const float HalfMax = 65504f;

        // A texel's value as an EXR's half float holds it: clamped to the largest, as pythontk's EXR writer clamps
        // (ImgUtils.HALF_FLOAT_MAX), where an RGBE texel reaches 255 x 2^119 and a picture's factor any finite size.
        static ushort Half(double value) => Mathf.FloatToHalf((float)Math.Min(value, HalfMax));

        // One row of RGBE texels into row: run-length encoded per channel where it starts 2, 2 and its width (a row 8 to
        // 32767 wide), else flat.
        static void RadianceRow(byte[] hdr, ref int at, byte[] row, int width)
        {
            bool encoded = width >= 8 && width < 32768 && at + 4 <= hdr.Length && hdr[at] == 2 && hdr[at + 1] == 2
                           && (hdr[at + 2] << 8 | hdr[at + 3]) == width;
            if (!encoded)
            {
                if (at + row.Length > hdr.Length) throw new FormatException("a Radiance file cut short");
                Buffer.BlockCopy(hdr, at, row, 0, row.Length);
                at += row.Length;
                return;
            }
            at += 4;
            for (int c = 0; c < 4; c++)
                for (int x = 0; x < width;)
                {
                    if (at >= hdr.Length) throw new FormatException("a Radiance file cut short");
                    int count = hdr[at++];
                    bool run = count > 128;
                    if (run) count -= 128;
                    if (count == 0 || x + count > width || at + (run ? 1 : count) > hdr.Length)
                        throw new FormatException("a Radiance row whose runs overrun it");
                    for (int i = 0; i < count; i++, x++) row[x * 4 + c] = hdr[run ? at : at + i];
                    at += run ? 1 : count;
                }
        }

        /// <summary>The map the picture <paramref name="image"/> is of, as an EXR of half floats: its linear texels times <paramref name="scale"/>.</summary>
        /// <param name="image">A PNG's or a JPEG's bytes.</param>
        /// <param name="scale">The picture's factor.</param>
        /// <exception cref="FormatException">The bytes are no picture Unity decodes.</exception>
        internal static byte[] ToExr(byte[] image, double scale)
        {
            var levels = new ushort[256];
            for (int i = 0; i < levels.Length; i++)
                levels[i] = Half(Mathf.GammaToLinearSpace(i / 255f) * scale);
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
