// ----------------------------------------------------------------------------
// The ArticulatedRig feature's import half: a delivery's ``articulation`` record
// (articulation v2, published by the producers onto the shared ``data_export``
// carrier) read through its generated shape (ArticulationRecord.g.cs) at the
// version pythontk declares alone: another version -- a version 1 record, with
// no anchors and lengths in the file's own units -- or a record that fails that
// shape is refused with its fix (re-export the file), and nothing is wired.
//
// On import, each rig of the record becomes components BY REFERENCE: an
// ArticulatedJoint on each joint's transform, found by name (RecordNames:
// exact, else the namespace-stripped leaf; a rig's joints settled together; a
// tie stays unbound and is reported, and leaves its rig out), and an
// ArticulatedRig listing them and its grab parts (each found under its joint's
// part), on the node its root joints hang under -- or, where roots hang under
// different nodes, the nearest node above them all: each root's chain poses in
// its own root's space, as every reader of the record does, so neither split
// roots nor two rigs on one node are refused. The record is stated in glTF's
// frame, which the kernel converts into the import's (Imports.Frame, the core's
// GltfFrame: each length as the import scales the file, read off the importer,
// and X mirrored), so each rest and anchor lands mirrored and the channels
// that turn or slide the other way there (ry, rz, tx) have their limits negated
// and swapped, by the model's one mirror table (ArticulationModel.MirrorLimits,
// which its tests pin): the components hold Unity's own values. The
// values start where the imported parts stand (the file's own pose), the rig
// follows the parts' animation, and every grab part's bare meshes get a convex
// collider.
//
// The runtime never reads the record: the components hold what it resolved.
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Contracts;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using UnityEditor;
using UnityEngine;
using Shape = ArticulationRecord.Shape;

[assembly: ReadsRecord(UnitytkRecords.Articulation, typeof(ArticulationRecord))]
[assembly: InternalsVisibleTo("M3trik.Unitytk.ArticulatedRig.Tests")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.ArticulatedRig.XRI.Editor")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.ArticulatedRig.XRI.Tests")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.ArticulatedRig")]
[assembly: InternalsVisibleTo("M3trik.Unitytk.Tools.ArticulatedRig.Tests")]

namespace M3trik.Unitytk.ArticulatedRig
{
    /// <summary>
    /// AssetPostprocessor that turns a delivery's articulated rigs into components on
    /// import, from the <c>articulation</c> record on <c>data_export</c>: an
    /// <see cref="ArticulatedJoint"/> on each joint's transform and an
    /// <see cref="ArticulatedRig"/> on the node its roots hang under (the nearest above
    /// them all, where they hang under several), by reference, in Unity's axes, posed
    /// where the file stands, its grab parts given colliders.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's FBX import hands the record's string to every postprocessor as
    /// a user property and knows nothing of it; this reads it through the carrier
    /// (<see cref="IRecordSource"/>) as every unitytk importer does. The record states a
    /// length as glTF's frame holds the file (FBX2glTF reads a local as the file value x
    /// 0.01 whatever its UnitScaleFactor); Unity's import multiplies every local by the
    /// file's unit (<c>fileScale</c>, with Convert Units on) and <c>globalScale</c>, a
    /// root's own scale staying above the rig -- measured 2026-11-08 on deliveries whose
    /// UnitScaleFactor is 1, 100 and 0.1, at global scales 1 and 2: a joint whose file
    /// value is 24 imported at 0.24 from a centimeter file and at 24 from a meter one. So
    /// the record's lengths are scaled by that conversion, read off the importer
    /// (<see cref="Imports.Frame"/>, <see cref="GltfFrame.Length"/>), nothing measured;
    /// and the import mirrors X, or Z with Bake Axis Conversion on (<see cref="GltfFrame.Point(double[])"/>,
    /// <see cref="GltfFrame.Rotation(double[])"/>), which the components take as they are. A model another importer made
    /// (a GLB's, a USDZ's) is given the same once it is placed (<see cref="ArticulatedRigActions.Attach"/>).
    /// </remarks>
    public class ArticulatedRigImporter : AssetPostprocessor
    {
        const string Tag = "ArticulatedRig";

        /// <summary>Bump to reimport every model when what the import makes changes.</summary>
        const uint VERSION = 4;

        /// <inheritdoc/>
        public override uint GetVersion() => VERSION;

        // Per-assetPath raw JSON, collected during
        // OnPostprocessGameObjectWithUserProperties (hierarchy not yet parented)
        // and consumed in OnPostprocessModel (root is final).
        static readonly Dictionary<string, string> _pending = new Dictionary<string, string>();

        static IRecordSource Records => Provided.One<IRecordSource>();

        bool ShouldProcess() => Imports.IsDelivery(assetPath);

        void OnPreprocessModel()
        {
            // Fresh-import reset: JSON stranded by an import that aborted between
            // the callbacks must not resurrect on a re-export without the carrier.
            _pending.Remove(assetPath);
        }

        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] propNames, object[] values)
        {
            if (!ShouldProcess()) return;
            IRecordSource records = Records;
            if (records.TryGetRecord(propNames, values, ArticulationRecord.Channel, out string json))
                records.Collect(_pending, assetPath, go, json);
        }

        void OnPostprocessModel(GameObject root)
        {
            _pending.TryGetValue(assetPath, out string json);
            _pending.Remove(assetPath);
            if (!ShouldProcess()) return;
            Wire(root, json, assetPath, Records, Imports.Frame(assetImporter as ModelImporter));
        }

        /// <summary>
        /// The import's work on the model <paramref name="root"/>: the rigs of the record <paramref name="json"/>, read through
        /// <paramref name="records"/>, placed (<see cref="Place"/>), and every rig and joint component under the root the record
        /// does not fill gone (a re-export without it, a refused record, a rig left out). Returns the rigs wired.
        /// </summary>
        /// <param name="assetPath">The model's file, for the import log and a refusal.</param>
        /// <param name="frame">The frame the import lands the record in (<see cref="Imports.Frame"/>); the default frame when null.</param>
        internal static List<ArticulatedRig> Wire(GameObject root, string json, string assetPath, IRecordSource records,
                                                  GltfFrame? frame = null)
        {
            var problems = new List<string>();
            List<ArticulatedRig> wired = Place(root.transform, Read(json, records, assetPath), frame ?? GltfFrame.Default, null, problems, out _);
            foreach (string problem in problems) ImportLog.Warning(assetPath, problem);
            // What the record does not fill is stale: the prefab matches the re-exported source.
            var filled = new HashSet<ArticulatedJoint>();
            foreach (ArticulatedRig rig in wired) filled.UnionWith(rig.joints);
            foreach (ArticulatedRig stale in root.GetComponentsInChildren<ArticulatedRig>(true))
                if (!wired.Contains(stale)) UnityEngine.Object.DestroyImmediate(stale, true);
            foreach (ArticulatedJoint stale in root.GetComponentsInChildren<ArticulatedJoint>(true))
                if (!filled.Contains(stale)) UnityEngine.Object.DestroyImmediate(stale, true);
            if (wired.Count > 0) ImportLog.Info(assetPath, $"wired {wired.Count} articulated rig(s) ({filled.Count} joint(s))");
            return wired;
        }

        /// <summary>The record <paramref name="json"/>, read through <paramref name="records"/>; null for none, and one refused (which it says).</summary>
        internal static Shape.Payload Read(string json, IRecordSource records, string assetPath)
            => records.Read(ArticulationRecord.Channel, json, ArticulationRecord.CurrentVersion, Shape.Payload.Read, Tag, assetPath);

        /// <summary>
        /// Give the model <paramref name="root"/> the rigs of <paramref name="record"/>, each by reference, its grab parts given
        /// colliders; a rig whose joints do not all bind, or whose root joint is the model's root, is left out and said. A rig
        /// made or changed takes the pose its parts stand at; one that is what the record states is left alone.
        /// </summary>
        /// <param name="record">The record; null for none.</param>
        /// <param name="frame">The frame the model's importer landed it in.</param>
        /// <param name="ctx">An action's context; null for an import, which just makes them.</param>
        /// <param name="problems">Each thing left out, and what to do.</param>
        /// <param name="changed">Whether it changed anything (in a dry run, would).</param>
        /// <returns>The rigs; one a dry run only planned is not among them.</returns>
        internal static List<ArticulatedRig> Place(Transform root, Shape.Payload record, GltfFrame frame, OpContext ctx,
                                                   List<string> problems, out bool changed)
        {
            var wired = new List<ArticulatedRig>();
            changed = false;
            if (record == null) return wired;
            var nodes = new List<Transform>(root.GetComponentsInChildren<Transform>(true));
            // Every rig's joints bind as one assignment (the format's name rule), so two rigs never take one node.
            var entries = new List<RecordNames.Entry>();
            foreach (Shape.Rig spec in record.rigs) entries.AddRange(spec.joints.ConvertAll(j => new RecordNames.Entry(j.name)));
            RecordNames.Match<Transform>[] all = RecordNames.Resolve(nodes, entries, t => t.name, t => t.parent, root);
            int at = 0;
            foreach (Shape.Rig spec in record.rigs)
            {
                var matches = new RecordNames.Match<Transform>[spec.joints.Count];
                Array.Copy(all, at, matches, 0, matches.Length);
                at += matches.Length;
                ArticulatedRig rig = PlaceRig(root, spec, matches, wired, frame, ctx, problems, ref changed);
                if (rig != null) wired.Add(rig);
            }
            return wired;
        }

        const string Action = "the articulated rig its delivery states";

        static ArticulatedRig PlaceRig(Transform root, Shape.Rig spec, RecordNames.Match<Transform>[] matches, List<ArticulatedRig> wired,
                                       GltfFrame frame, OpContext ctx, List<string> problems, ref bool changed)
        {
            try
            {
                _ = new ArticulationModel(spec);
            }
            catch (ArgumentException e)
            {
                problems.Add($"articulated rig '{spec.name}' is not one the model poses ({e.Message}): it is " +
                             "left out. Re-export it from a current DCC exporter.");
                return null;
            }
            var names = spec.joints.ConvertAll(j => j.name);
            bool bound = true;
            for (int j = 0; j < matches.Length; j++)
            {
                if (matches[j].Outcome == RecordNames.Outcome.Bound) continue;
                bound = false;
                problems.Add(Unbound($"articulated rig '{spec.name}''s joint '{names[j]}'", matches[j], "the rig is left out"));
            }
            if (!bound) return null;
            var parts = Array.ConvertAll(matches, m => m.Item);

            // Each root's chain poses in its own space, the node its part hangs under; the rig
            // sits on the node those spaces share, or the nearest above them all.
            Transform home = null;
            for (int j = 0; j < parts.Length; j++)
            {
                if (spec.joints[j].parent.HasValue) continue;
                Transform above = parts[j].parent;
                if (above == null)
                {
                    problems.Add($"articulated rig '{spec.name}''s root joint '{names[j]}' is the model's root, which leaves " +
                                 "its chain no space to pose in: it is left out. Group the rig under a node in the DCC.");
                    return null;
                }
                home = home == null ? above : Shared(home, above);
            }
            // A node may hold several rigs (each poses in its roots' spaces): a second run refills
            // the ones it held, in order.
            ArticulatedRig was = null;
            foreach (ArticulatedRig held in home.GetComponents<ArticulatedRig>())
                if (!wired.Contains(held))
                {
                    was = held;
                    break;
                }

            bool fresh = false;
            var joints = new List<ArticulatedJoint>();
            for (int j = 0; j < parts.Length; j++)
            {
                Shape.Joint js = spec.joints[j];
                ArticulatedJoint parent = js.parent.HasValue ? joints[js.parent.Value] : null;
                joints.Add(ctx.Give(parts[j].gameObject, parts[j].GetComponent<ArticulatedJoint>(),
                                    joint => Fill(joint, js, parent, frame), Action, ref fresh));
            }
            var grabs = new List<ArticulatedRig.GrabPart>();
            foreach (Shape.Grab grab in spec.grab)
            {
                int j = grab.joint.Value;
                if (j < 0 || j >= parts.Length)
                {
                    problems.Add($"articulated rig '{spec.name}''s grab part '{grab.node}' rides joint {j}, which the rig does " +
                                 "not have: it is not grabbable. Re-export the rig.");
                    continue;
                }
                var under = new List<Transform>(parts[j].GetComponentsInChildren<Transform>(true));
                RecordNames.Match<Transform> match = RecordNames.Find(under, grab.node, t => t.name, t => t.parent, root);
                if (match.Outcome == RecordNames.Outcome.Bound)
                    grabs.Add(new ArticulatedRig.GrabPart { part = match.Item, joint = joints[j] });
                else
                    problems.Add(Unbound($"articulated rig '{spec.name}''s grab part '{grab.node}' (under '{parts[j].name}')",
                                         match, "it is not grabbable"));
            }
            ArticulatedRig rig = ctx.Give(home.gameObject, was, r =>
            {
                r.joints = new List<ArticulatedJoint>(joints);
                r.grabs = new List<ArticulatedRig.GrabPart>(grabs);
                // The delivery's clips animate the parts: the rig follows them, until a person says otherwise.
                if (was == null) r.followAnimation = true;
            }, Action, ref fresh);
            // One collider a mesh, whichever grab parts hold it (one may lie under another).
            var bares = new List<MeshFilter>();
            foreach (ArticulatedRig.GrabPart grab in grabs)
                foreach (MeshFilter bare in ArticulatedRig.BareMeshes(grab.part))
                    if (!bares.Contains(bare)) bares.Add(bare);
            foreach (MeshFilter bare in bares)
                ctx.Give<MeshCollider>(bare.gameObject, null, collider =>
                {
                    collider.sharedMesh = bare.sharedMesh;
                    collider.convex = true;
                }, "a collider to grab it by", ref changed);
            if (!fresh) return rig;
            changed = true;
            if (rig == null || ctx != null && ctx.DryRun) return rig;
            // From the pose the parts stand at: the file's own.
            foreach (ArticulatedJoint joint in joints) joint.rx = joint.ry = joint.rz = joint.tx = joint.ty = joint.tz = 0f;
            rig.Rebuild();
            rig.ReadPose();
            foreach (ArticulatedJoint joint in joints) ctx.Edited(joint);
            return rig;
        }

        // The nearest node at or above both a and b (both under one model root, so one is).
        static Transform Shared(Transform a, Transform b)
        {
            for (Transform t = a; t != null; t = t.parent)
                if (b == t || b.IsChildOf(t)) return t;
            return a.root;
        }

        static string Unbound(string what, RecordNames.Match<Transform> match, string fallback)
            => RecordNamesLog.Message(what, match.Outcome, match.Candidates, fallback);

        /// <summary>
        /// <paramref name="joint"/> filled from the record's <paramref name="spec"/>, in Unity's
        /// axes: its parent joint, its rest and anchor mirrored, its rotate order, and its
        /// channels with the limits of those that turn or slide the other way in Unity negated
        /// and swapped; every length -- rest, anchor point, a slide's limits -- as the import
        /// scales the file (<paramref name="frame"/>, the default frame when null). Its values
        /// are its pose's, read off the part after.
        /// </summary>
        internal static void Fill(ArticulatedJoint joint, Shape.Joint spec, ArticulatedJoint parent, GltfFrame? frame = null)
        {
            GltfFrame unit = frame ?? GltfFrame.Default;
            joint.parent = parent;
            joint.restPosition = Point(spec.t, unit);
            joint.restRotation = Turn(spec.q, unit);
            joint.anchorPosition = Point(spec.anchor.t, unit);
            joint.anchorRotation = Turn(spec.anchor.q, unit);
            joint.rotateOrder = (ArticulatedJoint.RotateOrder)Array.IndexOf(ArticulationModel.RotateOrders, spec.rotate_order);
            joint.channels.Clear();
            foreach (Shape.Channel c in spec.channels)
            {
                int code = Array.IndexOf(ArticulationModel.ChannelNames, c.channel);
                var axis = (ArticulatedJoint.Axis)code;
                ArticulationModel.MirrorLimits(code, c.min, c.max, out double? lo, out double? hi, unit.Turned);
                double length = code >= 3 ? unit.Length(1.0) : 1.0;  // tx/ty/tz slide a length; rx/ry/rz turn degrees
                lo *= length;
                hi *= length;
                joint.channels.Add(new ArticulatedJoint.Channel
                {
                    axis = axis,
                    hasMin = lo.HasValue,
                    min = lo.HasValue ? (float)lo.Value : 0f,
                    hasMax = hi.HasValue,
                    max = hi.HasValue ? (float)hi.Value : 0f,
                    weight = (float)c.weight.Value,
                });
            }
            joint.MarkChanged();
        }

        /// <summary>A record point (glTF's frame) as <paramref name="frame"/>'s import lands it: mirrored, scaled as the file.</summary>
        internal static Vector3 Point(double[] t, GltfFrame frame)
        {
            double[] p = frame.Point(t);
            return new Vector3((float)frame.Length(p[0]), (float)frame.Length(p[1]), (float)frame.Length(p[2]));
        }

        /// <summary>A record rotation (x, y, z, w) as <paramref name="frame"/>'s import lands it, mirrored.</summary>
        internal static Quaternion Turn(double[] q, GltfFrame frame)
        {
            double[] m = frame.Rotation(q);
            return new Quaternion((float)m[0], (float)m[1], (float)m[2], (float)m[3]);
        }
    }
}
