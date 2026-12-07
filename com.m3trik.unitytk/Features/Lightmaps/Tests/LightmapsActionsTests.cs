using System;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Testing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace M3trik.Unitytk.Lightmaps.Tests
{
    /// <summary>
    /// The Lightmaps actions held to the one-owner rule and the kernel's checks: Apply
    /// clears Unity's bake, asked first (its dry run names everything a real bake's clear
    /// takes, light probes included, and changes nothing), never a bake whose maps a set
    /// holds, imports the sets' maps as lightmaps and binds them, and a second run plans
    /// nothing; Capture fills a set from a scene Unity baked, holding copies of the bake's
    /// maps, which outlive Apply's clear; a canceled bake gives the sets back their
    /// bindings; Attach lights a model another importer made by its delivery's own maps;
    /// Assign fills one by hand, one Ctrl+Z taking it back; Validate refuses sets
    /// of disagreeing modes in one scene and names a scene a bake owns that holds sets and
    /// a rotated probed model (its scene rules alone, asked of no render pipeline: what a
    /// pipeline's renderers do to a set is its door's tests').
    /// </summary>
    public class LightmapsActionsTests
    {
        const string Folder = "Assets/UnitytkLightmapsActionsTests";
        const string MapPath = Folder + "/Room_Lightmap.exr";

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
        }

        /// <summary>A quad with a second UV set, the one Unity reads a lightmap through.</summary>
        static Mesh Quad()
        {
            var uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            var mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, new Vector3(1f, 1f, 0f), Vector3.up },
                uv = uv,
                uv2 = uv,
                triangles = new[] { 0, 2, 1, 0, 3, 2 },
            };
            mesh.RecalculateNormals();
            return mesh;
        }

        static Renderer Part(GameObject parent, string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            var r = go.AddComponent<MeshRenderer>();
            // The pipeline's own default material: what the lightmapper reads the surface from.
            r.sharedMaterial = GraphicsSettings.currentRenderPipeline != null
                ? GraphicsSettings.currentRenderPipeline.defaultMaterial
                : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            return r;
        }

        // A map written as a plain texture, as a file copied in by hand imports.
        static Texture2D Map()
        {
            File.WriteAllBytes(MapPath, LightmapsFbx.Exr(8, 8, new Color(0.5f, 0.4f, 0.3f, 1f)));
            AssetDatabase.ImportAsset(MapPath, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(MapPath);
        }

        static LightmapSet Room(Texture2D map, out Renderer part)
        {
            var room = new GameObject("Room");
            part = Part(room, "Part", Vector3.zero);
            var set = room.AddComponent<LightmapSet>();
            set.maps.Add(new LightmapSet.Map { color = map });
            set.receivers.Add(new LightmapSet.Receiver { renderer = part, map = 0 });
            return set;
        }

        // The active scene saved with a Lighting Data Asset of its own: a scene Unity's bake owns.
        static string Bake()
        {
            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(scene, Folder + "/Scene.unity");
            var bake = new LightingDataAsset(scene);
            string path = Folder + "/LightingData.asset";
            AssetDatabase.CreateAsset(bake, path);
            Lightmapping.SetLightingDataAssetForScene(scene, bake);
            LightmapOwner.RefreshAll();
            return path;
        }

        static TextureImporterType TypeOf(string path) => ((TextureImporter)AssetImporter.GetAtPath(path)).textureType;

        [Test]
        public void A_set_in_a_preview_scene_such_as_prefab_modes_is_left_alone()
        {
            // Apply and Validate work in the open scenes alone: a prefab's stage, and any other
            // preview scene, is no scene a bake owns, and binding there writes into the prefab.
            var map = new Texture2D(4, 4);
            LightmapSet room = Room(map, out _);
            string prefab = Folder + "/Room.prefab";
            PrefabUtility.SaveAsPrefabAsset(room.gameObject, prefab);
            UnityEngine.Object.DestroyImmediate(room.gameObject);
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var stage = UnityEditor.SceneManagement.PrefabStageUtility.OpenPrefab(prefab);
                Assert.That(stage, Is.Not.Null, "Prefab Mode");
                LightmapSet other = Room(map, out _);
                SceneManager.MoveGameObjectToScene(other.gameObject, preview);
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,
                    new System.Text.RegularExpressions.Regex("No Lightmap Set in the open scene"));
                Assert.That(LightmapsActions.Apply(), Is.EqualTo(0), "no set of the open scenes: the stage's and the preview's are left alone");
                Assert.That(LightmapsActions.Validate(null, null), Is.EqualTo(0), "nor validated");
            }
            finally
            {
                UnityEditor.SceneManagement.StageUtility.GoToMainStage();
                EditorSceneManager.ClosePreviewScene(preview);
                UnityEngine.Object.DestroyImmediate(map);
            }
        }

        [Test]
        public void Apply_clears_the_bake_asking_first_and_its_dry_run_changes_nothing()
        {
            LightmapSet set = Room(Map(), out Renderer part);
            string bake = Bake();
            Assert.That(set.StandsDown, Is.True, "Unity's bake owns the scene");

            var plan = new OpContext(dryRun: true);
            int planned = LightmapsActions.Apply(plan);
            Assert.That(planned, Is.EqualTo(1));
            Assert.That(plan.Changes.Select(c => (c.kind, c.target)), Does.Contain(("delete", bake)), "the bake, named");
            Assert.That(plan.Changes.Select(c => (c.kind, c.target)),
                        Does.Contain(("write", AssetDatabase.GetTextMetaFilePathFromAssetPath(MapPath))), "the map's import");
            Assert.That(LightmapOwner.Baked(SceneManager.GetActiveScene()), Is.True, "a dry run clears nothing");
            Assert.That(File.Exists(bake), Is.True);
            Assert.That(TypeOf(MapPath), Is.EqualTo(TextureImporterType.Default), "...imports nothing");
            Assert.That(part.lightmapIndex, Is.EqualTo(-1), "...and binds nothing");

            var live = new OpContext();
            Assert.That(LightmapsActions.Apply(live), Is.EqualTo(planned));
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(plan.Changes.Select(c => (c.kind, c.target, c.action))),
                        "the plan named every change the run made");
            Assert.That(LightmapOwner.Baked(SceneManager.GetActiveScene()), Is.False, "the bake cleared");
            Assert.That(File.Exists(bake), Is.False, "its Lighting Data Asset with it");
            Assert.That(TypeOf(MapPath), Is.EqualTo(TextureImporterType.Lightmap));
            set = UnityEngine.Object.FindObjectsByType<LightmapSet>(FindObjectsSortMode.None).Single();
            Assert.That(set.Bound, Is.True, "the set owns the scene now");
            Assert.That(LightmapSettings.lightmaps[set.receivers[0].renderer.lightmapIndex].lightmapColor.name, Is.EqualTo("Room_Lightmap"));

            var again = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Apply(again), Is.EqualTo(1));
            Assert.That(again.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"), Is.Empty, "a second run plans nothing");
        }

        [Test]
        public void Apply_with_no_set_says_so()
        {
            var plan = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Apply(plan), Is.EqualTo(0));
            Assert.That(plan.Issues.Select(i => i.code), Is.EqualTo(new[] { LightmapsActions.NothingToApplyCode }));
            Assert.That(plan.Changes, Is.Empty);
        }

        /// <summary>
        /// A room Unity can bake, saved: a floor and a wall that contribute GI, a baked sun,
        /// a light-probe group, and the smallest lighting settings that still bake.
        /// </summary>
        static GameObject Bakeable(out Renderer floor, out Renderer wall)
        {
            var room = new GameObject("Room");
            floor = Part(room, "Floor", Vector3.zero);
            wall = Part(room, "Wall", new Vector3(2f, 0f, 0f));
            foreach (Renderer r in new[] { floor, wall })
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Baked;
            sun.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            new GameObject("Probes").AddComponent<LightProbeGroup>().probePositions = new[] { Vector3.zero, Vector3.one };
            var settings = new LightingSettings
            {
                bakedGI = true,
                realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                lightmapResolution = 4,
                lightmapMaxSize = 32,
                lightmapPadding = 2,
                directSampleCount = 1,
                indirectSampleCount = 1,
                environmentSampleCount = 1,
                maxBounces = 0,
                directionalityMode = LightmapsMode.NonDirectional,
                filteringMode = LightingSettings.FilterMode.None,
            };
            AssetDatabase.CreateAsset(settings, Folder + "/Lighting.lighting");
            Lightmapping.lightingSettings = settings;
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Folder + "/Baked.unity");
            return room;
        }

        /// <summary><see cref="Bakeable"/>, baked by Unity.</summary>
        static GameObject Baked(out Renderer floor, out Renderer wall)
        {
            GameObject room = Bakeable(out floor, out wall);
            Assert.That(Lightmapping.Bake(), Is.True, "Unity baked the scene");
            Assert.That(floor.lightmapIndex, Is.GreaterThanOrEqualTo(0), "the bake lit the floor");
            return room;
        }

        // Where a set under the room keeps its copies of a bake's maps.
        const string Copies = Folder + "/Baked_Lightmaps/Room";

        [Test]
        public void Capture_fills_a_set_from_a_scene_unity_baked_holding_copies_of_its_maps()
        {
            GameObject room = Baked(out Renderer floor, out Renderer wall);
            string[] bakeMaps = new[] { floor, wall }.Select(r => AssetDatabase.GetAssetPath(LightmapSettings.lightmaps[r.lightmapIndex].lightmapColor))
                                                    .Distinct().ToArray();

            var plan = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Capture(room, plan), Is.EqualTo(2));
            Assert.That(plan.Changes.Select(c => (c.kind, c.target)),
                        Is.EqualTo(bakeMaps.Select(m => ("write", Copies + "/" + Path.GetFileName(m)))
                                           .Concat(new[] { ("create", "Room/LightmapSet"), ("change", "Room") })),
                        "each of the bake's maps copied out, asked as a write, then the set");
            Assert.That(room.GetComponent<LightmapSet>(), Is.Null, "a dry run adds nothing");
            Assert.That(AssetDatabase.IsValidFolder(Copies), Is.False, "...and writes nothing");

            OpContext.RunMenu("Capture Scene Lightmaps", ctx => LightmapsActions.Capture(room, ctx));
            var set = room.GetComponent<LightmapSet>();
            Assert.That(set, Is.Not.Null);
            Assert.That(set.mode, Is.EqualTo(LightmapSettings.lightmapsMode), "the scene's mode");
            foreach (Renderer r in new[] { floor, wall })
            {
                LightmapSet.Receiver receiver = set.receivers.Single(x => x.renderer == r);
                string shown = AssetDatabase.GetAssetPath(LightmapSettings.lightmaps[r.lightmapIndex].lightmapColor);
                Assert.That(AssetDatabase.GetAssetPath(set.maps[receiver.map].color), Is.EqualTo(Copies + "/" + Path.GetFileName(shown)),
                            $"{r.name}: a copy of the bake's map");
                Assert.That(File.ReadAllBytes(AssetDatabase.GetAssetPath(set.maps[receiver.map].color)), Is.EqualTo(File.ReadAllBytes(shown)));
                Assert.That(TypeOf(AssetDatabase.GetAssetPath(set.maps[receiver.map].color)), Is.EqualTo(TextureImporterType.Lightmap),
                            "its import settings with it");
                Assert.That(receiver.scaleOffset, Is.EqualTo(r.lightmapScaleOffset), r.name);
            }
            Assert.That(set.StandsDown, Is.True, "Unity's bake still owns the scene: the set stands down until Apply");
            Assert.That(LightmapsActions.Capture(room, new OpContext(dryRun: true)), Is.EqualTo(2));
            var again = new OpContext(dryRun: true);
            LightmapsActions.Capture(room, again);
            Assert.That(again.Changes, Is.Empty, "a second capture plans nothing: the copies are current");
        }

        [Test]
        public void Capture_then_apply_keeps_the_maps_the_set_holds()
        {
            GameObject room = Baked(out Renderer floor, out _);
            string bakeMap = AssetDatabase.GetAssetPath(LightmapSettings.lightmaps[floor.lightmapIndex].lightmapColor);
            OpContext.RunMenu("Capture Scene Lightmaps", ctx => LightmapsActions.Capture(room, ctx));

            var live = new OpContext();
            Assert.That(LightmapsActions.Apply(live), Is.EqualTo(2));
            Assert.That(live.Issues, Is.Empty, string.Join("; ", live.Issues.Select(i => i.message)));
            Assert.That(LightmapOwner.Baked(SceneManager.GetActiveScene()), Is.False, "the bake cleared");
            Assert.That(File.Exists(bakeMap), Is.False, "...its maps with it");
            var set = UnityEngine.Object.FindObjectsByType<LightmapSet>(FindObjectsSortMode.None).Single();
            Assert.That(set.maps.Select(m => m.color), Has.All.Not.Null, "the set's maps outlive the bake");
            Assert.That(set.Bound, Is.True, "the set owns the scene now");
            Assert.That(LightmapSettings.lightmaps[floor.lightmapIndex].lightmapColor, Is.SameAs(set.maps[set.receivers[0].map].color));
        }

        [Test]
        public void Apply_never_clears_a_bake_whose_maps_a_set_holds()
        {
            GameObject room = Baked(out Renderer floor, out _);
            string bakeMap = AssetDatabase.GetAssetPath(LightmapSettings.lightmaps[floor.lightmapIndex].lightmapColor);
            var other = new GameObject("Other");
            Renderer part = Part(other, "Part", new Vector3(0f, 3f, 0f));
            LightmapSet.Map held = null;
            LightmapsActions.Assign(other, part, LightmapSettings.lightmaps[floor.lightmapIndex].lightmapColor, Vector4.one);
            held = other.GetComponent<LightmapSet>().maps.Single();

            var plan = new OpContext(dryRun: true);
            LightmapsActions.Apply(plan);
            Assert.That(plan.Issues.Select(i => (i.code, i.severity)), Is.EqualTo(new[] { (LightmapsActions.BakeMapsHeldCode, "error") }));
            Assert.That(plan.Issues[0].message, Does.Contain(bakeMap).And.Contain("Other"), "the map, and the set holding it");
            Assert.That(plan.Changes.Where(c => c.kind == "delete"), Is.Empty, "nothing of the bake planned");

            LightmapsActions.Apply(new OpContext());
            Assert.That(LightmapOwner.Baked(SceneManager.GetActiveScene()), Is.True, "the bake left as it is");
            Assert.That(File.Exists(bakeMap), Is.True);
            Assert.That(held.color, Is.Not.Null, "the set keeps its map");
            Assert.That(room, Is.Not.Null);
        }

        [Test]
        public void Apply_plans_everything_the_clear_of_a_real_bake_takes()
        {
            Room(Map(), out _);
            Baked(out _, out _);
            string data = AssetDatabase.GetAssetPath(LightmapOwner.Bake(SceneManager.GetActiveScene()));
            string[] textures = AssetDatabase.GetDependencies(data, false)
                                             .Where(f => typeof(Texture).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(f))).ToArray();
            Assert.That(textures, Is.Not.Empty, "premise: the bake wrote textures");
            Assert.That(LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0, Is.True, "premise: the bake's light probes");

            var plan = new OpContext(dryRun: true);
            LightmapsActions.Apply(plan);
            var deletes = plan.Changes.Where(c => c.kind == "delete").ToList();
            Assert.That(deletes.Select(c => c.target), Is.EquivalentTo(new[] { data }.Concat(textures)), "its Lighting Data Asset and every texture");
            Assert.That(deletes.Single(c => c.target == data).action, Does.EndWith("its Lighting Data Asset"));
            var named = deletes.Where(c => c.target != data).Select(c => c.action).ToList();
            Assert.That(named, Has.Some.EndsWith("a lightmap"), "the bake's lightmap, named for what it is");
            foreach (string action in named)
                Assert.That(action, Does.Match("(a lightmap|a lightmap's directions|a shadow mask|a baked reflection probe|a texture)$"));
            Assert.That(plan.Changes.Where(c => c.target == "light probes").Select(c => c.action),
                        Is.EqualTo(new[] { $"clear the bake's {M3trik.Unitytk.Core.Counted.Of(LightmapSettings.lightProbes.count, "light probe")}" }));
            Assert.That(LightmapOwner.Baked(SceneManager.GetActiveScene()), Is.True, "a dry run clears nothing");
            Assert.That(textures.All(File.Exists), Is.True);
        }

        [Test]
        public void A_cancelled_bake_gives_the_sets_their_bindings_back()
        {
            LightmapSet set = Room(Map(), out Renderer part);
            Bakeable(out _, out _);
            Assert.That(set.Bound, Is.True, "no bake: the set owns the scene");
            Assert.That(Lightmapping.BakeAsync(), Is.True, "a bake started");
            try
            {
                Assert.That(set.Bound, Is.False, "a starting bake takes the sets' bindings down");
            }
            finally
            {
                Lightmapping.Cancel();
            }
            Assert.That(Lightmapping.isRunning, Is.False);
            Assert.That(set.Bound, Is.True, "cancelled, the scene's last bake stands, and it is none: the set binds again");
            Assert.That(LightmapSettings.lightmaps[part.lightmapIndex].lightmapColor.name, Is.EqualTo("Room_Lightmap"));
        }

        [Test]
        public void Validate_names_a_rotated_probed_model()
        {
            LightmapSet set = Room(Map(), out _);
            var probe = new GameObject(LightmapsImporter.ProbeName).AddComponent<ReflectionProbe>();
            probe.transform.SetParent(set.transform, false);
            probe.boxProjection = true;
            set.probe = probe;
            Assert.That(LightmapsActions.Validate(null, new OpContext(dryRun: true)), Is.EqualTo(0), "unrotated: nothing to say");
            set.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
            var ctx = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Validate(null, ctx), Is.EqualTo(1));
            Assert.That(ctx.Issues.Select(i => (i.code, i.severity)), Is.EqualTo(new[] { (LightmapsActions.ProbeRotatedCode, "warning") }));
            Assert.That(ctx.Issues[0].message, Does.Contain("Room"));
            probe.boxProjection = false;
            Assert.That(LightmapsActions.Validate(null, new OpContext(dryRun: true)), Is.EqualTo(0), "a distant probe has no box to turn");
        }

        [Test]
        public void Validate_names_a_realtime_light_that_lights_mapped_renderers_again()
        {
            Room(Map(), out Renderer part);
            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            var ctx = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Validate(null, ctx), Is.EqualTo(1));
            Assert.That(ctx.Issues.Select(i => (i.code, i.severity)), Is.EqualTo(new[] { (LightmapsActions.LitTwiceCode, "warning") }));
            Assert.That(ctx.Issues[0].message, Does.Contain("Directional Light"));
            sun.cullingMask = ~(1 << part.gameObject.layer);
            Assert.That(LightmapsActions.Validate(null, new OpContext(dryRun: true)), Is.EqualTo(0), "kept off the mapped renderers' layer");
            sun.cullingMask = ~0;
            sun.enabled = false;
            Assert.That(LightmapsActions.Validate(null, new OpContext(dryRun: true)), Is.EqualTo(0), "switched off");
        }

        [Test]
        public void Apply_names_the_lights_its_sets_switch_off_as_they_bind()
        {
            LightmapSet set = Room(Map(), out _);
            set.lightsOff = true;
            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("lit only their renderers are off while they bind: Directional Light"));
            Assert.That(LightmapsActions.Apply(new OpContext()), Is.EqualTo(1));
            Assert.That(sun.enabled, Is.False);
        }

        // Shadows Off is on by default, the rendering record saying nothing of it: what it took is said where it binds.
        [Test]
        public void Apply_says_its_sets_mapped_renderers_cast_no_realtime_shadow_as_they_bind()
        {
            LightmapSet set = Room(Map(), out Renderer part);
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex(
                @"1 renderer casts and receives no realtime shadow while they bind \(clear a set's Shadows Off to keep its shadows\)"));
            Assert.That(LightmapsActions.Apply(new OpContext()), Is.EqualTo(1));
            Assert.That(part.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));

            set.shadowsOff = false;
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex(@"binding 1 renderer\.$"));  // nothing of shadows
            LightmapsActions.Apply(new OpContext());
        }

        [Test]
        public void Assign_fills_a_set_by_hand_and_one_ctrl_z_takes_it_back()
        {
            Texture2D map = Map();
            var room = new GameObject("Room");
            Renderer part = Part(room, "Part", Vector3.zero);
            var rect = new Vector4(0.5f, 0.5f, 0.5f, 0f);

            var plan = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Assign(room, part, map, rect, plan), Is.True);
            Assert.That(plan.Changes.Select(c => c.kind), Is.EqualTo(new[] { "create", "change" }));
            Assert.That(room.GetComponent<LightmapSet>(), Is.Null);

            Assert.That(OpContext.RunMenu("Assign", ctx => LightmapsActions.Assign(room, part, map, rect, ctx)), Is.True);
            var set = room.GetComponent<LightmapSet>();
            Assert.That(set.Bound, Is.True);
            Assert.That(LightmapSettings.lightmaps[part.lightmapIndex].lightmapColor, Is.SameAs(map));
            Assert.That(part.lightmapScaleOffset, Is.EqualTo(rect));
            Assert.That(LightmapsActions.Assign(room, part, map, rect, new OpContext(dryRun: true)), Is.False, "a second run changes nothing");

            Undo.PerformUndo();
            Assert.That(room.GetComponent<LightmapSet>() == null, "one Ctrl+Z took the set away");
            Assert.That(part.lightmapIndex, Is.EqualTo(-1), "...and its binding with it");
        }

        [Test]
        public void A_nested_roots_plan_names_each_change_as_its_run_does()
        {
            Texture2D map = Map();
            var site = new GameObject("Site");
            var room = new GameObject("Room");
            room.transform.SetParent(site.transform, false);
            Renderer part = Part(room, "Part", Vector3.zero);
            var rect = new Vector4(1f, 1f, 0f, 0f);

            var plan = new OpContext(dryRun: true);
            LightmapsActions.Assign(room, part, map, rect, plan);
            var live = new OpContext();
            LightmapsActions.Assign(room, part, map, rect, live);
            Assert.That(live.Changes.Select(c => (c.kind, c.target, c.action)), Is.EqualTo(plan.Changes.Select(c => (c.kind, c.target, c.action))),
                        "the plan names the set's object by its path, as the run does");
            Assert.That(plan.Changes.Last().target, Is.EqualTo("Site/Room"));
        }

        [Test]
        public void Assign_refuses_a_renderer_of_another_scene_and_a_prefab_asset()
        {
            var room = new GameObject("Room");
            Renderer part = Part(room, "Part", Vector3.zero);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), Folder + "/First.unity");
            Scene other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var elsewhere = new GameObject("Elsewhere");
            SceneManager.MoveGameObjectToScene(elsewhere, other);
            Assert.Throws<ArgumentException>(() => LightmapsActions.Assign(elsewhere, part, Map(), Vector4.one));
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(room, Folder + "/Room.prefab");
            Assert.Throws<ArgumentException>(() => LightmapsActions.Capture(asset), "a prefab asset lights no scene");
            Assert.Throws<ArgumentNullException>(() => LightmapsActions.Capture(null));
        }

        [Test]
        public void Validate_refuses_sets_in_one_scene_whose_modes_disagree()
        {
            Texture2D map = Map();
            LightmapSet one = Room(map, out _);
            LightmapSet two = Room(map, out _);
            two.mode = LightmapsMode.CombinedDirectional;
            var ctx = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Validate(null, ctx), Is.EqualTo(1));
            var issue = ctx.Issues.Single();
            Assert.That(issue.code, Is.EqualTo(LightmapsActions.ModesDisagreeCode));
            Assert.That(issue.severity, Is.EqualTo("error"));
            two.mode = one.mode;
            Assert.That(LightmapsActions.Validate(null, new OpContext(dryRun: true)), Is.EqualTo(0), "one mode: nothing to say");
        }

        [Test]
        public void Validate_names_a_scene_a_bake_owns_that_holds_sets()
        {
            Room(Map(), out _);
            string bake = Bake();
            var ctx = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Validate(null, ctx), Is.EqualTo(1));
            var issue = ctx.Issues.Single();
            Assert.That(issue.code, Is.EqualTo(LightmapsActions.BakeOwnsSetsCode));
            Assert.That(issue.message, Does.Contain(bake).And.Contain("Room"));
            Assert.That(ctx.Changes, Is.Empty, "it checks, never changes");
        }

        // -- Attach -----------------------------------------------------------------------

        const string Glb = Folder + "/room.glb";

        static string Plans(OpContext ctx) => string.Join("\n", ctx.Changes.Select(c => $"{c.kind} {c.target}: {c.action}"));

        // A GLB of two lightmapped objects, its maps and its probe's panorama inside it.
        static GameObject Delivered(string wallRect = "1, 0.5, 0, 0.5", bool panorama = true, string picture = null, double scale = 3)
        {
            GlbDelivery delivery = new GlbDelivery().Node("Crate", "crateMat").Node("Wall", "wallMat");
            foreach (var file in LightmapsFbx.Files())
                if (picture != null && file.Key != LightmapsFbx.Probe) delivery.File(file.Key, Picture(), picture, scale);
                else if (panorama || file.Key != LightmapsFbx.Probe) delivery.File(file.Key, file.Value);
            return delivery
                .Record("lightmaps", "{\"version\": " + LightmapRecord.CurrentVersion + ", \"objects\": [" +
                    "{\"name\": \"Crate\", \"map\": \"" + LightmapsFbx.CrateMap + "\", \"scaleOffset\": [1, 1, 0, 0], \"hierarchy\": [\"Crate\"]}, " +
                    "{\"name\": \"Wall\", \"map\": \"" + LightmapsFbx.RoomMap + "\", \"scaleOffset\": [" + wallRect + "], \"hierarchy\": [\"Wall\"]}], " +
                    "\"probe\": {\"map\": \"" + LightmapsFbx.Probe + "\", \"position\": [1, 1.5, -2], " +
                    "\"box\": {\"min\": [-5, 0, -4], \"max\": [3, 4, 6]}}}")
                .Record("rendering", "{\"version\": " + RenderingRecord.CurrentVersion + ", \"environment\": {\"source\": \"probe\", \"probeIntensity\": 0.8}, " +
                    "\"keyLight\": {\"disabledWhen\": \"lightmapped\"}, \"lightmappedMaterials\": {\"envMapIntensity\": 0.6}}")
                .Import(Glb);
        }

        [Test]
        public void Attach_lights_another_importers_model_by_its_deliverys_maps_and_probe()
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered());
            Assert.That(model.GetComponent<LightmapSet>() == null, "its importer knows nothing of them");

            var plan = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Attach(model, plan), Is.True);
            Assert.That(model.GetComponent<LightmapSet>() == null, "a dry run adds nothing");
            Assert.That(Directory.GetFiles(Folder, "*.exr", SearchOption.AllDirectories), Is.Empty, "and writes nothing");
            Assert.That(plan.Changes.Select(c => c.kind), Is.EqualTo(new[] { "write", "write", "create" }), "the files, the cube, the set");

            var live = new OpContext();
            Assert.That(LightmapsActions.Attach(model.transform.Find("Wall").gameObject, live), Is.True, "named by a part of it");
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            Assert.That(live.Issues, Is.Empty);

            LightmapSet set = model.GetComponent<LightmapSet>();
            Assert.That(set.receivers.Select(r => (r.renderer.name, set.maps[r.map].color.name, r.scaleOffset)), Is.EqualTo(new[]
            {
                ("Crate", "Crate_Lightmap", new Vector4(1f, 1f, 0f, 0f)), ("Wall", "Room_Lightmap", new Vector4(1f, 0.5f, 0f, 0.5f)),
            }));
            Assert.That(set.Bound, Is.True);
            foreach (LightmapSet.Map map in set.maps)
                Assert.That(((TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(map.color))).textureType,
                            Is.EqualTo(TextureImporterType.Lightmap), "imported as the lightmap it is");
            Assert.That((set.environment, set.environmentIntensity, set.lightsOff), Is.EqualTo((true, 0.8f, true)), "the rendering record's rules");
            ImportScaleCheck.Near(set.probe.transform.localPosition, new Vector3(-1f, 1.5f, -2f), "the capture point, X mirrored, in meters");
            ImportScaleCheck.Near(set.probe.size, new Vector3(8f, 4f, 10f), "its box");
            ImportScaleCheck.Near(set.probe.center, new Vector3(2f, 0.5f, 3f), "the box's middle, from the probe");
            Assert.That(set.probe.intensity, Is.EqualTo(0.6f).Within(1e-6f), "the record's reflection");
            Assert.That(set.ambient.Length, Is.EqualTo(27), "the room's light on what no map lights");
            var cube = (Cubemap)set.probe.customBakedTexture;
            Assert.That(AssetDatabase.GetAssetPath(cube), Is.EqualTo(Folder + "/room_glb Probe.exr"));
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(Folder + "/room_glb Probe.exr")).sRGBTexture, Is.False);

            var again = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Attach(model, again), Is.False);
            Assert.That(again.Changes, Is.Empty, "a second run plans nothing");
        }

        [Test]
        public void Attach_is_undone_by_one_ctrl_z_and_keeps_the_projects_own_as_it_brings_a_model_up_to_date()
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered());
            Assert.That(OpContext.RunMenu("Attach", ctx => LightmapsActions.Attach(model, ctx)), Is.True);
            Undo.PerformUndo();
            Assert.That(model.GetComponent<LightmapSet>() == null && model.transform.Find(LightmapsImporter.ProbeName) == null);

            LightmapsActions.Attach(model);
            LightmapSet set = model.GetComponent<LightmapSet>();
            set.environment = false;
            set.probe.intensity = 0.3f;
            Delivered("0.5, 0.5, 0.5, 0");
            var live = new OpContext();
            Assert.That(LightmapsActions.Attach(model, live), Is.True);
            Assert.That(live.Changes.Last().kind, Is.EqualTo("change"), "the set it has");
            Assert.That(live.Changes.Select(c => c.target), Has.None.EqualTo(Folder + "/room_glb Probe.exr"), "the same panorama's cube is left");
            Assert.That(set.receivers[1].scaleOffset, Is.EqualTo(new Vector4(0.5f, 0.5f, 0.5f, 0f)), "the file's new rect");
            Assert.That((set.environment, set.probe.intensity), Is.EqualTo((false, 0.3f)), "what the project chose stays");
            Assert.That(model.transform.Cast<Transform>().Count(t => t.name == LightmapsImporter.ProbeName), Is.EqualTo(1));

            UnityEngine.Object.DestroyImmediate(set.probe.gameObject);
            Assert.That(LightmapsActions.Attach(model), Is.True);
            Assert.That(set.probe != null && Mathf.Approximately(set.probe.intensity, 0.6f), Is.True, "a probe taken off is made again");
        }

        [Test]
        public void A_bake_whose_pixels_alone_changed_plans_the_files_it_writes_and_no_more()
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered(picture: "image/png"));
            LightmapsActions.Attach(model);
            System.Threading.Thread.Sleep(1100);  // an extracted file as new as the delivery is left
            Delivered(picture: "image/png", scale: 2);
            var plan = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Attach(model, plan), Is.True);
            var live = new OpContext();
            Assert.That(LightmapsActions.Attach(model, live), Is.True);
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            Assert.That(live.Changes.Select(c => c.kind), Is.EqualTo(new[] { "write" }), "the maps; its set holds them already");
            var again = new OpContext(dryRun: true);
            Assert.That(LightmapsActions.Attach(model, again), Is.False, "the panorama it did not change is as current as the maps");
            Assert.That(again.Changes, Is.Empty);
        }

        [Test]
        public void Attach_lights_a_model_whose_panorama_is_not_in_the_file_and_says_so()
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered(panorama: false));
            var plan = new OpContext(dryRun: true);
            LightmapsActions.Attach(model, plan);
            var live = new OpContext();
            Assert.That(LightmapsActions.Attach(model, live), Is.True);
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            Assert.That(live.Issues.Select(i => i.code), Is.EqualTo(new[] { LightmapsActions.NoProbeCode }));
            LightmapSet set = model.GetComponent<LightmapSet>();
            Assert.That(set.receivers.Count == 2 && set.probe == null, Is.True);
            Assert.That(LightmapsActions.Attach(model, new OpContext()), Is.False);
        }

        // An 8-bit sRGB picture of a map: its lower half 188 (0.5029 in linear), its upper half red alone.
        static byte[] Picture()
        {
            var image = new Texture2D(4, 4, TextureFormat.RGB24, false);
            image.SetPixels32(Enumerable.Range(0, 16).Select(i => i < 8 ? new Color32(188, 188, 188, 255) : new Color32(255, 0, 0, 255)).ToArray());
            byte[] png = image.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(image);
            return png;
        }

        [Test]
        public void A_map_that_rides_a_glb_as_an_8_bit_picture_lights_as_the_hdr_map_it_is_of()
        {
            // A GLB's reader knows no HDR format, so its map rides as a picture and the factor that gives its range back
            // (the picture itself, written under the map's .exr name, lit a room at half its light, 2026-12-07).
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered(picture: "image/png"));
            var live = new OpContext();
            Assert.That(LightmapsActions.Attach(model, live), Is.True);
            Assert.That(live.Issues, Is.Empty);
            string path = AssetDatabase.GetAssetPath(model.GetComponent<LightmapSet>().maps[0].color);
            Assert.That(File.ReadAllBytes(path).Take(4), Is.EqualTo(new byte[] { 0x76, 0x2f, 0x31, 0x01 }), "an .exr holds an EXR");

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.sRGBTexture = false;
            importer.isReadable = true;
            importer.SaveAndReimport();
            Texture2D map = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Color low = map.GetPixel(0, 0), high = map.GetPixel(0, 3);
            Assert.That((low.r, low.g, low.b), Is.EqualTo((low.r, low.r, low.r)));
            Assert.That(low.r, Is.EqualTo(3f * 0.5029f).Within(0.002f), "linear, times its scale");
            Assert.That((high.r, high.g, high.b), Is.EqualTo((3f, 0f, 0f)), "the way up it was");
        }

        [TestCase("image/webp")]
        [TestCase("image/ktx2")]
        public void A_picture_unity_cannot_read_is_never_written_as_the_map_and_is_said(string mediaType)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Delivered(picture: mediaType));
            var plan = new OpContext(dryRun: true);
            LightmapsActions.Attach(model, plan);
            var live = new OpContext();
            LightmapsActions.Attach(model, live);
            Assert.That(Plans(live), Is.EqualTo(Plans(plan)));
            Assert.That(File.Exists(Folder + "/" + LightmapsFbx.CrateMap) || File.Exists(Folder + "/" + LightmapsFbx.RoomMap), Is.False);
            Assert.That(live.Issues.Select(i => i.code), Is.EqualTo(new[] { LightmapsActions.UnboundCode }));
            Assert.That(live.Issues[0].message, Does.Contain(LightmapsFbx.CrateMap).And.Contain("PNG"));
        }

        [Test]
        public void Attach_refuses_what_is_no_placed_delivery_and_leaves_an_fbxs_model_alone()
        {
            Assert.That(() => LightmapsActions.Attach(new GameObject("Own")),
                        Throws.ArgumentException.With.Message.Contains("put the FBX, GLB or USDZ in a scene or a prefab first"));
            LightmapsFbx.Write(Folder + "/room.fbx", LightmapsFbx.Record(), files: LightmapsFbx.Files());
            AssetDatabase.ImportAsset(Folder + "/room.fbx", ImportAssetOptions.ForceSynchronousImport);
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/room.fbx"));
            Assert.That(LightmapsActions.Attach(placed), Is.False, "it has its set by its import");
        }

        [Test]
        public void A_turned_imports_probe_stands_half_a_turn_on()
        {
            var root = new GameObject("room");
            LightmapRecord.Shape.Payload record = Provided.One<IRecordSource>().Read(
                "lightmaps", LightmapsFbx.Record(), LightmapRecord.CurrentVersion, LightmapRecord.Shape.Payload.Read, "Lightmaps", "room.usdz");
            Assert.That(DeliveredLightmaps.Place(root.transform, record, Imports.Frame("Assets/room.usdz"), out var place, out _), Is.True);
            ImportScaleCheck.Near(place.position, new Vector3(1f, 1.5f, 2f), "Z mirrored, X kept");
            ImportScaleCheck.Near(place.center, new Vector3(-2f, 0.5f, -3f), "the box's middle, from the probe");
        }
    }
}
