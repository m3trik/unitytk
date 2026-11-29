using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// A question with a few answers, Cancel, and a "Don't ask again" box: a modal window in the manifest windows' look
    /// (<see cref="EditorLook"/>). The first answer is the default (Enter); Cancel, Escape or closing the window answer
    /// none, and an answer of none is never kept.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's own dialogs offer three answers with no box (<c>EditorUtility.DisplayDialogComplex</c>) or a box
    /// with two (<c>DisplayDialog</c>'s opt-out, whose kept answer no menu sets back), never both. Internal to this tool,
    /// its only user.
    /// </remarks>
    internal sealed class ChoiceDialog : EditorWindow
    {
        string _message, _keepText, _keepTip;
        string[] _answers;
        int _answer = -1;
        bool _keep;

        /// <summary>Ask, and wait for the answer.</summary>
        /// <param name="title">The window's title.</param>
        /// <param name="message">The question.</param>
        /// <param name="answers">The answers, the default first; Cancel follows them.</param>
        /// <param name="keepText">The box's words.</param>
        /// <param name="keepTip">The box's tooltip: where a kept answer is set back.</param>
        /// <param name="keep">Whether the box was ticked with an answer.</param>
        /// <returns>The answer's index in <paramref name="answers"/>; -1: none.</returns>
        internal static int Ask(string title, string message, string[] answers, string keepText, string keepTip, out bool keep)
        {
            var dialog = CreateInstance<ChoiceDialog>();
            dialog.titleContent = new GUIContent(title);
            dialog._message = message;
            dialog._answers = answers;
            dialog._keepText = keepText;
            dialog._keepTip = keepTip;
            var size = new Vector2(460, 140);
            dialog.minSize = size;
            Rect main = EditorGUIUtility.GetMainWindowPosition();  // empty before the editor's window is placed
            dialog.position = new Rect(main.width > 0 ? main.center - size / 2 : Vector2.zero, size);
            dialog.ShowModalUtility();  // returns once it is closed
            keep = dialog._keep && dialog._answer >= 0;
            return dialog._answer;
        }

        void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            EditorLook.Apply(root);
            root.style.paddingLeft = root.style.paddingRight = root.style.paddingTop = root.style.paddingBottom = 10;
            root.Add(new Label(_message) { style = { whiteSpace = WhiteSpace.Normal, flexGrow = 1 } });
            var keep = new Toggle { text = _keepText, tooltip = _keepTip };
            keep.RegisterValueChangedCallback(e => _keep = e.newValue);
            root.Add(keep);
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginTop = 8 } };
            for (int i = 0; i < (_answers?.Length ?? 0); i++)
            {
                int index = i;
                buttons.Add(new Button(() => Answer(index)) { text = _answers[i] });
            }
            buttons.Add(new Button(() => Answer(-1)) { text = "Cancel" });
            root.Add(buttons);
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape) Answer(-1);
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Answer(0);
            }, TrickleDown.TrickleDown);
            root.schedule.Execute(() => root.Focus());
        }

        void Answer(int index)
        {
            _answer = index;
            Close();
        }
    }
}
