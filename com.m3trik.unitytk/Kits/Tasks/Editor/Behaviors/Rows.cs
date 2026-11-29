using System;
using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.Steps;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks
{
    // What every builder's check shares: a row that does something to what it names, naming nothing.
    static class Rows
    {
        // "it names nothing to <verb>" where action names no target (verb: what its rows do to them; null: its
        // behavior's name in words, fade_in: fade in); nothing where it names one.
        internal static IEnumerable<string> NeedTargets(SheetPlan.Shape.PlanAction action, string verb = null)
        {
            if (action.targets != null && action.targets.Count > 0) yield break;
            yield return $"it names nothing to {verb ?? (action.behavior ?? "").Replace('_', ' ')}";
        }

        // A target the plan's rows act on asking different things in hand (one a tool, another another, or none) asks for each
        // step's own as that step starts (Target.Require, a call on the step's start): one object acted on otherwise in
        // different steps, as a part selected bare to take it out and later reached with its replacement. Called once the
        // row's targets are made; nothing where every row acting on a target agrees, which then asks one thing throughout.
        internal static void OneTool(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            if (action.targets == null) return;
            string own = action.Field(TaskKit.Fields.Tool) ?? "";
            foreach (string path in action.targets)
            {
                var asked = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (_, row) in PlanOrder.All(scene.Plan))
                    if (row.targets != null && row.targets.Contains(path) && TaskBehaviors.Traits(row.behavior).ActsOn)
                        asked.Add(row.Field(TaskKit.Fields.Tool) ?? "");
                if (asked.Count < 2) continue;
                Transform node = scene.Node(path);
                Target target = node != null ? node.GetComponent<Target>() : null;
                if (target == null) continue;  // a dry run only planned it: the live run wires it
                Holdable tool = null;
                if (own.Length > 0)
                {
                    Transform held = scene.Node(own);
                    tool = held != null ? held.GetComponent<Holdable>() : null;
                    if (tool == null) continue;  // planned in a dry run: wired by the live one
                }
                StepsActions.CallOnEnter(scene.Sequence(), step.id, target, nameof(Target.Require), tool, typeof(Holdable), ctx);
            }
        }
    }
}
