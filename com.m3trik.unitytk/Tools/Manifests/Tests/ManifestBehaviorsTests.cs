using System.Linq;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using M3trik.Unitytk.Manifests.Tests;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.TestTools.Utils;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// The extension model across two kits (<see cref="ManifestBehaviors"/>): the feature's test kit and this
    /// assembly's (<see cref="ToolTestKit"/>), each with its own behaviors in one plan and its own settings and data in
    /// one manifest. Each kit takes part where a row is its own, builds by its own data, owns its behaviors' settings,
    /// and runs its own setups of a fresh scene alone.
    /// </summary>
    public class ManifestBehaviorsTests
    {
        const string PrefabPath = "Assets/ManifestBehaviorsTests delivery.prefab";

        const string Both =
            "{\"version\": 6, \"steps\": [{\"id\": \"S01\", \"actions\": [" +
            "{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}," +
            "{\"behavior\": \"test_marker\", \"text\": \"A marker goes\", \"settings\": {\"show\": \"Hide\"}}]}]}";

        const string FeatureOnly =
            "{\"version\": 6, \"steps\": [{\"id\": \"S01\", \"actions\": [{\"behavior\": \"test_part\", \"text\": \"Part A\", \"targets\": [\"A\"]}]}]}";

        static int _ownKit, _named, _withContext, _misnamed;  // the setups below, run

        // A setup naming a type that is no kit: never run, and said.
        [ManifestSceneSetup(typeof(ToolTestSettings))]
        static void MisnamedSetup(Manifest manifest, ManifestScene scene, OpContext ctx) => _misnamed++;

        // A setup of the manifests the kit beside it (this assembly's) takes part in.
        [ManifestSceneSetup]
        static void OwnKitSetup(Manifest manifest, ManifestScene scene, OpContext ctx) => _ownKit++;

        // A setup of the manifests the kit it names takes part in.
        [ManifestSceneSetup(typeof(ToolTestKit))]
        static void NamedSetup(Manifest manifest, ManifestScene scene, OpContext ctx)
        {
            _named++;
            if (ctx != null) _withContext++;
        }

        GameObject _root;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _root = new GameObject("delivery");
            new GameObject("A").transform.SetParent(_root.transform);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(PrefabPath);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void A_setting_its_rows_words_read_several_ways_has_no_every_row_level()
        {
            // Each is its chip's suffix (Teleport ring end): the sheet's reader sets it case by case, so a value for every row
            // would turn each row its words leave at the usual way. A row or one object still sets it.
            Assert.That(ManifestBehaviors.Mark("test_marker").KitSettings(), Is.Empty);
            Assert.That(ManifestBehaviors.Mark("test_press").KitSettings(), Is.EqualTo(new[] { nameof(ToolTestSettings.tint) }), "its suffix aside");
            var mark = new ManifestBehaviorAttribute("x") { Settings = new[] { "a", "b" }, Suffix = new[] { "b" } };
            Assert.That(mark.KitSettings(), Is.EqualTo(new[] { "a" }));
            Assert.That(mark.ObjectSettings(), Is.EqualTo(new[] { "a", "b" }), "one object may still have its own");
        }

        [Test]
        public void Settings_shows_a_kits_task_wide_fields_alone()
        {
            // Before (2026-11-27) Setup showed the whole kit settings, so every behavior's own field had two editors. Its home is
            // the Settings panel now (2026-12-01), whose parts built once set theirs on their own cards (the holder's).
            var settings = ScriptableObject.CreateInstance<ToolTestSettings>();
            try
            {
                var root = new VisualElement();
                ManifestWindow.AddTaskWide(root, settings);
                Assert.That(root.Query<PropertyField>().ToList().Select(f => f.bindingPath),
                            Is.EqualTo(new[] { nameof(ToolTestSettings.tint), nameof(ToolTestSettings.pace) }),
                            "the settings no behavior or once-built part lists as its own alone: the task's, and one several share");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }

        // User 2026-11-28: "We might add an option to lock indicator color values together so we only need to change in one
        // place for things like highlight, arrows, rings". They were one value (the Tasks kit's color: every cue's), edited
        // in each of their behaviors' Settings windows, each looking its own; and so were a take's speed, a fade's length.
        [Test]
        public void A_setting_several_behaviors_share_is_the_groups_one_value_shown_on_the_Task_line_and_said_shared()
        {
            Assert.That(ManifestBehaviors.SharedSettings(typeof(ToolTestSettings)).Keys, Is.EqualTo(new[] { nameof(ToolTestSettings.tint) }));
            Assert.That(ManifestBehaviors.SharedSettings(typeof(ToolTestSettings))[nameof(ToolTestSettings.tint)],
                        Is.EqualTo(new[] { "test_press", "test_swing" }), "by family: a family's ways are one behavior");
            Assert.That(ManifestBehaviors.Mark("test_press").ObjectSettings(), Does.Contain(nameof(ToolTestSettings.tint)),
                        "one object may still give its own");
            var settings = ScriptableObject.CreateInstance<ToolTestSettings>();
            try
            {
                var root = new VisualElement();
                ManifestWindow.AddTaskWide(root, settings);
                PropertyField tint = root.Query<PropertyField>().ToList().Single(f => f.bindingPath == nameof(ToolTestSettings.tint));
                Assert.That(tint.tooltip, Does.Contain("Test Press").And.Contain("Test Swing"), "it names every behavior that builds by it");
            }
            finally
            {
                Object.DestroyImmediate(settings);
            }
        }

        // User 2026-11-28: "Perhaps theres a way to have an icon button in each settings, allowing the most flexibility, but then
        // who would own the master value? ... each adopts the group color when it's icon button is pressed". Weighed: the group's
        // value is the kit's, one value every linked family builds by (no master that moves: nothing to pass on, nothing to
        // drift); unlinked, a family keeps its own, which starts as the group's; linked again, it builds by the group's.
        [Test]
        public void A_family_unlinked_from_a_shared_setting_builds_by_its_own_and_the_linked_by_the_one_group_value()
        {
            const string Rows =
                "{\"version\": 6, \"steps\": [{\"id\": \"S01\", \"actions\": [" +
                "{\"behavior\": \"test_swing_shut\", \"text\": \"A swings shut\", \"targets\": [\"A\"]}," +
                "{\"behavior\": \"test_press\", \"text\": \"Press A\", \"targets\": [\"A\"]}," +
                "{\"behavior\": \"test_swing_open\", \"text\": \"A swings open\", \"targets\": [\"A\"], \"settings\": {\"tint\": \"#00FF00\"}}]}]}";
            SheetPlan.Shape.Payload plan = SheetPlan.Read(Rows, "test", out string refusal);
            Assert.That(refusal, Is.Null);
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            var red = ScriptableObject.CreateInstance<ToolTestSettings>();
            try
            {
                const string tint = nameof(ToolTestSettings.tint);
                Assert.That(ManifestsActions.IsLinked(manifest, "test_swing_open", tint) && ManifestsActions.IsLinked(manifest, "test_press", tint),
                            "every family linked to the group's value until one is given its own");
                red.tint = Color.red;
                Assert.That(ManifestsActions.SetShared(manifest, "test_swing_open", tint, red), Is.True);
                Assert.That(ManifestsActions.IsLinked(manifest, "test_swing_shut", tint), Is.False, "the family's own: each of its ways");
                Assert.That(ManifestsActions.IsLinked(manifest, "test_press", tint), "another family stays linked");

                var scene = new ManifestScene(_root) { Manifest = manifest };
                var rows = plan.steps[0].actions;
                Assert.That(scene.Settings<ToolTestSettings>("S01", "A", rows[0]).tint, Is.EqualTo(Color.red).Using(ColorEqualityComparer.Instance),
                            "unlinked: the family's own");
                Assert.That(scene.Settings<ToolTestSettings>("S01", "A", rows[1]).tint, Is.EqualTo(Color.cyan).Using(ColorEqualityComparer.Instance),
                            "linked: the group's");
                Assert.That(scene.Settings<ToolTestSettings>("S01", "A", rows[2]).tint, Is.EqualTo(Color.green).Using(ColorEqualityComparer.Instance),
                            "a row's own over its family's");
                Assert.That(ManifestsActions.SettingOf(manifest, typeof(ToolTestSettings), tint, behavior: "test_swing_shut").level,
                            Is.EqualTo(ManifestsActions.SettingLevel.Behavior), "said as the behavior's own");

                var refused = new OpContext();
                Assert.That(ManifestsActions.SetShared(manifest, "test_press", nameof(ToolTestSettings.press), red, refused), Is.False);
                Assert.That(refused.Issues.Single().message, Does.Contain("shares with no other behavior"), "a setting no other family shares has no group");

                Assert.That(ManifestsActions.SetShared(manifest, "test_swing_shut", tint, null), Is.True, "linked again");
                Assert.That(ManifestsActions.IsLinked(manifest, "test_swing_open", tint));
                Assert.That(new ManifestScene(_root) { Manifest = manifest }.Settings<ToolTestSettings>("S01", "A", rows[0]).tint,
                            Is.EqualTo(Color.cyan).Using(ColorEqualityComparer.Instance), "the group's again");
                Assert.That(manifest.tunes, Is.Empty, "nothing kept for a linked family");
            }
            finally
            {
                Object.DestroyImmediate(manifest);
                Object.DestroyImmediate(red);
            }
        }

        [Test]
        public void Two_kits_build_their_own_rows_by_their_own_data_and_settings_in_one_manifest()
        {
            SheetPlan.Shape.Payload plan = SheetPlan.Read(Both, "test", out string refusal);
            Assert.That(refusal, Is.Null);
            Assert.That(ManifestBehaviors.Kits(plan).Select(k => k.GetType()), Is.EqualTo(new[] { typeof(TestKit), typeof(ToolTestKit) }));
            Assert.That(ManifestBehaviors.Kits(SheetPlan.Read(FeatureOnly, "test", out _)).Select(k => k.GetType()), Is.EqualTo(new[] { typeof(TestKit) }),
                        "a kit with no row of its own takes no part");
            Assert.That((ManifestBehaviors.KitOf("test_part")?.GetType(), ManifestBehaviors.KitOf("test_marker")?.GetType()),
                        Is.EqualTo((typeof(TestKit), typeof(ToolTestKit))));
            Assert.That((ManifestBehaviors.SettingsOf("test_part"), ManifestBehaviors.SettingsOf("test_marker"), ManifestBehaviors.SettingsOf("test_choice")),
                        Is.EqualTo((typeof(TestSettings), typeof(ToolTestSettings), (System.Type)null)),
                        "a behavior's settings are its own kit's, never the first kit holding a field of the name; none where it names none");

            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                // Each kit's own data, in its settings the manifest keeps (the plan carries none of a kit's).
                ((TestSettings)ManifestsActions.AddSettings(manifest, typeof(TestSettings))).root = "Feature Kit Root";
                ((ToolTestSettings)ManifestsActions.AddSettings(manifest, typeof(ToolTestSettings))).holderName = "Tool Kit Holder";
                var scene = new ManifestScene(_root, new AnimationClip[0]) { Manifest = manifest };
                ManifestAssessment built = ManifestsActions.Build(plan, scene, new OpContext());
                Assert.That(built.rows.All(r => r.state == ManifestAssessment.State.Ready), built.Summary());
                Assert.That(SceneRoots.Find("Feature Kit Root") != null && SceneRoots.Find("Tool Kit Holder") != null, "each kit built by its own data");
                Assert.That(SceneRoots.Find(TestKit.Root) == null && SceneRoots.Find(ToolTestKit.Holder) == null, "and by no other kit's");
                Assert.That(built.shared.parts.Select(p => p.name), Is.EquivalentTo(new[] { "Feature Kit Root", "Tool Kit Holder" }));
                Assert.That(_root.transform.Find("A").GetComponent<BoxCollider>(), Is.Not.Null);

                Assert.That(ManifestsActions.SetTune(manifest, "S01", "", "test_marker", "show", "Appear"), Is.True, "its own kit's setting");
                Assert.That(ManifestsActions.SetTune(manifest, "S01", "A", "test_part", "show", "Appear"), Is.False, "another kit's is not the behavior's");
                Assert.That(ManifestsActions.AddSettings(manifest, typeof(TestSettings)) != null && ManifestsActions.AddSettings(manifest, typeof(ToolTestSettings)) != null);
                Assert.That(manifest.settings.Select(s => s.GetType()), Is.EquivalentTo(new[] { typeof(TestSettings), typeof(ToolTestSettings) }), "each kit's kept apart");
            }
            finally
            {
                foreach (ScriptableObject kept in manifest.settings) Object.DestroyImmediate(kept);
                Object.DestroyImmediate(manifest);
            }
        }

        [Test]
        public void A_fresh_scenes_setups_are_its_kits_own_and_given_the_runs_context()
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(_root, PrefabPath);
            Object.DestroyImmediate(_root);
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            manifest.hideFlags = HideFlags.HideAndDontSave;  // kept across the new scenes a reset opens, as an asset is
            manifest.plan = new TextAsset(FeatureOnly) { hideFlags = HideFlags.HideAndDontSave };
            manifest.delivery = prefab;
            try
            {
                int own = _ownKit, named = _named, context = _withContext, misnamed = _misnamed;
                var first = new OpContext();
                Assert.That(ManifestsActions.Reset(manifest, discard: true, first), Is.Not.Null);
                Assert.That((_ownKit, _named), Is.EqualTo((own, named)), "this kit takes no part: its setups do not run");
                Assert.That(first.Issues.Select(i => i.message), Has.None.Contains("MisnamedSetup"),
                            "nor is its misnamed setup this manifest's to hear of (it was said in every project's builds)");
                Assert.That(_misnamed, Is.EqualTo(misnamed));

                Object.DestroyImmediate(manifest.plan);
                manifest.plan = new TextAsset(Both) { hideFlags = HideFlags.HideAndDontSave };
                var second = new OpContext();
                Assert.That(ManifestsActions.Reset(manifest, discard: true, second), Is.Not.Null);
                Assert.That((_ownKit, _named, _withContext), Is.EqualTo((own + 1, named + 1, context + 1)), "it takes part: each runs once, given the run's context");
                Assert.That(second.Issues.Select(i => i.message), Has.Some.Contains("MisnamedSetup names ToolTestSettings as its kit, which is no IManifestKit"),
                            "a setup naming no kit is said to the builds its kit takes part in, never silently skipped");
                Assert.That(_misnamed, Is.EqualTo(misnamed), "and never run");
            }
            finally
            {
                Object.DestroyImmediate(manifest.plan);
                Object.DestroyImmediate(manifest);
            }
        }
    }
}
