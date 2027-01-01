using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// A <see cref="FrameOverlay"/> where URP's GPU Resident Drawer is on, which draws a renderer from a copy it takes
    /// between frames: one the overlay covers is drawn as the overlay puts it, moved or hidden, from the next frame on, and one it does not
    /// cover never is (when Unity's drawer follows it, <see cref="FrameOverlay.Cover"/> is needed no more). A material
    /// given in the frame it follows by itself. Inconclusive where the drawer does not run (another pipeline, or a device it does not serve).
    /// </summary>
    public class ResidentDrawerTests
    {
        const string Settings = "ProjectSettings/GraphicsSettings.asset";

        // What a project with the drawer on has set, and how: the project's own values, put back after.
        readonly List<(Object asset, string property, int own)> _set = new List<(Object, string, int)>();
        bool _asyncShaders;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _asyncShaders = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            SerializedProperty renderers = pipeline != null ? new SerializedObject(pipeline).FindProperty("m_RendererDataList") : null;
            if (renderers == null) return;  // not URP's
            LogAssert.ignoreFailingMessages = true;  // Unity says what the drawer lacks, each time a setting of these changes
            Set(AssetDatabase.LoadAllAssetsAtPath(Settings)[0], "m_BrgStripping", 2);  // its shader variants kept
            Set(renderers.GetArrayElementAtIndex(0).objectReferenceValue, "m_RenderingMode", 2);  // Forward+, the path it needs
            Set(pipeline, "m_GPUResidentDrawerMode", 1);  // instanced drawing
        }

        void Set(Object asset, string property, int value)
        {
            _set.Add((asset, property, Write(asset, property, value)));
        }

        static int Write(Object asset, string property, int value)
        {
            var serialized = new SerializedObject(asset);
            SerializedProperty at = serialized.FindProperty(property);
            int was = at.intValue;
            at.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return was;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _set.Count - 1; i >= 0; i--) Write(_set[i].asset, _set[i].property, _set[i].own);
            _set.Clear();
            ShaderUtil.allowAsyncCompilation = _asyncShaders;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static bool Running
        {
            get
            {
                const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                Type drawer = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer")).FirstOrDefault(t => t != null);
                return drawer?.GetProperty("instance", All)?.GetValue(null) != null  // 6000.3's
                    || true.Equals(drawer?.GetMethod("IsInitialized", All, null, Type.EmptyTypes, null)?.Invoke(null, null));  // 6000.7's
            }
        }

        static IEnumerator Frames()
        {
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_covered_renderer_is_drawn_as_the_overlay_puts_it([Values("moved", "hidden", "given another material")] string how)
        {
            if (_set.Count == 0) Assert.Inconclusive("the project draws with another pipeline");
            Transform box = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            var renderer = box.GetComponent<Renderer>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = Color.red };
            var other = new Material(material) { color = Color.blue };
            renderer.sharedMaterial = material;
            box.position = Vector3.forward * 4f;
            void Put()
            {
                if (how == "moved") box.position = new Vector3(1f, 0.5f, 4f);
                else if (how == "hidden") renderer.forceRenderingOff = true;
                else renderer.sharedMaterial = other;
            }
            void Back()
            {
                box.position = Vector3.forward * 4f;
                renderer.forceRenderingOff = false;
                renderer.sharedMaterial = material;
            }
            var frame = new DrawnFrame(96);
            frame.Camera.backgroundColor = Color.green;
            FrameOverlay overlay = null;
            try
            {
                yield return Frames();
                frame.Pixels();
                if (!Running) Assert.Inconclusive("the GPU Resident Drawer does not run here");
                Color32[] own = frame.Pixels();
                Put();
                yield return Frames();
                frame.Pixels();
                Color32[] want = frame.Pixels();
                Back();
                Assert.That(DrawnFrame.Differ(want, own), Is.GreaterThan(200), how);
                foreach (bool covered in new[] { false, true })
                {
                    yield return Frames();
                    frame.Pixels();
                    Assert.That(DrawnFrame.Differ(frame.Pixels(), own), Is.EqualTo(0), "as its scene holds it");
                    overlay = new FrameOverlay(() =>
                    {
                        if (covered) overlay.Cover(renderer);
                        Put();
                    }, Back) { Active = true };
                    int first = DrawnFrame.Differ(frame.Pixels(), want);
                    yield return Frames();
                    int next = DrawnFrame.Differ(frame.Pixels(), want);
                    overlay.Active = false;
                    if (how == "given another material") Assert.That((first, next), Is.EqualTo((0, 0)), $"{how}, covered {covered}: pixels off");
                    else if (covered) Assert.That(next, Is.EqualTo(0), "covered: drawn as the overlay puts it, pixels off");
                    else Assert.That(next, Is.GreaterThan(0), "not covered: the drawer follows it by itself now, and Cover is not needed");
                }
                yield return Frames();
                frame.Pixels();
                Assert.That(DrawnFrame.Differ(frame.Pixels(), own), Is.EqualTo(0), "switched off: as its scene holds it");
                Assert.That(renderer.HasPropertyBlock(), Is.False);
            }
            finally
            {
                if (overlay != null) overlay.Active = false;
                frame.Dispose();
                Object.DestroyImmediate(box.gameObject);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(other);
            }
        }
    }
}
