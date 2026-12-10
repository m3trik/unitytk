using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A name lower-cased as the delivery format's guide lower-cases one wherever it matches names ignoring case (a
    /// take's, a file's): as Python's <c>str.lower</c> and JavaScript's <c>toLowerCase</c> do, by Unicode's full lower-case mapping.
    /// </summary>
    /// <remarks>
    /// <para>Each character is lower-cased by Unicode's own table, held here, never the runtime's
    /// (<see cref="string.ToLowerInvariant"/>), which is its Unicode version's: Unity's left the Kelvin sign (U+212A) as
    /// it is (measured, 6000.3), where Python makes it a 'k'. Two mappings read more than the character, kept as Python
    /// keeps them: a capital I with a dot above (U+0130) is "i" and a combining dot above (U+0307),
    /// and a capital sigma that ends a word (Unicode's <c>Final_Sigma</c> context) is the final sigma (U+03C2). That
    /// context is read by code point, as Python reads a string, with Unicode's <c>Cased</c> and <c>Case_Ignorable</c>
    /// properties: the letter categories and the word-break marks below, and the letters <c>Other_Lowercase</c> and
    /// <c>Other_Uppercase</c> add, from PropList 14.0.0 (Python 3.11's <c>unicodedata.unidata_version</c>; every one a
    /// later version adds is a modifier letter, case-ignorable already, so it changes no sigma).</para>
    /// <para>Prior art: <see cref="StringComparer.OrdinalIgnoreCase"/> compares by upper-casing, which parts names
    /// the guide's fold joins (the Kelvin sign and 'k') and joins names it parts (the two lower-case sigmas); no
    /// culture's <see cref="TextInfo.ToLower(string)"/> reads a context.</para>
    /// </remarks>
    public static class NameCase
    {
        // Word_Break MidLetter, MidNumLet and Single_Quote: case-ignorable, with the categories in CaseIgnorable.
        const string Mid = "'.:··՟״‘’․‧︓﹒﹕＇．：";

        // Other_Lowercase and Other_Uppercase (PropList 14.0.0), first and last code point of each run: cased, of no
        // cased letter's category (a Roman numeral, a circled letter, an ordinal indicator, a modifier letter).
        static readonly int[] OtherCased =
        {
            0x00AA, 0x00AA, 0x00BA, 0x00BA, 0x02B0, 0x02B8, 0x02C0, 0x02C1, 0x02E0, 0x02E4, 0x0345, 0x0345,
            0x037A, 0x037A, 0x1D2C, 0x1D6A, 0x1D78, 0x1D78, 0x1D9B, 0x1DBF, 0x2071, 0x2071, 0x207F, 0x207F,
            0x2090, 0x209C, 0x2160, 0x217F, 0x24B6, 0x24E9, 0x2C7C, 0x2C7D, 0xA69C, 0xA69D, 0xA770, 0xA770,
            0xA7F8, 0xA7F9, 0xAB5C, 0xAB5F, 0x10780, 0x10780, 0x10783, 0x10785, 0x10787, 0x107B0, 0x107B2, 0x107BA,
            0x1F130, 0x1F149, 0x1F150, 0x1F169, 0x1F170, 0x1F189,
        };

        /// <summary>Two names compared as the guide compares them ignoring case: equal once lower-cased (<see cref="Lower"/>).</summary>
        public static readonly IEqualityComparer<string> Comparer = new Folded();

        // Every one-character lower-case mapping (UnicodeData 14.0.0, as Python 3.11's str.lower reads it), a run of code
        // points to each four: first, last, step (1, or 2 where capitals and small letters alternate) and what is added.
        static readonly int[] LowerRuns =
        {
            0x0041, 0x005A, 1, 32, 0x00C0, 0x00D6, 1, 32, 0x00D8, 0x00DE, 1, 32, 0x0100, 0x012E, 2, 1,
            0x0132, 0x0136, 2, 1, 0x0139, 0x0147, 2, 1, 0x014A, 0x0176, 2, 1, 0x0178, 0x0178, 1, -121,
            0x0179, 0x017D, 2, 1, 0x0181, 0x0181, 1, 210, 0x0182, 0x0184, 2, 1, 0x0186, 0x0186, 1, 206,
            0x0187, 0x0187, 1, 1, 0x0189, 0x018A, 1, 205, 0x018B, 0x018B, 1, 1, 0x018E, 0x018E, 1, 79,
            0x018F, 0x018F, 1, 202, 0x0190, 0x0190, 1, 203, 0x0191, 0x0191, 1, 1, 0x0193, 0x0193, 1, 205,
            0x0194, 0x0194, 1, 207, 0x0196, 0x0196, 1, 211, 0x0197, 0x0197, 1, 209, 0x0198, 0x0198, 1, 1,
            0x019C, 0x019C, 1, 211, 0x019D, 0x019D, 1, 213, 0x019F, 0x019F, 1, 214, 0x01A0, 0x01A4, 2, 1,
            0x01A6, 0x01A6, 1, 218, 0x01A7, 0x01A7, 1, 1, 0x01A9, 0x01A9, 1, 218, 0x01AC, 0x01AC, 1, 1,
            0x01AE, 0x01AE, 1, 218, 0x01AF, 0x01AF, 1, 1, 0x01B1, 0x01B2, 1, 217, 0x01B3, 0x01B5, 2, 1,
            0x01B7, 0x01B7, 1, 219, 0x01B8, 0x01B8, 1, 1, 0x01BC, 0x01BC, 1, 1, 0x01C4, 0x01C4, 1, 2,
            0x01C5, 0x01C5, 1, 1, 0x01C7, 0x01C7, 1, 2, 0x01C8, 0x01C8, 1, 1, 0x01CA, 0x01CA, 1, 2,
            0x01CB, 0x01DB, 2, 1, 0x01DE, 0x01EE, 2, 1, 0x01F1, 0x01F1, 1, 2, 0x01F2, 0x01F4, 2, 1,
            0x01F6, 0x01F6, 1, -97, 0x01F7, 0x01F7, 1, -56, 0x01F8, 0x021E, 2, 1, 0x0220, 0x0220, 1, -130,
            0x0222, 0x0232, 2, 1, 0x023A, 0x023A, 1, 10795, 0x023B, 0x023B, 1, 1, 0x023D, 0x023D, 1, -163,
            0x023E, 0x023E, 1, 10792, 0x0241, 0x0241, 1, 1, 0x0243, 0x0243, 1, -195, 0x0244, 0x0244, 1, 69,
            0x0245, 0x0245, 1, 71, 0x0246, 0x024E, 2, 1, 0x0370, 0x0372, 2, 1, 0x0376, 0x0376, 1, 1,
            0x037F, 0x037F, 1, 116, 0x0386, 0x0386, 1, 38, 0x0388, 0x038A, 1, 37, 0x038C, 0x038C, 1, 64,
            0x038E, 0x038F, 1, 63, 0x0391, 0x03A1, 1, 32, 0x03A3, 0x03AB, 1, 32, 0x03CF, 0x03CF, 1, 8,
            0x03D8, 0x03EE, 2, 1, 0x03F4, 0x03F4, 1, -60, 0x03F7, 0x03F7, 1, 1, 0x03F9, 0x03F9, 1, -7,
            0x03FA, 0x03FA, 1, 1, 0x03FD, 0x03FF, 1, -130, 0x0400, 0x040F, 1, 80, 0x0410, 0x042F, 1, 32,
            0x0460, 0x0480, 2, 1, 0x048A, 0x04BE, 2, 1, 0x04C0, 0x04C0, 1, 15, 0x04C1, 0x04CD, 2, 1,
            0x04D0, 0x052E, 2, 1, 0x0531, 0x0556, 1, 48, 0x10A0, 0x10C5, 1, 7264, 0x10C7, 0x10C7, 1, 7264,
            0x10CD, 0x10CD, 1, 7264, 0x13A0, 0x13EF, 1, 38864, 0x13F0, 0x13F5, 1, 8, 0x1C90, 0x1CBA, 1, -3008,
            0x1CBD, 0x1CBF, 1, -3008, 0x1E00, 0x1E94, 2, 1, 0x1E9E, 0x1E9E, 1, -7615, 0x1EA0, 0x1EFE, 2, 1,
            0x1F08, 0x1F0F, 1, -8, 0x1F18, 0x1F1D, 1, -8, 0x1F28, 0x1F2F, 1, -8, 0x1F38, 0x1F3F, 1, -8,
            0x1F48, 0x1F4D, 1, -8, 0x1F59, 0x1F5F, 2, -8, 0x1F68, 0x1F6F, 1, -8, 0x1F88, 0x1F8F, 1, -8,
            0x1F98, 0x1F9F, 1, -8, 0x1FA8, 0x1FAF, 1, -8, 0x1FB8, 0x1FB9, 1, -8, 0x1FBA, 0x1FBB, 1, -74,
            0x1FBC, 0x1FBC, 1, -9, 0x1FC8, 0x1FCB, 1, -86, 0x1FCC, 0x1FCC, 1, -9, 0x1FD8, 0x1FD9, 1, -8,
            0x1FDA, 0x1FDB, 1, -100, 0x1FE8, 0x1FE9, 1, -8, 0x1FEA, 0x1FEB, 1, -112, 0x1FEC, 0x1FEC, 1, -7,
            0x1FF8, 0x1FF9, 1, -128, 0x1FFA, 0x1FFB, 1, -126, 0x1FFC, 0x1FFC, 1, -9, 0x2126, 0x2126, 1, -7517,
            0x212A, 0x212A, 1, -8383, 0x212B, 0x212B, 1, -8262, 0x2132, 0x2132, 1, 28, 0x2160, 0x216F, 1, 16,
            0x2183, 0x2183, 1, 1, 0x24B6, 0x24CF, 1, 26, 0x2C00, 0x2C2F, 1, 48, 0x2C60, 0x2C60, 1, 1,
            0x2C62, 0x2C62, 1, -10743, 0x2C63, 0x2C63, 1, -3814, 0x2C64, 0x2C64, 1, -10727, 0x2C67, 0x2C6B, 2, 1,
            0x2C6D, 0x2C6D, 1, -10780, 0x2C6E, 0x2C6E, 1, -10749, 0x2C6F, 0x2C6F, 1, -10783, 0x2C70, 0x2C70, 1, -10782,
            0x2C72, 0x2C72, 1, 1, 0x2C75, 0x2C75, 1, 1, 0x2C7E, 0x2C7F, 1, -10815, 0x2C80, 0x2CE2, 2, 1,
            0x2CEB, 0x2CED, 2, 1, 0x2CF2, 0x2CF2, 1, 1, 0xA640, 0xA66C, 2, 1, 0xA680, 0xA69A, 2, 1,
            0xA722, 0xA72E, 2, 1, 0xA732, 0xA76E, 2, 1, 0xA779, 0xA77B, 2, 1, 0xA77D, 0xA77D, 1, -35332,
            0xA77E, 0xA786, 2, 1, 0xA78B, 0xA78B, 1, 1, 0xA78D, 0xA78D, 1, -42280, 0xA790, 0xA792, 2, 1,
            0xA796, 0xA7A8, 2, 1, 0xA7AA, 0xA7AA, 1, -42308, 0xA7AB, 0xA7AB, 1, -42319, 0xA7AC, 0xA7AC, 1, -42315,
            0xA7AD, 0xA7AD, 1, -42305, 0xA7AE, 0xA7AE, 1, -42308, 0xA7B0, 0xA7B0, 1, -42258, 0xA7B1, 0xA7B1, 1, -42282,
            0xA7B2, 0xA7B2, 1, -42261, 0xA7B3, 0xA7B3, 1, 928, 0xA7B4, 0xA7C2, 2, 1, 0xA7C4, 0xA7C4, 1, -48,
            0xA7C5, 0xA7C5, 1, -42307, 0xA7C6, 0xA7C6, 1, -35384, 0xA7C7, 0xA7C9, 2, 1, 0xA7D0, 0xA7D0, 1, 1,
            0xA7D6, 0xA7D8, 2, 1, 0xA7F5, 0xA7F5, 1, 1, 0xFF21, 0xFF3A, 1, 32, 0x10400, 0x10427, 1, 40,
            0x104B0, 0x104D3, 1, 40, 0x10570, 0x1057A, 1, 39, 0x1057C, 0x1058A, 1, 39, 0x1058C, 0x10592, 1, 39,
            0x10594, 0x10595, 1, 39, 0x10C80, 0x10CB2, 1, 64, 0x118A0, 0x118BF, 1, 32, 0x16E40, 0x16E5F, 1, 32,
            0x1E900, 0x1E921, 1, 34,
        };

        /// <summary><paramref name="name"/> lower-cased as Python's <c>str.lower</c> does; "" for null.</summary>
        /// <param name="name">A name.</param>
        public static string Lower(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var built = new StringBuilder(name.Length + 1);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == 'İ') built.Append("i̇");
                else if (c == 'Σ') built.Append(EndsWord(name, i) ? 'ς' : 'σ');
                else if (char.IsSurrogatePair(name, i)) built.Append(char.ConvertFromUtf32(LowerOf(char.ConvertToUtf32(c, name[++i]))));
                else built.Append((char)LowerOf(c));
            }
            return built.ToString();
        }

        // A code point's one-character lower case (every character but U+0130 has one, itself where it has no other).
        static int LowerOf(int code)
        {
            int low = 0, high = LowerRuns.Length / 4 - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (LowerRuns[mid * 4] > code) high = mid - 1;
                else low = mid + 1;
            }
            int at = high * 4;
            return at >= 0 && code <= LowerRuns[at + 1] && (code - LowerRuns[at]) % LowerRuns[at + 2] == 0 ? code + LowerRuns[at + 3] : code;
        }

        /// <summary>Whether <paramref name="a"/> and <paramref name="b"/> are one name to the guide, ignoring case.</summary>
        /// <param name="a">A name.</param>
        /// <param name="b">Another.</param>
        public static bool Same(string a, string b) => string.Equals(Lower(a), Lower(b), StringComparison.Ordinal);

        // Unicode's Final_Sigma, code point by code point: a cased letter before, case-ignorables aside, and none after.
        static bool EndsWord(string text, int at)
        {
            int j = at;
            do
            {
                if (j == 0) return false;
                j -= j >= 2 && char.IsSurrogatePair(text[j - 2], text[j - 1]) ? 2 : 1;
            }
            while (CaseIgnorable(text, j));
            if (!Cased(text, j)) return false;
            for (j = at + 1; j < text.Length && CaseIgnorable(text, j); j += char.IsSurrogatePair(text, j) ? 2 : 1) { }
            return j == text.Length || !Cased(text, j);
        }

        static bool Cased(string text, int at)
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(text, at))
            {
                case UnicodeCategory.UppercaseLetter:
                case UnicodeCategory.LowercaseLetter:
                case UnicodeCategory.TitlecaseLetter:
                    return true;
                default:
                    int code = char.IsSurrogatePair(text, at) ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];
                    for (int i = 0; i < OtherCased.Length && OtherCased[i] <= code; i += 2)
                        if (code <= OtherCased[i + 1]) return true;
                    return false;
            }
        }

        static bool CaseIgnorable(string text, int at)
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(text, at))
            {
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.Format:
                case UnicodeCategory.ModifierLetter:
                case UnicodeCategory.ModifierSymbol:
                    return true;
                default:
                    return Mid.IndexOf(text[at]) >= 0;
            }
        }

        sealed class Folded : IEqualityComparer<string>
        {
            public bool Equals(string a, string b) => Same(a, b);

            public int GetHashCode(string name) => StringComparer.Ordinal.GetHashCode(Lower(name));
        }
    }
}
