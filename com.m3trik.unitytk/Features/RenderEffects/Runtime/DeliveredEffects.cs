using System;
using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEngine;
using Curve = RenderEffectsRecord.Shape.Curve;
using Entry = RenderEffectsRecord.Shape.Material;
using Payload = RenderEffectsRecord.Shape.Payload;
using Track = RenderEffectsRecord.Shape.Track;

namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// A delivery's <c>render_effects</c> record put on its model: each node it animates gets a <see cref="Fade"/> for its
    /// opacity and a <see cref="Highlight"/> (its colors the record's) for its highlight; each material an
    /// <see cref="EmissionTrack"/> on an object of its own under the carrier, its named states with it; and the model's
    /// root a <see cref="RenderEffectsPlayer"/> of the curves, each in every clip that plays its take. The Editor's import
    /// and actions call it; a built player that loads a delivery itself (a GLB by a runtime importer) calls
    /// <see cref="Attach(GameObject, DeliveryFile, IEnumerable{AnimationClip}, List{string})"/>.
    /// </summary>
    /// <remarks>
    /// <para>A node is each object that carries the id its curve states (<see cref="RecordIds{T}"/>). A material is joined as the materials record's is
    /// (<see cref="MaterialRecord.Find{T}"/>).</para>
    /// <para>Prior art: glTF's <c>KHR_animation_pointer</c> animates an emission and <c>KHR_node_visibility</c> a node's
    /// presence, each in a GLB alone, and no format states an opacity over a subtree; the record states the same curves in
    /// every format, so one reader serves them all.</para>
    /// </remarks>
    public static class DeliveredEffects
    {
        // How long before a jump the value before it ends, in seconds: a Unity curve has one key at a time.
        const float Jump = 1e-4f;

        static readonly Dictionary<string, EffectChannel> Channels = new Dictionary<string, EffectChannel>(StringComparer.Ordinal)
        {
            ["visibility"] = EffectChannel.Visibility, ["opacity"] = EffectChannel.Opacity, ["highlight"] = EffectChannel.Highlight,
            ["emission"] = EffectChannel.Emission,
            ["tint_r"] = EffectChannel.TintRed, ["tint_g"] = EffectChannel.TintGreen, ["tint_b"] = EffectChannel.TintBlue,
        };

        struct Key
        {
            public float time, value;
            public bool step;
        }

        // One value of the model a curve animates.
        struct Animated
        {
            public string key;              // what its curves state it by (KeyOf)
            public EffectChannel channel;
            public Component target;        // null where it was only planned
        }

        /// <summary>
        /// Give <paramref name="model"/>, the delivery <paramref name="file"/> as any importer made it, the render effects
        /// the file carries. The effects make the materials they draw with as they are first needed; a player build keeps
        /// the shader variants those use only where something in it wears them (the twins the Editor's Prepare Materials
        /// makes, or a shader variant collection).
        /// </summary>
        /// <param name="model">The model's root.</param>
        /// <param name="file">The delivery.</param>
        /// <param name="clips">The clips its importer made.</param>
        /// <param name="problems">Where what is left out is said, a sentence each; null: nowhere.</param>
        /// <returns>The player; null where the file carries no curve a clip plays.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="model"/> or <paramref name="file"/> is null.</exception>
        public static RenderEffectsPlayer Attach(GameObject model, DeliveryFile file, IEnumerable<AnimationClip> clips, List<string> problems = null)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (file == null) throw new ArgumentNullException(nameof(file));
            problems = problems ?? new List<string>();
            Payload record = UnitytkRecords.Read(UnitytkRecords.RenderEffects, file.Record(UnitytkRecords.RenderEffects),
                                                 RenderEffectsRecord.CurrentVersion, Parse, model.name, out string refusal);
            if (refusal != null) problems.Add(refusal);
            if (record == null) return null;
            AnimationRecord.Shape.Payload shots = AnimationRecord.Read(file.Record(UnitytkRecords.Animation), model.name, out refusal);
            if (refusal != null) problems.Add(refusal);
            var objects = new RecordIds<Transform>(file.Objects(model.GetComponentsInChildren<Transform>(true), t => t.name, t => t.parent), t => t.parent);
            return Attach(model, Place(model.transform, record, objects, TakeSpan.Of(clips, shots), RenderPipelineHosts.Current, new EffectParts(), problems));
        }

        /// <summary>Give <paramref name="model"/> a player of <paramref name="curves"/>, its own kept where it has one; null for none to play.</summary>
        internal static RenderEffectsPlayer Attach(GameObject model, List<EffectCurve> curves)
        {
            var player = model.GetComponent<RenderEffectsPlayer>();
            if (player == null)
            {
                if (curves.Count == 0) return null;
                player = model.AddComponent<RenderEffectsPlayer>();
            }
            player.Refresh();
            player.curves = curves;
            return player;
        }

        /// <summary>The record of a parsed JSON tree: its generated shape, and its curves' keys.</summary>
        /// <exception cref="FormatException">It is not of that shape, so a reader refuses it.</exception>
        internal static Payload Parse(object value)
        {
            Payload record = Payload.Read(value);
            if (record == null) return null;
            record.materials = record.materials ?? new List<Entry>();
            record.curves = record.curves ?? new List<Curve>();
            foreach (Curve curve in record.curves) KeysOf(curve);
            return record;
        }

        /// <summary>
        /// Make the components <paramref name="record"/> asks for under <paramref name="root"/>, and its curves as
        /// <paramref name="spans"/> play them.
        /// </summary>
        /// <param name="root">The model's root.</param>
        /// <param name="record">The record.</param>
        /// <param name="objects">The model's objects by the ids they carry.</param>
        /// <param name="spans">What the model's clips play of its takes, in the takes' order.</param>
        /// <param name="host">The render pipeline's, which reads a material's own emission; null: none serves it.</param>
        /// <param name="parts">How the components are made.</param>
        /// <param name="problems">Where what is left out is said, a sentence each.</param>
        /// <returns>The curves, clip by clip for each value; one whose component was only planned has no target.</returns>
        internal static List<EffectCurve> Place(Transform root, Payload record, RecordIds<Transform> objects, List<TakeSpan> spans,
                                                IRenderPipelineHost host, EffectParts parts, List<string> problems)
        {
            ILookup<(string, EffectChannel), Curve> curves = record.curves.Where(c => Channels.ContainsKey(c.channel) && c.keys.Count > 0)
                                                                   .ToLookup(c => (KeyOf(c), Channels[c.channel]));
            var animated = new List<Animated>();
            Nodes(objects, record, curves.SelectMany(c => c).Where(c => !OfMaterial(Channels[c.channel])), parts, animated, problems);
            Materials(root, record, curves.Select(c => c.Key).ToList(), host, parts, animated, problems);

            List<TakeSpan> takes = spans.GroupBy(s => s.take, NameCase.Comparer).Select(g => g.First()).ToList();
            List<IGrouping<AnimationClip, TakeSpan>> clips = spans.GroupBy(s => s.clip).ToList();
            var placed = new List<EffectCurve>();
            foreach (Animated each in animated)
            {
                float rest = AtRest(each.channel, each.target as EmissionTrack);
                var resting = new List<Key> { new Key { value = rest, step = true } };
                // What each take does with it. One that states nothing shows it at rest, which is a change of its own where the
                // take before left it elsewhere; one that only holds what the take before left changes nothing.
                var stated = new Dictionary<string, (List<Key> keys, bool held)>(NameCase.Comparer);
                float left = rest;
                foreach (TakeSpan take in takes)
                {
                    Curve curve = curves[(each.key, each.channel)].FirstOrDefault(c => take.Plays(c.clip.Trim()));
                    List<Key> keys = curve != null ? KeysOf(curve) : resting;
                    float before = left;
                    bool held = keys.TrueForAll(k => k.value == before);
                    if (curve != null || !held) stated[take.take] = (keys, held);
                    left = keys[keys.Count - 1].value;
                }
                foreach (IGrouping<AnimationClip, TakeSpan> clip in clips)
                {
                    if (!clip.Any(s => stated.ContainsKey(s.take))) continue;
                    var keys = new List<Key>();
                    bool held = true;
                    foreach (TakeSpan span in clip.OrderBy(s => s.start))
                    {
                        bool has = stated.TryGetValue(span.take, out (List<Key> keys, bool held) of);
                        Cut(has ? of.keys : resting, span, keys);
                        held &= !has || of.held;
                    }
                    placed.Add(new EffectCurve { clip = clip.Key, target = each.target, channel = each.channel, curve = CurveOf(keys), held = held });
                }
            }
            return placed;
        }

        // -- what it animates --------------------------------------------------------------

        static bool OfMaterial(EffectChannel channel) => channel >= EffectChannel.Emission;

        // A material by its name, a node by its id.
        static string KeyOf(Curve curve) => OfMaterial(Channels[curve.channel]) ? curve.target : curve.target_id;

        static void Nodes(RecordIds<Transform> objects, Payload record, IEnumerable<Curve> curves, EffectParts parts,
                          List<Animated> animated, List<string> problems)
        {
            foreach (var stated in curves.GroupBy(c => (id: c.target_id, c.target)))
            {
                string id = stated.Key.id;
                List<Transform> nodes = objects.Find(id);
                if (nodes.Count == 0) problems.Add(UnitytkRecords.Unmet($"the node '{stated.Key.target}' its render effects animate", id, "they are left out"));
                foreach (var (node, channel) in nodes.SelectMany(n => stated.Select(c => Channels[c.channel]).Distinct().Select(c => (n.gameObject, c))))
                {
                    Component target = node.transform;
                    if (channel == EffectChannel.Opacity) target = parts.On<Fade>(node);
                    else if (channel == EffectChannel.Highlight)
                    {
                        Track settings = record.tracks.Find(t => t.node_id == id);
                        target = parts.On<Highlight>(node, highlight =>
                        {
                            highlight.color = MaterialColor.Encode(ColorOf(settings?.highlight_color, Color.white));
                            highlight.colorDim = MaterialColor.Encode(ColorOf(settings?.highlight_color_dim, Color.black));
                        });
                    }
                    animated.Add(new Animated { key = id, channel = channel, target = target });
                }
            }
        }

        static void Materials(Transform root, Payload record, List<(string name, EffectChannel channel)> stated, IRenderPipelineHost host,
                              EffectParts parts, List<Animated> animated, List<string> problems)
        {
            foreach (Emitter emitter in Emitters(root, record, problems))
            {
                EmissionTrack track = parts.Track(emitter.parent, emitter.track, emitter.material,
                                                  t => Fill(t, emitter.material, emitter.entry, host));
                foreach ((string name, EffectChannel channel) value in stated)
                    if (value.name == emitter.name && OfMaterial(value.channel))
                        animated.Add(new Animated { key = emitter.name, channel = value.channel, target = track });
            }
        }

        /// <summary>A material the record gives an emission track: the track's object, and what the record says of the material.</summary>
        internal struct Emitter
        {
            public string name;         // as the record names it
            public Material material;   // the model's
            public Entry entry;         // the record's settings of it; null for none
            public Transform parent;    // what the track's object goes under
            public string track;        // the object's name
        }

        /// <summary>The materials of the model under <paramref name="root"/> that <paramref name="record"/> gives an emission track, in its order.</summary>
        /// <param name="root">The model's root.</param>
        /// <param name="record">The record.</param>
        /// <param name="problems">Where what is left out is said, a sentence each.</param>
        internal static List<Emitter> Emitters(Transform root, Payload record, List<string> problems)
        {
            var emitters = new List<Emitter>();
            List<string> named = record.materials.Select(e => e.material)
                                       .Concat(record.curves.Where(c => c.keys.Count > 0 && Channels.TryGetValue(c.channel, out EffectChannel channel)
                                                                        && OfMaterial(channel)).Select(c => c.target))
                                       .Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            if (named.Count == 0) return emitters;
            var worn = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && !worn.ContainsKey(material.name)) worn[material.name] = material;
            // Beside the records, where the file's root is the model's; the hierarchy's own otherwise.
            Transform carrier = root.Cast<Transform>().FirstOrDefault(t => DeliveryFile.IsSceneCarrier(t.name, true));
            var taken = new Dictionary<Material, string>();
            foreach (string name in named)
            {
                Material material = MaterialRecord.Find(worn, name);
                string other = null;
                if (material == null || taken.TryGetValue(material, out other))
                {
                    problems.Add($"its render_effects record animates the emission of the material '{name}', " +
                                 (material == null ? "which no renderer of the model wears alone of that name"
                                                   : $"which the model wears as '{other}' too") +
                                 ": it is left out. Give each material a name of its own, and export again.");
                    continue;
                }
                taken[material] = name;
                emitters.Add(new Emitter
                {
                    name = name, material = material, entry = record.materials.Find(e => e.material == name),
                    parent = carrier != null ? carrier : root, track = RecordNames.Leaf(name),
                });
            }
            return emitters;
        }

        /// <summary>
        /// Give <paramref name="track"/> its color, strength, states, tint and resting weight from the record: its color
        /// (linear, encoded as the field stores it) or the material's own, its strength or 1, its named states, the tint the
        /// delivered material shows (white where it states none), and the weight at which color x strength x tint x weight
        /// shows the material as delivered, so the model at rest wears its shared original.
        /// </summary>
        /// <param name="track">The track.</param>
        /// <param name="material">The material it animates.</param>
        /// <param name="entry">The record's settings of it; null for none.</param>
        /// <param name="host">The render pipeline's.</param>
        internal static void Fill(EmissionTrack track, Material material, Entry entry, IRenderPipelineHost host)
        {
            track.material = material;
            Color own = MaterialWriter.EmissionOf(material, host);
            track.color = MaterialColor.Encode(entry?.emission_color != null ? ColorOf(entry.emission_color, Color.white) : own);
            track.strength = (float)(entry?.emission_strength ?? 1.0);
            track.states.Clear();
            foreach (RenderEffectsRecord.Shape.State state in entry?.states ?? new List<RenderEffectsRecord.Shape.State>())
                track.states.Add(new EmissionState
                {
                    name = state.name,
                    tint = ColorOf(state.tint, Color.white),
                    weight = Mathf.Clamp01((float)(state.weight ?? 1.0)),
                });
            track.tint = ColorOf(entry?.tint, Color.white);
            Color full = MaterialColor.Decode(track.color) * track.strength * track.tint;
            track.weight = full.maxColorComponent > 0f ? Mathf.Clamp01(own.maxColorComponent / full.maxColorComponent) : 0f;
        }

        static Color ColorOf(double[] rgb, Color absent)
            => rgb == null || rgb.Length < 3 ? absent : new Color((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f);

        // A value at rest, as the record declares it: a material's is its own, which its track was given.
        static float AtRest(EffectChannel channel, EmissionTrack track)
        {
            if (channel == EffectChannel.Highlight) return 0f;
            if (track == null || !OfMaterial(channel)) return 1f;
            return channel == EffectChannel.Emission ? track.weight
                 : channel == EffectChannel.TintRed ? track.tint.r
                 : channel == EffectChannel.TintGreen ? track.tint.g : track.tint.b;
        }

        // -- the curves --------------------------------------------------------------------

        static List<Key> KeysOf(Curve curve)
        {
            var keys = new List<Key>(curve.keys.Count);
            foreach (object each in curve.keys)
            {
                if (!(each is IList<object> key) || key.Count != 3 || !(key[0] is double time) || !(key[1] is double value) || !(key[2] is string shape)
                    || (shape != "step" && shape != "linear"))
                    throw new FormatException($"a key of '{curve.target}' {curve.channel} is no [seconds, value, \"step\" or \"linear\"]");
                keys.Add(new Key { time = (float)time, value = (float)value, step = shape == "step" });
            }
            return keys;
        }

        // The part of a take a span plays, in the clip's seconds, added to the clip's keys: its value as the span starts, its
        // keys, and its value as it ends, which is held to what the clip plays next.
        static void Cut(List<Key> take, TakeSpan span, List<Key> into)
        {
            float from = span.from, to = span.from + span.length;
            into.Add(new Key { time = span.start, value = At(take, from, out bool step), step = step });
            foreach (Key key in take)
                if (key.time > from && key.time <= to + Jump)
                    into.Add(new Key { time = span.start + Mathf.Min(key.time, to) - from, value = key.value, step = key.step });
            into.Add(new Key { time = span.start + span.length, value = At(take, to, out _), step = true });
        }

        // A take's value at a time, and whether it is held from there: before its first key, its first.
        static float At(List<Key> keys, float time, out bool step)
        {
            int i = keys.FindLastIndex(k => k.time <= time);
            step = i < 0 || keys[i].step || i + 1 == keys.Count;
            if (i < 0) return keys[0].value;
            return step ? keys[i].value
                        : Mathf.Lerp(keys[i].value, keys[i + 1].value, Mathf.InverseLerp(keys[i].time, keys[i + 1].time, time));
        }

        // The keys as Unity's curve, each stretch between two held or straight. Two at one time are a jump: the first is put
        // just before it. A value held all along is one key.
        static AnimationCurve CurveOf(List<Key> keys)
        {
            if (keys.TrueForAll(k => k.value == keys[0].value)) return new AnimationCurve(new Keyframe(0f, keys[0].value));
            var frames = new List<Keyframe>();
            bool held = true;  // the stretch before the key
            foreach (Key key in keys)
            {
                int last = frames.Count - 1;
                if (last >= 0 && key.time - frames[last].time < 2f * Jump)
                {
                    if (frames[last].value == key.value)
                    {
                        held = key.step;
                        continue;
                    }
                    if (last > 0 && frames[last].time - frames[last - 1].time > 2f * Jump)
                    {
                        Keyframe before = frames[last];
                        before.time = key.time - Jump;
                        frames[last] = before;
                    }
                    else frames.RemoveAt(last);  // nothing is seen of it
                    held = true;
                }
                var frame = new Keyframe(key.time, key.value, float.PositiveInfinity, float.PositiveInfinity);
                if (!held)
                {
                    Keyframe before = frames[frames.Count - 1];
                    before.outTangent = frame.inTangent = (frame.value - before.value) / (frame.time - before.time);
                    frames[frames.Count - 1] = before;
                }
                frames.Add(frame);
                held = key.step;
            }
            return new AnimationCurve(frames.ToArray());
        }
    }
}
