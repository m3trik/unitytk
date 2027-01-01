using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// What an editor preview changes on a scene's objects, there only while a camera draws them: put on as a camera
    /// starts and taken off as soon as it has drawn, before anything else can run. So whenever Unity saves, copies, undoes,
    /// records or builds, every object is its own. A preview makes one, and it is <see cref="Active"/> while an inspector
    /// that shows it is open (<see cref="Open"/>) or the preview says it shows something; while none is active nothing
    /// runs. In Play Mode none is put on: each part plays itself there. Nor for a reflection probe's camera, whose picture
    /// is kept: a bake writes it to a file.
    /// </summary>
    /// <remarks>
    /// One rule: whoever puts it on takes it off before anything else can run. A camera's start puts it on
    /// (<see cref="CameraDrawing.Starting"/>) and its end takes it off (<see cref="CameraDrawing.Ended"/>); a draw mode whose
    /// camera is never said to end (Texture Streaming's, the realtime lightmaps') is followed by the Scene view's own GUI,
    /// which does. A click, or a drop, finds an object through a camera that is never said to end either, and goes on to
    /// write to what it found: so a Scene view's camera starting outside its own repaint puts nothing on, and the pick reads
    /// what is drawn as any other reader does (<see cref="AsDrawn"/>, asked by <see cref="ScenePicking"/>). A frame that threw
    /// is taken off by the editor's next update; before scripts reload every overlay leaves, and each preview starts its own
    /// again after. One that throws is said (the Console, with its stack), and the others are put on and taken off all the
    /// same. What is put on is not the person's change: a preview writes through the object, never through <c>Undo</c> or a
    /// <c>SerializedObject</c>, so no scene is marked changed and nothing is there to undo.
    ///
    /// Prior art: the callbacks are the kernel's <see cref="CameraDrawing"/>. Unity's <c>AnimationMode</c> keeps what it
    /// changed from a save by reverting it at each moment that would write it, and is one mode the Animation window and
    /// Timeline drive; <c>Graphics.RenderMesh</c> and a hidden copy draw a stand-in, which no picking finds and which needs
    /// the object itself hidden, a change of its own; the switch that keeps a renderer from the GPU Resident Drawer
    /// (<c>Renderer.allowGPUDrivenRendering</c>) is internal, so <see cref="Cover"/> gives it a block. The order is Unity's
    /// for its callbacks (<c>IOrderedCallback.callbackOrder</c>): lowest first.
    /// </remarks>
    public sealed class FrameOverlay
    {
        // Those active, in the order they are put on: the registry the C# rules allow, empty after a domain reload.
        static readonly List<FrameOverlay> _overlays = new List<FrameOverlay>();
        static readonly List<FrameOverlay> _starting = new List<FrameOverlay>();  // those a camera starts with: one may leave as another is put on
        static readonly Stack<FrameOverlay> _put = new Stack<FrameOverlay>();  // taken off in reverse: two may change one object
        static MaterialPropertyBlock _empty, _read;
        static int _drawing;  // the cameras drawing now, one inside another
        static bool _reading;  // put on for a read, not for a camera

        readonly Action _putOn, _takeOff;
        readonly int _order;
        readonly List<UnityEditor.Editor> _inspectors = new List<UnityEditor.Editor>();
        readonly HashSet<Renderer> _covered = new HashSet<Renderer>();
        // What stands elsewhere now, with where its scene holds it, and what had not moved for whoever watches it.
        readonly List<(Transform moved, Vector3 position, Quaternion rotation, Vector3 scale)> _kept
            = new List<(Transform, Vector3, Quaternion, Vector3)>();
        readonly List<Transform> _still = new List<Transform>();
        readonly List<Transform> _carried = new List<Transform>();
        bool _shows;

        /// <summary>An overlay, not yet active.</summary>
        /// <param name="putOn">Changes the objects, keeping what it changes (a move: <see cref="Keep"/>): run as a camera starts to draw.</param>
        /// <param name="takeOff">Puts back what <paramref name="putOn"/> kept, as far as it came: run once the camera has
        /// drawn. Null for one whose every change is a move.</param>
        /// <param name="order">Where it is put on among the others, lowest first, one order in the order they became active: what
        /// moves objects goes before what reads where they stand.</param>
        /// <exception cref="ArgumentNullException"><paramref name="putOn"/> is null.</exception>
        public FrameOverlay(Action putOn, Action takeOff = null, int order = 0)
        {
            _putOn = putOn ?? throw new ArgumentNullException(nameof(putOn));
            _takeOff = takeOff;
            _order = order;
        }

        /// <summary>Whether what it changes is on the objects now: a camera is drawing them, or <see cref="AsDrawn"/> reads them.</summary>
        internal bool On { get; private set; }

        /// <summary>
        /// Whether it is put on for each camera from now on: its preview shows something (set) or an inspector that shows it
        /// is open (<see cref="Open"/>). Once neither holds, it is taken off at once where a camera is drawing.
        /// </summary>
        public bool Active
        {
            get => _overlays.Contains(this);
            set
            {
                _shows = value;
                Join();
            }
        }

        /// <summary>Each object an open inspector of it inspects (<see cref="Open"/>): one that two inspect, twice.</summary>
        public IEnumerable<Object> Inspected
        {
            get
            {
                foreach (UnityEditor.Editor inspector in _inspectors)
                    foreach (Object inspected in inspector.targets) yield return inspected;
            }
        }

        /// <summary><paramref name="inspector"/>, one that shows it, opened (its <c>OnEnable</c>): active until the last one closes.</summary>
        public void Open(UnityEditor.Editor inspector)
        {
            _inspectors.Add(inspector);
            Join();
            SceneView.RepaintAll();
        }

        /// <summary><paramref name="inspector"/> closed (its <c>OnDisable</c>).</summary>
        public void Close(UnityEditor.Editor inspector)
        {
            _inspectors.Remove(inspector);
            Join();
            SceneView.RepaintAll();
        }

        // Active while it has something to show, among the others where its order puts it.
        void Join()
        {
            bool wanted = _shows || _inspectors.Count > 0;
            if (wanted == Active) return;
            if (wanted)
            {
                int at = _overlays.FindIndex(other => other._order > _order);
                _overlays.Insert(at < 0 ? _overlays.Count : at, this);
                if (_overlays.Count == 1) Listen(true);
                return;
            }
            _overlays.Remove(this);
            if (_overlays.Count == 0) Listen(false);
            Take();
            Uncover();
        }

        /// <summary>
        /// Keep where <paramref name="moved"/> stands, called as it is put on and before it moves it: put back, the last
        /// kept first, once the camera has drawn, and nothing it carries is left saying it moved (<c>Transform.hasChanged</c>).
        /// </summary>
        public void Keep(Transform moved)
        {
            _kept.Add((moved, moved.localPosition, moved.localRotation, moved.localScale));
            moved.GetComponentsInChildren(true, _carried);
            foreach (Transform each in _carried)
                if (!each.hasChanged) _still.Add(each);
        }

        /// <summary>
        /// What <paramref name="read"/> finds with every active overlay on, as a camera would draw the scene: put on, read
        /// and taken off, where a camera has not put them on already. Many things read in one go cost one putting on.
        /// </summary>
        public static T AsDrawn<T>(Func<T> read)
        {
            int drawing = _drawing;  // more than none: asked from inside a frame, which takes them off itself
            _reading = true;
            Begin(null);
            _reading = false;
            try
            {
                return read();
            }
            finally
            {
                if (drawing == 0) Finish();
                else _drawing = drawing;
            }
        }

        /// <summary>
        /// Have <paramref name="renderer"/>, one this moves or hides, drawn as it stands in the frame, called each time it is
        /// put on. A scriptable pipeline draws a skin where its bones stood between frames, unless it is switched off and on
        /// in the frame (its own <c>forceMatrixRecalculationPerRender</c> changes nothing there): for a camera alone, since
        /// nothing draws it between frames. URP's GPU Resident Drawer draws any other renderer from
        /// a copy it takes between frames, and leaves one with a property block to the pipeline: so one without is given an
        /// empty block, taken back as the overlay is switched off or Play starts, and is drawn right from the next frame on,
        /// which this asks the editor for.
        /// </summary>
        public void Cover(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer)
            {
                if (_drawing == 0 || _reading || !renderer.enabled || GraphicsSettings.currentRenderPipeline == null) return;
                renderer.enabled = false;
                renderer.enabled = true;
                return;
            }
            if (renderer.HasPropertyBlock()) return;
            renderer.SetPropertyBlock(_empty ??= new MaterialPropertyBlock());
            _covered.Add(renderer);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();  // the drawer looks at its renderers in the player loop
        }

        void Uncover()
        {
            _read ??= new MaterialPropertyBlock();
            foreach (Renderer renderer in _covered)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_read);
                if (_read.isEmpty) renderer.SetPropertyBlock(null);  // one written since is another's
            }
            _covered.Clear();
        }

        // The callbacks held while any overlay is active, let go with the last.
        static void Listen(bool on)
        {
            _drawing = 0;
            if (on)
            {
                CameraDrawing.Starting += Begin;
                CameraDrawing.Ended += End;
                ScenePicking.Held = true;
                SceneView.duringSceneGui += Shown;
                EditorApplication.update += Finish;
                EditorApplication.playModeStateChanged += Played;
                AssemblyReloadEvents.beforeAssemblyReload += Leave;
            }
            else
            {
                CameraDrawing.Starting -= Begin;
                CameraDrawing.Ended -= End;
                ScenePicking.Held = false;
                SceneView.duringSceneGui -= Shown;
                EditorApplication.update -= Finish;
                EditorApplication.playModeStateChanged -= Played;
                AssemblyReloadEvents.beforeAssemblyReload -= Leave;
            }
        }

        // A camera starts: every overlay on, but where one is drawing already (a mirror's camera, drawn inside another's
        // frame; HDRP's, which starts every camera of a frame before it draws the first).
        internal static void Begin(Camera camera)
        {
            if (Keeps(camera) || Picks(camera) || _drawing++ > 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _starting.AddRange(_overlays);
            foreach (FrameOverlay overlay in _starting)
            {
                if (!overlay.Active) continue;
                overlay.On = true;
                _put.Push(overlay);
                Run(overlay._putOn);
            }
            _starting.Clear();
        }

        internal static void End(Camera camera)
        {
            if (Keeps(camera) || Picks(camera)) return;
            if (_drawing == 1) Finish();
            else if (_drawing > 1) _drawing--;
        }

        // Whether what camera draws is kept: a reflection probe's, which Unity bakes through such a camera.
        static bool Keeps(Camera camera) => camera != null && camera.cameraType == CameraType.Reflection;

        // Whether camera finds what is under the mouse rather than draws: a Scene view's, but as the view repaints.
        static bool Picks(Camera camera)
            => camera != null && camera.cameraType == CameraType.SceneView && Event.current?.type != EventType.Repaint;

        // A Scene view's own GUI: its camera has drawn, said to end or not.
        static void Shown(SceneView view) => Finish();

        // The frame is over, or (the editor's update) it began and nothing ended it: every overlay off.
        static void Finish()
        {
            if (_drawing == 0) return;
            _drawing = 0;
            while (_put.Count > 0) _put.Pop().Take();
        }

        // Play starts, with no reload to clear them where the project has it off: every renderer uncovered.
        static void Played(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode) return;
            foreach (FrameOverlay overlay in _overlays) overlay.Uncover();
        }

        // Before scripts reload: every overlay off, its renderers uncovered.
        internal static void Leave()
        {
            while (_overlays.Count > 0)
            {
                FrameOverlay last = _overlays[_overlays.Count - 1];
                last._inspectors.Clear();
                last.Active = false;
            }
        }

        void Take()
        {
            if (!On) return;
            On = false;
            if (_takeOff != null) Run(_takeOff);
            for (int i = _kept.Count - 1; i >= 0; i--)
            {
                var (moved, position, rotation, scale) = _kept[i];
                if (moved == null) continue;
                moved.localPosition = position;
                moved.localRotation = rotation;
                moved.localScale = scale;
            }
            foreach (Transform still in _still)
                if (still != null) still.hasChanged = false;
            _kept.Clear();
            _still.Clear();
        }

        static void Run(Action each)
        {
            try
            {
                each();
            }
            catch (Exception thrown)
            {
                Debug.LogException(thrown);
            }
        }
    }
}
