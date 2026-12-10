using System.Collections.Generic;
using System.Linq;
using M3trik.Unitytk.Models.Tests;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>
    /// A name lower-cased as the format's guide does (<see cref="NameCase"/>), held to pythontk's reference
    /// (<c>str.lower</c>) by its golden cases (<c>ptk.Conformance.cases("name_fold")</c>): every code point its mapping
    /// moves and a sigma beside each kind of code point its context reads; then the clauses spelled out, each case's
    /// expected text what Python's <c>str.lower</c> gives, as JavaScript's <c>toLowerCase</c> does.
    /// </summary>
    public class NameCaseTests
    {
        [Test]
        public void Every_golden_case_lower_cases_as_the_reference_does()
        {
            IDictionary<string, object> doc = Conformance.Cases("name_fold", 3, "{}");
            var cases = ((IList<object>)doc["cases"]).Cast<IDictionary<string, object>>().ToList();
            Assert.That(cases, Is.Not.Empty, "the reference generated no case");
            foreach (var c in cases)
                Assert.That(NameCase.Lower((string)c["input"]), Is.EqualTo((string)c["expected"]),
                            $"{c["name"]}, by the reference's Unicode {doc["unidata_version"]}");
        }

        [TestCase("\u0130.wav", "i\u0307.wav")]
        [TestCase("A\u03A3_1.wav", "a\u03C2_1.wav")]
        [TestCase("A\u03A3.wav", "a\u03C3.wav")]
        [TestCase("A\u03A3", "a\u03C2")]
        [TestCase("\u03A3_1.wav", "\u03C3_1.wav")]
        [TestCase("A\u03A3'x", "a\u03C3'x")]
        [TestCase("A\u0308\u03A3 x", "a\u0308\u03C2 x")]
        [TestCase("A\u03A3\u00AD", "a\u03C2\u00AD")]
        [TestCase("\u212Aey.WAV", "key.wav")]
        [TestCase("\u2126\u212B", "\u03C9\u00E5")]
        [TestCase("\u1E9Ex", "\u00DFx")]
        [TestCase("\uD801\uDC00x", "\uD801\uDC28x")]
        [TestCase("\uD835\uDC00", "\uD835\uDC00")]
        [TestCase(null, "")]
        public void A_name_lower_cases_as_pythons_str_lower(string name, string lower)
            => Assert.That(NameCase.Lower(name), Is.EqualTo(lower));

        // Final_Sigma reads Unicode's Cased (Other_Uppercase and Other_Lowercase too: a Roman numeral, a circled letter, an
        // ordinal indicator) and Case_Ignorable, code point by code point. Each expected text is Python 3.11's str.lower
        // of the name (Unicode 14.0.0), computed once.
        [TestCase("ⅠΣ", "ⅰς")]
        [TestCase("ªΣ", "ªς")]
        [TestCase("ⒶΣ", "ⓐς")]
        [TestCase("AΣⅠ", "aσⅰ")]
        [TestCase("AʰΣ", "aʰς")]
        [TestCase("ʰΣ", "ʰσ")]
        [TestCase("ͅΣ", "ͅσ")]
        [TestCase("ǅΣ", "ǆς")]
        [TestCase("𝐀Σ", "𝐀ς")]
        [TestCase("🄰Σ", "🄰ς")]
        [TestCase("AΣ𝐀", "aσ𝐀")]
        [TestCase("A🏻Σ", "a🏻ς")]
        [TestCase("A.Σ", "a.ς")]
        [TestCase("A’Σ", "a’ς")]
        [TestCase("AΣ:B", "aσ:b")]
        [TestCase("A-Σ", "a-σ")]
        [TestCase("A1Σ", "a1σ")]
        [TestCase("AΣ́b", "aσ́b")]
        public void A_final_sigma_reads_unicodes_cased_and_case_ignorable_as_python_does(string name, string lower)
            => Assert.That(NameCase.Lower(name), Is.EqualTo(lower));

        [Test]
        public void Its_comparer_joins_what_the_fold_joins_and_parts_what_it_parts()
        {
            Assert.That(NameCase.Comparer.Equals("\u0130.wav", "i\u0307.WAV"), Is.True);
            Assert.That(NameCase.Comparer.Equals("\u0130.wav", "i.wav"), Is.False);
            Assert.That(NameCase.Same("o\u03C2", "O\u03A3"), Is.True);
            Assert.That(NameCase.Same("o\u03C3", "o\u03C2"), Is.False, "upper-casing joins them; lower-casing does not");
            Assert.That(NameCase.Comparer.GetHashCode("\u212Aey"), Is.EqualTo(NameCase.Comparer.GetHashCode("KEY")));
        }
    }
}
