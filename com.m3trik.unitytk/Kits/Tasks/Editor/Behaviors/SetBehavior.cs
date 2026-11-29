using System.Collections.Generic;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.RenderEffects;
using M3trik.Unitytk.Steps;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>set</c> ("The solenoid LED turns amber"): each target's indicator switches to the row's
    /// <c>state</c> as its step starts, and stays: an <see cref="EmissionStateSwitch"/> on the Emission Track
    /// that shows the target's material (<see cref="RenderEffectsActions.TrackOf"/>), which the step enables. The
    /// states are the delivery's (the authoring tool's Emissive Groups: off, green, blue, amber, red...). A target
    /// the delivery brought no track for, wearing a material someone gave an emission by hand, gets one from the
    /// build (<see cref="RenderEffectsActions.AddEmissionTrack(UnityEngine.GameObject, OpContext)"/>), with the
    /// states the authoring tool gives by default: the kit switches emissive states with no DCC's record. It flashes by its
    /// settings (<see cref="TaskSettings.flash"/>, <see cref="TaskSettings.flashIntensity"/>: the task's, a row's or one
    /// object's own over them; the sheet's <c>flash</c> sets a row's).
    /// </summary>
    [TaskBehavior("set", Former = new[] { "set_state" }, Fields = new[] { "state" }, ChipFields = new[] { "{state}" },
                      Settings = new[] { nameof(TaskSettings.flash), nameof(TaskSettings.flashIntensity) },
                      About = "The object's indicator light switches to the row's state (off, green, red...) as its step starts, and stays: " +
                              "steady, or flashing by its settings, so many seconds a flash at so bright a flash.")]
    internal sealed class SetBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            var set = Blocks.Kit(row, "");
            string state = Blocks.Setting(row, "state");
            // The state its targets' light switches to: the sheet's, where a person gave the row none of its own (the window's).
            if (state.Length > 0 && string.IsNullOrEmpty(set.Field("state"))) set.fields["state"] = state;
            yield return new ManifestRow(step.id, set);
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            foreach (string issue in Rows.NeedTargets(action)) yield return issue;
            string state = action.Field("state");
            if (string.IsNullOrEmpty(state))
            {
                yield return "it names no state to switch to";
                yield break;
            }
            foreach (string path in action.targets ?? new List<string>())
            {
                var node = scene.Node(path);
                if (node == null) continue;  // a node the delivery lacks is the scene's own issue
                EmissionTrack track = RenderEffectsActions.TrackOf(node.gameObject);
                UnityEngine.Material emits = track == null ? RenderEffectsActions.Emitting(node.gameObject) : null;
                if (track == null && emits == null)
                {
                    yield return $"'{path}' wears no material that emits, and no Emission Track shows it: it has no states " +
                                 "(give its material an emission, or the part an emissive group with states)";
                    continue;
                }
                // The states it has: its track's, else those the build gives the track it makes for its material.
                List<string> has = track != null ? track.states.ConvertAll(s => s.name)
                                                 : new List<EmissionState>(RenderEffectsActions.DefaultStates(emits)).ConvertAll(s => s.name);
                if (!has.Contains(state))
                    yield return $"'{path}' has no state '{state}'; it has " + (has.Count > 0 ? string.Join(", ", has) : "none");
            }
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            string state = action.Field("state");
            foreach (string path in action.targets)
            {
                UnityEngine.GameObject node = scene.Node(path).gameObject;
                TaskSettings own = scene.Settings<TaskSettings>(step.id, path, action);  // the task's flash, a row's or the object's over it
                // A dry run's: a track the build would make is planned, and what goes on it with it.
                PlannedObject planned = RenderEffectsActions.PlannedTrack(node);
                EmissionTrack track = RenderEffectsActions.AddEmissionTrack(node, ctx);
                if (track == null)
                {
                    if (RenderEffectsActions.AddStateSwitch(planned, state, ctx, own.flash, own.flashIntensity))
                        scene.EnableDuring<EmissionStateSwitch>(step.id, planned, ctx);
                    continue;
                }
                scene.Hold(track);
                // Null in a dry run: the step's enabling it is planned by its type.
                EmissionStateSwitch change = RenderEffectsActions.AddStateSwitch(track, state, ctx: ctx, flash: own.flash,
                                                                                 flashIntensity: own.flashIntensity);
                scene.EnableDuring(step.id, track.gameObject, change, ctx);
            }
        }
    }
}
