using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// The string user properties a USD text layer (<c>.usda</c>) states on its prims, read off the text: what
    /// <see cref="DeliveryFile"/> reads a package's records by. It follows the layer's nesting (a prim's braces,
    /// its metadata's parentheses) and its strings, and reads no other value: composition, variants and every
    /// other property are OpenUSD's.
    /// </summary>
    /// <remarks>
    /// Prior art: OpenUSD reads a layer whole and is no part of a Unity project or a player; the text form's
    /// grammar (its four quotings and their escapes) is OpenUSD's own (<c>Sdf</c>'s text file format).
    /// </remarks>
    internal static class UsdaText
    {
        /// <summary>The namespace USD's exporters put a node's own properties in.</summary>
        const string Namespace = "userProperties:";

        /// <summary>One string property of a prim.</summary>
        internal struct Property
        {
            /// <summary>The prim's name; its path through its parent where it is not at the root.</summary>
            public string prim;
            /// <summary>Whether the prim is at the layer's root, or a child of its default prim.</summary>
            public bool rootLevel;
            /// <summary>The property's name, its namespace aside.</summary>
            public string name;
            /// <summary>Its value.</summary>
            public string text;
        }

        /// <summary>The string user properties of every prim of <paramref name="layer"/>, in the order it states them.</summary>
        /// <exception cref="FormatException">A string that never ends.</exception>
        internal static List<Property> UserProperties(string layer)
        {
            var found = new List<Property>();
            var prims = new List<string>();  // the prims open now, outermost first; null for a brace that opens none
            string defaultPrim = null, pending = null, word = null;
            bool naming = false, assigned = false;  // after def, over or class; after a name and its '='
            int metadata = 0;                       // parentheses open: a prim's or the layer's metadata, a tuple
            int i = 0;
            while (i < layer.Length)
            {
                char c = layer[i];
                if (c == '#')
                {
                    while (i < layer.Length && layer[i] != '\n') i++;
                }
                else if (c == '@')
                {
                    i = AfterAsset(layer, i);
                }
                else if (c == '"' || c == '\'')
                {
                    string text = String(layer, ref i);
                    if (metadata > 0)
                    {
                        if (assigned && word == "defaultPrim" && prims.Count == 0) defaultPrim = text;
                    }
                    else if (naming)
                    {
                        pending = text;
                    }
                    else if (assigned && word != null && word.StartsWith(Namespace, StringComparison.Ordinal) && Last(prims) is string prim)
                    {
                        string parent = prims.Count > 1 ? prims[prims.Count - 2] : null;
                        bool root = prims.Count == 1 || (prims.Count == 2 && parent != null && parent == defaultPrim);
                        found.Add(new Property
                        {
                            prim = root ? prim : parent + "|" + prim,
                            rootLevel = root,
                            name = word.Substring(Namespace.Length),
                            text = text,
                        });
                    }
                    naming = assigned = false;
                    word = null;
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < layer.Length && (char.IsLetterOrDigit(layer[i]) || layer[i] == '_' || layer[i] == ':')) i++;
                    word = layer.Substring(start, i - start);
                    assigned = false;
                    if (metadata == 0 && (word == "def" || word == "over" || word == "class")) naming = true;
                }
                else
                {
                    i++;
                    if (c == '(') metadata++;
                    else if (c == ')') metadata--;
                    else if (c == '=') assigned = word != null;
                    else if (c == '{' && metadata == 0)
                    {
                        prims.Add(pending);
                        pending = null;
                    }
                    else if (c == '}' && metadata == 0 && prims.Count > 0) prims.RemoveAt(prims.Count - 1);
                    else if (c == '\n' || !char.IsWhiteSpace(c)) assigned = assigned && c == '\n' && metadata > 0;
                }
            }
            return found;
        }

        static string Last(List<string> of) => of.Count > 0 ? of[of.Count - 1] : null;

        // Past an asset path: @...@, or @@@...@@@ where the path holds an @.
        static int AfterAsset(string layer, int i)
        {
            string quote = string.CompareOrdinal(layer, i, "@@@", 0, 3) == 0 ? "@@@" : "@";
            int end = layer.IndexOf(quote, i + quote.Length, StringComparison.Ordinal);
            if (end < 0) throw new FormatException("a USD text layer with an asset path that never ends");
            return end + quote.Length;
        }

        // The string at i (moved past it), in one of the text form's four quotings, its escapes read.
        static string String(string layer, ref int i)
        {
            char quote = layer[i];
            bool triple = i + 2 < layer.Length && layer[i + 1] == quote && layer[i + 2] == quote;
            i += triple ? 3 : 1;
            var text = new StringBuilder();
            while (i < layer.Length)
            {
                char c = layer[i];
                if (c == quote && (!triple || (i + 2 < layer.Length && layer[i + 1] == quote && layer[i + 2] == quote)))
                {
                    i += triple ? 3 : 1;
                    return text.ToString();
                }
                i++;
                if (c != '\\' || i >= layer.Length)
                {
                    text.Append(c);
                    continue;
                }
                c = layer[i++];
                switch (c)
                {
                    case 'n': text.Append('\n'); break;
                    case 'r': text.Append('\r'); break;
                    case 't': text.Append('\t'); break;
                    case 'a': text.Append('\a'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    case 'v': text.Append('\v'); break;
                    case 'x':
                        int digits = 0;
                        while (digits < 2 && i + digits < layer.Length && Uri.IsHexDigit(layer[i + digits])) digits++;
                        if (digits > 0) text.Append((char)int.Parse(layer.Substring(i, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += digits;
                        break;
                    default:
                        text.Append(c);  // a quote, a backslash, or a character that stands for itself
                        break;
                }
            }
            throw new FormatException("a USD text layer with a string that never ends");
        }
    }
}
