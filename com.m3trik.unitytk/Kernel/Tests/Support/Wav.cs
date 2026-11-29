using System.IO;
using System.Text;
using UnityEngine;

namespace M3trik.Unitytk.Testing
{
    /// <summary>A silent mono 16-bit WAV of a given length, as a DCC's sound file: the same length writes the same bytes.</summary>
    public static class Wav
    {
        /// <summary>Write the WAV at <paramref name="path"/>.</summary>
        /// <param name="path">The file to write (a project path, under <c>Assets/</c>, for a test that imports it).</param>
        /// <param name="seconds">Its length, in seconds.</param>
        /// <param name="rate">Its sample rate.</param>
        public static void Write(string path, float seconds, int rate = 8000)
        {
            int samples = Mathf.RoundToInt(seconds * rate);
            using (var stream = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + samples * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(samples * 2);
                w.Write(new byte[samples * 2]);
            }
        }
    }
}
