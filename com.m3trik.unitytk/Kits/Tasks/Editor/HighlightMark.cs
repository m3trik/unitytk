namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>How a Highlight row marks its object (<see cref="TaskSettings.mark"/>).</summary>
    public enum HighlightMark
    {
        /// <summary>The object itself glows, over its whole surface: what most things want.</summary>
        Full = 0,
        /// <summary>A ring of glow round it, the object left clear: a small part that a glow alone would not show (a nut, a button, a tool as it is introduced).</summary>
        Ring = 1,
        /// <summary>An outline along its edges, the object left clear: a region pointed out, not a thing to act on (a control panel).</summary>
        Border = 2,
    }
}
