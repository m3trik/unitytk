using System.Collections.Generic;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;

/// <summary>
/// Extracts the embedded files the batch's importers asked for
/// (<see cref="CarrierImport.ApplyPending"/>), and keeps the id of each object of a
/// model as Unity hands it over (<see cref="CarrierImport.Objects"/>). Lives in its own
/// postprocessor because reimporting from OnPostprocessAllAssets is the
/// supported pattern; doing it mid-import is not. A model whose extracted
/// media were deleted under a cached import is reimported first, so its
/// importers ask for them again (<see cref="CarrierImport.ReimportModelsMissing"/>);
/// and every delivery's import depends on each file its channels named, where
/// it lands, there yet or not (<see cref="CarrierImport.AskedPaths"/>), once
/// every channel's importer has run. A delivery another importer made a model of
/// (a GLB, a USDZ) is said with what its records hold and how its placed model
/// gets it (<see cref="PlacedRecords"/>). The global name is kept.
/// </summary>
public class UnitytkImportConfigurator : AssetPostprocessor
{
    /// <inheritdoc/>
    public override uint GetVersion() => 3;

    /// <summary>After every channel's importer (their orders are at most <see cref="ImportOrder.AfterMaterialDescriptions"/>).</summary>
    public override int GetPostprocessOrder() => ImportOrder.AfterMaterialDescriptions + 1;

    void OnPreprocessModel()
    {
        if (Imports.IsDelivery(assetPath)) CarrierImport.BeginImport(assetPath);
    }

    void OnPostprocessGameObjectWithUserProperties(UnityEngine.GameObject go, string[] names, object[] values)
        => CarrierImport.Carry(assetPath, go, names, values);

    void OnPostprocessModel(UnityEngine.GameObject root)
    {
        if (!Imports.IsDelivery(assetPath)) return;
        foreach (string path in CarrierImport.AskedPaths(assetPath)) context.DependsOnSourceAsset(path);
    }

    static void OnPostprocessAllAssets(
        string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        CarrierImport.ReimportModelsMissing(deleted);
        CarrierImport.ApplyPending();
        foreach (string path in imported)
        {
            List<string> carried = PlacedRecords.Of(path);
            if (carried.Count > 0)
                ImportLog.Info(path, $"carries records its importer does not read ({string.Join(", ", carried)}): place it, select it and run " +
                                     "Tools > unitytk > Deliveries > Attach Records, again after each export.");
        }
    }
}
