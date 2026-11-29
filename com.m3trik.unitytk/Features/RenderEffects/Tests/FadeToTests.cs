using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary><see cref="FadeTo"/>: its Fade taken from where it stands to its opacity over its time, then held.</summary>
    public class FadeToTests
    {
        GameObject _node;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_node);

        [Test]
        public void A_fade_runs_from_where_it_stands_to_its_opacity_and_holds()
        {
            _node = new GameObject("LAMP");
            var fade = _node.AddComponent<Fade>();
            var to = _node.AddComponent<FadeTo>();
            to.alpha = 0f;
            to.seconds = 2f;
            fade.alpha = 0.8f;
            to.Play();
            Assert.That(to.Running && fade.enabled);
            to.Advance(1f);
            Assert.That(fade.alpha, Is.EqualTo(0.4f).Within(1e-5));
            to.Advance(5f);
            Assert.That(fade.alpha, Is.EqualTo(0f));
            Assert.That(to.Running, Is.False);
        }

        [Test]
        public void A_fade_takes_its_fades_rim_along_gives_it_its_shape_as_it_starts_and_an_even_one_after_fades_evenly()
        {
            // Added 2026-11-28: a ghost's shape is its fade's, so a later fade of the same part is the one its row outlines.
            _node = new GameObject("DOOR");
            var fade = _node.AddComponent<Fade>();
            var to = _node.AddComponent<FadeTo>();
            to.alpha = 0.2f;
            to.seconds = 2f;
            to.rim = 0.2f;
            to.falloff = 0.8f;
            to.inside = false;
            to.Play();
            Assert.That((fade.falloff, fade.inside), Is.EqualTo((0.8f, false)), "its grade's reach and its inside, as it starts");
            to.Advance(1f);
            Assert.That(fade.rim, Is.EqualTo(0.6f).Within(1e-5f), "the rim's share taken along with the opacity");
            to.Advance(5f);
            Assert.That((fade.alpha, fade.rim, fade.Shaped), Is.EqualTo((0.2f, 0.2f, true)));
            var even = _node.AddComponent<FadeTo>();
            even.alpha = 0f;
            even.seconds = 0f;
            even.Play();
            Assert.That((fade.rim, fade.inside, fade.Shaped), Is.EqualTo((1f, true, false)), "an even fade after it fades evenly");
            Assert.That(Fade.RimFor(0.2f, 0.8f), Is.EqualTo(0.25f).Within(1e-6f), "a rim at 0.8 as its middle reaches 0.2");
            Assert.That((Fade.RimFor(0.2f, -1f), Fade.RimFor(1f, 0.5f)), Is.EqualTo((1f, 1f)), "no edge, or nothing to fade: even");
        }

        [Test]
        public void A_fade_of_no_time_lands_at_once()
        {
            _node = new GameObject("LAMP");
            var fade = _node.AddComponent<Fade>();
            var to = _node.AddComponent<FadeTo>();
            to.alpha = 1f;
            to.seconds = 0f;
            fade.alpha = 0f;
            to.Play();
            Assert.That(fade.alpha, Is.EqualTo(1f));
            Assert.That(to.Running, Is.False);
        }
    }
}
