using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Shots.Tests
{
    /// <summary>
    /// What a clip plays of a delivery's takes where its importer says no more than its name: the take of that name, a
    /// stretch of a USD's one timeline, or the one take of a file with no shots.
    /// </summary>
    public class TakeSpanTests
    {
        readonly List<AnimationClip> _made = new List<AnimationClip>();

        [TearDown]
        public void TearDown()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
        }

        AnimationClip Clip(string name, float seconds)
        {
            var clip = new AnimationClip { name = name };
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, seconds, 1f));
            _made.Add(clip);
            return clip;
        }

        static AnimationRecord.Shape.Payload Record(params (string clip, double? start, double? end)[] shots)
            => new AnimationRecord.Shape.Payload
            {
                fps = 24.0,
                shots = shots.Select(s => new AnimationRecord.Shape.Shot { clip = s.clip, start = s.start, end = s.end }).ToList(),
            };

        [Test]
        public void A_clip_plays_the_take_of_its_name_whole()
        {
            AnimationClip intro = Clip("intro", 2f), idle = Clip("Idle", 1f);
            List<TakeSpan> spans = TakeSpan.Of(new[] { intro, idle }, Record(("Intro", null, null), ("Outro", null, null)));
            Assert.That(spans.Select(s => s.clip), Is.EqualTo(new[] { intro }), "a clip of no shot plays none of them");
            Assert.That((spans[0].start, spans[0].from, spans[0].length), Is.EqualTo((0f, 0f, 2f)));
            Assert.That(spans[0].Plays("INTRO"), Is.True);
            Assert.That(spans[0].Plays(""), Is.False, "the file holds two takes");
            Assert.That(spans[0].slack, Is.EqualTo(0.5f / 24f).Within(1e-6f));
        }

        // The guide: a name matched ignoring case is matched with both lower-cased as str.lower and toLowerCase do,
        // so a dotted capital I (U+0130) is an i and a combining dot above (U+0307), never a plain i.
        [Test]
        public void A_clip_joins_its_take_ignoring_case_as_the_guide_lower_cases_a_name()
        {
            AnimationClip dotted = Clip("İ", 1f);
            List<TakeSpan> spans = TakeSpan.Of(new[] { dotted }, Record(("i̇", null, null), ("B", null, null)));
            Assert.That(spans.Select(s => s.clip), Is.EqualTo(new[] { dotted }), "U+0130 lower-cases to an i and a dot above");
            Assert.That(spans[0].Plays("İ"), Is.True);
            Assert.That(spans[0].Plays("i"), Is.False, "a dotted capital I is no plain i");
        }

        // A USD is one timeline: its shots are stretches of the one clip, wherever its importer starts that.
        [TestCase(6f, 1f, TestName = "From the timeline's zero")]
        [TestCase(5f, 0f, TestName = "From its first frame")]
        [TestCase(5.5f, 0.5f, TestName = "From a first frame before its first shot")]
        public void A_timelines_shots_are_stretches_of_its_one_clip(float seconds, float first)
        {
            AnimationClip timeline = Clip("Scene", seconds);
            List<TakeSpan> spans = TakeSpan.Of(new[] { timeline }, Record(("Intro", 1.0, 3.0), ("Outro", 3.0, 6.0)));
            Assert.That(spans.Select(s => (s.take, s.start, s.length)), Is.EqualTo(new[] { ("Intro", first, 2f), ("Outro", first + 2f, 3f) }));
            Assert.That(spans.All(s => s.clip == timeline && s.from == 0f), Is.True);
        }

        // The clips cut of a timeline's shots are beside it: each plays its shot, and the timeline all of them still.
        [Test]
        public void A_timeline_is_the_one_clip_with_no_shots_name()
        {
            AnimationClip timeline = Clip("Scene", 6f), intro = Clip("Intro", 2f);
            List<TakeSpan> spans = TakeSpan.Of(new[] { timeline, intro }, Record(("Intro", 1.0, 3.0), ("Outro", 3.0, 6.0)));
            Assert.That(spans.Select(s => (s.clip, s.take, s.start)),
                        Is.EqualTo(new[] { (intro, "Intro", 0f), (timeline, "Intro", 1f), (timeline, "Outro", 3f) }));
        }

        [Test]
        public void A_file_with_no_shots_has_one_take_where_it_has_one_clip()
        {
            AnimationClip one = Clip("Take 001", 2f), two = Clip("Two", 1f);
            foreach (AnimationRecord.Shape.Payload none in new[] { null, Record() })
            {
                Assert.That(TakeSpan.Of(new[] { one }, none).Single().Plays(""), Is.True);
                Assert.That(TakeSpan.Of(new[] { one, two }, none).Any(s => s.Plays("")), Is.False, "which of two it means is nobody's to say");
            }
            Assert.That(TakeSpan.Of(null, Record(("Intro", 0.0, 1.0))), Is.Empty);
        }
    }
}
