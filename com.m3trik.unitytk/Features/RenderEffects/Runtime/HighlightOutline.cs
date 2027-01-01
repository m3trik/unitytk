using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// A highlight's outline: the edges a part shows, a constant number of pixels wide on each camera's screen, in the
    /// highlight's color, wherever they are, so a part that fills or overflows the view is still marked; where it runs
    /// past the frame, the band just inside the frame's edge over it is drawn too, so a part filling the whole view is
    /// framed. It is the outline of the part's outer silhouette: never inside it (an opening through a piece, a glass
    /// window, a piece in front of another), never over anything standing before the part. It stands a tenth of its
    /// distance toward the eye (<see cref="Stand"/>), so what the part is set in (a door's jamb) never hides it; a part
    /// under a <see cref="Fade"/> is outlined as strongly as it shows. Drawn for a camera as it renders: nothing is added
    /// to the scene or saved; its materials and the meshes it makes go with it.
    /// </summary>
    /// <remarks>
    /// <para>Prior art: the inverted hull, the standard real-time outline with no post-processing (a part's meshes drawn
    /// again, pushed out along their normals by a width in clip space, so it is constant in pixels), as Quick Outline
    /// (Chris Nolet, MIT) draws it for Unity: a stencil mask of the part, then the pushed meshes off the mask, which keeps
    /// the outline off the part's face where the part writes no depth (a faded part), and normals averaged per position,
    /// which close the cracks a hard-edged mesh's split normals open at its corners. Adopted as the technique, written
    /// here: the asset is a component that adds its materials to the renderer and needs Read/Write meshes. A screen-space
    /// outline (an edge pass over a mask, the other standard) was weighed and not adopted: the scripted URP renderer here
    /// has no post-processing pass and the Built-in pipeline needs its own, one per pipeline, where the hull is one shader
    /// both draw (no LightMode tag, as <c>ShadowPlane.shader</c>). Beyond it, as measured on a door set in a cabinet: a
    /// hull depth-tested at the part hides behind the jamb it is set in, so it stands off toward the eye as a highlight's
    /// ring does, its mask over all the part covers on screen (not only what shows), so standing off never draws it over a
    /// latch or a post before the part. That mask is the pixels every piece draws (<see cref="Own"/>: its own mesh drawn
    /// again, on the GPU, which reads nothing of it, so whether its import kept Read/Write does not matter; a skinned
    /// piece's pose, a batched one's share of its batch), and each silhouette piece's region with its openings (its mesh's
    /// convex hull, made once per mesh; the box a piece with none is outlined round), so no piece's outline shows
    /// through the part's openings (walked: a line along a locker bin's edge through the openings of a door's leaf, masked
    /// by its triangles alone), and no other piece masks more than it draws (walked: a column of solenoids along an open
    /// leaf's edge, each masked by its box, which reached past the leaf's silhouette at an angle, hid the leaf's outline
    /// along its long sides). A silhouette piece is outlined round that region, as it masks it, so nothing it masks hides
    /// its own outline (walked: an open leaf whose own mesh held more than its slab lost both long sides' outline under its
    /// own box); where the region reaches past its triangles (beside a pocket or a handle modeled in a leaf, seen at an
    /// angle), the outline stands off them by as much.
    /// <c>CommandBuffer.DrawRenderer</c>, the usual way to draw a renderer again as it draws, was
    /// weighed and not adopted: it runs in a camera's command buffer on the Built-in pipeline and in a renderer feature's
    /// pass on URP (its door), one each, where these draws go into either pipeline's queue as they are. And its push is the
    /// miter's reach across the line of sight, so a straight edge
    /// moves out the whole width, not the cosine a corner's diagonal gives. It needs the camera target's stencil, which
    /// every target Unity makes with a 24-bit depth has (URP's always). Every renderer of a part takes part, whatever its
    /// kind (walked: a door with two small skinned plugs among its 49 renderers was once sent back to its ring, past the
    /// frame): one that draws a shape its mesh is not (a skinned renderer, its bones' pose; a statically batched one, a
    /// combined mesh; another kind) is outlined round its bounds' box as it draws now (<see cref="OwnMesh"/>), and one
    /// whose mesh is not readable round its hull (<see cref="Hull"/>), where it is the part's silhouette
    /// (<see cref="Silhouette"/>), and either round what it draws anywhere else (<see cref="Own"/>), so a fitting standing
    /// past the part's edge carries the outline round it. A known
    /// limit, accepted: in a headset the frame's band lies under the lens's edge, where the part's edges in view carry the
    /// mark.</para>
    /// <para>The outline normals are made once per mesh, cached here: each vertex's is the angle-weighted average of the
    /// faces at its position, as long as its corner's miter (a cube's corner, the square root of 3), so every face moves
    /// out alike; turned into the world by the object's rotation alone, which keeps a box's corners' miters at any scale.
    /// A mesh imported without Read/Write has no copy a script can read, in the editor as in a player (the editor shows what
    /// a build draws): where it is the part's silhouette it is outlined round its convex hull, its corners read back once
    /// from the GPU, beside the frames (<see cref="ReadBack"/>), so an opening through it is not outlined. Nothing is made
    /// at import or saved for it: a hull stored beside each model was weighed, and would need a table found by mesh in every
    /// build and every model imported again. Until they are back, and where the device gives none, it is outlined round its
    /// own box, pushed out from the box's center over its half size, which is a box's corners' miter (exact on a door's
    /// leaf, a panel).</para>
    /// <para>The shader is kept in a player build by the scenes that reference it: a marking <see cref="Highlight"/> holds
    /// it (<see cref="Highlight.outlineShader"/>), as an effect holds its twins.</para>
    /// </remarks>
    internal sealed class HighlightOutline : IDisposable
    {
        /// <summary>The outline shader's name, beside this file (<c>HighlightOutline.shader</c>): a highlight's ring's too.</summary>
        internal const string ShaderName = "Hidden/m3trik/HighlightOutline";

        /// <summary>What is said, once, where the shader is missing or cannot draw.</summary>
        internal const string Missing = "the highlight marks' shader ('" + ShaderName + "') is not in this build, or does not draw " +
                                        "here, so no highlight is drawn its mark: build a scene whose highlight marks (it holds the shader)";

        /// <summary>
        /// The band's queue, the mask's, the hull's and the clear's after it: the first of the transparent queue, after the
        /// opaque scene and its sky, before the see-through parts and the panels, which draw over it where they stand before
        /// the part.
        /// </summary>
        internal const int Queue = 2501;

        /// <summary>
        /// How far the outline stands toward the eye, a share of its distance, as a ring stands before its part (at most a
        /// tenth of its distance, <see cref="GlowCard.PlaceRing"/>): what the part is set in, flush or a little proud (a
        /// door's jamb, the cabinet beside it), never hides it, and what stands further before it does.
        /// </summary>
        internal const float Stand = 0.1f;

        /// <summary>
        /// When a piece outlined only approximately (a skinned or batched renderer; an unreadable mesh) is outlined round
        /// its box or its hull: where it is the part's silhouette, as the largest piece on screen always is; another, where
        /// its box on screen covers at least this share of the largest's and reaches past it (a second leaf of a double door). Any
        /// other masks only the pixels it draws and is outlined round them (<see cref="Own"/>), never round its box, which
        /// would stray past or into the part's outline (walked: a blob by a door's hardware, a line across its open leaf,
        /// a U through its opening where a baffle as long as the leaf but a few centimeters across stood inside it, which a
        /// measure of length took for the leaf). The silhouette's pieces, exact or not, mask their regions too
        /// (<see cref="Draw"/>). Measured on screen, as the silhouette is: a volume would rank a thin sheet leaf below the
        /// block fixed to it. A readable mesh is outlined exactly at any size.
        /// </summary>
        internal const float Silhouette = 0.5f;

        /// <summary>The stencil bit it marks a part's pixels with, in URP's user range, cleared once its outline is drawn.</summary>
        const int StencilBit = 8;

        /// <summary>The longest a miter is, a share of the width: a corner sharper than a cube's is pushed no further.</summary>
        const float MaxMiter = 3f;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int RadialId = Shader.PropertyToID("_Radial");
        static readonly int BoxCenterId = Shader.PropertyToID("_BoxCenter");
        static readonly int BoxExtentsId = Shader.PropertyToID("_BoxExtents");

        readonly float _pixels;
        readonly MaterialPropertyBlock _props = new MaterialPropertyBlock();
        readonly Dictionary<Mesh, Mesh> _outlined = new Dictionary<Mesh, Mesh>();  // each mesh's copy with its outline normals; null where unreadable
        readonly Dictionary<Mesh, Mesh> _hulls = new Dictionary<Mesh, Mesh>();  // each mesh's convex hull; null where flat, or never read
        // The hull's corners of each mesh whose data is on its way back from the GPU.
        readonly Dictionary<Mesh, Task<List<Vector3>>> _reading = new Dictionary<Mesh, Task<List<Vector3>>>();
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<int> _triangles = new List<int>();
        readonly List<int> _submesh = new List<int>();
        readonly List<Rect> _onScreen = new List<Rect>();  // each piece's box on the camera's screen, as it draws now
        readonly List<Mesh> _poses = new List<Mesh>();  // each skinned piece's pose, baked as it is drawn: one each, kept
        readonly List<Material> _materials = new List<Material>();
        Material _band, _mask, _hull, _clear;
        Mesh _cube;  // the box drawn round a renderer whose own mesh it cannot draw: Unity's, never destroyed
        Shader _shader;
        bool _tried, _failed;

        /// <summary>An outline <paramref name="pixels"/> wide on screen.</summary>
        internal HighlightOutline(float pixels) => _pixels = pixels;

        /// <summary>
        /// The mesh <paramref name="renderer"/> draws as it stands, which its outline is drawn from; null where it draws
        /// another shape (a skinned renderer, its bones' pose; a statically batched one, a combined mesh; one of another
        /// kind), whose outline is drawn round its bounds' box instead.
        /// </summary>
        internal static Mesh OwnMesh(Renderer renderer)
            => renderer is MeshRenderer && !renderer.isPartOfStaticBatch && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;

        /// <summary>
        /// Its four materials, made once on <paramref name="held"/> (a highlight's <see cref="Highlight.outlineShader"/>;
        /// null: the shader by its name, which the editor always finds). Where the shader is missing or cannot draw here,
        /// it is said once and not tried again for it.
        /// </summary>
        internal bool Ready(Shader held)
        {
            if (_tried && (held == null || held == _shader)) return !_failed;
            Shader shader = held != null ? held : Shader.Find(ShaderName);
            Release();
            _tried = _failed = true;
            _shader = shader;
            if (shader == null || !shader.isSupported)
            {
                EffectWriter.Warn(Missing);
                return false;
            }
            const ColorWriteMask rgb = ColorWriteMask.All & ~ColorWriteMask.Alpha;  // the target's alpha left as it is
            // Each band pixel once (the bit it sets), then the bit over all the part covers, then the outline off it.
            _band = Make(shader, "Highlight Outline Band", Queue, 0f, band: _pixels, CompareFunction.LessEqual,
                         CompareFunction.NotEqual, StencilOp.Replace, rgb);
            _mask = Make(shader, "Highlight Outline Mask", Queue + 1, 0f, band: 0f, CompareFunction.Always,
                         CompareFunction.Always, StencilOp.Replace, 0);
            _hull = Make(shader, "Highlight Outline", Queue + 2, _pixels, band: 0f, CompareFunction.LessEqual,
                         CompareFunction.NotEqual, StencilOp.Replace, rgb, Stand);
            _clear = Make(shader, "Highlight Outline Clear", Queue + 3, _pixels, band: 0f, CompareFunction.Always,
                          CompareFunction.Always, StencilOp.Zero, 0);
            _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            _failed = false;
            return true;
        }

        static Material Make(Shader shader, string name, int queue, float push, float band, CompareFunction depth,
                             CompareFunction stencil, StencilOp pass, ColorWriteMask color, float stand = 0f)
        {
            var material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave, renderQueue = queue };
            material.SetFloat("_Push", push);
            material.SetFloat("_Stand", stand);
            material.SetFloat("_Band", band);
            material.SetFloat("_ZTest", (float)depth);
            material.SetFloat("_Stencil", StencilBit);
            material.SetFloat("_StencilComp", (float)stencil);
            material.SetFloat("_StencilPass", (float)pass);
            material.SetFloat("_ColorMask", (float)color);
            return material;
        }

        /// <summary>
        /// Draw the outline of <paramref name="renderers"/> (one part, however many meshes: the edges of all of them
        /// together) for <paramref name="camera"/>, in <paramref name="color"/> (linear, its alpha the opacity), each
        /// renderer as strongly as it shows (<see cref="Fade.AlphaAt"/>). Before any outline, every piece masks the pixels it
        /// draws (<see cref="Own"/>), and each piece that is the part's silhouette (<see cref="Silhouette"/>) its region too
        /// (<see cref="Hull"/> where it draws its own mesh, else its box), so the outline is the part's outer silhouette alone. A
        /// silhouette piece is outlined round its region, so nothing it masks hides its outline; any other round what it
        /// draws (read exactly, its triangles along their outline normals; else its own geometry out from its box's center),
        /// so no kind of renderer leaves a part unmarked or breaks its outline, and none strays. Call <see cref="Ready"/>
        /// first.
        /// </summary>
        internal void Draw(Camera camera, List<Renderer> renderers, Color color)
        {
            if (_mask == null || renderers == null) return;
            // Each piece's box on screen, and the largest: what is the part's silhouette.
            _onScreen.Clear();
            int largest = -1;
            for (int r = 0; r < renderers.Count; r++)
            {
                _onScreen.Add(renderers[r] != null ? OnScreen(camera, renderers[r]) : Rect.zero);
                if (largest < 0 || Area(_onScreen[r]) > Area(_onScreen[largest])) largest = r;
            }
            int posed = 0;
            for (int r = 0; r < renderers.Count; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null) continue;
                float shown = Fade.AlphaAt(renderer.transform);
                if (shown <= 0f) continue;
                _props.SetColor(ColorId, MaterialColor.Encode(new Color(color.r, color.g, color.b, color.a * shown)));
                _props.SetFloat(RadialId, 0f);
                int layer = renderer.gameObject.layer;
                Mesh source = OwnMesh(renderer);
                Mesh outlined = source != null ? Outlined(source) : null;
                // Where it is the part's silhouette, its region masks too: its openings are the part's inside.
                bool silhouette = r == largest || Silhouettes(_onScreen[r], _onScreen[largest]);
                if (outlined != null)
                {
                    // Read exactly: its pixels its triangles (all of them, the outlined copy's one submesh); its region its
                    // convex hull (none where it is flat: its triangles). Outlined round what it masks: its region where it is
                    // the silhouette, which nothing of it then hides, else its triangles.
                    Matrix4x4 at = renderer.localToWorldMatrix;
                    Mesh hull = Hull(source), region = hull != null ? hull : outlined;
                    Render(_band, camera, layer, outlined, 0, at);
                    Render(_mask, camera, layer, outlined, 0, at);
                    if (silhouette) Render(_mask, camera, layer, region, 0, at);
                    Render(_clear, camera, layer, region, 0, at);
                    Render(_hull, camera, layer, silhouette ? region : outlined, 0, at);
                    continue;
                }
                // Its pixels are what it draws, and where it is no silhouette its outline is round them. Where it is, it is
                // outlined round the region it masks: an unreadable mesh's hull, as a read one's.
                Mesh around = silhouette && source != null ? Hull(source) : null;
                if (around != null)
                {
                    Matrix4x4 at = renderer.localToWorldMatrix;
                    Own(camera, renderer, layer, outlined: false, ref posed);
                    Render(_mask, camera, layer, around, 0, at);
                    Render(_clear, camera, layer, around, 0, at);
                    Render(_hull, camera, layer, around, 0, at);
                    continue;
                }
                // Else a box: an unreadable mesh's own (placed by its transform), or its bounds as it draws now (a skinned part
                // posed, a batched one where it stands).
                Matrix4x4 boxAt;
                if (source != null)
                {
                    Bounds own = source.bounds;
                    boxAt = renderer.localToWorldMatrix * Matrix4x4.TRS(own.center, Quaternion.identity, Vector3.Max(own.size, Vector3.one * 1e-4f));
                }
                else
                {
                    Bounds world = renderer.bounds;
                    if (world.size == Vector3.zero) continue;
                    boxAt = Matrix4x4.TRS(world.center, Quaternion.identity, Vector3.Max(world.size, Vector3.one * 1e-4f));
                }
                Own(camera, renderer, layer, outlined: !silhouette, ref posed);
                Box(_cube.bounds);
                Render(_clear, camera, layer, _cube, 0, boxAt);  // its box, pushed out: all it draws and its outline round it
                // Its box as its region and its outline only where it is the part's silhouette: round any other (a plug, a
                // fitting on it, a baffle in it) it would stray past or into the part's outline, and would mask the part's
                // own outline where it reaches past what the piece draws (walked: a column of solenoids along an open
                // leaf's edge).
                if (!silhouette) continue;
                Render(_mask, camera, layer, _cube, 0, boxAt);
                Render(_hull, camera, layer, _cube, 0, boxAt);
            }
        }

        /// <summary>
        /// The pixels <paramref name="renderer"/> draws as it stands, whatever its mesh, drawn into the part's mask and as
        /// its band: a GPU draw, which reads nothing of the mesh, so it is the same whether its import kept Read/Write or
        /// not. A mesh renderer's mesh, every submesh it draws (a statically batched one's, its share of the combined mesh,
        /// where its batch stands: <see cref="Renderer.localToWorldMatrix"/>); a skinned one's pose now
        /// (<see cref="SkinnedMeshRenderer.BakeMesh(Mesh, bool)"/>, into the <paramref name="posed"/>th mesh kept for it);
        /// one of another kind draws no mesh, and masks nothing. Where it is <paramref name="outlined"/> round them (a piece
        /// that is no silhouette of the part), the same geometry again as its outline, each vertex out from the center of
        /// the box of what it draws over that box's half size: a box's corners' miters, so a box-shaped fitting is outlined
        /// evenly and a narrower part of one by the share of the box it spans, no vertex further than a corner's miter from
        /// where it is drawn, and a side that faces the box's center not at all.
        /// </summary>
        void Own(Camera camera, Renderer renderer, int layer, bool outlined, ref int posed)
        {
            Mesh mesh;
            Matrix4x4 at;
            Bounds drawn;  // the box of what it draws, in the mesh's own space
            int first = 0, count;
            if (renderer is SkinnedMeshRenderer skinned)
            {
                if (skinned.sharedMesh == null) return;
                if (posed == _poses.Count) _poses.Add(null);
                if (_poses[posed] == null) _poses[posed] = new Mesh { name = "Highlight Outline Pose", hideFlags = HideFlags.HideAndDontSave };
                mesh = _poses[posed++];
                skinned.BakeMesh(mesh, true);  // in its transform's own space, its scale undone
                mesh.RecalculateBounds();  // a bake leaves them empty, and a draw is culled by them
                at = skinned.transform.localToWorldMatrix;
                drawn = mesh.bounds;
                count = mesh.subMeshCount;
            }
            else if (renderer is MeshRenderer batched && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                mesh = filter.sharedMesh;
                at = renderer.localToWorldMatrix;
                drawn = mesh.bounds;
                count = mesh.subMeshCount;
                if (renderer.isPartOfStaticBatch)
                {
                    renderer.GetSharedMaterials(_materials);  // a submesh each in the batch
                    first = batched.subMeshStartIndex;
                    count = Mathf.Min(_materials.Count, mesh.subMeshCount - first);
                    drawn = Brought(at.inverse, renderer.bounds);  // its share's, where the batch stands
                }
            }
            else return;
            for (int s = first; s < first + count; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                Render(_band, camera, layer, mesh, s, at);
                Render(_mask, camera, layer, mesh, s, at);
            }
            if (!outlined || drawn.size == Vector3.zero) return;
            // Its outline, and the bit given back over all of it: where its bounds are not what it draws (a rig's), the
            // clear of its box alone would leave some.
            Box(drawn);
            for (int s = first; s < first + count; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                Render(_hull, camera, layer, mesh, s, at);
                Render(_clear, camera, layer, mesh, s, at);
            }
        }

        // box, axis-aligned in the world, as the axis-aligned box round it in the space into brings a point to.
        static Bounds Brought(Matrix4x4 into, Bounds box)
        {
            var brought = new Bounds(into.MultiplyPoint3x4(box.center), Vector3.zero);
            for (int i = 0; i < 8; i++) brought.Encapsulate(into.MultiplyPoint3x4(Corner(box, i)));
            return brought;
        }

        // The ith of b's eight corners (bit 0: x, bit 1: y, bit 2: z; clear is min, set is max).
        internal static Vector3 Corner(Bounds b, int i)
            => new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);

        /// <summary>
        /// Whether a piece whose box covers <paramref name="piece"/> on screen is the part's silhouette beside the largest
        /// piece, covering <paramref name="largest"/>: at least <see cref="Silhouette"/> of its area, and reaching past it.
        /// </summary>
        internal static bool Silhouettes(Rect piece, Rect largest)
            => Area(piece) >= Silhouette * Area(largest)
               && (piece.xMin < largest.xMin - 1f || piece.xMax > largest.xMax + 1f || piece.yMin < largest.yMin - 1f || piece.yMax > largest.yMax + 1f);

        static float Area(Rect rect) => rect.width * rect.height;

        // The pixels renderer's box covers on camera's screen, as it draws now: its own mesh's box where it draws one, placed
        // by its transform; else its bounds. Where a corner is at or behind the eye, the whole screen and past it.
        static Rect OnScreen(Camera camera, Renderer renderer)
        {
            Mesh own = OwnMesh(renderer);
            Bounds box = own != null ? own.bounds : renderer.bounds;
            Matrix4x4 at = own != null ? renderer.localToWorldMatrix : Matrix4x4.identity;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 seen = camera.WorldToScreenPoint(at.MultiplyPoint3x4(Corner(box, i)));
                if (seen.z <= camera.nearClipPlane)
                    return Rect.MinMaxRect(-camera.pixelWidth, -camera.pixelHeight, 2f * camera.pixelWidth, 2f * camera.pixelHeight);
                x0 = Mathf.Min(x0, seen.x);
                y0 = Mathf.Min(y0, seen.y);
                x1 = Mathf.Max(x1, seen.x);
                y1 = Mathf.Max(y1, seen.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        // Pushed out from box's center over its half size: a box's corners' miters, for a mesh with no outline normals (the
        // cube drawn as a piece's box; a piece's own geometry, box the box of what it draws).
        void Box(Bounds box)
        {
            _props.SetFloat(RadialId, 1f);
            _props.SetVector(BoxCenterId, box.center);
            _props.SetVector(BoxExtentsId, box.extents);
        }

        // One of a piece's draws, as its property block stands now: the queue orders them, every piece's mask before any hull.
        void Render(Material material, Camera camera, int layer, Mesh mesh, int submesh, Matrix4x4 at)
            => Graphics.RenderMesh(new RenderParams(material)
            {
                camera = camera,
                layer = layer,
                matProps = _props,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off,
            }, mesh, submesh, at);

        /// <summary>
        /// <paramref name="source"/>'s convex hull, with its own outline normals, made once and kept: the region an exactly
        /// outlined piece masks where it is the part's silhouette, so an opening through it (a door's window, a bin's mouth)
        /// is its inside, never outlined, and a round part stays round. Null where it spans no volume (flat), or its corners
        /// are not back from the GPU yet, or never come (<see cref="ReadBack"/>).
        /// </summary>
        internal Mesh Hull(Mesh source)
        {
            if (_hulls.TryGetValue(source, out Mesh made)) return made;
            List<Vector3> corners;
            if (source.isReadable)
            {
                source.GetVertices(_vertices);
                corners = Supports(_vertices.ToArray());
            }
            else
            {
                if (!_reading.TryGetValue(source, out Task<List<Vector3>> reading)) _reading.Add(source, reading = ReadBack(source));
                if (!reading.IsCompleted) return null;
                _reading.Remove(source);
                corners = reading.Result;
            }
            made = ConvexHull(corners);
            if (made != null) made.name = source.name + " (Hull)";
            _hulls[source] = made;
            return made;
        }

        /// <summary>Whether a mesh's corners are still on their way back from the GPU, its piece outlined round its box.</summary>
        internal bool Reading => _reading.Count > 0;

        /// <summary>
        /// The hull's corners of <paramref name="source"/>, a mesh imported without Read/Write, from the vertex buffer it is
        /// drawn from: the one copy a build keeps. Never waited for: the GPU hands it over a frame or two later, and it is
        /// measured on a worker thread, where a leaf of tens of thousands of vertices would hold a frame up. None where the
        /// device gives none, the positions are packed (Player Settings' Vertex Compression), or what comes back is not the
        /// mesh's (its box another).
        /// </summary>
        static Task<List<Vector3>> ReadBack(Mesh source)
        {
            int stream = source.GetVertexAttributeStream(VertexAttribute.Position);
            GraphicsBuffer buffer = SystemInfo.supportsAsyncGPUReadback && stream >= 0
                                    && source.GetVertexAttributeDimension(VertexAttribute.Position) == 3
                                    && source.GetVertexAttributeFormat(VertexAttribute.Position) == VertexAttributeFormat.Float32
                ? source.GetVertexBuffer(stream) : null;
            if (buffer == null) return Task.FromResult(new List<Vector3>());
            int stride = buffer.stride / sizeof(float), first = source.GetVertexAttributeOffset(VertexAttribute.Position) / sizeof(float);
            Bounds box = source.bounds;
            var landed = new TaskCompletionSource<float[]>();
            AsyncGPUReadback.Request(buffer, read =>
            {
                landed.SetResult(read.hasError ? Array.Empty<float>() : read.GetData<float>().ToArray());
                buffer.Dispose();
            });
            return landed.Task.ContinueWith(read => Supports(Corners(read.Result, stride, first, box)), TaskScheduler.Default);
        }

        // The positions in a vertex buffer's data, stride floats a vertex, the first at first; none where their box is not box.
        static Vector3[] Corners(float[] data, int stride, int first, Bounds box)
        {
            var corners = new Vector3[data.Length / stride];
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            for (int i = 0, at = first; i < corners.Length; i++, at += stride)
            {
                corners[i] = new Vector3(data[at], data[at + 1], data[at + 2]);
                low = Vector3.Min(low, corners[i]);
                high = Vector3.Max(high, corners[i]);
            }
            float off = (low - box.min).magnitude + (high - box.max).magnitude;
            return off <= 1e-3f * box.size.magnitude ? corners : Array.Empty<Vector3>();
        }

        // The directions a hull is first measured along: a Fibonacci sphere, even all round.
        static readonly Vector3[] Directions = Sphere(96);

        // How far a corner may stand out of its mesh's hull, a share of the mesh's size: a millimeter on a door's leaf.
        const float Short = 5e-4f;

        // The corners past which a hull is measured no closer: a round part's, whose every pass finds more.
        const int ManyCorners = 512;

        static Vector3[] Sphere(int count)
        {
            var ways = new Vector3[count];
            float turn = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < count; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / count, r = Mathf.Sqrt(1f - y * y), a = turn * i;
                ways[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            return ways;
        }

        // The corners of vertices' hull, each once: the points furthest along each direction, then, while one stands out of the
        // hull these make (Short), along each of its faces. A blunt corner, which no direction met, is found there: a leaf's
        // beside a pocket modeled in it, 6 mm short of it before.
        static List<Vector3> Supports(Vector3[] vertices)
        {
            var found = new List<Vector3>();
            if (vertices.Length == 0) return found;
            Vector3 low = vertices[0], high = vertices[0];
            foreach (Vector3 way in Directions)
            {
                Vector3 corner = Furthest(vertices, way);
                low = Vector3.Min(low, corner);
                high = Vector3.Max(high, corner);
                if (!found.Contains(corner)) found.Add(corner);
            }
            float least = Short * (high - low).magnitude;
            for (int pass = 0; pass < 3 && found.Count <= ManyCorners; pass++)
            {
                List<(int a, int b, int c)> faces = Faces(found);
                if (faces == null) break;  // flat
                int before = found.Count;
                foreach (var f in faces)
                {
                    Vector3 on = found[f.a], way = Vector3.Cross(found[f.b] - on, found[f.c] - on);
                    float length = way.magnitude;
                    if (length <= 0f) continue;
                    way /= length;
                    Vector3 corner = Furthest(vertices, way);
                    if (Vector3.Dot(corner - on, way) > least && !found.Contains(corner)) found.Add(corner);
                }
                if (found.Count == before) break;
            }
            return found;
        }

        // The vertex furthest along way. Its loop calls nothing, as a door's leaf holds tens of thousands of vertices.
        static Vector3 Furthest(Vector3[] vertices, Vector3 way)
        {
            float x = way.x, y = way.y, z = way.z, far = float.MinValue;
            int best = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                float along = vertices[i].x * x + vertices[i].y * y + vertices[i].z * z;
                if (along > far)
                {
                    far = along;
                    best = i;
                }
            }
            return vertices[best];
        }

        // The faces of points' convex hull, facing out; null where they span no volume. Grown a point at a time: each point
        // outside it replaces the faces it sees with faces from the edge of what it sees.
        static List<(int a, int b, int c)> Faces(List<Vector3> points)
        {
            int n = points.Count;
            if (n < 4) return null;
            Vector3 low = points[0], high = points[0];
            for (int i = 1; i < n; i++)
            {
                low = Vector3.Min(low, points[i]);
                high = Vector3.Max(high, points[i]);
            }
            float eps = Mathf.Max((high - low).magnitude * 1e-5f, 1e-9f);
            // A first tetrahedron: two points far apart, the third furthest from their line, the fourth from their plane.
            int a = 0, b = 0, c = -1, d = -1;
            for (int i = 1; i < n; i++)
                if ((points[i] - points[a]).sqrMagnitude > (points[b] - points[a]).sqrMagnitude) b = i;
            float best = eps;
            for (int i = 0; i < n; i++)
            {
                float off = Vector3.Cross(points[b] - points[a], points[i] - points[a]).magnitude / Mathf.Max((points[b] - points[a]).magnitude, eps);
                if (off > best) { best = off; c = i; }
            }
            if (c < 0) return null;
            Vector3 plane = Vector3.Cross(points[b] - points[a], points[c] - points[a]).normalized;
            best = eps;
            for (int i = 0; i < n; i++)
            {
                float off = Mathf.Abs(Vector3.Dot(points[i] - points[a], plane));
                if (off > best) { best = off; d = i; }
            }
            if (d < 0) return null;
            Vector3 inside = (points[a] + points[b] + points[c] + points[d]) / 4f;
            var faces = new List<(int a, int b, int c)>();
            void Add(int x, int y, int z)
            {
                // Facing away from the inside.
                if (Vector3.Dot(Vector3.Cross(points[y] - points[x], points[z] - points[x]), points[x] - inside) < 0f) faces.Add((x, z, y));
                else faces.Add((x, y, z));
            }
            Add(a, b, c);
            Add(a, b, d);
            Add(a, c, d);
            Add(b, c, d);
            bool Sees(int p, (int a, int b, int c) f)
            {
                Vector3 normal = Vector3.Cross(points[f.b] - points[f.a], points[f.c] - points[f.a]);
                float length = normal.magnitude;
                return length > 0f && Vector3.Dot(normal / length, points[p] - points[f.a]) > eps;
            }
            var seen = new List<(int a, int b, int c)>();
            var edges = new HashSet<(int, int)>();
            for (int p = 0; p < n; p++)
            {
                if (p == a || p == b || p == c || p == d) continue;
                seen.Clear();
                for (int f = faces.Count - 1; f >= 0; f--)
                    if (Sees(p, faces[f]))
                    {
                        seen.Add(faces[f]);
                        faces.RemoveAt(f);
                    }
                if (seen.Count == 0) continue;  // inside it already
                edges.Clear();
                foreach (var f in seen)
                {
                    edges.Add((f.a, f.b));
                    edges.Add((f.b, f.c));
                    edges.Add((f.c, f.a));
                }
                // The edge of what it sees: an edge of a seen face whose twin is no seen face's; each joins it, as it faced.
                foreach (var (u, v) in edges)
                    if (!edges.Contains((v, u))) faces.Add((u, v, p));
            }
            return faces;
        }

        /// <summary>
        /// The convex hull of <paramref name="points"/>, a closed mesh facing out, its normals its outline normals; null
        /// where they span no volume.
        /// </summary>
        internal static Mesh ConvexHull(List<Vector3> points)
        {
            List<(int a, int b, int c)> faces = Faces(points);
            if (faces == null) return null;
            var index = new Dictionary<int, int>();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var f in faces)
                foreach (int corner in new[] { f.a, f.b, f.c })
                {
                    if (!index.TryGetValue(corner, out int at))
                    {
                        index.Add(corner, at = vertices.Count);
                        vertices.Add(points[corner]);
                    }
                    triangles.Add(at);
                }
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetNormals(OutlineNormals(vertices, triangles));
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// <paramref name="source"/> with its outline normals (<see cref="OutlineNormals"/>) and every triangle in one
        /// submesh, made once and kept; null where its data is not readable (its import's Read/Write off), in the editor as
        /// in a player, so the editor shows the outline a build draws, and where it holds no vertex.
        /// </summary>
        internal Mesh Outlined(Mesh source)
        {
            if (_outlined.TryGetValue(source, out Mesh made)) return made;
            made = null;
            if (source.isReadable)
                source.GetVertices(_vertices);
            else
                _vertices.Clear();
            if (_vertices.Count > 0)
            {
                source.GetNormals(_normals);
                _triangles.Clear();
                for (int s = 0; s < source.subMeshCount; s++)
                {
                    if (source.GetTopology(s) != MeshTopology.Triangles) continue;
                    source.GetTriangles(_submesh, s);
                    _triangles.AddRange(_submesh);
                }
                made = new Mesh
                {
                    name = source.name + " (Outline)",
                    hideFlags = HideFlags.HideAndDontSave,
                    indexFormat = _vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                };
                made.SetVertices(_vertices);
                made.SetNormals(OutlineNormals(_vertices, _triangles, _normals));
                made.SetTriangles(_triangles, 0, false);
                made.bounds = source.bounds;
            }
            _outlined[source] = made;
            return made;
        }

        /// <summary>
        /// Each vertex's outline normal: the faces at its position (every vertex there, however its normals are split),
        /// averaged by the angle each makes there, as long as its corner's miter (one over the least that average leans
        /// toward any of those faces, at most <see cref="MaxMiter"/>), so pushing it out moves each of those faces out by
        /// one length; zero where no face has an area. A face is turned as the mesh's own normals face where it has them.
        /// </summary>
        /// <param name="vertices">The mesh's vertices.</param>
        /// <param name="triangles">Its triangles, three indices each.</param>
        /// <param name="normals">Its normals (null or empty: its triangles' winding says which way a face looks).</param>
        internal static Vector3[] OutlineNormals(List<Vector3> vertices, List<int> triangles, List<Vector3> normals = null)
        {
            int count = vertices.Count;
            var outline = new Vector3[count];
            if (count == 0) return outline;
            // The positions, welded within a hundred-thousandth of the mesh's size.
            Vector3 low = vertices[0], high = vertices[0];
            for (int i = 1; i < count; i++)
            {
                low = Vector3.Min(low, vertices[i]);
                high = Vector3.Max(high, vertices[i]);
            }
            float step = Mathf.Max((high - low).magnitude * 1e-5f, 1e-9f);
            var ids = new Dictionary<(int, int, int), int>();
            var at = new int[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 p = (vertices[i] - low) / step;
                var key = (Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z));
                if (!ids.TryGetValue(key, out int id)) ids.Add(key, id = ids.Count);
                at[i] = id;
            }
            bool turned = normals != null && normals.Count == count;
            var faces = new Vector3[triangles.Count / 3];
            var sums = new Vector3[ids.Count];
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector3 pa = vertices[a], pb = vertices[b], pc = vertices[c];
                Vector3 face = Vector3.Cross(pb - pa, pc - pa);
                if (face.sqrMagnitude < 1e-30f) continue;
                face.Normalize();
                if (turned && Vector3.Dot(face, normals[a] + normals[b] + normals[c]) < 0f) face = -face;
                faces[t / 3] = face;
                sums[at[a]] += face * Vector3.Angle(pb - pa, pc - pa);
                sums[at[b]] += face * Vector3.Angle(pc - pb, pa - pb);
                sums[at[c]] += face * Vector3.Angle(pa - pc, pb - pc);
            }
            var least = new float[ids.Count];
            for (int i = 0; i < least.Length; i++)
            {
                sums[i] = sums[i].sqrMagnitude > 0f ? sums[i].normalized : Vector3.zero;
                least[i] = 1f;
            }
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3 face = faces[t / 3];
                if (face == Vector3.zero) continue;
                for (int k = 0; k < 3; k++)
                {
                    int id = at[triangles[t + k]];
                    least[id] = Mathf.Min(least[id], Vector3.Dot(sums[id], face));
                }
            }
            for (int i = 0; i < count; i++)
                outline[i] = sums[at[i]] / Mathf.Max(least[at[i]], 1f / MaxMiter);
            return outline;
        }

        /// <summary>Its materials and the meshes it made destroyed.</summary>
        public void Dispose()
        {
            Release();
            foreach (Mesh made in _outlined.Values)
                if (made != null) Object.DestroyImmediate(made);
            _outlined.Clear();
            foreach (Mesh made in _hulls.Values)
                if (made != null) Object.DestroyImmediate(made);
            _hulls.Clear();
            _reading.Clear();  // one still on its way lets go of its buffer as it lands
            foreach (Mesh made in _poses)
                if (made != null) Object.DestroyImmediate(made);
            _poses.Clear();
        }

        void Release()
        {
            if (_band != null) Object.DestroyImmediate(_band);
            if (_mask != null) Object.DestroyImmediate(_mask);
            if (_hull != null) Object.DestroyImmediate(_hull);
            if (_clear != null) Object.DestroyImmediate(_clear);
            _band = _mask = _hull = _clear = null;
            _cube = null;
            _shader = null;
            _tried = _failed = false;
        }
    }
}
