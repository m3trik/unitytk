using System;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// glTF 2.0's frame -- the frame every record value is stated in (meters,
    /// right-handed, +Y up, +Z forward, rotations as unit quaternions (x, y, z, w)) --
    /// as Unity's model import lands a delivery: the one conversion every importer
    /// reads a record's values through.
    /// </summary>
    /// <remarks>
    /// <para><b>Axes.</b> Unity is left-handed with +Y up and +Z forward; its FBX import, and
    /// glTFast's of a GLB, convert a right-handed file by mirroring X (measured: a node at
    /// (1, 2, 3) lands at (-1, 2, 3)), so a point or a direction negates its X and a rotation
    /// (x, y, z, w) becomes (x, -y, -z, w). Unity's USD importer, and its FBX one with Bake Axis
    /// Conversion on, mirror Z instead (measured: the node lands at (1, 2, -3)): the same model
    /// turned half way about +Y (<see cref="Turned"/>), its points, directions and rotations read
    /// so. A texture transform's offset moves from glTF's top-left UV origin to Unity's
    /// bottom-left one.</para>
    /// <para><b>Lengths.</b> The import converts the file's unit into every local: with
    /// Convert Units on (<c>useFileScale</c>) a file unit lands as <c>fileScale</c> (the
    /// unit in meters: 0.01 for a centimeter file) times the Scale Factor
    /// (<c>globalScale</c>), so a meter lands as the Scale Factor; with it off a file unit
    /// lands as the Scale Factor alone, and Unity states no file unit then (its
    /// <c>fileScale</c> reads 1: measured, Unity 6000.3), so the frame takes the unit the
    /// file's own header states (its <c>UnitScaleFactor</c>, read by the kernel's
    /// <c>Imports.Frame</c>). A record in glTF's frame states a length one of two ways,
    /// each with its reading: a world length in meters, whatever the file's unit
    /// (<see cref="Meters"/>: the <c>lightmaps</c> and <c>shadows</c> records'), or a
    /// node's local as glTF frames the file (<see cref="Length"/>: the file's own value
    /// x 0.01 whatever its unit, a node above carrying the rest -- the
    /// <c>articulation</c> record's). At Unity's defaults a centimeter file lands both as
    /// meters (<see cref="Default"/>).</para>
    /// <para>Prior art: pythontk's <c>SceneRecords.FRAME</c> declares the frame; Unity
    /// states no conversion of its own for values outside the file (its import
    /// converts the file's nodes and meshes alone), so a reader converts them itself,
    /// here once. Engine-free, held by <c>dotnet test</c>; the editor reads an
    /// importer's three settings into one (the kernel's <c>Imports.Frame</c>).</para>
    /// </remarks>
    public readonly struct GltfFrame
    {
        /// <summary>
        /// The frame of an import whose Convert Units is <paramref name="useFileScale"/>,
        /// its file's unit <paramref name="fileScale"/> meters (Unity's where Convert Units
        /// is on, the file header's where it is off) and its Scale Factor
        /// <paramref name="globalScale"/>; a scale that is not a finite positive number
        /// (none Unity states) reads as 1; <paramref name="turned"/> where it mirrors Z in X's place
        /// (<see cref="Turned"/>).
        /// </summary>
        public GltfFrame(bool useFileScale, double fileScale, double globalScale, bool turned = false)
        {
            Turned = turned;
            _keepsFileUnits = !useFileScale;
            _fileScale = Positive(fileScale);
            _globalScale = Positive(globalScale);
        }

        // Stored so a frame left unset (default(GltfFrame), which skips the constructor)
        // reads as Default: Convert Units on, a centimeter file, Scale Factor 1.
        readonly bool _keepsFileUnits;
        readonly double _fileScale, _globalScale;

        /// <summary>A centimeter file at Unity's defaults (Convert Units on, Scale Factor 1); a frame left unset reads as it.</summary>
        public static GltfFrame Default => new GltfFrame(true, 0.01, 1.0);

        /// <summary>Whether the import mirrors Z in X's place, which lands the model turned half way about +Y.</summary>
        public bool Turned { get; }

        /// <summary>Whether the import converts the file's unit into meters (Convert Units).</summary>
        public bool ConvertsUnits => !_keepsFileUnits;

        /// <summary>The file's unit in meters (Unity's where <see cref="ConvertsUnits"/>, else its header's).</summary>
        public double FileScale => _fileScale > 0.0 ? _fileScale : 0.01;

        /// <summary>The import's Scale Factor.</summary>
        public double GlobalScale => _globalScale > 0.0 ? _globalScale : 1.0;

        /// <summary>One unit of the file as the import's locals: its meters times the Scale Factor where
        /// it converts units, else the Scale Factor alone.</summary>
        public double FileUnitLength => ConvertsUnits ? FileScale * GlobalScale : GlobalScale;

        /// <summary>
        /// A world length in meters (a <c>lightmaps</c> or <c>shadows</c> record's) as the
        /// import's locals: so many of the file's units, each landed as <see cref="FileUnitLength"/> --
        /// a meter as the Scale Factor where it converts units.
        /// </summary>
        public double Meters(double meters) => meters / FileScale * FileUnitLength;

        /// <summary>
        /// A node's local as glTF frames the file (the <c>articulation</c> record's: an FBX's
        /// own value x 0.01) as the import's locals: x 100, then as the import lands a file unit.
        /// </summary>
        public double Length(double length) => length * 100.0 * FileUnitLength;

        /// <summary>A point (x, y, z) in the import's axes: X mirrored, or Z where it is <see cref="Turned"/>.</summary>
        public (double x, double y, double z) Point(double x, double y, double z) => Turned ? (x, y, -z) : (-x, y, z);

        /// <summary>A point stated as three numbers, in the import's axes.</summary>
        public double[] Point(double[] p)
        {
            var (x, y, z) = Point(p[0], p[1], p[2]);
            return new[] { x, y, z };
        }

        /// <summary>A direction stated as three numbers, in the import's axes, mirrored as a point is.</summary>
        public double[] Direction(double[] d) => Point(d);

        /// <summary>A rotation (x, y, z, w) in the import's axes, mirrored as a point is: (x, -y, -z, w), or (-x, -y, z, w)
        /// where it is <see cref="Turned"/>.</summary>
        public (double x, double y, double z, double w) Rotation(double x, double y, double z, double w)
            => Turned ? (-x, -y, z, w) : (x, -y, -z, w);

        /// <summary>A rotation stated as four numbers (x, y, z, w), in the import's axes.</summary>
        public double[] Rotation(double[] q)
        {
            var (x, y, z, w) = Rotation(q[0], q[1], q[2], q[3]);
            return new[] { x, y, z, w };
        }

        /// <summary>
        /// A texture transform's offset (<paramref name="offsetU"/>, <paramref name="offsetV"/>),
        /// its V scale <paramref name="scaleV"/>, from glTF's top-left UV origin to Unity's
        /// bottom-left one: (u, 1 - scaleV - v).
        /// </summary>
        public static (double u, double v) TextureOffset(double offsetU, double offsetV, double scaleV)
            => (offsetU, 1.0 - scaleV - offsetV);

        static double Positive(double scale) => scale > 0.0 && !double.IsInfinity(scale) ? scale : 1.0;
    }
}
