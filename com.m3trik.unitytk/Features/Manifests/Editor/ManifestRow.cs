namespace M3trik.Unitytk.Manifests
{
    /// <summary>One row a block's row is built as (<see cref="IManifestBlock.Expand"/>): the step it is in, the row, and where it stands there.</summary>
    public readonly struct ManifestRow
    {
        /// <summary>Where a row stands among its step's rows.</summary>
        public enum At
        {
            /// <summary>Where its row is (a row of its own step), or after the step's own rows and before what it ends with (another step's).</summary>
            Here = 0,
            /// <summary>Before the step's other rows: what its step starts with (a teleport, a span that ends as it starts).</summary>
            Start = 1,
            /// <summary>After them: what its step ends with.</summary>
            End = 2,
        }

        /// <summary>The ID of the step it is in.</summary>
        public readonly string step;
        /// <summary>The row.</summary>
        public readonly SheetPlan.Shape.PlanAction action;
        /// <summary>Where it stands there.</summary>
        public readonly At at;

        /// <summary>A row in step <paramref name="step"/>, standing <paramref name="at"/>.</summary>
        /// <param name="step">The step's ID.</param>
        /// <param name="action">The row.</param>
        /// <param name="at">Where it stands among the step's rows.</param>
        public ManifestRow(string step, SheetPlan.Shape.PlanAction action, At at = At.Here)
        {
            this.step = step;
            this.action = action;
            this.at = at;
        }
    }
}
