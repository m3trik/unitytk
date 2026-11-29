namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A count as English says it in product copy: "1 row", "31 rows", never "1 row(s)". pythontk's
    /// <c>StrUtils.counted</c> says it the same way.
    /// </summary>
    public static class Counted
    {
        /// <summary>
        /// <paramref name="n"/> and <paramref name="noun"/>: the noun as given for one alone, its plural otherwise
        /// (<paramref name="noun"/> and an "s", or <paramref name="plural"/> where the word is irregular).
        /// </summary>
        /// <param name="n">The count.</param>
        /// <param name="noun">The singular ("row", "light probe": its last word takes the plural).</param>
        /// <param name="plural">The plural, where it is not <paramref name="noun"/> and an "s".</param>
        /// <returns>"1 row", "0 warnings", "2 matches".</returns>
        public static string Of(int n, string noun, string plural = null) => $"{n} {(n == 1 ? noun : plural ?? noun + "s")}";
    }
}
