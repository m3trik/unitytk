using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using System.Collections.Generic;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>voice</c>: the step's narration, its Voice cell's words as its Audio cell's file (or the narration rendered for
    /// them), played as the step starts. A sheet in cells makes it of its step (<see cref="SheetWord.Made"/>), and it builds
    /// the step's sound cue as its row (<see cref="TaskKit.BuildVoice"/>), so the cue is its row's, and turned off, the step
    /// is silent. A delivered take that carries the same line leaves it to the step (<see cref="TaskKit.BuildVoices"/>).
    /// </summary>
    [TaskBehavior("voice", NamesObjects = false, About = "The step's narration plays as it starts: its Voice cell's words, its Audio cell's file.")]
    internal sealed class VoiceBehavior : IManifestBehavior, IManifestBlock
    {
        /// <inheritdoc/>
        public IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            yield return new ManifestRow(step.id, Blocks.Kit(row, ""));  // a row its step makes: built as its reader wrote it
        }

        /// <inheritdoc/>
        public IEnumerable<string> Check(SheetPlan.Shape.PlanAction action, ManifestScene scene)
        {
            yield break;  // a sound the scene lacks is said as it builds (TaskKit.SoundCode): the row is still the step's voice
        }

        /// <inheritdoc/>
        public void Apply(SheetPlan.Shape.PlanAction action, SheetPlan.Shape.PlanStep step, ManifestScene scene, OpContext ctx)
        {
            if (TaskKit.MadeRows(step, scene)) TaskKit.BuildVoice(step, scene, ctx);
        }
    }
}
