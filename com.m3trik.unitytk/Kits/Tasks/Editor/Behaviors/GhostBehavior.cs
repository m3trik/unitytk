using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;
using M3trik.Unitytk.RenderEffects;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>ghost</c> ("DOOR is ghosted"): each target goes see-through as its step starts, so what is behind it shows (the
    /// filter a row of the step highlights), and comes back for its span's end: as its step ends, or, with the row's
    /// <c>until</c>, as that step starts. It stays shown throughout, at <see cref="FadeTo.GhostAlpha"/> (the effect
    /// recipe's <c>ghost_opacity</c>, as a delivery keys one), ramping there and back over <see cref="TaskSettings.fadeSeconds"/>.
    /// The fades' parts build it: a <see cref="FadeTo"/> to the ghost's opacity, enabled as the step starts, and one back to 1,
    /// enabled as its span ends. Below 1 a <see cref="Fade"/>'s renderers wear their blended twins (no depth written, drawn
    /// after the opaque scene), so a ghosted part never hides what it reveals or fights it for depth.
    /// </summary>
    [TaskBehavior("ghost", About = "The object goes see-through as its step starts, so what is behind it shows, until its span ends (its step, or until a named step starts).",
                  Settings = new[] { nameof(TaskSettings.fadeSeconds) })]
    internal sealed class GhostBehavior : IManifestBehavior
    {
        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            foreach (string why in Rows.NeedTargets(action)) yield return why;
            string until = Until(action, null);
            if (until.Length > 0 && !scene.Plan.steps.Exists(s => s.id == until))
                yield return $"its until names no step of the task ('{until}'): name a later step, or step (while its own step runs)";
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            string until = Until(action, step);
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                float seconds = scene.Settings<TaskSettings>(step.id, path, action).fadeSeconds;
                // The see-through one first: a part with no Fade yet rests shown, never hidden (a fade in's rest).
                FadeTo ghost = RenderEffectsActions.AddFadeTo(node, FadeTo.GhostAlpha, seconds, ctx: ctx);
                RenderEffectsActions.SetSeconds(ghost, seconds, ctx);
                scene.EnableDuring(step.id, node, ghost, ctx);
                FadeTo back = RenderEffectsActions.AddFadeTo(node, 1f, seconds, ctx: ctx);
                RenderEffectsActions.SetSeconds(back, seconds, ctx);
                if (until == step.id) scene.EnableAtEnd(step.id, node, back, ctx);
                else scene.EnableDuring(until, node, back, ctx);
            }
        }

        /// <summary>
        /// The step <paramref name="action"/>'s span ends at: the step its <c>until</c> names (spelled as a step's ID is),
        /// else its own (<paramref name="step"/>'s ID; empty where <paramref name="step"/> is null).
        /// </summary>
        static string Until(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step)
        {
            string until = (action.Field("until") ?? "").Trim();
            if (until.Length == 0 || string.Equals(until, "step", System.StringComparison.OrdinalIgnoreCase)) return step?.id ?? "";
            return until.ToUpperInvariant().Replace('.', '_');
        }
    }
}
