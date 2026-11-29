using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>take</c> ("Selecting the key places it in hand"): each target made holdable and a
    /// target taken into the selecting hand when selected, selectable while its step runs; the
    /// step waits for it (a Next it offers comes once the tool is in hand). Where it sits in the
    /// hand is the row's or one object's setting (<see cref="TaskSettings.heldPosition"/>,
    /// <see cref="TaskSettings.heldRotation"/>), built into its <see cref="Holdable"/> and bound to it,
    /// so a pose set on the holdable in the scene is kept as that object's own.
    /// </summary>
    [TaskBehavior("take", Of = "grab", ActsOn = true, Holds = true, About = "Selecting the object takes it into the hand, held as its settings place it.",
                  Settings = new[] { nameof(TaskSettings.heldPosition), nameof(TaskSettings.heldRotation) })]
    internal sealed class TakeBehavior : IManifestBehavior, IManifestBound
    {
        /// <inheritdoc/>
        public IEnumerable<(string setting, UnityEngine.Object part, string property)> Bound(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step,
                                                                                            ManifestScene scene, string target)
        {
            UnityEngine.Transform node = string.IsNullOrEmpty(target) ? null : scene.Node(target);
            if (node == null || !node.TryGetComponent(out Holdable held)) yield break;
            yield return (nameof(TaskSettings.heldPosition), held, nameof(Holdable.heldPosition));
            yield return (nameof(TaskSettings.heldRotation), held, nameof(Holdable.heldRotation));
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
            => Rows.NeedTargets(action);

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                scene.MakeHoldable(node, ctx);
                TaskSettings own = scene.Settings<TaskSettings>(step.id, path, action);
                Interactions.SetHeldPose(node, own.heldPosition, own.heldRotation, ctx);
                Interactions.MakeTarget(node, null, ctx);
                Interactions.TakeOnSelect(node, ctx);
                Target target = node.GetComponent<Target>();
                scene.EnableDuring(step.id, node, target, ctx);
                StepsActions.SignalOn(node, target, target == null ? null : target.onSelected, scene.Sequence(), TaskKit.SelectedSignal(scene, node), ctx);
                StepsActions.Await(scene.Sequence(), step.id, TaskKit.SelectedSignal(scene, node), ctx);
            }
            Rows.OneTool(action, step, scene, ctx);
        }
    }
}
