using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace M3trik.Unitytk.Core
{
    /// <summary>
    /// A tooltip's text, built one way everywhere: a title, what it does, short label-and-value rows (what it takes, its
    /// value now), notes, and last what a click does. The parts and the colours of pythontk's <c>TooltipFormat.fmt</c>,
    /// which the producers' panels use, so a tooltip reads alike in every tool. An empty part is left out, so a caller passes
    /// values as it has them.
    /// </summary>
    /// <remarks>
    /// Rendered as the rich text the editor's tooltips draw (measured on Unity 6000.3: the tooltip view turns rich text on, so
    /// <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;color&gt;</c> and <c>&lt;size&gt;</c> render and the tooltip sizes to the
    /// text without them). No tables or margins: a row is one line, its label muted; a blank line parts the parts. A value is
    /// written as given, so a caller colours a term with <see cref="Hl"/>; a tag-like run in a value (a sheet's words) renders
    /// as a tag where it is one Unity reads.
    /// </remarks>
    public sealed class TooltipFormat
    {
        /// <summary>The title's colour: off-white with a cool tint (pythontk's).</summary>
        public const string Title = "#cfe6f5";

        /// <summary>The accent: a term, a value worth seeing first (pythontk's).</summary>
        public const string Accent = "#6fb5d6";

        /// <summary>What reads second: a row's label, the hint, where a value comes from (pythontk's).</summary>
        public const string Muted = "#9a9a9a";

        /// <summary>A note's colour: warm and quiet, a caveat (pythontk's).</summary>
        public const string NoteColor = "#bda36a";

        readonly string _title;
        readonly List<string> _body = new List<string>();
        readonly List<string> _rows = new List<string>();
        readonly List<string> _notes = new List<string>();
        string _hint = "";

        TooltipFormat(string title) => _title = Clean(title);

        /// <summary>A tooltip headed by <paramref name="title"/> (empty: none).</summary>
        /// <param name="title">Its first line: what it is about, bold in <see cref="Title"/>.</param>
        public static TooltipFormat Of(string title = "") => new TooltipFormat(title);

        /// <summary>What it does, in a sentence or two: under the title. Called again, it adds a line.</summary>
        /// <param name="body">The words; empty adds nothing.</param>
        public TooltipFormat Says(string body)
        {
            if (Clean(body).Length > 0) _body.Add(Clean(body));
            return this;
        }

        /// <summary>One short fact, its label muted (what it takes, its value now and where that comes from).</summary>
        /// <param name="label">What the fact is.</param>
        /// <param name="value">The fact, as given (<see cref="Hl"/> colours a term in it); empty leaves the row out.</param>
        public TooltipFormat Row(string label, string value)
        {
            if (Clean(label).Length > 0 && Clean(value).Length > 0) _rows.Add($"{Hl(Clean(label) + ":", Muted)} {Clean(value)}");
            return this;
        }

        /// <summary>A caveat or a state worth knowing, after the rows, in italic <see cref="NoteColor"/>.</summary>
        /// <param name="note">The words; empty adds nothing.</param>
        public TooltipFormat Note(string note)
        {
            if (Clean(note).Length > 0) _notes.Add($"<i>{Hl(Clean(note), NoteColor)}</i>");
            return this;
        }

        /// <summary>What a click (or a key) does here: the last line, muted.</summary>
        /// <param name="hint">The words; empty: none.</param>
        public TooltipFormat Hint(string hint)
        {
            _hint = Clean(hint);
            return this;
        }

        /// <summary>The tooltip's text: its parts in order, a blank line between them.</summary>
        public override string ToString()
        {
            var parts = new List<string>();
            var head = new List<string>();
            if (_title.Length > 0) head.Add($"<b>{Hl(_title, Title)}</b>");
            head.AddRange(_body);
            if (head.Count > 0) parts.Add(string.Join("\n", head));
            if (_rows.Count > 0) parts.Add(string.Join("\n", _rows));
            if (_notes.Count > 0) parts.Add(string.Join("\n", _notes));
            if (_hint.Length > 0) parts.Add(Hl(_hint, Muted));
            return string.Join("\n\n", parts);
        }

        /// <summary>The tooltip's text, where a string is wanted (<c>tooltip = TooltipFormat.Of(...)</c>).</summary>
        /// <param name="tip">The tooltip; null: no text.</param>
        public static implicit operator string(TooltipFormat tip) => tip == null ? "" : tip.ToString();

        /// <summary><paramref name="text"/> in <paramref name="color"/>: a state, a value, a term. Use it for a few words, not a sentence.</summary>
        /// <param name="text">The words; empty: none.</param>
        /// <param name="color">A colour as <c>#RRGGBB</c>; <see cref="Accent"/> by default.</param>
        public static string Hl(string text, string color = Accent)
            => string.IsNullOrEmpty(text) ? "" : string.IsNullOrEmpty(color) ? text : $"<color={color}>{text}</color>";

        /// <summary>The words of a tooltip without its markup: what a test reads, or a reader that shows plain text.</summary>
        /// <param name="rich">A tooltip's text.</param>
        public static string Plain(string rich) => string.IsNullOrEmpty(rich) ? "" : Markup.Replace(rich, "");

        // The tags the editor's tooltips read (Unity's rich text): only these are markup.
        static readonly Regex Markup = new Regex(@"</?(?:b|i|color|size)(?:=[^>]*)?>", RegexOptions.CultureInvariant);

        static string Clean(string text) => (text ?? "").Trim();
    }
}
