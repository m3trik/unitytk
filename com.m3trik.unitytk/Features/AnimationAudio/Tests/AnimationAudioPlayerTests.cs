using System.Collections.Generic;
using System.Linq;
using System.Threading;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace M3trik.Unitytk.AnimationAudio.Tests
{
    /// <summary>
    /// The player keeps its sounds in time with the clips it is told play: each cue from its offset to its stop on a
    /// source of its own; a clip seeked into is heard from there as it plays on, one scrubbed is silent, one that stands
    /// holds its sounds, one that has ended lets them play out and one that plays no more stops them; and a loop's every
    /// round. An Animator's cut and cross-fade and a legacy Animation reach it through its own clock.
    /// </summary>
    public class AnimationAudioPlayerTests
    {
        readonly List<PlayingTake> _playing = new List<PlayingTake>();
        readonly List<Object> _made = new List<Object>();
        GameObject _actor;
        AnimationAudioPlayer _player;
        AnimationClip _intro, _outro;
        AudioClip _hum, _door;

        [SetUp]
        public void SetUp()
        {
            _actor = Made(new GameObject("Actor"));
            _player = _actor.AddComponent<AnimationAudioPlayer>();
            _intro = Clip("Intro", 2f);
            _outro = Clip("Outro", 2f);
            _hum = Made(AudioClip.Create("hum", 8000 * 6, 1, 8000, false));
            _door = Made(AudioClip.Create("door", 8000, 1, 8000, false));
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _made.Count - 1; i >= 0; i--) Object.DestroyImmediate(_made[i], true);
            _made.Clear();
        }

        T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        AnimationClip Clip(string name, float length, bool legacy = false)
        {
            var clip = Made(new AnimationClip { name = name, legacy = legacy });
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 1f));
            return clip;
        }

        void Cue(AnimationClip clip, AudioClip sound, float time, float stop = 0f, float offset = 0f)
        {
            _player.cues.Add(new AnimationCue { clip = clip, sound = sound, time = time, stop = stop, offset = offset });
            _player.Refresh();
        }

        // One frame: each clip given, this far into its play.
        void At(params (AnimationClip clip, double seconds)[] takes)
        {
            _playing.Clear();
            foreach (var (clip, seconds) in takes) _playing.Add(PlayingTake.At(clip, seconds, 1f, 0, false));
            _player.Follow(_playing);
        }

        // The clip played from one time to another, ten frames a second.
        void Play(AnimationClip clip, double from, double to, bool loops = false)
        {
            for (int frame = 0; from + frame * 0.1 <= to + 1e-6; frame++)
            {
                _playing.Clear();
                _playing.Add(PlayingTake.At(clip, from + frame * 0.1, 1f, 0, loops));
                _player.Follow(_playing);
            }
        }

        AudioSource[] Voices() => _actor.GetComponents<AudioSource>().Where(s => s.hideFlags != HideFlags.None).ToArray();

        AudioSource Voice(AudioClip sound) => Voices().Single(s => s.isPlaying && s.clip == sound);

        // -- a cue ----------------------------------------------------------------------

        [Test]
        public void A_cue_plays_from_its_offset_when_its_clip_reaches_it_until_its_stop()
        {
            Cue(_intro, _hum, 0.25f, 0.95f, 0.5f);
            Play(_intro, 0.0, 0.2);
            Assert.That(_player.Playing, Is.Zero, "not reached");
            At((_intro, 0.3));
            Assert.That(_player.IsPlaying(_hum), Is.True);
            Assert.That(Voice(_hum).time, Is.EqualTo(0.5f).Within(0.02f), "half a second into the sound");
            Assert.That(_actor.GetComponent<AudioSource>().isPlaying, Is.False, "the player's own source only holds the settings");
            Play(_intro, 0.4, 0.9);
            Assert.That(_player.IsPlaying(_hum), Is.True, "still before its stop");
            At((_intro, 1.0));
            Assert.That(_player.Playing, Is.Zero);
            Assert.That(Voices().Any(s => s.isPlaying), Is.False);
        }

        [Test]
        public void Sounds_overlap_the_projects_own_beside_the_delivered_and_each_stops_alone()
        {
            Cue(_intro, _hum, 0.1f);
            _player.added.Add(new AnimationCue { clip = _intro, sound = _door, time = 0.2f, stop = 0.45f });
            _player.Refresh();
            Play(_intro, 0.0, 0.4);
            Assert.That(_player.Playing, Is.EqualTo(2));
            At((_intro, 0.5));
            Assert.That(_player.IsPlaying(_door), Is.False);
            Assert.That(_player.IsPlaying(_hum), Is.True);
            At((_intro, 0.6));
            Assert.That(Voices().Length, Is.EqualTo(2), "a source is used again, never a third made");
        }

        [Test]
        public void A_sound_plays_with_the_players_own_sources_settings_and_its_volume()
        {
            var source = _actor.GetComponent<AudioSource>();
            source.spatialBlend = 0.25f;
            source.volume = 0.5f;
            _player.volume = 0.5f;
            Cue(_intro, _hum, 0.05f);
            Play(_intro, 0.0, 0.1);
            Assert.That(Voice(_hum).spatialBlend, Is.EqualTo(0.25f));
            Assert.That(Voice(_hum).volume, Is.EqualTo(0.25f));
        }

        // -- where its clip is ------------------------------------------------------------

        [Test]
        public void A_clip_seeked_into_a_cue_is_heard_from_there_as_it_plays_on()
        {
            Cue(_intro, _hum, 0.5f, 1.9f, 0.25f);
            Play(_intro, 0.0, 0.2);
            At((_intro, 1.2));
            Assert.That(_player.Playing, Is.Zero, "a jump alone is a scrub: silent");
            At((_intro, 1.3));
            Assert.That(Voice(_hum).time, Is.EqualTo(0.25f + 0.8f).Within(0.02f), "0.8 s of it have passed");
        }

        [Test]
        public void A_clip_begun_part_way_in_plays_what_it_is_in_the_middle_of_and_nothing_that_is_over()
        {
            Cue(_intro, _hum, 0.2f, 1.9f);
            Cue(_intro, _door, 0.1f, 0.4f);
            Play(_intro, 1.0, 1.1);
            Assert.That(_player.IsPlaying(_door), Is.False);
            Assert.That(Voice(_hum).time, Is.EqualTo(0.9f).Within(0.02f));
        }

        [Test]
        public void A_clip_stepped_back_or_reversed_stops_its_sounds()
        {
            Cue(_intro, _hum, 0.1f);
            Play(_intro, 0.0, 0.5);
            Assert.That(_player.IsPlaying(_hum), Is.True);
            for (double at = 0.4; at > 0.0; at -= 0.1)
            {
                At((_intro, at));
                Assert.That(_player.Playing, Is.Zero, "reversed: silent");
            }
        }

        [Test]
        public void A_clip_that_stands_holds_its_sounds_and_goes_on_with_them()
        {
            Cue(_intro, _hum, 0.1f);
            Play(_intro, 0.0, 0.5);
            AudioSource voice = Voice(_hum);
            At((_intro, 0.5));
            Assert.That(voice.isPlaying, Is.True, "one frame with no step is a slow Animator's, not a pause");
            Thread.Sleep(150);
            At((_intro, 0.5));
            Assert.That(voice.isPlaying, Is.False);
            Assert.That(_player.IsPlaying(_hum), Is.True, "held, not ended");
            At((_intro, 0.6));
            Assert.That(voice.isPlaying, Is.True);
        }

        [Test]
        public void A_clip_that_has_ended_lets_its_sounds_play_on_and_one_that_plays_no_more_stops_them()
        {
            Cue(_intro, _hum, 1.8f);
            Play(_intro, 0.0, 2.0);
            Thread.Sleep(150);
            At((_intro, 2.0));
            Assert.That(Voice(_hum).isPlaying, Is.True, "it stands at its end: the sound goes on past it");
            At();
            Assert.That(_player.Playing, Is.Zero);
        }

        [Test]
        public void A_clip_its_player_ends_short_lets_each_sound_go_on_to_its_stop()
        {
            Cue(_intro, _hum, 0.1f, 0.65f);
            Play(_intro, 0.0, 0.4);
            PlayingTake cut = PlayingTake.At(_intro, 0.5, 1f, 0, false);
            cut.ended = true;
            for (int i = 0; i < 2; i++)
            {
                _playing.Clear();
                _playing.Add(cut);
                _player.Follow(_playing);
                Assert.That(_player.IsPlaying(_hum), Is.True, "0.15 s of it are left");
            }
        }

        [Test]
        public void A_loop_plays_its_cue_each_round_and_a_sound_across_its_end_stops_in_the_round_it_began()
        {
            AnimationClip loop = Clip("Loop", 1f);
            Cue(loop, _door, 0.2f, 0.4f);
            Cue(loop, _hum, 0.85f, 1f);
            int rounds = 0, across = 0;
            bool was = false;
            for (int frame = 0; frame <= 30; frame++)
            {
                Play(loop, frame * 0.1, frame * 0.1, true);
                bool now = _player.IsPlaying(_door);
                if (now && !was) rounds++;
                was = now;
                if (_player.IsPlaying(_hum)) across++;
            }
            Assert.That(rounds, Is.EqualTo(3));
            Assert.That(across, Is.EqualTo(3), "heard on the frame before each round's end, and stopped at it");
        }

        [Test]
        public void One_clip_playing_twice_at_once_keeps_each_ones_sounds_apart()
        {
            Cue(_intro, _hum, 0.1f, 1f);
            for (int frame = 0; frame <= 5; frame++) At((_intro, frame * 0.1), (_intro, 1.0 + frame * 0.1));
            Assert.That(_player.Playing, Is.EqualTo(1), "the one past its stop plays none");
            At((_intro, 0.6));
            Assert.That(_player.Playing, Is.EqualTo(1), "and leaves with nothing of the other's");
        }

        // -- what else it is asked --------------------------------------------------------

        [Test]
        public void It_says_which_clips_it_plays_and_when_each_sound_starts()
        {
            Cue(_intro, _hum, 0.5f, 1f);
            Assert.That(_player.Plays(_intro), Is.True);
            Assert.That(_player.Plays(_outro), Is.False);
            var changes = new List<TakeChange>();
            _player.Changes(_intro, changes);
            _player.Changes(_outro, changes);
            Assert.That(changes.Single().from, Is.EqualTo(0.5f));
            Assert.That(changes.Single().until, Is.EqualTo(0.5f), "a sound plays on past a clip cut behind it");
            Assert.That(changes.Single().node == null, "it is no object's");
        }

        [Test]
        public void Let_go_of_in_edit_mode_it_leaves_the_model_as_it_was()
        {
            Cue(_intro, _hum, 0.1f);
            Play(_intro, 0.0, 0.3);
            Assert.That(Voices(), Is.Not.Empty);
            _player.Rest();
            Assert.That(_player.Playing, Is.Zero);
            Assert.That(_actor.GetComponents<AudioSource>().Length, Is.EqualTo(1), "its own alone");
        }

        [Test]
        public void Following_a_clip_allocates_nothing_between_its_cues()
        {
            Cue(_intro, _hum, 0.1f);
            Play(_intro, 0.0, 0.3);
            _playing.Clear();
            _playing.Add(PlayingTake.At(_intro, 0.35, 1f, 0, false));
            Assert.That(() => _player.Follow(_playing), Is.Not.AllocatingGCMemory());
            Assert.That(_player.IsPlaying(_hum), Is.True);
        }

        // -- what plays the clips -----------------------------------------------------------

        Animator Controlled(out AnimatorStateTransition cut)
        {
            var controller = Made(new AnimatorController { name = "Controller" });
            controller.AddLayer("Base Layer");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState intro = machine.AddState("Intro"), outro = machine.AddState("Outro");
            intro.motion = _intro;
            outro.motion = _outro;
            cut = intro.AddTransition(outro);
            cut.hasExitTime = true;
            cut.exitTime = 1f;
            cut.hasFixedDuration = true;
            cut.duration = 0f;
            var animator = _actor.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.Update(0f);
            _player.Follow();
            return animator;
        }

        void Step(Animator animator, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                animator.Update(0.1f);
                _player.Follow();
            }
        }

        [Test]
        public void At_an_animators_cut_the_next_clip_plays_the_sound_on()
        {
            // As a delivery states a sound across a cut: the first take stops it at its end, the next plays it on.
            Cue(_intro, _hum, 0.5f, 2f);
            Cue(_outro, _hum, 0f, 1f, 1.5f);
            Animator animator = Controlled(out _);
            Step(animator, 10);
            Assert.That(_player.IsPlaying(_hum), Is.True);
            Step(animator, 12);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Outro"), Is.True, "the cut was taken");
            Assert.That(_player.Playing, Is.EqualTo(1), "the first clip's stopped, the next clip's playing");
            Assert.That(Voice(_hum).time, Is.GreaterThanOrEqualTo(1.5f - 0.01f), "from the offset its cue states");
            Step(animator, 10);
            Assert.That(_player.Playing, Is.Zero, "at the next clip's own stop");
        }

        [TestCase(1f)]
        [TestCase(2f)]
        public void A_looping_state_plays_its_cue_each_round_at_its_own_speed(float speed)
        {
            UnityEditor.AnimationClipSettings settings = UnityEditor.AnimationUtility.GetAnimationClipSettings(_intro);
            settings.loopTime = true;
            UnityEditor.AnimationUtility.SetAnimationClipSettings(_intro, settings);
            Cue(_intro, _door, 0.5f, 0.9f);
            Animator animator = Controlled(out AnimatorStateTransition cut);
            cut.exitTime = 100f;
            animator.speed = speed;
            int rounds = 0;
            bool was = false;
            for (int frame = 0; frame < 60 / speed; frame++)
            {
                Step(animator, 1);
                bool now = _player.IsPlaying(_door);
                if (now && !was) rounds++;
                was = now;
            }
            Assert.That(rounds, Is.EqualTo(3), "six seconds of a clip of two");
        }

        [Test]
        public void A_cross_fade_keeps_both_clips_sounds_until_the_first_is_gone()
        {
            Cue(_intro, _hum, 0.1f);
            Cue(_outro, _door, 0.1f);
            Animator animator = Controlled(out _);
            Step(animator, 5);
            animator.CrossFadeInFixedTime("Outro", 0.5f);
            Step(animator, 3);
            Assert.That(animator.IsInTransition(0), Is.True, "mid-fade");
            Assert.That(_player.IsPlaying(_hum) && _player.IsPlaying(_door), Is.True);
            Step(animator, 5);
            Assert.That(_player.IsPlaying(_hum), Is.False);
            animator.enabled = false;
            _player.Follow();
            Assert.That(_player.Playing, Is.Zero, "an Animator that is off plays nothing");
        }

        [Test]
        public void A_legacy_animations_clip_plays_its_cues_and_stopping_it_stops_them()
        {
            AnimationClip swing = Clip("Swing", 2f, legacy: true);
            Cue(swing, _hum, 0.15f);
            var legacy = _actor.AddComponent<Animation>();
            legacy.AddClip(swing, swing.name);
            legacy.Play(swing.name);
            for (int frame = 0; frame <= 3; frame++)
            {
                legacy[swing.name].time = frame * 0.1f;
                legacy.Sample();
                _player.Follow();
            }
            Assert.That(_player.IsPlaying(_hum), Is.True);
            legacy.Stop(swing.name);
            _player.Follow();
            Assert.That(_player.IsPlaying(_hum), Is.False);
        }
    }
}
