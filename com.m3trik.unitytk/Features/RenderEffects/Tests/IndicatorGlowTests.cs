using System.Linq;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// An indicator light read from where a person stands: a lit Emission Track with states is drawn a glow card at
    /// each renderer wearing its material, in the emission's color (as its shader is handed it), never under MinPixels
    /// across, the light's size its mesh's bounding sphere; an off one, or a track without states, none. Each track's
    /// card is its own, made once, said once where it cannot be (however many ask), blended where the pipeline has no
    /// additive switch, and gone, with its render callback, as its track is switched off. The WebXR viewer's twin is
    /// held to the same rule (its constants: unitytk/tests/test_indicator_glow_twin.py).
    /// </summary>
    public class IndicatorGlowTests
    {
        Stage _stage;

        [SetUp]
        public void SetUp() => _stage = new Stage();

        [TearDown]
        public void TearDown() => _stage.Dispose();

        static int Discs() => Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name == "Indicator Glow Disc");

        static int Cards() => Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name == "Indicator Glow");

        [Test]
        public void A_lit_indicator_is_carded_in_its_color_and_an_off_one_or_a_plain_track_is_not()
        {
            var material = _stage.Lit("lens_led", new LitSurface { emission = Color.white });
            var model = _stage.Node("Board");
            model.AddComponent<Animator>();
            var lens = _stage.Renderer("Lens", model.transform, material);
            var track = _stage.Node("lens_led", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "off", tint = Color.white, weight = 0f });
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 1f });
            track.ShowGlow();  // its OnEnable's, which an Edit Mode test is not sent
            try
            {
                track.SetState("off");
                track.Apply();
                Assert.That(track.Glow.Cards(), Is.Empty, "off: no glow");

                track.SetState("green");
                track.Apply();
                var card = track.Glow.Cards().Single();
                Assert.That(card.renderer, Is.SameAs(lens), "at the renderer wearing its material");
                Stage.AssertRgb(card.color, new Color(0f, 1f, 0f), "the emission's color");
                Assert.That(card.color.a, Is.EqualTo(1f));

                track.states.Clear();  // a track without states is no indicator
                Assert.That(track.Glow.Cards(), Is.Empty);
            }
            finally
            {
                track.HideGlow();
            }
        }

        // A lens whose color is its map's (its states weigh it and tint nothing) drew a white card over its red lens.
        [Test]
        public void A_lens_colored_by_its_map_is_carded_in_the_maps_hue()
        {
            var map = new Texture2D(8, 8, TextureFormat.RGBA32, false);  // a red lens in a dark surround
            map.SetPixels32(Enumerable.Range(0, 64).Select(i => i % 8 < 4 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 0, 255)).ToArray());
            map.Apply();
            var material = _stage.Lit("lens_led", new LitSurface { emission = Color.white, emissionMap = map });
            var model = _stage.Node("Board");
            model.AddComponent<Animator>();
            _stage.Renderer("Lens", model.transform, material);
            var track = _stage.Node("lens_led", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "red", tint = Color.white, weight = 1f });
            track.ShowGlow();
            try
            {
                track.SetState("red");
                track.Apply();
                Stage.AssertRgb(track.Glow.Cards().Single().color, Color.red, "the map's hue, as bright as the state lights it");
            }
            finally
            {
                track.HideGlow();
                Object.DestroyImmediate(map);
            }
        }

        // Lights sharing one image (parts combined onto an atlas) all glowed its mean: a red lens and a green one, both olive.
        [Test]
        public void Each_light_of_one_image_is_carded_in_the_hue_of_its_own_part_of_it()
        {
            var map = new Texture2D(8, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };  // four columns: red, black, green, black
            map.SetPixels32(Enumerable.Range(0, 64).Select(i => new[] { new Color32(255, 0, 0, 255), new Color32(0, 0, 0, 255), new Color32(0, 255, 0, 255), new Color32(0, 0, 0, 255) }[i % 8 / 2]).ToArray());
            map.Apply();
            var lenses = new Mesh  // two of a mesh, a meter apart, each over its own half of the image
            {
                vertices = new[] { -0.5f, 0.5f }.SelectMany(x => new[] { new Vector3(x - 0.05f, -0.05f), new Vector3(x + 0.05f, -0.05f), new Vector3(x - 0.05f, 0.05f), new Vector3(x + 0.05f, 0.05f) }).ToArray(),
                uv = new[] { 0f, 0.5f }.SelectMany(u => new[] { new Vector2(u, 0f), new Vector2(u + 0.5f, 0f), new Vector2(u, 1f), new Vector2(u + 0.5f, 1f) }).ToArray(),
                triangles = new[] { 0, 2, 1, 2, 3, 1, 4, 6, 5, 6, 7, 5 },
            };
            var material = _stage.Lit("atlas_led", new LitSurface { emission = Color.white, emissionMap = map });
            var model = _stage.Node("Board");
            model.AddComponent<Animator>();
            _stage.Renderer("Lens", model.transform, material).GetComponent<MeshFilter>().sharedMesh = lenses;
            var track = _stage.Node("atlas_led", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "on", tint = Color.white, weight = 1f });
            track.ShowGlow();
            try
            {
                track.SetState("on");
                track.Apply();
                var cards = track.Glow.Cards().OrderBy(card => card.center.x).ToList();
                Assert.That(cards.Count, Is.EqualTo(2), "premise: two lights");
                Stage.AssertRgb(cards[0].color, Color.red, "the left light: its half of the image");
                Stage.AssertRgb(cards[1].color, Color.green, "the right light: its half");
            }
            finally
            {
                track.HideGlow();
                Object.DestroyImmediate(map);
                Object.DestroyImmediate(lenses);
            }
        }

        // A light under a Fade was the Fade's alone, and drew no card: a part faded out and back in (a board taken out and
        // fitted again) kept its lights dark for good, its Fade still on at 1. It glows as its part shows: whole at the
        // Fade's 1, at its alpha below, none where the part is hidden.
        [Test]
        public void A_light_under_a_fade_glows_as_its_part_shows()
        {
            var material = _stage.Lit("board_led", new LitSurface { emission = Color.white });
            var model = _stage.Node("Door");
            model.AddComponent<Animator>();
            var board = _stage.Node("Board", model.transform);
            var lens = _stage.Renderer("Lens", board.transform, material);
            var track = _stage.Node("board_led", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "off", tint = Color.white, weight = 0f });
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 1f });
            track.ShowGlow();
            try
            {
                track.SetState("green");
                track.Apply();
                Assert.That(track.Glow.Cards().Single().renderer, Is.SameAs(lens), "premise: lit, carded");

                var fade = board.AddComponent<Fade>();
                fade.alpha = 1f;
                fade.Apply();
                track.Apply();
                var whole = track.Glow.Cards().Single();
                Assert.That(whole.renderer, Is.SameAs(lens), "under a Fade at 1: carded still");
                Assert.That(whole.color.a, Is.EqualTo(1f).Within(1e-4f));

                fade.alpha = 0.5f;
                fade.Apply();
                Assert.That(track.Glow.Cards().Single().color.a, Is.EqualTo(0.5f).Within(1e-4f), "at the Fade's alpha");

                fade.alpha = 0f;
                fade.Apply();
                Assert.That(track.Glow.Cards(), Is.Empty, "none where the part is hidden");
            }
            finally
            {
                track.HideGlow();
            }
        }

        // Fourteen board lights combined into one mesh drew one card sized by the whole mesh, meters across: the view washed in
        // their color each time they lit (2026-11-27, the course's walk 5). Each light, an island of the mesh, is carded alone.
        [Test]
        public void Lights_combined_into_one_mesh_are_carded_each_alone_at_its_own_size()
        {
            var material = _stage.Lit("board_leds", new LitSurface { emission = Color.white });
            var model = _stage.Node("Door");
            model.AddComponent<Animator>();
            // Two 2 mm lenses a meter apart in one mesh, each split along its hard edge (a vertex of its own per triangle).
            var mesh = _stage.Made(new Mesh { name = "two lights" });
            mesh.SetVertices(new System.Collections.Generic.List<Vector3>
            {
                new Vector3(0f, 0f, 0f), new Vector3(0.002f, 0f, 0f), new Vector3(0f, 0.002f, 0f),
                new Vector3(0.002f, 0f, 0f), new Vector3(0.002f, 0.002f, 0f), new Vector3(0f, 0.002f, 0f),
                new Vector3(1f, 0f, 0f), new Vector3(1.002f, 0f, 0f), new Vector3(1f, 0.002f, 0f),
                new Vector3(1.002f, 0f, 0f), new Vector3(1.002f, 0.002f, 0f), new Vector3(1f, 0.002f, 0f),
            });
            mesh.SetTriangles(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, 0);
            mesh.RecalculateBounds();
            var lights = _stage.Node("LIGHTS", model.transform);
            lights.AddComponent<MeshFilter>().sharedMesh = mesh;
            lights.AddComponent<MeshRenderer>().sharedMaterial = material;
            var track = _stage.Node("board_leds", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "off", tint = Color.white, weight = 0f });
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 1f });
            track.ShowGlow();
            try
            {
                track.SetState("green");
                track.Apply();
                var cards = track.Glow.Cards();
                Assert.That(cards.Count, Is.EqualTo(2), "a card per light");
                Assert.That(cards.Max(c => c.radius), Is.LessThan(0.002f), "each its own size, never the mesh's");
                Assert.That(Vector3.Distance(cards[0].center, cards[1].center), Is.EqualTo(1f).Within(1e-3f), "each at its own light");
            }
            finally
            {
                track.HideGlow();
            }
        }

        // Moved toward the eye by its light's radius, a card's lower half stood before the case the light sits in, and
        // drew through it: at the light's center, depth-tested, the case hides it.
        [Test]
        public void A_card_sits_at_its_lights_center_and_never_under_its_least_size()
        {
            var target = _stage.Made(new RenderTexture(100, 200, 16));
            var camera = _stage.Node("Eye").AddComponent<Camera>();
            camera.targetTexture = target;
            camera.fieldOfView = 60f;
            camera.transform.position = Vector3.zero;
            const float radius = 0.002f;  // a 4 mm lens, 10 m off

            IndicatorGlow.Place(camera, new Vector3(0f, 0f, 10f), radius, out Vector3 position, out float size);
            Assert.That(position, Is.EqualTo(new Vector3(0f, 0f, 10f)), "at the lens's center, never before it");
            float least = IndicatorGlow.MinPixels / 200f * 2f * Mathf.Tan(30f * Mathf.Deg2Rad) * 10f;
            Assert.That(size, Is.EqualTo(least).Within(1e-5f), "far off: MinPixels across");
            Assert.That(size, Is.GreaterThan(2f * radius * IndicatorGlow.Halo));

            IndicatorGlow.Place(camera, new Vector3(0f, 0f, 0.5f), 0.02f, out _, out float halo);  // close up: the halo
            Assert.That(halo, Is.EqualTo(2f * 0.02f * IndicatorGlow.Halo).Within(1e-6f));
        }

        // The course's door-open indicator, a lens flush in the door's panel, showed its glow on one side alone from its
        // picture's camera, 23 degrees off the panel (2026-11-29): the card, facing the camera at the lens's center, sank its
        // far half behind the panel, and seen square on, all of it. A flat light's is whole from anywhere, near or far.
        [TestCase(0f, 0.32f, 0.95f)]
        [TestCase(23f, 0.32f, 0.95f)]
        [TestCase(-60f, 0.32f, 0.95f)]
        [TestCase(23f, 4f, 0.9f)]  // drawn at its least size, a few dozen pixels
        public void A_flat_lights_card_is_whole_over_the_panel_it_sits_flush_in(float turn, float distance, float least)
        {
            EmissionTrack track = Lamp(PrimitiveType.Cylinder, out Transform board);
            Flat("Panel", board, PrimitiveType.Quad, new Vector3(0f, 0f, -0.0015f), Vector3.one * 2f);  // its face the lens's own
            (float left, float right) = Shown(track, EyeAt(turn, distance));
            Assert.That(Mathf.Min(left, right), Is.GreaterThanOrEqualTo(least),
                        $"seen {turn} degrees off its panel, {distance} m away, the share of its glow shown: left {left:F2}, right {right:F2}");
        }

        [TestCase(23f, 0)]     // from over the wall
        [TestCase(-23f, 128)]  // from beside it: at most the line where it meets the face, two pixels wide
        public void What_stands_before_a_flat_light_hides_its_glow(float turn, int most)
        {
            EmissionTrack track = Lamp(PrimitiveType.Cylinder, out Transform board);
            Flat("Panel", board, PrimitiveType.Quad, new Vector3(0f, 0f, -0.0015f), Vector3.one * 2f);
            Camera eye = EyeAt(turn, 0.32f);
            Color32[] open = _stage.Frame(eye);
            // The case it sits in: a wall over the lens's left half, standing 10 mm out of the panel.
            Flat("Case", board, PrimitiveType.Cube, new Vector3(-0.01f, 0f, -0.0065f), new Vector3(0.02f, 0.05f, 0.01f), 0.2f);
            bool[] wall = Differ(_stage.Frame(eye), open), glow = Glow(track, eye);
            int across = 0, beside = 0;
            for (int i = 0; i < glow.Length; i++)
                if (glow[i] && wall[i]) across++;
                else if (glow[i]) beside++;
            Assert.That(beside, Is.GreaterThan(100), "premise: its glow shows beside the wall");
            Assert.That(across, Is.LessThanOrEqualTo(most), "none of it over the wall standing before it");
        }

        // A lit light at the origin on a board: a lens 8 mm across, a cylinder's 3 mm thick along z, its size in its mesh, as
        // a DCC's; lit half, so its glow shows over its own face too.
        EmissionTrack Lamp(PrimitiveType shape, out Transform board)
        {
            GameObject primitive = _stage.Made(GameObject.CreatePrimitive(shape));
            primitive.SetActive(false);
            var size = new Vector3(0.008f, shape == PrimitiveType.Cylinder ? 0.0015f : 0.008f, 0.008f);  // a cylinder stands 2 tall
            var lens = _stage.Made(new Mesh { name = "Lens" });
            lens.CombineMeshes(new[]
            {
                new CombineInstance { mesh = primitive.GetComponent<MeshFilter>().sharedMesh, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(90f, 0f, 0f), size) },
            }, true, true);
            Material material = _stage.Lit("lens_led", new LitSurface { baseColor = Color.black, emission = Color.white });
            GameObject model = _stage.Node("Board");
            model.AddComponent<Animator>();
            board = model.transform;
            _stage.Renderer("Lens", board, material).GetComponent<MeshFilter>().sharedMesh = lens;
            var track = _stage.Node("lens_led", board).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 0.5f });
            track.SetState("green");
            track.Apply();
            return track;
        }

        // A plain shape on the board, drawn unlit in a dark gray.
        void Flat(string name, Transform board, PrimitiveType shape, Vector3 at, Vector3 scale, float gray = 0.05f)
        {
            GameObject made = _stage.Made(GameObject.CreatePrimitive(shape));
            made.name = name;
            made.GetComponent<Renderer>().sharedMaterial = _stage.Lit(name, new LitSurface { unlit = true, baseColor = new Color(gray, gray, gray, 1f) });
            made.transform.SetParent(board, false);
            made.transform.localPosition = at;
            made.transform.localScale = scale;
        }

        // An eye on the light at the origin, turn degrees round it from its front (-z), distance away.
        Camera EyeAt(float turn, float distance)
        {
            Camera eye = _stage.Eye(320, 320, 10f);
            eye.allowMSAA = false;
            eye.transform.position = Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 0f, -distance);
            eye.transform.LookAt(Vector3.zero);
            return eye;
        }

        // Which of eye's pixels track's glow changes.
        bool[] Glow(EmissionTrack track, Camera eye)
        {
            Color32[] with;
            track.ShowGlow();
            try
            {
                with = _stage.Frame(eye);
            }
            finally
            {
                track.HideGlow();
            }
            return Differ(with, _stage.Frame(eye));
        }

        static bool[] Differ(Color32[] one, Color32[] other)
        {
            var set = new bool[one.Length];
            for (int i = 0; i < one.Length; i++)
                set[i] = Mathf.Abs(one[i].r - other[i].r) + Mathf.Abs(one[i].g - other[i].g) + Mathf.Abs(one[i].b - other[i].b) > 4;
            return set;
        }

        // How much of the disc the light at the origin is given (Place) shows on eye's screen, each half of it: the share of
        // the pixels within 0.7 of its radius (its rim is faint) that its glow changes.
        (float left, float right) Shown(EmissionTrack track, Camera eye)
        {
            bool[] glow = Glow(track, eye);
            IndicatorGlow.Sphere(track.transform.parent.Find("Lens").GetComponent<Renderer>(), out Vector3 center, out float radius);
            IndicatorGlow.Place(eye, center, radius, out _, out float size);
            float reach = 0.7f * GlowCard.Pixels(eye, center, size) / 2f;
            int width = eye.targetTexture.width, left = 0, right = 0, lefts = 0, rights = 0;
            for (int i = 0; i < glow.Length; i++)
            {
                float x = i % width + 0.5f - width / 2f, y = i / width + 0.5f - width / 2f;
                if (x * x + y * y > reach * reach) continue;
                if (x < 0f) { lefts++; if (glow[i]) left++; }
                else { rights++; if (glow[i]) right++; }
            }
            Assert.That(Mathf.Min(lefts, rights), Is.GreaterThan(8), "premise: both halves of its disc in view");
            return (left / (float)lefts, right / (float)rights);
        }

        // The viewer measures a light by its mesh's bounding sphere times its largest scale: a round lens (a sphere, a
        // cylinder) measured by its world box's half-diagonal would come out up to sqrt(3) times as large.
        [Test]
        public void A_lights_size_is_its_meshs_bounding_sphere_times_its_largest_scale_as_the_viewer_measures_it()
        {
            var lens = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Sphere));  // its mesh: a sphere of radius 0.5
            lens.transform.position = new Vector3(1f, 2f, 3f);
            lens.transform.localScale = new Vector3(2f, 3f, 1f);
            IndicatorGlow.Sphere(lens.GetComponent<Renderer>(), out Vector3 center, out float radius);
            Assert.That(Vector3.Distance(center, lens.transform.position), Is.LessThan(1e-4f), "about its mesh's center, placed");
            Assert.That(radius, Is.EqualTo(0.5f * 3f).Within(1e-3f), "its farthest vertex times its largest scale");
            Assert.That(radius, Is.LessThan(lens.GetComponent<Renderer>().bounds.extents.magnitude - 0.1f), "never its box's corner");
        }

        // Unity takes a color handed through SetColor for sRGB and converts it in a Linear project, so the emission is
        // handed as a material stores it: an amber (1, 0.5, 0) handed as linear would glow (1, 0.21, 0).
        [Test]
        public void A_cards_color_reaches_its_shader_as_the_emission_it_glows()
        {
            var track = _stage.Node("lens_led").AddComponent<EmissionTrack>();
            var amber = new Color(1f, 0.5f, 0f, 0.8f);
            track.ShowGlow();
            try
            {
                MaterialPropertyBlock block = track.Glow.ColorBlock(amber, "_BaseColor");
                Vector4 stored = block.GetVector("_BaseColor");  // what the shader is handed, as Unity stored it
                Color expected = QualitySettings.activeColorSpace == ColorSpace.Linear ? amber : MaterialColor.Encode(amber);
                Assert.That(new[] { stored.x, stored.y, stored.z, stored.w },
                            Is.EqualTo(new[] { expected.r, expected.g, expected.b, expected.a }).Within(2e-3f),
                            "the emission as a material's color reaches its shader, its alpha the opacity");
            }
            finally
            {
                track.HideGlow();
            }
        }

        // A card that cannot be made is tried once for its pipeline and said once, however many indicators ask, so a
        // camera's every frame makes nothing again; one made is its indicator's own and goes with it.
        [Test]
        public void A_card_it_cannot_make_is_said_once_and_leaves_nothing_and_one_made_goes_with_its_indicator()
        {
            int discs = Discs(), cards = Cards();
            var first = _stage.Node("lens_led").AddComponent<EmissionTrack>();
            var second = _stage.Node("lamp_led").AddComponent<EmissionTrack>();
            string pipeline = "Unlit-less " + System.Guid.NewGuid().ToString("N");  // a warning this session has not said
            var shaderless = new PureRenderPipelineHost(pipeline) { Lit = LitTable.HighDefinition };  // no project here has HDRP
            first.ShowGlow();
            second.ShowGlow();
            try
            {
                LogAssert.Expect(LogType.Warning, new Regex(Regex.Escape(pipeline) + " pipeline's unlit shader"));
                Assert.That(first.Glow.Ready(shaderless), Is.False);
                Assert.That(first.Glow.Ready(shaderless), Is.False, "tried once for its pipeline");
                Assert.That(second.Glow.Ready(shaderless), Is.False);
                LogAssert.NoUnexpectedReceived();  // once, however many indicators ask
                Assert.That((Discs(), Cards()), Is.EqualTo((discs, cards)), "nothing left behind");

                var adds = new PureRenderPipelineHost("Adds") { Lit = _stage.Table };  // the project's shaders, an additive switch
                Assert.That(first.Glow.Ready(adds), Is.True);
                Assert.That(adds.Added.Select(m => m.name), Is.EqualTo(new[] { "Indicator Glow" }), "added over the scene, as the viewer's");
                Material card = first.Glow.Card;  // depth-tested, writing none: the scene before the light hides it
                if (card.HasProperty("_ZTest")) Assert.That(card.GetFloat("_ZTest"), Is.EqualTo((float)UnityEngine.Rendering.CompareFunction.LessEqual));
                if (card.HasProperty("_ZWrite")) Assert.That(card.GetFloat("_ZWrite"), Is.EqualTo(0f));
                Assert.That((Discs(), Cards()), Is.EqualTo((discs + 1, cards + 1)), "its own card");

                first.HideGlow();  // switched off: its OnDisable's, which a scene's unload and a domain reload send too
                Assert.That((Discs(), Cards()), Is.EqualTo((discs, cards)), "its card's material and disc with it");
            }
            finally
            {
                first.HideGlow();
                second.HideGlow();
            }
        }

        // Its pipeline's host answering that it has no additive switch is no failure: the card is drawn blended.
        [Test]
        public void A_card_is_blended_over_the_scene_where_its_pipelines_host_has_no_additive_switch()
        {
            var track = _stage.Node("lens_led").AddComponent<EmissionTrack>();
            track.ShowGlow();
            try
            {
                var blends = new PureRenderPipelineHost("Blends") { Lit = _stage.Table, Adds = false };
                Assert.That(track.Glow.Ready(blends), Is.True, "made all the same");
                Assert.That(blends.Added, Is.EqualTo(new[] { track.Glow.Card }), "asked for its additive switch");

                IRenderPipelineHost builtIn = RenderPipelineHosts.BuiltIn;  // the real host with none
                Assert.That(track.Glow.Ready(builtIn), Is.True, "made all the same");
                Assert.That(track.Glow.Card.shader.name, Is.EqualTo(builtIn.UnlitShader(true)),
                            "on the pipeline's unlit shader that blends by its alpha");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                track.HideGlow();
            }
        }

        [Test]
        public void An_indicator_listens_for_each_camera_while_switched_on_and_lets_go_as_it_is_switched_off()
        {
            var track = _stage.Node("lens_led").AddComponent<EmissionTrack>();
            int listening = CameraDrawing.Listeners;
            track.ShowGlow();  // its OnEnable's
            track.ShowGlow();
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening + 1), "drawn for each camera while switched on, once");
            track.HideGlow();  // its OnDisable's
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening), "let go as it is switched off");
            Assert.That(track.Glow, Is.Null);
        }

        [Test]
        public void A_glow_whose_track_was_destroyed_with_no_switching_off_lets_go_at_the_next_camera()
        {
            var material = _stage.Lit("lens_led", new LitSurface { emission = Color.white });
            var model = _stage.Node("Board");
            model.AddComponent<Animator>();
            _stage.Renderer("Lens", model.transform, material);
            var track = _stage.Node("lens_led", model.transform).AddComponent<EmissionTrack>();
            track.material = material;
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 1f });
            var target = _stage.Made(new RenderTexture(16, 16, 16));
            var camera = _stage.Node("Eye").AddComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = target;
            int listening = CameraDrawing.Listeners, discs = Discs(), cards = Cards();
            track.ShowGlow();
            track.SetState("green");
            track.Apply();
            camera.Render();
            Assert.That((Discs(), Cards()), Is.EqualTo((discs + 1, cards + 1)), "premise: lit, its card made as a camera drew");
            Object.DestroyImmediate(track);  // an Edit Mode test's: no OnDisable sent
            camera.Render();
            Assert.That(CameraDrawing.Listeners, Is.EqualTo(listening), "let go at the next camera");
            Assert.That((Discs(), Cards()), Is.EqualTo((discs, cards)), "its card with it");
        }
    }
}
