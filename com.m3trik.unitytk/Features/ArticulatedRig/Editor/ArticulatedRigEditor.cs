using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.ArticulatedRig
{
    /// <summary>
    /// The inspector of an articulated rig: its fields; why it does not pose, where its joints
    /// make no rig; in play mode, a way back to the animation while a pose holds; and the rig
    /// drawn posed from its values while the inspector is open, through the one keeper of what
    /// rigs show outside play mode (<see cref="ArticulatedRigPreview"/>): its parts stay where
    /// the scene holds them. Each joint's anchor and limits have their handles on the joint's
    /// own inspector (<see cref="ArticulatedJointEditor"/>).
    /// </summary>
    [CustomEditor(typeof(ArticulatedRig))]
    [CanEditMultipleObjects]
    sealed class ArticulatedRigEditor : UnityEditor.Editor
    {
        void OnEnable() => ArticulatedRigPreview.Open(this);

        void OnDisable() => ArticulatedRigPreview.Close(this);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script");
            if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
            foreach (Object o in targets)
            {
                string problem = o is ArticulatedRig rig && rig != null ? rig.Problem : null;
                if (problem == null) continue;
                EditorGUILayout.HelpBox($"'{o.name}' does not pose: {problem}", MessageType.Warning);
                break;
            }
            if (!EditorApplication.isPlaying || targets.Length != 1) return;
            var only = (ArticulatedRig)target;
            using (new EditorGUI.DisabledScope(!only.IsHoldingPose))
                if (GUILayout.Button("Return to Animation")) only.ReturnToAnimation();
        }
    }
}
