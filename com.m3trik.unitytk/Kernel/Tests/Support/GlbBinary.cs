using System.IO;
using System.Linq;
using System.Text;

namespace M3trik.Unitytk.Testing
{
    /// <summary>A GLB written from its JSON and its one buffer's bytes, as the test deliveries write theirs.</summary>
    /// <remarks>Prior art: the container is the glTF 2.0 specification's, two chunks each padded to four bytes.</remarks>
    public static class GlbBinary
    {
        /// <summary>The file: <paramref name="json"/>, then <paramref name="views"/> one after another as its buffer.</summary>
        public static byte[] Write(string json, params byte[][] views)
        {
            byte[] head = Padded(Encoding.UTF8.GetBytes(json), 0x20), bin = Padded(views.SelectMany(v => v).ToArray(), 0);
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46546C67u);
                writer.Write(2u);
                writer.Write((uint)(12 + 8 + head.Length + 8 + bin.Length));
                writer.Write((uint)head.Length);
                writer.Write(0x4E4F534Au);
                writer.Write(head);
                writer.Write((uint)bin.Length);
                writer.Write(0x004E4942u);
                writer.Write(bin);
                writer.Flush();
                return stream.ToArray();
            }
        }

        static byte[] Padded(byte[] bytes, byte with)
            => bytes.Concat(Enumerable.Repeat(with, (4 - bytes.Length % 4) % 4)).ToArray();
    }
}
