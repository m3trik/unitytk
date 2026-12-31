using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>What stands in the open scenes: a scene's objects, never a prefab asset's; an editor preview's is in a scene, but not one a person works in.</summary>
    public class OpenScenesTests
    {
        const string Prefab = "Assets/UnitytkOpenScenesTests.prefab";
        GameObject _placed;
        GameObject _contents;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _placed = new GameObject("PART", typeof(Light));
            new GameObject("CHILD", typeof(Light)).transform.SetParent(_placed.transform);
            PrefabUtility.SaveAsPrefabAssetAndConnect(_placed, Prefab, InteractionMode.AutomatedAction);
            _contents = PrefabUtility.LoadPrefabContents(Prefab);
        }

        [TearDown]
        public void TearDown()
        {
            PrefabUtility.UnloadPrefabContents(_contents);
            AssetDatabase.DeleteAsset(Prefab);
        }

        [Test]
        public void An_object_is_required_to_be_in_a_scene_which_a_prefab_assets_never_is()
        {
            Assert.That(() => OpenScenes.Require(_placed, "node"), Throws.Nothing);
            Assert.That(() => OpenScenes.Require(_contents, "node"), Throws.Nothing, "open for editing on its own, as in Prefab Mode");
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            foreach (GameObject node in new[] { asset, asset.transform.GetChild(0).gameObject })
                Assert.That(() => OpenScenes.Require(node, "node"),
                            Throws.TypeOf<ArgumentException>().With.Message.Contains($"'{node.name}' is not in a scene (a prefab asset?)")
                                  .And.Property("ParamName").EqualTo("node"));
            Assert.That(() => OpenScenes.Require(null, "target", "name what it points at"),
                        Throws.TypeOf<ArgumentNullException>().With.Message.Contains("name what it points at").And.Property("ParamName").EqualTo("target"));
        }

        [Test]
        public void The_open_scenes_hold_their_own_parts_and_no_assets_nor_previews()
        {
            _placed.transform.GetChild(0).gameObject.SetActive(false);
            Assert.That(OpenScenes.Holds(_placed.GetComponent<Light>()), Is.True);
            Assert.That(OpenScenes.Holds(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).GetComponent<Light>()), Is.False, "a prefab asset's");
            Assert.That(OpenScenes.Holds(_contents.GetComponent<Light>()), Is.False, "a preview's");
            Assert.That(OpenScenes.All<Light>(), Is.EquivalentTo(_placed.GetComponentsInChildren<Light>(true)), "an inactive one too");
        }
    }
}
