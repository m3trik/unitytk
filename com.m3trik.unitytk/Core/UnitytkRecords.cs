// The record reader every unitytk part reads its scene records with, and the JSON
// it reads them from: engine-free, in the core assembly, so every importer, a built
// player that loads a delivery itself and `dotnet test` read a record the same way.
// Kept in the global namespace: project scripts call it.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

// The tests' delivery builder writes a GLB's transport by the names the readers read it by (GlbMediaType, GlbScale).
[assembly: InternalsVisibleTo("M3trik.Unitytk.Testing")]

/// <summary>
/// The records unitytk reads off a model's <c>data_export</c> carrier. Each
/// key is declared here once, beside the channel it rides and its reader --
/// every importer reads its record under that constant, and m3trik's
/// sync_scene_records.py holds each such line to pythontk's SceneRecords and
/// generates the record's typed reader beside the importer it names -- and so
/// is the one way every reader reads a record (<see cref="Read{T}"/>): through
/// its generated shape, at the version that shape declares. unitytk reads the
/// current standard only: a record of another version, or one that fails its
/// declared shape, is refused, never read through a branch for its shape, and
/// a file written before it is exported again, with the release that writes the
/// version read where the record's declaration names it (<see cref="Since"/>,
/// generated in UnitytkRecords.g.cs).
/// </summary>
public static partial class UnitytkRecords
{
    /// <summary>The animation record: every feature that plays a take reads it, so its reader
    /// sits in the contracts.</summary>
    public const string Animation = "animation";             // channel → AnimationRecord
    public const string Audio = "audio";                     // channel → DeliveredCues
    public const string Lightmaps = "lightmaps";             // channel → LightmapsImporter
    public const string Shadows = "shadows";                 // channel → ShadowPlaneImporter
    public const string Lods = "lods";                       // channel → LodsImporter
    public const string RenderEffects = "render_effects";    // channel → DeliveredEffects
    public const string Articulation = "articulation";       // channel → ArticulationRecord
    /// <summary>The rendering record: two features read it (LooksImporter, LightmapsImporter),
    /// so its reader sits in the contracts.</summary>
    public const string Rendering = "rendering";             // channel → RenderingRecord
    /// <summary>The materials record: two features read it (MaterialsImporter,
    /// RenderEffectsImporter), so its reader sits in the contracts.</summary>
    public const string Materials = "materials";             // channel → MaterialRecord

    /// <summary>The cure for a delivery unitytk cannot read: its file written again.</summary>
    const string Again = "export the delivery again";

    /// <summary>
    /// The warning a <paramref name="key"/> record of <paramref name="version"/>
    /// (0: none stated) gets in <paramref name="where"/> from a reader of
    /// <paramref name="supported"/> alone: an older file is exported again (with
    /// the release that writes <paramref name="supported"/>, where
    /// <see cref="Since"/> names it), a newer one needs a newer unitytk package.
    /// </summary>
    public static string Refusal(string key, int version, int supported, string where)
    {
        string since = Since(key);
        return $"'{where}' carries the {key} record v{version}; unitytk reads v{supported} only, so it is not read -- " +
               (version < supported
                   ? Again + (since != null ? $" with {since} or later." : " from a current DCC exporter.")
                   : "update the com.m3trik.unitytk version in the project's Packages/manifest.json to read it.");
    }

    /// <summary>What a reader says of an object a record names that it does not find in the model, and what helps: another
    /// export only where the file has none.</summary>
    /// <param name="what">What the record points at, by its label (<c>shadow plane 'x''s contact 'y'</c>).</param>
    /// <param name="id">The id the record states for it; empty where the export gave none.</param>
    /// <param name="fallback">What the reader does instead (<c>it is left out</c>).</param>
    public static string Unmet(string what, string id, string fallback)
        => string.IsNullOrEmpty(id)
            ? $"{what}: the file holds no object for it, so {fallback} -- {Again}, that object with it, from a current DCC exporter."
            : $"{what}: no one object of the model carries its id, so {fallback} -- the import left it out, it was deleted, or several are as near.";

    /// <summary>
    /// The <paramref name="key"/> record <paramref name="json"/> holds, read
    /// through its declared shape by <paramref name="read"/> -- the record's
    /// generated <c>Shape.Payload.Read</c> -- when it is of
    /// <paramref name="current"/>, the version that shape declares (the
    /// record's generated <c>CurrentVersion</c>). Else null, and
    /// <paramref name="refusal"/> says why and what to do: text that is not
    /// JSON, a record of another version (<see cref="Refusal"/>), or one that
    /// fails its declared shape -- nothing of it is read, never half of it.
    /// Empty <paramref name="json"/> is no record: null, and no refusal.
    /// </summary>
    /// <param name="where">The file, for the refusal.</param>
    public static T Read<T>(string key, string json, int current, Func<object, T> read,
                            string where, out string refusal) where T : class
    {
        refusal = null;
        if (string.IsNullOrEmpty(json)) return null;
        object record;
        try
        {
            record = M3trik.Unitytk.Core.Json.Parse(json, false);
        }
        catch (FormatException e)
        {
            refusal = $"'{where}' carries the {key} record, which is not JSON ({e.Message}), so it is not read -- " +
                      Again + " from a current DCC exporter.";
            return null;
        }
        int version = VersionOf(record);
        if (version != current)
        {
            refusal = Refusal(key, version, current, where);
            return null;
        }
        try
        {
            return read(record);
        }
        catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException)
        {
            refusal = $"'{where}' carries the {key} record v{version}, which fails its declared shape ({e.Message}), " +
                      "so it is not read -- " + Again + " from a current DCC exporter.";
            return null;
        }
    }

    /// <summary>
    /// The record <paramref name="key"/> a node's user properties hold: the value
    /// of the property named exactly <paramref name="key"/> (one key per record, in
    /// every file: one of another case is another tool's), a string that is not
    /// empty. The one rule every record source reads a node by.
    /// </summary>
    public static bool TryGetProperty(string[] names, object[] values, string key, out string json)
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (string.Equals(names[i], key, StringComparison.Ordinal))
            {
                json = values[i] as string;
                return !string.IsNullOrEmpty(json);
            }
        }
        json = null;
        return false;
    }

    /// <summary>
    /// The version <paramref name="record"/> -- parsed by
    /// <see cref="M3trik.Unitytk.Core.Json.Parse(string, bool)"/>, every number a double -- states under <c>version</c>, the key
    /// every record states it under: 0 when it states none or is no object, -1
    /// when it is not a whole number. Neither is a version any reader reads.
    /// </summary>
    public static int VersionOf(object record)
    {
        if (!(record is IDictionary<string, object> fields)
            || !fields.TryGetValue("version", out object stated) || stated == null)
            return 0;
        return stated is double d && d == Math.Floor(d) && Math.Abs(d) <= int.MaxValue ? (int)d : -1;
    }
}
