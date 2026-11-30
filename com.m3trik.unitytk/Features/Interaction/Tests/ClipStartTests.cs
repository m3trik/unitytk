using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Interaction.Tests
{
    /// <summary><see cref="ClipStart"/>: switched on, it plays its clip by itself; with none to play it does nothing.</summary>
    public class ClipStartTests
    {
        GameObject _root;
        ClipPlayer _player;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("root");
            _root.AddComponent<Animator>();
            var door = new GameObject("DOOR").transform;
            door.SetParent(_root.transform);
            var close = new AnimationClip { name = "Close" };
            close.SetCurve("DOOR", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
            _player = _root.AddComponent<ClipPlayer>();
            _player.clips.Add(new ClipPlayer.Entry { clip = close });
        }

        [TearDown]
        public void TearDown()
        {
            _player.Clear();
            Object.DestroyImmediate(_root);
        }

        // What switching it on runs in a player: Edit Mode calls no OnEnable of a component that runs in players alone.
        static void SwitchOn(ClipStart start)
            => typeof(ClipStart).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(start, null);

        [Test]
        public void Switched_on_it_plays_its_clip_with_nothing_selected()
        {
            var node = new GameObject("Start Close");
            node.transform.SetParent(_root.transform);
            var start = node.AddComponent<ClipStart>();
            SwitchOn(start);
            Assert.That(_player.IsPlaying("Close"), Is.False, "with no player or clip it plays nothing");
            start.player = _player;
            start.clip = "Close";
            SwitchOn(start);
            Assert.That(_player.IsPlaying("Close"), "its clip plays by itself");
        }
    }
}
