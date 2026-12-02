using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Panels;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>placard</c>: the step's page on the placard. A sheet in cells makes it of its step
    /// (<see cref="SheetWord.Made"/>: its Placard cell's words, a choice it offers, a list up over it), and it builds the
    /// page as its row (<see cref="TaskPage.BuildPage"/>), so the page's parts and what its build says are its row's, and
    /// turned off, the step shows none. An old sentence sheet's row ("Placard text reads "Select the door to open it"")
    /// quotes its words; the kit builds that step's page (<see cref="TaskPage.BuildAll"/>).
    /// </summary>
    [TaskBehavior("placard", NamesObjects = false, Fields = new[] { TaskKit.Fields.Placard },
                  About = "The step's page on the placard: its Placard cell's words (else its voice line), its choices, and a list up over it.")]
    internal sealed class PlacardBehavior : IManifestBehavior, ITaskPageContent, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, ""));  // a row its step makes: built as its reader wrote it
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            // A sentence's quote must say something; a step's own row may show its choices alone.
            if (string.IsNullOrEmpty(action.chip) && string.IsNullOrEmpty(action.Field(TaskKit.Fields.Label))) yield return "it quotes no text for the placard";
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            if (!TaskKit.MadeRows(step, scene)) return;  // a sentence's quote: the kit builds its step's page (TaskPage.BuildAll)
            string placard = TaskKit.PlacardName(scene);
            TaskPage.BuildPage(step, TaskPage.Of(step, scene), placard, SceneRoots.Find<Placard>(placard), scene, ctx);
        }

        /// <inheritdoc/>
        public void Fill(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, TaskPage page, ManifestScene scene)
        {
            // Its own words (a person's, over the step's Placard cell), else a sentence's quote.
            string said = action.Field(TaskKit.Fields.Placard);
            if (string.IsNullOrEmpty(said)) said = action.Field(TaskKit.Fields.Label);
            if (!string.IsNullOrEmpty(said)) page.Text = said;
        }
    }
}
