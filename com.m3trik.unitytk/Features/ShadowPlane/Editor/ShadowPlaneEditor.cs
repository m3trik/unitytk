using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.ShadowPlane
{
    /// <summary>
    /// The inspector of a shadow plane: its fields; a word where it has no map to march;
    /// Scene-view handles for its radius (a ring on the ground round the contact) and its
    /// ground (a height under the contact), both in the plane's space; and the plane drawn
    /// placed and faded from where its source and contact stand while the inspector is open,
    /// through the one keeper of what planes show outside play mode
    /// (<see cref="ShadowPlanePreview"/>): its transform stays its scene's.
    /// </summary>
    [CustomEditor(typeof(ShadowPlane))]
    [CanEditMultipleObjects]
    sealed class ShadowPlaneEditor : UnityEditor.Editor
    {
        void OnEnable() => ShadowPlanePreview.Open(this);

        void OnDisable() => ShadowPlanePreview.Close(this);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script");
            if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
            foreach (Object o in targets)
            {
                if (!(o is ShadowPlane plane) || plane.CanMarch) continue;
                EditorGUILayout.HelpBox(Unmarched(plane), MessageType.Warning);
                break;
            }
            foreach (Object o in targets)
            {
                if (!(o is ShadowPlane shown) || !ShadowPlanePreview.Shows(shown)) continue;
                EditorGUILayout.HelpBox(shown.Places
                                            ? "Drawn as it plays, placed and faded from its source and contact: its own " +
                                              "transform does not change, and is what the scene saves."
                                            : "Drawn as it plays, faded from its source and contact, at its own transform " +
                                              "(Follow Source is off, or its contact or source is missing).",
                                        MessageType.None);
                break;
            }
        }

        /// <summary>Why <paramref name="plane"/> draws nothing, and what makes its map.</summary>
        internal static string Unmarched(ShadowPlane plane)
        {
            string why = plane.horizonMap == null
                ? "It has no horizon map"
                : $"Its horizon map's layout is not one the shader marches " +
                  $"({ShadowPlane.HorizonRefusal(plane.horizonSize, plane.horizonSpans, plane.horizonHeightScale, plane.horizonBounds)})";
            return why + ", so it draws nothing: bake one from its target (Tools > unitytk > Shadow Plane > Bake Horizon).";
        }

        void OnSceneGUI()
        {
            var plane = (ShadowPlane)target;
            if (plane == null || plane.contact == null) return;
            Matrix4x4 toWorld = plane.SpaceToWorld();
            Vector3 c = toWorld.inverse.MultiplyPoint3x4(plane.contact.position);
            var center = new Vector3(c.x, plane.ground, c.z);
            using (new Handles.DrawingScope(new Color(1f, 0.6f, 0.1f, 1f), toWorld))
            {
                Handles.DrawWireDisc(center, Vector3.up, plane.radius);
                float size = HandleUtility.GetHandleSize(center) * 0.08f;
                EditorGUI.BeginChangeCheck();
                Vector3 rim = Handles.Slider(center + Vector3.right * plane.radius, Vector3.right, size,
                                             Handles.DotHandleCap, 0f);
                float? radius = EditorGUI.EndChangeCheck() ? rim.x - center.x : (float?)null;
                EditorGUI.BeginChangeCheck();
                Vector3 floor = Handles.Slider(center, Vector3.up, size * 1.5f, Handles.CubeHandleCap, 0f);
                float? ground = EditorGUI.EndChangeCheck() ? floor.y : (float?)null;
                if ((radius != null || ground != null) && Dragged(plane, radius, ground)) SceneView.RepaintAll();
            }
        }

        /// <summary>
        /// A drag of <paramref name="plane"/>'s handles: its own <paramref name="radius"/> and <paramref name="ground"/>
        /// set, undoable; whether either changed. Null: its handle was not the one dragged, and nothing is written, as a
        /// handle's place read back is rounded (an instance would override a value no one set). Not through the inspector's <c>serializedObject</c>, which writes
        /// every selected plane, and which Unity refuses while handles are drawn.
        /// </summary>
        internal static bool Dragged(ShadowPlane plane, float? radius, float? ground)
        {
            var own = new SerializedObject(plane);
            if (radius != null) own.FindProperty(nameof(ShadowPlane.radius)).floatValue = Mathf.Max(0f, radius.Value);
            if (ground != null) own.FindProperty(nameof(ShadowPlane.ground)).floatValue = ground.Value;
            return own.ApplyModifiedProperties();
        }
    }
}
