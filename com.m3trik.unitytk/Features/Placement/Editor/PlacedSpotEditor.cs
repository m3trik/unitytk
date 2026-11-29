using System;
using System.Globalization;
using System.Linq;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace M3trik.Unitytk.Placement
{
    /// <summary>
    /// A placed spot's inspector, compact: Edit in Scene (its component tool's toggle, where one is), the part it stands on,
    /// where it stands there now (what a person moves, typed or in the scene: an adjustment every build keeps; shown to a
    /// tenth of a millimetre and a hundredth of a degree, so float noise reads as the zero it is), then one line saying
    /// whether it was moved from where its build placed it, with Back to Placed. Its key and its search are the build's,
    /// folded away. The toggle works from a property window too: a component tool works on the selection, so turning it on
    /// selects the spot.
    /// </summary>
    /// <remarks>Prior art: Unity's collider inspectors (an Edit Collider toggle over the values it edits).</remarks>
    [CustomEditor(typeof(PlacedSpot))]
    [CanEditMultipleObjects]
    internal sealed class PlacedSpotEditor : Editor
    {
        const int Millimetres = 4, Degrees = 2;  // the decimals shown: a tenth of a millimetre, a hundredth of a degree
        const string BuildOpen = "unitytk.PlacedSpot.buildOpen";

        static readonly GUIContent EditLabel = new GUIContent("Edit in Scene",
            TooltipFormat.Of("Edit in Scene").Says("Move and turn it with a handle in the Scene view, the scene standing as the step that uses it finds it.")
                         .Hint("Off again, another tool or another selection keeps the move."));
        static readonly GUIContent PartLabel = new GUIContent("Relative To",
            TooltipFormat.Of("Relative To").Says("The part it is placed by: Position and Rotation are on its axes, and it follows the part."));
        static readonly GUIContent PositionLabel = new GUIContent("Position",
            TooltipFormat.Of("Position").Says("Where it stands on its part, in metres along the part's axes.").Hint("A change is an adjustment every build keeps."));
        static readonly GUIContent RotationLabel = new GUIContent("Rotation",
            TooltipFormat.Of("Rotation").Says("How it turns on its part, in degrees about the part's axes.").Hint("A change is an adjustment every build keeps."));

        // The component tool for a placed spot, whichever assembly declares it (the manifest tool's), by Unity's own index of
        // tools; null where none is installed.
        static readonly Type EditTool = TypeCache.GetTypesWithAttribute<EditorToolAttribute>().FirstOrDefault(
            type => type.GetCustomAttributes(typeof(EditorToolAttribute), false).OfType<EditorToolAttribute>().Any(a => a.targetType == typeof(PlacedSpot)));

        static GUIStyle _note;

        // A quiet line's style: small, grey, italic.
        static GUIStyle Note => _note ?? (_note = new GUIStyle(EditorStyles.miniLabel) { fontStyle = FontStyle.Italic, wordWrap = true });

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            if (targets.Length != 1)
            {
                EditorGUILayout.HelpBox("Select one spot to see where it stands.", MessageType.None);
                return;
            }
            var spot = (PlacedSpot)target;
            float labelWidth = EditorGUIUtility.labelWidth;
            bool wide = EditorGUIUtility.wideMode;
            EditorGUIUtility.labelWidth = 80f;
            EditorGUIUtility.wideMode = true;  // a vector on its label's line, however narrow the window
            try
            {
                EditToggle(spot);
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField(PartLabel, spot.relativeTo, typeof(Transform), true);
                Where(spot);
                Placed(spot);
                Build(spot);
            }
            finally
            {
                EditorGUIUtility.labelWidth = labelWidth;
                EditorGUIUtility.wideMode = wide;
            }
        }

        /// <inheritdoc/>
        public override bool RequiresConstantRepaint() => true;  // in step with a drag in the scene

        // Edit in Scene as Unity draws a component tool's toggle (a collider's Edit Collider): on, the spot selected and its
        // tool chosen; off, the tool chosen before it.
        static void EditToggle(PlacedSpot spot)
        {
            if (EditTool == null) return;
            bool on = ToolManager.activeToolType == EditTool && Selection.activeGameObject == spot.gameObject;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(EditLabel);
                var icon = new GUIContent(EditorGUIUtility.IconContent("MoveTool").image, EditLabel.tooltip);
                bool want = GUILayout.Toggle(on, icon, "Button", GUILayout.Width(33), GUILayout.Height(21));
                if (want == on) return;
                if (!want)
                {
                    ToolManager.RestorePreviousPersistentTool();
                    return;
                }
                Selection.activeGameObject = spot.gameObject;
                EditorApplication.delayCall += () =>
                {
                    if (spot != null && Selection.activeGameObject == spot.gameObject) ToolManager.SetActiveTool(EditTool);
                };
            }
        }

        // Where it stands on its part now, to type: a component typed moves it, the others kept to the last float.
        static void Where(PlacedSpot spot)
        {
            Pose now = spot.Relative;
            Vector3 turn = Signed(now.rotation.eulerAngles);
            Vector3 shownAt = Tidy(now.position, Millimetres), shownTurn = Tidy(turn, Degrees);
            EditorGUI.BeginChangeCheck();
            Vector3 at = EditorGUILayout.Vector3Field(PositionLabel, shownAt);
            Vector3 turned = EditorGUILayout.Vector3Field(RotationLabel, shownTurn);
            if (!EditorGUI.EndChangeCheck()) return;
            Pose world = PlacedSpot.ToWorld(spot.relativeTo, new Pose(Typed(now.position, shownAt, at), Quaternion.Euler(Typed(turn, shownTurn, turned))));
            OpContext.RunMenu($"Move {spot.name}", ctx =>
            {
                if (ctx.ShouldChange(spot.transform, "move it on its part")) spot.transform.SetPositionAndRotation(world.position, world.rotation);
            });
        }

        // One line: moved from where its build placed it (said, with Back to Placed), or standing there.
        static void Placed(PlacedSpot spot)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (!spot.Adjusted)
                {
                    EditorGUILayout.LabelField(" ", "Where its build placed it.", Note);
                    return;
                }
                string placed = $"{Text(spot.placedPosition, Millimetres)} m, {Text(Signed(spot.placedRotation.eulerAngles), Degrees)}°";
                EditorGUILayout.LabelField(new GUIContent(" "), new GUIContent("Moved from the build's place.",
                    TooltipFormat.Of("Moved").Says("A person moved it from where its build placed it: an adjustment every build keeps.")
                                 .Row("Placed", placed)), Note);
                if (GUILayout.Button(new GUIContent("Back to Placed", "Put it where its build placed it: its adjustment goes."),
                                     EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    OpContext.RunMenu($"Put {spot.name} back", ctx => Placements.Restore(spot, ctx));
            }
        }

        // The build's own words for it, folded away: its key and its search.
        static void Build(PlacedSpot spot)
        {
            bool open = EditorGUILayout.Foldout(SessionState.GetBool(BuildOpen, false), "Build", true);
            SessionState.SetBool(BuildOpen, open);
            if (!open) return;
            using (new EditorGUI.IndentLevelScope())
            {
                Said("Key", spot.key, "Its name from build to build: the key its adjustment is kept under.");
                if (!string.IsNullOrEmpty(spot.basis))
                    Said("Basis", spot.basis, "What the search that placed it was asked: a build places it anew where this changes.");
            }
        }

        // A read-only value of any length: its label, then the value wrapped and selectable.
        static void Said(string label, string value, string tooltip)
        {
            EditorGUILayout.LabelField(new GUIContent(label, tooltip), EditorStyles.miniBoldLabel);
            float width = EditorGUIUtility.currentViewWidth - 40f;
            float height = EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(value), width);
            EditorGUILayout.SelectableLabel(value, EditorStyles.wordWrappedMiniLabel, GUILayout.Height(height));
        }

        // value rounded to decimals, a float's noise (and -0) read as 0.
        static Vector3 Tidy(Vector3 value, int decimals)
        {
            float scale = Mathf.Pow(10f, decimals);
            float Round(float v)
            {
                float r = Mathf.Round(v * scale) / scale;
                return r == 0f ? 0f : r;
            }
            return new Vector3(Round(value.x), Round(value.y), Round(value.z));
        }

        // Euler angles from -180 to 180, as a person types them.
        static Vector3 Signed(Vector3 euler)
        {
            float Wrap(float a) => a > 180f ? a - 360f : a;
            return new Vector3(Wrap(euler.x), Wrap(euler.y), Wrap(euler.z));
        }

        // What was typed: each component changed from what was shown, the others as they were to the last float.
        static Vector3 Typed(Vector3 exact, Vector3 shown, Vector3 typed)
            => new Vector3(typed.x != shown.x ? typed.x : exact.x, typed.y != shown.y ? typed.y : exact.y, typed.z != shown.z ? typed.z : exact.z);

        // A vector as a line says it: its rounded components.
        static string Text(Vector3 value, int decimals)
        {
            Vector3 v = Tidy(value, decimals);
            return string.Join(", ", new[] { v.x, v.y, v.z }.Select(c => c.ToString("0.####", CultureInfo.InvariantCulture)));
        }
    }
}
