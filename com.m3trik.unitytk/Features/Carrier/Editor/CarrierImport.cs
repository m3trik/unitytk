// ----------------------------------------------------------------------------
// The record carrier's readers during an import (the carrier feature's editor
// part, M3trik.Unitytk.Carrier.Editor): a data_export node's channels by the
// precedence pythontk reads them by, a model's media folder and the embedded
// files a channel names, extracted after the batch (UnitytkImportConfigurator)
// or as an action asks. Its provider,
// CarrierRecords, serves every importer through them. Every record's key and
// the one way a record is read are the core's (Core/UnitytkRecords.cs).
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Carrier;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The carrier's readers during an import: a <c>data_export</c> node's channels, and
/// a model's media folder and its embedded files, extracted after the batch
/// (<see cref="ApplyPending"/>, from <see cref="UnitytkImportConfigurator"/>) or as an
/// action asks for them (<see cref="ExtractEmbeddedFiles"/>).
/// The carrier feature's provider (<see cref="M3trik.Unitytk.Carrier.CarrierRecords"/>)
/// serves every importer through them, as the records and media contracts; the
/// global name is kept, since verifiers and project scripts name it.
/// </summary>
/// <remarks>
/// Prior art: Unity hands a model's user properties to
/// <c>OnPostprocessGameObjectWithUserProperties</c>; its
/// <c>ModelImporter.ExtractTextures</c> writes over a same-named file in place, takes no
/// sound out of FBX's own slot for one (measured, 6000.3) and reads no other format, so
/// the files come out through the core's reader (<see cref="DeliveryFile"/>) into
/// a folder of the model's own, where an extraction never takes another file's GUID. A
/// reimport is legal only from <c>OnPostprocessAllAssets</c>.
/// </remarks>
public static class CarrierImport
{
    /// <summary>Whether an FBX user-property array holds a property named exactly <paramref name="attr"/>, as a record's key is read (<see cref="UnitytkRecords.TryGetProperty"/>).</summary>
    public static bool HasProp(string[] names, string attr)
    {
        for (int i = 0; i < names.Length; i++)
            if (string.Equals(names[i], attr, StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary>The scene's own carrier node: <c>data_export</c>, no namespace, at the
    /// root of the file (<see cref="DeliveryFile.IsSceneCarrier"/>).</summary>
    public const string CARRIER = PersistedStrings.Carrier;

    /// <summary>
    /// Keep <paramref name="value"/>, read off <paramref name="carrier"/>, as
    /// <paramref name="assetPath"/>'s channel value in <paramref name="pending"/>
    /// -- by the reader precedence the GLB applier follows (pythontk
    /// <c>_Sidecar._data_export_carrier</c>), so the two deliverables of one
    /// export read the same record. A delivery states every record on one
    /// carrier; an older one of an assembly carries one <c>NS:data_export</c> per
    /// referenced module (or a grouped module's own-named <c>data_export</c> under its
    /// group) beside the scene's own, in whatever order the writer put them: the
    /// scene's own wins
    /// (<see cref="DeliveryFile.IsSceneCarrier"/>: the root-level one, a top-level
    /// child of the model) -- the first of them, as pythontk keeps it
    /// (<c>FbxMedia._applied_channels</c>) and <see cref="CarrierFile"/> -- and a
    /// module's is kept only where the scene's carries no such channel, the first
    /// met. Unity hands the nodes over before it parents the model's hierarchy, so
    /// an own-named node is the scene's only where the file's root carrier holds
    /// <paramref name="value"/> too (<see cref="CarrierFile.AtRoot"/>, which reads
    /// the file's hierarchy). A node that is no carrier (<see cref="DeliveryFile.IsCarrier"/>:
    /// an artist's custom attribute of a record's name) is never read, on any channel.
    /// </summary>
    public static void Collect(
        Dictionary<string, string> pending, string assetPath, GameObject carrier, string value)
    {
        if (carrier == null || !DeliveryFile.IsCarrier(carrier.name)) return;
        var parent = carrier.transform.parent;
        bool own = DeliveryFile.IsSceneCarrier(carrier.name, parent == null || parent.parent == null)
                   && CarrierFile.AtRoot(assetPath, value);
        if (pending.TryGetValue(assetPath, out var held)
            && (!own || (held != null && _fromOwn.TryGetValue(held, out _))))
            return;  // held already: a module's yields to the scene's own, the first own stands
        pending[assetPath] = value;
        if (own && value != null && !_fromOwn.TryGetValue(value, out _))
            _fromOwn.Add(value, _fromOwn);
    }

    // The values Collect kept from the scene's own carrier, by the string itself:
    // whether the one a channel holds came from it is what decides whether a later
    // own carrier may replace it -- every importer resets its pending value per
    // import, so nothing of an earlier import is consulted. Weak, so a value an
    // importer drops is never held here.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, object> _fromOwn =
        new System.Runtime.CompilerServices.ConditionalWeakTable<string, object>();

    /// <summary>The string an FBX user-property array holds under the key <paramref name="attr"/>, exactly (<see cref="UnitytkRecords.TryGetProperty"/>).</summary>
    public static bool TryGetProp(
        string[] names, object[] values, string attr, out string value)
        => UnitytkRecords.TryGetProperty(names, values, attr, out value);

    // The objects the running import of each model handed over with an id.
    static readonly Dictionary<string, List<(Transform node, string id)>> _carrying =
        new Dictionary<string, List<(Transform, string)>>(StringComparer.Ordinal);

    /// <summary>Keep the id <paramref name="node"/> of the model at <paramref name="assetPath"/> carries, where its user properties hold one.</summary>
    internal static void Carry(string assetPath, GameObject node, string[] names, object[] values)
    {
        if (!TryGetProp(names, values, UnitytkRecords.ObjectId, out string id)) return;
        if (!_carrying.TryGetValue(assetPath, out var held)) _carrying[assetPath] = held = new List<(Transform, string)>();
        held.Add((node.transform, id));
    }

    /// <summary>
    /// The objects of the model <paramref name="root"/>, made of the delivery at <paramref name="assetPath"/>, by the ids they
    /// carry: those its running FBX import handed over; else (a placed model, or another importer's, which hands no object's
    /// properties on) those standing where the file's objects do (<see cref="DeliveryFile.Objects{T}"/>). A placed model's is
    /// what its asset's is, so one renamed there is found still, and one deleted there leaves its id to no other.
    /// </summary>
    internal static RecordIds<Transform> Objects(Transform root, string assetPath)
    {
        var held = _carrying.TryGetValue(assetPath, out var all) ? all.FindAll(h => h.node != null && h.node.IsChildOf(root))
                                                                 : new List<(Transform node, string id)>();
        if (held.Count == 0 && CarrierFile.At(assetPath) is DeliveryFile file)
        {
            Transform Made(Transform t)
            {
                // Not ...FromSourceAtPath: that finds nothing in a model a ScriptedImporter made (measured, 6000.3.10f1).
                Transform own = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t);
                return own != null && AssetDatabase.GetAssetPath(own) == assetPath ? own : t;
            }
            var made = file.Objects(Made(root).GetComponentsInChildren<Transform>(true), t => t.name, t => t.parent).ToLookup(o => o.node, o => o.id);
            held = root.GetComponentsInChildren<Transform>(true).SelectMany(node => made[Made(node)].Select(id => (node, id))).ToList();
        }
        return new RecordIds<Transform>(held, t => t.parent);
    }

    // ---- Embedded media --------------------------------------------------
    //
    // Nothing here touches a model's import settings: a channel needs no setting of
    // Unity's importer (FBX user properties reach OnPostprocessGameObjectWithUserProperties
    // with Unity's defaults, verified against a live batch 6000.3), so a user's own stay
    // exactly as they had them.

    // Each model asked for, with the files its channels named.
    static readonly Dictionary<string, List<string>> _toExtract = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    static bool _applying;

    // Model versions (path, write time, size) this PROJECT already asked to
    // have extracted, each with the files its extraction produced: a name the
    // FBX does not carry stays missing after the extraction, and must not ask
    // again on every reimport. Kept in Library/ (per project, never versioned)
    // rather than for one editor session: a later session's reimport (a
    // package update, Reimport All) asked again, and each extraction overwrote
    // the files beside the model, a touched-up one included. One line per
    // model, its latest version, then a tab before each file its extraction
    // wrote (a tab alone: it wrote none). A version asks once more only when a
    // file it wrote is gone -- a sample folder re-imported whole takes the
    // files and keeps the model's bytes (measured 2026-11-07) -- or when the
    // line names no files yet (its extraction has not run). A Library rebuild
    // forgets it and extracts once more.
    const string EMBEDDED_REQUESTED = PersistedStrings.EmbeddedRequestedMemo;
    // Version key -> the files its extraction wrote; null while none are recorded.
    static Dictionary<string, string[]> _embeddedRequested;

    static Dictionary<string, string[]> Requested()
    {
        if (_embeddedRequested != null) return _embeddedRequested;
        _embeddedRequested = new Dictionary<string, string[]>(StringComparer.Ordinal);
        try
        {
            if (File.Exists(EMBEDDED_REQUESTED))
                foreach (var line in File.ReadAllLines(EMBEDDED_REQUESTED))
                {
                    if (line.Length == 0) continue;
                    string[] parts = line.Split('\t');
                    var wrote = new List<string>();
                    for (int i = 1; i < parts.Length; i++)
                        if (parts[i].Length > 0) wrote.Add(parts[i]);
                    _embeddedRequested[parts[0]] = parts.Length == 1 ? null : wrote.ToArray();
                }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return _embeddedRequested;
    }

    static void SaveRequested()
    {
        var lines = new List<string>();
        foreach (var pair in Requested())
            lines.Add(pair.Value == null ? pair.Key : pair.Key + "\t" + string.Join("\t", pair.Value));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(EMBEDDED_REQUESTED));
            File.WriteAllLines(EMBEDDED_REQUESTED, lines);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Remember that <paramref name="assetPath"/>'s version
    /// <paramref name="key"/> asked; false when it already had and every file
    /// its extraction wrote is still there.</summary>
    static bool RememberRequest(string assetPath, string key)
    {
        var requested = Requested();
        if (requested.TryGetValue(key, out var wrote) && wrote != null
            && Array.TrueForAll(wrote, File.Exists))
            return false;
        string prefix = assetPath + "|";
        foreach (var old in new List<string>(requested.Keys))
            if (old.StartsWith(prefix, StringComparison.Ordinal)) requested.Remove(old);
        requested[key] = null;
        SaveRequested();
        return true;
    }

    /// <summary>Record the files the extraction of the model at
    /// <paramref name="assetPath"/> wrote, on its version's line.</summary>
    static void RememberWritten(string assetPath, IEnumerable<string> written)
    {
        string prefix = assetPath + "|";
        var requested = Requested();
        foreach (var key in new List<string>(requested.Keys))
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
            requested[key] = new List<string>(written).ToArray();
            SaveRequested();
            return;
        }
    }

    // The files this import's channels named (RequestEmbeddedFiles), per model:
    // what its import depends on, there yet or not (AskedPaths).
    static readonly Dictionary<string, List<string>> _named =
        new Dictionary<string, List<string>>(StringComparer.Ordinal);

    // The model whose extraction runs now: the imports it brings on its way
    // (a file landing is a dependency changing) never ask again meanwhile.
    static string _extracting;

    /// <summary>Forget what an earlier import of the model at <paramref name="assetPath"/> named and handed over: its import starts.</summary>
    public static void BeginImport(string assetPath)
    {
        _named.Remove(assetPath);
        _carrying.Remove(assetPath);
    }

    /// <summary>
    /// Each path where a file this import of the model at
    /// <paramref name="assetPath"/> named lands or is looked for -- each of its
    /// <see cref="MediaFolders"/> -- whether it is there yet or not; the list
    /// forgotten. The configurator makes the import depend on each
    /// (<see cref="UnitytkImportConfigurator"/>), so the import that asked for
    /// the files depends on them as the one that binds them does: Unity reuses
    /// a cached import whose dependencies still match (measured 2026-11-07),
    /// and an import that depended on none of them came back from the cache --
    /// its set empty, no import run -- whenever one the next import bound
    /// changed (its import settings), across editor sessions alike. A name
    /// with no extension (a stem) has no one path, and is left out.
    /// </summary>
    public static List<string> AskedPaths(string assetPath)
    {
        var paths = new List<string>();
        if (!_named.TryGetValue(assetPath, out var names)) return paths;
        _named.Remove(assetPath);
        foreach (var dir in MediaFolders(assetPath))
            foreach (var name in names)
                if (Path.HasExtension(name))
                    paths.Add((dir.Length > 0 ? dir + "/" : "") + Path.GetFileName(name));
        return paths;
    }

    /// <summary>
    /// The models whose extraction wrote one of <paramref name="deleted"/>
    /// (asset paths) and whose import has not asked for them again since,
    /// reimported: one Unity took from its cache as it stands (a sample folder
    /// re-imported whole while no editor ran, the model's bytes unchanged:
    /// measured 2026-11-07) runs no importer to ask. Their import asks once
    /// more (<see cref="RememberRequest"/>). Called from
    /// <see cref="UnitytkImportConfigurator"/>, where a reimport is legal.
    /// </summary>
    public static void ReimportModelsMissing(string[] deleted)
    {
        if (deleted == null || deleted.Length == 0) return;
        var gone = new HashSet<string>(deleted, StringComparer.OrdinalIgnoreCase);
        var models = new List<string>();
        foreach (var pair in Requested())
        {
            string model = pair.Key.Substring(0, pair.Key.IndexOf('|'));
            // A line that names no files has asked again already (or never extracted).
            if (pair.Value != null && Array.Exists(pair.Value, gone.Contains) && File.Exists(model) && !models.Contains(model))
                models.Add(model);
        }
        foreach (var model in models)
        {
            ImportLog.Info(model, "a file its extraction wrote was deleted -- reimporting it, which extracts it again.");
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
        }
    }

    /// <summary>
    /// The channels of the model at <paramref name="assetPath"/> name these
    /// files, which the delivery embeds (a record's every file rides inside it).
    /// Unity holds an FBX's embedded media only once extracted -- never as sub-assets,
    /// and stock import binds none (measured: 2022.3 and 6000.3, 2026-10-05). Ask for
    /// them to be extracted after the import batch into the model's media folder --
    /// beside it, unless it shares its folder (<see cref="MediaFolder"/>) --
    /// when the model does not hold one: <paramref name="holds"/> says, for
    /// an importer with a rule of its own (the audio importer's content
    /// digests), else <see cref="HoldsCurrent"/> -- its own copy there, no
    /// older than the model; an older one is a re-export's. Where the files
    /// land is the extraction's to decide, from the names that land
    /// (<see cref="ApplyPending"/>): never over a file the
    /// model did not extract. A name with no extension matches the file of
    /// that stem (an audio cue's sound names its file, extension included).
    /// Once per version of the model (and media folder) per project, and once
    /// more whenever a file its extraction wrote is gone; true when this call asked.
    /// </summary>
    public static bool RequestEmbeddedFiles(
        string assetPath, IEnumerable<string> names, Func<string, bool> holds = null)
    {
        var model = new FileInfo(assetPath);
        if (!model.Exists) return false;
        var asked = new List<string>();
        foreach (var name in names)
            if (!string.IsNullOrEmpty(name)) asked.Add(name);
        if (!_named.TryGetValue(assetPath, out var named)) _named[assetPath] = named = new List<string>();
        foreach (var name in asked)
            if (!named.Contains(name)) named.Add(name);
        string media = MediaFolder(assetPath);
        holds = holds ?? (n => HoldsCurrent(assetPath, n));
        bool stale = false;
        foreach (var name in asked)
        {
            if (holds(name)) continue;
            stale = true;
            break;
        }
        // Its extraction is under way: the files land one by one.
        if (stale && _extracting == assetPath) return true;
        // A media folder apart (the model shares its folder, or has one of its
        // own) is part of the key: a model that comes to share its folder asks
        // once more for the same version, into its new folder -- the version
        // alone answered "asked" and its media stayed where a neighbor's could
        // be bound. A model alone keeps the key it always had.
        string folder = FolderOf(assetPath);
        string key = assetPath + "|" + model.LastWriteTimeUtc.Ticks + "|" + model.Length
                     + (media == folder ? "" : "|" + media);
        if (!stale || !RememberRequest(assetPath, key))
            return false;
        Ask(assetPath, asked);
        return true;
    }

    // Each channel of one import names its own files.
    static void Ask(string assetPath, List<string> names)
    {
        if (!_toExtract.TryGetValue(assetPath, out var held)) _toExtract[assetPath] = held = new List<string>();
        foreach (var name in names)
            if (!held.Contains(name)) held.Add(name);
    }

    /// <summary>
    /// <see cref="RequestEmbeddedFiles"/>, extracted now: for an action on a placed model, outside any import, so
    /// whatever the version asked before. A model Unity's FBX importer makes is reimported once, as a batch's end does
    /// it; another importer's is left as it is. True when one of the files was not held. Where the action's run
    /// <paramref name="asked"/> to write them, that is its word of it and the extraction logs no line of its own; else
    /// (a run with no context) it logs its line. A file it cannot write is the action's to say (<see cref="Unextractable"/>).
    /// </summary>
    public static bool ExtractEmbeddedFiles(string assetPath, IEnumerable<string> names, Func<string, bool> holds = null, bool asked = false)
    {
        holds = holds ?? (n => HoldsCurrent(assetPath, n));
        var missing = new List<string>();
        foreach (var name in names)
            if (!string.IsNullOrEmpty(name) && !holds(name)) missing.Add(name);
        if (missing.Count == 0 || !File.Exists(assetPath)) return false;
        Ask(assetPath, missing);
        ApplyPending(assetPath, asked);
        return true;
    }

    /// <summary>
    /// Whether the delivery at <paramref name="assetPath"/> holds the file <paramref name="name"/> (by stem when it has no
    /// extension) as one an extraction can write: a map held as a picture Unity cannot make it of (<see cref="MapPicture"/>)
    /// is not. Says nothing: why one is not is <see cref="Unextractable"/>.
    /// </summary>
    public static bool Embeds(string assetPath, string name)
    {
        DeliveryFile file = CarrierFile.At(assetPath);
        if (file == null || string.IsNullOrEmpty(name)) return false;
        foreach (string held in file.Files)
            if (Named(name, held) && Writable(file, held)) return true;
        return false;
    }

    /// <summary>
    /// Why the files <paramref name="names"/> (each by stem where it has no extension) the delivery at
    /// <paramref name="assetPath"/> holds as pictures an extraction cannot make them of, or under a name more than one of
    /// its files join (it holds none of them: <see cref="CarrierFile.Tied"/>), are not extracted, in a sentence for each cause
    /// naming every one, with what the file's writer does; null where it holds none such.
    /// </summary>
    public static string Unextractable(string assetPath, IEnumerable<string> names)
    {
        DeliveryFile file = CarrierFile.At(assetPath);
        if (file == null) return null;
        var wanted = new List<string>(names);
        var refused = new List<(string name, string mediaType)>();
        foreach (string held in file.Files)
            if (wanted.Exists(n => !string.IsNullOrEmpty(n) && Named(n, held)) && file.IsPicture(held, out string mediaType, out _)
                && !MapPicture.Reads(held, mediaType))
                refused.Add((held, mediaType));
        var tied = new List<string>();
        foreach (string name in file.Tied)
            if (wanted.Exists(n => !string.IsNullOrEmpty(n) && Named(n, name))) tied.Add(name);
        string pictures = refused.Count == 0 ? null : MapPicture.Refusal(refused), named = CarrierFile.Tied(tied);
        return pictures == null ? named : named == null ? pictures : pictures + " " + named;
    }

    /// <summary>
    /// True when the media folder of the model at <paramref name="assetPath"/>
    /// (<see cref="MediaFolder"/>) holds its own copy (<see cref="IsOwnMedia"/>)
    /// of the file <paramref name="name"/> -- by stem when the name has no
    /// extension, any of that stem -- no older than the model, or with the very bytes it
    /// holds: a copy of other ones an older version of it extracted is replaced. A same-named file
    /// it did not extract -- a library's, newer than it or not -- is not its
    /// own: it is asked for, and lands in its folder of its own.
    /// </summary>
    public static bool HoldsCurrent(string assetPath, string name)
    {
        string folder = MediaFolder(assetPath);
        var model = File.GetLastWriteTimeUtc(assetPath);
        foreach (var copy in Copies(folder, Path.GetFileName(name)))
            if (IsOwnMedia(assetPath, folder + "/" + copy.Name) && (copy.LastWriteTimeUtc >= model || IsUnchanged(assetPath, model, copy)))
                return true;
        return false;
    }

    // The copies compared with their model this session, each by both files' times: a map held as a picture is made to be compared.
    static readonly Dictionary<(string, DateTime, string, DateTime), bool> _unchanged = new Dictionary<(string, DateTime, string, DateTime), bool>();

    // Whether an extraction would write the bytes the copy has already: a re-export that changed none of them.
    static bool IsUnchanged(string assetPath, DateTime model, FileInfo copy)
    {
        var key = (assetPath, model, copy.FullName, copy.LastWriteTimeUtc);
        if (_unchanged.TryGetValue(key, out bool same)) return same;
        DeliveryFile file = CarrierFile.At(assetPath);
        string held = null;
        foreach (string name in file?.Files ?? Array.Empty<string>())
            if (string.Equals(name, copy.Name, StringComparison.OrdinalIgnoreCase)) held = name;
        byte[] written = held == null ? null : Written(file, held, assetPath);
        return _unchanged[key] = written != null && written.AsSpan().SequenceEqual(File.ReadAllBytes(copy.FullName));
    }

    /// <summary>The suffix of a model's own media folder (<see cref="MediaFolder"/>).</summary>
    public const string MEDIA_FOLDER_SUFFIX = PersistedStrings.MediaFolderSuffix;

    /// <summary>
    /// Where the embedded media of the model at <paramref name="assetPath"/> are
    /// extracted: beside it when it is the only delivery in its folder, else in a
    /// folder of its own beside it, <c>&lt;model&gt;_Media</c>, and there once
    /// it has one. Records name their files by file name, and two deliverables
    /// in one folder can name different files alike -- a standard and a moody
    /// bake of one room both embed <c>Room_Lightmap.exr</c> -- so beside them
    /// the second bound the first's, its walls sampling another bake's cells
    /// (2026-10-19). A model that comes to share its folder moves its media on
    /// its next import; so does one whose media would land beside it on a
    /// file it did not extract (<see cref="ApplyPending"/>).
    /// </summary>
    public static string MediaFolder(string assetPath)
    {
        string own = OwnMediaFolder(assetPath);
        return SharesFolder(assetPath) || Directory.Exists(own) ? own : FolderOf(assetPath);
    }

    /// <summary>The model's folder of its own, <c>&lt;model&gt;_Media</c>, beside it (<see cref="Imports.Beside"/>).</summary>
    static string OwnMediaFolder(string assetPath) => Imports.Beside(assetPath, MEDIA_FOLDER_SUFFIX);

    static string FolderOf(string assetPath)
        => (Path.GetDirectoryName(assetPath) ?? "").Replace('\\', '/');

    // A file beside a model is its own only when it put the file there: each
    // file it extracts beside itself is marked so in its importer's userData --
    // the .meta, versioned with the project, so every checkout and a rebuilt
    // Library agree, and a move keeps it -- by the model's GUID. A file
    // extracted before 2026-10-31 carries no mark, so the first extraction
    // that lands on one goes to the model's folder of its own instead.
    const string EXTRACTED_BY = PersistedStrings.ExtractedByMark;

    static string ExtractedMark(string modelAssetPath)
        => EXTRACTED_BY + AssetDatabase.AssetPathToGUID(modelAssetPath);

    /// <summary>
    /// True when the file at <paramref name="fileAssetPath"/> is the model at
    /// <paramref name="modelAssetPath"/>'s own media: in its folder of its own
    /// (<c>&lt;model&gt;_Media</c>), or beside it and extracted there by it --
    /// not another model's file or a library's that only shares its name.
    /// </summary>
    public static bool IsOwnMedia(string modelAssetPath, string fileAssetPath)
    {
        string dir = FolderOf(fileAssetPath);
        if (dir == OwnMediaFolder(modelAssetPath)) return true;
        if (dir != FolderOf(modelAssetPath)) return false;
        var importer = AssetImporter.GetAtPath(fileAssetPath);
        return importer != null && importer.userData == ExtractedMark(modelAssetPath);
    }

    /// <summary>
    /// True when an extraction may rewrite the file at
    /// <paramref name="fileAssetPath"/>: one a model extracted beside itself
    /// (marked), or one in a model's folder of its own. Its model's re-export
    /// writes it over in place, and its folder of its own can go -- so a
    /// same-named file a model reuses is never another's extraction.
    /// </summary>
    public static bool IsExtractedMedia(string fileAssetPath)
    {
        var importer = AssetImporter.GetAtPath(fileAssetPath);
        if (importer != null && importer.userData != null
            && importer.userData.StartsWith(EXTRACTED_BY, StringComparison.Ordinal))
            return true;
        string dir = FolderOf(fileAssetPath);
        string parent = FolderOf(dir);
        if (!dir.EndsWith(MEDIA_FOLDER_SUFFIX, StringComparison.Ordinal) || !Directory.Exists(parent)) return false;
        foreach (var path in Directory.GetFiles(parent))
            if (Imports.IsDelivery(path)
                && string.Equals(OwnMediaFolder(path.Replace('\\', '/')), dir, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>True when <paramref name="fileAssetPath"/> lies in the model at
    /// <paramref name="modelAssetPath"/>'s folder of its own,
    /// <c>&lt;model&gt;_Media</c> -- where every extraction first imports its
    /// files (<see cref="ExtractBeside"/>), so a channel that sets a file's
    /// first-import settings by name finds the model's own there, and a move
    /// beside the model keeps them (the .meta goes with it). Not the folder the
    /// model sits in: a same-named file dropped there is not the model's.</summary>
    public static bool InOwnMediaFolder(string modelAssetPath, string fileAssetPath)
        => string.Equals(FolderOf(fileAssetPath), OwnMediaFolder(modelAssetPath),
                         StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the model at <paramref name="modelAssetPath"/> may bind the
    /// file at <paramref name="fileAssetPath"/>, a same-named one found by
    /// name: its own (<see cref="IsOwnMedia"/>), or one nothing will rewrite or
    /// take away -- never another model's extraction
    /// (<see cref="IsExtractedMedia"/>: its re-export overwrites it in place,
    /// or its folder of its own goes), nor an unmarked file lying beside
    /// another FBX: one an older release extracted there, which reads as no
    /// model's and is deleted as that model's leftover.
    /// </summary>
    public static bool IsReusableBy(string modelAssetPath, string fileAssetPath)
    {
        if (IsOwnMedia(modelAssetPath, fileAssetPath)) return true;
        if (IsExtractedMedia(fileAssetPath)) return false;
        string dir = FolderOf(fileAssetPath);
        if (!Directory.Exists(dir)) return true;
        foreach (var path in Directory.GetFiles(dir))
            if (Imports.IsDelivery(path)
                && !string.Equals(path.Replace('\\', '/'), modelAssetPath, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    /// <summary>The asset paths of the model at <paramref name="assetPath"/>'s
    /// own copies (<see cref="IsOwnMedia"/>) of the file <paramref name="name"/>
    /// in its media folder (<see cref="MediaFolder"/>) -- every one of that stem
    /// when the name has no extension.</summary>
    public static IEnumerable<string> OwnMediaCopies(string assetPath, string name)
    {
        string folder = MediaFolder(assetPath);
        foreach (var copy in Copies(folder, Path.GetFileName(name)))
        {
            string path = folder + "/" + copy.Name;
            if (IsOwnMedia(assetPath, path)) yield return path;
        }
    }


    /// <summary>
    /// The folders a model's files are looked for in, nearest first: its media
    /// folder (<see cref="MediaFolder"/>), then the folder it sits in -- where a
    /// map copied in by hand, or extracted before the model shared its folder,
    /// still lies.
    /// </summary>
    public static string[] MediaFolders(string assetPath)
    {
        string media = MediaFolder(assetPath);
        string folder = (Path.GetDirectoryName(assetPath) ?? "").Replace('\\', '/');
        return media == folder ? new[] { folder } : new[] { media, folder };
    }

    /// <summary>True when another delivery sits in the folder of <paramref name="assetPath"/>.</summary>
    static bool SharesFolder(string assetPath)
    {
        string folder = Path.GetDirectoryName(assetPath);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return false;
        int models = 0;
        foreach (var path in Directory.GetFiles(folder))
            if (Imports.IsDelivery(path) && ++models > 1)
                return true;
        return false;
    }

    /// <summary>Every file in <paramref name="folder"/> named <paramref name="name"/>
    /// -- every one of that stem when the name has no extension.</summary>
    static IEnumerable<FileInfo> Copies(string folder, string name)
    {
        if (!Directory.Exists(folder)) yield break;
        bool stem = !Path.HasExtension(name);
        foreach (var path in Directory.GetFiles(folder))
        {
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string compared = stem ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            if (string.Equals(compared, name, StringComparison.OrdinalIgnoreCase))
                yield return new FileInfo(path);
        }
    }

    /// <summary>The asset path of the file in <paramref name="folder"/> whose
    /// name is <paramref name="fileName"/>, ignoring case as the file systems
    /// Unity extracts onto do; null when there is none.</summary>
    static string FileIn(string folder, string fileName)
    {
        foreach (var copy in Copies(folder, fileName))
            if (Path.HasExtension(fileName) || !Path.HasExtension(copy.Name))
                return folder + "/" + copy.Name;
        return null;
    }

    /// <summary>Every file in <paramref name="folder"/> but the .meta files, by
    /// asset path, with its size and write time: what an extraction wrote.</summary>
    static Dictionary<string, string> FolderState(string folder)
    {
        var state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.GetFiles(folder))
        {
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            var info = new FileInfo(path);
            state[path.Replace('\\', '/')] = info.Length + ":" + info.LastWriteTimeUtc.Ticks;
        }
        return state;
    }

    /// <summary>
    /// Extract the embedded media of the model at <paramref name="assetPath"/>
    /// -- the only delivery in its folder, with no folder of its own -- beside it,
    /// never over a file it did not extract. Written in place, a file takes
    /// the GUID of one already there: another model's
    /// door.wav or a library's wood.png would take the model's bytes for
    /// everything bound to it. So the files land first in a folder of the
    /// model's own, <c>&lt;model&gt;_Media</c>, where they are imported (the
    /// first-import settings a channel gives a file are set there:
    /// <see cref="InOwnMediaFolder"/>), and the exact names that landed decide.
    /// One that names a file beside the model it did not extract
    /// (<see cref="IsOwnMedia"/>) keeps the folder, and the model's media in it.
    /// Else each moves beside the model: a new one, marked its own (its import
    /// settings move with it); one it extracted before takes the new bytes in
    /// place, its GUID and settings kept. The folder goes. Returns what was
    /// done, for the log; null when nothing changed. Each file it leaves the
    /// model is added to <paramref name="wrote"/>.
    /// </summary>
    static string ExtractBeside(string assetPath, List<string> names, List<string> wrote)
    {
        string beside = FolderOf(assetPath);
        string staging = OwnMediaFolder(assetPath);
        List<string> landed = ExtractInto(staging, assetPath, names);
        if (landed.Count == 0) return null;
        foreach (var path in landed)
        {
            string there = FileIn(beside, Path.GetFileName(path));
            if (there != null && !IsOwnMedia(assetPath, there))
            {
                wrote.AddRange(landed);
                return $"its embedded media extracted into '{staging}' ('{Path.GetFileName(there)}' "
                       + "beside it is not its own)";
            }
        }
        // File by file: a file that cannot be written stays in the folder of
        // its own, said, and the rest go on -- and every moved file is marked
        // however the loop ends, so a failure never leaves one beside the
        // model that reads as no model's.
        bool changed = false;
        // One refresh for every file that lands, and one for their marks: each
        // is a file the model's import depends on (AskedPaths), so landing them
        // one refresh at a time reimported the model once a file.
        var moved = new List<string>();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var path in landed)
            {
                string name = Path.GetFileName(path);
                try
                {
                    string there = FileIn(beside, name);
                    if (there != null)
                    {
                        if (!SameBytes(path, there))
                        {
                            File.Copy(path, there, true);
                            AssetDatabase.ImportAsset(there, ImportAssetOptions.ForceUpdate);
                            changed = true;
                        }
                        AssetDatabase.DeleteAsset(path);
                        wrote.Add(there);
                        continue;
                    }
                    string target = beside + "/" + name;
                    string error = AssetDatabase.MoveAsset(path, target);
                    if (!string.IsNullOrEmpty(error))
                        throw new IOException(error);
                    moved.Add(target);
                    wrote.Add(target);
                    changed = true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    ImportLog.Warning(assetPath, $"'{name}' stays in '{staging}' -- {e.Message}");
                    wrote.Add(path);
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            Mark(assetPath, moved);  // whatever stops the loop: no moved file reads as no model's
        }
        if (FolderState(staging).Count == 0)
            AssetDatabase.DeleteAsset(staging);
        return changed ? "its embedded media extracted beside it" : null;
    }

    /// <summary>Mark each of <paramref name="files"/> -- just extracted beside the model
    /// at <paramref name="modelAssetPath"/> -- as its own (<see cref="IsOwnMedia"/>):
    /// each mark written to its .meta, then all reimported in one refresh.</summary>
    static void Mark(string modelAssetPath, List<string> files)
    {
        string mark = ExtractedMark(modelAssetPath);
        var marked = new List<string>();
        foreach (var file in files)
        {
            var importer = AssetImporter.GetAtPath(file);
            if (importer == null || importer.userData == mark) continue;
            importer.userData = mark;
            EditorUtility.SetDirty(importer);
            AssetDatabase.WriteImportSettingsIfDirty(file);
            marked.Add(file);
        }
        if (marked.Count == 0) return;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var file in marked) AssetDatabase.ImportAsset(file);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
    }

    /// <summary>True when the files at <paramref name="a"/> and
    /// <paramref name="b"/> hold the same bytes: their lengths, then their
    /// SHA-256 read in streams -- never both whole in memory (a 4K EXR).</summary>
    static bool SameBytes(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] x, y;
            using (var stream = fa.OpenRead()) x = sha.ComputeHash(stream);
            using (var stream = fb.OpenRead()) y = sha.ComputeHash(stream);
            for (int i = 0; i < x.Length; i++)
                if (x[i] != y[i]) return false;
        }
        return true;
    }

    /// <summary>
    /// Write the files the delivery at <paramref name="assetPath"/> embeds into <paramref name="folder"/> (made where
    /// missing, and not at all where nothing lands) and import them: each of <paramref name="names"/>, one with no
    /// extension by its stem, and every one of an FBX's, whose materials Unity's import binds to loose files beside it
    /// alone, named in no record. A map held as a picture of it is written as the map (<see cref="MapPicture"/>). A file already there with the same bytes is left. Returns each that landed, by asset path.
    /// </summary>
    static List<string> ExtractInto(string folder, string assetPath, List<string> names)
    {
        var landed = new List<string>();
        DeliveryFile file = CarrierFile.At(assetPath);
        if (file == null) return landed;
        bool every = assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);
        foreach (string name in file.Files)
        {
            if (!every && !names.Exists(n => Named(n, name))) continue;
            byte[] bytes = Written(file, name, assetPath);
            if (bytes == null) continue;
            string path = folder + "/" + name;
            if (File.Exists(path) && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path))) continue;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, bytes);
            landed.Add(path);
        }
        if (landed.Count > 0) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        return landed;
    }

    // The file as an extraction writes it: a map held as a picture of it made the map; null where it cannot be (Unextractable).
    static byte[] Written(DeliveryFile file, string name, string assetPath)
    {
        if (!Writable(file, name)) return null;
        byte[] bytes = file.Bytes(name);
        bool picture = file.IsPicture(name, out string mediaType, out double scale);
        if (!picture && !MapPicture.IsRadianceExr(name, mediaType)) return bytes;
        try
        {
            return picture ? MapPicture.ToExr(bytes, scale) : MapPicture.RadianceToExr(bytes);
        }
        catch (FormatException e)
        {
            ImportLog.Warning(assetPath, $"'{name}' is not extracted: {e.Message}. Export the file again.");
            return null;
        }
    }

    // Whether an extraction can write the file as what its name says it is (Unextractable says why one is not).
    static bool Writable(DeliveryFile file, string name)
        => !file.IsPicture(name, out string mediaType, out _) || MapPicture.Reads(name, mediaType);

    // Whether a record's name denotes the file, lower-cased as the format's media join compares names (NameCase): by its
    // stem where the name has no extension.
    static bool Named(string name, string file)
        => NameCase.Same(Path.GetFileName(name), Path.HasExtension(name) ? file : Path.GetFileNameWithoutExtension(file));

    /// <summary>Extract for every model asked for; called from
    /// <c>UnitytkImportConfigurator.OnPostprocessAllAssets</c> (after the
    /// import batch, when reimporting is legal). Reimports only a model whose
    /// files actually changed, so one that holds them never loops.</summary>
    public static void ApplyPending() => ApplyPending(null, false);

    // action: the model an action extracts for, which says what it cannot write; asked: its run says what it writes, so
    // its extraction logs no line of its own.
    static void ApplyPending(string action, bool asked)
    {
        if (_toExtract.Count == 0) return;

        // The reimport below re-enters this method via the nested import's
        // own OnPostprocessAllAssets. The guard keeps the loop flat instead of
        // one nesting level per pending asset.
        if (_applying) return;
        _applying = true;
        try
        {
            // One asset's failure (a file locked mid-extraction) is said and the
            // next goes on: an exception here stranded every asset after it.
            foreach (var pair in new Dictionary<string, List<string>>(_toExtract))
            {
                _toExtract.Remove(pair.Key);
                try
                {
                    Extract(pair.Key, pair.Value, pair.Key == action, said: pair.Key != action || !asked);
                }
                catch (Exception e)
                {
                    ImportLog.Warning(pair.Key, $"its embedded media were not extracted -- {e.GetType().Name}: {e.Message}");
                }
            }
        }
        finally
        {
            _applying = false;
        }
    }

    // action: an action's, which says the files it cannot write in its run; said: whether what it did is logged (an
    // import's, a run's with no context), or its caller's run says it.
    static void Extract(string assetPath, List<string> names, bool action, bool said)
    {
        // Into the model's media folder (beside it, unless it shares its folder or has
        // one of its own: MediaFolder), so each importer's by-name search finds the
        // file on the reimport this triggers -- beside it through a folder of its own,
        // so nothing it did not extract is written over (ExtractBeside). The files are
        // imported before the model: reimported first, it would miss them by name and
        // request a second round (measured).
        if (AssetImporter.GetAtPath(assetPath) == null) return;
        // One line for every picture it cannot write, once a version (an action says them in its run).
        if (!action && Unextractable(assetPath, names) is string refused && ImportLog.FirstSaid(assetPath, refused))
            ImportLog.Warning(assetPath, refused);
        string folder = MediaFolder(assetPath);
        string done;
        var wrote = new List<string>();
        _extracting = assetPath;
        try
        {
            if (folder == FolderOf(assetPath))
                done = ExtractBeside(assetPath, names, wrote);
            else
            {
                wrote.AddRange(ExtractInto(folder, assetPath, names));
                done = wrote.Count > 0 ? $"its embedded media extracted into '{folder}' (its folder of its own)" : null;
            }
            // Before the reimport: the import that follows reads the memo.
            RememberWritten(assetPath, wrote);
        }
        finally
        {
            _extracting = null;
        }
        if (done == null) return;
        // Unity's own model import binds the files by name, so it runs again; another importer's binds none of them.
        bool again = AssetImporter.GetAtPath(assetPath) is ModelImporter;
        if (said) ImportLog.Info(assetPath, done + (again ? " -- reimporting it once." : "."));
        if (again) AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
    }

    /// <summary>
    /// The <paramref name="key"/> record <paramref name="json"/> holds, read the
    /// one way a record is read (<see cref="UnitytkRecords.Read{T}"/>): through
    /// its generated shape's <paramref name="read"/>, at <paramref name="current"/>
    /// alone. Else null, with the refusal (which names the file) warned in the
    /// import log under <paramref name="tag"/>, once per version of the model however
    /// many of its importers read it -- and the importer reads nothing of the record.
    /// </summary>
    public static T Read<T>(string key, string json, int current, Func<object, T> read,
                            string tag, string assetPath) where T : class
    {
        var record = UnitytkRecords.Read(key, json, current, read, assetPath, out string refusal);
        if (refusal != null && ImportLog.FirstSaid(assetPath, refusal)) ImportLog.Warning(null, $"[{tag}] {refusal}");
        return record;
    }
}
