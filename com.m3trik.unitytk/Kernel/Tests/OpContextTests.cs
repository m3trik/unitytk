using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// The kernel's run context in the editor: a live ask records undo, a menu's run
    /// is one undo step, a cancel or failure undoes its edits, and a dry run plans
    /// without changing anything.
    /// </summary>
    public class OpContextTests
    {
        GameObject _target;

        [SetUp]
        public void SetUp() => _target = new GameObject("before");

        [TearDown]
        public void TearDown()
        {
            if (_target != null) Object.DestroyImmediate(_target);
        }

        [Test]
        public void A_menu_run_is_one_undo_step()
        {
            int result = OpContext.RunMenu("Rename", ctx =>
            {
                if (ctx.ShouldChange(_target, "rename")) _target.name = "after";
                if (ctx.ShouldChange(_target.transform, "move")) _target.transform.position = Vector3.one;
                return 7;
            });
            Assert.That(result, Is.EqualTo(7));
            Assert.That(_target.name, Is.EqualTo("after"));
            Undo.PerformUndo();
            Assert.That(_target.name, Is.EqualTo("before"), "one Ctrl+Z undid the rename");
            Assert.That(_target.transform.position, Is.EqualTo(Vector3.zero), "...and the move with it");
        }

        [Test]
        public void A_cancelled_menu_run_undoes_its_edits()
        {
            OpContext.RunMenu("Cancelled", ctx =>
            {
                if (ctx.ShouldChange(_target, "rename")) _target.name = "lost";
                throw new OperationCancelledException("cancelled");
            });
            Assert.That(_target.name, Is.EqualTo("before"));
        }

        [Test]
        public void A_dry_run_plans_each_change_and_makes_none()
        {
            var plan = new OpContext(dryRun: true);
            if (plan.ShouldChange(_target, "rename")) _target.name = "after";
            if (plan.ShouldWrite("Assets/a.txt", "write a")) Assert.Fail("a dry run writes nothing");
            Assert.That(_target.name, Is.EqualTo("before"));
            Assert.That(plan.Changes.Count, Is.EqualTo(2));
            Assert.That(plan.Changes[0].kind, Is.EqualTo("change"));
            Assert.That(plan.Changes[1].kind, Is.EqualTo("write"));
        }

        [Test]
        public void A_component_is_given_once_changed_only_where_it_differs_and_planned_alike()
        {
            Rigidbody Give(OpContext ctx, float mass, out bool changed)
            {
                changed = false;
                return ctx.Give(_target, _target.GetComponent<Rigidbody>(), b => b.mass = mass, "make it heavy", ref changed);
            }
            string Plans(OpContext ctx) => string.Join("\n", ctx.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"));

            var plan = new OpContext(dryRun: true);
            Assert.That(Give(plan, 3f, out bool made), Is.Null);
            Assert.That((made, _target.GetComponent<Rigidbody>() == null), Is.EqualTo((true, true)), "planned, not made");
            var live = new OpContext();
            Rigidbody body = Give(live, 3f, out made);
            Assert.That((made, body.mass, Plans(live)), Is.EqualTo((true, 3f, Plans(plan))));
            var again = new OpContext();
            Assert.That((Give(again, 3f, out made), made, again.Changes.Count), Is.EqualTo((body, false, 0)), "as it is: nothing asked");

            var dry = new OpContext(dryRun: true);
            Assert.That((Give(dry, 5f, out made), made, body.mass, dry.Changes.Single().kind), Is.EqualTo((body, true, 3f, "change")), "a dry run leaves it");
            Assert.That((Give(null, 5f, out made), made, body.mass), Is.EqualTo((body, true, 5f)), "no context just changes it");

            bool set = false;
            var other = new OpContext();
            other.Set(_target.transform, t => t.localScale = Vector3.one, "size it", ref set);
            Assert.That((set, other.Changes.Count), Is.EqualTo((false, 0)), "as it is");
            other.Set(_target.transform, t => t.localScale = Vector3.one * 2f, "size it", ref set);
            Assert.That((set, other.Changes.Count, _target.transform.localScale), Is.EqualTo((true, 1, Vector3.one * 2f)));
        }

        // Set reads what a fill changes by filling the object itself and putting it back: a dry run must leave no trace of
        // that, neither on the object nor on the scene that would save it.
        [Test]
        public void A_dry_run_set_leaves_its_target_unmarked_and_its_scene_with_nothing_to_save()
        {
            const string folder = "Assets/UnitytkOpContextDrySet";
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                var go = new GameObject("held");
                var light = go.AddComponent<Light>();
                AssetDatabase.CreateFolder("Assets", "UnitytkOpContextDrySet");
                Assert.That(EditorSceneManager.SaveScene(scene, folder + "/Held.unity"), Is.True);
                float intensity = light.intensity;

                bool changed = false;
                var plan = new OpContext(dryRun: true);
                plan.Set(light, l => l.intensity = intensity + 4f, "brighten it", ref changed);
                plan.Set(go.transform, t => t.localPosition = Vector3.one, "move it", ref changed);
                Assert.That((changed, plan.Changes.Count), Is.EqualTo((true, 2)), "both planned");
                Assert.That((light.intensity, go.transform.localPosition), Is.EqualTo((intensity, Vector3.zero)), "left as they were");
                Assert.That((EditorUtility.IsDirty(light), EditorUtility.IsDirty(go.transform)), Is.EqualTo((false, false)),
                            "never marked changed");
                Assert.That(scene.isDirty, Is.False, "its scene has nothing to save");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void The_edits_work_with_no_context()
        {
            OpContext none = null;
            var child = new GameObject("child");
            none.Created(child);
            Rigidbody body = none.AddComponent<Rigidbody>(child);
            Assert.That(body, Is.Not.Null);
            none.Destroy(child);
            Assert.That(child == null, "destroyed outright");
        }

        [Test]
        public void An_edit_with_no_context_marks_its_scene_changed()
        {
            const string folder = "Assets/UnitytkOpContextTests";
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                var go = new GameObject("edited");
                AssetDatabase.CreateFolder("Assets", "UnitytkOpContextTests");
                Assert.That(EditorSceneManager.SaveScene(scene, folder + "/Edited.unity"), Is.True);
                OpContext none = null;
                Rigidbody body = none.AddComponent<Rigidbody>(go);
                Assert.That(scene.isDirty, Is.True, "the scene saves the component");
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                none.Destroy(body);
                Assert.That(scene.isDirty, Is.True, "...and the delete");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void An_edited_object_is_marked_and_its_scene_saves_it_with_or_without_a_context()
        {
            const string folder = "Assets/UnitytkOpContextEdited";
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                var go = new GameObject("edited");
                AssetDatabase.CreateFolder("Assets", "UnitytkOpContextEdited");
                Assert.That(EditorSceneManager.SaveScene(scene, folder + "/Edited.unity"), Is.True);
                OpContext none = null;
                go.transform.position = Vector3.one;
                none.Edited(go.transform);
                Assert.That(scene.isDirty, Is.True, "the scene saves the edit");
                Assert.That(EditorUtility.IsDirty(go.transform), Is.True);

                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                var ctx = new OpContext();
                ctx.Edited(go.transform);
                Assert.That(EditorUtility.IsDirty(go.transform), Is.True, "the object is marked either way");
                Assert.That(scene.isDirty, Is.True, "and its scene saves it");
                none.Edited(null);  // nothing to mark
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void A_dry_run_answers_whether_it_already_planned_a_change()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.ShouldCreate("Door/Hand", "add a hand"), Is.False);
            Assert.That(plan.ShouldChange(_target, "rename"), Is.False);
            Assert.That(plan.Planned("create", "Door/Hand"), Is.True);
            Assert.That(plan.Planned("change", _target), Is.True, "a Unity object is named as the asks name it");
            Assert.That(plan.Planned("change", "before", "rename"), Is.True);
            Assert.That(plan.Planned("change", "before", "move"), Is.False, "a given action must match");
            Assert.That(plan.Planned("create", "before"), Is.False, "and the kind");

            var live = new OpContext();
            live.ShouldCreate("Door/Hand");
            Assert.That(live.Planned("create", "Door/Hand"), Is.False, "a live run makes what it asks, so nothing is only planned");
            OpContext none = null;
            Assert.That(none.Planned("create", "Door/Hand"), Is.False);
        }

        [Test]
        public void A_key_names_the_node_by_its_path_whatever_else_the_scene_holds()
        {
            var parent = new GameObject("Holder");
            var node = new GameObject("Door");
            node.transform.SetParent(parent.transform);
            try
            {
                Assert.That(OpContextEdits.Key(node, typeof(Light)), Is.EqualTo("Holder/Door/Light"));
                Assert.That(OpContextEdits.Label(node), Is.EqualTo("Holder/Door"));
                var plan = new OpContext(dryRun: true);
                plan.ShouldChange(node.AddComponent<Light>(), "light it");
                plan.ShouldDelete(node, "take it away");
                Assert.That(plan.Changes.Select(c => c.target), Is.EqualTo(new[] { "Holder/Door", "Holder/Door" }),
                            "an ask names a component by its object's path, as it names the object");
                var twin = new GameObject("Door");
                twin.SetActive(false);
                Assert.That(OpContextEdits.Key(node, typeof(Light)), Is.EqualTo("Holder/Door/Light"), "a twin changes nothing");
                Assert.That(OpContextEdits.Key(twin, typeof(Light)), Is.EqualTo("Door/Light"), "a root's path is its name");
                Object.DestroyImmediate(twin);
                Assert.Throws<System.ArgumentNullException>(() => OpContextEdits.Key((GameObject)null, typeof(Light)));
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void A_planned_part_is_planned_once_and_only_in_a_dry_run()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.PlanCreate("Door/Light", "light it"), Is.True);
            Assert.That(plan.PlanCreate("Door/Light", "light it"), Is.False, "once");
            Assert.That(plan.Changes.Single().target, Is.EqualTo("Door/Light"));
            var live = new OpContext();
            Assert.That(live.PlanCreate("Door/Light", "light it"), Is.False);
            Assert.That(live.Changes, Is.Empty, "a live run makes the part on the object it has");
            OpContext none = null;
            Assert.That(none.PlanCreate("Door/Light", "light it"), Is.False);
        }

        [Test]
        public void A_planned_change_is_planned_once_per_action_and_only_in_a_dry_run()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.PlanChange("Door", "open it"), Is.True);
            Assert.That(plan.PlanChange("Door", "open it"), Is.False, "once");
            Assert.That(plan.PlanChange("Door", "paint it"), Is.True, "another change of it is its own");
            Assert.That(plan.Changes.Select(c => (c.kind, c.target, c.action)),
                        Is.EqualTo(new[] { ("change", "Door", "open it"), ("change", "Door", "paint it") }));
            var live = new OpContext();
            Assert.That(live.PlanChange("Door", "open it"), Is.False);
            Assert.That(live.Changes, Is.Empty, "a live run changes the object it has");
            OpContext none = null;
            Assert.That(none.PlanChange("Door", "open it"), Is.False);
        }

        [Test]
        public void A_problem_raised_with_no_context_is_said_in_the_console_as_a_menu_says_it()
        {
            var ctx = new OpContext();
            ctx.Raise("unity.test.found", "Found one.", location: "Assets/a.fbx");
            Assert.That(ctx.Issues.Single().code, Is.EqualTo("unity.test.found"));
            Assert.That(ctx.Issues.Single().severity, Is.EqualTo("warning"), "a raised problem is a warning by default");
            LogAssert.NoUnexpectedReceived();

            // A menu's run says the issue under its title; a call with no context, the same words under unitytk's.
            LogAssert.Expect(LogType.Warning, "Find: Found one. (Assets/a.fbx)");
            OpContext.RunMenu("Find", run => run.Raise("unity.test.found", "Found one.", location: "Assets/a.fbx"));
            OpContext none = null;
            LogAssert.Expect(LogType.Warning, "unitytk: Found one. (Assets/a.fbx)");
            none.Raise("unity.test.found", "Found one.", location: "Assets/a.fbx");
            LogAssert.Expect(LogType.Log, "unitytk: Noted.");
            none.Raise("unity.test.noted", "Noted.", "info");
        }

        // A Manifest window notice that names its fix offers it (2026-11-28): the button runs the call an agent would make.
        [Test]
        public void An_issues_fix_is_the_operation_it_names_run_with_its_arguments()
        {
            var fix = new OpCall { op = "unity.csharp.exec", args = new Dictionary<string, object> { ["code"] = "return 2 + 3;" } };
            var none = new OpCall { op = "unity.nothing.here", args = new Dictionary<string, object>() };
            Assert.That(OpContextEdits.CanFix(fix), Is.True, "an operation this editor has");
            Assert.That(OpContextEdits.CanFix(none), Is.False, "one it has not: no Fix offered");
            Assert.That(OpContextEdits.CanFix(null), Is.False);
            var ran = (IDictionary<string, object>)new OpContext().Fix(fix);
            Assert.That(ran["value"], Is.EqualTo(5), "run with its arguments");
            Assert.Throws<System.ArgumentException>(() => new OpContext().Fix(none));
        }
    }
}
