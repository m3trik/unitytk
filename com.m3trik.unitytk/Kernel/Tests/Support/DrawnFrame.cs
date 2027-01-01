using System;
using System.Runtime.ExceptionServices;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Testing
{
    /// <summary>
    /// A camera of a test's own, drawn by hand: what it draws (<see cref="Pixels"/>), and what a test finds on the
    /// scene's objects while it draws (<see cref="Find"/>), where an editor preview has put what it shows. The camera is
    /// in no scene, so making it changes none.
    /// </summary>
    public sealed class DrawnFrame : IDisposable
    {
        readonly RenderTexture _target;

        /// <summary>A camera at the origin looking along +Z over black, <paramref name="size"/> pixels a side.</summary>
        public DrawnFrame(int size = 16)
        {
            _target = new RenderTexture(size, size, 24);
            Camera = EditorUtility.CreateGameObjectWithHideFlags("Drawn frame (test)", HideFlags.HideAndDontSave, typeof(Camera)).GetComponent<Camera>();
            Camera.enabled = false;
            Camera.targetTexture = _target;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Color.black;
        }

        public Camera Camera { get; }

        /// <summary>What <paramref name="look"/> finds while this draws: run as its drawing starts, after the previews' part of it.</summary>
        public T Find<T>(Func<T> look)
        {
            T found = default;
            bool looked = false;
            Exception thrown = null;
            void Look(Camera drawing)
            {
                if (drawing != Camera) return;
                looked = true;
                try
                {
                    found = look();
                }
                catch (Exception e)
                {
                    thrown = e;  // thrown on once the render is over: thrown here it would break off the pipeline's
                }
            }
            CameraDrawing.Starting += Look;
            try
            {
                Camera.Render();
            }
            finally
            {
                CameraDrawing.Starting -= Look;
            }
            if (thrown != null) ExceptionDispatchInfo.Capture(thrown).Throw();
            if (!looked) throw new InvalidOperationException("the camera did not draw");
            return found;
        }

        /// <summary><see cref="Find"/> with a camera of its own.</summary>
        public static T Found<T>(Func<T> look)
        {
            using (var frame = new DrawnFrame()) return frame.Find(look);
        }

        /// <summary>
        /// A Scene view of a test's own, looking along +Z at <paramref name="at"/> with <paramref name="size"/> units around
        /// it: a window the test closes. It is large enough that nothing Unity lays over it (its orientation gizmo does, in a
        /// small one) takes a mouse event sent to its middle.
        /// </summary>
        public static SceneView View(Vector3 at, float size)
        {
            var view = ScriptableObject.CreateInstance<SceneView>();
            view.Show();
            view.position = new Rect(50f, 50f, 500f, 500f);
            view.Focus();
            view.LookAt(at, Quaternion.identity, size, true, true);
            return view;
        }

        /// <summary>What it draws now, bottom row first.</summary>
        public Color32[] Pixels()
        {
            RenderTexture active = RenderTexture.active;
            var read = new Texture2D(_target.width, _target.height, TextureFormat.RGBA32, false);
            Camera.Render();
            try
            {
                RenderTexture.active = _target;
                read.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = active;
                UnityEngine.Object.DestroyImmediate(read);
            }
        }

        /// <summary>How many pixels of <paramref name="a"/> and <paramref name="b"/> differ by more than <paramref name="by"/> of 255, their three colors summed.</summary>
        public static int Differ(Color32[] a, Color32[] b, int by = 12)
        {
            int count = 0;
            for (int i = 0; i < a.Length; i++)
                if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > by) count++;
            return count;
        }

        public void Dispose()
        {
            Camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(Camera.gameObject);
            UnityEngine.Object.DestroyImmediate(_target);
        }
    }
}
