namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A count as English says it in product copy: "1 row", "31 rows", never "1 row(s)". pythontk's
    /// <c>StrUtils.counted</c> says it the same way.
    /// </summary>
    public static class Counted
    {
        /// <summary>
        /// <paramref name="n"/> and <paramref name="noun"/>: the noun as given for one alone, its plural otherwise, by
        /// English's regular rules (-s, -x, -z, -ch, -sh take "es"; a consonant and y, "ies"; the rest "s"), or
        /// <paramref name="plural"/> where the word is irregular. The rules read a lowercase ending: an uppercase noun
        /// is an acronym and takes "s" ("FBXs").
        /// </summary>
        /// <param name="n">The count.</param>
        /// <param name="noun">The singular ("row", "light probe": its last word takes the plural).</param>
        /// <param name="plural">The plural, where the rules miss it ("vertices").</param>
        /// <returns>"1 row", "0 warnings", "2 meshes", "3 entries".</returns>
        public static string Of(int n, string noun, string plural = null) =>
            $"{n} {(n == 1 ? noun : plural ?? Plural(noun))}";

        static string Plural(string noun)
        {
            bool Ends(string tail) => noun.EndsWith(tail, System.StringComparison.Ordinal);
            if (Ends("s") || Ends("x") || Ends("z") || Ends("ch") || Ends("sh"))
                return noun + "es";
            if (noun.Length > 1 && noun.EndsWith("y") && "aeiou".IndexOf(noun[noun.Length - 2]) < 0)
                return noun.Substring(0, noun.Length - 1) + "ies";
            return noun + "s";
        }
    }
}
