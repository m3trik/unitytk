using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Shots.Tests
{
    /// <summary>A stretch of a clip plays what the clip plays there, wherever it starts between two keys, and no more.</summary>
    public class ClipCutTests
    {
        AnimationClip _clip, _cut;

        [SetUp]
        public void SetUp()
        {
            _clip = new AnimationClip { name = "Scene", frameRate = 24f };
            void Curve(string property, params Keyframe[] keys)
                => AnimationUtility.SetEditorCurve(_clip, EditorCurveBinding.FloatCurve("Door", typeof(Transform), property), new AnimationCurve(keys));
            float held = float.PositiveInfinity;
            // An eased move, a straight one, a value held and then another, and one that never changes.
            Curve("m_LocalPosition.x", new Keyframe(-0.5f, 2f, 0f, 3f), new Keyframe(1f, -1f, -2f, 4f), new Keyframe(4f, 5f, 0.5f, 0f));
            Curve("m_LocalPosition.y", new Keyframe(0f, 0f, 1f, 1f), new Keyframe(4f, 4f, 1f, 1f));
            Curve("m_LocalPosition.z", new Keyframe(0f, 1f, held, held), new Keyframe(2.5f, 7f, held, held));
            Curve("m_LocalScale.x", new Keyframe(0f, 3f), new Keyframe(4f, 3f));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_clip);
            if (_cut != null) Object.DestroyImmediate(_cut);
        }

        [TestCase(1.25f, 2f, TestName = "Between keys")]
        [TestCase(1f, 3f, TestName = "From a key to the last")]
        [TestCase(-0.5f, 1.2f, TestName = "From before the clip's zero")]
        [TestCase(3f, 2f, TestName = "Past the last key")]
        public void A_stretch_plays_what_the_clip_plays_there(float start, float length)
        {
            _cut = new ClipCut(_clip).Of("Shot", start, length);
            Assert.That((_cut.name, _cut.frameRate), Is.EqualTo(("Shot", 24f)));
            Assert.That(_cut.length, Is.EqualTo(length).Within(1e-4f));
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(_clip);
            Assert.That(AnimationUtility.GetCurveBindings(_cut), Is.EquivalentTo(bindings));
            foreach (EditorCurveBinding binding in bindings)
            {
                AnimationCurve whole = AnimationUtility.GetEditorCurve(_clip, binding), part = AnimationUtility.GetEditorCurve(_cut, binding);
                Assert.That(part.keys.Select(k => k.time), Is.Ordered.And.All.InRange(0f, length + 1e-4f));
                for (int i = 0; i <= 40; i++)
                {
                    // A hair inside: at a jump the two sides are a float apart.
                    float at = Mathf.Lerp(1e-3f, length - 1e-3f, i / 40f);
                    Assert.That(part.Evaluate(at), Is.EqualTo(whole.Evaluate(start + at)).Within(2e-3f), $"{binding.propertyName} at {at}");
                }
            }
        }

        [Test]
        public void Two_stretches_are_the_same_where_they_play_the_same()
        {
            var cuts = new ClipCut(_clip);
            _cut = cuts.Of("Shot", 1f, 2f);
            foreach (var (start, same) in new[] { (1f, true), (1.5f, false) })
            {
                AnimationClip other = cuts.Of("Other", start, 2f);
                Assert.That(ClipCut.Same(_cut, other), Is.EqualTo(same));
                Object.DestroyImmediate(other);
            }
        }
    }
}
