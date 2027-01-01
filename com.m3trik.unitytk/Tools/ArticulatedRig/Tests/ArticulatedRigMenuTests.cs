using System.Collections.Generic;
using System.Text.RegularExpressions;
using M3trik.Unitytk.ArticulatedRig;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Rig = M3trik.Unitytk.ArticulatedRig.ArticulatedRig;

namespace M3trik.Unitytk.Tools.ArticulatedRig.Tests
{
    /// <summary>
    /// The menu's Set Limits From Pose, which may narrow limits a person set: planned first, it
    /// lists the limits it narrows for the person to confirm, and declined it changes nothing;
    /// confirmed, it runs as one undo step; where it only widens or bounds nothing new it asks
    /// nothing. Add Joint hangs each selected part from the joint above it, parents first.
    /// </summary>
    public class ArticulatedRigMenuTests
    {
        Rig _rig;
        ArticulatedJoint _arm;
        ArticulatedJoint _head;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Lamp");
            Transform arm = new GameObject("arm").transform;
            arm.SetParent(root.transform, false);
            Transform head = new GameObject("head").transform;
            head.SetParent(arm, false);
            head.localPosition = new Vector3(0.3f, 0f, 0f);
            _rig = ArticulatedRigActions.CreateRig(root);
            int added = ArticulatedRigMenu.AddJoints("Add Hinge Joint", new[] { arm, head }, ArticulatedJoint.Axis.Rz);
            Assert.That(added, Is.EqualTo(2));
            _arm = arm.GetComponent<ArticulatedJoint>();
            _head = head.GetComponent<ArticulatedJoint>();
        }

        [TearDown]
        public void TearDown() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void Add_joint_hangs_each_part_from_the_joint_above_it()
        {
            Assert.That(_rig.joints, Is.EqualTo(new[] { _arm, _head }));
            Assert.That(_arm.parent, Is.Null, "the first, a root");
            Assert.That(_head.parent, Is.SameAs(_arm));
        }

        [Test]
        public void A_narrowing_asks_and_declined_changes_nothing_confirmed_it_runs()
        {
            _arm.rz = 40f;
            _head.rz = -30f;
            var asked = new List<string>();
            Assert.That(ArticulatedRigMenu.SetLimits(new[] { _arm, _head }, (title, message) =>
            {
                asked.Add(message);
                return false;
            }), Is.EqualTo(0));
            Assert.That(asked, Has.Count.EqualTo(1), "the person is asked once");
            Assert.That(asked[0], Does.Contain("arm Rz max unbounded -> 40").And.Contain("head Rz min unbounded -> -30"));
            Assert.That(_arm.channels[0].hasMax || _head.channels[0].hasMin, Is.False, "declined: the limits stay");

            Assert.That(ArticulatedRigMenu.SetLimits(new[] { _arm, _head }, (title, message) => true), Is.EqualTo(2));
            Assert.That((_arm.channels[0].hasMax, _arm.channels[0].max), Is.EqualTo((true, 40f)));
            Assert.That((_head.channels[0].hasMin, _head.channels[0].min), Is.EqualTo((true, -30f)));
            Undo.PerformUndo();
            Assert.That(_arm.channels[0].hasMax, Is.False, "one undo takes the menu's run back");
        }

        // Asked about one plan, the run made another where the joints had moved while the question was open. Added: 2026-12-25
        [Test]
        public void What_changed_while_the_person_was_asked_is_asked_again()
        {
            _arm.rz = 40f;
            var asked = new List<string>();
            Assert.That(ArticulatedRigMenu.SetLimits(new[] { _arm, _head }, (title, message) =>
            {
                asked.Add(message);
                if (asked.Count > 1) return true;
                _arm.rz = 10f;
                _head.rz = 20f;
                return true;
            }), Is.EqualTo(2));
            Assert.That(asked, Has.Count.EqualTo(2), "once more, for what the run now does");
            Assert.That(asked[1], Does.Contain("arm Rz max unbounded -> 10").And.Contain("head Rz max unbounded -> 20"));
            Assert.That((_arm.channels[0].max, _head.channels[0].max), Is.EqualTo((10f, 20f)), "what was confirmed last");

            _arm.rz = 5f;
            asked.Clear();
            LogAssert.Expect(LogType.Log, new Regex("Set Limits From Pose: canceled; the limits are left as they are"));
            Assert.That(ArticulatedRigMenu.SetLimits(new[] { _arm }, (title, message) =>
            {
                asked.Add(message);
                _arm.rz = 4f;
                return asked.Count == 1;
            }), Is.EqualTo(0));
            Assert.That(_arm.channels[0].max, Is.EqualTo(10f), "declined the second time: nothing changes");
        }

        [Test]
        public void A_question_lists_twelve_and_says_how_many_more()
        {
            var parts = new Transform[14];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = new GameObject($"part{i}").transform;
                parts[i].SetParent(_rig.transform, false);
            }
            ArticulatedRigMenu.AddJoints("Add Hinge Joint", parts, ArticulatedJoint.Axis.Rz);
            ArticulatedJoint[] joints = System.Array.ConvertAll(parts, part => part.GetComponent<ArticulatedJoint>());
            foreach (ArticulatedJoint joint in joints) joint.rz = 40f;
            string asked = null;
            LogAssert.Expect(LogType.Log, new Regex("Set Limits From Pose: canceled; the limits are left as they are"));

            Assert.That(ArticulatedRigMenu.SetLimits(joints, (title, message) =>
            {
                asked = message;
                return false;
            }), Is.EqualTo(0));

            Assert.That(asked, Does.Contain("narrows 14 limit(s)").And.Contain("part11 Rz").And.Contain("\n- and 2 more\n"));
            Assert.That(asked, Does.Not.Contain("part12 Rz"));
        }

        [Test]
        public void Limits_the_pose_widens_ask_nothing()
        {
            _arm.channels[0].hasMax = true;
            _arm.channels[0].max = 20f;
            _arm.rz = 40f;
            bool asked = false;
            Assert.That(ArticulatedRigMenu.SetLimits(new[] { _arm }, (title, message) => asked = true), Is.EqualTo(1));
            Assert.That(asked, Is.False, "widening narrows nothing");
            Assert.That(_arm.channels[0].max, Is.EqualTo(40f));
        }
    }
}
