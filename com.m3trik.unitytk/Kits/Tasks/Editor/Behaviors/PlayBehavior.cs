using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>play</c> ("Trigger Lid Open Animation"): the row's clip plays when the take its <c>after</c> names ends (an old
    /// sentence sheet's row, which names none: the clip of the row before it in its step), or, with no take to follow, by
    /// itself as its step starts (<see cref="Interactions.AddClipStart"/>: a door that closes again once a check is done);
    /// the step awaits it either way.
    /// </summary>
    [TaskBehavior("play", Fields = new[] { "clip", After }, NamesObjects = false, About = "The row's take plays by itself, at its speed: when the take it plays after ends, or, where it names none, as its step starts.",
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
        }

        // The field a row's take it plays after rides in (its sheet's after; a row's own, set in the Manifest window).
        internal const string After = "after";

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            // A row as written (its chip) chains by its after alone, never by its place; an old sentence sheet's row,
            // which names none, follows the take of the row before it.
            string before = action.Field(After);
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(action.chip))
                foreach (var other in step.actions)
                {
                    if (other == action) break;
                    if (!string.IsNullOrEmpty(other.clip)) before = other.clip;
                }
            Clips.Play(action, step, scene, ctx);
            if (!string.IsNullOrEmpty(before))
            {
                Interactions.PlayAfter(scene.Root, action.clip, before, ctx);
                return;
            }
            // No take to follow: it plays by itself as its step starts, switched on by the step as every part is.
            ClipStart start = Interactions.AddClipStart(scene.Root, action.clip, ctx);
            if (start != null) scene.EnableDuring(step.id, start.gameObject, start, ctx);
            else scene.EnableDuring<ClipStart>(step.id, new PlannedObject(Interactions.ClipStartName(action.clip), scene.Root.transform), ctx);
        }
    }
}
