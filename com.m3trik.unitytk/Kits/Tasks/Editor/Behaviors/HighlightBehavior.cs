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
    /// A target that is a group of the parts its step has the user act on (two locks under one node, each unlocked in
    /// its turn) is marked part by part (<see cref="Marks"/>), as an arrow stands at each: each part's mark goes as that
    /// part is done and stays while another's take plays, so what glows is what is still to do.
    /// </summary>
    [TaskBehavior("highlight",
                      About = "The object is highlighted while its step runs, pulsing (as long as it runs, or so many times and then lit, as its pulses say): the part itself glowing, a ring round a small one or an outline round a region, as its mark says; its style, color, strength, floor, pulses and ring size are its settings.",
                      Settings = new[] { nameof(TaskSettings.style), nameof(TaskSettings.mark), nameof(TaskSettings.color), nameof(TaskSettings.highlightStrength), nameof(TaskSettings.pulses),
                                         nameof(TaskSettings.highlightFloor), nameof(TaskSettings.highlightEdge), nameof(TaskSettings.ringSize),
                                         nameof(TaskSettings.highlightNeutral), nameof(TaskSettings.cueWhen) })]
    internal sealed class HighlightBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            // A ring's least diameter is its size, as the sheet spells it; the kit keeps it as the highlight's ring size.
            yield return new ManifestRow(step.id, Blocks.Kit(row, "", ("size", nameof(TaskSettings.ringSize))));
        }

        /// <summary>Whether a step of <paramref name="plan"/> asks the user to act on the node at <paramref name="path"/> (a row targets it).</summary>
        /// <param name="plan">The plan (null: none does).</param>
        /// <param name="path">A node's path, as the plan names it.</param>
        internal static bool ActedOn(SheetPlan.Shape.Payload plan, string path)
        {
            if (plan == null || plan.steps == null) return false;
            foreach (var step in plan.steps)
                if (step.actions != null)
                    foreach (var each in step.actions)
                        if (each != null && TaskBehaviors.Traits(each).ActsOn && each.targets != null && each.targets.Contains(path)) return true;
            return false;
        }

        /// <summary>
        /// The colour a highlight by <paramref name="own"/> glows: its colour, as given, for a mark around the part (a ring, a
        /// border); for a part that glows on its own surfaces, at the share of it a full highlight is added at
        /// (<see cref="TaskSettings.highlightStrength"/>: whole by default, as the DCC tool keys a highlight).
        /// </summary>
        /// <param name="own">The settings the highlight is built by.</param>
        internal static Color GlowColor(TaskSettings own)
        {
            if (own.mark != HighlightMark.Full) return own.color;
            float share = Mathf.Clamp01(own.highlightStrength);
            return new Color(own.color.r * share, own.color.g * share, own.color.b * share, own.color.a);
        }

        /// <summary>
        /// What a highlight at <paramref name="node"/> marks in <paramref name="step"/>: the node itself; or, where the node
        /// is nothing but parts the step has the user act on (a group named for two locks, each a row's own target), each of
        /// those parts, so each is marked for as long as it is still to do. A region that holds more than what is acted on
        /// (a panel with one button to press) is marked as it is.
        /// </summary>
        /// <param name="scene">The delivery, its plan and settings.</param>
        /// <param name="step">The step the highlight's row is in.</param>
        /// <param name="node">The node the row names.</param>
        internal static List<GameObject> Marks(ManifestScene scene, SheetPlan.Shape.PlanStep step, Transform node)
        {
            var parts = new List<GameObject>();
            foreach (GameObject acted in Cues.ActedOn(scene, step, new[] { node }))
                if (acted.transform != node && acted.transform.IsChildOf(node)) parts.Add(acted);
            if (parts.Count == 0 || !Covers(node, parts))
            {
                parts.Clear();
                parts.Add(node.gameObject);
            }
            return parts;
        }

        // Whether everything a highlight on node would light lies in one of parts: a cue under it (an arrow, exempt from
        // its effects) is no part of it.
        static bool Covers(Transform node, List<GameObject> parts)
        {
            foreach (Renderer shown in node.GetComponentsInChildren<Renderer>(true))
            {
                EffectExempt apart = shown.GetComponentInParent<EffectExempt>(true);
                if (apart != null && apart.enabled && apart.transform != node && apart.transform.IsChildOf(node)) continue;
                bool within = false;
                foreach (GameObject part in parts) within |= shown.transform.IsChildOf(part.transform);
                if (!within) return false;
            }
            return true;
        }

        /// <summary>Whether the plan's highlight rows that mark <paramref name="node"/> give it more than one look (its mark, its colour, its pulses).</summary>
        /// <param name="scene">The delivery, its plan and settings.</param>
        /// <param name="node">A marked object (<see cref="Marks"/>).</param>
        internal static bool LooksDiffer(ManifestScene scene, GameObject node)
        {
            var looks = Looks(scene, node).Select(row => (row.mark, row.color, row.ringSize, row.neutral, row.pulses)).ToList();
            return looks.Skip(1).Any(look => look != looks[0]);
        }

        // Each highlight row that marks node, with its look (its mark, colour, ring size, neutral base and pulse count), in plan order.
        static IEnumerable<(SheetPlan.Shape.PlanAction action, HighlightMark mark, Color color, float ringSize, bool neutral, int pulses)> Looks(ManifestScene scene, GameObject node)
        {
            if (scene.Plan == null || scene.Plan.steps == null) yield break;
            foreach (var step in scene.Plan.steps)
            {
                if (step.actions == null) continue;
                foreach (var each in step.actions)
                {
                    if (each == null || each.targets == null || !(ManifestBehaviors.Find(each) is HighlightBehavior)) continue;
                    foreach (string path in each.targets)
                    {
                        Transform named = scene.Node(path);
                        if (named == null || !(named == node.transform || node.transform.IsChildOf(named)) || !Marks(scene, step, named).Contains(node)) continue;
                        TaskSettings own = scene.Settings<TaskSettings>(step.id, path, each);
                        yield return (each, own.mark, GlowColor(own), Mathf.Max(0f, own.ringSize), own.highlightNeutral, Mathf.Max(-1, own.pulses));
                    }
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
                Transform named = scene.Node(path);
                TaskSettings own = scene.Settings<TaskSettings>(step.id, path, action);
                // The mark its row asks for: the part itself glowing (full), or marked around, a ring or an outline whatever
                // its size on screen; the user's next act never goes out.
                bool around = own.mark != HighlightMark.Full;
                MarkShape shape = ShapeOf(own.mark);
                float floor = own.highlightFloor;  // its low point, on what is acted on or only looked at (0: the part's own look)
                Color color = GlowColor(own);
                foreach (GameObject node in Marks(scene, step, named))
                {
                    bool acted = node.transform != named || ActedOn(scene.Plan, path);  // a part marked for its group is one a row acts on
                    bool pulse = own.style == HighlightStyle.Auto ? acted : own.style == HighlightStyle.Pulse;
                    Highlight glow = RenderEffectsActions.AddHighlight(node, pulse, ctx: ctx, halo: around, floor: floor, color: color,
                                                                       ringEdge: own.highlightEdge, shape: shape, ringSize: own.ringSize,
                                                                       neutral: own.highlightNeutral, pulseCount: own.pulses, ease: own.cueEase);
                    RenderEffectsActions.SetPulse(glow, pulse, ctx);
                    RenderEffectsActions.SetEase(glow, own.cueEase, ctx);
                    RenderEffectsActions.SetRingEdge(glow, own.highlightEdge, ctx);
                    if (LooksDiffer(scene, node))
                    {
                        // Its rows mark it differently (a ring as a tool is introduced, its own glow after): one Highlight a
                        // part, so each row's step gives it that row's look as it starts (the last row's had won for all).
                        // The Highlight holds its first row's look, set by that row alone (a dry run plans it once, as a build
                        // makes it once), never an earlier build's left on it.
                        if (Looks(scene, node).First().action == action)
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
}
