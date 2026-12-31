using System;
using System.Collections.Generic;
using System.Linq;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// The objects of a model by the ids they carry: what a record of its delivery points at (its <c>name_id</c> beside
    /// <c>name</c>). A name in a record is a label, for a message; no reader looks for it.
    /// </summary>
    /// <remarks>
    /// Several objects may carry one id: an instance's places, a copy made since. What a record describes (a lit object, a
    /// shadow's plane, a LOD group's node, a rig by its first joint, an effect's node) is each of them; what its entry points
    /// at beside that is the nearest. Prior art: pythontk's <c>RecordIds.find</c> is the reference, the WebXR viewer's
    /// <c>nodesOf</c> its other port, and this one is held to it by its golden cases
    /// (<c>ptk.Conformance.cases("record_ids")</c>). Unity's own ids (<c>GlobalObjectId</c>, a file ID) are an importer's,
    /// never the file's.
    /// </remarks>
    /// <typeparam name="T">An object of the model: any type, so the rule is engine-free.</typeparam>
    public sealed class RecordIds<T> where T : class
    {
        readonly ILookup<string, T> _held;
        readonly Func<T, T> _parentOf;

        /// <summary>Those of <paramref name="objects"/>, each with the id it carries.</summary>
        /// <param name="objects">The objects; one with no id is found by none.</param>
        /// <param name="parentOf">An object's parent, null at the top.</param>
        public RecordIds(IEnumerable<(T node, string id)> objects, Func<T, T> parentOf)
        {
            _held = objects.ToLookup(o => o.id ?? "", o => o.node, StringComparer.Ordinal);
            _parentOf = parentOf;
        }

        /// <summary>The objects <paramref name="id"/> is: each that carries it, none where none does.</summary>
        /// <param name="id">The id an entry states.</param>
        /// <param name="beside">The entry's own object, for what it points at beside that one: of several the nearest, whose
        /// line up the tree meets that object's the lowest; none where that leaves several.</param>
        public List<T> Find(string id, T beside = null)
        {
            List<T> found = string.IsNullOrEmpty(id) ? new List<T>() : _held[id].ToList();
            if (beside == null || found.Count < 2) return found;
            List<T> own = Line(beside);
            ILookup<int, T> far = found.ToLookup(node =>
            {
                int met = own.FindIndex(Line(node).Contains);
                return met < 0 ? own.Count : met;
            });
            List<T> near = far[far.Min(f => f.Key)].ToList();
            return near.Count == 1 ? near : new List<T>();
        }

        // An object and each above it, nearest first.
        List<T> Line(T node)
        {
            var line = new List<T>();
            for (; node != null; node = _parentOf(node)) line.Add(node);
            return line;
        }
    }
}
