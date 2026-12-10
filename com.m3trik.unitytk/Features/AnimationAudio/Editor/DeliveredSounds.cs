using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.AnimationAudio
{
    /// <summary>
    /// The project's AudioClip for each sound a delivery's cues name. Two kinds qualify: the model's own copy in its
    /// media folder (<see cref="IModelMedia.MediaFolder"/>, <see cref="IModelMedia.IsOwnMedia"/>), and a same-named clip
    /// nothing will rewrite or take away (<see cref="IModelMedia.IsReusableBy"/>: a library's, never another model's
    /// extraction). With the record's <c>media</c> digest: the own copy, or else the first such clip, whose bytes hash to
    /// it; else the own copy as it is (one edited after extraction) or none. Without one, where the delivery carries the
    /// sound (a raw export states no digest), embedded or under a name two of its files join, which it holds neither of:
    /// the own copy alone, extracted where missing, since nothing can show a same-named clip to be it. Where it carries no file for the sound: the own copy, else such a clip in the media
    /// folder, else the first found (beside the model, an Audio, Sounds or SFX folder, the project).
    /// </summary>
    /// <remarks>
    /// Prior art: <see cref="AssetDatabase.FindAssets(string, string[])"/> finds a clip by a part of its name; the record
    /// names one file and its bytes' digest, so a library's sound of the same name is never taken for the delivered one.
    /// </remarks>
    internal sealed class DeliveredSounds
    {
        // The audio folders looked in beside the model and at Assets/, before the whole project.
        static readonly string[] AudioFolderNames = { "Audio", "Sounds", "SFX" };

        readonly string _model;
        readonly IModelMedia _media;
        readonly Dictionary<string, string> _digests = new Dictionary<string, string>(Core.NameCase.Comparer);
        readonly Dictionary<string, (AudioClip clip, bool held)> _found =
            new Dictionary<string, (AudioClip, bool)>(Core.NameCase.Comparer);
        readonly HashSet<string> _carried;  // Carried, to look up

        /// <summary>The sounds of <paramref name="record"/>, the model's at <paramref name="assetPath"/>.</summary>
        /// <param name="assetPath">The delivery.</param>
        /// <param name="record">Its audio record.</param>
        /// <param name="media">Its media; null: the project's provider.</param>
        internal DeliveredSounds(string assetPath, AudioRecord.Shape.Payload record, IModelMedia media = null)
        {
            _model = assetPath;
            _media = media ?? Provided.One<IModelMedia>();
            if (record.media != null)
                foreach (var pair in record.media)
                    if (pair.Value is string digest && digest.Length > 0)
                        _digests[pair.Key.Trim()] = digest;
            Embedded = DeliveredCues.Sounds(record).Where(n => _digests.ContainsKey(n) || _media.Embeds(_model, n)).ToList();
            Carried = DeliveredCues.Sounds(record)
                .Where(n => Embedded.Contains(n, Core.NameCase.Comparer) || _media.Unextractable(_model, new[] { n }) != null).ToList();
            _carried = new HashSet<string>(Carried, Core.NameCase.Comparer);
        }

        /// <summary>
        /// The sounds the cues name that the delivery carries the file of: each its digest lists, and each the file embeds
        /// under the sound's name, digest or not (<see cref="IModelMedia.Embeds"/>).
        /// </summary>
        internal List<string> Embedded { get; }

        /// <summary>
        /// The sounds the cues name that the delivery carries a file of, written or not: each <see cref="Embedded"/>, and
        /// each it holds as a file no extraction writes (<see cref="IModelMedia.Unextractable"/>: two of its files join the
        /// name, and it holds neither). With no digest, none is found as a same-named clip elsewhere.
        /// </summary>
        internal List<string> Carried { get; }

        /// <summary>The sounds asked for that the project has no clip of.</summary>
        internal List<string> Missing => _found.Where(p => p.Value.clip == null).Select(p => p.Key).ToList();

        /// <summary>The asset path of each clip found.</summary>
        internal IEnumerable<string> Paths
            => _found.Values.Where(f => f.clip != null).Select(f => AssetDatabase.GetAssetPath(f.clip)).Where(p => !string.IsNullOrEmpty(p)).Distinct();

        /// <summary>The clip the sound <paramref name="name"/> is, or null.</summary>
        internal AudioClip Of(string name) => Find(name).clip;

        /// <summary>Whether the project holds the sound <paramref name="name"/> as the delivery carries it.</summary>
        internal bool Holds(string name) => Find(name).held;

        /// <summary>Look again: an extraction has written since.</summary>
        internal void Forget() => _found.Clear();

        (AudioClip clip, bool held) Find(string name)
        {
            if (_found.TryGetValue(name, out var found)) return found;
            _digests.TryGetValue(name, out string digest);
            found.clip = Resolve(name, Usable(name, digest), digest == null && _carried.Contains(name), out found.held);
            return _found[name] = found;
        }

        // The digest, or null when the model's own copy of the file is not an AudioClip Unity imports -- an .m4a (measured,
        // 6000.3: a plain asset; FLAC, MP3, Ogg, AIFF and WAV import): no clip can hash to it, so the sound is found by name.
        string Usable(string name, string digest)
        {
            if (string.IsNullOrEmpty(digest)) return null;
            bool any = false;
            foreach (string path in _media.OwnMediaCopies(_model, name))
            {
                if (AssetDatabase.LoadAssetAtPath<AudioClip>(path) != null) return digest;
                any = true;
            }
            return any ? null : digest;
        }

        // ownAlone: the delivery carries the sound and states no digest of it, so its own copy alone is it.
        AudioClip Resolve(string name, string digest, bool ownAlone, out bool held)
        {
            List<string> paths = PathsOf(name);
            string folder = _media.MediaFolder(_model);
            string own = paths.FirstOrDefault(p => FolderOf(p) == folder && _media.IsOwnMedia(_model, p));
            var reusable = paths.Where(p => p != own && _media.IsReusableBy(_model, p)).ToList();
            string bound;
            if (string.IsNullOrEmpty(digest))
            {
                held = _media.HoldsCurrent(_model, name);
                bound = own ?? (ownAlone ? null : reusable.FirstOrDefault(p => FolderOf(p) == folder) ?? reusable.FirstOrDefault());
            }
            else
            {
                string match = own != null && HashesTo(own, digest) ? own : reusable.FirstOrDefault(p => HashesTo(p, digest));
                held = match != null;
                bound = match ?? own;
            }
            return bound != null ? AssetDatabase.LoadAssetAtPath<AudioClip>(bound) : null;
        }

        // Every AudioClip of the file name `name` (its extension, when it has one, must match too), each once, nearest first:
        // the model's folder, the audio folders beside it, those at Assets/, then the whole project.
        List<string> PathsOf(string name)
        {
            string folder = FolderOf(_model), extension = Path.GetExtension(name), stem = Path.GetFileNameWithoutExtension(name);
            var folders = new List<string> { folder };
            folders.AddRange(AudioFolderNames.Select(n => folder + "/" + n));
            folders.AddRange(AudioFolderNames.Select(n => "Assets/" + n));
            folders.Add("Assets");
            return AssetDatabase.FindAssets($"t:AudioClip {stem}", folders.Where(AssetDatabase.IsValidFolder).Distinct().ToArray())
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => string.Equals(Path.GetFileNameWithoutExtension(p), stem, StringComparison.OrdinalIgnoreCase)
                            && (extension.Length == 0 || string.Equals(Path.GetExtension(p), extension, StringComparison.OrdinalIgnoreCase)))
                .Distinct().ToList();
        }

        static string FolderOf(string assetPath) => (Path.GetDirectoryName(assetPath) ?? "").Replace('\\', '/');

        static bool HashesTo(string assetPath, string digest) => string.Equals(Digest(assetPath), digest, StringComparison.OrdinalIgnoreCase);

        // Each clip file's digest, kept by its write time and size: every import of a
        // model asks for each of its sounds, and a library clip is hashed once.
        static readonly Dictionary<string, (string stamp, string digest)> Digests =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The SHA-256 of the file at <paramref name="assetPath"/>'s bytes,
        /// lowercase hex; null when it cannot be read.</summary>
        internal static string Digest(string assetPath)
        {
            try
            {
                var info = new FileInfo(assetPath);
                if (!info.Exists) return null;
                string stamp = info.LastWriteTimeUtc.Ticks + ":" + info.Length;
                if (Digests.TryGetValue(assetPath, out var kept) && kept.stamp == stamp) return kept.digest;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                using (FileStream stream = info.OpenRead())
                    kept = (stamp, BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant());
                Digests[assetPath] = kept;
                return kept.digest;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}
