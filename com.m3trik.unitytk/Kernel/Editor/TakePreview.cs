using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// The Edit Mode half of <see cref="TakePlayer"/>: while the Animation window or a Timeline previews a clip
    /// (Animation mode), every player in the open scenes whose model plays one follows it, each editor update, so a
    /// clip scrubbed shows what its take carries; each is let go of as the preview ends, and before a scene or a prefab
    /// is written, a scene closes, scripts reload or play mode starts, so nothing it showed is saved.
    /// </summary>
    /// <remarks>
    /// Prior art: <c>[ExecuteAlways]</c>, weighed and not adopted: it runs a component in Edit Mode whether or not a
    /// clip is previewed, and is sent nothing before a save. Timeline's own preview is a graph the clock reads as it
    /// reads one in play; the Animation window samples its clip with none, so its clip and its time are read off the
    /// window (<see cref="AnimationWindow"/>'s public members).
    /// </remarks>
    [InitializeOnLoad]
    internal static class TakePreview
    {
        static readonly List<TakePlayer> _shown = new List<TakePlayer>();
        static readonly List<PlayingTake> _playing = new List<PlayingTake>();

        static TakePreview()
        {
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += RestAll;
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingEditMode) RestAll();
            };
            EditorSceneManager.sceneClosing += (scene, removing) => RestAll();
            SaveSuspension.Add(new Saves());
        }

        /// <summary>Let go of before a write; the next update shows a preview still under way again.</summary>
        sealed class Saves : ISaveSuspended
        {
            public void Suspend() => RestAll();

            public void Resume()
            {
            }
        }

        /// <summary>How many players follow a preview now.</summary>
        internal static int Count => _shown.Count;

        /// <summary>One editor update: each player in the open scenes follows what is previewed, or is let go of.</summary>
        internal static void Update()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !AnimationMode.InAnimationMode())
            {
                RestAll();
                return;
            }
            AnimationWindow window = Previewing();
            foreach (TakePlayer player in Object.FindObjectsByType<TakePlayer>(FindObjectsSortMode.None))
            {
                if (!player.isActiveAndEnabled || EditorSceneManager.IsPreviewSceneObject(player.gameObject)) continue;
                _playing.Clear();
                if (window != null && Shows(window, player))
                    _playing.Add(PlayingTake.At(window.animationClip, window.time, 1f, 0, false));
                else player.Clock.Read(_playing);
                if (_playing.Count > 0)
                {
                    player.Follow(_playing);
                    if (!_shown.Contains(player)) _shown.Add(player);
                }
                else if (_shown.Remove(player)) player.Rest();
            }
            for (int i = _shown.Count - 1; i >= 0; i--)
                if (_shown[i] == null || !_shown[i].isActiveAndEnabled) Rest(i);
        }

        /// <summary>Let go of every player that follows a preview.</summary>
        internal static void RestAll()
        {
            for (int i = _shown.Count - 1; i >= 0; i--) Rest(i);
        }

        // One taken away since is let go of as well: Edit Mode tells it nothing, and what it showed stays in the scene.
        static void Rest(int i)
        {
            TakePlayer player = _shown[i];
            _shown.RemoveAt(i);
            player.Rest();
        }

        // The Animation window previewing a clip; null where none is open or previews.
        static AnimationWindow Previewing()
        {
            foreach (AnimationWindow window in Resources.FindObjectsOfTypeAll<AnimationWindow>())
                if (window.previewing && window.animationClip != null) return window;
            return null;
        }

        // Whether the window's clip is the player's: one it plays something in, on the model the selection is in (the
        // window's, unless it is locked to another, where nothing selected is under a player of the clip).
        static bool Shows(AnimationWindow window, TakePlayer player)
        {
            if (!player.Plays(window.animationClip)) return false;
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return true;
            TakePlayer own = selected.GetComponentInParent<TakePlayer>(true);
            return own == null || own.gameObject == player.gameObject;
        }
    }
}
