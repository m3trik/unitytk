using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.AnimationAudio.Tests
{
    /// <summary>
    /// An <see cref="AnimationAudioPlayer"/> in Play Mode, where sound runs on its own clock: a sound plays past its clip's
    /// end to its stop, a paused game holds it, and a model switched off or destroyed takes its sounds with it.
    /// </summary>
    public class AnimationAudioPlayerPlayModeTests
    {
        GameObject _model;
        Animation _animation;
        AnimationAudioPlayer _player;
        AnimationClip _clip;
        AudioClip _hum;
        float _scale;

        [SetUp]
        public void SetUp()
        {
            _scale = Time.timeScale;
            _model = new GameObject("Model", typeof(AudioListener));
            _clip = new AnimationClip { name = "Open", legacy = true, wrapMode = WrapMode.ClampForever };
            _clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.3f, 1f));
            _hum = AudioClip.Create("hum", 8000 * 6, 1, 8000, false);
            _animation = _model.AddComponent<Animation>();
            _animation.playAutomatically = false;
            _animation.AddClip(_clip, _clip.name);
            _player = _model.AddComponent<AnimationAudioPlayer>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _scale;
            AudioListener.pause = false;
            foreach (Object made in new Object[] { _model, _clip, _hum })
                if (made != null) Object.DestroyImmediate(made);
        }

        void Cue(float time, float stop)
        {
            _player.cues.Add(new AnimationCue { clip = _clip, sound = _hum, time = time, stop = stop });
            _player.Refresh();
        }

        AudioSource Voice() => _model.GetComponents<AudioSource>().Single(s => s.clip == _hum);

        [UnityTest]
        public IEnumerator A_sound_plays_past_its_clips_end_to_its_stop()
        {
            Cue(0.1f, 0.6f);
            _animation.Play("Open");
            yield return new WaitForSeconds(0.4f);
            Assert.That(_player.IsPlaying(_hum), Is.True, "the clip has ended, the sound has not");
            yield return new WaitForSeconds(0.5f);
            Assert.That(_player.Playing, Is.Zero, "past its stop");
        }

        [UnityTest]
        public IEnumerator A_paused_game_holds_it_and_it_goes_on_from_there()
        {
            _clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 3f, 1f));
            Cue(0.05f, 0f);
            _animation.Play("Open");
            yield return new WaitForSeconds(0.2f);
            Time.timeScale = 0f;
            yield return new WaitForSecondsRealtime(0.3f);
            float held = Voice().time;
            Assert.That(held, Is.GreaterThan(0f), "premise: it was heard");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(_player.IsPlaying(_hum), Is.True, "held, not over");
            Assert.That(Voice().time, Is.EqualTo(held).Within(1e-3f));
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(Voice().time, Is.GreaterThan(held));
        }

        [UnityTest]
        public IEnumerator A_game_whose_sound_is_paused_keeps_it()
        {
            _clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 3f, 1f));
            Cue(0.05f, 0f);
            _animation.Play("Open");
            yield return new WaitForSeconds(0.2f);
            AudioListener.pause = true;
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(_player.IsPlaying(_hum), Is.True);
            AudioListener.pause = false;
            yield return null;
            yield return null;
            Assert.That(_player.IsPlaying(_hum), Is.True, "the same sound goes on");
            Assert.That(Voice().isPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator A_model_switched_off_or_destroyed_takes_its_sounds_with_it()
        {
            Cue(0.05f, 0f);
            _animation.Play("Open");
            yield return new WaitForSeconds(0.15f);
            Assert.That(_player.Playing, Is.EqualTo(1), "premise: it sounds");
            _model.SetActive(false);
            Assert.That(_player.Playing, Is.Zero);
            _model.SetActive(true);
            _animation.Play("Open");
            yield return new WaitForSeconds(0.15f);
            Assert.That(_player.Playing, Is.EqualTo(1), "and has them again");
            Object.Destroy(_model);
            yield return null;
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }
    }
}
