using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Panels;
using M3trik.Unitytk.Steps;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>check</c> ("Checklist item 'Door open' gets a check mark"): the item is ticked as its step's work is done, on
    /// the latest list before it that lists it: a row of its partner's (<see cref="TaskBehaviorAttribute.Partner"/>,
    /// <c>checklist</c>). A step that asks something of the user (an act on a part, a choice) ticks as it ends; one that
    /// asks nothing (it only says the answer was right) has no work to wait for and ticks as it starts, so the tick is
    /// seen while the step is heard (ticked at its end, a list's last tick went with the list, never seen).
    /// </summary>
    [TaskBehavior("check", Fields = new[] { "label" }, NamesObjects = false, Partner = "checklist",
                      About = "The item is ticked on the checklist as its step's work is done: as the step ends where it asks the user to act or choose, as it starts where it asks nothing.")]
    internal sealed class CheckBehavior : IManifestBehavior, ITaskPageContent, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, ""));
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            string item = action.Field(TaskKit.Fields.Label);
            if (string.IsNullOrEmpty(item)) yield return "it names no item to tick";
            else if (Checklists.ListStep(action, scene) == null) yield return $"no checklist before it lists '{item}'";
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            string placard = TaskKit.PlacardName(scene), item = action.Field(TaskKit.Fields.Label);
            string list = TaskKit.ChecklistName(Checklists.ListStep(action, scene));
            PlacardTick tick = PanelsActions.AddTick(placard, list, item, ctx: ctx);
            if (Asks(step))
            {
                if (tick != null) scene.EnableAtEnd(step.id, tick.gameObject, tick, ctx);
                else scene.EnableAtEnd<PlacardTick>(step.id, PanelsActions.PlannedTick(placard, list, item), ctx);
            }
            else if (tick != null) scene.EnableFrom(step.id, tick.gameObject, tick, ctx);
            else scene.EnableFrom<PlacardTick>(step.id, PanelsActions.PlannedTick(placard, list, item), ctx);
        }

        /// <summary>Whether <paramref name="step"/> asks something of the user: a row has them act on a part
        /// (<see cref="TaskBehaviorAttribute.ActsOn"/>) or choose what follows (<see cref="TaskBehaviorAttribute.Chooses"/>).</summary>
        internal static bool Asks(SheetPlan.Shape.PlanStep step)
        {
            if (step == null || step.actions == null) return false;
            foreach (var each in step.actions)
            {
                if (each == null) continue;
                TaskBehaviorAttribute traits = TaskBehaviors.Traits(each);
                if (traits.ActsOn || traits.Chooses) return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public void Fill(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, TaskPage page, ManifestScene scene)
            => page.OnPlacard = true;  // its tick is on the placard's list
    }
}
