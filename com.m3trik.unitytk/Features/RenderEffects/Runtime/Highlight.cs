using System.Collections.Generic;
using M3trik.Unitytk.Contracts;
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
    /// <see cref="pulseFloor"/> keeps its low point lit, and a <see cref="pulseDesaturation"/> has its color
    /// swing with it, to a grayer one of the same hue and lightness at its low point (with a floor of 1 the
    /// pulse is in its color alone, and it never fades). A <see cref="halo"/> marks the part
    /// instead: no glow on its surfaces at any size, but a mark by one rule on its size on screen,
    /// for each camera as it draws (<see cref="OutlineShare"/>). Small or mid-size, a plain ring
    /// around its outline (<see cref="GlowCard"/>): one even band of its colour, <see cref="RingPixels"/> wide at any
    /// size, <see cref="RingGapPixels"/> off the outline, so a brass screw a few pixels across reads as brass inside it;
    /// lined inside with a thin dark edge where <see cref="ringEdge"/> asks (off by default). Large, as its ring outgrows
    /// the view, an outline of the edges
    /// it shows (<see cref="HighlightOutline"/>, <see cref="OutlinePixels"/> wide), which stays on
    /// screen however much of the view the part fills; never a tint, which washes a large part out to
    /// a pale face. Its author may name the mark's shape instead (<see cref="shape"/>): a ring at any size
    /// (a nut, a button), or the outline at any size (a region: a button panel). Either goes as faint as
    /// the part shows under a <see cref="Fade"/>. The nearest
    /// Highlight above a renderer is the one it shows; a delivery's <c>highlight</c> curves are bound
    /// to <see cref="intensity"/>. With <see cref="ease"/> (a cue's), it fades in as it is switched on and, asked to go by a
    /// step (<see cref="IEasedSwitch"/>), fades out before it is off: its glow and its mark alike, over the pulse.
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
    /// A pulse's grayer color (<see cref="Desaturated"/>) is OKLab's (Ottosson 2020, the space CSS Color 4's
    /// <c>oklch()</c> is): a color's chroma taken down at its own lightness and hue. Unity's own
    /// <c>Color.RGBToHSV</c> was weighed and not adopted: less HSV saturation at one value lightens a blue to
    /// white, and at one brightness turns it teal; a mix with gray in linear light turns it violet (the three
    /// rendered side by side on the cue blue).
    /// </remarks>
    [AddComponentMenu("Rendering/Highlight")]
    [DisallowMultipleComponent]
    public sealed class Highlight : SubtreeEffect, IEasedSwitch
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

        [Tooltip("How many times it pulses, then it comes up once more and holds lit at its colour until it goes off; -1: " +
                 "it pulses as long as it is on. Counted from when it is switched on, or a look is given it.")]
        [Min(-1f)]
        public int pulseCount = EffectRecipeDefaults.PulseCount;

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

        [Tooltip("How far the pulse takes its color toward gray at its low point, 0 to 1: its glow and its mark swing from the " +
                 "color to a grayer one of the same hue and lightness and back. 0 (default): its color as it is, the " +
                 "delivery's pulse. With a floor of 1 the pulse is in its color alone: it never fades.")]
        [Range(0f, 1f)]
        public float pulseDesaturation;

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
                 "outline does. Off (default): the ring alone, plain.")]
        public bool ringEdge;

        [Tooltip("While it glows on the part itself, draw the part in a neutral gray, its own colours and map set aside, so the " +
                 "glow reads as its own colour on any surface (a red door glows blue, not pink); the part's own material comes " +
                 "back as the glow ends. Off: the glow is added to the part's own colours.")]
        public bool neutral;

        [Tooltip("How long it takes to come and go, in seconds: it fades in as it is switched on and, asked to go by a step, " +
                 "out before it is off, its glow and its mark alike (a cue's). 0 (default): at once, as a delivery's own highlight.")]
        [Min(0f)]
        public float ease;

        [Tooltip("The ring's least diameter, in metres: 0 hugs the part; wider leaves a gap round a small part (a light a few " +
                 "millimetres across), so the ring is not read as part of it. Never inside the part's outline.")]
        [Min(0f)]
        public float ringSize;

        /// <summary>
        /// The outline's shader (<see cref="HighlightOutline.ShaderName"/>), held so a player build keeps it, as an effect
        /// holds its twins: set as the component is added in the editor, and by the actions that make or set a mark.
        /// </summary>
        [SerializeField, HideInInspector]
        internal Shader outlineShader;

        /// <summary>
        /// How wide a mark's ring is on screen, in pixels: one even band at any size, a plain line. Rendered at 3, 4 and 6 round
        /// the course's small parts at 1.9 m: 3 thin, 6 heavy round a light a few millimetres across.
        /// </summary>
        public const float RingPixels = 4f;

        /// <summary>How far a mark's ring stands off its part's outline on screen, in pixels: a ring round it, never read as its edge.</summary>
        public const float RingGapPixels = 2f;

        /// <summary>A ring's width where the camera has no pixels to measure it by, a share of its inner radius.</summary>
        internal const float RingShare = 0.25f;

        /// <summary>How wide a large part's outline is on screen, in pixels: a plain line, as the ring is.</summary>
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
        float _from = 1f, _since;  // how far it had come in (linear, 0 to 1) at _since, on the Clock,
        int _way = 1;              // and which way it moves from there: +1 in, -1 out (EaseOff)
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
        internal float CurrentAt(float seconds) => Mathf.Clamp01(intensity) * PulseAt(seconds) * PresenceAt(Clock);

        /// <summary>How far it has come in now, 0 (gone) to 1 (whole), eased in and out (<see cref="PresenceAt"/>).</summary>
        internal float Presence => PresenceAt(Clock);

        /// <summary>How far it has come in at <paramref name="now"/> (the <see cref="Clock"/>'s), 0 (gone) to 1 (whole), eased in and out; 1 with no <see cref="ease"/>.</summary>
        internal float PresenceAt(float now) => ease > 0f ? Mathf.SmoothStep(0f, 1f, LevelAt(now)) : 1f;

        // How far it has come in at now, linear.
        float LevelAt(float now) => ease > 0f ? Mathf.Clamp01(_from + _way * (now - _since) / ease) : 1f;

        /// <summary>Come in from nothing, as switching it on does (from whole where it does not ease now, <see cref="Switching.Eases"/>).</summary>
        internal void ComeIn()
        {
            _since = Clock;
            _from = ease > 0f && Switching.Eases() ? 0f : 1f;
            _way = 1;
        }

        /// <inheritdoc/>
        public bool EaseOff()
        {
            if (ease <= 0f || !Switching.Eases()) return false;
            float now = Clock;
            _from = LevelAt(now);
            _since = now;
            _way = -1;
            return true;
        }

        /// <inheritdoc/>
        public void Stay()
        {
            float now = Clock;
            _from = LevelAt(now);
            _since = now;
            _way = 1;
        }

        /// <summary>Whether, easing out, it is gone at <paramref name="now"/>: what switches it off.</summary>
        internal bool GoneAt(float now) => _way < 0 && LevelAt(now) <= 0f;

        /// <summary>
        /// Where the pulse is <paramref name="seconds"/> after it was switched on, a share of its
        /// peak: from <see cref="pulseFloor"/> up to 1 and back; once it has beaten
        /// <see cref="pulseCount"/> times, up once more and held at 1; 1 while it does not pulse.
        /// </summary>
        internal float PulseAt(float seconds)
        {
            float floor = Mathf.Clamp01(pulseFloor);
            return floor + (1f - floor) * WaveAt(seconds);
        }

        /// <summary>
        /// Where the pulse's swing is <paramref name="seconds"/> after it was switched on, 0 (its low) to 1 (its peak),
        /// before its floor: what its color follows (<see cref="ColorAt"/>), whatever its floor. Once it has beaten
        /// <see cref="pulseCount"/> times, up once more and held at 1; 1 while it does not pulse.
        /// </summary>
        internal float WaveAt(float seconds)
        {
            if (!pulse || pulsePeriod <= 0f) return 1f;
            float period = Mathf.Max(0.05f, pulsePeriod);
            float ramp = Mathf.Clamp(pulseRamp, 0f, 0.5f) * period;
            float bright = Mathf.Clamp(pulseDuty, 0f, 1f) * period;
            // Up, held, down within one swing: a duty and ramp past it would cut the fall short (a jump to dim).
            float hold = Mathf.Clamp(bright - ramp, 0f, period - 2f * ramp);
            float beaten = pulseCount * period;
            if (pulseCount >= 0 && seconds >= beaten)
            {
                // Its count beaten: up once more, as its next beat would come up (never a jump), and held there, as the
                // DCC keys a counted pulse (pythontk's RampKeys.pulse).
                return ramp > 0f ? Mathf.Clamp01((seconds - beaten) / ramp) : 1f;
            }
            float t = Mathf.Repeat(Mathf.Max(0f, seconds), period);
            if (t < ramp) return t / ramp;
            if (t < ramp + hold) return 1f;
            if (t < ramp + hold + ramp) return 1f - (t - ramp - hold) / ramp;
            return 0f;
        }

        /// <summary>
        /// Its color <paramref name="seconds"/> after it was switched on, linear: <see cref="color"/> as it is set at the
        /// pulse's peak, and between beats that far toward gray (<see cref="pulseDesaturation"/>, by <see cref="WaveAt"/>);
        /// <see cref="color"/> itself where none is asked or it does not pulse.
        /// </summary>
        internal Color ColorAt(float seconds)
        {
            Color full = MaterialColor.Decode(color);
            if (!pulse || pulseDesaturation <= 0f) return full;
            return Color.Lerp(Desaturated(full, pulseDesaturation), full, WaveAt(seconds));
        }

        /// <summary>
        /// <paramref name="linear"/> with its chroma less by <paramref name="share"/> (0: as it is; 1: gray), its lightness,
        /// its hue and its alpha kept: the same color, grayer (OKLab: this type's remarks).
        /// </summary>
        /// <param name="linear">A color, linear RGB.</param>
        /// <param name="share">How much of its chroma to take away, 0 to 1.</param>
        /// <returns>The grayer color, linear RGB, no component below 0.</returns>
        internal static Color Desaturated(Color linear, float share)
        {
            float keep = 1f - Mathf.Clamp01(share);
            if (keep >= 1f) return linear;
            const float third = 1f / 3f;
            float l = Mathf.Pow(Mathf.Max(0f, 0.4122214708f * linear.r + 0.5363325363f * linear.g + 0.0514459929f * linear.b), third);
            float m = Mathf.Pow(Mathf.Max(0f, 0.2119034982f * linear.r + 0.6806995451f * linear.g + 0.1073969566f * linear.b), third);
            float s = Mathf.Pow(Mathf.Max(0f, 0.0883024619f * linear.r + 0.2817188376f * linear.g + 0.6299787005f * linear.b), third);
            float lightness = 0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s;
            float a = (1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s) * keep;
            float b = (0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s) * keep;
            l = lightness + 0.3963377774f * a + 0.2158037573f * b;
            m = lightness - 0.1055613458f * a - 0.0638541728f * b;
            s = lightness - 0.0894841775f * a - 1.2914855480f * b;
            l *= l * l;
            m *= m * m;
            s *= s * s;
            return new Color(Mathf.Max(0f, 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s),
                             Mathf.Max(0f, -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s),
                             Mathf.Max(0f, -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s), linear.a);
        }

        /// <summary>
        /// The mark's color <paramref name="seconds"/> after it was switched on, linear: its color then
        /// (<see cref="ColorAt"/>: <see cref="color"/> as it is set unless its pulse swings it toward gray), with no gain,
        /// so a ring, an outline and an arrow glowing that color read as one color on screen; its alpha the opacity, by
        /// the pulse within the intensity (<see cref="CurrentAt"/>): opaque at the peak, its floor between beats.
        /// </summary>
        internal Color HaloAt(float seconds)
        {
            Color mark = ColorAt(seconds);
            mark.a = CurrentAt(seconds);
            return mark;
        }

        /// <summary>
        /// The ring's inner radius, in metres, round a part whose outline's radius is <paramref name="outline"/>: half its
        /// least diameter (<see cref="ringSize"/>) where that is wider, never inside the outline.
        /// </summary>
        internal static float RingInner(float outline, float ringSize) => Mathf.Max(outline, 0.5f * Mathf.Max(0f, ringSize));

        /// <summary>
        /// How much of a mark is the outline rather than the ring, 0 to 1, round a part whose outline's radius on screen is
        /// <paramref name="radius"/> pixels, in a view whose smaller side is <paramref name="view"/> pixels: by how far the
        /// ring would reach (<paramref name="radius"/>, <see cref="RingGapPixels"/> and <see cref="RingPixels"/>), a share of the way from the view's
        /// middle to its nearest edge, from none at <see cref="OutlineFrom"/> to all at <see cref="OutlineTo"/>, smoothly.
        /// None where the view has no pixels: the ring, measured in the world.
        /// </summary>
        internal static float OutlineShare(float radius, float view)
        {
            if (view <= 0f) return 0f;
            float reach = (radius + RingGapPixels + RingPixels) / (0.5f * view);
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
        public Color Glow => GlowAt(Clock - _started, PresenceAt(Clock));

        /// <summary>
        /// The glow added <paramref name="seconds"/> after it was switched on, come in by <paramref name="presence"/>,
        /// linear RGB: between its dim color and its color then (<see cref="ColorAt"/>) by the pulse within the intensity.
        /// </summary>
        /// <param name="seconds">Seconds since it was switched on.</param>
        /// <param name="presence">How far it has come in, 0 (gone) to 1 (whole).</param>
        internal Color GlowAt(float seconds, float presence)
        {
            // The whole glow fades in and out (to nothing added, the part's own look), not only its pulse.
            float shown = Mathf.Clamp01(intensity) * PulseAt(seconds);
            Color glow = Color.Lerp(MaterialColor.Decode(colorDim), ColorAt(seconds), shown) * presence;
            glow.a = 1f;
            return glow;
        }

        /// <summary>Count its pulse from now, as switching it on does: a new look given it (a later step's).</summary>
        internal void Restart() => _started = Clock;

        /// <inheritdoc/>
        protected override void OnEnable()
        {
            _started = Clock;
            ComeIn();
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

        /// <inheritdoc/>
        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (GoneAt(Clock)) enabled = false;  // eased out, as the step asked: off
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
        /// (<see cref="OutlineShare"/>): a plain ring (<see cref="GlowCard.PlaceRing"/>, <see cref="RingPixels"/> wide),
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
            inner = RingInner(inner + RingGapPixels * perPixel, ringSize);  // a gap off the part, so it reads as a ring round it
            float outer = inner + (perPixel > 0f ? RingPixels * perPixel : RingShare * inner);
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
                if (ring.a > 0f) _card.DrawRing(camera, _shown[0].gameObject.layer, position, inner, outer, ring, perPixel, edge, RingEdgeColor);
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
