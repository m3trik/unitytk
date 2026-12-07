using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace M3trik.Unitytk.Shots
{
    /// <summary>
    /// The Shots feature's actions: what a person's menu item and an agent's code do
    /// to a project. Each takes an optional <see cref="OpContext"/>: a dry run plans, a
    /// menu's run is one undo step, and none just runs.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's inspector adds a list element by hand, with no dry run and
    /// no way for an agent to call it; the kernel's <see cref="OpContext"/> gives a
    /// plain method both, as it does every feature's actions.
    /// </remarks>
    public static class ShotsActions
    {
        /// <summary>
        /// Give the placed <paramref name="model"/> the shots its delivery carries: what the import of an FBX does by itself,
        /// for a model another importer made (a GLB's, a USDZ's), which lets nobody add to what it imports. Its root gets a
        /// <see cref="ShotList"/> of them, one it has written again. A shot is a clip: those of a file that is one timeline (a
        /// USD's) are cut from it as the file is imported (<see cref="ShotClips"/>), and here where they are gone. An imported
        /// FBX's model is left alone. Run it again after the file is exported again.
        /// </summary>
        /// <param name="model">A model placed in a scene or a prefab, or an object under it.</param>
        /// <param name="ctx">The run's context: a dry run lists the change; null just makes it.</param>
        /// <returns>Whether it changed anything (in a dry run, would change).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="model"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="model"/> is no placed delivery's: place the FBX, GLB or USDZ first.</exception>
        public static bool Attach(GameObject model, OpContext ctx = null)
        {
            GameObject root = Imports.PlacedModel(model, out string path);
            if (AssetImporter.GetAtPath(path) is ModelImporter) return false;
            var records = Provided.One<IRecordSource>();
            var record = records.Read(UnitytkRecords.Animation, records.Record(path, UnitytkRecords.Animation), AnimationRecord.CurrentVersion,
                                      AnimationRecord.Shape.Payload.Read, "Shots", path);
            if (record == null) return false;
            var shots = root.GetComponent<ShotList>();
            string Listed(int count) => $"list its delivery's {Counted.Of(count, "shot")}";
            bool Asked(string action) => ctx == null || (shots != null ? ctx.ShouldChange(shots, action)
                                                                       : ctx.ShouldCreate(OpContextEdits.Key(root, typeof(ShotList)), action));
            List<AnimationClip> clips = ModelTakes.Clips(path);
            List<TakeSpan> uncut = ShotClipsImporter.Uncut(path);
            bool cut = uncut.Exists(s => !clips.Exists(c => ShotClipsImporter.Named(c, s.take)));
            if (cut)
            {
                if (ctx == null || ctx.ShouldWrite(ShotClips.PathOf(path), "cut a clip per shot from its one timeline")) ShotClipsImporter.Write(path);
                else
                {
                    // A dry run's: the list its live run makes, of the clips there and those it cuts.
                    Asked(Listed(record.shots.Count(s => uncut.Exists(u => u.Plays(s.clip)) || clips.Exists(c => ShotClipsImporter.Named(c, s.clip)))));
                    return true;
                }
            }
            List<TakeSpan> whole = ModelTakes.Of(path, records).FindAll(s => ShotClipsImporter.Named(s.clip, s.take));
            List<Shot> entries = ShotsImporter.Resolve(record.shots, whole, take => false, out _, out _);
            if (shots != null ? Stated(shots.entries).SequenceEqual(Stated(entries)) : entries.Count == 0) return cut;
            if (!Asked(Listed(entries.Count))) return true;
            if (shots == null) shots = ctx.AddComponent<ShotList>(root);
            shots.entries = entries;
            ctx.Edited(shots);
            return true;
        }

        // What each entry says, for one list held against another.
        static IEnumerable<(AnimationClip clip, string text)> Stated(IEnumerable<Shot> entries)
            => entries.Select(s => (s.clip, s.description + "\n" + string.Join("\n", s.metadata.Select(m => m.key + "=" + m.json))));

        /// <summary>
        /// Give <paramref name="clip"/> a shot entry on <paramref name="target"/>'s
        /// <see cref="ShotList"/> (added when it has none): how a project with no DCC
        /// behind it makes a shot, by picking a clip. A clip that has an entry there
        /// already is left alone, so a second run plans nothing. An imported model, its
        /// instance and any prefab whose list the model delivers are refused: the
        /// delivered entries are the source's, rewritten at every import, and an entry
        /// added on an instance would be a prefab override Unity matches by list
        /// position, which the next import that changes the list misaligns.
        /// </summary>
        /// <param name="target">The object whose Animator or Animation plays the clip: a scene object or a prefab of the project's own, never an imported model or its instance.</param>
        /// <param name="clip">The clip the shot is.</param>
        /// <param name="description">What the shot shows, as free text.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>Whether it added the entry (in a dry run, would add).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="clip"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="target"/> is an imported model, an instance
        /// of one, or holds a <see cref="ShotList"/> a model delivers, whose entries every import rewrites:
        /// add a <see cref="ShotList"/> to an object of your own.</exception>
        public static bool AddEntry(GameObject target, AnimationClip clip, string description = "", OpContext ctx = null)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            ShotList shots = target.GetComponent<ShotList>();
            if (Delivered(target, shots))
                throw new ArgumentException(
                    $"'{target.name}' is an imported model or an instance of one, whose shots every import rewrites " +
                    "from its source (an entry added here would be matched by list position, and misaligned by the " +
                    "next import): add a ShotList to an object of your own, whose Animator or Animation plays the " +
                    "clip. The delivered entries are the source's.", nameof(target));
            if (shots != null && shots.Entry(clip) != null) return false;
            if (shots == null && (ctx == null || ctx.ShouldCreate(OpContextEdits.Key(target, typeof(ShotList)), "add ShotList")))
                shots = ctx.AddComponent<ShotList>(target);

            string action = $"add the shot entry for clip '{clip.name}'";
            if (shots == null)
            {
                // A dry run that planned the component: plan the entry on it too.
                ctx.ShouldChange(target.name, action);
                return true;
            }
            if (ctx == null || ctx.ShouldChange(shots, action))
            {
                shots.entries.Add(new Shot { clip = clip, description = description ?? "" });
                ctx.Edited(shots);
            }
            return true;
        }

        // Whether the target is an imported model or part of an instance of one (the
        // asset, a scene instance, a nested instance), or holds a list a model
        // delivers through a prefab of the project's own (a variant of the model).
        static bool Delivered(GameObject target, ShotList shots)
        {
            if (PrefabUtility.IsPartOfModelPrefab(target) || Imports.ModelOf(target, out _) == target) return true;
            if (shots == null) return false;
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(shots);
            return source != null && source != shots && PrefabUtility.IsPartOfModelPrefab(source);
        }
    }
}
