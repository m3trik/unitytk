using M3trik.Unitytk.Core;
using NUnit.Framework;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary><see cref="Counted"/>: a count in product copy, its noun singular for one alone.</summary>
    public class CountedTests
    {
        // scripts-a6's review of the demo (2026-11-28): "0 warning(s)", "Build builds 31 row(s)", "1 row(s) with edits".
        [Test]
        public void A_count_reads_as_English_its_noun_singular_for_one_alone()
        {
            Assert.That(Counted.Of(1, "row"), Is.EqualTo("1 row"));
            Assert.That(Counted.Of(0, "warning"), Is.EqualTo("0 warnings"));
            Assert.That(Counted.Of(31, "row"), Is.EqualTo("31 rows"));
            Assert.That(Counted.Of(2, "light probe"), Is.EqualTo("2 light probes"), "the last word takes the plural");
            Assert.That(Counted.Of(2, "vertex", "vertices"), Is.EqualTo("2 vertices"), "an irregular plural given");
        }

        // pythontk's StrUtils.counted took English's regular plurals (2026-11-30: "11 meshs"); the twin says them alike.
        [TestCase("mesh", "meshes"), TestCase("match", "matches"), TestCase("box", "boxes"), TestCase("class", "classes"),
         TestCase("buzz", "buzzes"), TestCase("entry", "entries"), TestCase("key", "keys"), TestCase("map", "maps"),
         TestCase("y", "ys"), TestCase("FBX", "FBXs")]
        public void A_count_takes_the_regular_plurals_english_spells(string noun, string plural)
        {
            Assert.That(Counted.Of(2, noun), Is.EqualTo("2 " + plural));
        }
    }
}
