using System.Collections.Generic;
using M3trik.Unitytk.Interaction;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.Panels;
using UnityEngine;

namespace M3trik.Unitytk.Kits.Tasks
{
    // What the kit offers a person adjusting a row in the open scene (IManifestAdjust, through TaskBuild): a tool's working
    // spot, moved where the scene stands as the row's step finds it, the tool drawn there as it would work; with a step's
    // first row, the spot its page comes up at, the page shown there as it moves; and, with a picture's row, where its card
    // comes up and where it is taken from, the picture shown there as either moves.
    static class Adjust
    {
        // The spots action placed that a person may move: the working spot of the tool its take works with (Spots.Work), with
        // every step whose row works there (one spot on a part for a tool, whichever step has it work there); with its
        // step's first row, the step's page spot (Spots.Panel); and with a row that puts a picture up, the place its card
        // comes up at (Spots.Picture) and the camera it is taken from (the row's where, else the one the kit placed), each
        // with the steps the picture is up over.
        internal static IReadOnlyList<ManifestSpot> Spots(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            var spots = new List<ManifestSpot>();
            ClipTrigger trigger = TriggerOf(scene, action);
            if (trigger != null && trigger.tool != null && trigger.workAt != null)
            {
                Transform spot = trigger.workAt;
                var steps = new List<string>();
                foreach (var (each, other) in PlanOrder.All(scene.Plan))
                {
                    ClipTrigger works = TriggerOf(scene, other);
                    if (works != null && works.workAt == spot && !steps.Contains(each.id)) steps.Add(each.id);
                }
                spots.Add(new ManifestSpot(spot, $"Where {trigger.tool.name} works on {trigger.name}", steps));
            }
            PlacardPage page = Page(scene, step, action);
            if (page != null) spots.Add(new ManifestSpot(page.at, $"Where {step.id}'s page comes up", new[] { step.id }));
            PipShot shot = Shot(scene, step, action);
            if (shot != null)
            {
                List<string> over = Over(scene, step, action);
                if (shot.at != null) spots.Add(new ManifestSpot(shot.at, $"Where {step.id}'s picture comes up", over));
                if (shot.from != null) spots.Add(new ManifestSpot(shot.from, $"Where {step.id}'s picture is taken from", over));
            }
            return spots;
        }

        // The shot of the picture action puts up in step (a display row's that shows a part); null where it puts none up, or
        // none is built yet.
        static PipShot Shot(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            if (action == null || !(ManifestBehaviors.Find(action) is DisplayBehavior) || action.targets == null || action.targets.Count == 0
                || DisplayBehavior.Hides(action, step, scene)) return null;
            GameObject pip = SceneRoots.Find(TaskKit.PipName(scene));
            Transform node = pip == null ? null : pip.transform.Find(step.id);
            return node != null ? node.GetComponent<PipShot>() : null;
        }

        // The steps the picture action puts up in step is up over: its own and each after it, until the step of the next
        // picture row (one that takes it away, or shows another).
        static List<string> Over(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            var over = new List<string>();
            bool from = false;
            foreach (var (each, other) in PlanOrder.All(scene.Plan))
            {
                if (other == action) from = true;
                else if (from && each != step && ManifestBehaviors.Find(other) is DisplayBehavior) break;
                if (from && !over.Contains(each.id)) over.Add(each.id);
            }
            if (over.Count == 0) over.Add(step.id);
            return over;
        }

        // The scene as step finds it at action (every take before it played, those of its own step's earlier rows too), its
        // take under way, the tool drawn at its working spot, with the step's first row its page shown at its spot, and with a
        // picture's row its picture shown at its place, taken from its camera; null where action places no spot to move.
        internal static IManifestPose Pose(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            ClipTrigger trigger = TriggerOf(scene, action);
            if (trigger != null && (trigger.tool == null || trigger.workAt == null)) trigger = null;
            PlacardPage page = Page(scene, step, action);
            PipShot shot = Shot(scene, step, action);
            if (trigger == null && page == null && shot == null) return null;
            var before = new List<AnimationClip>();
            foreach (var (_, other) in PlanOrder.All(scene.Plan))
            {
                if (other == action) break;
                if (!string.IsNullOrEmpty(other.clip) && scene.Clip(other.clip) != null) before.Add(scene.Clip(other.clip));
            }
            AnimationClip take = trigger != null ? scene.Clip(action.clip) : null;
            var pose = new RowPose(PosePreview.Start(scene.Root, before, take), trigger, page, shot, global::M3trik.Unitytk.Kits.Tasks.Spots.User(scene, step));
            pose.Follow();
            return pose;
        }

        // The page of step whose spot action offers (its step's first row, the page with a spot of its own); null where none.
        static PlacardPage Page(ManifestScene scene, SheetPlan.Shape.PlanStep step, SheetPlan.Shape.PlanAction action)
        {
            if (step?.actions == null || step.actions.Count == 0 || step.actions[0] != action) return null;
            Placard placard = SceneRoots.Find<Placard>(TaskKit.PlacardName(scene));
            Transform child = placard != null ? placard.transform.Find(step.id) : null;
            PlacardPage page = child != null ? child.GetComponent<PlacardPage>() : null;
            return page != null && page.at != null ? page : null;
        }

        // The trigger action's take plays from (its first target's, the take a click or a press plays); null where it has none.
        static ClipTrigger TriggerOf(ManifestScene scene, SheetPlan.Shape.PlanAction action)
        {
            if (action == null || string.IsNullOrEmpty(action.clip) || action.targets == null || action.targets.Count == 0) return null;
            Transform node = scene.Node(action.targets[0]);
            if (node == null) return null;
            return Interactions.TriggerOf(node.gameObject, action.clip) ?? Interactions.TriggerOf(node.gameObject, action.clip, whileHeld: true);
        }

        // The held pose, the tool drawn where it works (at its spot by its tip offset, Holdable.WorkPose), the page shown at
        // its spot and the picture shown at its place, taken from its camera, each seen from the eyes the step stands the user
        // at (its size as the user sees it), each as its spot moves.
        sealed class RowPose : IManifestPose
        {
            readonly PosePreview _preview;
            readonly ClipTrigger _trigger;
            readonly PlacardPage _page;
            readonly Placard _placard;
            readonly PipShot _shot;
            readonly PipView _picture;
            readonly Transform _eyes, _ownEyes, _pictureEyes;

            internal RowPose(PosePreview preview, ClipTrigger trigger, PlacardPage page, PipShot shot, (Vector3 eyes, Quaternion heading)? user)
            {
                _preview = preview;
                _trigger = trigger;
                _page = page;
                _placard = page != null ? page.Placard : null;
                _shot = shot;
                _picture = shot != null ? shot.View : null;
                if (_placard == null && _picture == null) return;
                if (user != null)
                {
                    _eyes = new GameObject("eyes (page preview)") { hideFlags = HideFlags.HideAndDontSave }.transform;
                    _eyes.SetPositionAndRotation(user.Value.eyes, user.Value.heading);
                }
                // Where and how large each is shown is the preview's, put back as it ends, never saved.
                if (_placard != null)
                {
                    _preview.Keep(_placard.transform);
                    _ownEyes = _placard.eyes;
                    if (_eyes != null) _placard.eyes = _eyes;
                    _page.Show();
                }
                if (_picture != null)
                {
                    _preview.Keep(_picture.transform);
                    _pictureEyes = _picture.eyes;
                    if (_eyes != null) _picture.eyes = _eyes;
                    _shot.Show();
                }
            }

            public float Length => _preview.Length;

            public void At(float seconds)
            {
                _preview.At(seconds);
                Follow();
            }

            public void Follow()
            {
                if (_preview.Holding && _trigger != null && _trigger.tool != null)
                {
                    _trigger.tool.WorkPose(_trigger.WorkPoint, out Vector3 position, out Quaternion rotation);
                    _preview.Hold(_trigger.tool.transform, new UnityEngine.Pose(position, rotation));
                }
                if (_placard != null) _placard.Place();
                if (_picture != null) _picture.Place();  // its card at its place, its camera where the picture is taken from
            }

            public void Dispose()
            {
                if (_placard != null)
                {
                    _placard.Clear(_page);
                    _placard.eyes = _ownEyes;
                }
                if (_picture != null)
                {
                    _picture.Clear(_shot);
                    _picture.eyes = _pictureEyes;
                }
                if (_eyes != null) Object.DestroyImmediate(_eyes.gameObject);
                _preview.Dispose();
            }
        }
    }
}
