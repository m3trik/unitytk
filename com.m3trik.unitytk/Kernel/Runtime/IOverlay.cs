namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// A component whose object is hung under a part and drawn over it, never the part itself: a cue (an arrow made
    /// under it, a ring) or a helper a build placed there. What measures a part's own shape (its middle, what it holds
    /// as its parts) leaves the object carrying one, and all under it, out (<see cref="SceneBounds.Overlaid"/>), so the
    /// part measures the same in Edit Mode and in Play Mode, whatever a cue has made under it by then.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>HideFlags</c> and tags say how an object is saved or found, not whose shape it is; the
    /// render effects' <c>EffectExempt</c> leaves a branch out of the effects above it, a component of its own. A cue
    /// knows it is one, so it says so by its type, with no component to add or keep in step.
    /// </remarks>
    public interface IOverlay
    {
    }
}
