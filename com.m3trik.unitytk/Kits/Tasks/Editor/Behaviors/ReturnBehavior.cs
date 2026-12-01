using M3trik.Unitytk.Manifests;
using System.Collections.Generic;
using UnityEngine;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Steps;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>return</c> ("Return the key to the table"): each target made holdable and sent back where it rests as the last of its
    /// uses in the step ends, whatever order a person does them in (each take of the step's <c>use</c> rows it is the tool of
    /// returns it, <see cref="Interactions.SetReturns"/>, and one still to come keeps it in the hand,
    /// <see cref="ClipTrigger.AwaitsUse"/>), from that take's last pose, and as its step ends whatever use had no take or never
    /// finished (<see cref="TaskBehaviorAttribute.Returns"/>). Sent home only as the step ended, a key flew back to the hand when
    /// its latch take ended and stayed out through the door's take (the user, 2026-11-28); sent home by the sheet's last use, the
    /// keys went to the table after the lower lock, done first, and the upper lock had none (the user, 2026-12-01).
    /// </summary>
    [TaskBehavior("return", Returns = true, About = "The held object goes back where it rests as its step ends.")]
    internal sealed class ReturnBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, ""));
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
            => Rows.NeedTargets(action);

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            foreach (string path in action.targets)
            {
                var node = scene.Node(path).gameObject;
                scene.MakeHoldable(node, ctx);
                foreach (AnimationClip use in Uses(step, scene, path)) Interactions.SetReturns(scene.Root, use, node, true, ctx);
                SendHome send = Interactions.AddSendHome(node, ctx: ctx);
                scene.EnableAtEnd(step.id, node, send, ctx);
            }
        }

        // The takes of step's use rows whose tool is the node at path, that the delivery has.
        static IEnumerable<AnimationClip> Uses(SheetPlan.Shape.PlanStep step, ManifestScene scene, string path)
        {
            if (step.actions == null) yield break;
            foreach (var each in step.actions)
            {
                if (each == null || string.IsNullOrEmpty(each.clip) || !(ManifestBehaviors.Find(each) is UseBehavior)) continue;
                if (each.Field(TaskKit.Fields.Tool) != path) continue;
                AnimationClip clip = scene.Clip(each.clip);
                if (clip != null) yield return clip;
            }
        }
    }
}
