using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>
    /// The Animation Audio feature's actions: what a person's menu item and an agent's
    /// code do to a project with no DCC behind it. Each takes an optional
    /// <see cref="OpContext"/>: a dry run plans, a menu's run is one undo step, and
    /// none just runs.
    /// </summary>
    /// <remarks>
    /// Prior art: the inspector's own lists, which a person edits by hand with no dry run and no way for an agent to
    /// call; these write exactly what those show, through the kernel's <see cref="OpContext"/>.
    /// </remarks>
    public static class AnimationAudioActions
    {
        /// <summary>
        /// Give the placed <paramref name="model"/> the sound cues its delivery carries: what the import of an FBX does by
        /// itself, for a model another importer made (a GLB's, a USDZ's), which lets nobody add to what it imports. The
        /// sounds the file holds and the project lacks are extracted beside it, and the model's root gets an
        /// <see cref="AnimationAudioPlayer"/> of the cues (<see cref="DeliveredCues"/>), one it has brought up to date. A
        /// model that has them already, an imported FBX's among them, is left alone. Run it again after the file is
        /// exported again.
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
            var record = PlacedRecords.Read(path, UnitytkRecords.Audio, AudioRecord.CurrentVersion, AudioRecord.Shape.Payload.Read, ctx, records);
            if (record == null || record.cues.Count == 0) return false;
            var sounds = new DeliveredSounds(path, record, media);
            // An extracted one as new as the file is left as it is: edited since, or no sound Unity imports.
            List<string> lacking = sounds.Embedded.Where(n => !sounds.Holds(n) && !media.HoldsCurrent(path, n) && media.Embeds(path, n)).ToList();
            PlacedRecords.Unextractable(path, sounds.Carried.Where(n => !sounds.Holds(n) && !media.HoldsCurrent(path, n)), ctx, media);
            bool extract = lacking.Count > 0;
            if (extract && (ctx == null || ctx.ShouldWrite(media.MediaFolder(path), $"extract the {Counted.Of(lacking.Count, "sound")} '{path}' carries")))
            {
                media.ExtractEmbeddedFiles(path, lacking, sounds.Holds, asked: ctx != null);
                sounds.Forget();
                extract = false;
            }
            List<AnimationCue> cues = DeliveredCues.Place(record, ModelTakes.Of(path, ctx, records), sounds.Of);
            foreach (string name in extract ? new List<string>() : sounds.Missing)
                PlacedRecords.RaiseOnce(ctx, "unity.audio.no-sound", $"'{path}' cues '{name}', which it does not carry and the project has no AudioClip of: its " +
                                                  "cues are left out. Add the file beside the model, then run this again.", "warning", path);
            var player = root.GetComponent<AnimationAudioPlayer>();
            if (!extract && (player != null ? player.cues.SequenceEqual(cues) : cues.Count == 0)) return lacking.Count > 0;
            const string action = "play its delivery's sounds in time with its takes";
            if (player != null ? ctx != null && !ctx.ShouldChange(player, action)
                               : ctx != null && !ctx.ShouldCreate(OpContextEdits.Key(root, typeof(AnimationAudioPlayer)), action)) return true;
            if (player == null) player = Add(root, ctx);
            player.cues = cues;
            player.Refresh();
            ctx.Edited(player);
            return true;
        }

        /// <summary>
        /// Cue <paramref name="sound"/> in <paramref name="clip"/>, among the project's own cues of
        /// <paramref name="player"/> (<see cref="AnimationAudioPlayer.added"/>), which an import keeps. One cued there at
        /// that time already, delivered or added, is left alone, so a second run plans nothing.
        /// </summary>
        /// <param name="player">The player on the model that plays the clip (<see cref="AddPlayer"/>; an imported model with cues has one).</param>
        /// <param name="clip">The clip that plays the sound.</param>
        /// <param name="sound">The sound: an AudioClip, or another audio resource, which plays from its start.</param>
        /// <param name="time">When it starts, in seconds from the clip's start.</param>
        /// <param name="stop">When it stops, in seconds from the clip's start; null: at its own end, or when the clip plays no more.</param>
        /// <param name="offset">Where in the sound it starts, in seconds.</param>
        /// <param name="ctx">The run's context: a dry run lists the change; null just makes it.</param>
        /// <returns>Whether it added the cue (in a dry run, would add).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="player"/>, <paramref name="clip"/> or <paramref name="sound"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is outside the clip,
        /// <paramref name="stop"/> is not after it or past the clip's end, or <paramref name="offset"/> is
        /// negative or past the sound's end.</exception>
        /// <exception cref="ArgumentException"><paramref name="player"/> is an imported model's own, which the next import
        /// writes again: place the model in a scene or a prefab and name its player there.</exception>
        public static bool AddCue(AnimationAudioPlayer player, AnimationClip clip, AudioResource sound, float time, float? stop = null,
                                  float offset = 0f, OpContext ctx = null)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            if (sound == null) throw new ArgumentNullException(nameof(sound));
            string own = AssetDatabase.GetAssetPath(player);
            if (Imports.IsDelivery(own))
                throw new ArgumentException($"'{own}' is an imported model, written again by every import: place it in a scene or " +
                                            "a prefab, and name its player there.", nameof(player));
            const float slack = 1e-4f;
            if (time < 0f || time > clip.length + slack)
                throw new ArgumentOutOfRangeException(nameof(time), time,
                    $"a cue starts within its clip, 0 to {clip.length:F3} s of '{clip.name}'");
            if (stop.HasValue && (stop.Value <= time || stop.Value > clip.length + slack))
                throw new ArgumentOutOfRangeException(nameof(stop), stop,
                    $"a cue stops after it starts ({time:F3} s) and no later than the end of '{clip.name}' ({clip.length:F3} s)");
            float length = sound is AudioClip heard ? heard.length : 0f;
            if (offset < 0f || (offset > 0f && offset >= length))
                throw new ArgumentOutOfRangeException(nameof(offset), offset,
                    $"the offset is a time within '{sound.name}', 0 to {length:F3} s");
            if (player.cues.Concat(player.added).Any(c => c.clip == clip && c.sound == sound && Mathf.Abs(c.time - time) < slack)) return false;
            if (ctx != null && !ctx.ShouldChange(player, $"cue '{sound.name}' at {time:F3} s of clip '{clip.name}'")) return true;
            player.added.Add(new AnimationCue { clip = clip, sound = sound, time = time, offset = offset, stop = stop ?? 0f });
            player.Refresh();
            ctx.Edited(player);
            return true;
        }

        /// <summary>
        /// Give <paramref name="target"/> an <see cref="AnimationAudioPlayer"/> (and the
        /// AudioSource whose settings its sounds play with, 3D, when it has none), whose own
        /// cues it then plays (<see cref="AddCue"/>). One that has a player already is left alone.
        /// </summary>
        /// <param name="target">The model's root: the object whose Animator or Animation plays the clips, or one above it.</param>
        /// <param name="ctx">The run's context: a dry run lists the change; null just makes it.</param>
        /// <returns>Whether it added the player (in a dry run, would add).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
        public static bool AddPlayer(GameObject target, OpContext ctx = null)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (target.GetComponent<AnimationAudioPlayer>() != null) return false;
            if (ctx == null || ctx.ShouldCreate(OpContextEdits.Key(target, typeof(AnimationAudioPlayer)), "add an Animation Audio Player"))
                Add(target, ctx);
            return true;
        }

        static AnimationAudioPlayer Add(GameObject target, OpContext ctx)
        {
            bool hadSource = target.GetComponent<AudioSource>() != null;
            AnimationAudioPlayer player = ctx.AddComponent<AnimationAudioPlayer>(target);
            if (!hadSource) AnimationAudioPlayer.Defaults(target.GetComponent<AudioSource>());
            return player;
        }

        /// <summary>
        /// Give the object <paramref name="cue"/> under the active scene's top-level object <paramref name="owner"/>
        /// (both made where missing) a <see cref="SoundCue"/> playing <paramref name="sound"/>, made switched off
        /// unless <paramref name="startEnabled"/>: whatever switches it on plays it, for as long as it stays on.
        /// One there is brought up to date where it plays another sound, or another way. A dry run plans what it
        /// would make, so a later action may name it.
        /// </summary>
        /// <param name="owner">The name of the top-level object that holds the scene's cues.</param>
        /// <param name="cue">The cue's object's name under it.</param>
        /// <param name="sound">The sound.</param>
        /// <param name="startEnabled">Make it playing from the start; false: off until something switches it on.</param>
        /// <param name="spatialBlend">How far the sound is placed at its object: 0 flat (a voice in the listener's ears), 1 fully 3D.</param>
        /// <param name="loop">Play it over and over while switched on; false: once.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>The cue; null in a dry run that would make one.</returns>
        /// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="cue"/> is empty.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="sound"/> is null.</exception>
        public static SoundCue AddSoundCue(string owner, string cue, AudioClip sound, bool startEnabled = false, float spatialBlend = 0f,
                                           bool loop = false, OpContext ctx = null)
        {
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("name the top-level object", nameof(owner));
            if (string.IsNullOrEmpty(cue)) throw new ArgumentException("name the cue", nameof(cue));
            if (sound == null) throw new ArgumentNullException(nameof(sound), "name the sound it plays");
            spatialBlend = Mathf.Clamp01(spatialBlend);
            GameObject root = SceneRoots.Find(owner);
            Transform child = root == null ? null : root.transform.Find(cue);
            SoundCue found = child == null ? null : child.GetComponent<SoundCue>();
            if (found != null)
            {
                if (found.clip == sound && found.setSource && found.spatialBlend == spatialBlend && found.loop == loop) return found;
                if (ctx != null && !ctx.ShouldChange(found, $"play '{sound.name}'")) return found;
                found.clip = sound;
                found.setSource = true;
                found.spatialBlend = spatialBlend;
                found.loop = loop;
                ctx.Edited(found);
                return found;
            }
            var holder = new PlannedObject(owner);
            string key = OpContextEdits.Key(new PlannedObject(cue, holder), typeof(SoundCue));
            if (ctx.Planned("create", key)) return null;
            if (root == null && !ctx.Planned("create", holder.Path)
                && (ctx == null || ctx.ShouldCreate(holder.Path, "hold the scene's sound cues")))  // a dry run goes on to plan the cue
            {
                root = new GameObject(owner);
                ctx.Created(root);
            }
            if (ctx != null && !ctx.ShouldCreate(key, $"play '{sound.name}' while it is switched on")) return null;
            if (child == null)
            {
                child = new GameObject(cue).transform;
                child.SetParent(root.transform, false);
                ctx.Created(child.gameObject);
            }
            SoundCue made = ctx.AddComponent<SoundCue>(child.gameObject);  // it sets up its source itself, as it plays
            made.clip = sound;
            made.spatialBlend = spatialBlend;
            made.loop = loop;
            made.enabled = startEnabled;
            ctx.Edited(made);
            return made;
        }
    }
}
