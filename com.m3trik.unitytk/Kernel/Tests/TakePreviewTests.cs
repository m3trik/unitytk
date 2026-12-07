using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>A clip previewed in Edit Mode: the model's players follow it, and are let go of as it ends and before a save.</summary>
    public class TakePreviewTests
    {
        OneClipAsset _asset;
        Player _player;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _player = new GameObject("Model", typeof(Animator)).AddComponent<Player>();
            _asset = ScriptableObject.CreateInstance<OneClipAsset>();
            _asset.animator = _player.GetComponent<Animator>();
            _asset.clip = new AnimationClip { name = "Shot" };
            _asset.clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 2f, 1f));
            var director = new GameObject("Director").AddComponent<PlayableDirector>();
            director.playableAsset = _asset;
            director.RebuildGraph();
            director.time = 1.25;
            director.Evaluate();
        }

        [TearDown]
        public void TearDown()
        {
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            TakePreview.RestAll();
            Object.DestroyImmediate(_asset.clip);
            Object.DestroyImmediate(_asset);
        }

        [Test]
        public void A_player_follows_what_is_previewed_and_rests_as_the_preview_ends()
        {
            TakePreview.Update();
            Assert.That(_player.followed, Is.Empty, "nothing is previewed");

            AnimationMode.StartAnimationMode();
            TakePreview.Update();
            Assert.That(_player.followed, Is.EqualTo(new List<float> { 1.25f }).Within(1e-4f));

            AnimationMode.StopAnimationMode();
            TakePreview.Update();
            Assert.That(_player.rested, Is.EqualTo(1));
            TakePreview.Update();
            Assert.That(_player.rested, Is.EqualTo(1), "let go of once");
        }

        [Test]
        public void A_save_finds_a_previewing_player_at_rest_and_the_next_update_shows_it_again()
        {
            AnimationMode.StartAnimationMode();
            TakePreview.Update();
            SaveSuspension.Suspend();
            Assert.That(_player.rested, Is.EqualTo(1));
            SaveSuspension.Resume();
            TakePreview.Update();
            Assert.That(_player.followed.Count, Is.EqualTo(2));
        }

        [Test]
        public void A_player_taken_away_while_it_shows_a_preview_puts_back_what_it_changed()
        {
            AnimationMode.StartAnimationMode();
            TakePreview.Update();
            Object.DestroyImmediate(_player);
            TakePreview.Update();
            Assert.That(_player.rested, Is.EqualTo(1));
            Assert.That(TakePreview.Count, Is.Zero);
        }

        // A player that keeps what it was handed. (Nested: Unity attaches no editor assembly's component that has a file of its own.)
        sealed class Player : TakePlayer
        {
            public readonly List<float> followed = new List<float>();
            public int rested;

            public override void Follow(List<PlayingTake> playing) => playing.ForEach(take => followed.Add(take.time));

            public override void Rest() => rested++;

            public override void Refresh()
            {
            }

            public override bool Plays(AnimationClip clip) => true;

            public override void Changes(AnimationClip clip, List<TakeChange> into)
            {
            }
        }
    }
}
