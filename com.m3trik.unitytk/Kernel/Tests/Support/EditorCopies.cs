using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// Every way the editor writes, copies or makes an object again, done to one while a preview draws it: what is left
    /// must hold the object's own state, now, once its inspector is closed, and in the saved scene read again.
    /// </summary>
    public static class EditorCopies
    {
        /// <summary>How long a test that goes through them all may take, in milliseconds: one is a build, minutes on a busy computer.</summary>
        public const int Limit = 600000;

        /// <summary>
        /// Each way in turn, on an object of its own scene; the test fails at the first that keeps what the preview drew.
        /// </summary>
        /// <param name="folder">An asset folder of the test's own (<c>Assets/...</c>), there already.</param>
        /// <param name="make">Makes the previewed object in the open scene, and says which component its inspector shows.</param>
        /// <param name="show">Has the preview show it, its inspector open.</param>
        /// <param name="read">The object's state as a person would find it; it must differ while a camera draws.</param>
        public static IEnumerator EachHoldsItsOwn(string folder, Func<Component> make, Action<Component> show, Func<GameObject, string> read)
        {
            string scene = folder + "/Copies.unity", prefab = folder + "/Copies.prefab";
            foreach (string way in new[] { "a save", "delete and undo", "duplicate", "copy and paste", "a script's Instantiate",
                                           "its prefab saved elsewhere", "Revert All", "a build" })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Component inspected = make();
                GameObject go = inspected.gameObject;
                bool instance = way == "its prefab saved elsewhere" || way == "Revert All";
                if (instance) PrefabUtility.SaveAsPrefabAssetAndConnect(go, prefab, InteractionMode.AutomatedAction);
                Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), scene), Is.True);
                string own = read(go), name = go.name;
                var editor = UnityEditor.Editor.CreateEditor(inspected);
                try
                {
                    show(inspected);
                    yield return null;
                    Assert.That(DrawnFrame.Found(() => read(go)), Is.Not.EqualTo(own), $"{way}: the preview draws it otherwise");
                    Selection.activeGameObject = go;
                    switch (way)
                    {
                        case "a save":
                            EditorSceneManager.MarkSceneDirty(go.scene);
                            Assert.That(EditorSceneManager.SaveScene(go.scene), Is.True);
                            break;
                        case "delete and undo":
                            Undo.DestroyObjectImmediate(go);
                            yield return null;
                            Undo.PerformUndo();
                            break;
                        case "duplicate":
                            Unsupported.DuplicateGameObjectsUsingPasteboard();
                            break;
                        case "copy and paste":
                            Unsupported.CopyGameObjectsToPasteboard();
                            Unsupported.PasteGameObjectsFromPasteboard();
                            break;
                        case "a script's Instantiate":
                            Selection.activeGameObject = Object.Instantiate(go);
                            break;
                        case "its prefab saved elsewhere":
                            GameObject contents = PrefabUtility.LoadPrefabContents(prefab);
                            new GameObject("Added").transform.SetParent(contents.transform, false);
                            PrefabUtility.SaveAsPrefabAsset(contents, prefab);
                            PrefabUtility.UnloadPrefabContents(contents);
                            Assert.That(go.transform.Find("Added") != null, Is.True, "the instance took the prefab's change");
                            break;
                        case "Revert All":
                            PrefabUtility.RevertPrefabInstance(go, InteractionMode.AutomatedAction);
                            break;
                        case "a build":
                            Directory.CreateDirectory("Temp/UnitytkEditorCopies");
                            BuildPipeline.BuildAssetBundles("Temp/UnitytkEditorCopies",
                                new[] { new AssetBundleBuild { assetBundleName = "copies", assetNames = new[] { scene } } },
                                BuildAssetBundleOptions.ForceRebuildAssetBundle, EditorUserBuildSettings.activeBuildTarget);
                            break;
                    }
                    GameObject left = way == "delete and undo" || way == "a build" ? GameObject.Find(name) : Selection.activeGameObject;
                    Assert.That(left != null, Is.True, way + ": there");
                    if (left != go) left.name = "Left";
                    Assert.That(read(left), Is.EqualTo(own), way + ": what is left holds its own state");
                    if (go != null) Assert.That(read(go), Is.EqualTo(own), way + ": and so does the object");
                    yield return null;
                    DrawnFrame.Found(() => 0);
                    yield return null;
                    Assert.That(read(left), Is.EqualTo(own), way + ": a frame later too");
                    name = left.name;
                }
                finally
                {
                    if (editor != null) Object.DestroyImmediate(editor);
                }
                yield return null;
                Assert.That(read(GameObject.Find(name)), Is.EqualTo(own), way + ": its inspector closed");
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), scene), Is.True);
                EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
                Assert.That(read(GameObject.Find(name)), Is.EqualTo(own), way + ": the scene saved and read again");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
