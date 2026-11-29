using System;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using CompareFunction = UnityEngine.Rendering.CompareFunction;
using RenderQueue = UnityEngine.Rendering.RenderQueue;
using StencilOp = UnityEngine.Rendering.StencilOp;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// A glow card drawn over the scene in a colour, facing the camera, depth-tested and writing no depth. Drawn for a
    /// camera as it renders: nothing is added to the scene or saved; its material, texture and meshes, made for the
    /// pipeline drawing, go with it. Two looks: a disc lit to its middle at a light's centre, an indicator's
    /// (<see cref="IndicatorGlow"/>'s rule: <see cref="IndicatorGlow.Halo"/> times its bounding sphere, at least
    /// <see cref="IndicatorGlow.MinPixels"/> across), added over the scene as the viewer adds it, so what stands before
    /// the light hides it; or a ring, a highlight's mark round a small or mid-size part: a band of glow just outside a
    /// part's outline across the line of sight, its middle clear, standing before the part, so the part shows itself
    /// inside it and what it is mounted in (the flange a screw is sunk in) never hides it, blended over the scene in its
    /// colour as is (no gain: at its peak it is the colour an arrow glows). How wide the band is, and when a large part's
    /// outline takes over from it, its owner says (<see cref="Highlight.RingPixels"/>, <see cref="Highlight.OutlineShare"/>).
    /// </summary>
    /// <remarks>
    /// Prior art: <see cref="IndicatorGlow"/>'s card, its material, disc and placing, adopted whole for the disc. It keeps
    /// its own copy of the material and disc until it is moved onto this one (the BACKLOG's entry). For a small part the
    /// ring was weighed against an outline drawn from the part's mesh (an inverted hull) and a screen-space outline: a
    /// hull is depth-tested at the part, so it hides behind what a small part is sunk in as the card at its middle did,
    /// and a line round a part a few pixels across reads as a dot; a screen-space outline needs a pass of its own in each
    /// pipeline's renderer. A large part's mark is that hull (<see cref="HighlightOutline"/>): its ring lies past the
    /// frame. The ring is drawn on the hull's shader (one shader for a highlight's marks, which the highlight holds so a
    /// player build keeps it), not the pipeline's unlit: the Built-in pipeline's blended unlit takes no colour (a ring
    /// drew white there). Its mesh is an annulus, one for each share of its outer radius its inner takes (in 64ths), made
    /// once.
    /// </remarks>
    internal sealed class GlowCard : IDisposable
    {
        /// <summary>Segments around a ring: smooth at any size a part takes on screen.</summary>
        const int RingSegments = 64;

        /// <summary>The shares of its outer radius a ring's inner radius may take, in steps: one mesh each.</summary>
        const int RingSteps = 64;

        readonly bool _ring;
        readonly MaterialPropertyBlock _colour = new MaterialPropertyBlock();
        readonly Dictionary<Renderer, Bounds> _bounds = new Dictionary<Renderer, Bounds>();  // a ring's: each part's box, its own space
        readonly Dictionary<Renderer, (Vector3 centre, float radius)> _spheres = new Dictionary<Renderer, (Vector3, float)>();
        readonly Dictionary<int, Mesh> _rings = new Dictionary<int, Mesh>();
        Material _material;
        Texture2D _texture;
        Mesh _quad;
        string _colourProperty;
        bool _tried, _failed;  // the card was made, or could not be (failed), for _triedFor (a ring: _ringShader)
        IRenderPipelineHost _triedFor;
        Shader _ringShader;

        /// <summary>A card of either look.</summary>
        /// <param name="ring">A ring around a part's outline (a highlight's mark); false: a disc lit to its middle (an indicator's).</param>
        internal GlowCard(bool ring = false) => _ring = ring;

        /// <summary>The width on <paramref name="camera"/>'s screen, in pixels, of a card <paramref name="size"/> wide at <paramref name="position"/>; 0 for an orthographic camera.</summary>
        internal static float Pixels(Camera camera, Vector3 position, float size)
        {
            if (camera.orthographic || camera.pixelHeight <= 0) return 0f;
            float span = 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Vector3.Distance(camera.transform.position, position);
            return span > 0f ? size / span * camera.pixelHeight : 0f;
        }

        /// <summary>A disc's opacity <paramref name="r"/> from its middle (0) to its rim (1): lit to its middle, gone at its rim.</summary>
        internal static float Disc(float r) => r >= 1f ? 0f : r < 0.25f ? 1f - r * 1.6f : 0.6f * (1f - (r - 0.25f) / 0.75f);

        /// <summary>A ring's opacity <paramref name="u"/> across its band, from the part's outline (0) out (1): soft on the outline, brightest just past it, gone at its edge.</summary>
        internal static float Band(float u)
        {
            const float peak = 0.15f;
            if (u <= 0f || u >= 1f) return 0f;
            if (u < peak) return Mathf.SmoothStep(0f, 1f, u / peak);
            return Mathf.Pow(1f - (u - peak) / (1f - peak), 1.5f);
        }

        /// <summary>
        /// Where <paramref name="renderer"/>'s disc goes for <paramref name="camera"/> and how wide: at its bounding sphere's
        /// centre (<see cref="IndicatorGlow.Sphere"/>, measured once and carried by its transform after), sized by
        /// <see cref="IndicatorGlow.Place"/>.
        /// </summary>
        internal void Place(Camera camera, Renderer renderer, out Vector3 position, out float size)
        {
            Sphere(renderer, out Vector3 centre, out float radius);
            IndicatorGlow.Place(camera, centre, radius, out position, out size);
        }

        /// <summary>
        /// Where the ring around <paramref name="renderers"/> (one part, however many meshes) goes for
        /// <paramref name="camera"/>: its outline across the line of sight (the least of its boxes' and its bounding
        /// spheres' reach from their middle), standing that far before its front (at most a tenth of its distance), all
        /// measured as seen from there. False where there is nothing to ring.
        /// </summary>
        /// <param name="camera">The camera drawing.</param>
        /// <param name="renderers">The part's shown renderers.</param>
        /// <param name="position">The ring's centre.</param>
        /// <param name="inner">The part's outline radius, world units, at the ring.</param>
        /// <param name="perPixel">A pixel's width at the ring, world units; 0 where the camera has no pixels.</param>
        internal bool PlaceRing(Camera camera, List<Renderer> renderers, out Vector3 position, out float inner, out float perPixel)
        {
            position = default;
            inner = perPixel = 0f;
            if (renderers == null || renderers.Count == 0) return false;
            // The part's middle: the middle of its boxes' corners.
            var box = new Bounds();
            bool any = false;
            for (int r = 0; r < renderers.Count; r++)
            {
                Bounds local = LocalBounds(renderers[r]);
                Transform at = renderers[r].transform;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = at.TransformPoint(Corner(local, i));
                    if (!any) box = new Bounds(corner, Vector3.zero);
                    else box.Encapsulate(corner);
                    any = true;
                }
            }
            Vector3 middle = box.center, eye = camera.transform.position;
            Vector3 way = middle - eye;
            way = way.sqrMagnitude > 1e-12f ? way.normalized : camera.transform.forward;
            float across = 0f, front = 0f, reach = 0f;
            for (int r = 0; r < renderers.Count; r++)
            {
                Bounds local = LocalBounds(renderers[r]);
                Transform at = renderers[r].transform;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = at.TransformPoint(Corner(local, i)) - middle;
                    float along = Vector3.Dot(corner, way);
                    front = Mathf.Min(front, along);
                    across = Mathf.Max(across, (corner - way * along).magnitude);
                }
                Sphere(renderers[r], out Vector3 centre, out float radius);
                reach = Mathf.Max(reach, Vector3.Distance(centre, middle) + radius);
            }
            float outline = Mathf.Min(across, reach);
            float face = Vector3.Dot(middle - eye, way) + front;  // the part's front, along the line of sight
            if (face <= 1e-4f) return false;  // the eye is inside it
            float distance = face - Mathf.Min(outline, 0.1f * face);
            position = eye + way * distance;
            inner = outline * distance / face;
            if (camera.pixelHeight > 0)
                perPixel = (camera.orthographic ? 2f * camera.orthographicSize : 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * distance) / camera.pixelHeight;
            return true;
        }

        static Vector3 Corner(Bounds b, int i)
            => new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);

        // A renderer's bounding sphere, world space. Its own mesh's, measured once and carried by its transform after: a
        // readable one's (IndicatorGlow.Sphere), an unreadable one's box's (a sealed mesh is never read: in the editor its
        // vertices may come back empty, and the part measured as a point). One that draws another shape (skinned, batched),
        // its bounds' as it draws now.
        void Sphere(Renderer renderer, out Vector3 centre, out float radius)
        {
            Mesh own = HighlightOutline.OwnMesh(renderer);
            if (own == null)
            {
                Bounds world = renderer.bounds;
                centre = world.center;
                radius = world.extents.magnitude;
                return;
            }
            Transform at = renderer.transform;
            if (!_spheres.TryGetValue(renderer, out var local))
            {
                if (own.isReadable)
                {
                    IndicatorGlow.Sphere(renderer, out Vector3 measured, out float reach);
                    local = (at.InverseTransformPoint(measured), reach / Largest(at.lossyScale));
                }
                else
                    local = (own.bounds.center, own.bounds.extents.magnitude);
                _spheres[renderer] = local;
            }
            centre = at.TransformPoint(local.centre);
            radius = local.radius * Largest(at.lossyScale);
        }

        // What a renderer draws, in its own space: its own mesh's box (measured once); one that draws another shape (a
        // skinned mesh, whose box is its root bone's; a batched one, a combined mesh's), its world bounds as it first stood,
        // made local.
        Bounds LocalBounds(Renderer renderer)
        {
            if (_bounds.TryGetValue(renderer, out Bounds known)) return known;
            Bounds local;
            Mesh own = HighlightOutline.OwnMesh(renderer);
            if (own != null)
                local = own.bounds;
            else
            {
                Bounds world = renderer.bounds;
                Transform at = renderer.transform;
                local = new Bounds(at.InverseTransformPoint(world.center), Vector3.zero);
                for (int i = 0; i < 8; i++) local.Encapsulate(at.InverseTransformPoint(Corner(world, i)));
            }
            _bounds[renderer] = local;
            return local;
        }

        static float Largest(Vector3 scale) => Mathf.Max(1e-6f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z))));

        /// <summary>Draw <paramref name="renderer"/>'s disc for <paramref name="camera"/> at <paramref name="position"/>, <paramref name="size"/> wide, in <paramref name="colour"/> (linear, its alpha the opacity).</summary>
        internal void Draw(Camera camera, Renderer renderer, Vector3 position, float size, Color colour)
        {
            _colour.SetColor(_colourProperty, MaterialColor.Encode(colour));
            var draw = new RenderParams(_material) { camera = camera, matProps = _colour, layer = renderer.gameObject.layer };
            Graphics.RenderMesh(draw, _quad, 0, Matrix4x4.TRS(position, camera.transform.rotation, Vector3.one * size));
        }

        /// <summary>
        /// Draw a ring for <paramref name="camera"/> at <paramref name="position"/>, facing it, its band from
        /// <paramref name="inner"/> to <paramref name="outer"/> (world units), in <paramref name="colour"/> (linear, its
        /// alpha the opacity), on <paramref name="layer"/>; and, <paramref name="edge"/> wide (world units; 0: none), a line
        /// just inside its inner radius in <paramref name="edgeColour"/> (linear), as opaque as the ring.
        /// </summary>
        internal void DrawRing(Camera camera, int layer, Vector3 position, float inner, float outer, Color colour,
                               float edge = 0f, Color edgeColour = default)
        {
            if (outer <= 0f) return;
            // The mesh reaching in at least as far as the edge: the shader draws each pixel by its radius, exactly.
            float from = Mathf.Clamp01((inner - Mathf.Max(0f, edge)) / outer);
            int step = Mathf.Clamp(Mathf.FloorToInt(from * RingSteps), 0, RingSteps - 1);
            if (!_rings.TryGetValue(step, out Mesh mesh) || mesh == null) _rings[step] = mesh = Annulus(step / (float)RingSteps);
            _colour.SetColor(_colourProperty, MaterialColor.Encode(colour));
            _colour.SetVector(RingId, new Vector4(Mathf.Clamp01(inner / outer), Mathf.Max(0f, edge) / outer, 1f, 0f));
            _colour.SetColor(EdgeColourId, MaterialColor.Encode(edgeColour));
            var draw = new RenderParams(_material) { camera = camera, matProps = _colour, layer = layer };
            Graphics.RenderMesh(draw, mesh, 0, Matrix4x4.TRS(position, camera.transform.rotation, Vector3.one * outer));
        }

        static readonly int RingId = Shader.PropertyToID("_Ring");
        static readonly int EdgeColourId = Shader.PropertyToID("_EdgeColor");

        // A flat ring facing -Z, outer radius 1, inner radius share; its u the radius (share to 1), its band's and edge's
        // place worked out from it in the shader.
        static Mesh Annulus(float share)
        {
            var vertices = new Vector3[RingSegments * 2];
            var uv = new Vector2[RingSegments * 2];
            var triangles = new int[RingSegments * 6];
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                var way = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                vertices[i * 2] = way * share;
                vertices[i * 2 + 1] = way;
                uv[i * 2] = new Vector2(share, 0.5f);
                uv[i * 2 + 1] = new Vector2(1f, 0.5f);
                int next = (i + 1) % RingSegments, t = i * 6;
                triangles[t] = i * 2; triangles[t + 1] = next * 2; triangles[t + 2] = i * 2 + 1;
                triangles[t + 3] = i * 2 + 1; triangles[t + 4] = next * 2; triangles[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "Glow Ring", hideFlags = HideFlags.HideAndDontSave, vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The card's material and mesh, made once. A disc: for <paramref name="host"/>'s pipeline (again where another
        /// draws now), its unlit shader over the disc, added over the scene where the host has an additive switch, else
        /// blended over it as written. A ring: on the highlight's own shader (<paramref name="own"/>, the one a highlight
        /// holds, <see cref="Highlight.outlineShader"/>; null: found by its name), its band the texture, blended over the
        /// scene in its colour as is on either pipeline (added, it would read lighter than its colour over anything but
        /// black; the Built-in pipeline's blended unlit takes no colour at all). Where it cannot be made, it is said once and
        /// not tried again for that pipeline, or that shader.
        /// </summary>
        internal bool Ready(IRenderPipelineHost host, Shader own = null)
        {
            if (_ring) return ReadyRing(own);
            if (_tried && host == _triedFor && (_failed || _material != null)) return !_failed;
            Release();
            _tried = _failed = true;
            _triedFor = host;
            if (host == null || host.Lit == null)
            {
                EffectWriter.Warn($"no render-pipeline host serves the {RenderPipelineHosts.NameOf(host)} pipeline, so no highlight is drawn its mark");
                return false;
            }
            var material = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = "Glow Card", hideFlags = HideFlags.HideAndDontSave };
            Texture2D texture = Texture(_ring);
            if (!MaterialWriter.Write(material, new LitSurface { unlit = true, alpha = LitAlpha.Blend, doubleSided = true, baseMap = texture }, host))
            {
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(texture);
                EffectWriter.Warn($"the {host.Name} pipeline's unlit shader is not in this project or build, so no highlight is drawn its mark");
                return false;
            }
            host.SetAdditive(material);
            if (material.HasProperty("_ZTest")) material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            _failed = false;
            _material = material;
            _texture = texture;
            _colourProperty = host.Lit.UnlitColor ?? host.Lit.BaseColor;
            _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            return true;
        }

        // A ring's material: the highlight's own shader over the band, depth-tested, writing no depth, its stencil left alone.
        bool ReadyRing(Shader own)
        {
            if (_tried && (own == null || own == _ringShader)) return !_failed;
            Shader shader = own != null ? own : Shader.Find(HighlightOutline.ShaderName);
            Release();
            _tried = _failed = true;
            _ringShader = shader;
            if (shader == null || !shader.isSupported)
            {
                EffectWriter.Warn(HighlightOutline.Missing);
                return false;
            }
            Texture2D texture = Texture(ring: true);
            var material = new Material(shader) { name = "Glow Ring", hideFlags = HideFlags.HideAndDontSave, renderQueue = (int)RenderQueue.Transparent };
            material.SetTexture("_MainTex", texture);
            material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            material.SetFloat("_StencilComp", (float)CompareFunction.Always);
            material.SetFloat("_StencilPass", (float)StencilOp.Keep);
            _failed = false;
            _material = material;
            _texture = texture;
            _colourProperty = "_Color";
            return true;
        }

        /// <summary>Its material, texture and meshes destroyed, its measures forgotten.</summary>
        public void Dispose()
        {
            Release();
            foreach (Mesh mesh in _rings.Values)
                if (mesh != null) Object.DestroyImmediate(mesh);
            _rings.Clear();
            _bounds.Clear();
            _spheres.Clear();
        }

        void Release()
        {
            if (_material != null) Object.DestroyImmediate(_material);
            if (_texture != null) Object.DestroyImmediate(_texture);
            _material = null;
            _texture = null;
            _quad = null;
            _tried = _failed = false;
            _triedFor = null;
            _ringShader = null;
        }

        // Its look's texture, white (the colour is the card's): a disc's, radial; a ring's, a ramp across its band (u).
        static Texture2D Texture(bool ring)
        {
            const int size = 64;
            int rows = ring ? 4 : size;
            var texture = new Texture2D(size, rows, TextureFormat.RGBA32, false, true) { name = ring ? "Glow Ring Band" : "Glow Card Disc", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * rows];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < size; x++)
                {
                    float a = ring ? Band((x + 0.5f) / size)
                                   : Disc(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
