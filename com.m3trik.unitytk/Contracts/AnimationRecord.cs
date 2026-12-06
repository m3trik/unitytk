// ----------------------------------------------------------------------------
// The animation record's reader policy, the hand-written half of the partial class
// whose declared shape m3trik/scripts/sync_scene_records.py generates beside it
// (AnimationRecord.g.cs, from pythontk's SceneRecords). In the contracts: the Shots
// importer writes its shots, and every feature that plays something in time with a
// take joins its clips by it. The global name is kept: project scripts call it.
// ----------------------------------------------------------------------------

/// <summary>
/// The <c>animation</c> record: its generated shape (<c>AnimationRecord.g.cs</c>) and its one reading. Which clip
/// plays which of its takes is <see cref="M3trik.Unitytk.Contracts.TakeSpan"/>'s.
/// </summary>
public static partial class AnimationRecord
{
    /// <summary>
    /// The record <paramref name="json"/> holds, read the one way a record is read
    /// (<see cref="UnitytkRecords.Read{T}"/>: its generated shape, at <see cref="CurrentVersion"/> alone); null when
    /// <paramref name="json"/> is empty or the record is refused, with why in <paramref name="refusal"/>.
    /// </summary>
    /// <param name="json">The record's text.</param>
    /// <param name="where">The file, for the refusal.</param>
    /// <param name="refusal">Why it is not read; null where it is, or there is none.</param>
    public static Shape.Payload Read(string json, string where, out string refusal)
        => UnitytkRecords.Read(UnitytkRecords.Animation, json, CurrentVersion, Shape.Payload.Read, where, out refusal);
}
