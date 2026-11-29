using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;
using M3trik.Unitytk.RenderEffects;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>ghost</c> ("DOOR is ghosted"): each target goes see-through as its step starts, so what is behind it shows (the
    /// filter a row of the step highlights), and comes back for its span's end: as its step ends, or, with the row's
    /// <c>until</c>, as that step starts. It stays shown throughout, at <see cref="TaskSettings.opacity"/> (by default the
    /// effect recipe's <c>ghost_opacity</c>, as a delivery keys one), ramping there and back over <see cref="TaskSettings.fade"/>.
    /// The fades' parts build it: a <see cref="FadeTo"/> to the ghost's opacity, enabled as the step starts, and one back to 1,
    /// enabled as its span ends. Below 1 a <see cref="Fade"/>'s renderers wear their blended twins (no depth written, drawn
    /// after the opaque scene), so a ghosted part never hides what it reveals or fights it for depth. Its see-through may be
    /// shaped (<see cref="FadeTo.Shaped"/>): graded to <see cref="TaskSettings.ghostEdge"/> at its rim over
    /// <see cref="TaskSettings.ghostFalloff"/> of the way in, so a door clears in the middle and stays framed, and its
    /// inside hidden (<see cref="TaskSettings.ghostInside"/> off), so its nearest surface alone shows; both fades carry it.
    /// </summary>
    [TaskBehavior("ghost", About = "The object goes see-through as its step starts, so what is behind it shows, until its span ends (its step, or until a named step starts); its rim may stay more opaque than its middle, and its inside hidden.",
                  Settings = new[] { nameof(TaskSettings.opacity), nameof(TaskSettings.fade), nameof(TaskSettings.ghostEdge),
                                     nameof(TaskSettings.ghostFalloff), nameof(TaskSettings.ghostInside) })]
    internal sealed class GhostBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            var ghost = Blocks.Kit(row, "", ("edge", nameof(TaskSettings.ghostEdge)), ("falloff", nameof(TaskSettings.ghostFalloff)),
                                   ("inside", nameof(TaskSettings.ghostInside)));
            string until = Blocks.Setting(row, "until");
            if (until.Length > 0) ghost.fields["until"] = until;  // its span: this builder ends it (Until)
            yield return new ManifestRow(step.id, ghost);
        }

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
                TaskSettings settings = scene.Settings<TaskSettings>(step.id, path, action);
                float seconds = settings.fade, opacity = Mathf.Clamp(settings.opacity, 0.01f, 1f);
                float rim = Fade.RimFor(opacity, settings.ghostEdge), falloff = settings.ghostFalloff;
                bool inside = settings.ghostInside;
                // The see-through one first: a part with no Fade yet rests shown, never hidden (a fade in's rest).
                FadeTo ghost = RenderEffectsActions.AddFadeTo(node, opacity, seconds, ctx: ctx, rim: rim, falloff: falloff, inside: inside);
                RenderEffectsActions.SetSeconds(ghost, seconds, ctx);
                scene.EnableDuring(step.id, node, ghost, ctx);
                // Back the same way: the grade lifts as the part comes back.
                FadeTo back = RenderEffectsActions.AddFadeTo(node, 1f, seconds, ctx: ctx, rim: rim, falloff: falloff, inside: inside);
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
