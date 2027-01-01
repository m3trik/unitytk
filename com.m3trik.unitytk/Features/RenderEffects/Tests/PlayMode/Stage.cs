using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.RenderEffects.Tests")]

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// Scene objects a test builds and takes away, in Edit Mode and Play Mode alike (the
    /// Edit Mode tests reference this assembly for it): materials written on the project's
    /// own pipeline Lit (<see cref="MaterialWriter"/>, whichever pipeline the project
    /// draws with), renderers wearing them, and the host's names to read them by. Outside play mode
    /// too an effect applied here holds its renderers as in a player (<see cref="AsPlayed"/>), but on a
    /// stage of the editor preview's own tests.
    /// </summary>
    internal sealed class Stage : IDisposable
    {
        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        readonly IDisposable _played;

        /// <param name="previewed">Outside play mode, leave what an effect shows to the editor's preview: on its renderers only while a camera draws.</param>
        public Stage(bool previewed = false)
        {
            Host = RenderPipelineHosts.Current;
            Assume.That(Host, Is.Not.Null, "a unitytk render-pipeline host serves this project's pipeline");
            if (!previewed) _played = AsPlayed();
        }

        /// <summary>
        /// Until disposed, an effect applied outside play mode holds its renderers as in a player, the editor's preview
        /// set aside: whoever applies one releases it.
        /// </summary>
        public static IDisposable AsPlayed() => new Played();

        sealed class Played : IDisposable
        {
            readonly Action<RenderEffect> _keeper = RenderEffect.editModeKeeper;

            public Played() => RenderEffect.editModeKeeper = null;

            public void Dispose() => RenderEffect.editModeKeeper = _keeper;
        }

        public IRenderPipelineHost Host { get; }

        public LitTable Table => Host.Lit;

        public T Made<T>(T made) where T : UnityEngine.Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>A material on the pipeline's Lit, written from <paramref name="surface"/> (default: opaque white).</summary>
        public Material Lit(string name, LitSurface surface = null)
        {
            var material = Made(new Material(Shader.Find(Host.LitShader)) { name = name });
            Assert.That(MaterialWriter.Write(material, surface ?? new LitSurface(), Host), Is.True, name);
            return material;
        }

        /// <summary>A material on the pipeline's Lit of base color <paramref name="color"/> (linear).</summary>
        public Material Lit(string name, Color color) => Lit(name, new LitSurface { baseColor = color });

        public GameObject Node(string name, Transform parent = null)
        {
            var go = Made(new GameObject(name));
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>A renderer under <paramref name="parent"/> wearing <paramref name="materials"/>, slot by slot.</summary>
        public MeshRenderer Renderer(string name, Transform parent, params Material[] materials)
        {
            var go = Node(name, parent);
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        /// <summary>
        /// A camera at the origin looking along +Z, drawn by hand (<see cref="Frame"/>), into a target of its own
        /// <paramref name="width"/> by <paramref name="height"/> with a 24-bit depth (a stencil with it, as every camera
        /// target Unity makes has), cleared to black.
        /// </summary>
        public Camera Eye(int width, int height, float fieldOfView = 60f)
        {
            var eye = Node("Eye").AddComponent<Camera>();
            eye.enabled = false;
            eye.targetTexture = Made(new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB));
            eye.fieldOfView = fieldOfView;
            eye.nearClipPlane = 0.05f;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = Color.black;
            return eye;
        }

        /// <summary>What <paramref name="eye"/> (an <see cref="Eye"/>) draws now: its target's pixels, bottom row first.</summary>
        public Color32[] Frame(Camera eye)
        {
            RenderTexture target = eye.targetTexture, active = RenderTexture.active;
            eye.Render();
            try
            {
                RenderTexture.active = target;
                var read = Made(new Texture2D(target.width, target.height, TextureFormat.RGBA32, false));
                read.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                read.Apply();
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = active;
            }
        }

        public Color BaseColor(Material material) => material.GetColor(Table.BaseColor);

        /// <summary>The emission a material shows, linear (its color decoded).</summary>
        public Color Emission(Material material) => MaterialColor.Get(material, Table.EmissionColor);

        public Texture EmissionMap(Material material) => material.GetTexture(Table.EmissionMap);

        public void Dispose()
        {
            // Each writer gives its renderers back and frees its twins first (Edit Mode calls no OnDisable).
            foreach (UnityEngine.Object made in _made)
                if (made is GameObject go && go != null)
                    foreach (RenderEffect effect in go.GetComponents<RenderEffect>()) effect.Release();
            for (int i = _made.Count - 1; i >= 0; i--)
                if (_made[i] != null) UnityEngine.Object.DestroyImmediate(_made[i]);
            _made.Clear();
            _played?.Dispose();
        }

        public static void AssertRgb(Color actual, Color expected, string why)
            => Assert.That(new[] { actual.r, actual.g, actual.b }, Is.EqualTo(new[] { expected.r, expected.g, expected.b }).Within(2e-3f), why);
    }
}
