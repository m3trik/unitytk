namespace M3trik.Unitytk.Kits.Tasks
{
    /// <summary>When a Teleport row brings the user to its viewpoint (<see cref="TaskSettings.teleportWhen"/>).</summary>
    public enum TeleportWhen
    {
        /// <summary>As its step starts (or, written after the step's Next, as that is chosen).</summary>
        Start = 0,
        /// <summary>As its step ends: after its Next where the step has one, else once the step is done and heard.</summary>
        End = 1,
    }
}
