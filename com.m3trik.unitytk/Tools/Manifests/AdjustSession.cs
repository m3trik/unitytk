using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// Edit in Scene's stage (<see cref="PlacedSpotTool"/>): while a person moves a spot a row placed (a tool's working spot)
    /// with the tool's handle, the scene stands posed as the row's step finds it (<see cref="ManifestsActions.Pose"/>), its take
    /// scrubbed, at whichever of the steps that work at the spot is chosen (<see cref="AdjustOverlay"/>). Ending keeps the
    /// move: an adjustment the part's kit keeps with the manifest's others. Revert puts the spot back where it stood as the
    /// session began, as one undo step. Either way the pose goes, and nothing posed was ever saved. One at a time; Play, a
    /// script reload or a scene closing ends it, the move kept (it is the person's).
    /// </summary>
    internal sealed class AdjustSession
    {
        /// <summary>The session under way; null where none is.</summary>
        internal static AdjustSession Current { get; private set; }

        readonly Manifest _manifest;
        readonly IReadOnlyList<(string step, int row, ManifestSpot spot)> _picks;
        readonly Transform _part;
        readonly Vector3 _position;
        readonly Quaternion _rotation;
        readonly Action<bool> _ended;
        IManifestPose _pose;

        AdjustSession(Manifest manifest, IReadOnlyList<(string, int, ManifestSpot)> picks, int chosen, IManifestPose pose, Action<bool> ended)
        {
            _manifest = manifest;
            _picks = picks;
            Chosen = chosen;
            _pose = pose;
            _ended = ended;
            _part = picks[chosen].Item3.Part;
            _position = _part.localPosition;
            _rotation = _part.localRotation;
        }

        /// <summary>What is being moved, as the chosen step's row offers it.</summary>
        internal ManifestSpot Spot => _picks[Chosen].spot;

        /// <summary>The step the scene stands at.</summary>
        internal string Step => _picks[Chosen].step;

        /// <summary>The steps that work at the spot, in the plan's order: those the scene may stand at.</summary>
        internal IReadOnlyList<string> Steps => _picks.Select(p => p.step).ToList();

        /// <summary>Which of <see cref="Steps"/> the scene stands at.</summary>
        internal int Chosen { get; private set; }

        /// <summary>How far into the row's take the scene stands, in seconds.</summary>
        internal float Seconds { get; private set; }

        /// <summary>The row's take, in seconds; 0 where it plays none.</summary>
        internal float Length => _pose.Length;

        /// <summary>
        /// Begin: the scene posed as the chosen step finds it. A session already under way ends first, its move kept.
        /// </summary>
        /// <param name="manifest">The manifest.</param>
        /// <param name="picks">The rows that placed the spot (<see cref="ManifestsActions.Placing"/>).</param>
        /// <param name="chosen">Which of them the scene stands at first.</param>
        /// <param name="ended">Told as it ends: true where the move was kept.</param>
        /// <param name="refusal">Why it could not begin; null where it began.</param>
        /// <returns>The session; null where it could not begin.</returns>
        internal static AdjustSession Begin(Manifest manifest, IReadOnlyList<(string step, int row, ManifestSpot spot)> picks, int chosen,
                                            Action<bool> ended, out string refusal)
        {
            Current?.Release();
            if (picks == null || picks.Count == 0 || picks[0].spot?.Part == null)
            {
                refusal = "no row of the manifest placed it here: assess again";
                return null;
            }
            chosen = Mathf.Clamp(chosen, 0, picks.Count - 1);
            IManifestPose pose = PoseOf(manifest, picks[chosen], out refusal);
            if (pose == null) return null;
            var session = new AdjustSession(manifest, picks, chosen, pose, ended);
            Current = session;
            EditorApplication.update += session.Tick;
            AssemblyReloadEvents.beforeAssemblyReload += session.Done;
            EditorApplication.playModeStateChanged += session.OnPlayMode;
            EditorSceneManager.sceneClosing += session.OnClosing;
            AdjustOverlay.Show(true);
            return session;
        }

        // The scene posed as pick's step finds it; null, and why, where its kit poses nothing.
        static IManifestPose PoseOf(Manifest manifest, (string step, int row, ManifestSpot spot) pick, out string refusal)
        {
            refusal = null;
            try
            {
                IManifestPose pose = ManifestsActions.Pose(manifest, pick.step, pick.row);
                if (pose == null) refusal = "its kit poses nothing for this row: build it, then edit";
                return pose;
            }
            catch (InvalidOperationException e)
            {
                refusal = e.Message;
                return null;
            }
        }

        /// <summary>Stand the scene as another of <see cref="Steps"/> finds it, from its take's start.</summary>
        /// <param name="index">Which of them.</param>
        internal void Choose(int index)
        {
            if (Current != this || index == Chosen || index < 0 || index >= _picks.Count) return;
            _pose.Dispose();
            IManifestPose pose = PoseOf(_manifest, _picks[index], out _);
            if (pose != null) Chosen = index;
            else pose = PoseOf(_manifest, _picks[Chosen], out _);
            if (pose == null)
            {
                Finish(true, leave: true);
                return;
            }
            _pose = pose;
            Seconds = 0f;
            AdjustOverlay.Show(true);
        }

        /// <summary>Stand the scene <paramref name="seconds"/> into the row's take.</summary>
        /// <param name="seconds">How far in, in seconds (clamped to the take).</param>
        internal void At(float seconds)
        {
            if (Current != this) return;
            Seconds = Mathf.Clamp(seconds, 0f, Length);
            _pose.At(Seconds);
        }

        /// <summary>Keep the move, and end (the tool too).</summary>
        internal void Done() => Finish(true, leave: true);

        /// <summary>Keep the move, and end, as the tool is turned off.</summary>
        internal void Release() => Finish(true, leave: false);

        /// <summary>Put the spot back where it stood as the session began (one undo step), and end (the tool too).</summary>
        internal void Revert()
        {
            if (Current != this) return;
            if (_part != null && (_part.localPosition != _position || _part.localRotation != _rotation))
                OpContext.RunMenu($"Put {Spot.Label} back", ctx =>
                {
                    if (!ctx.ShouldChange(_part, "put it back where it stood")) return;
                    _part.localPosition = _position;
                    _part.localRotation = _rotation;
                });
            Finish(false, leave: true);
        }

        // Each editor tick: what follows the spot (a tool at its working spot) kept in step with it, an undo's move too.
        void Tick()
        {
            if (_part == null) Finish(false, leave: true);
            else _pose.Follow();
        }

        void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) Done();
        }

        void OnClosing(Scene scene, bool removing) => Done();

        void Finish(bool kept, bool leave)
        {
            if (Current != this) return;
            EditorApplication.update -= Tick;
            AssemblyReloadEvents.beforeAssemblyReload -= Done;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorSceneManager.sceneClosing -= OnClosing;
            Current = null;
            _pose.Dispose();
            AdjustOverlay.Show(false);
            if (leave) PlacedSpotTool.Leave();
            _ended?.Invoke(kept);
        }
    }
}
