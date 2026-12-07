using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Utils;

namespace M3trik.Unitytk.Indicators.Tests
{
    /// <summary><see cref="Indicator"/>: an arrow over its target's top, bobbing, shown and hidden.</summary>
    public class IndicatorTests
    {
        GameObject _target;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_target);

        [Test]
        public void A_marker_shows_its_targets_own_disc_else_a_ring_in_metres_however_scaled()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cylinder);  // a delivery's destination disc
            var marker = new GameObject("Marker").AddComponent<Marker>();
            marker.transform.SetParent(_target.transform, false);
            marker.ownMesh = true;  // asked to show the disc itself
            marker.Hide();  // what a marker off does from the scene's start
            Assert.That(_target.GetComponent<MeshRenderer>().enabled, Is.False);
            marker.Show();
            Assert.That(_target.GetComponent<MeshRenderer>().enabled, Is.True, "the disc itself shows");
            Assert.That(marker.ring, Is.Null, "no ring made");

            var view = new GameObject("VIEW");
            view.transform.SetParent(_target.transform, false);
            view.transform.localScale = Vector3.one * 6f;  // a viewpoint scaled with its disc
            var ringed = new GameObject("Marker").AddComponent<Marker>();
            ringed.transform.SetParent(view.transform, false);
            ringed.Show();
            Assert.That(ringed.ring.lossyScale.x, Is.EqualTo(ringed.radius).Within(1e-3f), "its radius in metres");
            ringed.Hide();
            Assert.That(ringed.ring.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Two_cues_on_one_target_place_themselves_by_the_target_alone_never_by_each_others_parts()
        {
            // Each counted the other's arrow (and a marker's ring) as the target's: they climbed over each other.
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);  // its top at 0.5
            Indicator Over(string name)
            {
                var made = new GameObject(name).AddComponent<Indicator>();
                made.transform.SetParent(_target.transform, false);
                made.bob = 0f;
                return made;
            }
            Indicator first = Over("Indicator"), second = Over("Indicator 2");
            var marker = new GameObject("Marker").AddComponent<Marker>();
            marker.transform.SetParent(_target.transform, false);
            marker.Show();
            first.Show();
            second.Show();
            first.Show();  // shown again with the second's arrow over the target
            float top = 0.5f + first.height;
            Assert.That(first.TipAt(0f).y, Is.EqualTo(top).Within(1e-4f), "over the target's top, not the second's arrow");
            Assert.That(second.TipAt(0f).y, Is.EqualTo(top).Within(1e-4f));
            Assert.That(marker.Spot().y, Is.EqualTo(-0.5f).Within(1e-4f), "the ring at the target's foot, not under the arrows");
        }

        // A tool on the table behind the user had its arrow out of sight (2026-11-27: the course's B11, C01, C02, C03 and C08
        // fetch one from behind the work): a small arrow at the edge of the view points the way to it, until it is in view.
        [Test]
        public void An_arrow_out_of_the_eyes_view_is_cued_at_the_views_edge_pointing_its_way()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _target.transform.position = new Vector3(2f, 1f, -1f);  // behind, to the right
            var eyes = new GameObject("eyes").transform;
            eyes.SetParent(_target.transform, false);
            eyes.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);  // looking down +Z
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.eyes = eyes;
            indicator.Show();
            Assert.That(indicator.Cue(0f), Is.True, "out of view: cued");
            Transform cue = indicator.transform.Find("Cue");
            Assert.That(cue.gameObject.activeSelf, Is.True);
            Vector3 local = eyes.InverseTransformPoint(cue.position);
            Assert.That(local.z, Is.GreaterThan(0.2f), "in front of the eyes");
            Assert.That(Vector3.Angle(Vector3.forward, local), Is.LessThan(30f), "inside the view");
            Assert.That(Vector3.Dot(-cue.up, eyes.right), Is.GreaterThan(0.99f), "its tip level, toward the right, where the tool lies: a turn of the head");
            // The course's B01 cue stood on the page's title (2026-11-28): pages come up below the eye line, so a cue for a
            // turn stands just above it.
            Assert.That(local.y, Is.GreaterThan(0.02f), "just above the eye line, clear of the page below it");
            Assert.That(Vector3.Dot(cue.forward, -eyes.forward), Is.GreaterThan(0.99f), "its face to the eyes");

            eyes.rotation = Quaternion.LookRotation(indicator.arrow.position - eyes.position);  // the user turns to it
            Assert.That(indicator.Cue(0f), Is.False, "in view: none");
            Assert.That(cue.gameObject.activeSelf, Is.False);
            eyes.rotation = Quaternion.identity;
            indicator.cueOffView = false;
            Assert.That(indicator.Cue(0f), Is.False, "switched off: never");
            Assert.That(cue.gameObject.activeSelf, Is.False);
            indicator.Hide();
        }

        // The user (2026-11-28): "only show one arrow at a time and only use the hints while the user is looking in
        // completely the wrong direction": the cue showed for an arrow just past the view's narrower half angle, which a
        // wide view still showed, and beside another arrow in view.
        [Test]
        public void A_cue_shows_only_for_an_arrow_well_out_of_view_and_never_beside_an_arrow_in_view()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _target.transform.position = new Vector3(1.4f, 1.6f, 2f);  // ahead and to the right: about 35 degrees off, just out of view
            var eyes = new GameObject("eyes").transform;
            eyes.SetParent(_target.transform, false);
            eyes.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.eyes = eyes;
            indicator.Show();
            Assert.That(indicator.Cue(0f), Is.False, "at the view's edge: a glance finds it, no hint");
            eyes.rotation = Quaternion.Euler(0f, -90f, 0f);  // the user looks right away from it
            Assert.That(indicator.Cue(0f), Is.True, "well out of view: cued");
            eyes.rotation = Quaternion.identity;
            Assert.That(indicator.Cue(0f), Is.True, "turning back, the hint stays until an arrow is in view");

            // Another arrow, in view: one arrow at a time.
            var near = GameObject.CreatePrimitive(PrimitiveType.Cube);
            near.transform.SetParent(_target.transform, true);
            near.transform.position = new Vector3(0f, 1.2f, 2f);  // straight ahead
            var second = new GameObject("Indicator 2").AddComponent<Indicator>();
            second.transform.SetParent(near.transform, false);
            second.eyes = eyes;
            second.Show();
            Assert.That(indicator.Cue(0f), Is.False, "an arrow is seen: no hint beside it");
            second.Hide();
            eyes.rotation = Quaternion.Euler(0f, -90f, 0f);
            Assert.That(indicator.Cue(0f), Is.True, "that arrow gone, and the eyes away: cued again");
            indicator.Hide();
        }

        // The user (2026-11-28): "can we always render arrows on top of rings?"
        [Test]
        public void An_arrow_is_drawn_after_a_highlights_ring()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.Show();
            foreach (Renderer part in indicator.arrow.GetComponentsInChildren<Renderer>(true))
                if (part.sharedMaterial != null)
                    Assert.That(part.sharedMaterial.renderQueue, Is.GreaterThan((int)UnityEngine.Rendering.RenderQueue.Transparent),
                                part.name + ": after the Transparent queue a ring is drawn in");
            indicator.Hide();
        }

        [Test]
        public void A_flat_arrow_points_at_its_target_and_turns_its_face_to_the_eyes_wherever_they_are()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var eyes = new GameObject("eyes").transform;
            eyes.SetParent(_target.transform, false);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.eyes = eyes;
            eyes.position = new Vector3(3f, 1.6f, 0f);
            indicator.Show();
            Transform arrow = indicator.arrow;
            Assert.That(arrow.GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("Indicator Flat Arrow"), "flat by default");
            Assert.That(Vector3.Angle(arrow.up, Vector3.up), Is.LessThan(0.01f), "still pointing down at the target");
            Vector3 across = Vector3.ProjectOnPlane(eyes.position - arrow.position, Vector3.up).normalized;
            Assert.That(Vector3.Angle(arrow.forward, across), Is.LessThan(0.01f), "its face to the eyes");
            eyes.position = new Vector3(-1f, 1.6f, -3f);  // the user walks round it
            indicator.Place(0.2f);
            across = Vector3.ProjectOnPlane(eyes.position - arrow.position, Vector3.up).normalized;
            Assert.That(Vector3.Angle(arrow.forward, across), Is.LessThan(0.01f), "turned with them");
            Assert.That(Vector3.Angle(arrow.up, Vector3.up), Is.LessThan(0.01f));
            eyes.position = arrow.position + new Vector3(0.05f, 2f, 0f);  // looking almost straight down its axis
            indicator.Place(0.2f);
            Assert.That(Vector3.Angle(arrow.forward, eyes.position - arrow.position), Is.LessThan(0.01f),
                        "seen end-on, it faces the eyes whole rather than show a sliver");
            // A head moving across where it once snapped from one to the other (about 15 degrees off its axis): it turns a little.
            Quaternion Seen(float degrees)
            {
                eyes.position = arrow.position + Quaternion.AngleAxis(degrees, Vector3.forward) * Vector3.up * 2f;
                indicator.Place(0.2f);
                return arrow.rotation;
            }
            Assert.That(Quaternion.Angle(Seen(15.1f), Seen(15.6f)), Is.LessThan(8f), "no snap (some 75 degrees once) as the eyes move half a degree");
            indicator.Hide();

            var solid = new GameObject("Solid").AddComponent<Indicator>();
            solid.transform.SetParent(_target.transform, false);
            solid.flat = false;
            solid.Show();
            Assert.That(solid.arrow.GetComponent<MeshFilter>().sharedMesh.name, Is.EqualTo("Indicator Arrow"), "a solid one when asked");
        }

        [Test]
        public void An_arrow_it_made_flat_or_solid_takes_its_meshes_and_materials_with_it()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            foreach (bool flat in new[] { true, false })
            {
                var indicator = new GameObject("Indicator").AddComponent<Indicator>();
                indicator.transform.SetParent(_target.transform, false);
                indicator.flat = flat;
                indicator.Show();
                var made = new System.Collections.Generic.List<Object>();
                foreach (MeshFilter mesh in indicator.arrow.GetComponentsInChildren<MeshFilter>(true)) made.Add(mesh.sharedMesh);
                foreach (MeshRenderer shown in indicator.arrow.GetComponentsInChildren<MeshRenderer>(true)) made.Add(shown.sharedMaterial);
                Assert.That(made.Count, Is.EqualTo(flat ? 4 : 2), "the arrow's mesh and material (and its outline's)");
                // What Unity calls as it goes (Edit Mode calls none of it).
                typeof(Indicator).GetMethod("OnDestroy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                                 .Invoke(indicator, null);
                Assert.That(made.TrueForAll(each => each == null), Is.True, "each destroyed with it");
            }
        }

        [Test]
        public void The_arrow_it_makes_is_its_size_in_metres_however_the_target_is_scaled()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _target.transform.localScale = Vector3.one * 0.01f;  // a delivery in centimeters
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.size = 0.26f;  // twice the default
            indicator.Show();
            Assert.That(indicator.arrow.lossyScale.x, Is.EqualTo(0.26f / Indicator.DefaultSize).Within(1e-4f), "its size, not the target's scale");
            Assert.That(indicator.arrow.lossyScale.y, Is.EqualTo(0.26f / Indicator.DefaultSize).Within(1e-4f));
        }

        // scripts-a6's frame review (2026-11-28): taking the key, its arrow was there in one frame and gone in the next, as
        // the key eased to the hand. An arrow grows in from its tip as it shows and, asked to go (a step's switch), shrinks
        // back to it before it switches itself off, its own size given back; with no ease, or where nothing moves it on
        // (outside Play Mode), it comes and goes at once.
        [Test]
        public void Its_arrow_grows_in_from_its_tip_and_shrinks_back_before_it_goes()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            System.Func<bool> eases = Contracts.Switching.Eases;
            Contracts.Switching.Eases = () => true;  // frames moved on here, as Play Mode does
            try
            {
                Assert.That(indicator.ease, Is.EqualTo(Indicator.DefaultEase), "it eases by default: a cue");
                indicator.Show();
                Vector3 whole = Vector3.one;  // its size at a target of one meter
                Assert.That(indicator.arrow.localScale, Is.EqualTo(Vector3.zero), "nothing yet as it shows");
                Vector3 tip = indicator.arrow.position;
                indicator.Tick(indicator.ease / 2f);
                Assert.That(indicator.arrow.localScale.x, Is.EqualTo(0.5f).Within(1e-4f), "half way, eased");
                indicator.Tick(indicator.ease);
                Assert.That(indicator.arrow.localScale, Is.EqualTo(whole), "whole once it has come in");
                Assert.That(Vector3.Distance(indicator.arrow.position, tip), Is.LessThan(indicator.bob + 1e-4f), "grown from its tip, where it points");

                Assert.That(indicator.EaseOff(), Is.True, "asked to go: it eases out");
                indicator.Tick(indicator.ease / 2f);
                Assert.That(indicator.enabled, Is.True, "half gone, still on");
                Assert.That(indicator.arrow.localScale.x, Is.EqualTo(0.5f).Within(1e-4f));
                indicator.Stay();
                indicator.Tick(indicator.ease / 2f);
                Assert.That(indicator.arrow.localScale, Is.EqualTo(whole), "told to stay: back in from where it was");
                indicator.EaseOff();
                indicator.Tick(indicator.ease);
                Assert.That(indicator.enabled, Is.False, "gone: it switched itself off");
                indicator.Hide();  // what Unity sends as it is switched off (Edit Mode sends none of it)
                Assert.That(indicator.arrow.gameObject.activeSelf, Is.False);
                Assert.That(indicator.arrow.localScale, Is.EqualTo(whole), "its own size given back");

                indicator.ease = 0f;
                indicator.enabled = true;
                indicator.Show();
                Assert.That(indicator.arrow.localScale, Is.EqualTo(whole), "no ease: whole at once");
                Assert.That(indicator.EaseOff(), Is.False, "and gone at once");
                indicator.ease = Indicator.DefaultEase;
                Contracts.Switching.Eases = () => false;
                Assert.That(indicator.EaseOff(), Is.False, "nothing to move it on (Edit Mode): at once");
            }
            finally
            {
                Contracts.Switching.Eases = eases;
            }
        }

        [Test]
        public void The_arrow_hovers_over_the_targets_top_and_bobs()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);  // one meter, centered on the origin
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.Show();
            Assert.That(indicator.arrow, Is.Not.Null, "made: a cone");
            Assert.That(indicator.arrow.gameObject.activeSelf);
            Vector3 low = indicator.TipAt(0.75f / indicator.rate);
            Vector3 high = indicator.TipAt(0.25f / indicator.rate);
            Assert.That(low.y, Is.EqualTo(0.5f + indicator.height).Within(1e-4), "the tip just over the cube's top");
            Assert.That(high.y - low.y, Is.EqualTo(indicator.bob).Within(1e-4), "it bobs its height");
            Assert.That(new Vector2(low.x, low.z).magnitude, Is.LessThan(1e-4), "over the centre");
            indicator.Hide();
            Assert.That(indicator.arrow.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void A_placed_arrow_shows_where_it_stands_bobs_along_its_own_axis_and_rides_its_part()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var authored = new GameObject("DOOR_ARROW").transform;
            authored.SetParent(_target.transform, false);
            authored.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(0f, 0f, 90f));
            authored.gameObject.SetActive(false);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.arrow = authored;
            indicator.follow = false;

            indicator.Show();
            Assert.That(authored.gameObject.activeSelf, "shown");
            indicator.Place(0.75f / indicator.rate);
            Assert.That(authored.position, Is.EqualTo(new Vector3(1f, 2f, 3f)).Using(UnityEngine.TestTools.Utils.Vector3EqualityComparer.Instance), "at its low, where it was authored");
            indicator.Place(0.25f / indicator.rate);
            Assert.That(authored.position - new Vector3(1f, 2f, 3f), Is.EqualTo(authored.up * indicator.bob)
                        .Using(UnityEngine.TestTools.Utils.Vector3EqualityComparer.Instance), "it bobs its height along its own axis (it points sideways)");
            _target.transform.position += Vector3.forward;  // the part moves (a door opens) while it shows
            indicator.Place(0.75f / indicator.rate);
            Assert.That(authored.position, Is.EqualTo(new Vector3(1f, 2f, 4f)).Using(UnityEngine.TestTools.Utils.Vector3EqualityComparer.Instance), "it rides the part");
            _target.transform.position -= Vector3.forward;
            Assert.That(authored.rotation.eulerAngles.z, Is.EqualTo(90f).Within(1e-3), "turned as authored");
            indicator.Hide();
            Assert.That(authored.gameObject.activeSelf, Is.False);
            Assert.That(authored.position, Is.EqualTo(new Vector3(1f, 2f, 3f)).Using(UnityEngine.TestTools.Utils.Vector3EqualityComparer.Instance), "back where it was authored");
        }

        [Test]
        public void A_marker_rings_its_targets_foot_leaving_its_mesh_alone_unless_asked_to_show_it()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);  // a part, not a destination disc
            var marker = new GameObject("Marker").AddComponent<Marker>();
            marker.transform.SetParent(_target.transform, false);
            marker.Hide();
            Assert.That(_target.GetComponent<MeshRenderer>().enabled, Is.True, "a marker off hides nothing of what it marks");
            marker.Show();
            Assert.That(marker.ring != null && marker.ring.gameObject.activeSelf, Is.True, "a ring at its foot");
            Assert.That(_target.GetComponent<MeshRenderer>().enabled, Is.True);
        }

        [Test]
        public void The_ring_and_the_arrows_outline_wear_the_colours_and_shape_asked()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var marker = new GameObject("Marker").AddComponent<Marker>();
            marker.transform.SetParent(_target.transform, false);
            marker.color = Color.green;
            marker.lift = 0.02f;
            marker.sides = 12;
            marker.Show();
            IRenderPipelineHost host = RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn;
            Assert.That(MaterialColor.Get(marker.ring.GetComponent<MeshRenderer>().sharedMaterial, host.Lit.EmissionColor),
                        Is.EqualTo(MaterialColor.Decode(Color.green)).Using(ColorEqualityComparer.Instance), "glowing the colour asked");
            Assert.That(marker.ring.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(24), "its sides, an outer and an inner point each");
            Assert.That(marker.ring.position.y, Is.EqualTo(-0.5f + 0.02f).Within(1e-4f), "lifted off the floor as asked");

            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.outlineColor = Color.red;
            indicator.Show();
            Assert.That(indicator.arrow.Find("Outline").GetComponent<MeshRenderer>().sharedMaterial.color, Is.EqualTo(Color.red));
        }

        // User 2026-11-28: "Let's take the black border on the arrows and make it slightly less thick": 4.5 mm on the 13 cm arrow,
        // down from 6 mm, one constant.
        [Test]
        public void An_arrows_dark_outline_reaches_just_its_rim_past_the_arrows_edge()
        {
            Assert.That(Indicator.OutlineRim, Is.EqualTo(0.0045f), "a thin border, a quarter thinner than the first");
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.Show();
            Bounds arrow = indicator.arrow.GetComponent<MeshFilter>().sharedMesh.bounds;
            Bounds rim = indicator.arrow.Find("Outline").GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(rim.max.y - arrow.max.y, Is.EqualTo(Indicator.OutlineRim).Within(1e-5f), "past its tail by the rim");
            Assert.That(rim.size.x - arrow.size.x, Is.EqualTo(2f * Indicator.OutlineRim * 1.4f).Within(1e-5f), "past its head's corners by the rim's mitre");
        }

        // User 2026-11-28: "Making the black outline optional in the arrow is probably worth it".
        [Test]
        public void An_arrows_dark_outline_is_its_own_to_leave_out()
        {
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var with = new GameObject("With").AddComponent<Indicator>();
            with.transform.SetParent(_target.transform, false);
            Assert.That(with.outline, "on by default");
            with.Show();
            Assert.That(with.arrow.Find("Outline"), Is.Not.Null, "the dark outline just behind it");
            var without = new GameObject("Without").AddComponent<Indicator>();
            without.transform.SetParent(_target.transform, false);
            without.outline = false;
            without.Show();
            Assert.That(without.arrow.Find("Outline"), Is.Null, "the arrow alone");
        }

        // User 2026-11-28: "The default for arrows, rings, and similar should all be the same color". The arrow's own blue,
        // the ring's white and the highlight's recipe blue were three; and lit and glowing twice, the arrow showed a pale cyan.
        // Then: "The default blue is too dark": the production blue (#0054DD), a part's own keyed glow, drawn as a line read dark.
        [Test]
        public void A_new_arrow_and_a_new_ring_glow_the_cue_blue_as_it_is()
        {
            // The candidates rendered in the course side by side (#0054DD, #4DA6FF, #66B8FF), the user took #4DA6FF: a clear blue on
            // the beige walls, the dark cabinet and the red door alike, where #66B8FF read washed out.
            // Then (2026-11-29), asked which blue every cue takes, the maintainer chose the defaults of the authoring tool's
            // highlight, for the arrows and rings too ("#0054DD for everything"): the production blue
            // pythontk's effect recipe keys (its pulse_bright), as an 8-bit color editor gives it.
            Color highlight = new Color(0f, 84f / 255f, 221f / 255f);
            Assert.That(Indicator.DefaultColor, Is.EqualTo(highlight), "the highlight blue, #0054DD: every cue's, a part's keyed glow's too");
            IRenderPipelineHost host = RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn;
            _target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var indicator = new GameObject("Indicator").AddComponent<Indicator>();
            indicator.transform.SetParent(_target.transform, false);
            indicator.Show();
            Material arrow = indicator.arrow.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(MaterialColor.Get(arrow, host.Lit.EmissionColor), Is.EqualTo(MaterialColor.Decode(highlight)).Using(ColorEqualityComparer.Instance),
                        "the arrow glows it as it is, in linear light, as the highlight does");
            Assert.That(arrow.GetColor(host.Lit.BaseColor), Is.EqualTo(Color.black).Using(ColorEqualityComparer.Instance), "nothing lit over it");

            var marker = new GameObject("Marker").AddComponent<Marker>();
            marker.transform.SetParent(_target.transform, false);
            Assert.That(marker.color, Is.EqualTo(highlight), "the ring's the same");
            marker.Show();
            Assert.That(MaterialColor.Get(marker.ring.GetComponent<MeshRenderer>().sharedMaterial, host.Lit.EmissionColor),
                        Is.EqualTo(MaterialColor.Decode(highlight)).Using(ColorEqualityComparer.Instance), "and glows it as the arrow does");
        }
    }
}
