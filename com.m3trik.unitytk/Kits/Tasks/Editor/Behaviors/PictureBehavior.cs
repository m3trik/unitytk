using System.Collections.Generic;
using M3trik.Unitytk.Manifests;

namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>
    /// <c>picture</c>: the placard's screen shows something live (its target from the camera its <c>where</c> names, else one the
    /// kit places; or an <c>image</c> or a <c>video</c>), captioned by its Label, until its <c>until</c> (by default its step), built
    /// by its part <c>display</c> (<see cref="DisplayBehavior"/>), which also takes it away.
    /// </summary>
    [TaskBehavior("picture", Former = new[] { "pip" }, About = "The placard's screen shows the object live, or an image or a video, until its span ends.",
                  Settings = new[] { nameof(TaskSettings.pipShow), nameof(TaskSettings.captionPattern), nameof(TaskSettings.captionFrom), nameof(TaskSettings.pipFieldOfView) })]
    internal sealed class PictureBehavior : TaskBlock
    {
        /// <inheritdoc/>
        public override IEnumerable<ManifestRow> Expand(SheetPlan.Shape.PlanAction row, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.Payload plan)
        {
            var shown = Blocks.Kit(row, "display");
            foreach (string name in new[] { TaskKit.Fields.Image, TaskKit.Fields.Video })
            {
                string file = Blocks.Setting(row, name);
                if (file.Length > 0) shown.fields[name] = file;
            }
            string where = row.Field("where");
            if (!string.IsNullOrEmpty(where)) shown.fields[TaskKit.Fields.From] = where;  // the camera it shows from
            shown.settings[nameof(TaskSettings.captionFrom)] = "Label";  // its caption its Label, as written
            yield return new ManifestRow(step.id, shown);
            var end = Blocks.SpanEnd(row, step, plan, "until");
            if (end != null)
                yield return new ManifestRow(end.Value.step, Blocks.Made(row, "display", (nameof(TaskSettings.pipShow), "Hide")), Blocks.Ending(end.Value.another));
        }
    }
}
