using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Interaction.Tests
{
    /// <summary>
    /// What a delivery's takes carry beside their motion (a fade, a sound: a <see cref="TakePlayer"/> on the model) counts as
    /// the motion does: a clip played on demand takes it along, its stretch spans it, and a pose shows it until put back.
    /// </summary>
    public class TakePlayersTests
    {
        GameObject _root;
        Carried _carried;
        AnimationClip _open, _fade;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("delivery", typeof(Animator));
            foreach (string name in new[] { "DOOR", "LAMP" }) new GameObject(name).transform.SetParent(_root.transform);
            _open = Clip("Open", AnimationCurve.Linear(1f, 0f, 2f, 1f));
            _fade = Clip("Fade", AnimationCurve.Constant(0f, 4f, 0f));  // a take nothing moves in
            _carried = _root.AddComponent<Carried>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ClipPlayer player in _root.GetComponents<ClipPlayer>()) player.Clear();
            UnityEngine.Object.DestroyImmediate(_root);
            UnityEngine.Object.DestroyImmediate(_open);
            UnityEngine.Object.DestroyImmediate(_fade);
        }

        static AnimationClip Clip(string name, AnimationCurve x)
        {
            var clip = new AnimationClip { name = name };
            clip.SetCurve("DOOR", typeof(Transform), "localPosition.x", x);
            return clip;
        }

        TakeChange Change(string node, float from, float until)
            => new TakeChange { node = node == null ? null : _root.transform.Find(node), from = from, until = until };

        [Test]
        public void A_clip_played_on_demand_is_read_at_its_place_and_layer_over_those_before()
        {
            var player = _root.AddComponent<ClipPlayer>();
            player.clips.Add(new ClipPlayer.Entry { clip = _open });
            player.clips.Add(new ClipPlayer.Entry { clip = _fade });
            var playing = new List<PlayingTake>();
            _carried.Clock.Read(playing);
            Assert.That(playing, Is.Empty);

            player.Play("Open");
            player.Advance(5f);
            player.Play("Fade");
            player.Advance(1.5f);
            _carried.Clock.Read(playing);
            Assert.That(playing.Select(t => (t.clip, t.layer, t.ended, t.overlaid)),
                        Is.EqualTo(new[] { (_open, 0, true, true), (_fade, 1, false, true) }));
            Assert.That(playing[1].time, Is.EqualTo(1.5f).Within(1e-3f));

            player.Clear();
            _carried.Clock.Read(playing);
            Assert.That(playing, Is.Empty, "the player's graph is gone");
        }

        [Test]
        public void A_clips_stretch_spans_what_its_take_carries()
        {
            _carried.changes[_open] = new[] { Change("LAMP", 0.5f, 1.25f), Change(null, 1.5f, 3f) };
            ClipPlayer.Entry open = Interactions.AddClip(_root, _open).Find("Open");
            Assert.That((open.from, open.until), Is.EqualTo((0.5f, 3f)), "a glow before the door moves, a sound after it stands");

            _carried.changes[_fade] = new[] { Change("LAMP", 1f, 2f) };
            ClipPlayer.Entry fade = Interactions.AddClip(_root, _fade).Find("Fade");
            Assert.That((fade.from, fade.until), Is.EqualTo((1f, 2f)), "a take that only fades plays its fade");
            Assert.That(Interactions.MovesIt(_root, _fade, _root.transform.Find("LAMP").gameObject), Is.True);
            Assert.That(Interactions.MovesIt(_root, _fade, _root.transform.Find("DOOR").gameObject), Is.False);
        }

        [Test]
        public void A_pose_shows_what_the_takes_carry_until_it_is_put_back()
        {
            _carried.changes[_fade] = new[] { Change("LAMP", 1f, 2f) };
            using (Interactions.PosedAt(_root, new[] { _open }, _fade, 0.25f))
            {
                Assert.That(_carried.followed.Select(t => (t.clip, t.layer, t.overlaid)), Is.EqualTo(new[] { (_open, 0, true), (_fade, 1, true) }));
                Assert.That(_carried.followed[0].time, Is.EqualTo(2f).Within(1e-3f), "played to its end");
                Assert.That(_carried.followed[1].time, Is.EqualTo(1.25f).Within(1e-3f), "that far into its stretch");
                Assert.That(_carried.rested, Is.Zero);
            }
            Assert.That(_carried.rested, Is.EqualTo(1));
            Assert.That(_root.transform.Find("DOOR").localPosition.x, Is.Zero);
        }

        // What a take carries, as a test states it. (Nested: Unity attaches no editor assembly's component that has a file of its own.)
        sealed class Carried : TakePlayer
        {
            public readonly Dictionary<AnimationClip, TakeChange[]> changes = new Dictionary<AnimationClip, TakeChange[]>();
            public List<PlayingTake> followed = new List<PlayingTake>();
            public int rested;

            public override void Follow(List<PlayingTake> playing) => followed = new List<PlayingTake>(playing);

            public override void Rest() => rested++;

            public override void Refresh()
            {
            }

            public override bool Plays(AnimationClip clip) => changes.ContainsKey(clip);

            public override void Changes(AnimationClip clip, List<TakeChange> into)
            {
                if (changes.TryGetValue(clip, out TakeChange[] own)) into.AddRange(own);
            }
        }
    }
}
