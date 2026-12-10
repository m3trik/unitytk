using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// A <see cref="RenderEffectsPlayer"/> in Play Mode, where Unity calls it: it follows the clip that plays frame by
    /// frame, and a model switched off or destroyed while one plays is left clean, what it hid there again once it is back.
    /// </summary>
    public class RenderEffectsPlayerPlayModeTests
    {
        Stage _stage;
        GameObject _model, _door, _lamp;
        Animation _animation;
        Fade _fade;

        [SetUp]
        public void SetUp()
        {
            _stage = new Stage();
            _model = _stage.Node("Model");
            _door = _stage.Node("Door", _model.transform);
            _lamp = _stage.Node("Lamp", _model.transform);
            _fade = _door.AddComponent<Fade>();
            var clip = _stage.Made(new AnimationClip { name = "Open", legacy = true, wrapMode = WrapMode.ClampForever });
            clip.SetCurve("Door", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.4f, 1f));
            _animation = _model.AddComponent<Animation>();
            _animation.playAutomatically = false;
            _animation.AddClip(clip, clip.name);
            var player = _model.AddComponent<RenderEffectsPlayer>();
            player.curves.Add(new EffectCurve { clip = clip, target = _fade, channel = EffectChannel.Opacity, curve = AnimationCurve.Linear(0f, 1f, 0.4f, 0f) });
            player.curves.Add(new EffectCurve { clip = clip, target = _lamp.transform, channel = EffectChannel.Visibility, curve = AnimationCurve.Constant(0f, 0.4f, 0f) });
            player.Refresh();
        }

        [TearDown]
        public void TearDown() => _stage.Dispose();

        [UnityTest]
        public IEnumerator It_follows_the_clip_that_plays_and_rests_as_it_stops()
        {
            _animation.Play("Open");
            yield return null;
            yield return null;
            Assert.That(_lamp.activeSelf, Is.False, "hidden from the clip's start");
            float before = _fade.alpha;
            yield return new WaitForSeconds(0.15f);
            Assert.That(_fade.alpha, Is.LessThan(before).And.EqualTo(1f - _door.transform.localPosition.x).Within(1e-3f), "in time with the motion");
            yield return new WaitForSeconds(0.4f);
            Assert.That(_fade.alpha, Is.EqualTo(0f).Within(1e-4f), "where the clip ends");
            _animation.Stop();
            yield return null;
            yield return null;
            Assert.That(_fade.alpha, Is.EqualTo(1f), "nothing plays: as it was");
            Assert.That(_lamp.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator A_model_switched_off_while_a_clip_plays_is_whole_once_it_is_back()
        {
            _animation.Play("Open");
            yield return new WaitForSeconds(0.1f);
            Assert.That(_lamp.activeSelf, Is.False, "premise: the clip hides it");
            _model.SetActive(false);
            Assert.That(_fade.alpha, Is.EqualTo(1f), "off: it plays nothing");
            yield return null;
            _model.SetActive(true);
            _animation.Stop();
            yield return null;
            yield return null;
            Assert.That(_lamp.activeSelf, Is.True);
            Assert.That(_fade.alpha, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator A_model_destroyed_while_a_clip_plays_goes_without_a_word()
        {
            _animation.Play("Open");
            yield return new WaitForSeconds(0.1f);
            Object.Destroy(_model);
            yield return null;
            yield return null;
            Assert.That(_model == null, Is.True);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
