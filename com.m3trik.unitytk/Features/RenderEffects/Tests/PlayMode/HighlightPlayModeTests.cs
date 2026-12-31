using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// A <see cref="Highlight"/>'s pulse in Play Mode, where Unity drives its clock: under a paused time scale one
    /// on game time holds still, and one told to run on real time (<see cref="Highlight.unscaledTime"/>) pulses on.
    /// </summary>
    public class HighlightPlayModeTests
    {
        Stage _stage;
        float _scale;

        [SetUp]
        public void SetUp()
        {
            _stage = new Stage();
            _scale = Time.timeScale;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _scale;
            _stage.Dispose();
        }

        // A pulse rising over its first half second, started as it is enabled.
        Highlight Pulsing(string name, bool unscaled)
        {
            GameObject node = _stage.Node(name);
            node.SetActive(false);
            var highlight = node.AddComponent<Highlight>();
            highlight.intensity = 1f;
            highlight.pulse = true;
            highlight.pulseCount = -1;
            highlight.pulsePeriod = 1f;
            highlight.pulseDuty = 0.5f;
            highlight.pulseRamp = 0.5f;
            highlight.unscaledTime = unscaled;
            node.SetActive(true);
            return highlight;
        }

        // A statically batched part draws a combined mesh, not its own (Unity combines in Play Mode): it is outlined round its
        // bounds' box, never sent back to a ring past the frame, as a door with one renderer the outline could not draw was;
        // and a batched fitting standing past its edge masks what it draws (its share of the batch, where the batch stands),
        // so nothing is marked over it, and is outlined round it, so the part's outline is not broken there.
        [UnityTest]
        public IEnumerator A_statically_batched_large_part_is_outlined()
        {
            const int size = 128;
            Camera eye = _stage.Eye(size, size);
            eye.allowMSAA = false;  // which pixels each covers: multisampled, an edge's pixel is both (the Built-in project's 2x)
            GameObject door = _stage.Node("Door");
            var highlight = door.AddComponent<Highlight>();
            highlight.enabled = false;
            highlight.color = M3trik.Unitytk.Kernel.MaterialColor.Encode(new Color(0f, 1f, 0f, 1f));
            highlight.intensity = 1f;
            highlight.halo = true;
            Material steel = _stage.Lit("Steel", new Color(0.5f, 0.5f, 0.5f, 1f));
            GameObject leaf = null, past = null;
            foreach (var (at, scale) in new[]
                     {
                         (Vector3.zero, new Vector3(0.63f, 1.84f, 0.09f)), (new Vector3(0.2f, 0f, -0.06f), Vector3.one * 0.04f),
                         (new Vector3(0.33f, 0.1f, -0.05f), new Vector3(0.04f, 0.1f, 0.04f)),
                     })
            {
                var part = _stage.Made(GameObject.CreatePrimitive(PrimitiveType.Cube));  // a leaf and fittings: a batch is of two or more
                part.transform.SetParent(door.transform, false);
                part.transform.localPosition = at;
                part.transform.localScale = scale;
                part.GetComponent<Renderer>().sharedMaterial = steel;
                if (leaf == null) leaf = part;
                past = part;
            }
            door.transform.position = new Vector3(-0.2f, 0f, 0.645f);  // its face 0.6 m off, filling the left of the view
            StaticBatchingUtility.Combine(door);
            Assume.That(leaf.GetComponent<Renderer>().isPartOfStaticBatch, Is.True, "premise: statically batched");
            _stage.Made(leaf.GetComponent<MeshFilter>().sharedMesh);  // the combined mesh, the batch's own
            yield return null;
            Color32[] plain = _stage.Frame(eye);
            past.GetComponent<Renderer>().enabled = false;
            Color32[] without = _stage.Frame(eye);
            past.GetComponent<Renderer>().enabled = true;
            highlight.enabled = true;  // its OnEnable: it draws for each camera
            Color32[] marked = _stage.Frame(eye);
            int fitting = 0, overFitting = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                if (Mathf.Abs(plain[i].r - without[i].r) + Mathf.Abs(plain[i].g - without[i].g) + Mathf.Abs(plain[i].b - without[i].b) <= 12) continue;
                fitting++;
                if (marked[i].g - plain[i].g >= 40) overFitting++;
            }
            Assert.That(fitting, Is.GreaterThan(0), "premise: the fitting past its edge in view");
            Assert.That(overFitting, Is.EqualTo(0), "nothing marked over a batched fitting standing past its edge");
            // Its leaf's right edge on screen, the one in view: the outline beside it, nothing well inside its face.
            Bounds box = leaf.GetComponent<Renderer>().bounds;
            float right = 0f;
            for (int i = 0; i < 8; i++)
                right = Mathf.Max(right, eye.WorldToScreenPoint(new Vector3((i & 1) == 0 ? box.min.x : box.max.x,
                                                                            (i & 2) == 0 ? box.min.y : box.max.y,
                                                                            (i & 4) == 0 ? box.min.z : box.max.z)).x);
            int beside = 0, over = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                if (marked[i].g - plain[i].g < 40 || marked[i].r - plain[i].r > 20 || marked[i].b - plain[i].b > 20) continue;
                float x = i % size + 0.5f, y = i / size + 0.5f;
                if (x >= right && x <= right + Highlight.OutlinePixels + 2f) beside++;
                else if (x > 10f && x < right - 10f && y > 10f && y < size - 10f) over++;
            }
            Assert.That(beside, Is.GreaterThan(0), "statically batched: outlined along its edge in view");
            Assert.That(over, Is.EqualTo(0), "and nothing over its face");
            // The fitting's own right edge on screen, past the leaf's: the outline beside it, further out than the leaf's reaches.
            Bounds fit = past.GetComponent<Renderer>().bounds;
            float fitRight = 0f, low = size, high = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = eye.WorldToScreenPoint(new Vector3((i & 1) == 0 ? fit.min.x : fit.max.x, (i & 2) == 0 ? fit.min.y : fit.max.y,
                                                                 (i & 4) == 0 ? fit.min.z : fit.max.z));
                fitRight = Mathf.Max(fitRight, corner.x);
                low = Mathf.Min(low, corner.y);
                high = Mathf.Max(high, corner.y);
            }
            Assert.That(fitRight, Is.GreaterThan(right + 2f), "premise: the fitting stands past the leaf's edge on screen");
            int besideFitting = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                if (marked[i].g - plain[i].g < 40 || marked[i].r - plain[i].r > 20 || marked[i].b - plain[i].b > 20) continue;
                float x = i % size + 0.5f, y = i / size + 0.5f;
                if (x >= right + Highlight.OutlinePixels + 2f && x <= fitRight + Highlight.OutlinePixels + 2f && y >= low && y <= high) besideFitting++;
            }
            Assert.That(besideFitting, Is.GreaterThan(0), "a batched fitting standing past its edge is outlined round what it draws");
        }

        [UnityTest]
        public IEnumerator Under_a_paused_time_scale_it_pulses_on_real_time_only_where_told()
        {
            Time.timeScale = 0f;
            Highlight game = Pulsing("Game", unscaled: false), real = Pulsing("Real", unscaled: true);
            float gameAt = game.Current, realAt = real.Current;
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.That(game.Current, Is.EqualTo(gameAt), "game time stands still while paused: the pulse holds");
            Assert.That(real.Current - realAt, Is.GreaterThan(0.1f), "real time runs on: the pulse rises");
        }

        // scripts-a6's frame review (2026-11-28): a step's highlight was there in one frame and gone in the next. In Play Mode,
        // where frames move it on, one with an ease comes in over its ease as it is switched on and, asked to go (a step's
        // switch: Switching.Set), goes out over it and then switches itself off; nothing of its glow is left.
        [UnityTest]
        public IEnumerator With_an_ease_it_comes_in_over_frames_and_switched_off_goes_out_then_off()
        {
            GameObject node = _stage.Node("Cue");
            node.SetActive(false);
            var highlight = node.AddComponent<Highlight>();
            highlight.intensity = 1f;
            highlight.ease = 1f;  // long beside a slow machine's frame
            highlight.unscaledTime = true;
            node.SetActive(true);
            float first = highlight.Current;
            Assert.That(first, Is.LessThan(0.2f), "next to nothing as it comes on");
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.That(highlight.Current, Is.EqualTo(1f).Within(1e-3f), "whole once it has come in");
            M3trik.Unitytk.Contracts.Switching.Set(highlight, false);
            Assert.That(highlight.enabled, Is.True, "asked to go: it eases out, still on");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(highlight.Current, Is.LessThan(0.9f).And.GreaterThan(0f), "on its way out");
            yield return new WaitForSecondsRealtime(0.9f);
            Assert.That(highlight.enabled, Is.False, "gone: it switched itself off");
        }
    }
}
