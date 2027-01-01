using System.Collections.Generic;
using System.Threading;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// A large part's outline: as wide on screen near as far, round a hard-edged box with no crack at its corners (its
    /// outline normals averaged per position, a corner's as long as its miter), never over the part's face, nor over what
    /// stands before it, but before what the part is set in (a jamb a little proud of it); and round a part under a Fade
    /// (drawn without depth) an outline still, never a fill, as strong as the part shows.
    /// </summary>
    public class HighlightOutlineTests
    {
        static readonly Color Green = new Color(0f, 1f, 0f, 1f);

        Stage _stage;

        [SetUp]
        public void SetUp() => _stage = new Stage();

        [TearDown]
        public void TearDown() => _stage.Dispose();

        static bool IsGreen(Color32 c) => c.g > 128 && c.r < 64 && c.b < 64;

        GameObject Box(string name, Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var box = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            box.name = name;
            if (parent != null) box.transform.SetParent(parent, false);
            box.transform.position = at;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            return box;
        }

        // What eye draws with outline round shown, in green.
        Color32[] Outlined(Camera eye, HighlightOutline outline, List<Renderer> shown)
        {
            void Draw(Camera camera) => outline.Draw(camera, shown, Green);
            CameraDrawing.Starting += Draw;
            try
            {
                return _stage.Frame(eye);
            }
            finally
            {
                CameraDrawing.Starting -= Draw;
            }
        }

        // A box's corner is three faces': pushed along their split normals the faces part, and the outline cracks open
        // there; pushed along one normal per position, as long as its corner's miter, every face moves out alike.
        [Test]
        public void Outline_normals_are_averaged_per_position_each_as_long_as_its_corners_miter()
        {
            Mesh mesh = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            mesh.GetVertices(vertices);
            mesh.GetNormals(normals);
            mesh.GetTriangles(triangles, 0);
            Assert.That(vertices.Count, Is.EqualTo(24), "premise: a hard-edged cube, three vertices at each corner");
            Vector3[] outline = HighlightOutline.OutlineNormals(vertices, triangles, normals);
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 v = vertices[i];
                var corner = new Vector3(Mathf.Sign(v.x), Mathf.Sign(v.y), Mathf.Sign(v.z));
                Assert.That(Vector3.Distance(outline[i], corner), Is.LessThan(1e-4f),
                            $"vertex {i} at {v}: out along its corner, as long as its miter (the square root of 3), as its corner's other two");
            }
        }

        // An exactly outlined piece is masked over its convex hull: an opening through it (a door's window) is its inside,
        // never outlined, and a round part keeps its round.
        [Test]
        public void A_pieces_hull_fills_its_openings_and_keeps_a_round_part_round()
        {
            Mesh cube = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            Mesh sphere = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Sphere)).GetComponent<MeshFilter>().sharedMesh;
            CombineInstance Bar(Vector3 middle, Vector3 extent) => new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(middle, Quaternion.identity, extent) };
            Mesh frame = _stage.Made(new Mesh { name = "Frame" });
            frame.CombineMeshes(new[]
            {
                Bar(new Vector3(-0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)), Bar(new Vector3(0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)),
                Bar(new Vector3(0f, 0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)), Bar(new Vector3(0f, -0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)),
            }, true, true);
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Mesh box = outline.Hull(cube);
                Assert.That((box.vertexCount, box.triangles.Length / 3), Is.EqualTo((8, 12)), "a cube: its eight corners, two triangles a side");
                Mesh filled = outline.Hull(frame);
                Assert.That(filled.vertexCount, Is.EqualTo(8), "a frame round an opening: its box, the opening inside it");
                Assert.That(Vector3.Distance(filled.bounds.size, frame.bounds.size), Is.LessThan(1e-4f));
                Mesh round = outline.Hull(sphere);
                Assert.That(round.vertexCount, Is.GreaterThan(60), "a sphere: round, many corners");
                foreach (Vector3 v in round.vertices)
                    Assert.That(v.magnitude, Is.EqualTo(0.5f).Within(2e-3f), "each on the sphere (its mesh's own corners lie within 0.0015 of it)");
                Assert.That(outline.Hull(cube), Is.SameAs(box), "made once and kept");
            }
        }

        // A slab's corner beside a pocket modeled in it is a blunt one of its hull, which few directions meet: missed, the
        // hull fell 6 mm short of a door's leaf there (13 mm on a course's), and its outline sank behind the leaf's own edge.
        [TestCase(0.07f)]
        [TestCase(0.2f)]
        public void A_hull_reaches_the_blunt_corners_of_its_mesh(float pocket)
        {
            Mesh cube = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            CombineInstance Bar(Vector3 at, Vector3 size) => new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(at, Quaternion.identity, size) };
            var leaf = _stage.Made(new Mesh { name = "Leaf" });
            leaf.CombineMeshes(new[]
            {
                Bar(Vector3.zero, new Vector3(0.63f, 1.84f, 0.09f)),
                Bar(new Vector3(0f, 0.82f, -0.045f - pocket / 2f), new Vector3(0.3f, 0.16f, pocket)),
                Bar(new Vector3(0.24f, 0f, 0.085f), new Vector3(0.04f, 0.2f, 0.08f)),
            }, true, true);
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Mesh hull = outline.Hull(leaf);
                Vector3[] corners = hull.vertices;
                int[] faces = hull.triangles;
                float most = 0f;
                for (int f = 0; f < faces.Length; f += 3)
                {
                    var plane = new Plane(corners[faces[f]], corners[faces[f + 1]], corners[faces[f + 2]]);
                    foreach (Vector3 v in leaf.vertices) most = Mathf.Max(most, plane.GetDistanceToPoint(v));
                }
                Assert.That(most, Is.LessThan(1e-3f), "how far, in meters, a corner of the leaf stands out of its hull");
            }
        }

        // A mesh imported without Read/Write is on the GPU alone, in the editor as in a build: its corners come back from
        // there, whichever stream holds them and whatever shares it, and no frame waits for them.
        [TestCase(0)]
        [TestCase(1)]
        public void A_mesh_that_cannot_be_read_has_the_hull_its_readable_twin_has(int stream)
        {
            var corners = new[] { Vector3.zero, new Vector3(2f, 0f, 0f), new Vector3(0f, 3f, 0f), new Vector3(0f, 0f, 1f), new Vector3(0.1f, 0.1f, 0.1f) };
            Mesh Made(bool readable)
            {
                var mesh = _stage.Made(new Mesh { name = readable ? "Read" : "Sealed" });
                mesh.SetVertexBufferParams(corners.Length,
                    new VertexAttributeDescriptor(VertexAttribute.Position, stream: stream),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0, dimension: 2, stream: 0));
                var data = new[] { new List<float>(), new List<float>() };  // each stream's, a vertex after another
                foreach (Vector3 corner in corners)
                {
                    data[stream].AddRange(new[] { corner.x, corner.y, corner.z });
                    data[0].AddRange(new[] { 9f, 9f });
                }
                for (int s = 0; s <= stream; s++) mesh.SetVertexBufferData(data[s], 0, 0, data[s].Count, s);
                mesh.SetTriangles(new[] { 0, 2, 1, 0, 1, 3, 0, 3, 2, 1, 2, 3 }, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(!readable);
                return mesh;
            }
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Mesh read = outline.Hull(Made(true)), unread = Made(false), back = outline.Hull(unread);
                Assert.That(read.vertexCount, Is.EqualTo(4), "premise: its four corners, the point inside them left out");
                Assert.That((back == null, outline.Reading), Is.EqualTo((true, true)), "asked for, never waited for");
                for (int i = 0; i < 1000 && outline.Reading; i++)
                {
                    AsyncGPUReadback.WaitAllRequests();
                    Thread.Sleep(5);
                    back = outline.Hull(unread);
                }
                Assert.That(back, Is.Not.Null, "a mesh that cannot be read");
                Assert.That(back.vertices, Is.EquivalentTo(read.vertices));
                outline.Hull(Made(false));  // disposed with one on its way
            }
            AsyncGPUReadback.WaitAllRequests();
        }

        // A piece outlined only round a box is the part's silhouette beside its largest piece when it is as large on screen
        // as half of it and reaches past it: never a fitting on it, nor a baffle as long as it but narrow, nor a large piece
        // inside it; a second leaf beside it always.
        [Test]
        public void A_piece_outlined_round_a_box_is_silhouette_only_beside_the_largest_and_half_as_large()
        {
            Rect leaf = Rect.MinMaxRect(0f, 0f, 100f, 290f);
            Assert.That(HighlightOutline.Silhouettes(Rect.MinMaxRect(100f, 0f, 200f, 290f), leaf), Is.True, "a second leaf beside it");
            Assert.That(HighlightOutline.Silhouettes(Rect.MinMaxRect(95f, 100f, 108f, 117f), leaf), Is.False, "a fitting poking past its edge");
            Assert.That(HighlightOutline.Silhouettes(Rect.MinMaxRect(40f, 15f, 59f, 280f), leaf), Is.False, "a baffle as long as it, a sixth as wide");
            Assert.That(HighlightOutline.Silhouettes(Rect.MinMaxRect(5f, 5f, 95f, 285f), leaf), Is.False, "a large piece inside it");
            Assert.That(HighlightOutline.Silhouettes(Rect.MinMaxRect(30f, -40f, 120f, 250f), leaf), Is.True, "a large piece reaching past it");
        }

        // Pushed out a number of pixels on the camera's screen, never a length in the world: a part far off is outlined as
        // boldly as one close up, and the part's own face is never drawn over. Rendered: a cube scaled to a thin panel (a
        // door) was outlined a pixel wide, its corners' miters bent toward its thin axis by its scale.
        [Test]
        public void An_outline_is_as_wide_on_screen_near_as_far_and_never_over_the_parts_face()
        {
            const int size = 200;
            Camera eye = _stage.Eye(size, size);
            GameObject box = Box("Panel", null, Vector3.zero, new Vector3(0.2f, 0.2f, 0.04f), _stage.Lit("Black", Color.black));
            var shown = new List<Renderer> { box.GetComponent<Renderer>() };
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Assert.That(outline.Ready(null), Is.True, "its shader is in the project");
                foreach (float distance in new[] { 0.8f, 3f })
                {
                    box.transform.position = new Vector3(0f, 0f, distance + 0.02f);  // its face at distance
                    Color32[] frame = Outlined(eye, outline, shown);
                    float face = 0.1f / (Mathf.Tan(30f * Mathf.Deg2Rad) * distance) * size / 2f;  // half its face, in pixels
                    int left = 0, right = 0, over = 0, row = size / 2;
                    for (int x = 0; x < size; x++)
                    {
                        if (!IsGreen(frame[row * size + x])) continue;
                        float off = x + 0.5f - size / 2f;
                        if (Mathf.Abs(off) < face - 1f) over++;
                        else if (off < 0f) left++;
                        else right++;
                    }
                    Assert.That(left, Is.EqualTo(Highlight.OutlinePixels).Within(1f), $"{distance} m off: its left edge's outline");
                    Assert.That(right, Is.EqualTo(Highlight.OutlinePixels).Within(1f), $"{distance} m off: its right edge's");
                    Assert.That(over, Is.EqualTo(0), $"{distance} m off: never over its face");
                }
            }
        }

        // The edges a part shows are outlined; where another part stands before it, nothing is drawn over that one. A part
        // under a Fade is drawn without depth, so an outline masked by depth alone would fill it: it is masked by what the
        // part covers, an outline still, as strong as the part shows.
        [Test]
        public void An_outline_never_draws_over_what_stands_before_its_part_and_a_faded_part_is_outlined_never_filled()
        {
            const int size = 160;
            Camera eye = _stage.Eye(size, size);
            Material gray = _stage.Lit("Grey", new Color(0.4f, 0.4f, 0.4f, 1f));
            var door = _stage.Node("Door");
            GameObject panel = Box("Panel", door.transform, new Vector3(0f, 0f, 1.5f), new Vector3(0.6f, 0.6f, 0.05f), gray);
            GameObject wall = Box("Wall", null, new Vector3(0.25f, 0f, 1.2f), new Vector3(0.4f, 2f, 0.05f), gray);
            var shown = new List<Renderer> { panel.GetComponent<Renderer>() };
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Assert.That(outline.Ready(null), Is.True);
                Color32[] frame = Outlined(eye, outline, shown);
                Rect before = OnScreen(eye, wall.GetComponent<Renderer>().bounds, 1.175f);
                int drawn = 0, overWall = 0;
                for (int i = 0; i < frame.Length; i++)
                {
                    if (!IsGreen(frame[i])) continue;
                    drawn++;
                    if (before.Contains(new Vector2(i % size + 0.5f, i / size + 0.5f))) overWall++;
                }
                Assert.That(drawn, Is.GreaterThan(0), "the edges it shows, outlined");
                Assert.That(overWall, Is.EqualTo(0), "nothing over the wall standing before it");

                wall.SetActive(false);
                var fade = door.AddComponent<Fade>();
                fade.alpha = 0.5f;
                fade.Apply();
                frame = Outlined(eye, outline, shown);
                Rect face = OnScreen(eye, panel.GetComponent<Renderer>().bounds, 1.475f);
                int ring = 0, filled = 0, strongest = 0;
                for (int i = 0; i < frame.Length; i++)
                {
                    if (frame[i].g - frame[i].r < 40) continue;
                    if (face.Contains(new Vector2(i % size + 0.5f, i / size + 0.5f))) filled++;
                    else ring++;
                    strongest = Mathf.Max(strongest, frame[i].g);
                }
                Assert.That(ring, Is.GreaterThan(0), "faded: outlined");
                Assert.That(filled, Is.EqualTo(0), "faded: never filled, though the part writes no depth");
                Assert.That(strongest, Is.LessThan(250), "as strong as the part shows: half");
            }
        }

        // Rendered: a door set in a cabinet, its jamb a little proud of it, showed no outline along that edge, the hull
        // hidden behind the jamb. The outline stands toward the eye as a ring does, so what a part is set in never hides it.
        [Test]
        public void An_outline_stands_before_what_its_part_is_set_in()
        {
            const int size = 160;
            Camera eye = _stage.Eye(size, size);
            Material gray = _stage.Lit("Grey", new Color(0.4f, 0.4f, 0.4f, 1f));
            GameObject panel = Box("Panel", null, new Vector3(0f, 0f, 1.5f), new Vector3(0.6f, 0.6f, 0.05f), gray);
            Box("Jamb", null, new Vector3(-0.4f, 0f, 1.505f), new Vector3(0.2f, 2f, 0.1f), gray);  // against its left edge, 2 cm proud
            var shown = new List<Renderer> { panel.GetComponent<Renderer>() };
            using (var outline = new HighlightOutline(Highlight.OutlinePixels))
            {
                Assert.That(outline.Ready(null), Is.True);
                Color32[] frame = Outlined(eye, outline, shown);
                int edge = Mathf.FloorToInt(eye.WorldToScreenPoint(new Vector3(-0.3f, 0f, 1.475f)).x), row = size / 2, along = 0;
                for (int x = edge - (int)Highlight.OutlinePixels - 1; x < edge; x++)
                    if (x >= 0 && IsGreen(frame[row * size + x])) along++;
                Assert.That(along, Is.GreaterThanOrEqualTo((int)Highlight.OutlinePixels - 1), "outlined along the jamb it is set in");
            }
        }

        // The pixels the front of bounds (its face at depth) covers on eye's screen, one pixel in from each edge.
        static Rect OnScreen(Camera eye, Bounds bounds, float depth)
        {
            Vector3 low = eye.WorldToScreenPoint(new Vector3(bounds.min.x, bounds.min.y, depth));
            Vector3 high = eye.WorldToScreenPoint(new Vector3(bounds.max.x, bounds.max.y, depth));
            return Rect.MinMaxRect(Mathf.Max(0f, low.x) + 1f, Mathf.Max(0f, low.y) + 1f, Mathf.Min(eye.pixelWidth, high.x) - 1f, Mathf.Min(eye.pixelHeight, high.y) - 1f);
        }
    }
}
