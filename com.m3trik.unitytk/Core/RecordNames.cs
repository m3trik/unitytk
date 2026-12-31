using System;
using System.Collections.Generic;
using System.Linq;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// Which node of a model a name a person wrote is: a build sheet's word for an object, and the one rule for a namespace.
    /// Nothing a record points at is found so: an object carries its id (<see cref="RecordIds{T}"/>).
    /// </summary>
    /// <remarks>
    /// The exact name, else the one of its leaf (<see cref="Leaf"/>: an import or a sheet may drop a namespace),
    /// case-sensitive. Nodes that share it are told apart by the path the word gives; a tie is never guessed. Prior art:
    /// Unity's own lookups (<c>Transform.Find</c>) take one whole path and no namespace, so none fits. Engine-free: a node is
    /// any type, read through its name and its parent.
    /// </remarks>
    public static class RecordNames
    {
        /// <summary>What became of one name.</summary>
        public enum Outcome
        {
            /// <summary>Bound to its node.</summary>
            Bound,
            /// <summary>No node of the file is it.</summary>
            Absent,
            /// <summary>Several nodes match it equally: left unbound.</summary>
            Ambiguous,
        }

        /// <summary>A name's node, or why it has none.</summary>
        public readonly struct Match<T>
        {
            internal Match(T item, Outcome outcome)
            {
                Item = item;
                Outcome = outcome;
            }

            /// <summary>The node, where <see cref="Outcome"/> is <see cref="Outcome.Bound"/>.</summary>
            public T Item { get; }

            /// <summary>What became of the name.</summary>
            public Outcome Outcome { get; }
        }

        /// <summary><paramref name="name"/> without its namespace: after the last ':'; "" for null.</summary>
        public static string Leaf(string name) => string.IsNullOrEmpty(name) ? "" : name.Substring(name.LastIndexOf(':') + 1);

        /// <summary>The one node of <paramref name="nodes"/> that <paramref name="path"/> names, or why there is none.</summary>
        /// <param name="nodes">The candidates.</param>
        /// <param name="path">The node's names from the top down, its own last; its own alone where no more is known. Of several
        /// nodes of that name, the one with the most parents named so, from the node up, a namespace aside.</param>
        /// <param name="nameOf">A node's name.</param>
        /// <param name="parentOf">A node's parent, null at the top.</param>
        public static Match<T> Find<T>(IEnumerable<T> nodes, IList<string> path, Func<T, string> nameOf, Func<T, T> parentOf) where T : class
        {
            string name = path.Count > 0 ? path[path.Count - 1] : null;
            if (string.IsNullOrEmpty(name)) return new Match<T>(null, Outcome.Absent);
            List<T> found = nodes.Where(n => nameOf(n) == name).ToList();
            if (found.Count == 0) found = nodes.Where(n => Leaf(nameOf(n)) == Leaf(name)).ToList();
            if (found.Count > 1)
            {
                ILookup<int, T> shared = found.ToLookup(node =>
                {
                    int same = 0;
                    for (T at = node; at != null && same < path.Count && Leaf(nameOf(at)) == Leaf(path[path.Count - 1 - same]); at = parentOf(at)) same++;
                    return same;
                });
                found = shared[shared.Max(s => s.Key)].ToList();
            }
            return found.Count == 1 ? new Match<T>(found[0], Outcome.Bound)
                                    : new Match<T>(null, found.Count == 0 ? Outcome.Absent : Outcome.Ambiguous);
        }
    }
}
