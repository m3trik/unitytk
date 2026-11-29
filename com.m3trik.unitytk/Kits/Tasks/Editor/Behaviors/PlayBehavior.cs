using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>play</c> ("Trigger Lid Open Animation"): the row's clip plays when the take its <c>after</c> names ends (an old
    /// sentence sheet's row, which names none: the clip of the row before it in its step); the step awaits it too.
    /// </summary>
    [TaskBehavior("play", Fields = new[] { "clip", After }, NamesObjects = false, About = "The row's take plays when the take it plays after ends, at its speed.",
                  Settings = new[] { nameof(TaskSettings.speed), nameof(TaskSettings.playFrom), nameof(TaskSettings.playUntil) },
                  RowSettings = new[] { nameof(TaskSettings.speed), nameof(TaskSettings.playFrom), nameof(TaskSettings.playUntil) })]
    internal sealed class PlayBehavior : IManifestBehavior, IManifestBound, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            var play = Blocks.Kit(row, "");
            play.targets = new List<string>();  // a take that plays by itself: what it moves is the take's, never a target
            string after = Blocks.Setting(row, "after");
            if (after.Length > 0) play.fields[After] = after;  // the take it follows, by name: never its row's place
            yield return new ManifestRow(step.id, play);
        }

        /// <inheritdoc/>
        public IEnumerable<(string setting, UnityEngine.Object part, string property)> Bound(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step,
                                                                                            ManifestScene scene, string target)
            => Clips.Bound(action, scene, target);

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            if (string.IsNullOrEmpty(action.clip)) yield return "it names no clip to play";
            // A row as written (its chip) chains by its after alone; one with none plays by itself as its step starts.
            if (!string.IsNullOrEmpty(action.chip) && string.IsNullOrEmpty(action.Field(After)))
                yield return "it plays by itself as its step starts, which the kit does not build yet: say the take it plays after " +
                             "(Settings after=<a take of its step>)";
        }

        // The field a row's take it plays after rides in (its sheet's after; a row's own, set in the Manifest window).
        internal const string After = "after";

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            string before = action.Field(After);
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(action.chip))
                foreach (var other in step.actions)  // an old sentence sheet's row: the take of the row before it
                {
                    if (other == action) break;
                    if (!string.IsNullOrEmpty(other.clip)) before = other.clip;
                }
            if (before == null)
            {
                ctx.Raise(TaskKit.FollowsNothingCode, $"{step.id}: '{action.text}' plays after no clip of its step: play it on a row that selects something");
                return;
            }
            Clips.Play(action, step, scene, ctx);
            Interactions.PlayAfter(scene.Root, action.clip, before, ctx);
        }
    }
}
