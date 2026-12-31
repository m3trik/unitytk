// ----------------------------------------------------------------------------
// The Interaction feature's XRI door, its editor half (M3trik.Unitytk.Interaction.XRI.Editor),
// compiled only with the toolkit 3.x in the project, as the door's runtime half is: it
// registers itself with Interactions as the editor loads.
// ----------------------------------------------------------------------------
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace M3trik.Unitytk.Interaction.XRI
{
    /// <summary>
    /// Every target made, selectable by a headset's controllers: an <see cref="XRSimpleInteractable"/>
    /// and an <see cref="XRSelect"/> put on it, and the interactable's select and its end wired to it
    /// (its meshes' colliders are <see cref="Interactions.MakeTarget"/>'s, given once for every input).
    /// </summary>
    /// <remarks>
    /// Prior art: as <see cref="XRSelect"/>'s. The toolkit's own setup is a component added
    /// by hand on each interactable (Add Component, or its Starter Assets' prefabs); the door
    /// does it for every target as the target is made.
    /// </remarks>
    [InitializeOnLoad]
    sealed class XRInput : ITargetInput
    {
        static XRInput() => Interactions.Register(new XRInput());

        public string Name => "xr";

        public void Wire(GameObject node, OpContext ctx)
        {
            XRSimpleInteractable interactable = ctx.GetOrAdd<XRSimpleInteractable>(node, "let a controller select it");
            XRSelect select = ctx.GetOrAdd<XRSelect>(node, "select it for the controller's hand");
            bool entered = interactable != null && select != null
                           && PersistentCalls.Wired(interactable, interactable.selectEntered, select, nameof(XRSelect.OnSelectEntered), ctx: ctx);
            bool exited = interactable != null && select != null
                          && PersistentCalls.Wired(interactable, interactable.selectExited, select, nameof(XRSelect.OnSelectExited), ctx: ctx);
            if (entered && exited) return;
            ctx.Edit(interactable, i =>
            {
                if (!entered) UnityEventTools.AddPersistentListener(i.selectEntered, select.OnSelectEntered);
                if (!exited) UnityEventTools.AddPersistentListener(i.selectExited, select.OnSelectExited);
            }, "select and press it for the controller's hand while the controller selects", node);
        }

        // A headset's rig brings its own interactors and hands: nothing to give the eyes.
        public void Equip(Camera eyes, OpContext ctx)
        {
        }

        public void Equip(PlannedObject eyes, OpContext ctx)
        {
        }
    }
}
