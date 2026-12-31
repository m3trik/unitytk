using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Kernel.URP.Tests
{
    /// <summary>The image of a scene (<see cref="SceneCapture.View"/>) as URP draws it.</summary>
    public class SceneCaptureTests
    {
        const string Lit = "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLit.shader";

        // The first picture URP draws with a shader this editor has just compiled gives every object one material's
        // values: four quads of four colors came out all green, and an agent judging by the image saw a fault the scene
        // did not have. Red with a single drawing. Added: 2026-12-30
        [Test]
        public void The_first_image_drawn_with_a_shader_shows_each_object_in_its_own_material()
        {
            Color[] colors = { Color.red, Color.green, Color.blue, Color.white };
            // A shader no editor has compiled yet: URP's own under a new name.
            string text = File.ReadAllText(Path.GetFullPath(Lit));
            string named = text.Replace("Shader \"Universal Render Pipeline/Simple Lit\"", $"Shader \"Hidden/unitytk Test/{Guid.NewGuid():N}\"");
            Assert.That(named, Is.Not.EqualTo(text), "premise: renamed");
            Shader fresh = ShaderUtil.CreateShaderAsset(named, false);
            var eye = new GameObject("SCENE_CAPTURE_EYE").AddComponent<Camera>();
            GameObject[] quads = colors.Select(_ => GameObject.CreatePrimitive(PrimitiveType.Quad)).ToArray();
            Material[] materials = colors.Select(_ => new Material(fresh)).ToArray();
            var image = new Texture2D(2, 2);
            string path = null;
            try
            {
                eye.enabled = false;
                eye.orthographic = true;
                eye.orthographicSize = 1f;
                // Far from whatever the open scene holds.
                eye.transform.position = new Vector3(0f, -5000f, -6f);
                for (int i = 0; i < colors.Length; i++)
                {
                    materials[i].SetColor("_BaseColor", Color.black);
                    materials[i].EnableKeyword("_EMISSION");
                    materials[i].SetColor("_EmissionColor", colors[i]);
                    quads[i].GetComponent<Renderer>().sharedMaterial = materials[i];
                    quads[i].transform.position = new Vector3(i - 1.5f, -5000f, 0f);
                }
                path = SceneCapture.View(camera: eye.name, width: 80, height: 40);
                image.LoadImage(File.ReadAllBytes(path));
                for (int i = 0; i < colors.Length; i++)
                {
                    Color seen = image.GetPixel(10 + 20 * i, 20);
                    for (int channel = 0; channel < 3; channel++)
                        Assert.That(seen[channel] > 0.5f, Is.EqualTo(colors[i][channel] > 0.5f), $"quad {i}: {seen} for {colors[i]}");
                }
            }
            finally
            {
                if (path != null) File.Delete(path);
                foreach (Object made in quads.Cast<Object>().Concat(materials).Append(eye.gameObject).Append(image).Append(fresh)) Object.DestroyImmediate(made);
            }
        }
    }
}
