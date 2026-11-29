using M3trik.Unitytk.Manifests;
using System.Linq;
using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;
using M3trik.Unitytk.RenderEffects;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>highlight</c> ("Highlight the door"): each target is marked while its step runs, as its row's mark says
    /// (<see cref="TaskSettings.mark"/>: the part itself glowing, by default; a ring round a small part, at least its
    /// <see cref="TaskSettings.ringSize"/> across; an outline round a region), pulsing by default
    /// (<see cref="TaskSettings.style"/>; auto: pulsing only where the task asks the user to act on it, a row that
    /// <see cref="TaskBehaviorAttribute.ActsOn"/> it, steady where it only points it out; steady), as many times as its row's
    /// <see cref="TaskSettings.pulses"/> says, then lit (-1: as long as it shows). One Highlight per part;
    /// where its rows mark it differently, each row's look is enabled during its step (<see cref="HighlightLook"/>).
    /// </summary>
    [TaskBehavior("highlight",
                      About = "The object is highlighted while its step runs, pulsing from its color to a grayer one and back (as long as it runs, or so many times and then lit, as its pulses say): the part itself glowing, a ring round a small one or an outline round a region, as its mark says; its style, color, strength, floor, desaturation, pulses and ring size are its settings.",
                      Settings = new[] { nameof(TaskSettings.style), nameof(TaskSettings.mark), nameof(TaskSettings.color), nameof(TaskSettings.highlightStrength), nameof(TaskSettings.pulses),
                                         nameof(TaskSettings.highlightFloor), nameof(TaskSettings.highlightDesaturation), nameof(TaskSettings.highlightEdge), nameof(TaskSettings.ringSize),
                                         nameof(TaskSettings.highlightNeutral), nameof(TaskSettings.cueWhen) })]
    internal sealed class HighlightBehavior : IManifestBehavior
    {
        /// <summary>Whether a step of <paramref name="plan"/> asks the user to act on the node at <paramref name="path"/> (a row targets it).</summary>
        /// <param name="plan">The plan (null: none does).</param>
        /// <param name="path">A node's path, as the plan names it.</param>
        internal static bool ActedOn(SheetPlan.Shape.Payload plan, string path)
        {
            if (plan == null || plan.steps == null) return false;
            foreach (var step in plan.steps)
                if (step.actions != null)
                    foreach (var each in step.actions)
                        if (each != null && TaskBehaviors.Traits(each.behavior).ActsOn && each.targets != null && each.targets.Contains(path)) return true;
            return false;
        }

        /// <summary>
        /// The colour a highlight by <paramref name="own"/> glows: its colour, as given, for a mark around the part (a ring, a
        /// border: lines, which the cue blue is light enough to show) and for any colour set for it; for a part that glows
        /// on its own surfaces while the colour is left at the cue blue, the delivery's highlight colour
        /// (<see cref="Highlight.DefaultColor"/>, the deeper blue the DCC keys), and either at the share of it a full
        /// highlight is added at (<see cref="TaskSettings.highlightStrength"/>). Light added to a surface reads far paler
        /// than a line of it: the cue blue, added whole, washed a red door white, and the deeper blue lavender.
        /// </summary>
        /// <param name="own">The settings the highlight is built by.</param>
        internal static Color GlowColor(TaskSettings own)
        {
            if (own.mark != HighlightMark.Full) return own.color;
            Color glow = own.color == Indicators.Indicator.DefaultColor ? Highlight.DefaultColor : own.color;
            float share = Mathf.Clamp01(own.highlightStrength);
            return new Color(glow.r * share, glow.g * share, glow.b * share, glow.a);
        }

        /// <summary>Whether the plan's highlight rows of the node at <paramref name="path"/> give it more than one look (its mark, its colour, its pulses).</summary>
        /// <param name="scene">The delivery, its plan and settings.</param>
        /// <param name="path">A node's path, as the plan names it.</param>
        internal static bool LooksDiffer(ManifestScene scene, string path)
        {
            var looks = Looks(scene, path).Select(row => (row.mark, row.color, row.ringSize, row.neutral, row.pulses)).ToList();
            return looks.Skip(1).Any(look => look != looks[0]);
        }

        // Each highlight row of the part at path, with its look (its mark, colour, ring size, neutral base and pulse count), in plan order.
        static IEnumerable<(SheetPlan.Shape.PlanAction action, HighlightMark mark, Color color, float ringSize, bool neutral, int pulses)> Looks(ManifestScene scene, string path)
        {
            if (scene.Plan == null || scene.Plan.steps == null) yield break;
            foreach (var step in scene.Plan.steps)
            {
                if (step.actions == null) continue;
                foreach (var each in step.actions)
                {
                    if (each == null || each.targets == null || !each.targets.Contains(path) || !(ManifestBehaviors.Find(each.behavior) is HighlightBehavior)) continue;
                    TaskSettings own = scene.Settings<TaskSettings>(step.id, path, each);
                    yield return (each, own.mark, GlowColor(own), Mathf.Max(0f, own.ringSize), own.highlightNeutral, Mathf.Max(-1, own.pulses));
                }
            }
        }

        // The shape a row's mark draws: an outline for a border, a ring for a ring; a full highlight's, by its size.
        static MarkShape ShapeOf(HighlightMark mark)
            => mark == HighlightMark.Border ? MarkShape.Outline : mark == HighlightMark.Ring ? MarkShape.Ring : MarkShape.Auto;

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
            => Rows.NeedTargets(action);

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                TaskSettings own = scene.Settings<TaskSettings>(step.id, path, action);
                bool acted = ActedOn(scene.Plan, path);
                bool pulse = own.style == HighlightStyle.Auto ? acted : own.style == HighlightStyle.Pulse;
                // The mark its row asks for: the part itself glowing (full), or marked around, a ring or an outline whatever
                // its size on screen; the user's next act never goes out.
                bool around = own.mark != HighlightMark.Full;
                MarkShape shape = ShapeOf(own.mark);
                // Its pulse's low point, on what is acted on or only looked at: how much of it shows there (1: all of it;
                // 0: the part's own look) and how far toward gray its color is.
                float floor = own.highlightFloor;
                Color color = GlowColor(own);
                Highlight glow = RenderEffectsActions.AddHighlight(node, pulse, ctx: ctx, halo: around, floor: floor, color: color,
                                                                   ringEdge: own.highlightEdge, shape: shape, ringSize: own.ringSize,
                                                                   neutral: own.highlightNeutral, pulseCount: own.pulses, ease: own.cueEase,
                                                                   desaturation: own.highlightDesaturation);
                RenderEffectsActions.SetPulse(glow, pulse, ctx);
                RenderEffectsActions.SetDesaturation(glow, own.highlightDesaturation, ctx);
                RenderEffectsActions.SetEase(glow, own.cueEase, ctx);
                RenderEffectsActions.SetRingEdge(glow, own.highlightEdge, ctx);
                if (LooksDiffer(scene, path))
                {
                    // Its rows mark it differently (a ring as a tool is introduced, its own glow after): one Highlight a
                    // part, so each row's step gives it that row's look as it starts (the last row's had won for all).
                    // The Highlight holds its first row's look, set by that row alone (a dry run plans it once, as a build
                    // makes it once), never an earlier build's left on it.
                    if (Looks(scene, path).First().action == action)
                    {
                        RenderEffectsActions.SetColor(glow, color, ctx);
                        RenderEffectsActions.SetMark(glow, around, floor, 1f, ctx, shape);
                        RenderEffectsActions.SetRingSize(glow, own.ringSize, ctx);
                        RenderEffectsActions.SetNeutral(glow, own.highlightNeutral, ctx);
                        RenderEffectsActions.SetPulses(glow, own.pulses, ctx);
                    }
                    HighlightLook look = RenderEffectsActions.AddLook(node, around, shape, color, own.ringSize, own.highlightNeutral, ctx: ctx,
                                                                      pulseCount: own.pulses);
                    scene.EnableDuring(step.id, node, look, ctx);
                }
                else
                {
                    RenderEffectsActions.SetColor(glow, color, ctx);
                    RenderEffectsActions.SetMark(glow, around, floor, 1f, ctx, shape);
                    RenderEffectsActions.SetRingSize(glow, own.ringSize, ctx);
                    RenderEffectsActions.SetNeutral(glow, own.highlightNeutral, ctx);
                    RenderEffectsActions.SetPulses(glow, own.pulses, ctx);
                }
                Cues.During(scene, step, node, glow, new[] { node.transform }, own, ctx);
            }
        }
    }
}
