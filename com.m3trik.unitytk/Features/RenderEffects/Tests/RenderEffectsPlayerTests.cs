using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace M3trik.Unitytk.RenderEffects.Tests
{
    /// <summary>
    /// The player sets each effect's value as the clips it is told play state it: weighed within a layer, each layer over
    /// those below, back as it was once none states it, and never over what a script has set since; a visibility switches
    /// the object itself. And where a record's curves land in a model's clips: a take that states nothing shows its values
    /// at rest, one that only holds what the take before left says so, two keys at one time are a jump, and a USD's takes
    /// are stretches of one clip.
    /// </summary>
    public class RenderEffectsPlayerTests
    {
        readonly List<PlayingTake> _playing = new List<PlayingTake>();
        Stage _stage;
        GameObject _model;
        RenderEffectsPlayer _player;
        AnimationClip _a, _b;
        Fade _fade;
        Transform _door;

        [SetUp]
        public void SetUp()
        {
            _stage = new Stage();
            _model = _stage.Node("Model");
            _player = _model.AddComponent<RenderEffectsPlayer>();
            _a = Clip("A", 2f);
            _b = Clip("B", 2f);
            _fade = _stage.Node("Box", _model.transform).AddComponent<Fade>();
            _door = _stage.Node("Door", _model.transform).transform;
        }

        [TearDown]
        public void TearDown() => _stage.Dispose();

        AnimationClip Clip(string name, float length)
        {
            var clip = _stage.Made(new AnimationClip { name = name });
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, length, 1f));
            return clip;
        }

        void Curve(AnimationClip clip, Component target, EffectChannel channel, AnimationCurve curve, bool held = false)
        {
            _player.curves.Add(new EffectCurve { clip = clip, target = target, channel = channel, curve = curve, held = held });
            _player.Refresh();
        }

        static AnimationCurve Held(float value) => new AnimationCurve(new Keyframe(0f, value));

        static PlayingTake Take(AnimationClip clip, double seconds, float weight = 1f, int layer = 0, bool overlaid = false)
        {
            PlayingTake take = PlayingTake.At(clip, seconds, weight, layer, false);
            take.overlaid = overlaid;
            return take;
        }

        void Show(params PlayingTake[] takes)
        {
            _playing.Clear();
            _playing.AddRange(takes);
            _player.Follow(_playing);
        }

        // -- what it shows ----------------------------------------------------------------

        [Test]
        public void A_value_follows_its_clip_either_way_and_is_as_it_was_once_none_states_it()
        {
            _fade.alpha = 0.8f;
            Curve(_a, _fade, EffectChannel.Opacity, AnimationCurve.Linear(0f, 1f, 2f, 0f));
            Show(Take(_a, 1.5));
            Assert.That(_fade.alpha, Is.EqualTo(0.25f).Within(1e-5f));
            Show(Take(_a, 0.5));
            Assert.That(_fade.alpha, Is.EqualTo(0.75f).Within(1e-5f), "a step back");
            Show(Take(_b, 0.5));
            Assert.That(_fade.alpha, Is.EqualTo(0.8f), "a clip that states nothing of it");
            Show(Take(_a, 1.0));
            Show();
            Assert.That(_fade.alpha, Is.EqualTo(0.8f), "nothing plays");
        }

        [Test]
        public void Clips_mix_by_weight_in_a_layer_and_a_layer_shows_over_those_below()
        {
            Curve(_a, _fade, EffectChannel.Opacity, Held(0f));
            Curve(_b, _fade, EffectChannel.Opacity, Held(0.5f));
            Show(Take(_a, 0.0, 0.25f), Take(_b, 0.0, 0.75f));
            Assert.That(_fade.alpha, Is.EqualTo(0.375f).Within(1e-5f), "a cross-fade");
            Show(Take(_a, 0.0, 0.5f));
            Assert.That(_fade.alpha, Is.EqualTo(0.5f).Within(1e-5f), "half of it, and half of what is below: at rest, 1");
            Show(Take(_a, 0.0), Take(_b, 0.0, 0.5f, 1));
            Assert.That(_fade.alpha, Is.EqualTo(0.25f).Within(1e-5f), "half a layer over a whole one");
            Show(Take(_a, 0.0), Take(_b, 0.0, 1f, 1));
            Assert.That(_fade.alpha, Is.EqualTo(0.5f).Within(1e-5f), "the top one alone");
        }

        [Test]
        public void What_a_script_sets_stands_until_the_take_moves_the_value_and_after_the_take_is_gone()
        {
            var track = _stage.Node("Led", _model.transform).AddComponent<EmissionTrack>();
            track.weight = 0f;
            var jump = new AnimationCurve(new Keyframe(0f, 0f, 0f, float.PositiveInfinity), new Keyframe(1f, 1f, float.PositiveInfinity, 0f));
            Curve(_a, track, EffectChannel.Emission, jump);
            Show(Take(_a, 0.2));
            track.weight = 0.7f;
            Show(Take(_a, 0.4));
            Assert.That(track.weight, Is.EqualTo(0.7f), "the take has not moved it since");
            Show(Take(_a, 1.2));
            Assert.That(track.weight, Is.EqualTo(1f));
            track.weight = 0.3f;
            Show();
            Assert.That(track.weight, Is.EqualTo(0.3f), "set since: not put back over it");
        }

        [Test]
        public void A_visibility_switches_the_object_and_never_the_players_own()
        {
            Curve(_a, _door, EffectChannel.Visibility, new AnimationCurve(new Keyframe(0f, 1f, 0f, float.PositiveInfinity),
                                                                         new Keyframe(1f, 0f, float.PositiveInfinity, 0f)));
            Curve(_a, _model.transform, EffectChannel.Visibility, Held(0f));
            Show(Take(_a, 0.5));
            Assert.That(_door.gameObject.activeSelf, Is.True);
            Show(Take(_a, 1.0));
            Assert.That(_door.gameObject.activeSelf, Is.False);
            Assert.That(_model.activeSelf, Is.True, "it would switch itself off and never come back");
            Show();
            Assert.That(_door.gameObject.activeSelf, Is.True, "as it was");
        }

        [Test]
        public void A_visibility_never_switches_off_what_animates_the_model()
        {
            Transform body = _stage.Node("Body", _door).transform;
            body.gameObject.AddComponent<Animator>();
            Curve(_a, _door, EffectChannel.Visibility, Held(0f));
            Show(Take(_a, 0.5));
            Assert.That(_door.gameObject.activeSelf, Is.True, "with its Animator off nothing plays, so it would come back and go, over and over");
            Transform hinge = _stage.Node("Hinge", _door).transform;
            Curve(_a, hinge, EffectChannel.Visibility, Held(0f));
            Show(Take(_a, 0.5));
            Assert.That(hinge.gameObject.activeSelf, Is.False, "one beside it is switched as ever");
        }

        [Test]
        public void Let_go_of_once_it_is_destroyed_it_puts_back_what_it_showed()
        {
            _fade.alpha = 0.8f;
            Curve(_a, _fade, EffectChannel.Opacity, Held(0.25f));
            Curve(_a, _door, EffectChannel.Visibility, Held(0f));
            Show(Take(_a, 0.5));
            Object.DestroyImmediate(_player);
            _player.Rest();
            Assert.That(_fade.alpha, Is.EqualTo(0.8f));
            Assert.That(_door.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void An_objects_hidden_state_at_rest_comes_back_too()
        {
            _door.gameObject.SetActive(false);
            Curve(_a, _door, EffectChannel.Visibility, Held(1f));
            Show(Take(_a, 0.5));
            Assert.That(_door.gameObject.activeSelf, Is.True);
            _player.Rest();
            Assert.That(_door.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void Where_clips_are_laid_one_over_another_one_that_only_holds_leaves_the_others_as_they_are()
        {
            Curve(_a, _fade, EffectChannel.Opacity, AnimationCurve.Linear(0f, 1f, 2f, 0f));
            Curve(_b, _fade, EffectChannel.Opacity, Held(0f), held: true);
            Show(Take(_a, 0.5, overlaid: true), Take(_b, 0.5, layer: 1, overlaid: true));
            Assert.That(_fade.alpha, Is.EqualTo(0.75f).Within(1e-5f), "the take's own order is not the one they are played in");
            Show(Take(_b, 0.5));
            Assert.That(_fade.alpha, Is.EqualTo(0f), "played by itself, it shows what its take shows");
        }

        [Test]
        public void Every_channel_sets_its_own_value()
        {
            var highlight = _stage.Node("Glow", _model.transform).AddComponent<Highlight>();
            var track = _stage.Node("Led", _model.transform).AddComponent<EmissionTrack>();
            highlight.intensity = 0f;
            Curve(_a, highlight, EffectChannel.Highlight, Held(0.5f));
            Curve(_a, track, EffectChannel.Emission, Held(0.4f));
            Curve(_a, track, EffectChannel.TintRed, Held(0.1f));
            Curve(_a, track, EffectChannel.TintGreen, Held(0.2f));
            Curve(_a, track, EffectChannel.TintBlue, Held(0.3f));
            Show(Take(_a, 0.0));
            Assert.That(highlight.intensity, Is.EqualTo(0.5f));
            Assert.That(track.weight, Is.EqualTo(0.4f));
            Stage.AssertRgb(track.tint, new Color(0.1f, 0.2f, 0.3f), "channel by channel");
        }

        [Test]
        public void It_says_which_clips_it_plays_and_what_each_changes()
        {
            Curve(_a, _fade, EffectChannel.Opacity, AnimationCurve.Linear(0.5f, 1f, 1.5f, 0f));
            Curve(_a, _door, EffectChannel.Visibility, new AnimationCurve(new Keyframe(0f, 1f, 0f, float.PositiveInfinity),
                                                                         new Keyframe(1f, 0f, float.PositiveInfinity, 0f)));
            Curve(_b, _fade, EffectChannel.Opacity, Held(0f), held: true);
            Assert.That(_player.Plays(_a) && _player.Plays(_b), Is.True, "a value held all along too");
            var changes = new List<TakeChange>();
            _player.Changes(_b, changes);
            Assert.That(changes, Is.Empty);
            _player.Changes(_a, changes);
            Assert.That(changes.Select(c => (c.node, c.from, c.until)),
                        Is.EqualTo(new[] { (_fade.transform, 0.5f, 1.5f), (_door, 1f, 1f) }), "a fade takes its time, a switch none");
        }

        [Test]
        public void Following_allocates_nothing()
        {
            Curve(_a, _fade, EffectChannel.Opacity, AnimationCurve.Linear(0f, 1f, 2f, 0f));
            Curve(_b, _fade, EffectChannel.Opacity, Held(0.5f));
            Show(Take(_a, 0.1, 0.5f), Take(_b, 0.1, 0.5f));
            _playing.Clear();
            _playing.Add(Take(_a, 0.2, 0.5f));
            _playing.Add(Take(_b, 0.2, 0.5f));
            Assert.That(() => _player.Follow(_playing), Is.Not.AllocatingGCMemory());
        }

        // -- where a record's curves land ---------------------------------------------------

        // The model's curves of record, over spans; nothing left out.
        List<EffectCurve> Place(string record, params TakeSpan[] spans)
        {
            var problems = new List<string>();
            List<EffectCurve> placed = DeliveredEffects.Place(_model.transform, DeliveredEffects.Parse(Json.Parse(record, false)),
                                                              new PureRecordSource().Objects(_model.transform, null), spans.ToList(),
                                                              _stage.Host, new EffectParts(), problems);
            Assert.That(problems, Is.Empty);
            return placed;
        }

        static TakeSpan Whole(AnimationClip clip, float length = 2f) => new TakeSpan { clip = clip, take = clip.name, length = length, slack = 1f / 60f };

        [Test]
        public void A_take_that_states_nothing_shows_the_value_at_rest_where_the_one_before_left_it_elsewhere()
        {
            AnimationClip c = Clip("C", 2f);
            List<EffectCurve> placed = Place(EffectsFbx.Stated(new[]
            {
                EffectsFbx.Curve("B", "Box", "opacity", false, (0f, 1f), (2f, 0f)),
            }), Whole(_a), Whole(_b), Whole(c));
            Assert.That(placed.Select(p => p.clip), Is.EqualTo(new[] { _b, c }), "A is before anything: at rest already");
            Assert.That(placed[1].curve.Evaluate(0.5f), Is.EqualTo(1f), "C opens with it back");
            Assert.That(placed[1].held, Is.False, "which is a change of its own");
        }

        [Test]
        public void A_take_that_only_holds_what_the_one_before_left_is_said_to()
        {
            List<EffectCurve> placed = Place(EffectsFbx.Stated(new[]
            {
                EffectsFbx.Curve("A", "Box", "opacity", false, (0f, 1f), (2f, 0f)),
                EffectsFbx.Curve("B", "Box", "opacity", true, (0f, 0f), (2f, 0f)),
            }), Whole(_a), Whole(_b));
            Assert.That(placed.Select(p => p.held), Is.EqualTo(new[] { false, true }));
        }

        [Test]
        public void One_take_spelled_two_ways_is_one_take_by_its_name_lower_cased()
        {
            // The Kelvin sign lower-cases to 'k' (str.lower, toLowerCase); upper-casing, as OrdinalIgnoreCase does, parts
            // them, and a take parted from itself reads as a second take that only holds what the first left.
            List<EffectCurve> placed = Place(EffectsFbx.Stated(new[]
            {
                EffectsFbx.Curve("key", "Box", "opacity", false, (0f, 0.5f), (2f, 0.5f)),
            }), new TakeSpan { clip = _a, take = "Key", length = 2f, slack = 1f / 60f },
                new TakeSpan { clip = _b, take = "KEY", length = 2f, slack = 1f / 60f });
            Assert.That(placed.Select(p => (p.clip, p.held)), Is.EqualTo(new[] { (_a, false), (_b, false) }));
        }

        [Test]
        public void Two_keys_at_one_time_are_a_jump_and_a_straight_run_stays_straight()
        {
            List<EffectCurve> placed = Place(EffectsFbx.Stated(new[]
            {
                EffectsFbx.Curve("A", "Box", "opacity", false, (0f, 0f), (1f, 1f), (1f, 0.25f), (2f, 0.75f)),
            }), Whole(_a));
            AnimationCurve curve = placed.Single().curve;
            Assert.That(curve.Evaluate(0.5f), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(curve.Evaluate(0.999f), Is.EqualTo(1f).Within(2e-3f), "up to the jump");
            Assert.That(curve.Evaluate(1f), Is.EqualTo(0.25f).Within(1e-5f), "and from it");
            Assert.That(curve.Evaluate(1.5f), Is.EqualTo(0.5f).Within(1e-3f));
        }

        [Test]
        public void A_usds_takes_are_stretches_of_its_one_clip()
        {
            AnimationClip all = Clip("Timeline", 5f);
            TakeSpan first = new TakeSpan { clip = all, take = "First", start = 0f, length = 2f, slack = 1f / 60f };
            TakeSpan next = new TakeSpan { clip = all, take = "Next", start = 3f, length = 2f, slack = 1f / 60f };
            List<EffectCurve> placed = Place(EffectsFbx.Stated(new[]
            {
                EffectsFbx.Curve("First", "Box", "opacity", false, (0f, 1f), (2f, 0f)),
                EffectsFbx.Curve("Next", "Box", "opacity", false, (0f, 0f), (2f, 1f)),
            }), first, next);
            AnimationCurve curve = placed.Single().curve;
            Assert.That(curve.Evaluate(1f), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(curve.Evaluate(2.5f), Is.EqualTo(0f).Within(1e-5f), "held through the gap");
            Assert.That(curve.Evaluate(4f), Is.EqualTo(0.5f).Within(1e-3f));
        }
    }
}
