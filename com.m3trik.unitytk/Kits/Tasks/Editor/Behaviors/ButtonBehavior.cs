using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>button</c>: a labeled choice on the placard moves the task, as its To says: on (<c>next</c>, waiting at the step's end, or
    /// at its start with <c>when=start</c>), to a step, back to the first (<c>restart</c>), out (<c>exit</c>), or nowhere (<c>retry</c>:
    /// a wrong answer, whose step is then a question); built by its parts <c>pause</c>, <c>goto</c>, <c>exit</c> and <c>option</c>.
    /// </summary>
    [TaskBehavior("button", NamesObjects = false, Chooses = true, Offers = true,
                  About = "A labeled choice moves the task: on, to a step, back to the start, out, or, a wrong answer, nowhere.",
                  Fields = new[] { "label", "to" },
                  Settings = new[] { nameof(TaskSettings.pauseWhen), nameof(TaskSettings.reply), nameof(TaskSettings.wrong), nameof(TaskSettings.labelSeparators) })]
    internal sealed class ButtonBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            string to = Blocks.Cell(row, "to").ToLowerInvariant();
            SheetPlan.Shape.PlanAction made;
            if (to == "retry") made = Blocks.Kit(row, "option");  // a wrong answer: the step is a question
            else if (to == "next" && Asks(step, row.behavior))
            {
                made = Blocks.Kit(row, "option");  // the question's right answer
                made.fields[TaskKit.Fields.Value] = "correct";
            }
            else if (to == "next")
            {
                made = Blocks.Kit(row, "pause");
                if (Blocks.Is(row, "when", "start")) made.settings[nameof(TaskSettings.pauseWhen)] = "Start";
            }
            else if (to == "exit") made = Blocks.Kit(row, "exit");
            else
            {
                made = Blocks.Kit(row, "goto");  // a step's ID, or restart: the first step again, as the reader makes a sheet's
                if (to == "restart" && made.restart != true && plan?.steps != null && plan.steps.Count > 0)
                {
                    made.restart = true;
                    made.to = plan.steps[0].id;  // a row added in the Manifest window, which no reader read
                }
            }
            // Offered as its step starts is a Next's alone: any other choice ends its step, so is offered as it ends, and a
            // question's right answer with its wrong ones.
            if (Blocks.Is(row, "when", "start") && !made.settings.ContainsKey(nameof(TaskSettings.pauseWhen)))
                made.warnings.Add(Blocks.Stray(row, "when", $"a button row with To {Blocks.Cell(row, "to")}" +
                                                            (to == "next" ? " in a step that asks a question" : "")));
            yield return new ManifestRow(step.id, made);
        }

        // Whether step is a question: a row of its block (own) is a wrong answer (its To retry).
        static bool Asks(SheetPlan.Shape.PlanStep step, string own)
        {
            if (step.actions == null) return false;
            foreach (var each in step.actions)
                if (each != null && each.behavior == own && string.Equals(Blocks.Cell(each, "to"), "retry", System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }
}
