using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// <see cref="FrameOverlay"/>: what it changes is on the scene's objects while a camera draws and gone once it has,
    /// whichever camera draws (a Scene view in each of its draw modes, two of them, the Game view's, a preview scene's), but a
    /// reflection probe's, whose picture is kept. A click finds an object where it is drawn and leaves it its own before it
    /// returns, by the one hook of Unity's that is asked in time, held only while an overlay is active and nobody else holds
    /// it; without it, and where nothing is drawn, a click finds the object where its scene holds it. It is gone too where a frame threw, never ended, or
    /// scripts reload or Play starts in one; it marks no scene changed and leaves nothing to undo; what moves objects is put on
    /// before what reads where they stand; and it listens to nothing while no overlay is active.
    /// </summary>
    public class FrameOverlayTests
    {
        const string ScenePath = "Assets/UnitytkFrameOverlayTests.unity", PicturePath = "Assets/UnitytkFrameOverlayTests.exr";
        static readonly Vector3 Own = new Vector3(1f, 2f, 3f), Drawn = new Vector3(5f, 0f, 0f);

        Transform _box;
        Vector3 _kept;
        FrameOverlay _overlay;
        int _put;

        [SetUp]
        public void SetUp()
        {
            if (SceneManager.GetActiveScene().path == ScenePath) return;  // set up again after a reload in a test: its scene goes on
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _box = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            _box.name = "Box";
            _box.position = Own;
            _put = 0;
            _overlay = new FrameOverlay(
                () =>
                {
                    _put++;
                    _kept = _box.position;
                    _box.position = Drawn;
                },
                () => _box.position = _kept);
        }

        [TearDown]
        public void TearDown()
        {
            if (_overlay != null) _overlay.Active = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(ScenePath);
            AssetDatabase.DeleteAsset(PicturePath);
        }

        [Test]
        public void What_it_changes_is_there_while_a_camera_draws_and_gone_once_it_has()
        {
            Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Own), "not active: drawn as it is");
            _overlay.Active = true;
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)), "between frames it is its own");
            Assert.That(DrawnFrame.Found(() => (_box.position, _overlay.On)), Is.EqualTo((Drawn, true)), "drawn as the overlay puts it");
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)), "its own again");
            Assert.That(DrawnFrame.Found(() =>
            {
                _overlay.Active = false;
                return _box.position;
            }), Is.EqualTo(Own), "switched off while a camera draws: taken off at once");
            Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Own), "and put on no more");
        }

        [Test]
        public void It_listens_to_nothing_while_none_is_active()
        {
            int listening = CameraDrawing.Listeners;
            bool hooked = CameraDrawing.Hooked;
            var other = new FrameOverlay(() => { }, () => { });
            _overlay.Active = true;
            _overlay.Active = true;
            other.Active = true;
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening + 2), "a camera's start and end, once for all of them");
            _overlay.Active = false;
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening + 2), "one still active");
            other.Active = false;
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening), "none: nothing to run as a camera draws");
            Assert.That(CameraDrawing.Hooked, Is.EqualTo(hooked), "nor any callback of Unity's held");
        }

        [Test]
        public void Two_that_change_one_object_leave_it_its_own()
        {
            Vector3 kept = default;
            var other = new FrameOverlay(() =>
            {
                kept = _box.position;
                _box.position += Vector3.up;
            }, () => _box.position = kept);
            try
            {
                _overlay.Active = other.Active = true;
                DrawnFrame.Found(() => 0);
                Assert.That(_box.position, Is.EqualTo(Own), "taken off in the reverse of the order they were put on");
            }
            finally
            {
                other.Active = false;
            }
        }

        [Test]
        public void What_moves_objects_is_put_on_before_what_reads_where_they_stand_whichever_became_active_first()
        {
            foreach (bool moverFirst in new[] { true, false })
            {
                Vector3 read = default;
                var reader = new FrameOverlay(() => read = _box.position);
                FrameOverlay mover = null;
                mover = new FrameOverlay(() =>
                {
                    mover.Keep(_box);
                    _box.position = Drawn;
                }, order: -1);
                try
                {
                    (moverFirst ? mover : reader).Active = true;
                    (moverFirst ? reader : mover).Active = true;
                    DrawnFrame.Found(() => 0);
                    Assert.That(read, Is.EqualTo(Drawn), $"the mover active first: {moverFirst}");
                    Assert.That(_box.position, Is.EqualTo(Own));
                }
                finally
                {
                    mover.Active = reader.Active = false;
                }
            }
        }

        [Test]
        public void What_it_keeps_is_put_back_the_last_kept_first_and_is_not_left_saying_it_moved()
        {
            Transform child = new GameObject("Child").transform, watched = new GameObject("Watched").transform;
            child.SetParent(_box, false);
            watched.SetParent(_box, false);
            FrameOverlay moves = null;
            moves = new FrameOverlay(() =>
            {
                for (int i = 0; i < 2; i++)  // two rigs list one joint
                {
                    moves.Keep(_box);
                    _box.localPosition += Vector3.up;
                    _box.localRotation *= Quaternion.Euler(0f, 0f, 40f);
                    _box.localScale *= 2f;
                }
            });
            _box.hasChanged = child.hasChanged = false;
            watched.hasChanged = true;
            try
            {
                moves.Active = true;
                Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Own + Vector3.up * 2f));
                Assert.That((_box.localPosition, _box.localRotation, _box.localScale), Is.EqualTo((Own, Quaternion.identity, Vector3.one)));
                Assert.That((_box.hasChanged, child.hasChanged, watched.hasChanged), Is.EqualTo((false, false, true)), "Transform.hasChanged as it was");
            }
            finally
            {
                moves.Active = false;
            }
        }

        [Test]
        public void Read_as_drawn_it_is_on_for_the_read_alone()
        {
            Vector3 Read() => _box.position;
            Assert.That(FrameOverlay.AsDrawn(Read), Is.EqualTo(Own), "not active: as it stands");
            _overlay.Active = true;
            Assert.That(FrameOverlay.AsDrawn(() => (FrameOverlay.AsDrawn(Read), FrameOverlay.AsDrawn(Read), _overlay.On)), Is.EqualTo((Drawn, Drawn, true)));
            Assert.That(_put, Is.EqualTo(1), "read in one go: put on once");
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)));
            Assert.That(() => FrameOverlay.AsDrawn<int>(() => throw new InvalidOperationException("a reader's")), Throws.InvalidOperationException);
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)), "a read that throws leaves it its own too");
            Assert.That(DrawnFrame.Found(() => FrameOverlay.AsDrawn(Read)), Is.EqualTo(Drawn), "in a frame: as the frame has it");
        }

        [Test]
        public void It_is_active_while_an_inspector_of_it_is_open_or_its_preview_shows_something()
        {
            UnityEditor.Editor one = UnityEditor.Editor.CreateEditor(_box), two = UnityEditor.Editor.CreateEditor(_box.gameObject);
            try
            {
                _overlay.Open(one);
                _overlay.Open(two);
                Assert.That(string.Join(", ", _overlay.Inspected), Is.EqualTo($"{_box}, {_box.gameObject}"));
                _overlay.Close(one);
                Assert.That(_overlay.Active, Is.True, "one still open");
                _overlay.Active = true;
                _overlay.Close(two);
                Assert.That(_overlay.Active, Is.True, "its preview shows something yet");
                _overlay.Active = false;
                Assert.That(_overlay.Active, Is.False);
                Assert.That(_overlay.Inspected, Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(one);
                Object.DestroyImmediate(two);
            }
        }

        [Test]
        public void One_that_throws_is_said_and_the_others_are_put_on_and_taken_off()
        {
            var broken = new FrameOverlay(() => throw new InvalidOperationException("broken on"), () => throw new InvalidOperationException("broken off"));
            try
            {
                foreach (bool first in new[] { true, false })
                {
                    broken.Active = _overlay.Active = false;
                    (first ? broken : _overlay).Active = true;
                    (first ? _overlay : broken).Active = true;
                    LogAssert.Expect(LogType.Exception, new Regex("broken on"));
                    LogAssert.Expect(LogType.Exception, new Regex("broken off"));
                    Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Drawn));
                    Assert.That(_box.position, Is.EqualTo(Own));
                }
            }
            finally
            {
                broken.Active = false;
            }
        }

        // Two editor updates: the overlay's runs between them whatever order the updates take.
        static IEnumerator Updates()
        {
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator A_frame_that_threw_or_never_ended_is_taken_off_by_the_editors_next_update()
        {
            _overlay.Active = true;
            // A person's callback throws while a camera starts, after the overlay is on: what the pipeline makes of it is its own.
            void Throws(Camera camera) => throw new InvalidOperationException("a person's callback");
            CameraDrawing.Starting += Throws;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                using (var frame = new DrawnFrame()) frame.Camera.Render();
            }
            catch (InvalidOperationException)
            {
                // Raised through the render in one pipeline, logged in the other.
            }
            finally
            {
                CameraDrawing.Starting -= Throws;
            }
            yield return Updates();
            LogAssert.ignoreFailingMessages = false;
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)), "a frame that threw");
            Assert.That(_put, Is.GreaterThan(0), "it was on as the frame threw");

            FrameOverlay.Begin(null);
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Drawn, true)), "a frame begun, and nothing to end it");
            yield return Updates();
            Assert.That((_box.position, _overlay.On), Is.EqualTo((Own, false)), "taken off all the same");
            Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Drawn), "and the next frame is as any other");
            Assert.That(_box.position, Is.EqualTo(Own));
        }

        [UnityTest]
        public IEnumerator A_script_reload_in_the_middle_of_a_frame_takes_it_off()
        {
            const string on = "UnitytkFrameOverlayTests.On";
            Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath), Is.True);
            SessionState.SetBool(on, false);
            void Begun()
            {
                FrameOverlay.Begin(null);
                if (_overlay.On && _box.position == Drawn) SessionState.SetBool(on, true);
            }
            // A frame begins, and the reload cuts it off before the overlay hears of it: heard on both sides of it, as
            // Unity says nothing of the order.
            AssemblyReloadEvents.beforeAssemblyReload += Begun;
            _overlay.Active = true;
            _overlay.Cover(_box.GetComponent<Renderer>());
            AssemblyReloadEvents.beforeAssemblyReload += Begun;
            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();
            GameObject box = GameObject.Find("Box");
            Assert.That(SessionState.GetBool(on, false), Is.True, "it was on as the scripts reloaded");
            Assert.That(box.transform.position, Is.EqualTo(Own), "its own again before the reload");
            Assert.That(box.GetComponent<Renderer>().HasPropertyBlock(), Is.False, "nor does its renderer keep the block");
        }

        [Test]
        public void A_camera_drawn_inside_anothers_frame_leaves_it_on_until_the_outer_one_has_drawn()
        {
            // A mirror's: the Built-in pipeline lets a camera render as another starts, and a scriptable one does not.
            _overlay.Active = true;
            FrameOverlay.Begin(null);
            FrameOverlay.Begin(null);
            Assert.That(_put, Is.EqualTo(1), "put on once");
            FrameOverlay.End(null);
            Assert.That(_box.position, Is.EqualTo(Drawn), "the inner camera has drawn, the outer has not");
            FrameOverlay.End(null);
            Assert.That(_box.position, Is.EqualTo(Own));
        }

        [UnityTest]
        public IEnumerator Every_camera_of_the_editor_draws_it_and_leaves_the_object_its_own()
        {
            _overlay.Active = true;
            var on = new Dictionary<string, bool>();   // each camera that drew: it was on as it started
            var off = new Dictionary<string, bool>();  // and off once it, and each started with it, had drawn
            int drawing = 0, most = 0;  // HDRP starts every camera of a frame before it draws the first; the others start and draw each in turn
            string Kind(Camera camera) => camera.cameraType == CameraType.SceneView ? "Scene view " + camera.GetHashCode()
                                          : camera.cameraType != CameraType.Game ? camera.cameraType.ToString() : camera.name;
            void Starting(Camera camera)
            {
                most = Math.Max(most, ++drawing);
                on[Kind(camera)] = _box.position == Drawn && (!on.TryGetValue(Kind(camera), out bool was) || was);
            }
            void Ended(Camera camera)
            {
                bool left = _box.position == (--drawing > 0 ? Drawn : Own);
                off[Kind(camera)] = left && (!off.TryGetValue(Kind(camera), out bool was) || was);
            }
            CameraDrawing.Starting += Starting;
            CameraDrawing.Ended += Ended;
            var target = new RenderTexture(16, 16, 24);
            Scene preview = EditorSceneManager.NewPreviewScene();
            var views = new List<SceneView>();
            var cameras = new List<Camera>();
            try
            {
                foreach (string name in new[] { "Main", "Second" })  // two of the Game view's
                {
                    var camera = new GameObject(name).AddComponent<Camera>();
                    cameras.Add(camera);
                    camera.targetTexture = target;
                    camera.Render();
                }
                var inPreview = new GameObject("Preview scene").AddComponent<Camera>();
                SceneManager.MoveGameObjectToScene(inPreview.gameObject, preview);
                cameras.Add(inPreview);
                inPreview.cameraType = CameraType.Preview;
                inPreview.scene = preview;
                inPreview.targetTexture = target;
                inPreview.Render();
                for (int i = 0; i < 2; i++)
                {
                    var view = ScriptableObject.CreateInstance<SceneView>();  // two windows
                    views.Add(view);
                    view.Show();
                    view.position = new Rect(50, 50, 200, 200);
                }
                for (int frame = 0; frame < 4; frame++)
                {
                    foreach (SceneView view in views) view.SendEvent(new Event { type = EventType.Repaint });
                    yield return null;
                }
            }
            finally
            {
                CameraDrawing.Starting -= Starting;
                CameraDrawing.Ended -= Ended;
                foreach (SceneView view in views) view.Close();
                foreach (Camera camera in cameras) camera.targetTexture = null;
                EditorSceneManager.ClosePreviewScene(preview);
                Object.DestroyImmediate(target);
            }
            TestContext.WriteLine($"drawn by: {string.Join(", ", on.Keys)}; at once: {most}");
            Assert.That(on.Keys, Is.SupersetOf(new[] { "Main", "Second", "Preview" }));
            Assert.That(new List<string>(on.Keys).FindAll(k => k.StartsWith("Scene view")), Has.Count.EqualTo(2), "both Scene views");
            Assert.That(on.Values, Has.All.True, "each drew it as the overlay puts it: " + string.Join(", ", on));
            Assert.That(off.Values, Has.All.True, "each left it on for those still to draw, the last its own: " + string.Join(", ", off));
            Assert.That(off.Count, Is.EqualTo(on.Count));
            Assert.That(_box.position, Is.EqualTo(Own));
        }

        [Test]
        public void A_baked_reflection_holds_the_object_as_its_scene_does()
        {
            var probe = new GameObject("Probe").AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.resolution = 16;
            _overlay.Active = true;
            var seen = new List<Vector3>();
            void Starting(Camera camera)
            {
                if (camera.cameraType == CameraType.Reflection) seen.Add(_box.position);
            }
            CameraDrawing.Starting += Starting;
            try
            {
                Lightmapping.BakeReflectionProbe(probe, PicturePath);
            }
            finally
            {
                CameraDrawing.Starting -= Starting;
            }
            Assume.That(seen, Is.Not.Empty, "a pipeline Unity bakes a probe through a camera of");
            Assert.That(seen, Has.All.EqualTo(Own), "the picture is kept, in a file: a preview is no part of it");
            Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Drawn), "and the next camera draws it as the overlay puts it");
        }

        // Run in a mouse event of a Scene view looking along +Z, as a click or a tool runs.
        static IEnumerator InAView(Action<SceneView> run)
        {
            SceneView view = DrawnFrame.View(Vector3.zero, 8f);
            Exception thrown = null;
            bool ran = false;
            void OnMouseDown(SceneView drawing)
            {
                if (Event.current.type != EventType.MouseDown) return;
                Event.current.Use();
                ran = true;
                try
                {
                    run(drawing);
                }
                catch (Exception e)
                {
                    thrown = e;  // thrown here the view would only log it
                }
            }
            try
            {
                yield return null;
                yield return null;
                SceneView.duringSceneGui += OnMouseDown;
                view.SendEvent(new Event { type = EventType.MouseDown, mousePosition = view.position.size / 2f });
            }
            finally
            {
                SceneView.duringSceneGui -= OnMouseDown;
                view.Close();
            }
            if (thrown != null) ExceptionDispatchInfo.Capture(thrown).Throw();
            Assert.That(ran, Is.True, "the view took the event");
        }

        static string Picked(Vector3 at, GameObject[] ignore = null, GameObject[] filter = null)
        {
            GameObject found = HandleUtility.PickGameObject(HandleUtility.WorldToGUIPoint(at), false, ignore, filter);
            return found != null ? found.name : "nothing";
        }

        // Behind all, so that Unity finds something wherever it looks.
        static void Wall()
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Wall";
            wall.transform.position = Vector3.forward * 5f;
            wall.transform.localScale = new Vector3(60f, 60f, 1f);
        }

        [UnityTest]
        public IEnumerator A_click_finds_the_object_where_it_is_drawn_and_leaves_it_its_own_before_it_returns()
        {
            Vector3 own = _box.position = Vector3.left * 5f;
            var box = new[] { _box.gameObject };
            Wall();
            _overlay.Active = true;
            yield return InAView(view =>
            {
                foreach (bool gizmos in new[] { true, false })
                {
                    view.drawGizmos = gizmos;
                    foreach (var (at, ignore, filter, want, why) in new (Vector3, GameObject[], GameObject[], string, string)[]
                    {
                        (Drawn, null, null, "Box", "where it is drawn"),
                        (own, null, null, "Wall", "where its scene holds it: what is drawn there"),
                        (Drawn, box, null, "Wall", "left out: what stands behind it"),
                        (Drawn, null, box, "Box", "asked for alone"),
                    })
                    {
                        Assert.That(Picked(at, ignore, filter), Is.EqualTo(want), why);
                        Assert.That((_box.position, _overlay.On), Is.EqualTo((own, false)), why + ": its own as the pick returns");
                    }
                }
                view.drawGizmos = true;
                GameObject found = HandleUtility.PickGameObject(HandleUtility.WorldToGUIPoint(Drawn), out int slot);
                Assert.That((found == _box.gameObject, slot), Is.EqualTo((true, 0)), "with the material slot it hit");
                Transform copy = Object.Instantiate(_box);
                Assert.That(copy.position, Is.EqualTo(own), "a copy made in the event is of its own");
                Object.DestroyImmediate(copy.gameObject);
                Undo.RecordObject(_box, "Move");  // what a tool does with what it picked
                _box.position = Vector3.up;
                Undo.FlushUndoRecordObjects();
            });
            yield return Updates();
            Assert.That(_box.position, Is.EqualTo(Vector3.up), "a move made in the event stays");
            Undo.PerformUndo();
            Assert.That(_box.position, Is.EqualTo(own), "undone: its own");
            _overlay.Active = false;
            yield return InAView(view => Assert.That((Picked(own), Picked(Drawn)), Is.EqualTo(("Box", "Wall")), "with none active it is found where it stands"));
        }

        [UnityTest]
        public IEnumerator A_pick_that_leaves_an_object_out_or_asks_for_another_never_finds_it()
        {
            Vector3 own = _box.position = Vector3.left * 5f;
            GameObject[] box = { _box.gameObject }, other = { new GameObject("Other") };
            // Told that nothing is there 6000.3 ends its pick. 6000.7 looks again, by lists ScenePicking's own pick emptied: the
            // one place a script's finds what it left out.
            bool again = false;
            Asked = Anothers(nameof(Ends));
            try
            {
                yield return InAView(view => again = Picked(own) == "Box");
            }
            finally
            {
                Asked = null;
            }
            string held = again ? "Box" : "nothing";
            _overlay.Active = true;
            yield return InAView(view =>
            {
                Assert.That((Picked(Drawn, box), Picked(Drawn, null, other)), Is.EqualTo(("nothing", "nothing")), "where it is drawn");
                Assert.That((Picked(own, box), Picked(own, null, other), Picked(own, null, box)), Is.EqualTo((held, held, held)), $"where its scene holds it (Unity looks again: {again})");
            });
        }

        [UnityTest]
        public IEnumerator A_click_in_the_scene_view_selects_what_is_drawn_there_and_leaves_it_its_own()
        {
            _overlay.Active = true;
            SceneView view = DrawnFrame.View(Drawn, 2f);
            var left = new List<string>();
            try
            {
                for (int i = 0; i < 4; i++) yield return null;
                Selection.activeObject = null;
                foreach (EventType type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                {
                    view.SendEvent(new Event { type = type, mousePosition = view.position.size / 2f, clickCount = 1 });
                    if (_box.position != Own || _overlay.On) left.Add(type.ToString());
                }
                yield return null;
                Assert.That(Selection.activeGameObject, Is.SameAs(_box.gameObject));
                Assert.That(left, Is.Empty, "still on after the event");
            }
            finally
            {
                Selection.activeObject = null;
                view.Close();
            }
        }

        [UnityTest]
        public IEnumerator A_marquee_finds_the_object_where_its_scene_holds_it_and_leaves_it_so()
        {
            Vector3 own = _box.position = Vector3.left * 5f;
            _overlay.Active = true;
            yield return InAView(view =>
            {
                int Around(Vector3 at)
                {
                    Vector2 middle = HandleUtility.WorldToGUIPoint(at);
                    return HandleUtility.PickRectObjects(new Rect(middle.x - 40f, middle.y - 40f, 80f, 80f)).Length;
                }
                Assert.That((Around(own), Around(Drawn)), Is.EqualTo((1, 0)), "Unity asks nobody before a marquee's: none is put on");
                Assert.That((_box.position, _overlay.On), Is.EqualTo((own, false)));
            });
        }

        [UnityTest]
        public IEnumerator A_pick_made_while_one_is_answered_is_unitys_own_and_ends()
        {
            Vector3 own = _box.position = Vector3.left * 5f;
            _overlay.Active = true;
            var seen = new List<(string within, Vector3 at)>();
            // Unity asks these once it found nothing: one that picks again, as a package's may.
            GameObject Again(Camera camera, int layers, Vector2 position, GameObject[] ignore, GameObject[] filter, out int slot)
            {
                slot = 0;
                if (seen.Count > 10) throw new InvalidOperationException("picks without end");
                seen.Add((null, _box.position));
                if (seen.Count == 1) seen[0] = (Picked(Drawn), _box.position);
                return null;
            }
            HandleUtility.pickGameObjectCustomPasses += Again;
            try
            {
                yield return InAView(view =>
                {
                    Assert.That(Picked(Vector3.zero), Is.EqualTo("nothing"));
                    Assert.That((_box.position, _overlay.On), Is.EqualTo((own, false)), "off again once the first returns");
                });
            }
            finally
            {
                HandleUtility.pickGameObjectCustomPasses -= Again;
            }
            Assert.That(seen, Is.EqualTo(new[] { ("Box", Drawn), (null, own) }), "what it picks there it finds as it is drawn; then Unity looks again itself, with none on");
        }

        [UnityTest]
        public IEnumerator Every_draw_mode_draws_it_and_leaves_the_object_its_own()
        {
            _overlay.Active = true;
            SceneView view = DrawnFrame.View(Vector3.zero, 8f);
            var left = new List<string>();
            var without = new List<string>();
            int modes = 0;
            try
            {
                yield return Updates();
                foreach (DrawCameraMode mode in Enum.GetValues(typeof(DrawCameraMode)))
                {
                    try
                    {
                        view.cameraMode = SceneView.GetBuiltinCameraMode(mode);
                    }
                    catch (Exception)
                    {
                        continue;  // a name kept for one no longer there
                    }
                    int put = _put;
                    view.SendEvent(new Event { type = EventType.Repaint });
                    modes++;
                    if (_put == put) without.Add(mode.ToString());
                    if (_box.position != Own || _overlay.On) left.Add(mode.ToString());
                    yield return null;
                }
            }
            finally
            {
                view.cameraMode = SceneView.GetBuiltinCameraMode(DrawCameraMode.Textured);
                view.Close();
            }
            Assert.That(modes, Is.GreaterThan(20));
            Assert.That(left, Is.Empty, "still on once the view was drawn");
            Assert.That(without, Is.Empty, "drawn without it");
        }

        // What Unity asks before its own pick, by the name ScenePicking reads.
        static readonly FieldInfo First = typeof(HandleUtility).GetField("pickClosestGameObjectDelegate", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static Delegate Asked
        {
            get => (Delegate)First.GetValue(null);
            set => First.SetValue(null, value);
        }

        static GameObject Finds(Camera camera, int layers, Vector2 position, GameObject[] ignore, GameObject[] filter, out int slot)
        {
            slot = 0;
            return null;
        }

        static GameObject Ends(Camera camera, int layers, Vector2 position, GameObject[] ignore, GameObject[] filter, out int slot)
        {
            slot = 1;
            return null;
        }

        static Delegate Anothers(string answer = nameof(Finds)) => Delegate.CreateDelegate(First.FieldType, typeof(FrameOverlayTests).GetMethod(answer, BindingFlags.Static | BindingFlags.NonPublic));

        [Test]
        public void Unity_asks_it_before_a_pick_while_one_is_active_and_nobody_after()
        {
            Assert.That(First, Is.Not.Null, $"Unity {Application.unityVersion} has no HandleUtility.pickClosestGameObjectDelegate: a click finds a previewed object where its scene holds it (ScenePicking)");
            Assume.That(Asked, Is.Null, "nobody else holds it");
            var other = new FrameOverlay(() => { });
            _overlay.Active = true;
            Delegate ours = Asked;
            Assert.That(ours, Is.Not.Null, $"nor of the type it had in 6000.3: {First.FieldType}");
            other.Active = true;
            _overlay.Active = false;
            Assert.That(Asked, Is.SameAs(ours), "one still active");
            other.Active = false;
            Assert.That(Asked, Is.Null, "given back with the last");
            _overlay.Active = other.Active = true;
            FrameOverlay.Leave();  // before scripts reload
            Assert.That(Asked, Is.Null, "and before scripts reload");
        }

        [Test]
        public void Anothers_answer_to_a_pick_is_left()
        {
            Assume.That(Asked, Is.Null);
            Delegate anothers = Anothers();
            try
            {
                Asked = anothers;
                _overlay.Active = true;
                Assert.That(Asked, Is.SameAs(anothers), "held before one was active");
                _overlay.Active = false;
                Assert.That(Asked, Is.SameAs(anothers));

                Asked = null;
                _overlay.Active = true;
                Asked = anothers;
                _overlay.Active = false;
                Assert.That(Asked, Is.SameAs(anothers), "taken since");
            }
            finally
            {
                Asked = null;
            }
        }

        [UnityTest]
        public IEnumerator Where_unity_does_not_ask_it_a_click_finds_the_object_where_its_scene_holds_it()
        {
            Vector3 own = _box.position = Vector3.left * 5f;
            Wall();
            Asked = Anothers();  // finds nothing itself: Unity picks
            try
            {
                _overlay.Active = true;
                yield return InAView(view =>
                {
                    Assert.That((Picked(own), Picked(Drawn)), Is.EqualTo(("Box", "Wall")));
                    Assert.That((_box.position, _overlay.On), Is.EqualTo((own, false)), "its own, there too");
                });
            }
            finally
            {
                Asked = null;
            }
        }

        [UnityTest]
        public IEnumerator Drawing_marks_no_scene_changed_and_leaves_nothing_to_undo()
        {
            Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath), Is.True);
            int changes = 0, modifications = 0;
            void Changed(ref ObjectChangeEventStream stream) => changes += stream.length;
            UndoPropertyModification[] Modified(UndoPropertyModification[] each)
            {
                modifications += each.Length;
                return each;
            }
            Undo.IncrementCurrentGroup();
            yield return null;
            int group = Undo.GetCurrentGroup();
            ObjectChangeEvents.changesPublished += Changed;
            Undo.postprocessModifications += Modified;
            try
            {
                _overlay.Active = true;
                _overlay.Cover(_box.GetComponent<Renderer>());
                for (int i = 0; i < 3; i++)
                {
                    DrawnFrame.Found(() => 0);
                    Undo.FlushUndoRecordObjects();
                    yield return null;
                }
                _overlay.Active = false;
                yield return null;
                Assert.That(_put, Is.GreaterThanOrEqualTo(3));
                Assert.That(SceneManager.GetActiveScene().isDirty, Is.False, "the scene is as saved");
                Assert.That((changes, modifications), Is.EqualTo((0, 0)), "Unity heard of no change");
                Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group), "no undo step");
            }
            finally
            {
                ObjectChangeEvents.changesPublished -= Changed;
                Undo.postprocessModifications -= Modified;
            }
        }

        [UnityTest]
        public IEnumerator As_play_starts_with_no_reload_a_covered_renderer_is_its_own_and_a_pick_there_puts_nothing_on()
        {
            Assert.That(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath), Is.True);
            bool enabled = EditorSettings.enterPlayModeOptionsEnabled;
            EnterPlayModeOptions options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;
            var renderer = _box.GetComponent<Renderer>();
            _overlay.Active = true;
            _overlay.Cover(renderer);
            bool before = renderer.HasPropertyBlock();
            yield return new EnterPlayMode(false);
            bool covered = renderer.HasPropertyBlock();
            Vector3 played = DrawnFrame.Found(() => _box.position);
            string picked = null;
            int put = _put;
            yield return InAView(view => picked = $"{Picked(Own)}, {Picked(Drawn)}");
            put = _put - put;
            yield return new ExitPlayMode();
            EditorSettings.enterPlayModeOptions = options;
            EditorSettings.enterPlayModeOptionsEnabled = enabled;
            Assert.That((before, covered), Is.EqualTo((true, false)), "covered, and the player's as Play starts");
            Assert.That(played, Is.EqualTo(Own), "none is put on there");
            Assert.That((picked, put), Is.EqualTo(("Box, nothing", 0)), "nor for a pick");
            Assert.That(DrawnFrame.Found(() => _box.position), Is.EqualTo(Drawn), "back in Edit Mode: drawn as the overlay puts it");
        }

        [Test]
        public void A_covered_skin_is_switched_for_a_camera_alone([Values("a camera draws", "read between frames", "covered between frames")] string when)
        {
            // Between frames no camera draws it, so a read (an inspector's, at each paint) and an effect given a value leave it
            // alone. Built-in draws a skin where its bones stand, and switches none.
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            DrawnFrame.Found(() => 0);  // the first time it is drawn Built-in writes a new skin itself
            _overlay.Active = true;
            var covers = new FrameOverlay(() => _overlay.Cover(skin)) { Active = true };
            try
            {
                int before = EditorUtility.GetDirtyCount(skin);
                if (when == "a camera draws") DrawnFrame.Found(() => 0);
                else if (when == "read between frames") FrameOverlay.AsDrawn(() => 0);
                else _overlay.Cover(skin);  // as an effect does each time it is given a value
                bool switched = when == "a camera draws" && GraphicsSettings.currentRenderPipeline != null;
                Assert.That(EditorUtility.GetDirtyCount(skin) > before, Is.EqualTo(switched), when);
                Assert.That(skin.enabled, Is.True);
            }
            finally
            {
                covers.Active = false;
            }
        }

        [Test]
        public void A_covered_renderer_holds_a_block_while_the_overlay_is_active_and_a_persons_own_stays()
        {
            var renderer = _box.GetComponent<Renderer>();
            var written = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            block.SetFloat("_Mine", 1f);
            _overlay.Active = true;
            _overlay.Cover(renderer);
            _overlay.Cover(written);
            Assert.That(renderer.HasPropertyBlock() && written.HasPropertyBlock(), Is.True, "the GPU Resident Drawer leaves both to the pipeline");
            Renderer copy = Object.Instantiate(renderer);
            Assert.That(copy.HasPropertyBlock(), Is.False, "a copy takes none");
            written.SetPropertyBlock(block);  // a script's, since
            _overlay.Active = false;
            Assert.That(renderer.HasPropertyBlock(), Is.False, "its own again");
            Assert.That(written.HasPropertyBlock(), Is.True, "what another wrote is left");

            _overlay.Active = true;
            _overlay.Cover(written);
            Object.DestroyImmediate(renderer.gameObject);  // destroyed while covered
            _overlay.Active = false;
            written.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_Mine"), Is.EqualTo(1f), "one that had a block keeps it");
            _overlay = null;  // its object is gone
        }
    }
}
