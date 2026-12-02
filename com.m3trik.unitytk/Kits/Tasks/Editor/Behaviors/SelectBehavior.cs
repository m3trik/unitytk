using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>select</c> ("Selecting the button triggers step advancement"): each target a target,
    /// selectable while its step runs, whose selection completes the step, which then goes on (as every
    /// step that offers no choice does, <see cref="TaskBuild"/>): it signals the sequence as it is selected
    /// (<see cref="TaskKit.SelectedSignal"/>), and its step awaits that. With a To, its selection also takes a
    /// choice of its own that goes there (named for its target, never shown on the page): a travel's ring selected
    /// in place of its step's Next.
    /// </summary>
    [TaskBehavior("select", ActsOn = true, About = "Selecting the object completes its step.")]
    internal sealed class SelectBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, ""));
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
            => Rows.NeedTargets(action);

        // The choice a select with a To takes as its target is selected: named for it, never shown on a page.
        static string OwnChoice(UnityEngine.GameObject node) => "Select " + node.name;

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            // A travel's ring, taken by selecting it only where the task says so: else its Next moves the user, nothing to select.
            if (ManifestBehaviors.Find(action.behavior) is TravelBehavior && !scene.Settings<TaskSettings>(step.id, "", action).travelBySelect)
            {
                foreach (string path in action.targets)  // an earlier build's, the option on then: taken away, with its wait and choice
                {
                    UnityEngine.GameObject node = scene.Node(path).gameObject;
                    if (node.GetComponent<ClipTrigger>() == null)  // one a clip plays from stays (RemoveTarget keeps it)
                        StepsActions.Unactivate(scene.Sequence(), step.id, node.GetComponent<Target>(), ctx);  // first: it goes next
                    Interactions.RemoveTarget(node, ctx);
                    StepsActions.Unawait(scene.Sequence(), step.id, TaskKit.SelectedSignal(scene, node), ctx);
                    StepsActions.RemoveChoice(scene.Sequence(), step.id, OwnChoice(node), ctx);
                }
                return;
            }
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                Target target = Interactions.MakeTarget(node, null, ctx);
                scene.EnableDuring(step.id, node, target, ctx);
                StepsActions.SignalOn(node, target, target == null ? null : target.onSelected, scene.Sequence(), TaskKit.SelectedSignal(scene, node), ctx);
                StepsActions.Await(scene.Sequence(), step.id, TaskKit.SelectedSignal(scene, node), ctx);
                if (string.IsNullOrEmpty(action.to)) continue;
                string label = OwnChoice(node);  // its own choice: no page offers it, its selection takes it
                StepsActions.AddChoice(scene.Sequence(), step.id, label, action.to, ctx);
                StepsActions.ChooseOn(node, target, target == null ? null : target.onSelected, scene.Sequence(), label, ctx);
            }
            Rows.OneTool(action, step, scene, ctx);
        }
    }
}
