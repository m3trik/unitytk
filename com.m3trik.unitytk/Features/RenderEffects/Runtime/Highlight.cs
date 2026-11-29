using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// A glow over every renderer under this object: <see cref="colorDim"/> at an
    /// <see cref="intensity"/> of 0 to <see cref="color"/> at 1, added to each material's
    /// own uniform emission. Over a mapped emission the map is set aside while the
    /// highlight is above 0 (a map hides an added glow) and is back at rest. A
    /// <see cref="pulse"/> swings the glow between the two colours on its own, within the
    /// keyed intensity: up, held bright, down, held dim, as the DCC side keys it; a
    /// <see cref="pulseFloor"/> keeps its low point lit. A <see cref="halo"/> marks the part
    /// instead: no glow on its surfaces at any size, but a mark by one rule on its size on screen,
    /// for each camera as it draws (<see cref="OutlineShare"/>). Small or mid-size, a ring of glow
    /// around its outline (<see cref="GlowCard"/>, as wide as <see cref="RingPixels"/> says): a soft
    /// halo around a small part, so a brass screw a few pixels across reads as brass inside its ring,
    /// a thin rim around a larger one, lined inside with a thin dark edge where <see cref="ringEdge"/> asks (on by
    /// default, as an arrow's outline is). Large, as its ring outgrows the view, an outline of the edges
    /// it shows (<see cref="HighlightOutline"/>, <see cref="OutlinePixels"/> wide), which stays on
    /// screen however much of the view the part fills; never a tint, which washes a large part out to
    /// a pale face. Its author may name the mark's shape instead (<see cref="shape"/>): a ring at any size
    /// (a nut, a button), or the outline at any size (a region: a button panel). Either goes as faint as
    /// the part shows under a <see cref="Fade"/>. The nearest
    /// Highlight above a renderer is the one it shows; a delivery's <c>highlight</c> curves are bound
    /// to <see cref="intensity"/>.
    /// </summary>
    /// <remarks>
    /// Prior art: glTF's animated <c>emissiveFactor</c> (<c>KHR_animation_pointer</c>), the
    /// open standard's animated glow; it cannot animate a texture's presence, so the
    /// <c>render_effects</c> contract states the map's rule (set aside while the glow is on,
    /// back at rest), as this follows. The pipelines' own emission slot and keyword, which
    /// the twin turns on, draw it; an emission keyed on the material itself was weighed and
    /// not adopted: the Animator writes it through a property block. Its defaults (the colour,
    /// the pulse's cadence) are pythontk's effect recipe's, generated
    /// (<see cref="EffectRecipeDefaults"/>), so a highlight added here looks like one the DCC keys.
    /// The floor and the halo are off by default, the delivery's look, as the WebXR viewer draws
    /// it: they are a cue's (the Tasks kit's mark on the user's next act), which only Unity plays.
    /// The ring adopts <see cref="IndicatorGlow"/>'s card (its material, its least size on screen)
    /// (<see cref="GlowCard"/>): its middle clear over the part's outline, standing before the part's
    /// front, since a card at the part's middle is hidden by what the part is sunk in (a screw's shank
    /// in its flange). The outline is the inverted hull, the standard outline without post-processing
    /// (<see cref="HighlightOutline"/>'s remarks weigh it): a ring round a large part's bounds lies past
    /// the frame (walked: a door 0.6 m from the eyes showed no mark at all), and a ring is round where a
    /// part is long. The rule between them is the ring's reach: the ring holds while it is at most half
    /// the view across, so it stays whole for a part anywhere in the view's middle half, the two
    /// crossfading while its reach is two to three fifths of the way from the view's middle to its edge,
    /// so a person standing at that size sees no flicker between them.
    /// </remarks>
    [AddComponentMenu("Rendering/Highlight")]
    [DisallowMultipleComponent]
    public sealed class Highlight : SubtreeEffect
    {
        /// <summary>The glow at intensity 1 of a Highlight just added: the effect recipe's bright colour.</summary>
        public static readonly Color DefaultColor = MaterialColor.Encode(EffectRecipeDefaults.PulseBright);

        /// <summary>The glow at intensity 0 of a Highlight just added: the effect recipe's dim colour.</summary>
        internal static readonly Color DefaultColorDim = MaterialColor.Encode(EffectRecipeDefaults.PulseDim);

        /// <summary>The dim colour that goes with <paramref name="bright"/>: as far under it as the effect recipe's dim is under its bright.</summary>
        /// <param name="bright">A glow's colour at intensity 1.</param>
        public static Color DimOf(Color bright)
        {
            float under = DefaultColor.maxColorComponent > 0f ? DefaultColorDim.maxColorComponent / DefaultColor.maxColorComponent : 0f;
            return new Color(bright.r * under, bright.g * under, bright.b * under, bright.a);
        }

        [Tooltip("How strong the glow is, 0 at rest to 1 at its colour.")]
        [Range(0f, 1f)]
        public float intensity;

        [Tooltip("The glow at intensity 1, added to the emission.")]
        [ColorUsage(false, true)]
        public Color color = DefaultColor;

        [Tooltip("The glow at intensity 0 (black adds nothing): over an unmapped emission it shows " +
                 "even at rest; over a mapped one the map is back at rest.")]
        [ColorUsage(false, true)]
        public Color colorDim = DefaultColorDim;

        [Tooltip("Swing the glow between its two colours on its own, within the intensity.")]
        public bool pulse;

        [Tooltip("Pulse as long as it is on; off: one swing, then it holds steady at its colour.")]
        public bool loop = true;

        [Tooltip("One swing of the pulse, up and back down, in seconds.")]
        [Min(0.05f)]
        public float pulsePeriod = EffectRecipeDefaults.PulsePeriod;

        [Tooltip("The share of each swing spent bright, its ramps' halves included.")]
        [Range(0.01f, 0.99f)]
        public float pulseDuty = EffectRecipeDefaults.PulseDuty;

        [Tooltip("The share of each swing each ramp (up, down) takes.")]
        [Range(0f, 0.5f)]
        public float pulseRamp = EffectRecipeDefaults.PulseRamp;

        [Tooltip("Pulse on real time, unpaused by the game's time scale (a paused game still pulses); off: game time.")]
        public bool unscaledTime;

        [Tooltip("The least the pulse glows, a share of its peak: 0 dims to nothing between beats (the delivery's pulse); " +
                 "above 0 it never goes out while it is on.")]
        [Range(0f, 1f)]
        public float pulseFloor;

        [Tooltip("Mark the part instead of glowing on it, in its colour, by the pulse, with no tint on its surfaces at any size, so it " +
                 "shows its own look. By the part's size on screen, for each camera: a ring of glow around a small or mid-size part (a " +
                 "soft halo round a small one, a thin rim round a larger one), and the outline of the edges it shows round a large one, " +
                 "which stays on screen however much of the view the part fills.")]
        public bool halo;

        [Tooltip("The mark's shape, where it marks the part (halo): Auto by its size on screen (a ring while it is small, the " +
                 "outline of its edges once it is large); Ring at any size (a nut, a button), the outline only where none of the " +
                 "ring would be in view; Outline at any size (a region: a button panel).")]
        public MarkShape shape;

        [Tooltip("Line the ring's inner edge with a thin dark line, setting it off whatever is behind it, as an arrow's dark " +
                 "outline does (on by default, as the arrow's is). Off: the ring alone.")]
        public bool ringEdge = true;

        /// <summary>
        /// The outline's shader (<see cref="HighlightOutline.ShaderName"/>), held so a player build keeps it, as an effect
        /// holds its twins: set as the component is added in the editor, and by the actions that make or set a mark.
        /// </summary>
        [SerializeField, HideInInspector]
        internal Shader outlineShader;

        /// <summary>The widest a mark's ring is on screen, in pixels: a large part's rim.</summary>
        public const float RimPixels = 14f;

        /// <summary>How wide a small part's ring is, a share of its outline's radius on screen: a halo half again as wide as the part.</summary>
        public const float HaloShare = 1.5f;

        /// <summary>
        /// How wide a large part's outline is on screen, in pixels: as much glow as the rim it takes over from carries
        /// (<see cref="RimPixels"/> of <see cref="GlowCard.Band"/>'s profile), solid.
        /// </summary>
        internal const float OutlinePixels = 6f;

        /// <summary>
        /// The ring's reach, a share of the way from the view's middle to its nearest edge, at which the outline starts to
        /// take over from it (<see cref="OutlineFrom"/>) and has (<see cref="OutlineTo"/>): half way over as the ring is half
        /// the view across.
        /// </summary>
        internal const float OutlineFrom = 0.4f, OutlineTo = 0.6f;

        /// <summary>How wide the ring's dark edge is on screen, in pixels (<see cref="ringEdge"/>): a line just inside it.</summary>
        internal const float RingEdgePixels = 2f;

        /// <summary>
        /// The ring's dark edge's colour, linear: near black, the colour an arrow's dark outline is drawn in (the Indicators
        /// feature's own, which a render effect does not reach).
        /// </summary>
        internal static readonly Color RingEdgeColor = new Color(0.02f, 0.03f, 0.05f, 1f);

        float _started;
        GlowCard _card;
        HighlightOutline _outline;
        readonly List<Renderer> _renderers = new List<Renderer>();
        readonly List<Renderer> _shown = new List<Renderer>();

        float Clock => !Application.isPlaying ? Time.realtimeSinceStartup : unscaledTime ? Time.unscaledTime : Time.time;

        /// <summary>
        /// The intensity shown now: <see cref="intensity"/>, swung from 0 up to it and back each
        /// <see cref="pulsePeriod"/> while <see cref="pulse"/> is on, from when it was switched on.
        /// </summary>
        public float Current => CurrentAt(Clock - _started);

        /// <summary>
        /// The intensity shown <paramref name="seconds"/> after it was switched on: rising over a
        /// ramp, held bright, falling over a ramp, held dim (at its floor), then again.
        /// </summary>
        internal float CurrentAt(float seconds) => Mathf.Clamp01(intensity) * PulseAt(seconds);

        /// <summary>
        /// Where the pulse is <paramref name="seconds"/> after it was switched on, a share of its
        /// peak: from <see cref="pulseFloor"/> up to 1 and back; 1 while it does not pulse.
        /// </summary>
        internal float PulseAt(float seconds)
        {
            if (!pulse || pulsePeriod <= 0f) return 1f;
            float period = Mathf.Max(0.05f, pulsePeriod);
            float ramp = Mathf.Clamp(pulseRamp, 0f, 0.5f) * period;
            float bright = Mathf.Clamp(pulseDuty, 0f, 1f) * period;
            // Up, held, down within one swing: a duty and ramp past it would cut the fall short (a jump to dim).
            float hold = Mathf.Clamp(bright - ramp, 0f, period - 2f * ramp);
            if (!loop && seconds >= period) return 1f;  // its one swing done: steady
            float t = Mathf.Repeat(Mathf.Max(0f, seconds), period);
            float wave;
            if (t < ramp) wave = t / ramp;
            else if (t < ramp + hold) wave = 1f;
            else if (t < ramp + hold + ramp) wave = 1f - (t - ramp - hold) / ramp;
            else wave = 0f;
            float floor = Mathf.Clamp01(pulseFloor);
            return floor + (1f - floor) * wave;
        }

        /// <summary>
        /// The mark's colour <paramref name="seconds"/> after it was switched on, linear: <see cref="color"/> as it
        /// is set, with no gain, so a ring, an outline and an arrow glowing that colour read as one colour on screen; its
        /// alpha the opacity, by the pulse within the intensity (<see cref="CurrentAt"/>): opaque at the peak, its floor
        /// between beats.
        /// </summary>
        internal Color HaloAt(float seconds)
        {
            Color mark = MaterialColor.Decode(color);
            mark.a = CurrentAt(seconds);
            return mark;
        }

        /// <summary>
        /// How wide a mark's ring is on screen, in pixels, around a part whose outline's radius there is
        /// <paramref name="radius"/> pixels: <see cref="HaloShare"/> of it, at most <see cref="RimPixels"/>, and at least
        /// enough for the whole mark to be an indicator's least size across (<see cref="IndicatorGlow.MinPixels"/>).
        /// </summary>
        internal static float RingPixels(float radius)
            => Mathf.Max(Mathf.Min(HaloShare * radius, RimPixels), IndicatorGlow.MinPixels / 2f - radius);

        /// <summary>
        /// How much of a mark is the outline rather than the ring, 0 to 1, round a part whose outline's radius on screen is
        /// <paramref name="radius"/> pixels, in a view whose smaller side is <paramref name="view"/> pixels: by how far the
        /// ring would reach (<paramref name="radius"/> and <see cref="RingPixels"/>), a share of the way from the view's
        /// middle to its nearest edge, from none at <see cref="OutlineFrom"/> to all at <see cref="OutlineTo"/>, smoothly.
        /// None where the view has no pixels: the ring, measured in the world.
        /// </summary>
        internal static float OutlineShare(float radius, float view)
        {
            if (view <= 0f) return 0f;
            float reach = (radius + RingPixels(radius)) / (0.5f * view);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OutlineFrom, OutlineTo, reach));
        }

        /// <summary>
        /// Whether any of a ring's band, from <paramref name="inner"/> to <paramref name="outer"/> pixels round
        /// <paramref name="centre"/> (screen pixels), lies in a view <paramref name="width"/> by <paramref name="height"/>
        /// pixels: it reaches the view's nearest point, and the view's farthest corner lies past its inside.
        /// </summary>
        internal static bool RingInView(Vector2 centre, float inner, float outer, float width, float height)
        {
            float nearX = Mathf.Clamp(centre.x, 0f, width) - centre.x, nearY = Mathf.Clamp(centre.y, 0f, height) - centre.y;
            float farX = Mathf.Max(Mathf.Abs(centre.x), Mathf.Abs(width - centre.x));
            float farY = Mathf.Max(Mathf.Abs(centre.y), Mathf.Abs(height - centre.y));
            return nearX * nearX + nearY * nearY <= outer * outer && farX * farX + farY * farY >= inner * inner;
        }

        /// <summary>
        /// Whether it glows on its parts' own surfaces (over a mapped emission it sets the map aside): its intensity is above
        /// 0, and it does not mark them instead (<see cref="halo"/>).
        /// </summary>
        public bool On => intensity > 0f && !halo;

        /// <summary>Whether it marks its parts with a ring now: it is asked to and its intensity is above 0.</summary>
        internal bool Marks => halo && intensity > 0f;

        /// <summary>Whether its low stop shows over an unmapped emission at rest: it is not black, and it does not mark instead.</summary>
        internal bool DimLit => !halo && (colorDim.r > 0f || colorDim.g > 0f || colorDim.b > 0f);

        /// <summary>The glow added now where it glows on its parts (<see cref="On"/>), linear RGB: between the two colours by <see cref="Current"/>.</summary>
        public Color Glow
        {
            get
            {
                Color glow = Color.Lerp(MaterialColor.Decode(colorDim), MaterialColor.Decode(color), Current);
                glow.a = 1f;
                return glow;
            }
        }

        /// <inheritdoc/>
        protected override void OnEnable()
        {
            _started = Clock;
            CameraDrawing.Starting += DrawFor;
            base.OnEnable();
        }

        /// <inheritdoc/>
        protected override void OnDisable()
        {
            CameraDrawing.Starting -= DrawFor;
            Forget();
            base.OnDisable();
        }

#if UNITY_EDITOR
        /// <summary>Unity's, as the component is added in the editor: it holds its outline's shader, so a player build keeps it.</summary>
        void Reset() => outlineShader = Shader.Find(HighlightOutline.ShaderName);
#endif

        // Its ring's card and its outline's materials and meshes destroyed.
        void Forget()
        {
            _card?.Dispose();
            _card = null;
            _outline?.Dispose();
            _outline = null;
        }

        /// <summary>
        /// Its mark for <paramref name="camera"/>, as it starts to draw, round the parts it shows taken as one part, in the
        /// shape its author names (<see cref="shape"/>), else by their size on that camera's screen
        /// (<see cref="OutlineShare"/>): a ring (<see cref="GlowCard.PlaceRing"/>, as wide as <see cref="RingPixels"/> says),
        /// the outline of their edges (<see cref="HighlightOutline"/>, whatever renderers they are), or the two crossfading;
        /// the outline alone where the eye is at or inside their front, or a ring asked for would lie wholly out of view
        /// (<see cref="RingInView"/>), so a mark that is on draws in view whatever its shape. Each as faint as the parts show
        /// under a <see cref="Fade"/>. None for a preview's camera or a reflection's, nor where the pipeline cannot draw it
        /// (said once).
        /// </summary>
        internal void DrawFor(Camera camera)
        {
            if (this == null)
            {
                CameraDrawing.Starting -= DrawFor;  // destroyed with no OnDisable sent: nothing left behind
                Forget();
                return;
            }
            if (!Marks || camera == null || camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection) return;
            GetComponentsInChildren(false, _renderers);
            _shown.Clear();
            float shown = 0f;
            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer renderer = _renderers[i];
                if (!Shows(renderer)) continue;
                _shown.Add(renderer);
                shown = Mathf.Max(shown, Fade.AlphaAt(renderer.transform));
            }
            if (_shown.Count == 0 || shown <= 0f) return;
            float seconds = Clock - _started;
            if (_card == null) _card = new GlowCard(ring: true);
            bool placed = _card.PlaceRing(camera, _shown, out Vector3 position, out float inner, out float perPixel);
            float outer = inner + (perPixel > 0f ? RingPixels(inner / perPixel) * perPixel : HaloShare * inner);
            // The shape its author names, at any size; Auto by size alone (what the part is made of never sends a large part
            // back to a ring past the frame). Where no ring can be drawn in view (the eye inside its front, or all of it past
            // the frame), the outline.
            float share;
            if (!placed || shape == MarkShape.Outline) share = 1f;
            else if (shape == MarkShape.Ring)
            {
                Vector2 centre = (Vector2)camera.WorldToScreenPoint(position) - camera.pixelRect.position;
                share = perPixel <= 0f || RingInView(centre, inner / perPixel, outer / perPixel, camera.pixelWidth, camera.pixelHeight) ? 0f : 1f;
            }
            else share = perPixel > 0f ? OutlineShare(inner / perPixel, Mathf.Min(camera.pixelWidth, camera.pixelHeight)) : 0f;
            Color mark = HaloAt(seconds);
            if (placed && share < 1f && _card.Ready(RenderPipelineHosts.Current, outlineShader))
            {
                Color ring = mark;
                ring.a *= (1f - share) * shown;
                float edge = ringEdge && perPixel > 0f ? RingEdgePixels * perPixel : 0f;
                if (ring.a > 0f) _card.DrawRing(camera, _shown[0].gameObject.layer, position, inner, outer, ring, edge, RingEdgeColor);
            }
            if (share <= 0f) return;
            if (_outline == null) _outline = new HighlightOutline(OutlinePixels);
            if (!_outline.Ready(outlineShader)) return;
            mark.a *= share;  // each renderer's own Fade, the outline's to apply
            if (mark.a > 0f) _outline.Draw(camera, _shown, mark);
        }

        // Whether renderer is drawn and this is the Highlight it shows: none nearer above it, nor an exempt node between.
        bool Shows(Renderer renderer)
        {
            if (renderer == null || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) return false;
            for (Transform t = renderer.transform; t != transform; t = t.parent)
            {
                if (t == null || EffectExempt.On(t)) return false;
                if (t.TryGetComponent(out Highlight nearer) && nearer.Live) return false;
            }
            return true;
        }
    }
}
