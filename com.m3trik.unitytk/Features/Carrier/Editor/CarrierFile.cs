// ----------------------------------------------------------------------------
// The record carrier's reader of a delivery's file itself (the carrier feature's
// editor part): a model's records before Unity hands an importer its user
// properties, and those of a model another importer made, which hands over none.
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;

/// <summary>
/// A delivery's records and files read off the file at a model's asset path, whichever importer made the model:
/// the core's reader (<see cref="DeliveryFile"/>) over the project's paths, the last file kept. An importer needs a
/// record before Unity hands it the file's user properties: those reach OnPostprocessGameObjectWithUserProperties
/// after every material description, and nothing of them reaches OnPreprocessModel (measured 2026-10-31,
/// 6000.3.10f1). A package's model is read where the package lies (<c>FileUtil.GetPhysicalPath</c>). An ASCII FBX
/// carries none here (Unity truncates its long strings anyway); a file that cannot be read is said, and carries none.
/// The global name is kept, since verifiers name it.
/// </summary>
/// <remarks>
/// Prior art: no Unity API reads a model's user properties outside its import, nor a file another importer read; the
/// FBX SDK (Autodesk's license) and OpenUSD are in no Unity project.
/// </remarks>
public static class CarrierFile
{
    // The last file read (an import asks once per importer that reads a record): null where it carries none.
    static string _path;
    static long _stamp = -1, _length = -1;
    static DeliveryFile _file;

    /// <summary>
    /// The channel <paramref name="key"/> the model at <paramref name="assetPath"/>
    /// carries, as its readers apply it -- the scene's own carrier's, else the
    /// first carrier's -- or null when no carrier states it.
    /// </summary>
    public static string Record(string assetPath, string key) => At(assetPath)?.Record(key);

    /// <summary>
    /// True when the model at <paramref name="assetPath"/> carries <paramref name="value"/> on its scene's own carrier
    /// (<see cref="DeliveryFile.IsSceneCarrier"/>), or when its file cannot tell: missing, ASCII, unreadable, or holding
    /// no carrier. What <see cref="CarrierImport.Collect"/> asks of an own-named node, which Unity hands it before the
    /// model's hierarchy is parented: a grouped module's <c>Module|data_export</c> then looks like the scene's own.
    /// </summary>
    public static bool AtRoot(string assetPath, string value)
    {
        if (string.IsNullOrEmpty(assetPath) || !File.Exists(FileUtil.GetPhysicalPath(assetPath))) return true;
        DeliveryFile file = At(assetPath);
        return file == null || file.AtRoot(value);
    }

    /// <summary>The delivery at <paramref name="assetPath"/>; null where there is none to read (said, but for an ASCII file).</summary>
    internal static DeliveryFile At(string assetPath)
    {
        // A package's asset path (Packages/<name>/...) names a folder the file is not in
        // (Library/PackageCache, or a local package anywhere on disk).
        string path = string.IsNullOrEmpty(assetPath) ? assetPath : FileUtil.GetPhysicalPath(assetPath);
        var info = new FileInfo(string.IsNullOrEmpty(path) ? assetPath : path);
        if (!info.Exists)
        {
            ImportLog.Warning(assetPath, $"the model's file was not found ('{info.FullName}') -- its " +
                                         "data_export records are read as absent.");
            return null;
        }
        long stamp = info.LastWriteTimeUtc.Ticks;
        if (_path == assetPath && _stamp == stamp && _length == info.Length) return _file;
        DeliveryFile found = null;
        try
        {
            if (DeliveryFile.IsOne(info.FullName)) found = DeliveryFile.Read(info.FullName);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException
                                  || e is FormatException || e is ArgumentException)
        {
            ImportLog.Warning(assetPath, $"its data_export carrier could not be read off the file ({e.Message}) " +
                                         "-- its records are read as absent.");
        }
        // Each name it holds no file of for two of its files joining it, said once a version (a run says those it asks for).
        if (found != null && Tied(found.Tied) is string tied && ImportLog.FirstSaid(assetPath, tied)) ImportLog.Warning(assetPath, tied);
        _path = assetPath;
        _stamp = stamp;
        _length = info.Length;
        return _file = found;
    }

    /// <summary>
    /// Why the files <paramref name="names"/> are not read, each the name of more than one file a delivery carries, which
    /// the format's media join holds none of: one sentence naming each, with what the file's writer does; null for none.
    /// </summary>
    internal static string Tied(IEnumerable<string> names)
    {
        var tied = new List<string>(names);
        if (tied.Count == 0) return null;
        return $"{string.Join(", ", tied.ConvertAll(n => $"'{n}'"))} {(tied.Count == 1 ? "is the name" : "are each the name")} of more " +
               "than one file it carries, so it holds none of them (a file joins its name ignoring case): give each file a name " +
               "of its own, then export the file again.";
    }
}
