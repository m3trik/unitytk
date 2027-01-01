using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A delivery read off its own bytes, whichever it is: a binary FBX, a GLB or a USDZ, told by how it
    /// starts. Its scene records are the string values of its <c>data_export</c> carrier (an FBX node's user
    /// properties, a glTF node's extras, a USD prim's <c>userProperties</c>), and the files it carries its
    /// embedded media (an FBX's <c>Video</c> and <c>Audio</c> objects, a GLB's named buffer views, a package's
    /// entries), by file name. It needs no importer, no editor and no engine, so the Editor, a built player
    /// that loads a delivery itself and <c>dotnet test</c> read a file alike.
    /// </summary>
    /// <remarks>
    /// <para>Of the carriers stating a record the scene's own wins (<see cref="IsSceneCarrier"/>), else the
    /// first in file order; a module's <c>handoff</c> is never the file's. The rule is pythontk's
    /// (<c>SceneStoreBase.reader_values</c>), so a file reads the same in every reader.</para>
    /// <para>What a read skips (a mesh's arrays, a map's bytes) is never loaded: the records are read once, and
    /// a file's bytes as they are asked for (<see cref="Bytes"/>).</para>
    /// <para>Prior art: no Unity API reads a model's user properties or an embedded sound outside its import,
    /// and each importer drops what its format does not name; the FBX SDK and OpenUSD are no part of a Unity
    /// project. A GLB's JSON is read with the core's own parser, a USDZ's entries lie uncompressed as its
    /// specification asks, and its root layer is text, as pythontk's packager writes it.</para>
    /// </remarks>
    public sealed class DeliveryFile
    {
        const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942, ZipEntry = 0x04034B50;

        /// <summary>The node a converter puts over a file's own roots: its children stand at the root.</summary>
        const string ConverterRoot = "RootNode";

        /// <summary>The record no module's carrier states for the file: the delivery's note.</summary>
        const string Note = "handoff";

        struct Span
        {
            public string name;  // as the file spells it
            public long start;
            public long length;
            public string mediaType;
            public double scale;
        }

        readonly Func<Stream> _open;
        readonly Dictionary<string, string> _records = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, Span> _files = new Dictionary<string, Span>(FileNameJoin.Instance);
        readonly Dictionary<string, bool> _unheld = new Dictionary<string, bool>(FileNameJoin.Instance);  // names held by none: true where two files join it, false where its one lies out of reach
        readonly HashSet<string> _own = new HashSet<string>(StringComparer.Ordinal);  // the records the scene's own carrier states
        readonly HashSet<string> _atRoot = new HashSet<string>(StringComparer.Ordinal);
        readonly List<(string material, double[] factor, double strength)> _strengths = new List<(string, double[], double)>();
        readonly List<(string id, string[] path)> _carrying = new List<(string, string[])>();  // each object with an id, by its names from the root down
        readonly HashSet<string> _tops = new HashSet<string>(StringComparer.Ordinal);  // the first of those names, its carriers' too: one, where one node stands over all
        bool _carried;

        DeliveryFile(Func<Stream> open) => _open = open;

        /// <summary>The delivery at <paramref name="path"/>, its records read; a file's bytes are read from there as they are asked for.</summary>
        /// <param name="path">An FBX, a GLB or a USDZ.</param>
        /// <exception cref="FormatException">It is none of the three, or its records cannot be walked.</exception>
        /// <exception cref="IOException">It cannot be read.</exception>
        public static DeliveryFile Read(string path)
            => Read(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        /// <summary>The delivery <paramref name="bytes"/> are: one a player downloaded.</summary>
        /// <param name="bytes">An FBX's, a GLB's or a USDZ's.</param>
        /// <exception cref="FormatException">It is none of the three, or its records cannot be walked.</exception>
        public static DeliveryFile Read(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            return Read(() => new MemoryStream(bytes, false));
        }

        static DeliveryFile Read(Func<Stream> open)
        {
            var file = new DeliveryFile(open);
            using (Stream stream = open())
                switch (KindOf(stream))
                {
                    case Kind.Fbx: file.ReadFbx(stream); break;
                    case Kind.Glb: file.ReadGlb(stream); break;
                    case Kind.Usdz: file.ReadUsdz(stream); break;
                    default: throw new FormatException("it is no binary FBX, GLB or USDZ (an ASCII FBX carries no records)");
                }
            return file;
        }

        /// <summary>Whether the file at <paramref name="path"/> is one it reads: it starts as a binary FBX, a GLB or a USDZ does.</summary>
        /// <param name="path">A file.</param>
        /// <exception cref="IOException">It cannot be read.</exception>
        public static bool IsOne(string path)
        {
            using (Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return KindOf(stream) != Kind.Other;
        }

        enum Kind { Other, Fbx, Glb, Usdz }

        static Kind KindOf(Stream stream)
        {
            byte[] head = Take(stream, 0, (int)Math.Min(stream.Length, FbxRecords.MAGIC.Length));
            uint magic = head.Length >= 4 ? BitConverter.ToUInt32(head, 0) : 0;
            return magic == GlbMagic ? Kind.Glb : magic == ZipEntry ? Kind.Usdz : Same(head, FbxRecords.MAGIC) ? Kind.Fbx : Kind.Other;
        }

        // -- what it carries ---------------------------------------------------------------

        /// <summary>The record <paramref name="key"/>'s text as its readers apply it, or null where no carrier states it.</summary>
        /// <param name="key">The record's key (<see cref="UnitytkRecords"/>).</param>
        public string Record(string key) => _records.TryGetValue(key, out string text) ? text : null;

        /// <summary>The names of the files it carries, each once.</summary>
        public IEnumerable<string> Files => _files.Keys;

        /// <summary>
        /// The names it holds no file of because two or more of its files join each (the format's media join: by file name,
        /// lower-cased), each once, as the first of them spells it: a reader names each, and takes none of their bytes.
        /// </summary>
        public IEnumerable<string> Tied
        {
            get
            {
                foreach (var pair in _unheld)
                    if (pair.Value) yield return pair.Key;
            }
        }

        /// <summary>
        /// The bytes of the file named <paramref name="name"/> it carries, joined by file name lower-cased (the format's media
        /// join), or null where it carries none: none too where two of its files join that name.
        /// </summary>
        /// <param name="name">A file's name, extension included.</param>
        /// <exception cref="IOException">The delivery cannot be read any more.</exception>
        public byte[] Bytes(string name)
        {
            if (name == null || !_files.TryGetValue(name, out Span span)) return null;
            using (Stream stream = _open()) return Take(stream, span.start, checked((int)span.length));
        }

        /// <summary>
        /// Whether the bytes of the file named <paramref name="name"/> are not its own but an 8-bit sRGB picture of it: an
        /// HDR map in a GLB, whose readers know no HDR format. The picture's linear texels times <paramref name="scale"/>
        /// are the map.
        /// </summary>
        /// <param name="name">A file's name, extension included, ignoring case.</param>
        /// <param name="mediaType">What the file's view states its bytes are (<c>image/png</c>), a picture or not; null where it states none.</param>
        /// <param name="scale">What gives the map its range back.</param>
        public bool IsPicture(string name, out string mediaType, out double scale)
        {
            Span span = default;
            bool held = name != null && _files.TryGetValue(name, out span);
            mediaType = held ? span.mediaType : null;
            scale = held ? span.scale : 0;
            return scale > 0;
        }

        /// <summary>
        /// A GLB's materials that state an emission strength other than 1 (<c>KHR_materials_emissive_strength</c>), each by
        /// its name, with its <c>emissiveFactor</c> (linear RGB) and that strength: the emission they state is the two
        /// multiplied. None for a material whose factor is black, and none in an FBX or a USDZ, whose emission states its
        /// strength in its color.
        /// </summary>
        public IReadOnlyList<(string material, double[] factor, double strength)> EmissionStrengths => _strengths;

        /// <summary>
        /// Whether <paramref name="text"/> is a value of the scene's own carrier; true too where the file holds no
        /// carrier at all, which cannot tell.
        /// </summary>
        /// <param name="text">A value a carrier of the file holds.</param>
        public bool AtRoot(string text) => !_carried || (text != null && _atRoot.Contains(text));

        /// <summary>
        /// The objects of a model an importer that hands no object's properties on made of this file, each with the id it
        /// carries in it: the one node that stands where the file's object does, named as it and as each above it is. What
        /// stands over the file's own objects is the importer's (its root, the file's one node renamed or kept, a scene's), as
        /// many nodes over each: as many as let the most ids be found, whatever they are named.
        /// </summary>
        /// <param name="nodes">The model's nodes, its root among them.</param>
        /// <param name="nameOf">A node's name.</param>
        /// <param name="parentOf">A node's parent, null at the top.</param>
        public List<(T node, string id)> Objects<T>(IEnumerable<T> nodes, Func<T, string> nameOf, Func<T, T> parentOf) where T : class
        {
            string Under(IEnumerable<string> names, int over) => string.Join("\n", names.Skip(over));
            var all = new List<(T node, List<string> names)>();
            foreach (T node in nodes)
            {
                var names = new List<string>();
                for (T at = node; at != null; at = parentOf(at)) names.Insert(0, nameOf(at));
                all.Add((node, names));
            }
            ILookup<string, string> held = _carrying.ToLookup(h => Under(h.path, _tops.Count == 1 ? 1 : 0), h => h.id);
            return Enumerable.Range(0, all.Max(a => a.names.Count) + 1).Select(over =>
                (from standing in all.Where(a => a.names.Count >= over).GroupBy(a => Under(a.names, over), a => a.node)
                 where standing.Count() == 1 && held[standing.Key].Distinct().Count() == 1  // of two of one place, neither
                 select (standing.First(), held[standing.Key].First())).ToList()).OrderByDescending(found => found.Count).First();
        }

        // -- the carriers ------------------------------------------------------------------

        /// <summary>
        /// Whether a node named <paramref name="name"/> is a carrier: the scene's own
        /// (<see cref="PersistedStrings.Carrier"/>), a referenced module's (<c>NS:data_export</c>), or a numbered
        /// copy an import made (<c>data_export1</c>, <c>data_export.001</c>), a path and a namespace aside. A
        /// property of a record's name on any other node is an artist's, no record.
        /// </summary>
        /// <param name="name">The node's name, or its path.</param>
        public static bool IsCarrier(string name)
        {
            string leaf = RecordNames.Leaf(NodeName(name));
            if (!leaf.StartsWith(PersistedStrings.Carrier, StringComparison.Ordinal)) return false;
            int digits = PersistedStrings.Carrier.Length;
            if (digits == leaf.Length) return true;
            if (leaf[digits] == '.') digits++;
            if (digits == leaf.Length) return false;
            for (int i = digits; i < leaf.Length; i++)
                if (leaf[i] < '0' || leaf[i] > '9') return false;
            return true;
        }

        /// <summary>
        /// Whether a node named <paramref name="name"/> is the scene's own carrier: named exactly
        /// <see cref="PersistedStrings.Carrier"/> and at the root of the file's hierarchy. Every other carrier is a
        /// module's, read only where the scene's own states no such record.
        /// </summary>
        /// <param name="name">The node's name, or its path.</param>
        /// <param name="rootLevel">Whether the node stands at the root of the file.</param>
        public static bool IsSceneCarrier(string name, bool rootLevel)
            => rootLevel && NodeName(name) == PersistedStrings.Carrier;

        // A node's name as the format's guide reads it: the last '|' segment of what names it, a '|' separating a path's
        // nodes. RecordNames.Leaf sets a namespace aside and keeps a path whole, so it comes after this.
        static string NodeName(string name) => name == null ? "" : name.Substring(name.LastIndexOf('|') + 1);

        // One value of the node at a path, in file order: the id it carries, those of a USD skeleton's joints, or a carrier's
        // record, kept by the precedence.
        void Keep(string[] path, bool rootLevel, string key, string text)
        {
            _tops.Add(path[0]);
            if (key == UnitytkRecords.ObjectId) _carrying.Add((text, path));
            if (key == UnitytkRecords.JointIds && Json.Parse(text, false) is Dictionary<string, object> joints)
                foreach (var joint in joints)
                    if (joint.Value is string at) _carrying.Add((joint.Key, path.Concat(at.Split('/')).ToArray()));
            string node = path[path.Length - 1];
            if (string.IsNullOrWhiteSpace(text) || !IsCarrier(node)) return;
            _carried = true;
            bool own = IsSceneCarrier(node, rootLevel);
            if (own) _atRoot.Add(text);
            if (_records.ContainsKey(key) && (!own || _own.Contains(key))) return;
            if (!own && key == Note) return;
            _records[key] = text;
            if (own) _own.Add(key);
        }

        // A file it carries, by its name's last segment: two that join one name hold neither, their bytes alike or not, and
        // their lengths aside (the format's media join, which counts every named view). One it cannot reach (not reached)
        // still takes its name, so it ties as in every reader, and is held by none.
        void Carry(string path, long start, long length, string mediaType = null, double scale = 0, bool reached = true)
        {
            string name = FileNameJoin.FileName(path);
            if (name.Length == 0) return;
            if (_unheld.ContainsKey(name)) _unheld[name] = true;
            else if (_files.TryGetValue(name, out Span first) && _files.Remove(name)) _unheld[first.name] = true;
            else if (!reached) _unheld[name] = false;
            else _files[name] = new Span { name = name, start = start, length = length, mediaType = mediaType, scale = scale };
        }

        /// <summary>
        /// Two names as the format's media join compares them: by their last path segment, both lower-cased
        /// (<see cref="NameCase"/>), as pythontk's <c>GlbMedia.fold</c> (<c>str.lower</c>) and the browser viewer
        /// (<c>toLowerCase</c>) do.
        /// </summary>
        sealed class FileNameJoin : IEqualityComparer<string>
        {
            static readonly char[] Separators = { '/', '\\' };

            internal static readonly FileNameJoin Instance = new FileNameJoin();

            internal static string FileName(string path) => path == null ? "" : path.Substring(path.LastIndexOfAny(Separators) + 1);

            static string Fold(string name) => NameCase.Lower(FileName(name));

            public bool Equals(string a, string b) => string.Equals(Fold(a), Fold(b), StringComparison.Ordinal);

            public int GetHashCode(string name) => StringComparer.Ordinal.GetHashCode(Fold(name));
        }

        // -- an FBX ------------------------------------------------------------------------

        // The names from the top down to the one at a key, its own last.
        static string[] PathOf<TKey>(TKey at, Func<TKey, string> nameOf, Dictionary<TKey, TKey> parents)
        {
            var path = new List<string>();
            var met = new HashSet<TKey>();
            for (bool above = true; above && met.Add(at); above = parents.TryGetValue(at, out at)) path.Insert(0, nameOf(at) ?? "");
            return path.ToArray();
        }

        // Its objects' user properties and its media objects' content, then who stands under whom: the walk ends with the
        // Connections. A file cut short after its Objects still carries its records, each own-named carrier then at the root.
        void ReadFbx(Stream stream)
        {
            var file = new FbxRecords.Source(stream);
            bool wide = file.UInt32(FbxRecords.MAGIC.Length) >= 7500, objects = false;
            long pos = FbxRecords.MAGIC.Length + 4;
            var rows = new List<(long id, string key, string text)>();
            var models = new Dictionary<long, string>();
            var parents = new Dictionary<long, long>();
            try
            {
                while (FbxRecords.Next(file, ref pos, wide, file.Length, out FbxRecords.Head section))
                {
                    if (section.name == "Objects")
                    {
                        foreach (FbxRecords.Head made in FbxRecords.Children(file, section, wide))
                        {
                            if (made.name == "Model") FbxModel(file, made, wide, rows, models);
                            else if (made.name == "Video" || made.name == "Audio") FbxFile(file, made, wide);
                        }
                        objects = true;
                    }
                    else if (section.name == "Connections" && objects)
                    {
                        foreach (FbxRecords.Head row in FbxRecords.Children(file, section, wide))
                        {
                            List<object> wired = FbxRecords.Scalars(file, row);
                            if (wired.Count >= 3 && Text(wired[0]) == "OO" && wired[1] is long child && wired[2] is long parent
                                && models.ContainsKey(parent))
                                parents[child] = parent;
                        }
                        break;
                    }
                }
            }
            catch (FormatException) when (objects)
            {
            }
            foreach (var (id, key, text) in rows) Keep(PathOf(id, m => models[m], parents), !parents.ContainsKey(id), key, text);
        }

        static void FbxModel(FbxRecords.Source file, FbxRecords.Head model, bool wide,
                             List<(long, string, string)> rows, Dictionary<long, string> models)
        {
            List<object> head = FbxRecords.Scalars(file, model);
            long id = head.Count > 0 && head[0] is long stated ? stated : 0;
            string name = models[id] = head.Count > 1 ? FbxName(Text(head[1])) : null;
            foreach (var (key, text) in FbxProperties(file, model, wide))
                if (key == UnitytkRecords.ObjectId || IsCarrier(name)) rows.Add((id, key, text));
        }

        // A media object's bytes, where they lie: its Content, the raw property that holds the file. The file's name is a
        // Video's RelativeFilename, an Audio's RelPath property, never another field or the object's own name.
        void FbxFile(FbxRecords.Source file, FbxRecords.Head media, bool wide)
        {
            bool video = media.name == "Video";
            string named = null;
            long start = 0, length = 0;
            if (!video)
                foreach (var (key, text) in FbxProperties(file, media, wide))
                    if (key == "RelPath") named = text;
            foreach (FbxRecords.Head part in FbxRecords.Children(file, media, wide))
            {
                if (part.name == "Content" && part.propsLength > 5 && (char)file.Byte(part.props) == 'R')
                {
                    start = part.props + 5;
                    length = file.UInt32(part.props + 1);
                    if (start + length > part.end) throw new FormatException("a truncated or corrupt FBX record");
                }
                else if (video && part.name == "RelativeFilename")
                {
                    List<object> stated = FbxRecords.Scalars(file, part);
                    if (stated.Count > 0) named = Text(stated[0]);
                }
            }
            if (length > 0) Carry(named, start, length);  // an object with no Content only refers to a file another embeds
        }

        // The string values of an object's Properties70 rows, in row order.
        static IEnumerable<(string key, string text)> FbxProperties(FbxRecords.Source file, FbxRecords.Head of, bool wide)
        {
            foreach (FbxRecords.Head block in FbxRecords.Children(file, of, wide))
            {
                if (block.name != "Properties70") continue;
                foreach (FbxRecords.Head row in FbxRecords.Children(file, block, wide))
                {
                    List<object> p = FbxRecords.Scalars(file, row);
                    if (p.Count >= 5 && p[0] is byte[] && p[4] is byte[]) yield return (Text(p[0]), Text(p[4]));
                }
            }
        }

        static string Text(object value) => value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : null;

        // The name half of an object's name property ('name', two separator bytes, 'Class').
        static string FbxName(string raw)
        {
            int cut = raw == null ? -1 : raw.IndexOf("\0\u0001", StringComparison.Ordinal);
            return cut < 0 ? raw : raw.Substring(0, cut);
        }

        // -- a GLB -------------------------------------------------------------------------

        void ReadGlb(Stream stream)
        {
            long pos = 12, end = stream.Length, binary = -1;
            string json = null;
            while (pos + 8 <= end && (json == null || binary < 0))
            {
                byte[] head = Take(stream, pos, 8);
                uint size = BitConverter.ToUInt32(head, 0), kind = BitConverter.ToUInt32(head, 4);
                if (pos + 8 + size > end) throw new FormatException("a truncated GLB");
                if (kind == JsonChunk && json == null) json = Encoding.UTF8.GetString(Take(stream, pos + 8, checked((int)size)));
                else if (kind == BinChunk) binary = pos + 8;
                pos += 8 + size;
            }
            if (json == null || !(Json.Parse(json.TrimEnd('\0', ' '), false) is Dictionary<string, object> gltf))
                throw new FormatException("a GLB with no glTF document");
            List<object> nodes = List(gltf, "nodes");
            var parents = new Dictionary<int, int>();
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] is Dictionary<string, object> above)
                    foreach (int child in Indices(above, "children")) parents[child] = i;
            string NameOf(int i) => nodes[i] is Dictionary<string, object> named && named.TryGetValue("name", out object stated) ? stated as string : null;
            HashSet<int> root = GlbRoot(gltf, nodes, parents);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!(nodes[i] is Dictionary<string, object> node) || !(node.TryGetValue("extras", out object held) && held is Dictionary<string, object> extras))
                    continue;
                string[] path = PathOf(i, NameOf, parents);
                foreach (var pair in extras)
                    Keep(path, root.Contains(i), pair.Key,
                         pair.Value is string text ? text : pair.Value is Dictionary<string, object> ? Json.Write(pair.Value) : null);
            }
            foreach (object each in List(gltf, "materials"))
                if (each is Dictionary<string, object> material && Strength(material) is double strength && strength != 1
                    && Factor(material) is double[] factor && (factor[0] > 0 || factor[1] > 0 || factor[2] > 0))
                    _strengths.Add((material.TryGetValue("name", out object named) ? named as string : null, factor, strength));
            if (binary < 0) return;
            // Every named view counts for the join; only buffer 0's, the GLB's own binary chunk, are bytes it reads.
            foreach (object each in List(gltf, "bufferViews"))
                if (each is Dictionary<string, object> view && view.TryGetValue("name", out object named) && named is string file)
                {
                    var stated = view.TryGetValue("extras", out object held) ? held as Dictionary<string, object> : null;
                    object type = null, scale = null;
                    stated?.TryGetValue(UnitytkRecords.GlbMediaType, out type);
                    stated?.TryGetValue(UnitytkRecords.GlbScale, out scale);
                    Carry(file, binary + Number(view, "byteOffset"), Number(view, "byteLength"), type as string, scale is double s ? s : 0,
                          Number(view, "buffer") == 0);
                }
        }

        // The nodes at the root of the document's hierarchy: its scenes' roots (every node no node parents, where it states
        // no scene), a converter's root standing for its children.
        static HashSet<int> GlbRoot(Dictionary<string, object> gltf, List<object> nodes, Dictionary<int, int> parents)
        {
            var roots = new List<int>();
            foreach (object scene in List(gltf, "scenes"))
                if (scene is Dictionary<string, object> stated) roots.AddRange(Indices(stated, "nodes"));
            if (roots.Count == 0) roots.AddRange(Enumerable.Range(0, nodes.Count).Where(i => !parents.ContainsKey(i)));
            var level = new HashSet<int>();
            foreach (int i in roots)
            {
                var node = i >= 0 && i < nodes.Count ? nodes[i] as Dictionary<string, object> : null;
                if (node != null && node.TryGetValue("name", out object name) && name as string == ConverterRoot)
                    level.UnionWith(Indices(node, "children"));
                else level.Add(i);
            }
            return level;
        }

        // The emission strength a glTF material states (KHR_materials_emissive_strength), or null where it states none.
        static double? Strength(Dictionary<string, object> material)
            => material.TryGetValue("extensions", out object held) && held is Dictionary<string, object> extensions
               && extensions.TryGetValue("KHR_materials_emissive_strength", out object stated) && stated is Dictionary<string, object> extension
               && extension.TryGetValue("emissiveStrength", out object strength) && strength is double value
                ? value
                : (double?)null;

        // A glTF material's emissiveFactor, linear RGB: black where it states none, as glTF's default is.
        static double[] Factor(Dictionary<string, object> material)
        {
            var factor = new double[3];
            List<object> stated = List(material, "emissiveFactor");
            for (int c = 0; c < 3 && c < stated.Count; c++)
                if (stated[c] is double value) factor[c] = value;
            return factor;
        }

        static List<object> List(Dictionary<string, object> of, string key)
            => of.TryGetValue(key, out object value) && value is List<object> list ? list : new List<object>();

        static IEnumerable<int> Indices(Dictionary<string, object> of, string key)
        {
            foreach (object value in List(of, key))
                if (value is double index) yield return (int)index;
        }

        static long Number(Dictionary<string, object> of, string key)
            => of.TryGetValue(key, out object value) && value is double number ? (long)number : 0;

        // -- a USDZ ------------------------------------------------------------------------

        // Its entries lie one after another, uncompressed (the format's own rule), the first its root layer.
        void ReadUsdz(Stream stream)
        {
            long pos = 0, end = stream.Length;
            string layer = null;
            for (bool first = true; pos + 30 <= end; first = false)
            {
                byte[] head = Take(stream, pos, 30);
                if (BitConverter.ToUInt32(head, 0) != ZipEntry) break;
                if (BitConverter.ToUInt16(head, 8) != 0 || (BitConverter.ToUInt16(head, 6) & 8) != 0)
                    throw new FormatException("a compressed entry, which a USDZ never holds");
                long size = BitConverter.ToUInt32(head, 22);
                int nameLength = BitConverter.ToUInt16(head, 26), extra = BitConverter.ToUInt16(head, 28);
                long start = pos + 30 + nameLength + extra;
                if (start + size > end) throw new FormatException("a truncated USDZ");
                string name = Encoding.UTF8.GetString(Take(stream, pos + 30, nameLength));
                if (first)
                {
                    byte[] text = Take(stream, start, checked((int)size));
                    if (!name.EndsWith(".usda", StringComparison.OrdinalIgnoreCase) || !Same(text, Encoding.ASCII.GetBytes("#usda ")))
                        throw new FormatException($"its root layer '{name}' is not text, so its records cannot be read without OpenUSD");
                    layer = Encoding.UTF8.GetString(text);
                }
                else if (!_files.ContainsKey(name)) Carry(name, start, size);  // the format states no tie for a package's entries: the first stands
                pos = start + size;
            }
            if (layer == null) throw new FormatException("a USDZ with no root layer");
            foreach (UsdaText.Property property in UsdaText.UserProperties(layer))
                Keep(property.path, property.rootLevel, property.name, property.text);
        }

        // -- bytes -------------------------------------------------------------------------

        static byte[] Take(Stream stream, long start, int count)
        {
            if (start < 0 || start + count > stream.Length) throw new FormatException("a truncated file");
            var bytes = new byte[count];
            stream.Position = start;
            int done = 0, read;
            while (done < count && (read = stream.Read(bytes, done, count - done)) > 0) done += read;
            if (done < count) throw new FormatException("a truncated file");
            return bytes;
        }

        // Whether bytes start with every byte of head.
        static bool Same(byte[] bytes, byte[] head)
        {
            if (bytes.Length < head.Length) return false;
            for (int i = 0; i < head.Length; i++)
                if (bytes[i] != head[i]) return false;
            return true;
        }
    }
}
