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

        // An object may hold several of a kind (two rigs on one node), so the one its caller found missing is asked each time.
        [Test]
        public void A_component_its_caller_looks_up_is_planned_each_time_it_is_missing_as_its_live_run_adds_each()
        {
            var plan = new OpContext(dryRun: true);
            var live = new OpContext();
            foreach (OpContext ctx in new[] { plan, live })
                for (int i = 0; i < 2; i++)
                {
                    bool changed = false;
                    ctx.Give(_target, (BoxCollider)null, b => b.isTrigger = true, "be hit", ref changed);
                    Assert.That(changed, Is.True);
                }
            Assert.That(_target.GetComponents<BoxCollider>().Length, Is.EqualTo(2));
            Assert.That(Said(plan), Is.EqualTo(Said(live)));
        }

        [Test]
        public void A_component_is_added_where_there_is_none_and_one_there_is_left_as_it_is()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.GetOrAdd<Rigidbody>(_target, "let it fall", b => b.mass = 3f), Is.Null);
            Assert.That(plan.GetOrAdd<Rigidbody>(_target, "let it fall", b => b.mass = 3f), Is.Null);
            Assert.That(Said(plan), Is.EqualTo("create before/Rigidbody: let it fall"), "planned once");
            Assert.That(_target.GetComponent<Rigidbody>() == null, "and not made");

            var live = new OpContext();
            Rigidbody body = live.GetOrAdd<Rigidbody>(_target, "let it fall", b => b.mass = 3f);
            Assert.That((body.mass, Said(live)), Is.EqualTo((3f, Said(plan))));
            body.mass = 7f;  // a person's
            Assert.That(live.GetOrAdd<Rigidbody>(_target, "let it fall", b => b.mass = 3f), Is.SameAs(body));
            Assert.That((body.mass, live.Changes.Count), Is.EqualTo((7f, 1)), "left as it is, and nothing asked");

            OpContext none = null;
            Assert.That(none.GetOrAdd<BoxCollider>(_target, "be hit"), Is.Not.Null, "no values to set, and no context");
        }

        [Test]
        public void An_object_is_created_where_it_was_planned_to_be()
        {
            Scene other = EditorSceneManager.NewPreviewScene();
            var live = new OpContext();
            GameObject top = null;
            try
            {
                var holder = new GameObject("Holder");
                holder.transform.position = Vector3.one * 5f;
                SceneManager.MoveGameObjectToScene(holder, other);

                var spot = new PlannedObject("Spot", holder.transform);
                var plan = new OpContext(dryRun: true);
                Assert.That(plan.Create(spot, "a spot"), Is.Null);
                Assert.That(plan.Create(spot, "a spot"), Is.Null);
                Assert.That((Said(plan), holder.transform.childCount), Is.EqualTo(("create Holder/Spot: a spot", 0)), "planned once, not made");

                GameObject made = live.Create(spot, "a spot");
                Assert.That((Said(live), made.name), Is.EqualTo((Said(plan), "Spot")));
                Assert.That((made.transform.parent, made.transform.localPosition), Is.EqualTo((holder.transform, Vector3.zero)), "placed as its parent");
                Assert.That(live.Create(new PlannedObject("Top", other)).scene, Is.EqualTo(other), "at the top of the scene it names");
                top = live.Create(new PlannedObject("Top"));
                Assert.That(top.scene, Is.EqualTo(SceneManager.GetActiveScene()), "and of the active one where it names none");
                Assert.That(live.Changes.Count, Is.EqualTo(1), "with no action its caller has asked");

                var under = new PlannedObject("Under", new PlannedObject("Gone"));
                Assert.That(plan.Create(under, "a part"), Is.Null, "a dry run plans one under a planned one");
                Assert.That(plan.Changes.Last().target, Is.EqualTo("Gone/Under"));
                Assert.Throws<System.ArgumentException>(() => live.Create(under, "a part"), "a live run made its parent first");
                Assert.That(live.Changes.Count, Is.EqualTo(1), "refused before it is asked");
            }
            finally
            {
                if (top != null) Object.DestroyImmediate(top);
                EditorSceneManager.ClosePreviewScene(other);
            }
        }

        [Test]
        public void Nothing_is_created_under_a_parent_that_is_gone_or_by_a_dry_run_told_no_action()
        {
            var gone = new GameObject("Gone");
            var under = new PlannedObject("Spot", gone.transform);
            Object.DestroyImmediate(gone);
            int roots = SceneManager.GetActiveScene().rootCount;
            var plan = new OpContext(dryRun: true);
            var live = new OpContext();
            OpContext none = null;
            Assert.Throws<System.ArgumentException>(() => plan.Create(new PlannedObject("Spot")), "nothing was asked: it would be made");
            foreach (OpContext ctx in new[] { plan, live, none })
                Assert.Throws<System.ArgumentException>(() => ctx.Create(under, "a spot"), "not at the top of the scene in its place");
            Assert.That((SceneManager.GetActiveScene().rootCount, plan.Changes.Count, live.Changes.Count), Is.EqualTo((roots, 0, 0)));
        }

        // A plan names an object by its path, which another may share: what is planned on one says nothing of the other.
        [Test]
        public void Two_objects_of_one_path_are_planned_apart_as_their_live_run_changes_each()
        {
            var twin = new GameObject(_target.name);
            void Run(OpContext ctx)
            {
                foreach (GameObject node in new[] { _target, twin })
                {
                    ctx.GetOrAdd<Light>(node, "light it");
                    if (node.transform.localScale == Vector3.one) ctx.Edit(node.transform, t => t.localScale = Vector3.one * 2f, "size it", node);
                    if (node.transform.childCount == 0) ctx.Create(new PlannedObject("Spot", node.transform), "a spot");
                }
            }
            try
            {
                var plan = new OpContext(dryRun: true);
                Run(plan);
                Run(plan);
                Assert.That(plan.Changes.Count, Is.EqualTo(6), "each of the two once: a second pass's live run finds them made");
                Assert.That(plan.Planned("create", "before/Light"), Is.True, "a name alone is any of that name");
                foreach (GameObject node in new[] { _target, twin })  // under what is only planned, by the object there above it
                    Assert.That((plan.PlanCreate(new PlannedObject("Bulb", new PlannedObject("Spot", node.transform)), "a bulb"),
                                 plan.PlanCreate(new PlannedObject("Bulb", new PlannedObject("Spot", node.transform)), "a bulb")), Is.EqualTo((true, false)));
                plan.Changes.RemoveRange(6, 2);

                var live = new OpContext();
                Run(live);
                Run(live);
                Assert.That(Said(live), Is.EqualTo(Said(plan)));

                // One there and the plan of it under its parent are one object, whichever was asked about.
                Transform spot = _target.transform.GetChild(0), other = twin.transform.GetChild(0);
                plan.PlanCreate(OpContextEdits.Key(spot.gameObject, typeof(Light)), "light it");
                Assert.That((plan.Planned("create", OpContextEdits.Key(new PlannedObject("Spot", _target.transform), typeof(Light))),
                             plan.Planned("create", OpContextEdits.Key(new PlannedObject("Spot", twin.transform), typeof(Light)))), Is.EqualTo((true, false)));
                plan.PlanChange(new PlannedObject("Spot", twin.transform), "size it");
                Assert.That((plan.Planned("change", other), plan.Planned("change", spot)), Is.EqualTo((true, false)));
            }
            finally
            {
                Object.DestroyImmediate(twin);
            }
        }

        // A plan names an object by its path in its scene, which one of another scene may have too.
        [Test]
        public void Two_objects_of_one_name_at_the_top_of_two_scenes_are_planned_apart_as_their_live_run_makes_each()
        {
            Scene first = EditorSceneManager.NewPreviewScene(), second = EditorSceneManager.NewPreviewScene();
            void Run(OpContext ctx)
            {
                foreach (Scene scene in new[] { first, second })
                {
                    var planned = new PlannedObject("Top", scene);
                    GameObject top = SceneRoots.Find("Top", scene);
                    if (top == null) top = ctx.Create(planned, "a top");
                    if (top != null) ctx.GetOrAdd<Light>(top, "light it");
                    else ctx.PlanCreate(OpContextEdits.Key(planned, typeof(Light)), "light it");
                }
            }
            try
            {
                var plan = new OpContext(dryRun: true);
                Run(plan);
                Run(plan);
                Assert.That(Said(plan), Is.EqualTo("create Top: a top\ncreate Top/Light: light it\ncreate Top: a top\ncreate Top/Light: light it"), "each scene's, once");
                Assert.That(plan.Planned("create", "Top"), Is.True, "a name alone is any scene's");
                var live = new OpContext();
                Run(live);
                Run(live);
                Assert.That(Said(live), Is.EqualTo(Said(plan)));

                plan.PlanChange(SceneRoots.Find("Top", first), "size it");
                Assert.That((plan.Planned("change", new PlannedObject("Top", first)), plan.Planned("change", new PlannedObject("Top", second))),
                            Is.EqualTo((true, false)), "one there in the first is none of the second's");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(first);
                EditorSceneManager.ClosePreviewScene(second);
            }
        }

        // An object may hold several of a kind (a trigger for each clip): a change of one says nothing of the other.
        [Test]
        public void An_edit_that_says_its_value_is_planned_once_for_each_part_it_is_on()
        {
            BoxCollider[] both = { _target.AddComponent<BoxCollider>(), _target.AddComponent<BoxCollider>() };
            void Run(OpContext ctx)
            {
                foreach (BoxCollider each in both)
                    if (!each.isTrigger) ctx.Edit(each, b => b.isTrigger = true, "let it be walked through", each);
            }
            var plan = new OpContext(dryRun: true);
            Run(plan);
            Run(plan);
            var live = new OpContext();
            Run(live);
            Run(live);
            Assert.That((live.Changes.Count, Said(plan)), Is.EqualTo((2, Said(live))));
            Assert.That((plan.Planned("change", _target), plan.Planned("change", _target.transform)), Is.EqualTo((true, true)), "the object is any part's");
        }

        [Test]
        public void Undo_takes_a_created_object_away_and_redo_brings_it_back_as_it_was_left()
        {
            OpContext.RunMenu("Make", ctx =>
            {
                GameObject made = ctx.Create(new PlannedObject("Spot", _target.transform), "a spot");
                made.transform.localPosition = Vector3.one * 2f;  // set once made: a new object's values and parts go with it
                made.AddComponent<Light>().range = 4f;
                return made;
            });
            Undo.PerformUndo();
            Assert.That(_target.transform.childCount, Is.EqualTo(0));
            Undo.PerformRedo();
            Transform back = _target.transform.GetChild(0);
            Assert.That((back.localPosition, back.GetComponent<Light>().range), Is.EqualTo((Vector3.one * 2f, 4f)));
        }

        [Test]
        public void An_edit_is_asked_made_and_marked()
        {
            var light = _target.AddComponent<Light>();
            light.range = 1f;
            EditorUtility.ClearDirty(light);
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.Edit(light, l => l.range = 9f, "reach further"), Is.True);
            Assert.That((light.range, Said(plan), EditorUtility.IsDirty(light)), Is.EqualTo((1f, "change before: reach further", false)), "a dry run leaves it");
            var live = new OpContext();
            Assert.That(live.Edit(light, l => l.range = 9f, "reach further"), Is.True);
            Assert.That((light.range, Said(live), EditorUtility.IsDirty(light)), Is.EqualTo((9f, Said(plan), true)));
            OpContext none = null;
            Assert.That(none.Edit(light, l => l.range = 4f, "reach less"), Is.True);
            Assert.That(light.range, Is.EqualTo(4f), "no context just edits");
        }

        [Test]
        public void Undo_takes_an_edit_back_and_redo_makes_it_again()
        {
            var light = _target.AddComponent<Light>();
            light.range = 1f;
            OpContext.RunMenu("Reach", ctx => ctx.Edit(light, l => l.range = 9f, "reach further"));
            Assert.That(light.range, Is.EqualTo(9f));
            Undo.PerformUndo();
            Assert.That(light.range, Is.EqualTo(1f));
            Undo.PerformRedo();
            Assert.That(light.range, Is.EqualTo(9f));
        }

        // A prefab instance keeps an edit as an override, which an edit nothing recorded loses when its scene is read again.
        [Test]
        public void An_edit_of_a_prefab_instance_is_its_override_at_once_with_or_without_a_context()
        {
            const string folder = "Assets/UnitytkOpContextPrefab";
            try
            {
                AssetDatabase.CreateFolder("Assets", "UnitytkOpContextPrefab");
                _target.AddComponent<Light>().range = 1f;
                GameObject asset = PrefabUtility.SaveAsPrefabAsset(_target, folder + "/Lamp.prefab");
                foreach (OpContext ctx in new[] { new OpContext(), null })
                {
                    var lamp = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                    try
                    {
                        ctx.Edit(lamp.GetComponent<Light>(), l => l.range = 9f, "reach further");
                        Assert.That(PrefabUtility.GetPropertyModifications(lamp).Where(m => m.propertyPath == "m_Range").Select(m => m.value),
                                    Is.EqualTo(new[] { "9" }), ctx == null ? "with no context" : "with one");
                    }
                    finally
                    {
                        Object.DestroyImmediate(lamp);
                    }
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void An_edit_of_what_a_dry_run_only_planned_is_asked_by_its_plans_name_and_once()
        {
            var node = new PlannedObject("Lamp", _target.transform);
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.Edit((Light)null, l => l.range = 9f, "reach further", node), Is.True);
            Assert.That(plan.Edit((Light)null, l => l.range = 9f, "reach further", node), Is.False, "its live run finds it made");
            Assert.That(Said(plan), Is.EqualTo("change before/Lamp: reach further"));
            Light there = new GameObject("Lamp").AddComponent<Light>();
            there.transform.SetParent(_target.transform);
            Assert.That(plan.Edit(there, l => l.range = 9f, "reach further", node), Is.False, "one there goes by the same name");

            // Two parts of one object go by one name in a plan: only the caller knows they are not the same.
            var first = _target.AddComponent<BoxCollider>();
            var second = _target.AddComponent<BoxCollider>();
            var both = new OpContext(dryRun: true);
            Assert.That((both.Edit(first, b => b.isTrigger = true, "let it through"), both.Edit(second, b => b.isTrigger = true, "let it through")),
                        Is.EqualTo((true, true)));
            Assert.That(both.Changes.Count, Is.EqualTo(2));
        }

        static string Said(OpContext ctx) => string.Join("\n", ctx.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"));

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
                none.Created(new GameObject("made"));
                Assert.That(scene.isDirty, Is.True, "the scene saves the object");
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                Rigidbody body = none.AddComponent<Rigidbody>(go);
                Assert.That(scene.isDirty, Is.True, "the scene saves the component");
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                none.Destroy(body);
                Assert.That(scene.isDirty, Is.True, "...and the delete");
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                none.Edit(go.transform, t => t.position = Vector3.one, "move it");
                Assert.That(scene.isDirty, Is.True, "...and the edit");
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                none.Create(new PlannedObject("under", go.transform), "a part");
                Assert.That(scene.isDirty, Is.True, "...and what is created in place");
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
                Assert.That(OpContextEdits.Key(node, typeof(Light)).Path, Is.EqualTo("Holder/Door/Light"));
                Assert.That(OpContextEdits.Label(node), Is.EqualTo("Holder/Door"));
                var plan = new OpContext(dryRun: true);
                plan.ShouldChange(node.AddComponent<Light>(), "light it");
                plan.ShouldDelete(node, "take it away");
                Assert.That(plan.Changes.Select(c => c.target), Is.EqualTo(new[] { "Holder/Door", "Holder/Door" }),
                            "an ask names a component by its object's path, as it names the object");
                var twin = new GameObject("Door");
                twin.SetActive(false);
                Assert.That(OpContextEdits.Key(node, typeof(Light)).Path, Is.EqualTo("Holder/Door/Light"), "a twin changes nothing");
                Assert.That(OpContextEdits.Key(twin, typeof(Light)).Path, Is.EqualTo("Door/Light"), "a root's path is its name");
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
            var light = OpContextEdits.Key(new PlannedObject("Door"), typeof(Light));
            var plan = new OpContext(dryRun: true);
            Assert.That(plan.PlanCreate(light, "light it"), Is.True);
            Assert.That(plan.PlanCreate(light, "light it"), Is.False, "once");
            Assert.That(plan.Changes.Single().target, Is.EqualTo("Door/Light"));
            var live = new OpContext();
            Assert.That(live.PlanCreate(light, "light it"), Is.False);
            Assert.That(live.Changes, Is.Empty, "a live run makes the part on the object it has");
            OpContext none = null;
            Assert.That(none.PlanCreate(light, "light it"), Is.False);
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
