using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Payload = LightmapRecord.Shape.Payload;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Lightmaps.URP.Editor")]

namespace M3trik.Unitytk.Lightmaps
{
    /// <summary>
    /// The Lightmaps feature's actions, in Unity's terms: make the open scenes' lightmap
    /// sets their owner (<see cref="Apply"/>, which clears Unity's bake), light a placed model
    /// by the maps its delivery carries (<see cref="Attach"/>), fill a set from
    /// what the scene shows (<see cref="Capture"/>) or by hand (<see cref="Assign"/>),
    /// check the scenes' sets against the one-owner rule and what the render pipeline does
    /// to them (<see cref="Validate"/>), and fix the pipeline's two
    /// (<see cref="ReadProbesWhole"/>, <see cref="SwitchOcclusionOff"/>). Each
    /// takes an optional <see cref="OpContext"/>: a dry run plans, a menu's run is one undo
    /// step for its scene edits, and none just runs. A second run of each changes nothing.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's Lighting window (Generate Lighting, Clear Baked Data), whose
    /// bake writes a Lighting Data Asset and whose clear is <c>Lightmapping.Clear</c> and
    /// <c>Lightmapping.ClearLightingDataAsset</c>: these do the same on the same calls, so
    /// a scene is owned by Unity's bake or by its sets, never both. Unity has no action
    /// that keeps a lightmap it did not bake; the set binds it (<see cref="LightmapSet"/>).
    /// </remarks>
    public static class LightmapsActions
    {
        /// <summary>No lightmap set in the open scenes: nothing to apply.</summary>
        public const string NothingToApplyCode = "unity.lightmaps.nothing_to_apply";
        /// <summary>No renderer under the root shows a lightmap: nothing to capture.</summary>
        public const string NothingToCaptureCode = "unity.lightmaps.nothing_to_capture";
        /// <summary>Sets in one scene state different lightmap modes, which one scene cannot read.</summary>
        public const string ModesDisagreeCode = "unity.lightmaps.modes_disagree";
        /// <summary>Unity's bake owns a scene that holds sets: they stand down.</summary>
        public const string BakeOwnsSetsCode = "unity.lightmaps.bake_owns_sets";
        /// <summary>A set holds a map of Unity's bake, which clearing the bake would delete: the clear is skipped.</summary>
        public const string BakeMapsHeldCode = "unity.lightmaps.bake_maps_held";
        /// <summary>A set's box-projected probe sits under a rotated root, which Unity's axis-aligned box cannot follow.</summary>
        public const string ProbeRotatedCode = "unity.lightmaps.probe_rotated";
        /// <summary>A realtime light lights renderers a set's maps already light: they are lit twice.</summary>
        public const string LitTwiceCode = "unity.lightmaps.lit_twice";
        /// <summary>A delivery's lights light the renderers its maps light too: the render pipeline lights by no rendering layer.</summary>
        public const string UnlayeredCode = "unity.lightmaps.unlayered";
        /// <summary>A renderer reads reflection probes through an atlas, which breaks a set's box-projected probe.</summary>
        public const string ProbeAtlasCode = "unity.lightmaps.probe_atlas";
        /// <summary>A delivery's record names an object or a map that a placed model's set does not bind.</summary>
        public const string UnboundCode = "unity.lightmaps.unbound";
        /// <summary>A delivery's maps are imported so that they read wrong.</summary>
        public const string MisreadCode = "unity.lightmaps.misread";
        /// <summary>A delivery states a reflection probe its placed model is not given.</summary>
        public const string NoProbeCode = "unity.lightmaps.no_probe";
        /// <summary>A renderer draws screen-space ambient occlusion over what a set's maps already shade.</summary>
        public const string OcclusionCode = "unity.lightmaps.occlusion";

        /// <summary>
        /// Make the open scenes' lightmap sets their owner: Unity's bake cleared first
        /// where a scene has one (<c>Lightmapping.Clear</c> and
        /// <c>Lightmapping.ClearLightingDataAsset</c>, which take the whole bake -- its
        /// Lighting Data Asset, its lightmaps, its light probes and its baked reflection
        /// probes -- for every open scene), each set's maps imported as lightmaps and its
        /// probe's panorama as a readable linear source where they are not, and every set
        /// bound. Each is asked of <paramref name="ctx"/> first: a dry run names every file
        /// and the light probes the clear takes and changes nothing. The clear is no scene
        /// edit: no undo brings a bake back, re-bake it. A set holding a map of the bake
        /// (one <see cref="Capture"/> did not copy out) is never left without it: the clear
        /// is skipped, an error that names the maps.
        /// </summary>
        /// <param name="ctx">The run's context: a dry run lists what it takes and writes; null just runs.</param>
        /// <returns>How many renderers the sets bind (in a dry run, would bind).</returns>
        public static int Apply(OpContext ctx = null)
        {
            List<LightmapSet> sets = OpenSets();
            if (sets.Count == 0)
            {
                ctx.Raise(NothingToApplyCode, "No Lightmap Set in the open scene(s): nothing to apply. Import a delivery that " +
                                              "carries lightmaps, or capture one (Capture).");
                return 0;
            }
            // The bake: everything the clear takes, asked first -- unless a set holds one of its maps.
            var bakes = new List<(Scene scene, string path, List<string> textures)>();
            foreach (Scene scene in OpenScenesList())
            {
                LightingDataAsset bake = LightmapOwner.Bake(scene);
                if (bake == null) continue;
                string path = AssetDatabase.GetAssetPath(bake);
                bakes.Add((scene, path, BakeTextures(path)));
            }
            Dictionary<string, List<string>> held = Held(sets);
            List<string> taken = bakes.SelectMany(b => b.textures).Where(held.ContainsKey).Distinct().ToList();
            if (taken.Count > 0)
            {
                ctx.Raise(BakeMapsHeldCode, $"Unity's bake is left as it is: clearing it deletes {Counted.Of(taken.Count, "map")} the lightmap " +
                                            $"set(s) {string.Join(", ", taken.SelectMany(t => held[t]).Distinct())} hold " +
                                            $"({string.Join(", ", taken)}). Capture those sets again (Capture copies a bake's maps " +
                                            "out of it), then apply.", "error");
                bakes.Clear();
            }
            bool clear = bakes.Count > 0, allowed = true;
            foreach (var (scene, path, textures) in bakes)
            {
                allowed &= ctx == null || ctx.ShouldDelete(path, $"clear the bake of '{scene.name}': its Lighting Data Asset");
                foreach (string file in textures)
                    allowed &= ctx == null || ctx.ShouldDelete(file, $"clear the bake of '{scene.name}': {What(file, scene)}");
            }
            if (clear && LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0)
                allowed &= ctx == null || ctx.ShouldChange("light probes", $"clear the bake's {Counted.Of(LightmapSettings.lightProbes.count, "light probe")}");
            if (clear && allowed)
            {
                Lightmapping.Clear();
                Lightmapping.ClearLightingDataAsset();
                foreach (Scene scene in OpenScenesList()) EditorSceneManager.MarkSceneDirty(scene);
            }

            // The maps, as lightmaps: Unity encodes them for the project's lightmap encoding.
            var asked = new HashSet<string>(StringComparer.Ordinal);
            foreach (LightmapSet set in sets)
                foreach (LightmapSet.Map map in set.maps)
                {
                    string path = map != null && map.color != null ? AssetDatabase.GetAssetPath(map.color) : null;
                    if (string.IsNullOrEmpty(path) || !asked.Add(path)) continue;
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)
                        || !LightmapsTextureRoles.Pin(ti, LightmapsTextureRoles.Role.Lightmap, false))
                        continue;
                    if (ctx != null && !ctx.ShouldWrite(AssetDatabase.GetTextMetaFilePathFromAssetPath(path), "import it as a lightmap"))
                        continue;
                    LightmapsTextureRoles.Pin(ti, LightmapsTextureRoles.Role.Lightmap, true);
                    ti.SaveAndReimport();
                }
            // Each probe's panorama, as the readable linear source its cubemap is made of:
            // reimported, it reimports its model, which makes the cube.
            foreach (LightmapSet set in sets)
            {
                string path = string.IsNullOrEmpty(set.probeSource) ? null : AssetDatabase.GUIDToAssetPath(set.probeSource);
                if (string.IsNullOrEmpty(path) || !asked.Add(path)) continue;
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)
                    || !LightmapsTextureRoles.Pin(ti, LightmapsTextureRoles.Role.Panorama, false))
                    continue;
                if (ctx != null && !ctx.ShouldWrite(AssetDatabase.GetTextMetaFilePathFromAssetPath(path),
                                                    "import it as the readable linear panorama its probe's cubemap is made of"))
                    continue;
                LightmapsTextureRoles.Pin(ti, LightmapsTextureRoles.Role.Panorama, true);
                ti.SaveAndReimport();
                // The model's import reads it (a source dependency); where that reimport has
                // not run yet, it is run here, so the set's probe is made now.
                string model = ModelOf(set);
                var imported = model != null ? AssetDatabase.LoadAssetAtPath<GameObject>(model) : null;
                var made = imported != null ? imported.GetComponent<LightmapSet>() : null;
                if (model != null && (made == null || made.probe == null))
                    AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            }

            int bound = 0;
            bool live = ctx == null || !ctx.DryRun;
            var switchedOff = new List<string>();
            var unshadowed = new HashSet<Renderer>();
            // A reimported map reimports its model: its instances' sets are new ones.
            foreach (LightmapSet set in live ? OpenSets() : sets)
            {
                if (live && set.isActiveAndEnabled) set.Refresh();
                if (live ? set.Bound : set.isActiveAndEnabled && (clear || !set.StandsDown)) bound += Bindable(set);
                if (live) switchedOff.AddRange(set.SwitchedOff.Where(light => light != null).Select(light => light.name));
                // Shadows Off is on by default, whatever the rendering record says: what it holds is said here.
                if (live && set.Bound && set.shadowsOff)
                    foreach (LightmapSet.Receiver receiver in set.receivers)
                        if (receiver != null && receiver.renderer != null) unshadowed.Add(receiver.renderer);
            }
            if (live) ctx.Log($"Apply Scene Lightmaps: {Counted.Of(sets.Count, "lightmap set")} own{(sets.Count == 1 ? "s" : "")} the open scenes, binding {Counted.Of(bound, "renderer")}" +
                              (clear ? "; Unity's bake cleared" : "") +
                              (switchedOff.Count > 0 ? $"; their maps hold the light, so the realtime light(s) that lit only their " +
                                                       $"renderers are off while they bind: {string.Join(", ", switchedOff)} (clear a set's " +
                                                       "Lights Off to keep them)" : "") +
                              (unshadowed.Count > 0 ? $"; their maps hold the shadows too, so {Counted.Of(unshadowed.Count, "renderer")} " +
                                                      $"{(unshadowed.Count == 1 ? "casts and receives" : "cast and receive")} no realtime shadow " +
                                                      "while they bind (clear a set's Shadows Off to keep its shadows)" : "") + ".");
            return bound;
        }

        /// <summary>
        /// Fill <paramref name="root"/>'s lightmap set (added where it has none) from the
        /// lightmaps the open scene shows on the renderers under it, whichever baker made
        /// them: each renderer's map (Unity's <see cref="LightmapSettings.lightmaps"/> slot
        /// its <see cref="Renderer.lightmapIndex"/> names), its rect, and the scene's
        /// lightmap mode. A map of Unity's bake would go with that bake when
        /// <see cref="Apply"/> clears it, so the set holds a copy of it instead, in a folder
        /// of its own beside the scene (<c>&lt;scene&gt;_Lightmaps/&lt;root&gt;/</c>, each copy
        /// asked as a write, and made again only when the bake's file changed); any other
        /// map is referenced where it is. The set's probe is kept.
        /// </summary>
        /// <param name="root">A scene object whose renderers show lightmaps.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>How many renderers it captured (in a dry run, would capture); 0 for none.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="root"/> is not in a scene (a prefab asset).</exception>
        public static int Capture(GameObject root, OpContext ctx = null)
        {
            InScene(root);
            LightmapData[] shown = LightmapSettings.lightmaps ?? Array.Empty<LightmapData>();
            var maps = new List<LightmapSet.Map>();
            var receivers = new List<LightmapSet.Receiver>();
            var bySlot = new Dictionary<int, int>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                int slot = r.lightmapIndex;
                if (slot < 0 || slot >= shown.Length || shown[slot] == null || shown[slot].lightmapColor == null) continue;
                if (!bySlot.TryGetValue(slot, out int map))
                {
                    maps.Add(new LightmapSet.Map
                    {
                        color = shown[slot].lightmapColor, direction = shown[slot].lightmapDir, shadowMask = shown[slot].shadowMask,
                    });
                    bySlot[slot] = map = maps.Count - 1;
                }
                receivers.Add(new LightmapSet.Receiver { renderer = r, map = map, scaleOffset = r.lightmapScaleOffset });
            }
            if (receivers.Count == 0)
            {
                ctx.Raise(NothingToCaptureCode, $"No renderer under '{root.name}' shows a lightmap in the open scene: nothing to " +
                                                "capture. Bake the scene, or bind a set, first.", location: root.name);
                return 0;
            }
            // A map of Unity's bake goes when Apply clears the bake: the set holds its copy.
            var baked = new HashSet<string>(StringComparer.Ordinal);
            foreach (Scene scene in OpenScenesList())
            {
                LightingDataAsset bake = LightmapOwner.Bake(scene);
                if (bake != null) baked.UnionWith(BakeTextures(AssetDatabase.GetAssetPath(bake)));
            }
            string folder = CopiesFolder(root);
            var writes = new List<(string from, string to)>();
            Texture2D Kept(Texture2D texture)
            {
                string from = texture != null ? AssetDatabase.GetAssetPath(texture) : null;
                if (string.IsNullOrEmpty(from) || !baked.Contains(from)) return texture;
                string to = folder + "/" + Path.GetFileName(from);
                if (IsCopyOf(to, from)) return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
                if (!writes.Exists(w => w.to == to)) writes.Add((from, to));
                return texture;
            }
            foreach (LightmapSet.Map m in maps)
            {
                m.color = Kept(m.color);
                m.direction = Kept(m.direction);
                m.shadowMask = Kept(m.shadowMask);
            }
            LightmapsMode mode = LightmapSettings.lightmapsMode;
            LightmapSet set = root.GetComponent<LightmapSet>();
            if (writes.Count == 0 && set != null && set.mode == mode && Same(set.maps, maps) && Same(set.receivers, receivers))
                return receivers.Count;
            foreach (var (from, to) in writes)
            {
                if (ctx != null && !ctx.ShouldWrite(to, $"copy '{from}' out of Unity's bake, which Apply clears")) continue;
                Texture2D copy = Copy(from, to);
                foreach (LightmapSet.Map m in maps)
                {
                    if (m.color != null && AssetDatabase.GetAssetPath(m.color) == from) m.color = copy;
                    if (m.direction != null && AssetDatabase.GetAssetPath(m.direction) == from) m.direction = copy;
                    if (m.shadowMask != null && AssetDatabase.GetAssetPath(m.shadowMask) == from) m.shadowMask = copy;
                }
            }
            string action = $"capture the {Counted.Of(receivers.Count, "renderer")} the scene shows lightmapped";
            if (!Ensure(root, ref set, ctx))
            {
                ctx.ShouldChange(root, action);  // a dry run: the set it would add, by its object's path as the run names it
                return receivers.Count;
            }
            if (ctx == null || ctx.ShouldChange(set, action)) Fill(set, mode, maps, receivers, ctx);
            return receivers.Count;
        }

        /// <summary>
        /// Light the placed <paramref name="model"/> by the lightmaps its delivery carries: what the import of an FBX does by
        /// itself, for a model another importer made (a GLB's, a USDZ's), which lets nobody add to what it imports. The maps
        /// and the probe's panorama are extracted beside the file, the probe's cubemap is made there
        /// (<c>&lt;file&gt;_glb Probe.exr</c>), and the model's root gets a <see cref="LightmapSet"/> of them; one it has is given the
        /// file's maps, receivers and probe again. How the set holds the scene (its environment, lights and shadows) and how
        /// strongly its probe reflects are the <c>rendering</c> record's as each is made, and the project's own after. The
        /// materials stay their importer's, so they reflect the probe by their own shader, never scaled by the bake. An
        /// imported FBX's model is left alone. Run it again after the file is exported again.
        /// </summary>
        /// <param name="model">A model placed in a scene or a prefab, or an object under it.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>Whether it changed anything (in a dry run, would change).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="model"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="model"/> is no placed delivery's: place the FBX, GLB or USDZ first.</exception>
        public static bool Attach(GameObject model, OpContext ctx = null)
        {
            GameObject root = Imports.PlacedModel(model, out string path);
            if (AssetImporter.GetAtPath(path) is ModelImporter) return false;
            var records = Provided.One<IRecordSource>();
            var media = Provided.One<IModelMedia>();
            Payload record = PlacedRecords.Read(path, UnitytkRecords.Lightmaps, LightmapRecord.CurrentVersion, Payload.Read, ctx, records);
            if (record?.objects == null || record.objects.Count == 0) return false;
            LightmapSet set = root.GetComponent<LightmapSet>();
            RenderingRecord.Shape.Payload rendering = PlacedRecords.Read(path, UnitytkRecords.Rendering, RenderingRecord.CurrentVersion,
                                                                         RenderingRecord.Shape.Payload.Read, ctx, records);
            // What the set a run leaves cannot keep is said in every outcome, a dry run's and a repeat's too: one it makes
            // keeps the delivery's lights off its maps and switches them as the rendering record says, as its import makes an FBX's.
            string unlayered = set != null
                ? LightmapsImporter.Unlayered(set, RenderPipelineHosts.Current)
                : LightmapsImporter.Unlayered(root.transform, true, LightmapsImporter.LightsOff(rendering), RenderPipelineHosts.Current);
            if (unlayered != null) PlacedRecords.RaiseOnce(ctx, UnlayeredCode, unlayered, "warning", path);
            GltfFrame frame = Imports.Frame(path);
            string at = ProbeCube.PathOf(path), why = null;
            DeliveredLightmaps.ProbePlace place = default;
            bool probed = record.probe != null
                && DeliveredLightmaps.Place(AssetDatabase.LoadAssetAtPath<GameObject>(path).transform, record, frame, out place, out why);

            bool Cubed() => ctx == null || ctx.ShouldWrite(at, "make its reflection probe's cubemap");
            bool Lit()
            {
                const string action = "light it by its delivery's lightmaps";
                return ctx == null || (set != null ? ctx.ShouldChange(set, action) : ctx.ShouldCreate(OpContextEdits.Key(root, typeof(LightmapSet)), action));
            }

            // Whether the set it has is what a run would make it.
            bool Lights(DeliveredLightmaps delivered, Cubemap cube)
                => set != null && (cube == null || DeliveredLightmaps.Stands(set, place, cube))
                   && Same(set.maps, delivered.maps) && Same(set.receivers, delivered.receivers);

            // Whether to delete the set's probe as the delivery's replaces it on reading cube: only one a run made (a person's
            // own stays where it is), asked first, so a dry run plans it.
            bool Unseats(Cubemap cube)
            {
                ReflectionProbe was = set != null ? set.probe : null;
                if (was == null || !DeliveredLightmaps.Made(root.transform, was) || (cube != null && DeliveredLightmaps.Stands(set, place, cube)))
                    return false;
                return ctx == null || ctx.ShouldDelete(was.gameObject, "replace the reflection probe it made by the delivery's");
            }

            List<string> lacking = DeliveredLightmaps.Wanted(record, path).FindAll(n => !media.HoldsCurrent(path, n) && media.Embeds(path, n));
            PlacedRecords.Unextractable(path, DeliveredLightmaps.Wanted(record, path).FindAll(n => !media.HoldsCurrent(path, n)), ctx, media);
            if (lacking.Count > 0)
            {
                if (ctx != null && !ctx.ShouldWrite(media.MediaFolder(path), $"extract the {Counted.Of(lacking.Count, "lightmap file")} '{path}' carries"))
                {
                    // A dry run's: what its live run goes on to make of them, a file there already taking the new bytes in place.
                    bool again = probed && lacking.Contains(record.probe.map);
                    var held = AssetDatabase.LoadAssetAtPath<Cubemap>(at);
                    if (again) Cubed();
                    if (again || !Lights(new DeliveredLightmaps(root.transform, record, media.MediaFolders(path)), probed ? held : null))
                    {
                        Lit();
                        if (probed) Unseats(held);
                    }
                    return true;
                }
                media.ExtractEmbeddedFiles(path, lacking, asked: ctx != null);
            }
            string[] folders = media.MediaFolders(path);
            Cubemap cube = null;
            string panorama = probed ? MediaFiles.Nearest<Texture2D>(folders, record.probe.map) : null;
            if (probed && panorama == null) why = $"its panorama '{record.probe.map}' is not among the model's extracted media";
            bool made = false;
            if (panorama != null)
            {
                cube = ProbeCube.Current(at, panorama, PlayerSettings.colorSpace, frame.Turned);
                if (cube == null)
                {
                    if (!Cubed())
                    {
                        Lit();
                        Unseats(AssetDatabase.LoadAssetAtPath<Cubemap>(at));  // its live run writes over the cube there in place
                        return true;
                    }
                    cube = ProbeCube.Write(panorama, at, PlayerSettings.colorSpace, frame.Turned, out why);
                    made = cube != null;
                }
            }
            if (why != null)
                PlacedRecords.RaiseOnce(ctx, NoProbeCode, $"lightmaps: '{path}' states a reflection probe, and none is made: {why}. Export the file again with it embedded.",
                          "warning", path);
            var delivered = new DeliveredLightmaps(root.transform, record, folders);
            foreach (var (code, message) in delivered.Problems(PlayerSettings.colorSpace)) PlacedRecords.RaiseOnce(ctx, code, message, "warning", path);
            if (!made && Lights(delivered, cube)) return lacking.Count > 0;
            if (!Lit())
            {
                if (cube != null) Unseats(cube);
                return true;
            }

            bool fresh = set == null;
            if (fresh) set = ctx.AddComponent<LightmapSet>(root);
            set.Release();
            if (fresh)
            {
                set.lightsSkipMaps = true;  // as its import sets an FBX's
                LightmapsImporter.Hold(set, rendering);
            }
            if (cube != null)
            {
                set.probeSource = AssetDatabase.AssetPathToGUID(panorama);
                set.ambient = ProbeCube.AmbientOf(panorama, PlayerSettings.colorSpace, frame.Turned);
            }
            if (cube != null && !DeliveredLightmaps.Stands(set, place, cube))
            {
                ReflectionProbe was = set.probe;
                bool unseated = Unseats(cube);
                if (was == null || unseated || !DeliveredLightmaps.Made(root.transform, was))
                {
                    float kept = was != null ? was.intensity : 1f;
                    GameObject put = DeliveredLightmaps.Put(root.transform, set, place, cube);
                    if (was != null) set.probe.intensity = kept;
                    else if (LightmapsImporter.Reflection(rendering, path, out _, out float scale)) set.probe.intensity = scale;
                    if (unseated) ctx.Destroy(was.gameObject);
                    ctx.Created(put);
                }
            }
            Fill(set, LightmapsMode.NonDirectional, delivered.maps, delivered.receivers, ctx);
            ctx.Log(delivered.Bound(root.name, cube != null ? record.probe.map : null));
            return true;
        }

        /// <summary>
        /// Set by hand that <paramref name="map"/> lights <paramref name="renderer"/>, at
        /// <paramref name="scaleOffset"/> (its rect, uv2 * (x, y) + (z, w)), in
        /// <paramref name="root"/>'s lightmap set (added where it has none): the map
        /// added to the set's maps where it is not one, the renderer's receiver added or
        /// changed. A bound set binds the change at once.
        /// </summary>
        /// <param name="root">The scene object holding the set.</param>
        /// <param name="renderer">A renderer in <paramref name="root"/>'s scene, read through its mesh's uv2.</param>
        /// <param name="map">A texture imported as a lightmap.</param>
        /// <param name="scaleOffset">The renderer's rect in <paramref name="map"/>; (1, 1, 0, 0) for all of it.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>Whether it changed the set (in a dry run, would).</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="root"/> is not in a scene, or
        /// <paramref name="renderer"/> is not in its scene.</exception>
        public static bool Assign(GameObject root, Renderer renderer, Texture2D map, Vector4 scaleOffset, OpContext ctx = null)
        {
            InScene(root);
            if (renderer == null) throw new ArgumentNullException(nameof(renderer));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (renderer.gameObject.scene != root.scene)
                throw new ArgumentException($"'{renderer.name}' is not in '{root.name}''s scene: a set lights its own scene's renderers",
                                            nameof(renderer));
            LightmapSet set = root.GetComponent<LightmapSet>();
            int index = set != null ? set.maps.FindIndex(m => m != null && m.color == map) : -1;
            LightmapSet.Receiver was = set != null ? set.receivers.Find(x => x != null && x.renderer == renderer) : null;
            if (index >= 0 && was != null && was.map == index && was.scaleOffset == scaleOffset) return false;
            string action = $"light '{renderer.name}' with '{map.name}' at {scaleOffset}";
            if (!Ensure(root, ref set, ctx))
            {
                ctx.ShouldChange(root, action);  // a dry run: the set it would add, by its object's path as the run names it
                return true;
            }
            if (ctx != null && !ctx.ShouldChange(set, action)) return true;
            var maps = new List<LightmapSet.Map>(set.maps);
            var receivers = new List<LightmapSet.Receiver>(set.receivers);
            if (index < 0)
            {
                maps.Add(new LightmapSet.Map { color = map });
                index = maps.Count - 1;
            }
            receivers.RemoveAll(x => x != null && x.renderer == renderer);
            receivers.Add(new LightmapSet.Receiver { renderer = renderer, map = index, scaleOffset = scaleOffset });
            Fill(set, set.mode, maps, receivers, ctx);
            return true;
        }

        /// <summary>
        /// Check the open scenes' sets against the one-owner rule: a scene whose sets
        /// state different lightmap modes is refused (one scene reads one mode, an
        /// error), and a scene Unity's bake owns that holds sets is named (its sets stand
        /// down, a warning: <see cref="Apply"/> makes them its owner). A set whose
        /// box-projected probe sits rotated is named too (a warning): Unity's box
        /// projection and the probe's cubemap stay aligned to the world axes. So are the
        /// realtime lights that reach a set's renderers (a warning): the maps already hold
        /// the light, so each such light lights them a second time. A set told to
        /// (<see cref="LightmapSet.lightsOff"/>) switches off as it binds those that light its
        /// renderers alone, so this names one that also lights something else, one switched on
        /// since, or one a set was told to keep. And it names what the render pipeline drawing
        /// now does to the sets (a warning each, its fix the action that makes it): a renderer
        /// that reads reflection probes through an atlas (URP's Forward+), which breaks a
        /// box-projected probe into scattered dark texels on the room it reflects
        /// (<see cref="ReadProbesWhole"/>), and screen-space ambient occlusion switched on,
        /// which darkens and speckles what the maps already shade (<see cref="SwitchOcclusionOff"/>).
        /// </summary>
        /// <param name="ctx">The run's context, where each problem is raised; null: the Console.</param>
        /// <returns>How many problems it found.</returns>
        public static int Validate(OpContext ctx = null) => Validate(GraphicsSettings.currentRenderPipeline, ctx);

        /// <summary><see cref="Validate(OpContext)"/>, the render pipeline <paramref name="pipeline"/>'s renderers asked (null: none's).</summary>
        internal static int Validate(RenderPipelineAsset pipeline, OpContext ctx)
        {
            int problems = 0;
            foreach (Scene scene in OpenScenesList())
            {
                List<LightmapSet> sets = OpenSets().Where(s => s.gameObject.scene == scene).ToList();
                if (sets.Count == 0) continue;
                var modes = sets.Where(s => s.maps.Count > 0).Select(s => s.mode).Distinct().ToList();
                if (modes.Count > 1)
                {
                    problems++;
                    ctx.Raise(ModesDisagreeCode, $"'{scene.name}' holds lightmap sets in {modes.Count} modes " +
                                                 $"({string.Join(", ", sets.Where(s => s.maps.Count > 0).Select(s => $"{s.name}: {s.mode}"))}), " +
                                                 "and a scene reads its lightmaps in one: give them one mode (re-capture, or re-export).",
                              "error", Location(scene));
                }
                if (LightmapOwner.Baked(scene))
                {
                    problems++;
                    string bake = AssetDatabase.GetAssetPath(LightmapOwner.Bake(scene));
                    ctx.Raise(BakeOwnsSetsCode, $"Unity's bake owns '{scene.name}' (its Lighting Data Asset '{bake}'), so its " +
                                                $"{sets.Count} lightmap set(s) stand down ({string.Join(", ", sets.Select(s => s.name))}): " +
                                                "run Apply Scene Lightmaps to clear the bake and bind them, or remove them.",
                              "warning", Location(scene));
                }
                var rotated = sets.Where(s => s.probe != null && s.probe.boxProjection
                                              && Quaternion.Angle(s.probe.transform.rotation, Quaternion.identity) > 0.01f)
                                  .Select(s => s.name).ToList();
                if (rotated.Count > 0)
                {
                    problems++;
                    ctx.Raise(ProbeRotatedCode, $"Rotated model root(s) in '{scene.name}': {string.Join(", ", rotated)}. A reflection " +
                                                "probe's box and its cubemap stay aligned to the world axes, so the room's " +
                                                "reflections no longer line up with the room: keep a probed model unrotated " +
                                                "(moving and scaling it are fine).", "warning", Location(scene));
                }
                List<string> twice = LightmapSet.LightsOver(scene, sets).Select(light => light.name).ToList();
                if (twice.Count > 0)
                {
                    problems++;
                    ctx.Raise(LitTwiceCode, $"'{scene.name}' lights its lightmapped renderers twice: their maps hold the light, " +
                                            $"and realtime light(s) {string.Join(", ", twice)} add theirs on top. Switch them off " +
                                            "(a Lightmap Set with Lights Off set does so as it binds for one that lights its " +
                                            "renderers alone), or keep them off the mapped renderers: by its Culling Mask, or, where the " +
                                            "pipeline lights by rendering layer (URP), by the set's Lights Skip Maps.",
                              "warning", Location(scene));
                }
            }
            List<LightmapSet> open = OpenSets();
            bool boxed = open.Any(s => s.probe != null && s.probe.boxProjection), mapped = open.Any(s => s.receivers.Count > 0);
            foreach (ILightmapRenderers renderers in Provided.All<ILightmapRenderers>())
            {
                if (boxed)
                    foreach (ScriptableObject renderer in renderers.ProbeAtlas(pipeline))
                    {
                        problems++;
                        ctx.Raise(ProbeAtlasCode, $"The renderer '{renderer.name}' reads reflection probes through an atlas, which " +
                                                  "breaks a lightmap set's box-projected probe into scattered dark texels on the room " +
                                                  $"it reflects: give it a path that reads each probe whole ({nameof(LightmapsActions)}.{nameof(ReadProbesWhole)}, the fix).",
                                  "warning", AssetDatabase.GetAssetPath(renderer), Fix(nameof(ReadProbesWhole)));
                    }
                if (mapped)
                    foreach (ScriptableObject occlusion in renderers.Occlusion(pipeline))
                    {
                        problems++;
                        string at = AssetDatabase.GetAssetPath(occlusion);
                        ctx.Raise(OcclusionCode, $"The renderer at '{at}' draws screen-space ambient occlusion ('{occlusion.name}'), which " +
                                                 "darkens and speckles what a lightmap set's maps already shade (they hold its " +
                                                 $"occlusion): switch it off ({nameof(LightmapsActions)}.{nameof(SwitchOcclusionOff)}, the fix).",
                                  "warning", at, Fix(nameof(SwitchOcclusionOff)));
                    }
            }
            return problems;
        }

        /// <summary>
        /// Give each renderer of the render pipeline drawing now that reads reflection probes through an atlas (URP's
        /// Forward+), which breaks a lightmap set's box-projected probe, a path that reads each probe whole (URP's
        /// Forward): the fix <see cref="Validate(OpContext)"/> names (<see cref="ReadProbesWhole(RenderPipelineAsset, OpContext)"/>
        /// of <c>GraphicsSettings.currentRenderPipeline</c>).
        /// </summary>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>How many renderers it changed (in a dry run, would).</returns>
        public static int ReadProbesWhole(OpContext ctx = null) => ReadProbesWhole(GraphicsSettings.currentRenderPipeline, ctx);

        /// <summary>
        /// Give each renderer of <paramref name="pipeline"/> that reads reflection probes through an atlas (URP's
        /// Forward+), which breaks a lightmap set's box-projected probe, a path that reads each probe whole (URP's
        /// Forward). Each is asked of <paramref name="ctx"/> first, and is one undo step with the rest of a menu's run. A
        /// pipeline with none, or no door to ask (Built-in), changes nothing.
        /// </summary>
        /// <param name="pipeline">The render pipeline asset; null: none (the Built-in pipeline), which has nothing to change.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>How many renderers it changed (in a dry run, would).</returns>
        public static int ReadProbesWhole(RenderPipelineAsset pipeline, OpContext ctx = null)
        {
            int changed = 0;
            foreach (ILightmapRenderers renderers in Provided.All<ILightmapRenderers>())
                foreach (ScriptableObject renderer in renderers.ProbeAtlas(pipeline))
                {
                    changed++;
                    if (ctx != null && !ctx.ShouldChange(renderer, "read each reflection probe whole, not through an atlas (the Forward path)"))
                        continue;
                    renderers.ReadProbesWhole(renderer);
                    ctx.Edited(renderer);
                }
            return changed;
        }

        /// <summary>
        /// Switch off each screen-space ambient occlusion the renderers of the render pipeline drawing now draw, which
        /// darkens and speckles what a lightmap set's maps already shade: the fix <see cref="Validate(OpContext)"/> names
        /// (<see cref="SwitchOcclusionOff(RenderPipelineAsset, OpContext)"/> of <c>GraphicsSettings.currentRenderPipeline</c>).
        /// </summary>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>How many it switched off (in a dry run, would).</returns>
        public static int SwitchOcclusionOff(OpContext ctx = null) => SwitchOcclusionOff(GraphicsSettings.currentRenderPipeline, ctx);

        /// <summary>
        /// Switch off each screen-space ambient occlusion the renderers of <paramref name="pipeline"/> draw. Each is asked
        /// of <paramref name="ctx"/> first. A pipeline with none, or no door to ask (Built-in), changes nothing.
        /// </summary>
        /// <param name="pipeline">The render pipeline asset; null: none (the Built-in pipeline), which has nothing to change.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>How many it switched off (in a dry run, would).</returns>
        public static int SwitchOcclusionOff(RenderPipelineAsset pipeline, OpContext ctx = null)
        {
            int changed = 0;
            foreach (ILightmapRenderers renderers in Provided.All<ILightmapRenderers>())
                foreach (ScriptableObject occlusion in renderers.Occlusion(pipeline))
                {
                    changed++;
                    if (ctx != null && !ctx.ShouldChange(occlusion, "switch its screen-space ambient occlusion off: the maps hold their occlusion"))
                        continue;
                    renderers.SwitchOff(occlusion);
                    ctx.Edited(occlusion);
                }
            return changed;
        }

        // -- helpers ------------------------------------------------------------------

        /// <summary>The fix of an issue: <paramref name="action"/> run, on the pipeline drawing now, by the editor's own code call.</summary>
        static OpCall Fix(string action) => new OpCall
        {
            op = "unity.csharp.exec",
            args = new Dictionary<string, object> { ["code"] = $"return M3trik.Unitytk.Lightmaps.LightmapsActions.{action}();" },
        };

        /// <summary>
        /// Every lightmap set in the open scenes, inactive ones included; none of a preview
        /// scene's (a prefab's stage), which no bake owns.
        /// </summary>
        static List<LightmapSet> OpenSets()
            => UnityEngine.Object.FindObjectsByType<LightmapSet>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                          .Where(s => s.gameObject.scene.IsValid() && s.gameObject.scene.isLoaded
                                      && !EditorSceneManager.IsPreviewScene(s.gameObject.scene)).ToList();

        static List<Scene> OpenScenesList()
        {
            var scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !EditorSceneManager.IsPreviewScene(scene)) scenes.Add(scene);
            }
            return scenes;
        }

        static string Location(Scene scene) => string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;

        /// <summary>The textures of the bake whose Lighting Data Asset is at <paramref name="path"/>: what clearing it deletes.</summary>
        static List<string> BakeTextures(string path)
        {
            var textures = new List<string>();
            foreach (string file in AssetDatabase.GetDependencies(path, false))
                if (file != path && AssetDatabase.GetMainAssetTypeAtPath(file) is Type type && typeof(Texture).IsAssignableFrom(type))
                    textures.Add(file);
            return textures;
        }

        /// <summary>The model <paramref name="set"/> was imported with, where its object is an instance of one; else null.</summary>
        static string ModelOf(LightmapSet set)
        {
            LightmapSet source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(set);
            string path = source != null ? AssetDatabase.GetAssetPath(source) : null;
            return !string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is ModelImporter ? path : null;
        }

        /// <summary>Each texture file a set holds a map of, with the sets that hold it.</summary>
        static Dictionary<string, List<string>> Held(List<LightmapSet> sets)
        {
            var held = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (LightmapSet set in sets)
                foreach (LightmapSet.Map map in set.maps)
                    foreach (Texture2D texture in new[] { map?.color, map?.direction, map?.shadowMask })
                    {
                        string file = texture != null ? AssetDatabase.GetAssetPath(texture) : null;
                        if (string.IsNullOrEmpty(file)) continue;
                        if (!held.TryGetValue(file, out var names)) held[file] = names = new List<string>();
                        if (!names.Contains(set.name)) names.Add(set.name);
                    }
            return held;
        }

        // The import-settings mark of a map Capture copied out of a bake: the bake file's
        // dependency hash when it was copied, so a re-bake copies it again.
        const string CopyMark = "unitytk lightmap copy: ";

        /// <summary>The folder <paramref name="root"/>'s set keeps its copies of a bake's maps in, beside its scene.</summary>
        static string CopiesFolder(GameObject root)
        {
            Scene scene = root.scene;
            string dir = string.IsNullOrEmpty(scene.path) ? "Assets" : Path.GetDirectoryName(scene.path).Replace('\\', '/');
            string name = AssetFolders.SafeName(string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name);
            return $"{dir}/{name}_Lightmaps/{AssetFolders.SafeName(root.name)}";
        }

        /// <summary>Whether <paramref name="to"/> is a copy of the bake's file <paramref name="from"/> as it is now.</summary>
        static bool IsCopyOf(string to, string from)
            => File.Exists(to) && AssetImporter.GetAtPath(to) is AssetImporter importer
               && importer.userData == CopyMark + AssetDatabase.GetAssetDependencyHash(from);

        /// <summary>Copy the bake's map <paramref name="from"/> to <paramref name="to"/> (its import settings with it), marked; the copy.</summary>
        static Texture2D Copy(string from, string to)
        {
            string mark = CopyMark + AssetDatabase.GetAssetDependencyHash(from);
            if (File.Exists(to))
            {
                // A re-bake: the new bytes over the copy, which keeps its GUID (the sets holding it).
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            }
            else
            {
                AssetFolders.Ensure(Path.GetDirectoryName(to));
                AssetDatabase.CopyAsset(from, to);
            }
            AssetImporter importer = AssetImporter.GetAtPath(to);
            if (importer != null && importer.userData != mark)
            {
                importer.userData = mark;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        // What a texture of a scene's bake is, for the plan.
        static string What(string file, Scene scene)
        {
            foreach (LightmapData d in LightmapSettings.lightmaps ?? Array.Empty<LightmapData>())
            {
                if (d == null) continue;
                if (d.lightmapColor != null && AssetDatabase.GetAssetPath(d.lightmapColor) == file) return "a lightmap";
                if (d.lightmapDir != null && AssetDatabase.GetAssetPath(d.lightmapDir) == file) return "a lightmap's directions";
                if (d.shadowMask != null && AssetDatabase.GetAssetPath(d.shadowMask) == file) return "a shadow mask";
            }
            return typeof(Cubemap).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(file)) ? "a baked reflection probe" : "a texture";
        }

        // How many of a set's receivers its binding reaches: a renderer and a map with a texture.
        static int Bindable(LightmapSet set)
            => set.receivers.Count(r => r != null && r.renderer != null && r.map >= 0 && r.map < set.maps.Count
                                        && set.maps[r.map] != null && set.maps[r.map].color != null);

        static void InScene(GameObject root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            if (!root.scene.IsValid() || EditorUtility.IsPersistent(root))
                throw new ArgumentException($"'{root.name}' is not in a scene: a lightmap set lights a scene's renderers, so " +
                                            "place the prefab in a scene (or open it in Prefab Mode) and run it there", nameof(root));
        }

        // The root's set, added (asked first) where it has none; false where a dry run left it unmade.
        static bool Ensure(GameObject root, ref LightmapSet set, OpContext ctx)
        {
            if (set != null) return true;
            if (ctx != null && !ctx.ShouldCreate(OpContextEdits.Key(root, typeof(LightmapSet)), "add a Lightmap Set")) return false;
            set = ctx.AddComponent<LightmapSet>(root);
            return true;
        }

        // The set's lists replaced, recorded for the prefab instance and the scene, and bound again.
        static void Fill(LightmapSet set, LightmapsMode mode, List<LightmapSet.Map> maps, List<LightmapSet.Receiver> receivers, OpContext ctx)
        {
            set.Release();
            set.mode = mode;
            set.maps = maps;
            set.receivers = receivers;
            ctx.Edited(set);
            set.Bind();
        }

        static bool Same(List<LightmapSet.Map> a, List<LightmapSet.Map> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] == null || a[i].color != b[i].color || a[i].direction != b[i].direction || a[i].shadowMask != b[i].shadowMask)
                    return false;
            return true;
        }

        static bool Same(List<LightmapSet.Receiver> a, List<LightmapSet.Receiver> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] == null || a[i].renderer != b[i].renderer || a[i].map != b[i].map || a[i].scaleOffset != b[i].scaleOffset)
                    return false;
            return true;
        }
    }
}
