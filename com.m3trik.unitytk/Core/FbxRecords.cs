// ----------------------------------------------------------------------------
// A model's FBX file read off its own bytes: Kaydara's binary records, walked as
// pythontk's FbxFile walks them, and the unit the file's header states -- what an
// import's frame reads with Convert Units off. Engine-free, so the editor, a
// player and `dotnet test` read a file alike (DeliveryFile reads a delivery's
// records and files through it).
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A model's FBX file read off its own bytes: Kaydara's binary records (32-bit
    /// before version 7500, 64-bit from it), walked record by record so that what a
    /// reader skips (a mesh's arrays, an embedded map) is never read -- the walk the
    /// carrier reads its records by -- and the unit the file's header states
    /// (<see cref="FileUnit"/>).
    /// </summary>
    /// <remarks>
    /// Prior art: no Unity API reads a model's file outside its import, and the FBX
    /// SDK (Autodesk's license) is not in a Unity project, so this walks the binary
    /// records as pythontk's <c>FbxFile</c> does.
    /// </remarks>
    public static class FbxRecords
    {
        /// <summary>The 23 bytes every binary FBX starts with.</summary>
        public static readonly byte[] MAGIC = Encoding.ASCII.GetBytes("Kaydara FBX Binary  \0\x1a\0");

        /// <summary>The unit an FBX that states none is in: the centimeter, in meters.</summary>
        public const double DefaultUnit = 0.01;

        // An ASCII file's header row: P: "UnitScaleFactor", "double", "Number", "",<value>
        static readonly Regex AsciiUnit = new Regex(
            "\"UnitScaleFactor\"\\s*,\\s*\"double\"\\s*,\\s*\"Number\"\\s*,\\s*\"[^\"]*\"\\s*,\\s*([-+0-9.eE]+)",
            RegexOptions.CultureInvariant);

        /// <summary>How much of an ASCII file is searched for its header: its GlobalSettings lead the file.</summary>
        const int AsciiHead = 1 << 18;

        /// <summary>One record's header: where it ends, its properties' span, its name.</summary>
        public struct Head
        {
            /// <summary>The file offset the record ends at.</summary>
            public long end;
            /// <summary>The file offset its properties start at.</summary>
            public long props;
            /// <summary>Its properties' length in bytes.</summary>
            public long propsLength;
            /// <summary>Its name (<c>Objects</c>, <c>Model</c>, <c>P</c>...).</summary>
            public string name;
        }

        /// <summary>
        /// The unit the FBX at <paramref name="path"/> states in its header, in meters
        /// (its <c>GlobalSettings</c> <c>UnitScaleFactor</c>, centimeters per unit, x 0.01),
        /// binary or ASCII; <see cref="DefaultUnit"/> where it states none, or the file
        /// cannot be read (<see cref="TryFileUnit"/> tells the two apart).
        /// </summary>
        public static double FileUnit(string path)
        {
            TryFileUnit(path, out double unit);
            return unit;
        }

        /// <summary>
        /// The unit the FBX at <paramref name="path"/> states in its header, in meters
        /// (<see cref="FileUnit"/>), and whether its header was read: false for a missing
        /// file, one whose records cannot be walked, or a unit that is not a length, the
        /// unit then <see cref="DefaultUnit"/>. A header that states no unit is read: the
        /// centimeter is FBX's own.
        /// </summary>
        public static bool TryFileUnit(string path, out double unit)
        {
            unit = DefaultUnit;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                double factor = Binary(path, out bool binary);
                if (!binary) factor = Ascii(path);
                if (double.IsNaN(factor)) return true;
                if (!(factor > 0.0) || double.IsInfinity(factor)) return false;
                unit = factor * 0.01;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                return false;
            }
        }

        // The binary file's UnitScaleFactor (NaN where it states none); binary false for no binary FBX.
        static double Binary(string path, out bool binary)
        {
            binary = false;
            using (var file = new Source(path))
            {
                if (file.Length < MAGIC.Length + 4) return double.NaN;
                for (int i = 0; i < MAGIC.Length; i++)
                    if (file.Byte(i) != MAGIC[i]) return double.NaN;
                binary = true;
                bool wide = file.UInt32(MAGIC.Length) >= 7500;
                long pos = MAGIC.Length + 4;
                while (Next(file, ref pos, wide, file.Length, out var root))
                {
                    if (root.name == "Objects") break;  // the header leads the file
                    if (root.name != "GlobalSettings") continue;
                    foreach (var block in Children(file, root, wide))
                    {
                        if (block.name != "Properties70") continue;
                        foreach (var row in Children(file, block, wide))
                        {
                            var p = Scalars(file, row);
                            if (p.Count >= 5 && p[0] is byte[] key && Encoding.ASCII.GetString(key) == "UnitScaleFactor"
                                && p[4] is double value)
                                return value;
                        }
                    }
                    break;
                }
            }
            return double.NaN;
        }

        // The ASCII file's UnitScaleFactor, from the head of the file (NaN where it states none).
        static double Ascii(string path)
        {
            var buffer = new byte[AsciiHead];
            int count;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                count = stream.Read(buffer, 0, buffer.Length);
            Match found = AsciiUnit.Match(Encoding.ASCII.GetString(buffer, 0, count));
            return found.Success && double.TryParse(found.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture,
                                                    out double value)
                ? value
                : double.NaN;
        }

        /// <summary>
        /// The record at <paramref name="pos"/> (moved past it), or false at the
        /// NULL record that ends a list. A record that ends before it starts or
        /// past <paramref name="limit"/> -- its parent's end, or the file's -- is a
        /// truncated or corrupt file.
        /// </summary>
        public static bool Next(Source file, ref long pos, bool wide, long limit, out Head head)
        {
            head = default;
            int size = wide ? 24 : 12;
            long end = wide ? (long)file.UInt64(pos) : file.UInt32(pos);
            long propsLength = wide ? (long)file.UInt64(pos + 16) : file.UInt32(pos + 8);
            int nameLength = file.Byte(pos + size);
            if (end == 0) return false;
            if (end <= pos || end > limit)
                throw new FormatException("a truncated or corrupt FBX record");
            head = new Head
            {
                end = end,
                props = pos + size + 1 + nameLength,
                propsLength = propsLength,
                name = Encoding.ASCII.GetString(file.Bytes(pos + size + 1, nameLength)),
            };
            pos = end;
            return true;
        }

        /// <summary>The records nested in <paramref name="parent"/>, before the NULL record that closes them.</summary>
        public static IEnumerable<Head> Children(Source file, Head parent, bool wide)
        {
            long pos = parent.props + parent.propsLength;
            long sentinel = (wide ? 24 : 12) + 1;
            while (pos < parent.end - sentinel && Next(file, ref pos, wide, parent.end, out var child))
                yield return child;
        }

        /// <summary>
        /// The record's leading <c>L</c> / <c>I</c> / <c>D</c> / <c>S</c> properties, a
        /// string as its bytes -- up to the first property of any other type (pythontk
        /// <c>FbxMedia._scalars</c>'s, and a double, a header row's value): ids, names and
        /// a <c>P</c> row's head and value are all at the head.
        /// </summary>
        public static List<object> Scalars(Source file, Head record)
        {
            var found = new List<object>();
            long pos = record.props, end = record.props + record.propsLength;
            if (end > record.end) throw new FormatException("a truncated or corrupt FBX record");
            while (pos < end)
            {
                char kind = (char)file.Byte(pos);
                if (kind == 'L' && pos + 9 <= end) { found.Add(file.Int64(pos + 1)); pos += 9; }
                else if (kind == 'I' && pos + 5 <= end) { found.Add((int)file.UInt32(pos + 1)); pos += 5; }
                else if (kind == 'D' && pos + 9 <= end) { found.Add(BitConverter.Int64BitsToDouble(file.Int64(pos + 1))); pos += 9; }
                else if (kind == 'S' && pos + 5 <= end)
                {
                    long size = file.UInt32(pos + 1);
                    if (pos + 5 + size > end) throw new FormatException("a truncated or corrupt FBX string");
                    found.Add(file.Bytes(pos + 5, (int)size));
                    pos += 5 + size;
                }
                else break;
            }
            return found;
        }

        /// <summary>
        /// The file, read through one window that moves forward with the walk:
        /// the records it visits lie in file order, so most reads are in the
        /// window already, and what it skips (a mesh's arrays, an embedded map) is
        /// never read at all.
        /// </summary>
        public sealed class Source : IDisposable
        {
            readonly Stream _stream;
            readonly byte[] _window = new byte[1 << 16];
            long _start;
            int _count;

            /// <summary>The file's length in bytes.</summary>
            public readonly long Length;

            /// <summary>The file at <paramref name="path"/>, opened for reading (shared with its writers).</summary>
            public Source(string path)
                : this(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
            {
            }

            /// <summary>The file <paramref name="stream"/> holds, from its start: it can seek, and is closed with this.</summary>
            public Source(Stream stream)
            {
                _stream = stream;
                Length = stream.Length;
            }

            /// <inheritdoc/>
            public void Dispose() => _stream.Dispose();

            /// <summary>The window's offset of <paramref name="count"/> bytes at
            /// <paramref name="pos"/>, read in when they are not there yet.</summary>
            int At(long pos, int count)
            {
                if (pos < 0 || count < 0 || pos + count > Length)
                    throw new FormatException("a truncated or corrupt FBX record");
                if (pos < _start || pos + count > _start + _count)
                {
                    _stream.Position = _start = pos;
                    _count = 0;
                    int read;
                    while (_count < _window.Length && (read = _stream.Read(_window, _count, _window.Length - _count)) > 0)
                        _count += read;
                    if (_count < count) throw new FormatException("a truncated FBX file");
                }
                return (int)(pos - _start);
            }

            /// <summary>The byte at <paramref name="pos"/>.</summary>
            public byte Byte(long pos) => _window[At(pos, 1)];
            /// <summary>The little-endian unsigned 32-bit integer at <paramref name="pos"/>.</summary>
            public uint UInt32(long pos) => BitConverter.ToUInt32(_window, At(pos, 4));
            /// <summary>The little-endian unsigned 64-bit integer at <paramref name="pos"/>.</summary>
            public ulong UInt64(long pos) => BitConverter.ToUInt64(_window, At(pos, 8));
            /// <summary>The little-endian signed 64-bit integer at <paramref name="pos"/>.</summary>
            public long Int64(long pos) => BitConverter.ToInt64(_window, At(pos, 8));

            /// <summary>The <paramref name="count"/> bytes at <paramref name="pos"/>.</summary>
            public byte[] Bytes(long pos, int count)
            {
                var bytes = new byte[count];
                if (count <= _window.Length)
                {
                    Buffer.BlockCopy(_window, At(pos, count), bytes, 0, count);
                    return bytes;
                }
                if (pos + count > Length) throw new FormatException("a truncated or corrupt FBX string");
                _stream.Position = pos;
                int done = 0, read;
                while (done < count && (read = _stream.Read(bytes, done, count - done)) > 0)
                    done += read;
                if (done < count) throw new FormatException("a truncated FBX file");
                return bytes;
            }
        }
    }
}
