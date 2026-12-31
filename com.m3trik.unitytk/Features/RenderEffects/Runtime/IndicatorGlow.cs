using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using CompareFunction = UnityEngine.Rendering.CompareFunction;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// An indicator light seen from where a person stands. An indicator is an <see cref="EmissionTrack"/> with
    /// <see cref="EmissionTrack.states"/> (off, green, amber...). A real one is a few millimeters across, a pixel
    /// or two of a headset's view at a standing distance, and a delivery's look keeps bloom off, so neither its
    /// color nor its blinking would read from afar. While it is lit, each renderer wearing its material is drawn
    /// a glow card: a soft camera-facing disc in the emission's color, <see cref="Halo"/> times the light's size
    /// close up and never under <see cref="MinPixels"/> across, drawn for each camera as it renders, a headset's
    /// too: nothing is added to the scene and nothing is saved. Nothing asks for it, as an indicator always needs
    /// to be seen; the WebXR viewer draws the same (pythontk <c>net_utils/preview/kernel/indicators.js</c>), by the
    /// same rule: the light's size is its mesh's bounding sphere (about its box's center) times its largest scale,
    /// the card is added over the scene in its color times its opacity, a flat light's is folded onto its face
    /// (<see cref="Lay"/>), and the constants are its <c>MIN_PIXELS</c>, <c>HALO</c>, <c>LIT</c>, <c>FLAT</c>,
    /// <c>LIFT</c> and <c>STRETCH</c> (held to it by <c>unitytk/tests/test_indicator_glow_twin.py</c>).
    /// </summary>
    /// <remarks>
    /// Each track has its own, made as it is switched on and disposed as it is switched off (its <c>OnEnable</c> and
    /// <c>OnDisable</c>, which a scene's unload and a domain reload send too), so the card's material and disc are its
    /// track's and never outlive it. The card is the pipeline's unlit shader (<see cref="MaterialWriter"/>), made as
    /// its light is first lit before a camera, added over the scene where the pipeline's host has an additive switch
    /// (<see cref="IRenderPipelineHost.SetAdditive"/>: URP's), else blended over it as written (the Built-in pipeline's
    /// unlit shaders blend by their alpha alone): a player build includes it where the project's materials use it.
    /// Where the pipeline has no host or the build no such shader, no card is drawn, said once. A light under a Fade
    /// glows as its part shows (the Fade writes its twin, the track's emission in it): its card's opacity times the
    /// Fade's, none where the part is hidden, as the viewer's card takes its material's opacity; under a Highlight it
    /// glows as ever. A card has no size cap, as the viewer's has none: a part given
    /// states is an indicator, and a large one glows <see cref="Halo"/> times its own size; a cap would change both
    /// twins together, the viewer's first.
    /// </remarks>
    public sealed class IndicatorGlow : IDisposable
    {
        /// <summary>The least a lit indicator's glow covers on screen, in pixels across: enough for its color and its
        /// flashing to read from where a person stands, no more (at 10 a board's LEDs drew as balls several lenses wide; at 6
        /// they read as specks, a step too small: the user, 2026-11-29).</summary>
        public const float MinPixels = 8f;

        /// <summary>The glow's width over its light's, close up: a halo just past the lens (at 2.5 the card reached well
        /// past it).</summary>
        public const float Halo = 1.4f;

        /// <summary>Below this emission (its largest channel, linear) the light reads as off.</summary>
        public const float LitAbove = 0.01f;

        /// <summary>A light is flat where its box is at most this share as thick as the narrower of its other two sides: a
        /// lens or a dome (the course's are 0.38 as thick; half a ball, 0.5), whose card is folded onto its face.</summary>
        internal const float Flat = 0.6f;

        /// <summary>How far past its light's face a folded card lies, a share of its width: off a panel flush with that face,
        /// and under a fifth of a pixel far off, where the card is <see cref="MinPixels"/> wide.</summary>
        internal const float Lift = 0.02f;

        /// <summary>The most the half on the face is stretched to look whole, however far off that face it is seen: a view 76
        /// degrees off.</summary>
        internal const float Stretch = 4f;

        readonly EmissionTrack _track;
        // What the scanned material's emission map gives each part of it a light wears (MaterialWriter.EmissionHue), read once.
        readonly Dictionary<Rect, Color> _hues = new Dictionary<Rect, Color>();
        readonly List<(Renderer renderer, Color color, Vector3 center, float radius, Vector3 normal, float depth)> _cards = new List<(Renderer, Color, Vector3, float, Vector3, float)>();
        // Each mesh's lights of the track's material: its islands, measured once (Islands).
        readonly Dictionary<(Mesh, Material), List<(Vector3 center, float radius, Vector3 half, Rect patch)>> _islands = new Dictionary<(Mesh, Material), List<(Vector3, float, Vector3, Rect)>>();
        readonly List<(Vector3 center, float radius, Vector3 half, Rect patch)> _unmeshed = new List<(Vector3, float, Vector3, Rect)>(1);
        static readonly Rect Whole = new Rect(0f, 0f, 1f, 1f);  // the part a light wears of its image where its UVs cannot tell
        readonly List<Renderer> _lights = new List<Renderer>();  // its scope's renderers wearing its material, whoever writes them
        readonly List<Renderer> _found = new List<Renderer>();
        EffectWriter _scannedFor;  // the track's writer the lights were found under: another (a rescan, a Fade's taking them) finds them again
        Material _scannedMaterial;
        bool _scanned;
        readonly MaterialPropertyBlock _color = new MaterialPropertyBlock();
        readonly Dictionary<Mesh, (Vector3 center, float radius)> _spheres = new Dictionary<Mesh, (Vector3, float)>();
        Material _material;
        Texture2D _disc;
        Mesh _quad, _half;                     // Unity's; its upper half, a folded card's each side, its own
        string _colorProperty;
        bool _tried, _failed;                  // the card was made, or could not be (failed), for _triedFor
        IRenderPipelineHost _triedFor;
        bool _disposed;

        /// <summary>The glow of <paramref name="track"/>, drawn for each camera from now until it is disposed.</summary>
        internal IndicatorGlow(EmissionTrack track)
        {
            _track = track;
            CameraDrawing.Starting += Draw;
        }

        /// <summary>The card's material while it is made; null before its light is first lit, or where it cannot be.</summary>
        internal Material Card => _material;

        /// <summary>Draw it no more (its track switched off): its render callback let go, its card's material and disc destroyed.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CameraDrawing.Starting -= Draw;
            Release();
            _spheres.Clear();
        }

        /// <summary>
        /// Where a light of bounding sphere <paramref name="center"/>, <paramref name="radius"/> has its card for
        /// <paramref name="camera"/>, and how wide: at the light's center, depth-tested there, so what stands before the
        /// light (the case it sits in) hides it (moved toward the eye, its lower half stood before that case),
        /// <see cref="Halo"/> times its size, at least <see cref="MinPixels"/> across on the camera's screen at its
        /// distance from the eye.
        /// </summary>
        /// <param name="camera">The camera drawing.</param>
        /// <param name="center">The light's bounding sphere's center, world space (<see cref="Sphere"/>).</param>
        /// <param name="radius">Its radius, world units.</param>
        /// <param name="position">The card's center.</param>
        /// <param name="size">Its width, world units.</param>
        public static void Place(Camera camera, Vector3 center, float radius, out Vector3 position, out float size)
        {
            position = center;
            float least = 0f;
            if (!camera.orthographic && camera.pixelHeight > 0)
                least = MinPixels / camera.pixelHeight * 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Vector3.Distance(camera.transform.position, center);
            size = Mathf.Max(2f * radius * Halo, least);
        }

        /// <summary>
        /// A flat light's card, folded along its middle: the half that stands before the light's face faces the eye, as a
        /// round light's whole card does, and the other, which would sink behind that face and the panel round it, lies on
        /// the face, stretched as the view foreshortens it (at most <see cref="Stretch"/>), so the disc looks whole. It goes
        /// no further before the light than its own face, so what stands before the light hides it still.
        /// </summary>
        /// <param name="camera">The camera drawing.</param>
        /// <param name="normal">Which way the light's thin side looks, either way, world space (<see cref="Face"/>).</param>
        /// <param name="depth">How far its face stands from its center.</param>
        /// <param name="position">Its center (<see cref="Place"/>'s).</param>
        /// <param name="size">The card's width (<see cref="Place"/>'s).</param>
        /// <param name="facing">Places the upper half of a unit quad as the half facing the eye.</param>
        /// <param name="lying">Places it as the half on the face.</param>
        internal static void Lay(Camera camera, Vector3 normal, float depth, Vector3 position, float size, out Matrix4x4 facing, out Matrix4x4 lying)
        {
            Transform seen = camera.transform;
            Vector3 toEye = camera.orthographic ? -seen.forward : (seen.position - position).normalized;
            float cos = Vector3.Dot(normal, toEye);
            if (cos < 0f)
            {
                normal = -normal;
                cos = -cos;
            }
            Vector3 up = normal - toEye * cos;  // the way the face leans, across the view: the facing half's side
            float sin = up.magnitude;
            up = sin > 1e-4f ? up / sin : Vector3.ProjectOnPlane(seen.up, toEye).normalized;  // seen square on: any way
            Vector3 side = Vector3.Cross(toEye, up);  // each half's front (-Z) toward the eye, neither mirrored: a material may cull
            Vector3 down = (toEye * sin - up * cos) * Mathf.Min(1f / Mathf.Max(cos, 1e-4f), Stretch);
            Vector4 at = position + normal * (depth + Lift * size);
            at.w = 1f;
            facing = new Matrix4x4(side * size, up * size, -toEye * size, at);
            lying = new Matrix4x4(-side * size, down * size, -normal * size, at);
        }

        /// <summary>
        /// Whether a light whose box is <paramref name="half"/> its size each way, in the space <paramref name="at"/> places,
        /// is flat as it stands (<see cref="Flat"/>): which way its thin side looks and how far that face is from its center,
        /// world space; a zero <paramref name="normal"/> where it is round.
        /// </summary>
        internal static bool Face(Matrix4x4 at, Vector3 half, out Vector3 normal, out float depth)
        {
            normal = Vector3.zero;
            depth = 0f;
            Vector3 x = at.GetColumn(0) * half.x, y = at.GetColumn(1) * half.y, z = at.GetColumn(2) * half.z;
            float lx = x.magnitude, ly = y.magnitude, lz = z.magnitude;
            Vector3 thin = x, a = y, b = z;
            if (ly < lx && ly <= lz) (thin, a, b) = (y, z, x);
            else if (lz < lx && lz < ly) (thin, a, b) = (z, x, y);
            float narrow = Mathf.Min(a.magnitude, b.magnitude);
            if (narrow <= 0f || thin.magnitude > Flat * narrow) return false;
            normal = Vector3.Cross(a / a.magnitude, b / b.magnitude).normalized;
            depth = Mathf.Abs(Vector3.Dot(thin, normal));
            return normal != Vector3.zero;
        }

        /// <summary>
        /// The bounding sphere of what <paramref name="renderer"/> draws, world space: its mesh's (centered on the mesh's
        /// box, reaching its farthest vertex; the box's corners where a player cannot read the mesh) placed by the
        /// renderer's transform, its radius times the transform's largest scale; a renderer with no mesh, its bounds'.
        /// </summary>
        /// <param name="renderer">The light's renderer.</param>
        /// <param name="center">The sphere's center.</param>
        /// <param name="radius">Its radius, world units.</param>
        public static void Sphere(Renderer renderer, out Vector3 center, out float radius) => Sphere(renderer, null, out center, out radius);

        // The sphere, each mesh measured once into spheres where one is given (a glow's, measured as it draws).
        static void Sphere(Renderer renderer, Dictionary<Mesh, (Vector3 center, float radius)> spheres, out Vector3 center, out float radius)
        {
            Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                      : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (mesh == null)
            {
                Bounds bounds = renderer.bounds;
                center = bounds.center;
                radius = bounds.extents.magnitude;
                return;
            }
            (Vector3 center, float radius) local;
            if (spheres == null) local = Measure(mesh);
            else if (!spheres.TryGetValue(mesh, out local)) spheres[mesh] = local = Measure(mesh);
            Transform at = renderer.transform;
            Vector3 scale = at.lossyScale;
            center = at.TransformPoint(local.center);
            radius = local.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        }

        // A mesh's bounding sphere in its own space, as three.js's computeBoundingSphere makes it: its box's center and
        // the farthest vertex from it; the box's corners where its vertices cannot be read (a player, Read/Write off:
        // the editor reads every mesh).
        static (Vector3 center, float radius) Measure(Mesh mesh)
        {
            Bounds box = mesh.bounds;
            if (!mesh.isReadable && !Application.isEditor) return (box.center, box.extents.magnitude);
            var vertices = new List<Vector3>(mesh.vertexCount);
            mesh.GetVertices(vertices);
            float far = 0f;
            for (int i = 0; i < vertices.Count; i++) far = Mathf.Max(far, (vertices[i] - box.center).sqrMagnitude);
            return (box.center, Mathf.Sqrt(far));
        }

        /// <summary>
        /// The cards drawn now: where its track is lit (its states, its emission above <see cref="LitAbove"/>), each
        /// shown renderer wearing its material, with the color it glows (its emission in its part of the map's hue, its alpha the emission's
        /// largest channel, at most 1) and, where it is flat, its face (<see cref="Face"/>; a zero normal where it is
        /// round); none where it is not. One list, filled again on each call: a frame allocates nothing.
        /// </summary>
        internal List<(Renderer renderer, Color color, Vector3 center, float radius, Vector3 normal, float depth)> Cards()
        {
            _cards.Clear();
            EmissionTrack track = _track;
            if (track == null || !track.Live || track.states.Count == 0 || track.material == null) return _cards;
            Color emission = track.Emission;
            float lit = Mathf.Max(emission.r, Mathf.Max(emission.g, emission.b));
            if (lit < LitAbove) return _cards;
            if (!_scanned || _scannedFor != track.writer || _scannedMaterial != track.material) Scan(track);
            for (int r = 0; r < _lights.Count; r++)
            {
                Renderer renderer = _lights[r];
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) continue;
                float shown = Fade.AlphaAt(renderer.transform);
                if (shown <= 0f) continue;
                float alpha = Mathf.Min(1f, lit) * shown;
                Transform at = renderer.transform;
                Vector3 scale = at.lossyScale;
                float largest = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                Matrix4x4 placed = at.localToWorldMatrix;
                List<(Vector3 center, float radius, Vector3 half, Rect patch)> lights = Islands(renderer, track.material);
                for (int i = 0; i < lights.Count; i++)
                {
                    Face(placed, lights[i].half, out Vector3 normal, out float depth);
                    // A lens whose color is its map's (its states weigh it, they tint nothing) glows that color: its own part's.
                    Color hue = Hue(track.material, lights[i].patch);
                    var color = new Color(emission.r * hue.r, emission.g * hue.g, emission.b * hue.b, alpha);
                    _cards.Add((renderer, color, at.TransformPoint(lights[i].center), lights[i].radius * largest, normal, depth));
                }
            }
            return _cards;
        }

        Color Hue(Material material, Rect patch)
        {
            if (!_hues.TryGetValue(patch, out Color hue)) _hues[patch] = hue = MaterialWriter.EmissionHue(material, patch, RenderPipelineHosts.Current);
            return hue;
        }

        // The lights renderer draws of material, in its mesh's space: an island each of its submeshes' triangles wearing it
        // (one mesh may hold many: a board's fourteen lights combined), measured once per mesh. Its bounds where it has no mesh.
        List<(Vector3 center, float radius, Vector3 half, Rect patch)> Islands(Renderer renderer, Material material)
        {
            Mesh mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                      : renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (mesh == null)
            {
                Bounds box = renderer.localBounds;
                _unmeshed.Clear();
                _unmeshed.Add((box.center, box.extents.magnitude, box.extents, Whole));
                return _unmeshed;
            }
            if (_islands.TryGetValue((mesh, material), out List<(Vector3 center, float radius, Vector3 half, Rect patch)> found)) return found;
            var submeshes = new List<int>();
            Material[] worn = renderer.sharedMaterials;
            for (int i = 0; i < worn.Length && i < mesh.subMeshCount; i++)
                if (worn[i] != null && EffectWriter.Authored(worn[i]) == material) submeshes.Add(i);
            found = Islands(mesh, submeshes);
            _islands[(mesh, material)] = found;
            return found;
        }

        /// <summary>
        /// The separate lights the triangles of <paramref name="submeshes"/> of <paramref name="mesh"/> make: each island of
        /// them (welded by position, a lens's hard edges splitting its vertices), a sphere in the mesh's space as three.js
        /// measures one, about its box's center and reaching its farthest vertex, as the viewer measures each light, with
        /// half its box's size and the box its UVs make, the part of the material's images it wears (the whole image where the
        /// mesh has none); a submesh's bounds where a player cannot read the mesh (the editor reads every one).
        /// </summary>
        /// <param name="mesh">The mesh.</param>
        /// <param name="submeshes">The submeshes wearing the light's material.</param>
        internal static List<(Vector3 center, float radius, Vector3 half, Rect patch)> Islands(Mesh mesh, IReadOnlyList<int> submeshes)
        {
            var found = new List<(Vector3 center, float radius, Vector3 half, Rect patch)>();
            if (submeshes.Count == 0) return found;
            if (!mesh.isReadable && !Application.isEditor)
            {
                foreach (int s in submeshes)
                {
                    Bounds box = mesh.GetSubMesh(s).bounds;
                    found.Add((box.center, box.extents.magnitude, box.extents, Whole));
                }
                return found;
            }
            var vertices = new List<Vector3>(mesh.vertexCount);
            mesh.GetVertices(vertices);
            var uvs = new List<Vector2>(mesh.vertexCount);
            mesh.GetUVs(0, uvs);
            var welded = new int[vertices.Count];
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 v = vertices[i] * 1e5f;  // one spot to a hundred-thousandth of a unit
                var key = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
                if (!at.TryGetValue(key, out int w)) at[key] = w = at.Count;
                welded[i] = w;
            }
            var root = new int[at.Count];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Find(int x)
            {
                while (root[x] != x) x = root[x] = root[root[x]];
                return x;
            }
            var corners = new List<int>();
            var triangles = new List<int>();
            foreach (int s in submeshes)
            {
                mesh.GetTriangles(triangles, s);
                for (int t = 0; t + 2 < triangles.Count; t += 3)
                {
                    int a = Find(welded[triangles[t]]);
                    root[Find(welded[triangles[t + 1]])] = a;
                    root[Find(welded[triangles[t + 2]])] = a;
                }
                corners.AddRange(triangles);
            }
            var boxes = new Dictionary<int, Bounds>();
            var patches = new Dictionary<int, Rect>();
            foreach (int v in corners)
            {
                int island = Find(welded[v]);
                if (uvs.Count > 0)
                {
                    Vector2 uv = uvs[v];
                    patches[island] = patches.TryGetValue(island, out Rect part)
                        ? Rect.MinMaxRect(Mathf.Min(part.xMin, uv.x), Mathf.Min(part.yMin, uv.y), Mathf.Max(part.xMax, uv.x), Mathf.Max(part.yMax, uv.y))
                        : new Rect(uv, Vector2.zero);
                }
                if (boxes.TryGetValue(island, out Bounds box)) box.Encapsulate(vertices[v]);
                else box = new Bounds(vertices[v], Vector3.zero);
                boxes[island] = box;
            }
            var far = new Dictionary<int, float>();
            foreach (int v in corners)
            {
                int island = Find(welded[v]);
                float d = (vertices[v] - boxes[island].center).sqrMagnitude;
                if (!far.TryGetValue(island, out float most) || d > most) far[island] = d;
            }
            foreach (KeyValuePair<int, Bounds> island in boxes)
                found.Add((island.Value.center, Mathf.Sqrt(far[island.Key]), island.Value.extents, patches.TryGetValue(island.Key, out Rect worn) ? worn : Whole));
            return found;
        }

        // Find the lights again: every renderer in the track's scope wearing its material as authored, whether the track
        // writes it or a Fade or Highlight over it does (wearing that effect's twin); none where another track leads it.
        void Scan(EmissionTrack track)
        {
            _scanned = true;
            _scannedFor = track.writer;
            _scannedMaterial = track.material;
            _hues.Clear();
            _lights.Clear();
            if (!track.Leads()) return;
            RenderEffect.ScopeOf(track).GetComponentsInChildren(true, _found);
            foreach (Renderer renderer in _found)
                foreach (Material worn in renderer.sharedMaterials)
                    if (worn != null && EffectWriter.Authored(worn) == track.material)
                    {
                        _lights.Add(renderer);
                        break;
                    }
            _found.Clear();
        }

        /// <summary>
        /// The color its cards are drawn in, <paramref name="color"/> (linear, its alpha the opacity), as the card's
        /// shader is handed it: stored as a material stores a color (<see cref="MaterialColor.Encode"/>), which Unity
        /// converts back to linear on upload in a Linear project.
        /// </summary>
        internal MaterialPropertyBlock ColorBlock(Color color, string property)
        {
            _color.SetColor(property, MaterialColor.Encode(color));
            return _color;
        }

        void Draw(Camera camera)
        {
            if (_disposed) return;  // let go during this camera's callbacks, which were under way
            if (_track == null)
            {
                Dispose();  // its track destroyed with no OnDisable sent (an Edit Mode test's): nothing left behind
                return;
            }
            if (camera == null || camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection) return;
            List<(Renderer renderer, Color color, Vector3 center, float radius, Vector3 normal, float depth)> cards = Cards();
            if (cards.Count == 0 || !Ready(RenderPipelineHosts.Current)) return;
            Quaternion facing = camera.transform.rotation;  // the quad's front (-Z) toward the camera
            Color shown = cards[0].color;
            var draw = new RenderParams(_material) { camera = camera, matProps = ColorBlock(shown, _colorProperty) };
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card.color != shown)  // a light under a fade of its own: its own opacity
                {
                    shown = card.color;
                    draw.matProps = ColorBlock(shown, _colorProperty);
                }
                Place(camera, card.center, card.radius, out Vector3 position, out float size);
                draw.layer = card.renderer.gameObject.layer;
                if (card.normal == Vector3.zero)
                {
                    Graphics.RenderMesh(draw, _quad, 0, Matrix4x4.TRS(position, facing, Vector3.one * size));
                    continue;
                }
                Lay(camera, card.normal, card.depth, position, size, out Matrix4x4 near, out Matrix4x4 lying);
                Graphics.RenderMesh(draw, _half, 0, near);
                Graphics.RenderMesh(draw, _half, 0, lying);
            }
        }

        /// <summary>
        /// The card's material and mesh, made once for <paramref name="host"/>'s pipeline, the one drawing (again where
        /// another draws now): its unlit shader, added over the scene where the host has an additive switch, else
        /// blended over it as written, over a soft disc. Where it cannot be made, it is said once and not tried again for
        /// that pipeline; nothing it made is left behind.
        /// </summary>
        internal bool Ready(IRenderPipelineHost host)
        {
            if (_tried && host == _triedFor && (_failed || _material != null)) return !_failed;
            Release();
            _tried = _failed = true;
            _triedFor = host;
            if (host == null || host.Lit == null)
            {
                EffectWriter.Warn($"no render-pipeline host serves the {RenderPipelineHosts.NameOf(host)} pipeline, so no indicator light is drawn its glow");
                return false;
            }
            var material = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = "Indicator Glow", hideFlags = HideFlags.HideAndDontSave };
            Texture2D disc = Disc();
            var surface = new LitSurface { unlit = true, alpha = LitAlpha.Blend, doubleSided = true, baseMap = disc };
            if (!MaterialWriter.Write(material, surface, host))
            {
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(disc);
                EffectWriter.Warn($"the {host.Name} pipeline's unlit shader is not in this project or build, so no indicator light is drawn its glow");
                return false;
            }
            host.SetAdditive(material);  // false where it has none: the material is unchanged, blended as written
            // Depth-tested, writing no depth, as the viewer's: the scene before the light hides it (a shader with no
            // such switch, the Built-in pipeline's unlit, tests depth so already).
            if (material.HasProperty("_ZTest")) material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            _failed = false;
            _material = material;
            _disc = disc;
            _colorProperty = host.Lit.UnlitColor ?? host.Lit.BaseColor;
            _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            _half = Half();
            return true;
        }

        // The card's material, disc and half destroyed: it is disposed, or another pipeline draws. They are never saved.
        void Release()
        {
            if (_material != null) Object.DestroyImmediate(_material);
            if (_disc != null) Object.DestroyImmediate(_disc);
            if (_half != null) Object.DestroyImmediate(_half);
            _material = null;
            _disc = null;
            _half = null;
            _quad = null;
            _tried = _failed = false;
            _triedFor = null;
        }

        // The upper half of a unit quad, its uv the quad's.
        static Mesh Half()
        {
            var half = new Mesh
            {
                name = "Indicator Glow Half",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) },
                uv = new[] { new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
                triangles = new[] { 0, 2, 1, 2, 3, 1 },
            };
            half.RecalculateBounds();
            return half;
        }

        // A soft disc, opaque at its center, gone at its rim (white: the color is the card's).
        static Texture2D Disc()
        {
            const int size = 64;
            var disc = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { name = "Indicator Glow Disc", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                    float a = r >= 1f ? 0f : r < 0.25f ? 1f - r * 1.6f : 0.6f * (1f - (r - 0.25f) / 0.75f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            disc.SetPixels32(pixels);
            disc.Apply(false, true);
            return disc;
        }
    }
}
