using System;
using System.IO;
using M3trik.Unitytk.Core;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// The one import gate every importer asks first: whether the asset is a
    /// delivery. A feature then acts when its record is present on the file, and
    /// does nothing where it is absent, so no per-feature switch or file list stands
    /// between a delivery and its import. Unity's own FBX import runs the importers;
    /// a GLB or a USDZ is imported by whichever package the project chose, whose
    /// models no importer of ours is called for, and is read by an action on the
    /// placed model instead (<see cref="ModelOf"/>).
    /// </summary>
    /// <remarks>
    /// Prior art: an <c>AssetPostprocessor</c>'s model callbacks run for every
    /// model format Unity itself imports, and for none a <c>ScriptedImporter</c>
    /// makes (measured, 6000.3); the extension is what tells a delivery from
    /// the rest, as Unity's own importers tell formats apart.
    /// </remarks>
    public static class Imports
    {
        /// <summary>
        /// Whether the asset at <paramref name="assetPath"/> is a delivery: a path
        /// ending in <c>.fbx</c>, <c>.glb</c> or <c>.usdz</c>, in any case
        /// (what <see cref="DeliveryFile"/> reads).
        /// </summary>
        /// <param name="assetPath">The asset being imported, such as <c>Assets/Models/shot.fbx</c>.</param>
        public static bool IsDelivery(string assetPath)
        {
            if (assetPath == null) return false;
            foreach (string extension in Extensions)
                if (assetPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static readonly string[] Extensions = { ".fbx", ".glb", ".usdz" };

        /// <summary>
        /// The placed model <paramref name="within"/> is part of: the root of its instance of a delivery, in a scene or a
        /// prefab of the project's own, whichever importer made it.
        /// </summary>
        /// <param name="within">A placed model, or an object under it.</param>
        /// <param name="delivery">The delivery's asset path; null where there is none.</param>
        /// <returns>The model's root; null for an object of no delivery, and for the imported asset itself, which the next
        /// import writes again.</returns>
        public static GameObject ModelOf(GameObject within, out string delivery)
        {
            for (Transform t = within != null ? within.transform : null; t != null; t = t.parent)
            {
                GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
                if (source == null || source.transform.parent != null) continue;
                delivery = AssetDatabase.GetAssetPath(source);
                if (IsDelivery(delivery)) return t.gameObject;
            }
            delivery = null;
            return null;
        }

        /// <summary>
        /// Where a file or folder made of the delivery at <paramref name="assetPath"/> goes: beside it, named after it and
        /// ending in <paramref name="suffix"/>, a GLB's or a USDZ's with its extension in the name (<c>room_glb_Media</c>),
        /// so one scene delivered in two formats to one folder keeps two.
        /// </summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="suffix">What is made (<see cref="PersistedStrings"/>).</param>
        public static string Beside(string assetPath, string suffix)
        {
            string extension = Path.GetExtension(assetPath).ToLowerInvariant();
            string format = IsDelivery(assetPath) && extension != ".fbx" ? extension.Replace('.', '_') : "";
            return $"{Path.GetDirectoryName(assetPath).Replace('\\', '/')}/{Path.GetFileNameWithoutExtension(assetPath)}{format}{suffix}";
        }

        /// <summary>
        /// <see cref="ModelOf"/>, for an action a person or an agent names a model to: an object of no placed delivery is
        /// refused with what to do.
        /// </summary>
        /// <param name="model">A placed model, or an object under it.</param>
        /// <param name="delivery">The delivery's asset path.</param>
        /// <returns>The model's root.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="model"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="model"/> is part of no placed delivery.</exception>
        public static GameObject PlacedModel(GameObject model, out string delivery)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            GameObject root = ModelOf(model, out delivery);
            if (root != null) return root;
            throw new ArgumentException($"'{model.name}' is part of no placed delivery: put the FBX, GLB or USDZ in a scene or a prefab first, " +
                                        "then name it there.", nameof(model));
        }

        /// <summary>
        /// Whether <paramref name="node"/>, an object of a placed delivery, came in turned around: its forward in the file
        /// (+Z) is its back here. Unity's FBX import and glTFast convert a file's axes by mirroring X, which keeps a node's
        /// forward; Unity's USD importer, and its FBX one with Bake Axis Conversion on, mirror Z (measured, 6000.3), and so
        /// stand the whole model turned about its up axis too. What an artist aimed by an object's forward (a viewpoint, an
        /// arrow, a part's front) is read through this; a camera looks along its own whichever importer made it.
        /// </summary>
        /// <param name="node">An object; one a person or a build made is never turned.</param>
        public static bool Turned(Transform node)
        {
            GameObject source = node == null || node.TryGetComponent(out Camera _)
                ? null : PrefabUtility.GetCorrespondingObjectFromOriginalSource(node.gameObject);
            string path = source == null ? null : AssetDatabase.GetAssetPath(source);
            return IsDelivery(path) && TurnedAsset(path);
        }

        // Whether the delivery at path came in with Z mirrored in X's place: an FBX's own setting, a USDZ's importer's way.
        static bool TurnedAsset(string path)
            => AssetImporter.GetAtPath(path) is ModelImporter model ? model.bakeAxisConversion
                                                                     : path != null && path.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase);

        /// <summary>The turn of <paramref name="node"/> whose forward is its forward in the file it came from (<see cref="Turned"/>).</summary>
        /// <param name="node">An object.</param>
        public static Quaternion Facing(Transform node) => Turned(node) ? node.rotation * Quaternion.Euler(0f, 180f, 0f) : node.rotation;

        /// <summary>
        /// The frame <paramref name="importer"/> lands a delivery's records in
        /// (<see cref="GltfFrame"/>): its Convert Units, its file's unit and its Scale
        /// Factor, read off the importer as the import applies them -- the file's unit
        /// off the file's own header where Convert Units is off, as Unity then states
        /// none (<see cref="FbxRecords.TryFileUnit"/>; a header it cannot read is a
        /// warning, said once a version of the file however many of its readers ask
        /// (<see cref="ImportLog.FirstSaid"/>), the centimeter read) -- and the axis it mirrors (its Bake Axis
        /// Conversion: <see cref="GltfFrame.Turned"/>); <see cref="GltfFrame.Default"/> without one.
        /// </summary>
        public static GltfFrame Frame(ModelImporter importer)
        {
            if (importer == null) return GltfFrame.Default;
            if (importer.useFileScale) return new GltfFrame(true, importer.fileScale, importer.globalScale, importer.bakeAxisConversion);
            const string unread = "Convert Units is off and the file's header could not be read for its unit, so its records " +
                                  "land as if it were in centimeters: turn Convert Units on, or export the file again.";
            if (!FbxRecords.TryFileUnit(FileUtil.GetPhysicalPath(importer.assetPath), out double unit)
                && ImportLog.FirstSaid(importer.assetPath, unread))
                ImportLog.Warning(importer.assetPath, unread);
            return new GltfFrame(false, unit, importer.globalScale, importer.bakeAxisConversion);
        }

        /// <summary>
        /// The frame the delivery at <paramref name="assetPath"/> was landed in, whichever importer made its model:
        /// <see cref="Frame(ModelImporter)"/> of one Unity's own import made; any other's is in meters, a GLB's X mirrored
        /// (glTFast) and a USDZ's Z (Unity's USD importer: <see cref="GltfFrame.Turned"/>), both measured.
        /// </summary>
        /// <param name="assetPath">A delivery's asset path.</param>
        public static GltfFrame Frame(string assetPath)
        {
            if (AssetImporter.GetAtPath(assetPath) is ModelImporter model) return Frame(model);
            return new GltfFrame(true, 0.01, 1.0, TurnedAsset(assetPath));
        }
    }
}
