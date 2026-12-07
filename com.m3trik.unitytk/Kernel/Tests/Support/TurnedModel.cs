using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// A placed model whose import turned it around (an FBX with Bake Axis Conversion on): its part's forward in the file is
    /// its back here, as a USD's is. Disposed, it and its file are gone.
    /// </summary>
    public sealed class TurnedModel : IDisposable
    {
        const string Folder = "Assets/UnitytkTurnedModel";

        readonly GameObject _placed;

        /// <summary>Write, import and place it.</summary>
        public TurnedModel()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            const string model = Folder + "/turned.fbx";
            File.WriteAllText(model, TwoTakeFbx.Write("animation", "{}", 1.0));
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            importer.bakeAxisConversion = true;
            importer.SaveAndReimport();
            _placed = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        }

        /// <summary>Its one part.</summary>
        public Transform Part => _placed.transform.GetChild(0);

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_placed != null) UnityEngine.Object.DestroyImmediate(_placed);
            AssetDatabase.DeleteAsset(Folder);
        }
    }
}
