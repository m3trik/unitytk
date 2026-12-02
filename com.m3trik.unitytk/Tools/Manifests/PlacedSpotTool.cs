using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Placement;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// Edit in Scene, for a placed spot: its component tool (the toggle in its inspector, and in the Scene view's Tools overlay
    /// while it is selected), whose handle moves and turns it, each drag one undo step, kept as an adjustment as any move of it
    /// is. Where a row of the open manifest placed it (a tool's working spot), the scene stands as that row's step finds it
    /// while the tool is on (<see cref="AdjustSession"/>), what works there drawn where it works. Another tool, another
    /// selection, or the toggle again ends it, the move kept.
    /// </summary>
    /// <remarks>Prior art: Unity's own component tools (a collider's Edit Collider): how an inspector edits its component in the scene.</remarks>
    [EditorTool("Edit in Scene", typeof(PlacedSpot))]
    internal sealed class PlacedSpotTool : EditorTool
    {
        GUIContent _icon;
        PlacedSpot _staged;

        /// <inheritdoc/>
        public override GUIContent toolbarIcon => _icon ?? (_icon = new GUIContent(EditorGUIUtility.IconContent("MoveTool").image,
            TooltipFormat.Of("Edit in Scene").Says("Move and turn the spot with the handle, the scene standing as the step that uses it finds it.")
                         .Hint("Off, another tool or another selection keeps the move; Ctrl+Z undoes a drag.")));

        /// <inheritdoc/>
        public override void OnActivated()
        {
            Stage(target as PlacedSpot);
            if (!EditorApplication.isPlayingOrWillChangePlaymode) ShowSceneView(target as PlacedSpot);  // never over a Game view it plays in
        }

        // The Scene view brought forward (a tab behind the Game view, or one opened where none is), saying what is on, and turned
        // to the spot where it is out of sight: the handle works there alone, and a person looking at the Game view saw nothing.
        internal static void ShowSceneView(PlacedSpot spot)
        {
            if (spot == null) return;
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) view = EditorWindow.GetWindow<SceneView>();
            view.ShowTab();
            view.Focus();
            Vector3 seen = view.camera == null ? new Vector3(0.5f, 0.5f, 1f) : view.camera.WorldToViewportPoint(spot.transform.position);
            if (seen.z <= 0f || seen.x < 0f || seen.x > 1f || seen.y < 0f || seen.y > 1f) view.LookAt(spot.transform.position);
            view.ShowNotification(new GUIContent($"Edit in Scene: {spot.name}\nMove it with the handle."), 2.0);
        }

        /// <inheritdoc/>
        public override void OnWillBeDeactivated()
        {
            _staged = null;
            AdjustSession.Current?.Release();
        }

        /// <inheritdoc/>
        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView) || !(target is PlacedSpot spot) || spot == null) return;
            if (spot != _staged) Stage(spot);  // another spot selected while it is on
            Transform part = spot.transform;
            Vector3 position = part.position;
            Quaternion rotation = part.rotation;
            EditorGUI.BeginChangeCheck();
            Handles.TransformHandle(ref position, ref rotation);
            if (!EditorGUI.EndChangeCheck()) return;
            var ctx = new OpContext();  // recorded each frame of a drag, which Unity keeps as one undo step, as its Move tool's
            if (ctx.ShouldChange(part, $"Move {spot.name}")) part.SetPositionAndRotation(position, rotation);
        }

        // The scene staged for spot (a session, where a row of an open manifest placed it), the last one's move kept.
        void Stage(PlacedSpot spot)
        {
            AdjustSession.Current?.Release();
            _staged = spot;
            if (spot != null) ManifestWindow.StageFor(spot.transform);
        }

        /// <summary>Turn the tool off where it is on (a session's Done or Revert): the tool chosen before it again.</summary>
        internal static void Leave()
        {
            if (ToolManager.activeToolType == typeof(PlacedSpotTool)) ToolManager.RestorePreviousPersistentTool();
        }
    }
}
