namespace M3trik.Unitytk.RenderEffects
{
    /// <summary>What a take changes of a node or a material, as a delivery's <c>render_effects</c> record names it.</summary>
    public enum EffectChannel
    {
        /// <summary>Whether a node and everything under it is there: at 0.5 and above it is.</summary>
        Visibility,
        /// <summary>The opacity of everything under a node (<see cref="Fade.alpha"/>).</summary>
        Opacity,
        /// <summary>A glow over everything under a node (<see cref="Highlight.intensity"/>).</summary>
        Highlight,
        /// <summary>The weight of a material's emission (<see cref="EmissionTrack.weight"/>).</summary>
        Emission,
        /// <summary>The red of its tint (<see cref="EmissionTrack.tint"/>).</summary>
        TintRed,
        /// <summary>The green of its tint.</summary>
        TintGreen,
        /// <summary>The blue of its tint.</summary>
        TintBlue,
    }
}
