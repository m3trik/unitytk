using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>use</c> ("Selecting the bolt with wrench in hand triggers Bolt Removal Animation"): each target
    /// a target requiring the action's tool in hand (made holdable) where it names one, playing the action's
    /// clip when selected, selectable while its step runs; the step awaits the clip's end. A tool the clip
    /// moves is lent to it and comes back to the hand after; one it does not move goes to the part the clip
    /// moves and works there while it plays (a wrench on the bolt it turns out). How it plays is the object's
    /// settings' (<see cref="TaskSettings.useTrigger"/>): a click, held to play, or a timed press. A row whose <c>after</c> names a
    /// take of its step waits for it (<see cref="ClipTrigger.after"/>): one object used twice in a step, in turn.
    /// </summary>
    [TaskBehavior("use", ActsOn = true,
                      About = "Selecting the object, with the row's tool in hand, plays its take: a click, or by its settings held to play, " +
                              "a timed press, or the thing in hand brought near (which then stays where it was placed, by its settings).",
                      // Its parts' too: a row brought near is built by place, and a person tunes it as the use row it is.
                      Settings = new[] { nameof(TaskSettings.useTrigger), nameof(TaskSettings.hold), nameof(TaskSettings.releaseRewinds),
                                         nameof(TaskSettings.refusedReply), nameof(TaskSettings.placedStays), nameof(TaskSettings.speed),
                                         nameof(TaskSettings.playFrom), nameof(TaskSettings.playUntil) },
                      RowSettings = new[] { nameof(TaskSettings.speed), nameof(TaskSettings.playFrom), nameof(TaskSettings.playUntil) },
                      Suffix = new[] { nameof(TaskSettings.useTrigger) },
                      Fields = new[] { "clip", "tool", PlayBehavior.After })]
    internal sealed class UseBehavior : IManifestBehavior, IManifestBound, ITaskPageContent, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            // Its trigger, as the sheet's children say it: a selection; a press held (for its hold's seconds, or while held,
            // rewinding as it is let go where its release says); or the part in hand brought near its slot (built by place).
            // A hold or a release on any other trigger is said and left out: which press was meant is never guessed.
            bool near = Blocks.Is(row, "trigger", "near"), held = Blocks.Is(row, "trigger", "hold");
            var use = Blocks.Kit(row, near ? "place" : "");
            string with = row.Field("with");
            // The take of its step it waits for (its after): one object used twice in a step, in turn, a trigger each.
            string after = Blocks.Setting(row, "after");
            if (after.Length > 0 && string.IsNullOrEmpty(use.Field(PlayBehavior.After))) use.fields[PlayBehavior.After] = after;  // a person's own first
            if (!string.IsNullOrEmpty(with) && string.IsNullOrEmpty(use.Field(TaskKit.Fields.Tool))) use.fields[TaskKit.Fields.Tool] = with;  // a person's own first
            if (held)
            {
                bool timed = Blocks.Written(row, "hold").Length > 0;
                use.settings[nameof(TaskSettings.useTrigger)] = (timed ? UseTrigger.TimedPress : UseTrigger.HoldToPlay).ToString();
                if (Blocks.Is(row, "release", "rewind")) use.settings[nameof(TaskSettings.releaseRewinds)] = "true";
            }
            else
            {
                string trigger = $"a use row with trigger={Blocks.Setting(row, "trigger")}";
                foreach (string stray in new[] { "hold", "release" })
                    if (Blocks.Written(row, stray).Length > 0)
                    {
                        use.settings.Remove(stray == "hold" ? nameof(TaskSettings.hold) : stray);
                        use.warnings.Add(Blocks.Stray(row, stray, trigger, near ? "" : "write trigger=hold for a press held"));
                    }
            }
            yield return new ManifestRow(step.id, use);
        }

        /// <inheritdoc/>
        public IEnumerable<(string setting, UnityEngine.Object part, string property)> Bound(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step,
                                                                                            ManifestScene scene, string target)
            => Clips.Bound(action, scene, target);

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            foreach (string problem in Rows.NeedTargets(action, "select")) yield return problem;
            if (string.IsNullOrEmpty(action.clip)) yield return "it names no clip to play";
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            string named = action.Field(TaskKit.Fields.Tool);
            GameObject tool = string.IsNullOrEmpty(named) ? null : scene.Node(named).gameObject;
            if (tool != null) scene.MakeHoldable(tool, ctx);
            Clips.Play(action, step, scene, ctx);
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                Interactions.MakeTarget(node, tool, ctx);
                Refusals.Say(scene, step, action, path, node, tool, ctx);
                TaskSettings own = scene.Settings<TaskSettings>(step.id, path, action);
                Clips.Trigger(node, action.clip, step, scene, tool, own.useTrigger, own, ctx, action.Field(PlayBehavior.After));
                scene.EnableDuring(step.id, node, node.GetComponent<Target>(), ctx);
            }
            Rows.OneTool(action, step, scene, ctx);
        }

        /// <inheritdoc/>
        public void Fill(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, TaskPage page, ManifestScene scene)
        {
            if (Refusals.Says(scene, step, action)) page.OnPlacard = true;  // a refusal is said on the placard
        }
    }
}
