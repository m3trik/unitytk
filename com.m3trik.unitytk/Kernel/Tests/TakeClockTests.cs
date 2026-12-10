using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// What a model plays now, whatever plays it: a graph's clips with their times, weights and layers, a controller's,
    /// a director's and a legacy Animation's; and what is kept for a clip, found by it or by its name.
    /// </summary>
    public class TakeClockTests
    {
        readonly List<PlayingTake> _playing = new List<PlayingTake>();
        readonly List<Object> _made = new List<Object>();
        PlayableGraph _graph;
        GameObject _model;
        Animator _animator;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _model = new GameObject("Model");
            _animator = _model.AddComponent<Animator>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_graph.IsValid()) _graph.Destroy();
            foreach (Object made in _made) Object.DestroyImmediate(made, true);
            _made.Clear();
        }

        AnimationClip Clip(string name, float length = 1f, bool loops = false, bool legacy = false)
        {
            var clip = new AnimationClip { name = name, legacy = legacy };
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 1f));
            if (loops)
            {
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
            }
            _made.Add(clip);
            return clip;
        }

        AnimationClipPlayable Play(AnimationClip clip, double time)
        {
            AnimationClipPlayable playable = AnimationClipPlayable.Create(_graph, clip);
            playable.SetTime(time);
            return playable;
        }

        // A source that is a component: Edit Mode tells it nothing as it goes.
        sealed class Placed : MonoBehaviour, ITakeSource
        {
            public Animator Animator => GetComponentInParent<Animator>();
            public void Playing(List<PlayingTake> into) { }
        }

        sealed class Source : ITakeSource
        {
            public PlayableGraph graph;
            public Animator Animator { get; set; }
            public void Playing(List<PlayingTake> into) => TakeClock.Read(graph, Animator, into);
        }

        [Test]
        public void A_looping_clips_time_is_its_place_in_the_round_and_one_that_ended_stands_at_its_end()
        {
            PlayingTake round = PlayingTake.At(Clip("Round", 2f), 5.0, 1f, 0, true);
            Assert.That(round.time, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(round.cycle, Is.EqualTo(2));
            Assert.That(round.seconds, Is.EqualTo(5.0));
            Assert.That(round.ended, Is.False);

            PlayingTake once = PlayingTake.At(Clip("Once", 2f), 5.0, 1f, 0, false);
            Assert.That(once.time, Is.EqualTo(2f).Within(1e-5f));
            Assert.That(once.cycle, Is.Zero);
            Assert.That(once.ended, Is.True);
        }

        [Test]
        public void A_graphs_clips_are_read_with_their_times_weights_and_layers()
        {
            _graph = PlayableGraph.Create("test");
            AnimationLayerMixerPlayable layers = AnimationLayerMixerPlayable.Create(_graph, 2);
            AnimationMixerPlayable mix = AnimationMixerPlayable.Create(_graph, 3);
            AnimationClip a = Clip("A"), b = Clip("B"), over = Clip("Over", 1f, true);
            mix.ConnectInput(0, Play(a, 0.25), 0, 0.75f);
            mix.ConnectInput(1, Play(b, 0.5), 0, 0.25f);
            mix.ConnectInput(2, Play(Clip("Silent"), 0.5), 0, 0f);
            layers.ConnectInput(0, mix, 0, 1f);
            layers.ConnectInput(1, Play(over, 2.5), 0, 0.5f);
            AnimationPlayableOutput.Create(_graph, "out", _animator).SetSourcePlayable(layers);

            TakeClock.Read(_graph, _animator, _playing, 4);

            Assert.That(_playing.ConvertAll(t => t.clip), Is.EqualTo(new[] { a, b, over }), "one of no weight plays nowhere");
            Assert.That(_playing.ConvertAll(t => t.weight), Is.EqualTo(new[] { 0.75f, 0.25f, 0.5f }));
            Assert.That(_playing.ConvertAll(t => t.time), Is.EqualTo(new[] { 0.25f, 0.5f, 0.5f }).Within(1e-5f));
            Assert.That(_playing.ConvertAll(t => t.layer), Is.EqualTo(new[] { 4, 4, 5 }));

            _playing.Clear();
            TakeClock.Read(_graph, new GameObject("Other").AddComponent<Animator>(), _playing);
            Assert.That(_playing, Is.Empty, "it plays on another Animator");
            TakeClock.Read(default, _animator, _playing);
            Assert.That(_playing, Is.Empty, "no graph");
        }

        [Test]
        public void A_controllers_state_is_read_at_its_own_time_through_a_cross_fade()
        {
            AnimationClip a = Clip("A"), b = Clip("B");
            var controller = new AnimatorController { name = "Controller" };
            _made.Add(controller);
            controller.AddLayer("Base");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            _made.Add(machine);
            AnimatorState first = machine.AddState("A"), second = machine.AddState("B");
            _made.Add(first);
            _made.Add(second);
            first.motion = a;
            first.speed = 2f;
            second.motion = b;
            _animator.runtimeAnimatorController = controller;
            var clock = new TakeClock(_animator);

            _animator.Update(0f);
            _animator.Update(0.2f);
            clock.Read(_playing);
            Assert.That(_playing.ConvertAll(t => t.clip), Is.EqualTo(new[] { a }));
            Assert.That(_playing[0].time, Is.EqualTo(0.4f).Within(1e-3f), "at the state's own speed");

            _animator.CrossFadeInFixedTime("B", 0.2f);
            _animator.Update(0f);
            _animator.Update(0.1f);
            clock.Read(_playing);
            Assert.That(_playing.ConvertAll(t => t.clip), Is.EquivalentTo(new[] { a, b }));
            Assert.That(_playing[0].weight + _playing[1].weight, Is.EqualTo(1f).Within(1e-3f));

            _animator.enabled = false;
            clock.Read(_playing);
            Assert.That(_playing, Is.Empty, "an Animator that is off plays nothing");
        }

        [Test]
        public void A_graph_of_ones_own_is_read_over_the_rest_while_it_says_it_plays()
        {
            _graph = PlayableGraph.Create("own");
            AnimationClip clip = Clip("Own");
            AnimationPlayableOutput.Create(_graph, "out", _animator).SetSourcePlayable(Play(clip, 0.5));
            var source = new Source { graph = _graph, Animator = _animator };
            var clock = new TakeClock(_animator);
            TakeClock.Add(source);
            try
            {
                TakeClock.Add(source);  // once, however often it says so
                clock.Read(_playing);
                Assert.That(_playing.ConvertAll(t => t.clip), Is.EqualTo(new[] { clip }));
            }
            finally
            {
                TakeClock.Remove(source);
            }
            clock.Read(_playing);
            Assert.That(_playing, Is.Empty);
        }

        [Test]
        public void A_source_gone_without_a_word_is_counted_no_more()
        {
            var placed = new GameObject("Source").AddComponent<Placed>();
            placed.transform.SetParent(_animator.transform, false);
            TakeClock.Add(placed);
            Object.DestroyImmediate(placed.gameObject);
            Assert.DoesNotThrow(() => new TakeClock(_animator).Read(_playing));
            Assert.That(_playing, Is.Empty);
        }

        [Test]
        public void A_directors_graph_is_read_wherever_the_director_sits()
        {
            var asset = ScriptableObject.CreateInstance<OneClipAsset>();
            _made.Add(asset);
            asset.clip = Clip("Directed", 2f);
            asset.animator = _animator;
            var director = new GameObject("Director").AddComponent<PlayableDirector>();
            director.timeUpdateMode = DirectorUpdateMode.Manual;
            director.playableAsset = asset;
            var clock = new TakeClock(_animator);
            clock.Read(_playing);
            Assert.That(_playing, Is.Empty, "not playing yet");

            director.RebuildGraph();
            director.time = 1.5;
            director.Evaluate();
            clock.Read(_playing);

            Assert.That(_playing.ConvertAll(t => t.clip), Is.EqualTo(new[] { asset.clip }));
            Assert.That(_playing[0].time, Is.EqualTo(1.5f).Within(1e-4f));
            Object.DestroyImmediate(director.gameObject);
            clock.Read(_playing);
            Assert.That(_playing, Is.Empty, "its director gone");
        }

        [Test]
        public void A_legacy_animations_states_are_read_where_the_model_has_one()
        {
            Object.DestroyImmediate(_animator);
            AnimationClip once = Clip("Once", 1f, legacy: true), round = Clip("Round", 1f, legacy: true);
            round.wrapMode = WrapMode.Loop;
            var child = new GameObject("Body");
            child.transform.SetParent(_model.transform);
            var legacy = child.AddComponent<Animation>();
            legacy.AddClip(once, "Once");
            legacy.AddClip(round, "Round");
            legacy["Round"].enabled = true;
            legacy["Round"].weight = 1f;
            legacy["Round"].time = 2.25f;
            var clock = new TakeClock(_model.transform);

            clock.Read(_playing);

            Assert.That(_playing.ConvertAll(t => t.clip), Is.EqualTo(new[] { round }), "a state that is off plays nothing");
            Assert.That(_playing[0].time, Is.EqualTo(0.25f).Within(1e-4f));
            Assert.That(_playing[0].cycle, Is.EqualTo(2));
        }

        [Test]
        public void The_lower_layers_come_first_whatever_order_they_were_added_in()
        {
            Object.DestroyImmediate(_animator);
            var legacy = _model.AddComponent<Animation>();
            foreach (var (name, layer) in new[] { ("Top", 2), ("Base", 0), ("Middle", 1), ("Beside", 0) })
            {
                legacy.AddClip(Clip(name, 1f, legacy: true), name);
                legacy[name].layer = layer;
                legacy[name].enabled = true;
                legacy[name].weight = 1f;
            }

            new TakeClock(_model.transform).Read(_playing);

            Assert.That(_playing.ConvertAll(t => t.layer), Is.EqualTo(new[] { 0, 0, 1, 2 }));
            Assert.That(_playing.ConvertAll(t => t.clip.name), Is.EqualTo(new[] { "Base", "Beside", "Middle", "Top" }));
        }

        [Test]
        public void Reading_allocates_nothing()
        {
            _graph = PlayableGraph.Create("cost");
            AnimationLayerMixerPlayable layers = AnimationLayerMixerPlayable.Create(_graph, 8);
            for (int i = 0; i < 8; i++) layers.ConnectInput(i, Play(Clip("C" + i), 0.5), 0, 1f);
            AnimationPlayableOutput.Create(_graph, "out", _animator).SetSourcePlayable(layers);
            for (int i = 0; i < 3; i++)
            {
                _playing.Clear();
                TakeClock.Read(_graph, _animator, _playing);
            }
            _playing.Clear();
            Assert.That(() => TakeClock.Read(_graph, _animator, _playing), Is.Not.AllocatingGCMemory());
            Assert.That(_playing.Count, Is.EqualTo(8));
        }

        [Test]
        public void Directors_are_looked_for_once_for_every_clock()
        {
            Animator other = new GameObject("Other").AddComponent<Animator>();
            TakeClock first = new TakeClock(_animator), second = new TakeClock(other);
            first.Read(_playing);
            first.Read(_playing);
            Assert.That(second.Animator, Is.EqualTo(other));
            Assert.That(() => second.Read(_playing), Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void What_is_kept_for_a_clip_is_found_by_the_clip_or_one_of_its_name()
        {
            AnimationClip shot = Clip("Shot_A"), copy = Clip("shot_a"), other = Clip("Other");
            var kept = new ClipLookup<string>();
            kept.Keep(shot, "cues");
            kept.Keep(null, "nothing");
            Assert.That(kept.Of(shot), Is.EqualTo("cues"));
            Assert.That(kept.Of(copy), Is.EqualTo("cues"), "a duplicate of it");
            Assert.That(kept.Of(other), Is.Null);
            Assert.That(kept.Of(null), Is.Null);
        }

        [Test]
        public void A_clips_name_is_found_lower_cased_as_the_formats_guide_does()
        {
            // The Kelvin sign lower-cases to 'k' (str.lower, toLowerCase); upper-casing, as OrdinalIgnoreCase does, parts them.
            AnimationClip kelvin = Clip("Key"), plain = Clip("KEY");
            var kept = new ClipLookup<string>();
            kept.Keep(kelvin, "cues");
            Assert.That(kept.Of(plain), Is.EqualTo("cues"));
        }
    }
}
