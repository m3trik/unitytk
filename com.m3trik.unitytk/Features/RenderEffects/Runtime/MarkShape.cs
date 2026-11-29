namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>
    /// The shape a <see cref="Highlight"/>'s mark takes where it marks its part instead of glowing on it
    /// (<see cref="Highlight.halo"/>): <see cref="Auto"/> by the part's size on screen, or the one its author names at any size.
    /// </summary>
    public enum MarkShape
    {
        /// <summary>By the part's size on screen, for each camera: a ring while it is small or mid-size, the outline of its edges once it is large (<see cref="Highlight.OutlineShare"/>).</summary>
        Auto,
        /// <summary>A ring round the part at any size (a nut, a button); where none of it would be in view (round a part filling the view), the outline.</summary>
        Ring,
        /// <summary>The outline of the part's edges at any size (a region: a button panel), the frame's edge over it where it runs past the view.</summary>
        Outline,
    }
}
