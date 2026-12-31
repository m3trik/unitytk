using System.Collections.Generic;
using System.Threading;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// A Highlight over the renderers under it: over a mapped emission the map is set
    /// aside only while it is above 0 (the glow alone shows) and is back at rest; over a
    /// uniform emission the glow adds to the material's own; with a Fade on the same
    /// subtree one twin carries both; its pulse swings from 0 to the keyed intensity
    /// and back, at its rate (sampled at known times); and a marked part wears no tint: a ring
    /// around its outline marks it while the ring fits the view, the outline of its edges once it
    /// outgrows it, in the highlight's color as is, so a mark is drawn in the view whenever the
    /// part is in it.
    /// </summary>
    public class HighlightTests
    {
        // An ease a test reads part way, on the real clock its Edit Mode runs by: so long that no time the machine itself
        // takes between two lines shows in what is read.
        const float Slow = 1000f;

        Stage _stage;

        [SetUp]
        public void SetUp() => _stage = new Stage();

        [TearDown]
        public void TearDown() => _stage.Dispose();

        [Test]
        public void Over_a_mapped_emission_the_map_is_set_aside_only_while_above_zero()
        {
            var map = _stage.Made(new Texture2D(4, 4) { name = "Screen_Emissive" });
            var material = _stage.Lit("Screen", new LitSurface { emission = Color.white, emissionMap = map });
            Assert.That(_stage.EmissionMap(material), Is.SameAs(map));
            var root = _stage.Node("Board");
            var highlight = root.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 0f, 1f, 1f));
            var renderer = _stage.Renderer("Screen", root.transform, material);

            highlight.Apply();
            Assert.That(renderer.sharedMaterial, Is.SameAs(material), "at rest: the map, as authored");

            highlight.intensity = 0.5f;
            highlight.Apply();
            Material twin = renderer.sharedMaterial;
            Assert.That(twin, Is.Not.SameAs(material));
            Assert.That(_stage.EmissionMap(twin), Is.Null, "the map set aside while it glows");
            Stage.AssertRgb(_stage.Emission(twin), new Color(0f, 0f, 0.5f), "the glow alone, between its stops");
            Assert.That(twin.renderQueue, Is.EqualTo(material.renderQueue), "a glow blends nothing");

            highlight.intensity = 0f;
            highlight.Apply();
            Assert.That(renderer.sharedMaterial, Is.SameAs(material), "at rest the map is back");
            Assert.That(_stage.EmissionMap(material), Is.SameAs(map), "and never dropped from the material");
        }

        [Test]
        public void Over_a_uniform_emission_the_glow_adds_to_the_materials_own()
        {
            var material = _stage.Lit("Led", new LitSurface { emission = new Color(0.2f, 0.2f, 0.2f, 1f) });
            var root = _stage.Node("Panel");
            var highlight = root.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(1f, 0f, 0f, 1f));
            var renderer = _stage.Renderer("Led", root.transform, material);

            highlight.intensity = 1f;
            highlight.Apply();
            Stage.AssertRgb(_stage.Emission(renderer.sharedMaterial), new Color(1.2f, 0.2f, 0.2f), "its own emission plus the glow");
        }

        [Test]
        public void A_neutral_highlight_draws_its_part_neutral_while_it_glows_and_its_own_material_after()
        {
            var material = _stage.Lit("Door", new Color(0.8f, 0.1f, 0.1f, 1f));
            var root = _stage.Node("Door");
            var highlight = root.AddComponent<Highlight>();
            highlight.neutral = true;
            var renderer = _stage.Renderer("Door", root.transform, material);
            highlight.intensity = 1f;
            highlight.Apply();
            Assert.That(renderer.sharedMaterial, Is.Not.SameAs(material), "it glows through its twin");
            Stage.AssertRgb(_stage.BaseColor(renderer.sharedMaterial), MaterialWriter.NeutralColor, "drawn neutral while it glows");
            highlight.neutral = false;
            highlight.Apply();
            Stage.AssertRgb(_stage.BaseColor(renderer.sharedMaterial), _stage.BaseColor(material), "its own color, the option off");
            highlight.neutral = true;
            highlight.Apply();
            highlight.intensity = 0f;  // at rest
            highlight.Apply();
            Assert.That(renderer.sharedMaterial, Is.SameAs(material), "its own material back as the glow ends");
        }

        // scripts-a6's frames of the demo (2026-11-29, f00785..f00791): the screwdriver, a neutral highlight easing out, went
        // blue, gray-blue, light gray, then red in one frame: its base was neutral for the whole ease and its own again only
        // at the end. A neutral base eases with the highlight (its presence, never its pulse): from the part's own color
        // as it comes in, back to it as it goes.
        [Test]
        public void A_neutral_highlights_base_eases_with_it_from_and_back_to_the_parts_own_color()
        {
            var material = _stage.Lit("Handle", new Color(0.8f, 0.1f, 0.1f, 1f));
            var root = _stage.Node("Screwdriver");
            var highlight = root.AddComponent<Highlight>();
            highlight.neutral = true;
            highlight.ease = Slow;
            var renderer = _stage.Renderer("Handle", root.transform, material);
            System.Func<bool> eases = Contracts.Switching.Eases;
            Contracts.Switching.Eases = () => true;
            try
            {
                highlight.intensity = 1f;
                highlight.ComeIn();  // as it is switched on: nothing yet
                highlight.Apply();
                Stage.AssertRgb(_stage.BaseColor(renderer.sharedMaterial), _stage.BaseColor(material), "its own color as it comes in, never gray at once");
                highlight.ease = 0f;  // whole at once
                highlight.Apply();
                Stage.AssertRgb(_stage.BaseColor(renderer.sharedMaterial), MaterialWriter.NeutralColor, "neutral once it is whole");
            }
            finally
            {
                Contracts.Switching.Eases = eases;
            }
        }

        [Test]
        public void A_fade_and_a_highlight_on_one_subtree_share_one_twin_per_material()
        {
            var material = _stage.Lit("Crate", new Color(0.5f, 0.5f, 0.5f, 1f));
            var root = _stage.Node("Crate");
            var fade = root.AddComponent<Fade>();
            var highlight = root.AddComponent<Highlight>();
            var a = _stage.Renderer("A", root.transform, material);
            var b = _stage.Renderer("B", root.transform, material);

            fade.alpha = 0.5f;
            highlight.intensity = 1f;
            highlight.Apply();
            Assert.That(a.sharedMaterial, Is.SameAs(b.sharedMaterial), "one twin for both renderers");
            Assert.That(a.sharedMaterial.name, Does.EndWith("(Blended+Glowing)"));
            Assert.That(_stage.BaseColor(a.sharedMaterial).a, Is.EqualTo(0.5f).Within(1e-5f));
            Stage.AssertRgb(_stage.Emission(a.sharedMaterial), EffectRecipeDefaults.PulseBright, "the default glow, the effect recipe's");
            Assert.That(fade.writer, Is.Not.Null, "on one node the Fade writes");
            Assert.That(highlight.writer, Is.Null);
        }

        [Test]
        public void A_pulse_rises_holds_bright_falls_and_holds_dim_within_the_keyed_intensity()
        {
            var root = _stage.Node("Beacon");
            var highlight = root.AddComponent<Highlight>();
            highlight.intensity = 0.8f;
            // A one-second swing: a quarter up, a quarter bright, a quarter down, a quarter dim.
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.5f;
            highlight.pulseRamp = 0.25f;
            Assert.That(highlight.CurrentAt(0.125f), Is.EqualTo(0.8f), "no pulse: the intensity itself, at any time");
            highlight.pulse = true;
            Assert.That(highlight.CurrentAt(0f), Is.EqualTo(0f).Within(1e-5f), "it starts dark, as it is switched on");
            Assert.That(highlight.CurrentAt(0.125f), Is.EqualTo(0.4f).Within(1e-5f), "half way up");
            Assert.That(highlight.CurrentAt(0.3f), Is.EqualTo(0.8f).Within(1e-5f), "held at the keyed intensity");
            Assert.That(highlight.CurrentAt(0.625f), Is.EqualTo(0.4f).Within(1e-5f), "half way down");
            Assert.That(highlight.CurrentAt(0.875f), Is.EqualTo(0f).Within(1e-5f), "held dark");
            Assert.That(highlight.CurrentAt(10.3f), Is.EqualTo(0.8f).Within(1e-4f), "and so on, never past it");
            highlight.intensity = 0.5f;
            Assert.That(highlight.CurrentAt(0.3f), Is.EqualTo(0.5f).Within(1e-5f), "within the intensity keyed now");
            Assert.That(highlight.On, Is.True, "a pulsing highlight stays on: the map stays aside the whole time");
        }

        [Test]
        public void A_duty_and_ramp_past_the_swing_still_fall_to_dim_before_the_next_rise()
        {
            var highlight = _stage.Node("Beacon").AddComponent<Highlight>();
            highlight.intensity = 1f;
            highlight.pulse = true;
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.99f;
            highlight.pulseRamp = 0.5f;
            // Up over half the swing, down over the other: no hold, and dim again just as the next rise starts.
            Assert.That(highlight.CurrentAt(0.5f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(highlight.CurrentAt(0.999f), Is.EqualTo(highlight.CurrentAt(0f)).Within(0.01f), "no jump at the wrap");
        }

        [Test]
        public void A_counted_pulse_beats_its_count_then_comes_up_once_more_and_holds_lit()
        {
            // A highlight's pulse count (the sheet's pulses): pulsed so many times, then lit to its end, as the DCC keys a
            // counted pulse; -1, the effect recipe's, as long as it is on.
            var highlight = _stage.Node("Screw").AddComponent<Highlight>();
            highlight.intensity = 1f;
            highlight.pulse = true;
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.5f;
            highlight.pulseRamp = 0.25f;
            Assert.That(highlight.pulseCount, Is.EqualTo(-1), "the effect recipe's: as long as it is on");
            Assert.That(highlight.CurrentAt(10.875f), Is.EqualTo(0f).Within(1e-4f), "no limit: still beating");
            highlight.pulseCount = 2;
            Assert.That(highlight.CurrentAt(1.875f), Is.EqualTo(0f).Within(1e-4f), "its second beat, dim at its end");
            Assert.That(highlight.CurrentAt(2.125f), Is.EqualTo(0.5f).Within(1e-4f), "up once more over a ramp, never a jump");
            Assert.That(highlight.CurrentAt(2.3f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(highlight.CurrentAt(30f), Is.EqualTo(1f).Within(1e-4f), "held lit to its end");
            highlight.pulseFloor = 0.4f;
            Assert.That(highlight.CurrentAt(2.0f), Is.EqualTo(0.4f).Within(1e-4f), "from its floor");
            highlight.pulseFloor = 0f;
            highlight.pulseCount = 0;
            Assert.That(highlight.CurrentAt(0.125f), Is.EqualTo(0.5f).Within(1e-4f), "none: up, and lit, steady");
            Assert.That(highlight.CurrentAt(5f), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void A_pulse_floor_keeps_its_low_point_lit_while_it_is_on()
        {
            // The recorded demo: a screw cued as the user's next act dimmed to plain brass for a share of each beat.
            var highlight = _stage.Node("Screw").AddComponent<Highlight>();
            highlight.intensity = 1f;
            highlight.pulse = true;
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.5f;
            highlight.pulseRamp = 0.25f;
            Assert.That(highlight.pulseFloor, Is.EqualTo(0f), "by default it dims to nothing, as the delivery's own pulse does");
            Assert.That(highlight.CurrentAt(0.875f), Is.EqualTo(0f).Within(1e-5f));
            highlight.pulseFloor = 0.4f;
            Assert.That(highlight.CurrentAt(0.875f), Is.EqualTo(0.4f).Within(1e-5f), "held at its floor, never out");
            Assert.That(highlight.CurrentAt(0f), Is.EqualTo(0.4f).Within(1e-5f), "it starts from its floor");
            Assert.That(highlight.CurrentAt(0.125f), Is.EqualTo(0.7f).Within(1e-5f), "half way up from the floor");
            Assert.That(highlight.CurrentAt(0.3f), Is.EqualTo(1f).Within(1e-5f), "its peak as before");
            highlight.intensity = 0.5f;
            Assert.That(highlight.CurrentAt(0.875f), Is.EqualTo(0.2f).Within(1e-5f), "within the intensity");
        }

        // Asked for one color across the cues: an arrow glows its color as is (its emission the color), so a ring and an
        // outline draw the highlight's color with no gain either: no opacity taken from its brightest channel (the default
        // blue's ring was 72% opaque), no dimmer color between beats, never added over the scene (lighter than the color
        // over anything but black). The pulse is in the opacity alone.
        [Test]
        public void A_mark_draws_the_highlights_color_as_is_by_the_pulse()
        {
            var highlight = _stage.Node("Screw").AddComponent<Highlight>();
            Assert.That(highlight.halo, Is.False, "the delivery's highlights draw none, as the viewer's do not");
            highlight.intensity = 1f;
            highlight.pulse = true;
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.5f;
            highlight.pulseRamp = 0.25f;
            highlight.pulseFloor = 0.4f;
            Color color = MaterialColor.Decode(highlight.color);
            Color peak = highlight.HaloAt(0.3f), low = highlight.HaloAt(0.875f);
            Stage.AssertRgb(peak, color, "its color as is at the peak");
            Stage.AssertRgb(low, color, "and between beats");
            Assert.That(peak.a, Is.EqualTo(1f).Within(1e-5f), "opaque at the peak");
            Assert.That(low.a, Is.EqualTo(0.4f).Within(1e-5f), "at the pulse's low, its floor: never out");
            var ring = new GlowCard(ring: true);
            try
            {
                var adds = new PureRenderPipelineHost("Adds") { Lit = _stage.Table };
                Assert.That(ring.Ready(adds), Is.True);
                Assert.That(adds.Added, Is.Empty, "a ring blended over the scene, never added");
            }
            finally
            {
                ring.Dispose();
            }
        }

        // The recorded demos: a small part under its own glow read as a blue dot (a brass screw), and a large one washed out
        // to a pale full-face tint at the pulse's peak (the slot a flat blue square, a red door lavender). A marked part
        // wears no tint at any size: its ring marks it, and it shows its own look inside.
        [Test]
        public void A_marked_part_wears_no_tint_at_any_size_and_an_unmarked_one_glows_as_the_delivery_keys_it()
        {
            var blue = new Color(0f, 0f, 1f, 1f);
            var slot = _stage.Node("Slot");
            var highlight = slot.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(blue);
            highlight.colorDim = MaterialColor.Encode(new Color(0f, 0f, 0.3f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            var plain = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            var face = _stage.Renderer("Face", slot.transform, plain);
            highlight.Apply();
            Assert.That(face.sharedMaterial, Is.SameAs(plain), "marked: its own material, no tint, not even its dim color at rest");
            Assert.That(highlight.On, Is.False, "it glows on no surface of its own");

            highlight.halo = false;  // the delivery's highlight: the glow the DCC keys, as the viewer draws it
            highlight.Apply();
            Assert.That(face.sharedMaterial, Is.Not.SameAs(plain));
            Stage.AssertRgb(_stage.Emission(face.sharedMaterial), blue, "unmarked: it glows");
        }

        // The recorded demo: a screw's halo stood at its bounding sphere's middle, in its shank, inside the flange it is
        // screwed into, which hid all of the ring but blotches past the flange's edge; and the sphere, the screw's whole
        // length, made a ring far wider than its head. A mark is a ring around the part's outline across the line of sight,
        // standing an outline's radius before its front.
        [Test]
        public void A_mark_rings_its_parts_outline_from_before_it()
        {
            var target = _stage.Made(new RenderTexture(200, 200, 16));
            var eye = _stage.Node("Eye").AddComponent<Camera>();
            eye.enabled = false;
            eye.targetTexture = target;
            eye.fieldOfView = 60f;
            eye.transform.position = new Vector3(0f, 0f, -0.5f);
            var screw = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            screw.transform.localScale = new Vector3(0.02f, 0.02f, 0.1f);  // a head 2 cm across, 10 cm long, along the line of sight
            var card = new GlowCard(ring: true);
            try
            {
                var shown = new System.Collections.Generic.List<Renderer> { screw.GetComponent<Renderer>() };
                Assert.That(card.PlaceRing(eye, shown, out Vector3 position, out float inner, out float perPixel), Is.True);
                float across = Mathf.Sqrt(2f) * 0.01f, front = 0.45f, at = front - across;
                Assert.That(Vector3.Distance(position, new Vector3(0f, 0f, at - 0.5f)), Is.LessThan(1e-4f),
                            "an outline's radius before its front: what it is mounted in hides none of it");
                Assert.That(inner, Is.EqualTo(across * at / front).Within(1e-5f), "its outline across the line of sight (its box's, not its length), as seen there");
                Assert.That(perPixel, Is.EqualTo(2f * Mathf.Tan(30f * Mathf.Deg2Rad) * at / 200f).Within(1e-6f), "a pixel's width there");

                screw.transform.localScale = new Vector3(0.4f, 0.4f, 0.1f);  // a large part: a plate 40 cm across
                Assert.That(card.PlaceRing(eye, shown, out _, out float large, out _), Is.True);
                Assert.That(large, Is.GreaterThan(inner * 10f), "measured again as it grows");
                Assert.That(GlowCard.Disc(0f), Is.EqualTo(1f), "an indicator's card, lit to its middle");
            }
            finally
            {
                card.Dispose();
            }
        }

        // Walked: a ring reads well round a small or mid-size part (a screw, a solenoid in its rack), and none at all round a
        // door that fills the view, as it lies past the frame. One rule by the ring's reach on screen: the ring alone while it
        // is at most two fifths of the way from the view's middle to its nearest edge, the outline alone from three fifths,
        // a crossfade between (half way over as the ring is half the view across), so no part flickers between the two.
        // The course's door-open LED (walked 2026-11-28): a ring hugging a light a few millimeters across sat on it and read
        // as the light's own glow. A ring stands at least as wide as its least diameter, never inside the part's outline.
        [Test]
        public void A_ring_stands_at_least_its_least_diameter_across_and_never_inside_its_parts_outline()
        {
            Assert.That(Highlight.RingInner(0.002f, 0f), Is.EqualTo(0.002f), "none set: it hugs the part");
            Assert.That(Highlight.RingInner(0.002f, 0.05f), Is.EqualTo(0.025f).Within(1e-6f), "a small part: a gap round it");
            Assert.That(Highlight.RingInner(0.1f, 0.05f), Is.EqualTo(0.1f), "a part wider than it: round the part");
        }

        [Test]
        public void A_mark_gives_way_from_its_ring_to_an_outline_as_its_ring_outgrows_the_view()
        {
            const float view = 1200f;  // a view's smaller side, in pixels
            Assert.That(Highlight.OutlineShare(4f, view), Is.EqualTo(0f), "a screw a few pixels across: its halo");
            Assert.That(Highlight.OutlineShare(190f, view), Is.EqualTo(0f), "a solenoid in its rack, as walked: its ring");
            Assert.That(Highlight.OutlineShare(1000f, view), Is.EqualTo(1f), "a door filling the view: its outline");
            float half = view / 4f - Highlight.RingGapPixels - Highlight.RingPixels;  // a ring half the view across
            Assert.That(Highlight.OutlineShare(half, view), Is.EqualTo(0.5f).Within(1e-3f), "half way over as its ring is half the view across");
            float last = 0f;
            for (float radius = 0f; radius <= view; radius += 2f)
            {
                float share = Highlight.OutlineShare(radius, view);
                Assert.That(share, Is.GreaterThanOrEqualTo(last), "never back to the ring as the part grows");
                last = share;
            }
            Assert.That(Highlight.OutlineShare(view, 0f), Is.EqualTo(0f), "a camera with no pixels: the ring, measured in the world");
        }

        // scripts-a6's frame review (2026-11-28): a step's highlight was there in one frame and gone in the next. With an ease (a
        // cue's), it fades in as it is switched on and, asked to go, out before it is off: its glow to nothing added (the part's
        // own look), its mark with it, over the pulse; told to stay, back in from where it was. None by default (a delivery's
        // own highlight); none where nothing moves it on (outside Play Mode).
        [Test]
        public void With_an_ease_it_fades_in_as_it_is_switched_on_and_out_before_it_goes()
        {
            var highlight = _stage.Node("Part").AddComponent<Highlight>();
            highlight.intensity = 1f;
            Assert.That(highlight.ease, Is.Zero, "none by default: a delivery's own highlight comes and goes as keyed");
            Assert.That(highlight.PresenceAt(0f), Is.EqualTo(1f));
            System.Func<bool> eases = Contracts.Switching.Eases;
            Contracts.Switching.Eases = () => true;  // frames moved on, as Play Mode does
            try
            {
                highlight.ease = Slow;
                highlight.ComeIn();  // what switching it on does
                float now = Time.realtimeSinceStartup;  // its clock outside Play Mode
                Assert.That(highlight.PresenceAt(now), Is.LessThan(0.05f), "nothing yet as it comes on");
                Assert.That(highlight.Glow.maxColorComponent, Is.LessThan(0.05f), "its glow too: nothing added, not its dim color");
                Assert.That(highlight.PresenceAt(now + 0.5f * Slow), Is.EqualTo(0.5f).Within(0.05f), "half way, eased");
                Assert.That(highlight.PresenceAt(now + 1.5f * Slow), Is.EqualTo(1f), "whole once it has come in");

                highlight.ease = 0f;
                highlight.ComeIn();  // whole: on long since
                highlight.ease = Slow;
                Assert.That(highlight.EaseOff(), Is.True, "asked to go: it eases out");
                now = Time.realtimeSinceStartup;
                Assert.That(highlight.GoneAt(now + 1.5f * Slow), Is.True, "gone by its ease: what switches it off");
                Assert.That(highlight.GoneAt(now + 0.05f * Slow), Is.False);
                highlight.Stay();
                Assert.That(highlight.GoneAt(now + 5f * Slow), Is.False, "told to stay: never gone");

                highlight.ease = 0f;
                Assert.That(highlight.EaseOff(), Is.False, "no ease: off at once");
                highlight.ease = Slow;
                Contracts.Switching.Eases = () => false;
                Assert.That(highlight.EaseOff(), Is.False, "nothing to move it on (Edit Mode): off at once");
                highlight.ComeIn();
                Assert.That(highlight.PresenceAt(Time.realtimeSinceStartup), Is.EqualTo(1f), "and whole as it comes on");
            }
            finally
            {
                Contracts.Switching.Eases = eases;
            }
        }

        // Walked on a course: a door about 0.6 m from the eyes filled the view, and its ring, round its bounds, lay outside the
        // frame, so nothing told the user which door to select. Whatever its size and however it is seen, a highlight that is
        // on draws inside the view while its part is in it, and never a tint over the part's face.
        [Test]
        public void A_highlight_that_is_on_draws_inside_the_view_whenever_its_part_is_in_it()
        {
            const int size = 128, deep = 10;  // a frame's side, and how far in from its edge the frame's own band never reaches
            Camera eye = _stage.Eye(size, size);
            var node = _stage.Node("Part");
            var highlight = node.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            var part = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            part.transform.SetParent(node.transform, false);
            part.GetComponent<Renderer>().sharedMaterial = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            var door = new Vector3(0.9f, 2f, 0.05f);
            var cases = new (string name, Vector3 at, Vector3 scale, float turn)[]
            {
                ("a screw 2 cm across, 1 m off", new Vector3(0f, 0f, 1f), new Vector3(0.02f, 0.02f, 0.05f), 0f),
                ("a part 20 cm across, 1 m off", new Vector3(0f, 0f, 1f), new Vector3(0.2f, 0.2f, 0.2f), 30f),
                ("a door filling the view from 0.6 m", new Vector3(0f, 0f, 0.625f), door, 0f),
                ("that door with its edge in view", new Vector3(0.35f, 0f, 0.625f), door, 0f),
                ("a door edge-on, 1 m off", new Vector3(0f, 0f, 1f), door, 90f),
                ("a door at an angle, 1.5 m off", new Vector3(0.2f, 0f, 1.5f), door, 50f),
            };
            // Whatever shape its author asks for: a ring that would lie wholly past the frame gives way to the outline.
            foreach (MarkShape shape in new[] { MarkShape.Auto, MarkShape.Ring, MarkShape.Outline })
                foreach (var (name, at, scale, turn) in cases)
                {
                    highlight.shape = shape;
                    node.transform.position = at;
                    node.transform.rotation = Quaternion.Euler(0f, turn, 0f);
                    part.transform.localScale = scale;
                    Color32[] plain = _stage.Frame(eye), marked;
                    CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
                    try
                    {
                        marked = _stage.Frame(eye);
                    }
                    finally
                    {
                        CameraDrawing.Starting -= highlight.DrawFor;
                    }
                    int drawn = 0, inside = 0;
                    for (int i = 0; i < plain.Length; i++)
                    {
                        // Its green, over whatever is there, as is: a mark drawn white (the Built-in ring's was) is no mark of it.
                        if (marked[i].g - plain[i].g < 40 || marked[i].r - plain[i].r > 20 || marked[i].b - plain[i].b > 20) continue;
                        drawn++;
                        int x = i % size, y = i / size;
                        if (Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) >= deep) inside++;
                    }
                    Assert.That(drawn, Is.GreaterThan(0), $"{name}, {shape}: marked inside the view");
                    if (name.StartsWith("a door filling", System.StringComparison.Ordinal))
                        Assert.That(inside, Is.EqualTo(0), $"{name}, {shape}: marked at the frame it overflows, never tinted over its face");
                }
        }

        // Asked for after a walk: rings were over-used; most parts want the glow on their own surfaces (no halo), a small one a
        // ring (a nut, a button), a region an outline (a button panel). So a mark's shape is its author's: a ring at any size,
        // an outline at any size, or by its size on screen (Auto, as before). Up from the part's middle on screen, an outline
        // hugs its top edge and a ring passes further out, round its outline across the line of sight.
        [Test]
        public void A_marks_shape_is_its_authors_a_ring_or_an_outline_at_any_size_or_by_size()
        {
            const int size = 160;
            Camera eye = _stage.Eye(size, size);
            var node = _stage.Node("Part");
            var highlight = node.AddComponent<Highlight>();
            Assert.That(highlight.shape, Is.EqualTo(MarkShape.Auto), "by size by default, as before");
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            var part = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            part.transform.SetParent(node.transform, false);
            part.GetComponent<Renderer>().sharedMaterial = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
            try
            {
                foreach (var (name, at, scale, auto) in new[]
                         {
                             ("small, a part 15 cm across 1 m off", new Vector3(0f, 0f, 1f), new Vector3(0.15f, 0.15f, 0.15f), MarkShape.Ring),
                             ("large, a panel 1 m long 1.2 m off", new Vector3(0f, 0f, 1.2f), new Vector3(1f, 0.2f, 0.05f), MarkShape.Outline),
                         })
                {
                    node.transform.position = at;
                    part.transform.localScale = scale;
                    float top = eye.WorldToScreenPoint(at + new Vector3(0f, scale.y / 2f, -scale.z / 2f)).y;
                    foreach (MarkShape shape in new[] { MarkShape.Auto, MarkShape.Ring, MarkShape.Outline })
                    {
                        highlight.shape = shape;
                        bool[] marked = MarkedPixels(eye, highlight);
                        int hugging = 0, further = 0;
                        for (int y = Mathf.CeilToInt(top); y < size; y++)
                        {
                            if (!marked[y * size + size / 2]) continue;
                            if (y - top <= 3f) hugging++;
                            else if (y - top > Highlight.OutlinePixels + 3f) further++;
                        }
                        MarkShape drawn = shape == MarkShape.Auto ? auto : shape;
                        Assert.That(hugging > 0, Is.EqualTo(drawn == MarkShape.Outline), $"{name}, {shape}: an outline hugs its edge ({hugging} px)");
                        Assert.That(further > 0, Is.EqualTo(drawn == MarkShape.Ring), $"{name}, {shape}: a ring passes further out ({further} px)");
                    }
                }
            }
            finally
            {
                CameraDrawing.Starting -= highlight.DrawFor;
            }
        }

        // A ring is drawn where any of its band is in view; one that would lie wholly past the frame (round a part filling it)
        // or off it gives way to the outline, so a mark that is on always draws in view.
        [Test]
        public void A_ring_is_in_view_where_any_of_its_band_is()
        {
            Assert.That(Highlight.RingInView(new Vector2(50f, 50f), 10f, 20f, 100f, 100f), Is.True, "round the view's middle");
            Assert.That(Highlight.RingInView(new Vector2(50f, 50f), 80f, 90f, 100f, 100f), Is.False, "round a part filling the view: past its corners");
            Assert.That(Highlight.RingInView(new Vector2(150f, 50f), 40f, 60f, 100f, 100f), Is.True, "round a point off it, its band crossing its edge");
            Assert.That(Highlight.RingInView(new Vector2(200f, 50f), 40f, 60f, 100f, 100f), Is.False, "wholly off it");
        }

        // Walked on a course: a door made of many parts (its leaf imported without Read/Write, two small skinned plugs, fifteen
        // fittings, a child under a Fade at rest, lights an Emission Track drives) filled the left of the view and showed
        // nothing: one skinned child sent the whole part back to its ring, round its bounds and out of the frame. Whatever
        // its renderers are (unreadable, skinned), a large part is outlined; a cue under it, exempt from its effects, is no part
        // of it.
        [Test]
        public void A_large_part_of_any_renderers_is_outlined_and_a_cue_under_it_is_no_part_of_it()
        {
            const int size = 128;
            Camera eye = _stage.Eye(size, size);
            Mesh cube = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            Material steel = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            var door = _stage.Node("Door");
            door.AddComponent<Animator>();
            var highlight = door.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            MeshRenderer Part(string name, Transform under, Vector3 at, Vector3 scale, Mesh mesh, Material material)
            {
                MeshRenderer made = _stage.Renderer(name, under, material);
                made.GetComponent<MeshFilter>().sharedMesh = mesh;
                made.transform.localPosition = at;
                made.transform.localScale = scale;
                return made;
            }
            Mesh sealedLeaf = _stage.Made(Object.Instantiate(cube));
            sealedLeaf.UploadMeshData(true);  // as a mesh imported without Read/Write
            Assume.That(sealedLeaf.isReadable, Is.False);
            MeshRenderer sealedPart = Part("Leaf", door.transform, Vector3.zero, new Vector3(0.63f, 1.84f, 0.09f), sealedLeaf, steel);
            var fittings = _stage.Node("Fittings", door.transform);
            fittings.AddComponent<Fade>();  // at rest
            for (int i = 0; i < 15; i++)
                Part("Fitting" + i, fittings.transform, new Vector3(-0.2f + 0.1f * (i % 5), -0.4f + 0.2f * (i / 5), -0.06f), Vector3.one * 0.04f, cube, steel);
            for (int i = 0; i < 2; i++)
            {
                var plug = _stage.Node("Plug" + i, door.transform);
                plug.transform.localPosition = new Vector3(0.2f, 0.3f - 0.15f * i, -0.07f);
                plug.transform.localScale = new Vector3(0.04f, 0.11f, 0.04f);
                var skinned = plug.AddComponent<SkinnedMeshRenderer>();
                skinned.sharedMesh = cube;
                skinned.sharedMaterial = steel;
                skinned.localBounds = cube.bounds;
            }
            Material lens = _stage.Lit("lens_led", new LitSurface { emission = Color.white });
            Part("Lens", door.transform, new Vector3(-0.2f, 0.6f, -0.05f), Vector3.one * 0.02f, cube, lens);
            var track = _stage.Node("lens_led", door.transform).AddComponent<EmissionTrack>();
            track.material = lens;
            track.states.Add(new EmissionState { name = "green", tint = new Color(0f, 1f, 0f), weight = 1f });
            var arrow = _stage.Node("Arrow", door.transform);  // a cue the kit puts under the part, exempt from its effects
            arrow.AddComponent<EffectExempt>();
            arrow.transform.localPosition = new Vector3(0.45f, 0f, -0.1f);
            Part("Shaft", arrow.transform, Vector3.zero, new Vector3(0.06f, 0.06f, 0.06f), cube, steel);
            door.transform.position = new Vector3(-0.2f, 0f, 0.645f);  // its face 0.6 m off, filling the left of the view
            track.ShowGlow();
            track.SetState("green");
            track.Apply();
            CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
            try
            {
                // Its face on screen, well in from its edges and the frame's: a mark there would be a tint, or a ring round
                // a part measured as a point.
                Rect seen = OnScreen(eye, sealedPart.bounds, 0f);
                float deep = Highlight.OutlinePixels + 4f;
                Rect face = Rect.MinMaxRect(Mathf.Max(seen.xMin, 0f) + deep, Mathf.Max(seen.yMin, 0f) + deep,
                                            Mathf.Min(seen.xMax, size) - deep, Mathf.Min(seen.yMax, size) - deep);
                Rect edge = Rect.MinMaxRect(seen.xMax, 0f, seen.xMax + Highlight.OutlinePixels + 2f, size);
                Assert.That(Marked(eye, highlight, edge), Is.GreaterThan(0), "unreadable, skinned, many: outlined along its edge in view");
                Assert.That(Marked(eye, highlight, face), Is.EqualTo(0), "and nothing over its face");
                Rect cue = OnScreen(eye, arrow.GetComponentInChildren<Renderer>().bounds, 3f);
                Assert.That(Marked(eye, highlight, cue), Is.EqualTo(0), "the cue under it neither outlined nor counted");

                foreach (Renderer each in door.GetComponentsInChildren<Renderer>()) each.gameObject.SetActive(false);
                var leaf = _stage.Node("Skinned leaf", door.transform);  // statically batched: HighlightPlayModeTests (it combines in Play Mode)
                leaf.transform.localScale = new Vector3(0.63f, 1.84f, 0.09f);
                var skinnedLeaf = leaf.AddComponent<SkinnedMeshRenderer>();
                skinnedLeaf.sharedMesh = cube;
                skinnedLeaf.sharedMaterial = steel;
                skinnedLeaf.localBounds = cube.bounds;
                Assert.That(Marked(eye, highlight, edge), Is.GreaterThan(0), "skinned alone: outlined along its edge in view");
                Assert.That(Marked(eye, highlight, face), Is.EqualTo(0), "and nothing over its face");
            }
            finally
            {
                CameraDrawing.Starting -= highlight.DrawFor;
                track.HideGlow();
            }
        }

        // Walked: with every renderer outlined round a box, the course's door showed a short blob by its hardware (closed)
        // and a short line across its leaf (open): a small skinned plug's or unreadable fitting's box poking past the part's
        // own outline. Then, with the pieces measured by their bounds' diagonals, a U through the leaf's opening: a tall thin
        // baffle inside the door, as long as the leaf and taken for its silhouette. Measured since, with such pieces left
        // unoutlined: one standing past the part's edge broke its outline across its own rows. A piece outlined only
        // approximately that is no silhouette of the part is outlined round what it draws, as a readable one is: a small
        // skinned plug (its bounds three times its size, as a rig's are) or an unreadable fitting standing past the leaf's
        // edge carries the outline round it; one mid-face, and a long thin baffle seen through the leaf's opening, add
        // nothing; and no mark of theirs lies inside the part, or further from what they draw than an outline reaches.
        [Test]
        public void A_piece_outlined_only_approximately_is_outlined_round_what_it_draws_never_inside_the_part()
        {
            const int size = 128;
            Camera eye = _stage.Eye(size, size);
            eye.allowMSAA = false;  // which pixels each covers: multisampled, an edge's pixel is both
            Mesh cube = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            // Unlit, so what of a frame each covers shows against black.
            Material steel = _stage.Lit("Steel", new LitSurface { unlit = true, baseColor = new Color(0.5f, 0.5f, 0.5f, 1f) });
            var door = _stage.Node("Door");
            var highlight = door.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            Mesh sealedCube = _stage.Made(Object.Instantiate(cube));
            sealedCube.UploadMeshData(true);  // as a mesh imported without Read/Write
            // The leaf: a frame round an opening (0.4 by 1.2 m), one unreadable mesh.
            CombineInstance Bar(Vector3 middle, Vector3 extent) => new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(middle, Quaternion.identity, extent) };
            Mesh frame = _stage.Made(new Mesh { name = "Leaf" });
            frame.CombineMeshes(new[]
            {
                Bar(new Vector3(-0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)), Bar(new Vector3(0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)),
                Bar(new Vector3(0f, 0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)), Bar(new Vector3(0f, -0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)),
            }, true, true);
            Bounds slab = frame.bounds;
            frame.UploadMeshData(true);
            MeshRenderer leaf = _stage.Renderer("Leaf", door.transform, steel);
            leaf.GetComponent<MeshFilter>().sharedMesh = frame;
            var pieces = _stage.Node("Pieces", door.transform);
            var baffle = _stage.Node("Baffle", pieces.transform);  // inside the door, seen through its opening
            baffle.transform.localPosition = new Vector3(0.05f, 0f, 0.03f);
            baffle.transform.localScale = new Vector3(0.12f, 1.69f, 0.02f);
            baffle.AddComponent<MeshFilter>().sharedMesh = sealedCube;
            baffle.AddComponent<MeshRenderer>().sharedMaterial = steel;
            // At the leaf's edge, poking past it, and mid-face; skinned and unreadable.
            var at = new[] { new Vector3(0.315f, 0.5f, -0.06f), new Vector3(0f, 0f, -0.07f), new Vector3(0.32f, -0.3f, -0.05f), new Vector3(-0.1f, 0.3f, -0.06f) };
            for (int i = 0; i < at.Length; i++)
            {
                var piece = _stage.Node("Piece" + i, pieces.transform);
                piece.transform.localPosition = at[i];
                piece.transform.localScale = new Vector3(0.05f, 0.11f, 0.05f);
                if (i % 2 == 0)
                {
                    var skinned = piece.AddComponent<SkinnedMeshRenderer>();
                    skinned.sharedMesh = cube;
                    skinned.sharedMaterial = steel;
                    skinned.localBounds = new Bounds(cube.bounds.center, 3f * cube.bounds.size);
                }
                else
                {
                    piece.AddComponent<MeshFilter>().sharedMesh = sealedCube;
                    piece.AddComponent<MeshRenderer>().sharedMaterial = steel;
                }
            }
            // The leaf's box, the region the package knows its unreadable leaf by (as it masks it): the part's inside with it.
            GameObject region = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            region.GetComponent<Renderer>().sharedMaterial = steel;
            region.SetActive(false);
            int reach = Mathf.CeilToInt(Highlight.OutlinePixels * Mathf.Sqrt(3f)) + 1;  // a box's corner's miter, the furthest
            // Closed, a plug stands past the leaf's edge in view; open at that angle, every piece lies within the leaf's box.
            foreach (var (name, position, turn, past) in new[] { ("closed, filling the left of the view", new Vector3(-0.2f, 0f, 0.645f), 0f, true),
                                                                 ("open, seen at an angle", new Vector3(0.05f, 0f, 1.2f), 70f, false) })
            {
                door.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, turn, 0f));
                region.transform.SetPositionAndRotation(leaf.transform.TransformPoint(slab.center), leaf.transform.rotation);
                region.transform.localScale = Vector3.Scale(slab.size, leaf.transform.lossyScale);
                // What of the frame the part draws, what its pieces draw alone, and what its leaf's box covers, each against none.
                pieces.SetActive(true);
                Color32[] whole = _stage.Frame(eye);
                leaf.gameObject.SetActive(false);
                Color32[] alone = _stage.Frame(eye);
                pieces.SetActive(false);
                Color32[] neither = _stage.Frame(eye);
                region.SetActive(true);
                Color32[] boxed = _stage.Frame(eye);
                region.SetActive(false);
                leaf.gameObject.SetActive(true);
                bool[] part = Changed(whole, neither), drawn = Changed(alone, neither), box = Changed(boxed, neither);
                for (int i = 0; i < part.Length; i++) part[i] |= box[i];
                bool[] with, without;
                CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
                try
                {
                    pieces.SetActive(true);
                    with = MarkedPixels(eye, highlight);
                    pieces.SetActive(false);
                    without = MarkedPixels(eye, highlight);
                }
                finally
                {
                    CameraDrawing.Starting -= highlight.DrawFor;
                }
                int marked = 0, added = 0, inside = 0, far = 0, edge = 0, outlined = 0;
                for (int i = 0; i < with.Length; i++)
                {
                    int x = i % size, y = i / size;
                    if (without[i]) marked++;
                    if (with[i] && !without[i])  // a mark they add (one they stand before and hide is theirs to hide)
                    {
                        added++;
                        // Inside the part: over what it draws or its leaf's box, but for the band along the frame's edge,
                        // which marks the part's own face where it runs past the frame.
                        bool band = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) <= Highlight.OutlinePixels;
                        if (part[i] && !band) inside++;
                        if (!Within(drawn, size, x, y, reach)) far++;
                    }
                    // A pixel of a piece's own outer edge (beside what is outside the part), counted on each side the outside
                    // lies: outlined where half an outline's width at least is marked out from it that way.
                    if (!drawn[i]) continue;
                    for (int s = 0; s < Sides.Length; s++)
                    {
                        int dx = Sides[s].dx, dy = Sides[s].dy, nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= size || ny >= size || part[ny * size + nx]) continue;
                        int fx = x + dx * reach, fy = y + dy * reach;
                        if (fx < 0 || fy < 0 || fx >= size || fy >= size) continue;  // its outline there the frame's to cut
                        edge++;
                        if (Out(with, size, x, y, dx, dy, reach) >= Highlight.OutlinePixels / 2f) outlined++;
                    }
                }
                string tally = $"{name}: the leaf alone marked {marked}; its pieces add {added}, inside the part {inside}, " +
                               $"further than {reach} px from what they draw {far}; their own outer edge outlined {outlined} of {edge}";
                Assert.That(marked, Is.GreaterThan(0), "the leaf outlined; " + tally);
                Assert.That(inside, Is.LessThanOrEqualTo(2), "no mark of theirs inside the part; " + tally);
                Assert.That(far, Is.EqualTo(0), "none further from what they draw than an outline reaches; " + tally);
                if (!past)
                {
                    Assert.That(edge, Is.EqualTo(0), "premise: no piece past the leaf's box in view; " + tally);
                    Assert.That(added, Is.LessThanOrEqualTo(2), "the pieces on it and in it add no mark of their own; " + tally);
                    continue;
                }
                Assert.That(edge, Is.GreaterThan(10), "premise: a piece stands past the leaf's edge in view; " + tally);
                Assert.That(outlined, Is.GreaterThanOrEqualTo(0.9f * edge), "each outlined round what it draws, where it stands past the part; " + tally);
            }
        }

        // The user (2026-11-28, relayed by scripts-a6): "the highlight rings now look odd. like we are trying to be too fancy
        // with them". A ring was a band of glow, bright just past the part and fading out over up to 14 pixels, lined inside
        // with a dark line: each screw a fuzzy blue doughnut with a dark hole. A ring is plain: one even band of its color,
        // RingPixels wide at any size, RingGapPixels off the part's outline, and nothing past it.
        [Test]
        public void A_ring_is_one_even_band_of_its_color_a_gap_off_its_part_and_nothing_past_it()
        {
            const int size = 160;
            Camera eye = _stage.Eye(size, size);
            eye.backgroundColor = new Color(0.8f, 0.8f, 0.8f);
            var node = _stage.Node("Part");
            var highlight = node.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            var part = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            part.transform.SetParent(node.transform, false);
            part.GetComponent<Renderer>().sharedMaterial = _stage.Lit("Light", new LitSurface { unlit = true, baseColor = new Color(0.75f, 0.75f, 0.75f, 1f) });
            var shown = new System.Collections.Generic.List<Renderer> { part.GetComponent<Renderer>() };
            var card = new GlowCard(ring: true);
            try
            {
                foreach (var (name, at, across) in new[] { ("a small part, 1 m off", new Vector3(0f, 0f, 1f), 0.06f),
                                                           ("a mid-size part, 1.2 m off", new Vector3(0f, 0f, 1.2f), 0.2f) })
                {
                    node.transform.position = at;
                    part.transform.localScale = Vector3.one * across;
                    Assert.That(card.PlaceRing(eye, shown, out Vector3 position, out float inner, out float perPixel), Is.True);
                    Vector3 center = eye.WorldToScreenPoint(position);
                    float from = inner / perPixel + Highlight.RingGapPixels, to = from + Highlight.RingPixels;
                    Assume.That(Highlight.OutlineShare(inner / perPixel, size), Is.EqualTo(0f), "premise: a ring, no outline");
                    Color32[] plain = _stage.Frame(eye);
                    CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
                    Color32[] ringed;
                    try
                    {
                        ringed = _stage.Frame(eye);
                    }
                    finally
                    {
                        CameraDrawing.Starting -= highlight.DrawFor;
                    }
                    int band = 0, even = 0, gap = 0, gapPlain = 0, past = 0, pastPlain = 0;
                    for (int i = 0; i < plain.Length; i++)
                    {
                        float d = Vector2.Distance(new Vector2(i % size + 0.5f, i / size + 0.5f), center);
                        Color32 c = ringed[i];
                        if (d > from + 1f && d < to - 1f)
                        {
                            band++;
                            if (c.g > 230 && c.r < 30 && c.b < 30) even++;
                        }
                        else if (d > inner / perPixel + 0.5f && d < from - 1f)
                        {
                            gap++;
                            if (Same(c, plain[i])) gapPlain++;
                        }
                        else if (d > to + 1f && d < to + 8f)
                        {
                            past++;
                            if (Same(c, plain[i])) pastPlain++;
                        }
                    }
                    Assert.That(band, Is.GreaterThan(0), name + ": premise, pixels across the band");
                    Assert.That(even, Is.EqualTo(band), name + ": every pixel across it its color, as opaque as the ring");
                    Assert.That(gapPlain, Is.EqualTo(gap), name + ": the gap off the part left as it was");
                    Assert.That(past, Is.GreaterThan(0), name + ": premise, pixels past it");
                    Assert.That(pastPlain, Is.EqualTo(past), name + ": no glow past it");
                }
            }
            finally
            {
                card.Dispose();
            }
        }

        static bool Same(Color32 c, Color32 was) => Mathf.Abs(c.r - was.r) + Mathf.Abs(c.g - was.g) + Mathf.Abs(c.b - was.b) <= 6;

        // Asked for (2026-11-28): a dark line along the ring's inner edge, setting it off whatever is behind it as an arrow's
        // dark outline does. Off by default since the user found the ring too fancy; on, it lines the ring just inside its
        // band, a constant few pixels wide, whatever the part's size; off, nothing dark is drawn there.
        [Test]
        public void A_rings_dark_edge_is_off_by_default_and_asked_for_lines_the_ring_just_inside_at_any_size()
        {
            const int size = 160;
            Camera eye = _stage.Eye(size, size);
            eye.backgroundColor = new Color(0.8f, 0.8f, 0.8f);  // light, so a dark line shows against it
            var node = _stage.Node("Part");
            var highlight = node.AddComponent<Highlight>();
            Assert.That(highlight.ringEdge, Is.False, "off by default: a plain ring");
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            var part = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            part.transform.SetParent(node.transform, false);
            part.GetComponent<Renderer>().sharedMaterial = _stage.Lit("Light", new LitSurface { unlit = true, baseColor = new Color(0.75f, 0.75f, 0.75f, 1f) });
            var shown = new System.Collections.Generic.List<Renderer> { part.GetComponent<Renderer>() };
            var card = new GlowCard(ring: true);
            try
            {
                foreach (var (name, at, across) in new[] { ("a small part, 1 m off", new Vector3(0f, 0f, 1f), 0.06f),
                                                           ("a mid-size part, 1.2 m off", new Vector3(0f, 0f, 1.2f), 0.2f) })
                {
                    node.transform.position = at;
                    part.transform.localScale = Vector3.one * across;
                    Assert.That(card.PlaceRing(eye, shown, out Vector3 position, out float inner, out float perPixel), Is.True);
                    Vector3 center = eye.WorldToScreenPoint(position);
                    float innerPixels = inner / perPixel + Highlight.RingGapPixels;  // where its band starts
                    Assume.That(Highlight.OutlineShare(inner / perPixel, size), Is.EqualTo(0f), "premise: a ring, no outline");
                    Color32[] plain = _stage.Frame(eye);
                    CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
                    Color32[] off, on;
                    try
                    {
                        highlight.ringEdge = false;
                        off = _stage.Frame(eye);
                        highlight.ringEdge = true;
                        on = _stage.Frame(eye);
                    }
                    finally
                    {
                        CameraDrawing.Starting -= highlight.DrawFor;
                    }
                    // Just inside the ring's inner radius, its line's middle (its line two pixels wide, each side smoothed over one).
                    int there = 0, darkOn = 0, darkOff = 0;
                    for (int i = 0; i < plain.Length; i++)
                    {
                        float d = Vector2.Distance(new Vector2(i % size + 0.5f, i / size + 0.5f), center);
                        if (d < innerPixels - Highlight.RingEdgePixels + 0.5f || d > innerPixels - 0.5f) continue;
                        there++;
                        if (Dark(on[i], plain[i])) darkOn++;
                        if (Dark(off[i], plain[i])) darkOff++;
                    }
                    Assert.That(there, Is.GreaterThan(0), name + ": premise, pixels just inside the ring");
                    Assert.That(darkOff, Is.EqualTo(0), name + ": off, nothing dark there");
                    Assert.That(darkOn, Is.GreaterThanOrEqualTo(there * 3 / 4), name + ": on, a dark line all round just inside the ring");
                }
            }
            finally
            {
                card.Dispose();
            }
        }

        // Near black, where it was light.
        static bool Dark(Color32 c, Color32 was) => Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 80 && (was.r + was.g + was.b) - (c.r + c.g + c.b) > 180;

        // Walked: a thin line along one locker bin's front edge, inside the course's door (its leaf one unreadable mesh, its
        // bins modeled in it, openings between them). Measured: a piece's outline runs into the part's openings, where
        // nothing of the part was masked: the leaf was masked by its triangles, though outlined round its box. The mark is
        // the outline of the part's outer silhouette: nothing inside it from its own pieces, through an opening or a glass
        // window, closed or open, and nothing across another object standing before the part.
        [Test]
        public void Its_own_pieces_mark_nothing_inside_its_outline_and_nothing_crosses_what_stands_before_it()
        {
            const int size = 128;
            Camera eye = _stage.Eye(size, size);
            Mesh cube = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<MeshFilter>().sharedMesh;
            Material steel = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            Material glass = _stage.Lit("Glass", new LitSurface { baseColor = new Color(0.6f, 0.7f, 0.8f, 0.3f), alpha = LitAlpha.Blend });
            var door = _stage.Node("Door");
            var highlight = door.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            CombineInstance Bar(Mesh mesh, Vector3 middle, Vector3 extent) => new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(middle, Quaternion.identity, extent) };
            // A leaf framing an opening (0.4 by 1.2 m); and the same frame with a glass pane in its opening, a second submesh.
            Mesh frame = _stage.Made(new Mesh { name = "Frame" });
            frame.CombineMeshes(new[]
            {
                Bar(cube, new Vector3(-0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)), Bar(cube, new Vector3(0.2575f, 0f, 0f), new Vector3(0.115f, 1.84f, 0.09f)),
                Bar(cube, new Vector3(0f, 0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)), Bar(cube, new Vector3(0f, -0.76f, 0f), new Vector3(0.4f, 0.32f, 0.09f)),
            }, true, true);
            Mesh glazed = _stage.Made(new Mesh { name = "Glazed" });
            glazed.CombineMeshes(new[] { Bar(frame, Vector3.zero, Vector3.one), Bar(cube, new Vector3(0f, 0f, -0.035f), new Vector3(0.4f, 1.2f, 0.005f)) }, false, true);
            Mesh openSealed = _stage.Made(Object.Instantiate(frame));
            openSealed.UploadMeshData(true);  // as imported without Read/Write
            Mesh glazedSealed = _stage.Made(Object.Instantiate(glazed));
            glazedSealed.UploadMeshData(true);
            MeshRenderer leaf = _stage.Renderer("Leaf", door.transform, steel, glass);
            var cases = new (string name, Mesh leaf, Vector3 piece, bool under)[]
            {
                // Each in the view, clear of its edges (there the frame's band marks what of the part runs past it).
                ("a bin front across its opening", openSealed, new Vector3(0.05f, 0.15f, -0.075f), true),
                ("a bin front across a readable leaf's opening", frame, new Vector3(0.05f, 0.15f, -0.075f), true),
                ("a bin floor behind its glass window", glazedSealed, new Vector3(0.05f, 0.15f, 0f), true),
                ("a bin floor behind a readable leaf's glass window", glazed, new Vector3(0.05f, 0.15f, 0f), true),
                ("a bar standing before it, no part of it", frame, new Vector3(0.05f, 0.15f, -0.075f), false),
            };
            CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
            try
            {
                foreach (var (name, mesh, piece, under) in cases)
                    foreach (var (view, position, turn) in new[] { ("closed", new Vector3(-0.2f, 0f, 0.645f), 0f), ("open", new Vector3(0.05f, 0f, 1.2f), 70f) })
                    {
                        leaf.GetComponent<MeshFilter>().sharedMesh = mesh;
                        door.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, turn, 0f));
                        MeshRenderer bin = _stage.Renderer("Bin", under ? door.transform : null, steel);
                        bin.GetComponent<MeshFilter>().sharedMesh = cube;  // readable: outlined exactly
                        bin.transform.SetPositionAndRotation(door.transform.TransformPoint(piece), door.transform.rotation);
                        bin.transform.localScale = new Vector3(0.15f, 0.02f, 0.06f);
                        bool[] with = MarkedPixels(eye, highlight);
                        bin.gameObject.SetActive(false);
                        bool[] without = MarkedPixels(eye, highlight);
                        int added = 0;
                        for (int i = 0; i < with.Length; i++)
                            if (with[i] && !without[i]) added++;
                        Assert.That(added, Is.LessThanOrEqualTo(2), $"{name}, {view}: no mark of its own inside the part's outline or across it");
                    }
            }
            finally
            {
                CameraDrawing.Starting -= highlight.DrawFor;
            }
        }

        // Walked on courses, each fix by the next walk: a door with one skinned piece showed nothing (sent to its ring);
        // small pieces outlined round boxes drew strays; a thin baffle passed for the leaf; a line ran inside the door through
        // its openings; then, every piece masking the box it is outlined round, an open leaf seen at an angle lost its long
        // sides' outline under a column of solenoids along one edge, whose boxes reach past the leaf's silhouette; then, each
        // piece masking what it draws, the leaf still lost both long sides: outlined round its triangles, it masked its own
        // box, which its own mesh's pocket and handle push past them at an angle. One door holding every case
        // (SyntheticDoor), closed, open at about 90 degrees to the eye, nearly edge-on and at an angle: its outer silhouette
        // outlined along all its visible length, no mark inside it, none across the bar standing before it. And its leaf
        // outlined round its box, which bins modeled in it carry well past its slab, stood off its edge: its convex hull is
        // its silhouette, though its mesh cannot be read.
        [TestCase("closed", 0f, 0f, 2f, 0.07f)]
        [TestCase("open at about 90 degrees to the eye", 78f, 0.55f, 2.3f, 0.07f)]
        [TestCase("open nearly edge-on", 86f, 0.7f, 2.6f, 0.07f)]
        [TestCase("open at an angle", 55f, 0f, 2f, 0.07f)]
        [TestCase("open at an angle, its pocket a bin's depth", 55f, 0f, 2f, 0.2f)]
        public void A_doors_outer_silhouette_is_outlined_whole_never_inside_it_nor_across_what_stands_before_it(string view, float turn, float x, float z, float pocket)
        {
            GameObject door = SyntheticDoor(pocket, out Highlight highlight, out GameObject bar, out Mesh hull);
            string failed = Outlines(door, hull, highlight, bar, view, turn, x, z, out string tally);
            Assert.That(failed, Is.Empty, tally);
        }

        // What of door's outer silhouette highlight outlines seen view-wise (turned turn degrees, at x, z), the silhouette as
        // the package measures it (what the door draws, with hull, the convex hull of its leaf, the silhouette piece): its
        // failures (each side's edge outlined along 95% of it at least, no mark inside it, none across bar), empty where
        // none, and its tally.
        string Outlines(GameObject door, Mesh hull, Highlight highlight, GameObject bar, string view, float turn, float x, float z, out string tally)
        {
            const int size = 320;
            Camera eye = _stage.Eye(size, size);
            eye.allowMSAA = false;  // which pixels each covers: multisampled, an edge's pixel is both (the Built-in project's 2x)
            door.transform.SetPositionAndRotation(new Vector3(x, 0f, z), Quaternion.Euler(0f, turn, 0f));
            bar.transform.position = 0.65f * new Vector3(x, 0.25f, z);  // well before the outline's stand
            // What of the frame is the door, all of it (nothing before it), and what is the bar, each against neither; and its
            // leaf's hull, the region its silhouette piece masks.
            Renderer leaf = door.transform.Find("Leaf").GetComponent<Renderer>();
            GameObject region = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            region.GetComponent<MeshFilter>().sharedMesh = hull;
            region.GetComponent<Renderer>().sharedMaterial = leaf.sharedMaterial;
            region.transform.SetPositionAndRotation(leaf.transform.position, leaf.transform.rotation);
            region.SetActive(false);
            bar.SetActive(false);
            Color32[] whole = _stage.Frame(eye);
            door.SetActive(false);
            Color32[] neither = _stage.Frame(eye);
            region.SetActive(true);
            Color32[] hulled = _stage.Frame(eye);
            region.SetActive(false);
            bar.SetActive(true);
            Color32[] before = _stage.Frame(eye);
            door.SetActive(true);
            // Its outer silhouette as the package measures it: what it draws, its leaf's hull with it.
            bool[] part = Changed(whole, neither), occluder = Changed(before, neither), filled = Changed(hulled, neither);
            for (int i = 0; i < part.Length; i++) part[i] |= filled[i];
            bool[] outside = Outside(part, size);
            bool[] marked;
            CameraDrawing.Starting += highlight.DrawFor;  // its OnEnable's, which an Edit Mode test is not sent
            try
            {
                // Its leaf's corners come back from the GPU beside the frames.
                _stage.Frame(eye);
                for (int i = 0; i < 1000 && highlight.OutlineReading; i++)
                {
                    AsyncGPUReadback.WaitAllRequests();
                    Thread.Sleep(5);
                    _stage.Frame(eye);
                }
                Assert.That(highlight.OutlineReading, Is.False, "premise: its leaf's corners are back");
                marked = MarkedPixels(eye, highlight);
            }
            finally
            {
                CameraDrawing.Starting -= highlight.DrawFor;
            }
            int reach = Mathf.CeilToInt(Highlight.OutlinePixels) + 2, inside = 0, across = 0;
            var edge = new int[Sides.Length];
            var outlined = new int[Sides.Length];
            for (int i = 0; i < marked.Length; i++)
            {
                if (marked[i] && !outside[i]) inside++;
                if (marked[i] && occluder[i]) across++;
                int px = i % size, py = i / size;
                // A pixel of its outer edge (beside the outside), counted on each side the outside lies, outlined where half
                // an outline's width at least is marked out from it that way (a sliver left of it is no outline); one by the
                // bar is the bar's to hide.
                if (!part[i] || Within(occluder, size, px, py, reach + 2)) continue;
                for (int s = 0; s < Sides.Length; s++)
                {
                    int dx = Sides[s].dx, dy = Sides[s].dy, nx = px + dx, ny = py + dy;
                    if (nx < 0 || ny < 0 || nx >= size || ny >= size || !outside[ny * size + nx]) continue;
                    edge[s]++;
                    if (Out(marked, size, px, py, dx, dy, reach) >= Highlight.OutlinePixels / 2f) outlined[s]++;
                }
            }
            tally = $"{view}: its outer edge's pixels outlined, by side:";
            for (int s = 0; s < Sides.Length; s++) tally += $" {Sides[s].name} {outlined[s]} of {edge[s]};";
            tally += $" marked inside it {inside}, across the bar {across}";
            Assert.That(edge[0] > 50 && edge[1] > 50, Is.True, "premise: both its long sides in view; " + tally);
            // All of each side, within a twentieth for a pixel's rounding: a fitting standing past its edge carries the
            // outline round it (two plugs on its right, closed, left unoutlined: 93%); the solenoids' boxes, masked whole,
            // left a sliver along 31% of the side they stand by.
            string failed = "";
            for (int s = 0; s < Sides.Length; s++)
                if (edge[s] >= 10 && outlined[s] < 0.95f * edge[s]) failed += $"its {Sides[s].name} side outlined along its visible length; ";
            if (inside > 2) failed += "no mark inside its silhouette, its openings and window included; ";
            if (across > 2) failed += "none across the bar standing before it; ";
            return failed;
        }

        static readonly (int dx, int dy, string name)[] Sides = { (-1, 0, "left"), (1, 0, "right"), (0, -1, "bottom"), (0, 1, "top") };

        // The door every case walked on a course is built into, one of each (door-local meters; its face toward the eye when
        // closed is -z): an unreadable leaf 0.63 by 1.84 m framing an opening above and a glass window below, the glass its
        // second submesh, a pocket standing pocket proud of its inner face and a handle on its outer face modeled in it (so
        // its box reaches past its slab, seen at an angle; hull, its convex hull); across the opening a readable bin front proud of it, behind the glass a readable bin floor; inside
        // it a tall thin unreadable baffle; small skinned and unreadable fittings at its edge and mid-face (a skinned one
        // rigged at a pivot out of view); and along its left
        // edge a column of seven solenoids, each one unreadable mesh: a body 7 cm proud and 10 cm in from the edge, its lead
        // along the face and round the edge, so its box reaches past what it draws. And a bar, no part of it, to stand
        // before it. Each drawn unlit, so what of a frame it covers shows against black.
        GameObject SyntheticDoor(float pocket, out Highlight highlight, out GameObject bar, out Mesh hull)
        {
            GameObject primitive = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));
            primitive.SetActive(false);
            Mesh cube = primitive.GetComponent<MeshFilter>().sharedMesh;
            CombineInstance Bar(float x0, float y0, float z0, float x1, float y1, float z1) => new CombineInstance
            {
                mesh = cube,
                transform = Matrix4x4.TRS(new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2f, Quaternion.identity, new Vector3(x1 - x0, y1 - y0, z1 - z0)),
            };
            Mesh Sealed(string name, bool merge, params CombineInstance[] parts)
            {
                Mesh mesh = _stage.Made(new Mesh { name = name });
                mesh.CombineMeshes(parts, merge, true);
                mesh.UploadMeshData(true);  // as imported without Read/Write
                return mesh;
            }
            Material flat = _stage.Lit("Flat", new LitSurface { unlit = true, baseColor = new Color(0.5f, 0.5f, 0.5f, 1f) });
            Material glass = _stage.Lit("Glass", new LitSurface { unlit = true, alpha = LitAlpha.Blend, baseColor = new Color(0.6f, 0.7f, 0.8f, 0.3f) });
            GameObject door = _stage.Node("Door");
            highlight = door.AddComponent<Highlight>();
            highlight.color = MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            GameObject Piece(string name, Transform under, Mesh mesh, Vector3 at, Vector3 scale, params Material[] materials)
            {
                MeshRenderer made = _stage.Renderer(name, under, materials);
                made.GetComponent<MeshFilter>().sharedMesh = mesh;
                made.transform.localPosition = at;
                made.transform.localScale = scale;
                return made.gameObject;
            }
            var frame = _stage.Made(new Mesh { name = "Frame" });
            frame.CombineMeshes(new[]
            {
                Bar(-0.315f, -0.92f, -0.045f, -0.165f, 0.92f, 0.045f), Bar(0.165f, -0.92f, -0.045f, 0.315f, 0.92f, 0.045f),
                Bar(-0.165f, 0.72f, -0.045f, 0.165f, 0.92f, 0.045f), Bar(-0.165f, -0.08f, -0.045f, 0.165f, 0.08f, 0.045f),
                Bar(-0.165f, -0.92f, -0.045f, 0.165f, -0.72f, 0.045f),
                Bar(-0.15f, 0.74f, -0.045f - pocket, 0.15f, 0.9f, -0.045f),  // a pocket modeled in it, proud of its inner face,
                Bar(0.22f, -0.1f, 0.045f, 0.26f, 0.1f, 0.125f),              // and a handle on its outer face
            }, true, true);
            hull = _stage.Made(HighlightOutline.ConvexHull(new List<Vector3>(frame.vertices)));
            Mesh leaf = Sealed("Leaf", false, new CombineInstance { mesh = frame, transform = Matrix4x4.identity },
                               Bar(-0.165f, -0.72f, -0.032f, 0.165f, -0.08f, -0.028f));
            Piece("Leaf", door.transform, leaf, Vector3.zero, Vector3.one, flat, glass);
            Piece("Bin front", door.transform, cube, new Vector3(0f, 0.4f, -0.07f), new Vector3(0.3f, 0.03f, 0.05f), flat);
            Piece("Bin floor", door.transform, cube, new Vector3(0f, -0.4f, -0.005f), new Vector3(0.25f, 0.02f, 0.04f), flat);
            Mesh sealedCube = Sealed("Sealed cube", true, Bar(-0.5f, -0.5f, -0.5f, 0.5f, 0.5f, 0.5f));
            Piece("Baffle", door.transform, sealedCube, new Vector3(0.03f, 0f, 0.025f), new Vector3(0.1f, 1.69f, 0.02f), flat);
            var fittings = new[] { new Vector3(0.315f, 0.5f, -0.06f), new Vector3(0f, 0f, -0.07f), new Vector3(0.32f, -0.3f, -0.05f), new Vector3(-0.1f, 0.3f, -0.06f) };
            // The second skinned plug rigged at a pivot 2 m below it, out of view, as one rigged at a hinge may be.
            var hinged = _stage.Made(new Mesh { name = "Hinged plug" });
            hinged.CombineMeshes(new[] { Bar(-0.025f, 1.945f, -0.025f, 0.025f, 2.055f, 0.025f) }, true, true);
            for (int i = 0; i < fittings.Length; i++)
            {
                if (i % 2 == 1)
                {
                    Piece("Fitting" + i, door.transform, sealedCube, fittings[i], new Vector3(0.05f, 0.11f, 0.05f), flat);
                    continue;
                }
                GameObject plug = _stage.Node("Plug" + i, door.transform);
                var skinned = plug.AddComponent<SkinnedMeshRenderer>();
                skinned.sharedMaterial = flat;
                skinned.sharedMesh = i == 0 ? cube : hinged;
                skinned.localBounds = skinned.sharedMesh.bounds;
                plug.transform.localPosition = i == 0 ? fittings[i] : fittings[i] - new Vector3(0f, 2f, 0f);
                plug.transform.localScale = i == 0 ? new Vector3(0.05f, 0.11f, 0.05f) : Vector3.one;
            }
            Mesh solenoid = Sealed("Solenoid", true,
                                   Bar(-0.215f, -0.06f, -0.115f, -0.165f, 0.06f, -0.045f),    // its body
                                   Bar(-0.319f, -0.002f, -0.049f, -0.215f, 0.002f, -0.045f),  // its lead, along the face to the edge,
                                   Bar(-0.319f, -0.002f, -0.049f, -0.315f, 0.002f, 0.049f),   // round it
                                   Bar(-0.319f, -0.002f, 0.045f, -0.29f, 0.002f, 0.049f));    // and onto the back
            for (int i = 0; i < 7; i++)
                Piece("Solenoid" + i, door.transform, solenoid, new Vector3(0f, -0.72f + 0.24f * i, 0f), Vector3.one, flat);
            bar = Piece("Bar", null, cube, Vector3.zero, new Vector3(1f, 0.04f, 0.03f), flat);
            return door;
        }

        // Which pixels differ between two frames: what was added between them.
        static bool[] Changed(Color32[] with, Color32[] without)
        {
            var set = new bool[with.Length];
            for (int i = 0; i < with.Length; i++)
                set[i] = Mathf.Abs(with[i].r - without[i].r) + Mathf.Abs(with[i].g - without[i].g) + Mathf.Abs(with[i].b - without[i].b) > 12;
            return set;
        }

        // The pixels of a size-square frame outside a part's silhouette, part: reached from the frame's edge without crossing
        // it, so an opening through it, or a window, is inside.
        static bool[] Outside(bool[] part, int size)
        {
            var outside = new bool[part.Length];
            var open = new Stack<int>();
            void Reach(int i)
            {
                if (part[i] || outside[i]) return;
                outside[i] = true;
                open.Push(i);
            }
            for (int k = 0; k < size; k++)
            {
                Reach(k);
                Reach((size - 1) * size + k);
                Reach(k * size);
                Reach(k * size + size - 1);
            }
            while (open.Count > 0)
            {
                int i = open.Pop(), x = i % size, y = i / size;
                if (x > 0) Reach(i - 1);
                if (x < size - 1) Reach(i + 1);
                if (y > 0) Reach(i - size);
                if (y < size - 1) Reach(i + size);
            }
            return outside;
        }

        // Whether set holds a pixel of a size-square frame within reach of (x, y), across or along.
        static bool Within(bool[] set, int size, int x, int y, int reach)
        {
            for (int v = Mathf.Max(0, y - reach); v <= Mathf.Min(size - 1, y + reach); v++)
                for (int u = Mathf.Max(0, x - reach); u <= Mathf.Min(size - 1, x + reach); u++)
                    if (set[v * size + u]) return true;
            return false;
        }

        // How many pixels of a size-square frame set holds out from (x, y) the way (dx, dy) points, within reach: the most
        // along that line or one a pixel either side of it.
        static int Out(bool[] set, int size, int x, int y, int dx, int dy, int reach)
        {
            int most = 0;
            for (int j = -1; j <= 1; j++)
            {
                int count = 0;
                for (int k = 1; k <= reach; k++)
                {
                    int u = x + dx * k + dy * j, v = y + dy * k + dx * j;
                    if (u >= 0 && v >= 0 && u < size && v < size && set[v * size + u]) count++;
                }
                most = Mathf.Max(most, count);
            }
            return most;
        }

        // Which pixels of eye's frame the highlight already drawing for it marks in its green, against a frame without it.
        bool[] MarkedPixels(Camera eye, Highlight highlight)
        {
            Color32[] marked = _stage.Frame(eye);
            CameraDrawing.Starting -= highlight.DrawFor;
            Color32[] plain;
            try
            {
                plain = _stage.Frame(eye);
            }
            finally
            {
                CameraDrawing.Starting += highlight.DrawFor;
            }
            var set = new bool[plain.Length];
            for (int i = 0; i < plain.Length; i++)
                set[i] = marked[i].g - plain[i].g >= 40 && marked[i].r - plain[i].r <= 20 && marked[i].b - plain[i].b <= 20;
            return set;
        }

        // How many pixels of eye's frame the highlight already drawing for it marks in its green, inside within (all: null),
        // against a frame with the mark taken away.
        int Marked(Camera eye, Highlight highlight, Rect? within)
        {
            bool[] set = MarkedPixels(eye, highlight);
            int width = eye.targetTexture.width, count = 0;
            for (int i = 0; i < set.Length; i++)
                if (set[i] && (within == null || within.Value.Contains(new Vector2(i % width + 0.5f, i / width + 0.5f)))) count++;
            return count;
        }

        // The pixels bounds covers on eye's screen, grown by grow pixels each way.
        static Rect OnScreen(Camera eye, Bounds bounds, float grow)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                                             (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                Vector3 at = eye.WorldToScreenPoint(corner);
                x0 = Mathf.Min(x0, at.x); y0 = Mathf.Min(y0, at.y); x1 = Mathf.Max(x1, at.x); y1 = Mathf.Max(y1, at.y);
            }
            return Rect.MinMaxRect(x0 - grow, y0 - grow, x1 + grow, y1 + grow);
        }

        [Test]
        public void A_highlight_starts_from_the_effect_recipe_the_dcc_keys_with()
        {
            var highlight = _stage.Node("Beacon").AddComponent<Highlight>();
            Stage.AssertRgb(MaterialColor.Decode(highlight.color), EffectRecipeDefaults.PulseBright, "the recipe's bright color, linear");
            Assert.That((highlight.pulsePeriod, highlight.pulseDuty, highlight.pulseRamp),
                        Is.EqualTo((EffectRecipeDefaults.PulsePeriod, EffectRecipeDefaults.PulseDuty, EffectRecipeDefaults.PulseRamp)));
        }
    }
}
