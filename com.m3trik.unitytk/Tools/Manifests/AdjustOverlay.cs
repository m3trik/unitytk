using System.Linq;
using M3trik.Unitytk.Core;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// The Scene view's panel while Edit in Scene stands the scene as a step finds it (<see cref="AdjustSession"/>): what is
    /// moved, the step it stands at (a choice where several work at one spot), the row's take to scrub, Done and Revert.
    /// Shown only while a session runs.
    /// </summary>
    /// <remarks>Prior art: Unity's Scene view overlays (a tool's own settings beside the view it works in).</remarks>
    [Overlay(typeof(SceneView), Id, "Edit in Scene", defaultDisplay = false)]
    internal sealed class AdjustOverlay : Overlay
    {
        internal const string Id = "unitytk-adjust-in-scene";

        VisualElement _root;

        public override VisualElement CreatePanelContent()
        {
            _root = new VisualElement { style = { minWidth = 260, paddingLeft = 4, paddingRight = 4, paddingTop = 2, paddingBottom = 4 } };
            Fill();
            return _root;
        }

        // The panel as the session stands.
        void Fill()
        {
            if (_root == null) return;
            _root.Clear();
            AdjustSession session = AdjustSession.Current;
            if (session == null)
            {
                _root.Add(new Label("Nothing is being edited."));
                return;
            }
            _root.Add(new Label(session.Spot.Label) { style = { unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal } });
            if (session.Steps.Count > 1)
            {
                var steps = session.Steps.ToList();
                var at = new PopupField<string>("Step", steps, session.Chosen)
                {
                    tooltip = TooltipFormat.Of("Step").Says("Stand the scene as this step finds it.")
                                         .Note("One spot: every step listed works at it, so moving it moves it for them all."),
                };
                at.RegisterValueChangedCallback(e => session.Choose(steps.IndexOf(e.newValue)));
                _root.Add(at);
            }
            else _root.Add(new Label($"Step {session.Step}") { style = { opacity = 0.75f } });
            if (session.Length > 0f)
            {
                var take = new Slider("Take", 0f, session.Length) { value = session.Seconds, showInputField = true,
                                                                    tooltip = TooltipFormat.Of("Take").Says("Stand the scene this far into the row's take, in seconds.") };
                take.RegisterValueChangedCallback(e => session.At(e.newValue));
                _root.Add(take);
            }
            _root.Add(new Label("Drag the handle: what works there follows.") { style = { opacity = 0.6f, marginTop = 2 } });
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginTop = 4 } };
            buttons.Add(new Button(session.Done) { text = "Done", tooltip = TooltipFormat.Of("Done").Says("Keep where it stands: an adjustment, kept by every build.") });
            buttons.Add(new Button(session.Revert) { text = "Revert", tooltip = TooltipFormat.Of("Revert").Says("Put it back where it stood when you began, as one undo step.") });
            _root.Add(buttons);
        }

        /// <summary>Show the panel in every Scene view (as a session begins or changes step), or take it away.</summary>
        /// <param name="on">Show it.</param>
        internal static void Show(bool on)
        {
            foreach (SceneView view in SceneView.sceneViews)
            {
                if (view == null || !view.TryGetOverlay(Id, out Overlay overlay)) continue;
                overlay.displayed = on;
                if (on && overlay is AdjustOverlay mine) mine.Fill();
            }
        }
    }
}
