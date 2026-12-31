using System.Collections.Generic;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.Indicators
{
    /// <summary>
    /// An arrow hovering over its target, pointing down at it and bobbing: what to act on next.
    /// It shows while enabled (a step enables it as it runs) and hides when disabled. Its arrow is the object given as <see cref="arrow"/>
    /// (one a delivery authored), or one it makes the first time it shows (a flat arrow turning about
    /// its own axis to face the eyes, or a solid one: <see cref="flat"/>); an authored
    /// arrow with <see cref="follow"/> off stays where it was placed (riding what it sits under), bobbing
    /// along its own axis: one a build placed beside the target, pointing at it from where the user sees it.
    /// It never pops: its arrow grows in from its tip as it shows and, asked to go by a step (<see cref="IEasedSwitch"/>),
    /// shrinks back to it before it hides, over <see cref="ease"/>. It is no part of the part it hangs under
    /// (<see cref="IOverlay"/>): the arrow it makes there never moves the part's middle.
    /// </summary>
    /// <remarks>
    /// Prior art: XR Interaction Toolkit's affordance visuals tint what is hovered, not what a
    /// step asks for, and are deprecated since its 3.0; a pointer above the target's bounds is
    /// what step-by-step guidance draws, so it is drawn here, from the target's renderers,
    /// with no input and no render pipeline of its own.
    /// </remarks>
    [AddComponentMenu("unitytk/Indicators/Indicator")]
    [DisallowMultipleComponent]
    public sealed class Indicator : MonoBehaviour, IEasedSwitch, IOverlay
    {
        [Tooltip("What it points at (its object's parent when empty).")]
        public Transform target;

        [Tooltip("The arrow it moves, its tip at its origin pointing down (one it makes when empty: flat, or solid).")]
        public Transform arrow;

        [Tooltip("How far above the target's top the tip hovers, in meters.")]
        public float height = 0.05f;

        [Tooltip("How far it bobs up and down, in meters.")]
        public float bob = 0.03f;

        [Tooltip("Bobs a second.")]
        public float rate = 1.5f;

        /// <summary>
        /// The <see cref="color"/> of an indicator just added, the highlight blue (#0054DD): every cue's alike, a marker's ring and
        /// the Tasks kit's highlights too, and the production blue a part's own keyed glow takes (pythontk's
        /// EffectRecipe.pulse_bright), so a cue reads as the DCC tool's highlight does.
        /// </summary>
        public static Color DefaultColor => new Color(0f, 84f / 255f, 221f / 255f);

        [Tooltip("The color of the arrow it makes (an authored arrow keeps its own).")]
        public Color color = DefaultColor;


        /// <summary>The <see cref="outlineColor"/> of an indicator just added: a near black that sets the arrow off against a bright scene.</summary>
        public static Color DefaultOutlineColor => new Color(0.02f, 0.03f, 0.05f);

        [Tooltip("Draw a thin outline in its outline color just behind the flat arrow it makes, setting it off a bright or " +
                 "busy scene (its off-view cue alike). Off: the arrow alone.")]
        public bool outline = true;

        [Tooltip("The color of the thin outline just behind the flat arrow it makes.")]
        public Color outlineColor = DefaultOutlineColor;

        /// <summary>
        /// How far the dark <see cref="outline"/> reaches past the flat arrow's edge, in meters at <see cref="DefaultSize"/>: a thin
        /// border that sets the arrow off a bright or busy scene without weighing it down.
        /// </summary>
        public const float OutlineRim = 0.035f * DefaultSize;

        [Tooltip("Moves the arrow over the target's top; off, the arrow stays where it was placed (riding what it sits under), bobbing along its own axis.")]
        public bool follow = true;

        /// <summary>
        /// The <see cref="size"/> of an indicator just added, in meters: the one standard length, which a spot is searched for
        /// too (<c>SpotPlacementModel.Arrow</c>). From the 1.5 m a step stands off its part it spans about 8 degrees of the
        /// view, so it reads at a glance; 13 cm, the length before, spanned 5 and read small.
        /// </summary>
        public const float DefaultSize = 0.2f;

        [Tooltip("How long the arrow it makes is, tip to tail, in meters, however the target is scaled.")]
        [Min(0.01f)]
        public float size = DefaultSize;

        [Tooltip("Make a flat arrow that turns about its own axis to face the eyes, wherever they are (a solid one when off).")]
        public bool flat = true;

        [Tooltip("The eyes a flat arrow faces (the main camera when empty).")]
        public Transform eyes;

        [Tooltip("Bob in real time, unaffected by the time scale (a paused or slowed scene).")]
        public bool unscaledTime;

        /// <summary>The <see cref="ease"/> of an indicator just added, in seconds: long enough to read as a move, short enough never to wait on.</summary>
        public const float DefaultEase = 0.2f;

        [Tooltip("How long its arrow takes to come and go, in seconds: it grows in from its tip as it shows and shrinks back " +
                 "to it as a step lets it go (0: at once).")]
        [Min(0f)]
        public float ease = DefaultEase;

        [Tooltip("While the arrow lies well out of the eyes' view (a tool on a table behind the user) and no arrow is in " +
                 "their view, a small arrow near the view's edge points the way to it, until an arrow comes into view.")]
        public bool cueOffView = true;

        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Object> _owned = new List<Object>();  // the meshes and materials of the arrow it made, destroyed with it
        bool _made;          // the arrow is its own (a made one turns to face the eyes; an authored one keeps its turn)
        Quaternion _turn = Quaternion.identity;  // how an arrow that does not follow was authored (in its parent)
        float _clock;
        Vector3 _authored;  // where an arrow that does not follow was authored (in its parent), while it shows
        Transform _cue;      // the small arrow at the view's edge pointing the way to it, while it is out of view
        bool _cued;
        float _presence = 1f;  // how far the arrow has come in, 0 (gone) to 1 (whole), not yet eased
        bool _leaving;         // easing out, to hide once gone (EaseOff)
        Vector3 _fullScale = Vector3.one;  // the arrow's own scale, whole

        // The cue: this far before the eyes, this share of the view's half angle out from its middle (near its edge, where it
        // reads as the way to turn rather than as an arrow at what stands there), this share of the arrow's size.
        const float CueDistance = 0.35f, CueOut = 0.9f, CueSize = 0.5f;

        /// <summary>
        /// How far past the view's edge the arrow lies before its cue first shows, as a share of the view's width or height
        /// (a quarter: some ten degrees past a desktop view's side): at the edge itself a glance finds it, and a hint there
        /// was one arrow too many; well out, nothing in the view says where it is.
        /// </summary>
        public const float CueMargin = 0.25f;

        /// <summary>For eyes that are no camera: how far off the way they face, in degrees, the arrow lies before its cue first shows.</summary>
        public const float CueFrom = 45f;

        /// <summary>
        /// The queue an arrow is drawn in: after a highlight's ring (the Transparent queue), so an arrow always shows over a
        /// ring, still hidden by what stands before it.
        /// </summary>
        public const int Queue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;

        // The arrows showing now (Show to Hide): one cue at a time, and none while any of them is in view.
        static readonly List<Indicator> _showing = new List<Indicator>();

        // Unity's: with domain reload off as play mode starts, a static outlives edit mode.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetShowing() => _showing.Clear();

        // How far above the eye line, in degrees, a cue asking a turn of the head stands.
        const float CueLift = 8f;

        /// <summary>What it points at.</summary>
        public Transform Target => target != null ? target : transform.parent;

        /// <summary>Show the arrow over the target (what enabling it does).</summary>
        public void Show()
        {
            SceneBounds.Renderers(Target, _renderers, includeInactive: true, skip: CuesOn(Target, arrow));
            if (arrow == null)
            {
                arrow = flat ? MakeFlatArrow() : MakeArrow();
                _made = true;
            }
            if (_made)
            {
                // Its size in meters, whatever scale the target (a delivery in centimeters) gives it.
                Vector3 parent = transform.lossyScale;
                float s = size / DefaultSize;
                arrow.localScale = new Vector3(s / Safe(parent.x), s / Safe(parent.y), s / Safe(parent.z));
            }
            _authored = arrow.localPosition;
            _turn = arrow.localRotation;
            _fullScale = arrow.localScale;
            arrow.gameObject.SetActive(true);
            if (!_showing.Contains(this)) _showing.Add(this);
            _clock = 0f;
            _presence = ease > 0f && Switching.Eases() ? 0f : 1f;
            _leaving = false;
            Place(0f);
            Shape();
        }

        /// <summary>Hide the arrow (what disabling it does).</summary>
        public void Hide()
        {
            _showing.Remove(this);
            ShowCue(false);
            _leaving = false;
            if (arrow == null) return;
            if (!follow) arrow.SetLocalPositionAndRotation(_authored, _turn);
            arrow.localScale = _fullScale;  // its own size again, an authored arrow's never left shrunk
            arrow.gameObject.SetActive(false);
        }

        /// <summary>How far its arrow has come in, 0 (gone) to 1 (whole), eased in and out.</summary>
        public float Presence => Mathf.SmoothStep(0f, 1f, _presence);

        /// <inheritdoc/>
        public bool EaseOff()
        {
            if (ease <= 0f || !Switching.Eases() || arrow == null || !arrow.gameObject.activeSelf) return false;
            _leaving = true;
            return true;
        }

        /// <inheritdoc/>
        public void Stay() => _leaving = false;

        // The arrow at its size as far as it has come in, scaled about its tip (its origin).
        void Shape()
        {
            if (arrow != null) arrow.localScale = _fullScale * Presence;
        }

        /// <summary>Where the tip sits at <paramref name="clock"/> seconds: over the target's top, bobbing.</summary>
        /// <param name="clock">Seconds since it showed.</param>
        public Vector3 TipAt(float clock)
        {
            Vector3 top = Target == null ? transform.position : Target.position;
            if (SceneBounds.TryOf(_renderers, out Bounds bounds)) top = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            return top + Vector3.up * (height + Bob(clock));
        }

        // How far over its low the arrow is at clock seconds: 0 to bob and back, rate times a second.
        float Bob(float clock) => bob * 0.5f * (1f + Mathf.Sin(clock * rate * 2f * Mathf.PI));

        /// <summary>Put the arrow where it is at <paramref name="clock"/> seconds (a player does each frame).</summary>
        /// <param name="clock">Seconds since it showed.</param>
        public void Place(float clock)
        {
            if (arrow == null) return;
            if (follow) arrow.SetPositionAndRotation(TipAt(clock), Quaternion.identity);
            else arrow.position = (arrow.parent != null ? arrow.parent.TransformPoint(_authored) : _authored) + arrow.up * Bob(clock);
            if (_made && flat) Face();
        }

        /// <summary>The eyes a flat arrow faces: the ones named, else the main camera's; null when there are none.</summary>
        public Transform Eyes => Viewer.Eyes(eyes);

        // Seen this near end-on (the sine squared of the angle between the eyes and its axis), it faces the eyes
        // whole; this far off, it turns about its axis alone; between, it blends: about 10 to 20 degrees.
        const float EndOn = 0.03f, Across = 0.12f;

        // Turn the flat arrow about the way it points so its face is to the eyes; looking nearly straight down
        // that way, it faces them whole, blending from one to the other as the eyes move (a snap between them,
        // at one angle, flickered as a head moved about it).
        void Face()
        {
            Transform view = Eyes;
            if (view == null) return;
            Vector3 axis = follow ? Vector3.up : (arrow.parent != null ? arrow.parent.rotation * _turn : _turn) * Vector3.up;
            Vector3 toEyes = view.position - arrow.position;
            if (toEyes.sqrMagnitude < 1e-8f) return;
            Vector3 across = Vector3.ProjectOnPlane(toEyes, axis);
            float off = across.sqrMagnitude / toEyes.sqrMagnitude;
            Quaternion whole = Quaternion.LookRotation(toEyes, view.up);
            if (off <= EndOn)
            {
                arrow.rotation = whole;
                return;
            }
            Quaternion about = Quaternion.LookRotation(across, axis);
            arrow.rotation = off >= Across ? about : Quaternion.Slerp(whole, about, (off - EndOn) / (Across - EndOn));
        }

        void OnEnable() => Show();

        void OnDisable() => Hide();

        void LateUpdate() => Tick(unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);

        /// <summary>
        /// Move <paramref name="seconds"/> on, as a player does each frame: bob, come in or go out by <see cref="ease"/>,
        /// cue, and, eased out (<see cref="EaseOff"/>), switch itself off.
        /// </summary>
        /// <param name="seconds">How far to move (not below 0).</param>
        internal void Tick(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            _clock += seconds;
            float step = ease > 0f ? seconds / ease : 1f;
            _presence = Mathf.Clamp01(_presence + (_leaving ? -step : step));
            Place(_clock);
            Shape();
            Cue(_clock);
            if (_leaving && _presence <= 0f) enabled = false;  // gone, as the step asked
        }

        /// <summary>
        /// Show the cue at the edge of the eyes' view (<see cref="cueOffView"/>), as a player does each frame: one arrow at a
        /// time, so never while an arrow is in the eyes' view, this one or another showing (<see cref="InView"/>), and of
        /// several arrows out of view only the one lying nearest the way the eyes face cues; first shown once it lies well
        /// out of the view (<see cref="WellOut"/>), it then stays until an arrow comes into view. A small arrow of its
        /// own color a short way before the eyes, out from the view's middle the way the arrow lies, its tip that way, its
        /// face to the eyes, bobbing as the arrow does.
        /// </summary>
        /// <param name="clock">Seconds since it showed.</param>
        /// <returns>Whether the cue shows.</returns>
        internal bool Cue(float clock)
        {
            Transform view = Eyes;
            if (!cueOffView || view == null || arrow == null || !arrow.gameObject.activeInHierarchy)
                return ShowCue(false);
            Vector3 to = arrow.position - view.position;
            float half = ViewHalf(view), angle = Vector3.Angle(view.forward, to);
            if (InView(view, arrow.position)) return ShowCue(false);
            foreach (Indicator other in _showing)
            {
                if (other == null || other == this || other.arrow == null || !other.arrow.gameObject.activeInHierarchy
                    || other.Eyes != view) continue;
                if (InView(view, other.arrow.position)) return ShowCue(false);  // an arrow is seen: no second one
                // Of the arrows out of view, the one nearest the way the eyes face cues (the earlier shown wins a tie).
                float its = Vector3.Angle(view.forward, other.arrow.position - view.position);
                if (other.cueOffView && (its < angle || its == angle && _showing.IndexOf(other) < _showing.IndexOf(this)))
                    return ShowCue(false);
            }
            if (!_cued && !WellOut(view, arrow.position)) return ShowCue(false);
            _cued = true;
            var way = new Vector2(Vector3.Dot(to, view.right), Vector3.Dot(to, view.up));
            if (way.sqrMagnitude < 1e-8f) way = Vector2.right;  // straight behind: round to the right
            // Lying more aside than above or below, it asks a turn of the head: the cue points level, and stands just above
            // the eye line, clear of the pages that come up below it.
            bool turn = Mathf.Abs(way.x) >= Mathf.Abs(way.y);
            if (turn) way = new Vector2(Mathf.Sign(way.x), 0f);
            way.Normalize();
            Vector3 outward = view.right * way.x + view.up * way.y;
            float reach = CueDistance * Mathf.Tan(half * CueOut * Mathf.Deg2Rad) + Bob(clock) * CueSize;
            Vector3 lift = turn ? view.up * (CueDistance * Mathf.Tan(CueLift * Mathf.Deg2Rad)) : Vector3.zero;
            if (_cue == null)
            {
                _cue = MakeFlatArrow();
                _cue.name = "Cue";
            }
            Vector3 parent = transform.lossyScale;
            float s = size / DefaultSize * CueSize * Presence;
            _cue.localScale = new Vector3(s / Safe(parent.x), s / Safe(parent.y), s / Safe(parent.z));
            _cue.SetPositionAndRotation(view.position + view.forward * CueDistance + outward * reach + lift,
                                        Quaternion.LookRotation(-view.forward, -outward));
            return ShowCue(true);
        }

        // Show or hide the cue; what it now does.
        bool ShowCue(bool shown)
        {
            if (!shown) _cued = false;
            if (_cue != null && _cue.gameObject.activeSelf != shown) _cue.gameObject.SetActive(shown);
            return shown && _cue != null;
        }

        /// <summary>
        /// Whether the eyes <paramref name="view"/> see <paramref name="point"/>: inside their camera's frame, before it;
        /// eyes that are no camera, within 30 degrees of the way they face.
        /// </summary>
        /// <param name="view">The eyes.</param>
        /// <param name="point">A point in the world.</param>
        internal static bool InView(Transform view, Vector3 point)
        {
            if (!view.TryGetComponent(out Camera camera)) return Vector3.Angle(view.forward, point - view.position) <= 30f;
            Vector3 at = camera.WorldToViewportPoint(point);
            return at.z > 0f && at.x >= 0f && at.x <= 1f && at.y >= 0f && at.y <= 1f;
        }

        /// <summary>
        /// Whether <paramref name="point"/> lies well out of the eyes <paramref name="view"/>'s view: behind their camera,
        /// or past its frame by <see cref="CueMargin"/> of its width or height; eyes that are no camera, more than
        /// <see cref="CueFrom"/> degrees off the way they face.
        /// </summary>
        /// <param name="view">The eyes.</param>
        /// <param name="point">A point in the world.</param>
        internal static bool WellOut(Transform view, Vector3 point)
        {
            if (!view.TryGetComponent(out Camera camera)) return Vector3.Angle(view.forward, point - view.position) > CueFrom;
            Vector3 at = camera.WorldToViewportPoint(point);
            return at.z <= 0f || at.x < -CueMargin || at.x > 1f + CueMargin || at.y < -CueMargin || at.y > 1f + CueMargin;
        }

        // Half the eyes' view, in degrees: the narrower of its camera's two (a headset's eye, a desktop's window), held
        // between 20 and 50; 30 where the eyes are no camera.
        static float ViewHalf(Transform view)
        {
            if (!view.TryGetComponent(out Camera camera)) return 30f;
            float vertical = camera.fieldOfView * 0.5f;
            float horizontal = Mathf.Atan(Mathf.Tan(vertical * Mathf.Deg2Rad) * Mathf.Max(0.01f, camera.aspect)) * Mathf.Rad2Deg;
            return Mathf.Clamp(Mathf.Min(vertical, horizontal), 20f, 50f);
        }

        static float Safe(float scale) => Mathf.Abs(scale) > 1e-6f ? scale : 1f;

        /// <summary>
        /// What the cues on <paramref name="target"/> draw, left out of what one of them places itself by: every
        /// indicator's and marker's object under it, the arrow or ring each shows, and <paramref name="own"/> (the asker's,
        /// wherever it is); so two cues on one target never stack on each other's parts.
        /// </summary>
        /// <param name="target">What the cues are on (null: none).</param>
        /// <param name="own">The asker's own arrow or ring (null: none).</param>
        internal static System.Func<Transform, bool> CuesOn(Transform target, Transform own)
        {
            var drawn = new HashSet<Transform>();
            if (own != null) drawn.Add(own);
            if (target != null)
            {
                foreach (Indicator each in target.GetComponentsInChildren<Indicator>(true))
                {
                    drawn.Add(each.transform);
                    if (each.arrow != null) drawn.Add(each.arrow);
                }
                foreach (Marker each in target.GetComponentsInChildren<Marker>(true))
                {
                    drawn.Add(each.transform);
                    if (each.ring != null) drawn.Add(each.ring);
                }
            }
            return drawn.Contains;
        }

        // A flat arrow of the standard length (a head and a shaft, both faces), its tip at its origin pointing down
        // and its face toward +Z, glowing in its color, a thin outline in its outline color just behind it.
        Transform MakeFlatArrow()
        {
            const float length = DefaultSize, head = 0.27f * length, headLength = 0.385f * length, shaft = 0.092f * length, rim = OutlineRim;
            var made = new GameObject("Arrow");
            made.transform.SetParent(transform, false);
            Shown(made, Flat("Indicator Flat Arrow", 0f, head, headLength, shaft, length, 0f),
                  PlainMaterial.Of("Indicator Arrow", color, glows: true));
            if (!outline) return made.transform;  // the arrow alone
            var edge = new GameObject("Outline");
            edge.transform.SetParent(made.transform, false);
            Shown(edge, Flat("Indicator Flat Arrow Outline", rim * 1.6f, head + rim * 1.4f, headLength + rim * 0.4f,
                             shaft + rim, length + rim, -0.002f), PlainMaterial.Of("Indicator Arrow Outline", outlineColor));
            return made.transform;
        }

        // A flat arrow's shape, its tip pushed out by tip below the origin, at depth z, with both faces.
        static Mesh Flat(string name, float tip, float head, float headLength, float shaft, float length, float z)
        {
            var points = new[]
            {
                new Vector3(0f, -tip, z), new Vector3(head, headLength, z), new Vector3(shaft, headLength, z),
                new Vector3(shaft, length, z), new Vector3(-shaft, length, z), new Vector3(-shaft, headLength, z),
                new Vector3(-head, headLength, z),
            };
            int[] front = { 0, 6, 1, 2, 5, 3, 3, 5, 4 };
            var vertices = new List<Vector3>(points);
            vertices.AddRange(points);  // the back face's own vertices, so each face keeps its own normal
            var triangles = new List<int>(front);
            for (int i = 0; i < front.Length; i += 3)
                triangles.AddRange(new[] { front[i] + points.Length, front[i + 2] + points.Length, front[i + 1] + points.Length });
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // What shows mesh in material, casting no shadow, drawn over a highlight's ring (Queue); both its own, destroyed
        // with it.
        void Shown(GameObject what, Mesh mesh, Material material)
        {
            _owned.Add(mesh);
            _owned.Add(material);
            if (material != null) material.renderQueue = Queue;
            what.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shown = what.AddComponent<MeshRenderer>();
            shown.sharedMaterial = material;
            shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // An arrow of the standard length (a head and a shaft), its tip at its origin pointing down, glowing its color
        // as it is (a plain material on the pipeline's Lit, its emission on), casting no shadow.
        Transform MakeArrow()
        {
            const int sides = 16;
            const float length = DefaultSize, headRadius = 0.17f * length, headLength = 0.31f * length, shaftRadius = 0.062f * length;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            // A ring of sides at height y, radius r; the first of its vertices.
            int Ring(float y, float r)
            {
                int first = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * 2f * Mathf.PI / sides;
                    vertices.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                }
                return first;
            }
            // A fan from a point to a ring (a cone's side or a cap), facing out as `down` says.
            void Fan(Vector3 point, int ring, bool down)
            {
                int apex = vertices.Count;
                vertices.Add(point);
                for (int i = 0; i < sides; i++)
                {
                    int a = ring + i, b = ring + (i + 1) % sides;
                    triangles.AddRange(down ? new[] { apex, b, a } : new[] { apex, a, b });
                }
            }
            Fan(Vector3.zero, Ring(headLength, headRadius), true);                    // the head's side, from its tip
            Fan(new Vector3(0f, headLength, 0f), Ring(headLength, headRadius), false);  // its back
            int low = Ring(headLength, shaftRadius), high = Ring(length, shaftRadius);   // the shaft
            for (int i = 0; i < sides; i++)
            {
                int a = low + i, b = low + (i + 1) % sides, c = high + i, d = high + (i + 1) % sides;
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
            Fan(new Vector3(0f, length, 0f), Ring(length, shaftRadius), false);        // its end
            var mesh = new Mesh { name = "Indicator Arrow" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var made = new GameObject("Arrow");
            made.transform.SetParent(transform, false);
            Shown(made, mesh, PlainMaterial.Of("Indicator Arrow", color, glows: true));
            return made.transform;
        }

        void OnDestroy()
        {
            foreach (Object made in _owned) SceneObjects.Destroy(made);
            _owned.Clear();
        }
    }
}
