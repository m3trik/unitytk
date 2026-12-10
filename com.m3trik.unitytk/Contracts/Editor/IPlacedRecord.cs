using M3trik.Unitytk.Kernel;
using UnityEngine;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// What a feature gives a placed model of its delivery's record, for a model another importer made (a GLB's, a USDZ's):
    /// what its own importer gives an FBX's. Each feature that can provides one, and one action runs them all
    /// (<see cref="PlacedRecords.Attach"/>), so a feature added later takes part with no caller edited.
    /// </summary>
    [TakesAll]
    public interface IPlacedRecord
    {
        /// <summary>The record it reads (<see cref="Core.UnitytkRecords"/>).</summary>
        string Key { get; }

        /// <summary>
        /// Where it runs among the others, lowest first, as Unity orders its callbacks (<c>IOrderedCallback.callbackOrder</c>):
        /// 0 for one whose parts the others place theirs on (the shots' clips, which sounds and effects play from), 1 for
        /// the rest; those of one order run as they are provided.
        /// </summary>
        int Order { get; }

        /// <summary>
        /// Give the placed <paramref name="model"/> what its delivery's record states, and bring what is there up to date;
        /// nothing for a delivery that carries none, and for a model its importer gave it all already.
        /// </summary>
        /// <param name="model">A model placed in a scene or a prefab.</param>
        /// <param name="ctx">The run's context: a dry run lists the changes; null just makes them.</param>
        /// <returns>Whether it changed anything (in a dry run, would change).</returns>
        bool Attach(GameObject model, OpContext ctx = null);
    }
}
