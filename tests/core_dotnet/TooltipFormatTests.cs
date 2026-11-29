using M3trik.Unitytk.Core;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>The one tooltip builder: its parts in order, each in its look, an empty one left out.</summary>
    public class TooltipFormatTests
    {
        [Test]
        public void A_tooltip_reads_title_and_words_then_its_rows_notes_and_hint_a_part_apart()
        {
            string tip = TooltipFormat.Of("Fade")
                .Says("How long a fade in or out takes, in seconds.")
                .Row("Takes", "0 or more")
                .Row("Now", "2, the sheet's")
                .Note("A row's own over the kit's.")
                .Hint("Click: its settings.");
            Assert.That(TooltipFormat.Plain(tip), Is.EqualTo(
                "Fade\nHow long a fade in or out takes, in seconds.\n\nTakes: 0 or more\nNow: 2, the sheet's\n\nA row's own over the kit's.\n\nClick: its settings."));
        }

        [Test]
        public void Each_part_wears_its_look_as_pythontks_tooltips_do()
        {
            // 2026-11-27 (user): plain tooltips read poorly; the editor's tooltip view draws Unity's rich text.
            string tip = TooltipFormat.Of("Fade").Says("Seconds.").Row("Now", TooltipFormat.Hl("2")).Note("Its row's own.").Hint("Click: set it.");
            Assert.That(tip, Is.EqualTo(
                "<b><color=#cfe6f5>Fade</color></b>\nSeconds.\n\n" +
                "<color=#9a9a9a>Now:</color> <color=#6fb5d6>2</color>\n\n" +
                "<i><color=#bda36a>Its row's own.</color></i>\n\n" +
                "<color=#9a9a9a>Click: set it.</color>"));
            Assert.That(TooltipFormat.Hl("on", "#9CC69B"), Is.EqualTo("<color=#9CC69B>on</color>"));
            Assert.That(TooltipFormat.Hl(""), Is.Empty, "nothing to colour: nothing");
            Assert.That(TooltipFormat.Plain("<size=10><b>a</b></size> <none> and <i>b</i>"), Is.EqualTo("a <none> and b"),
                        "only the tags the editor reads are markup");
        }

        [Test]
        public void An_empty_part_is_left_out_so_a_caller_passes_values_as_it_has_them()
        {
            Assert.That(TooltipFormat.Plain(TooltipFormat.Of("Color").Row("Now", "").Row("", "x").Note(" ").Says(null)), Is.EqualTo("Color"));
            Assert.That(TooltipFormat.Plain(TooltipFormat.Of().Row("Takes", "on or off")), Is.EqualTo("Takes: on or off"));
            Assert.That((string)(TooltipFormat)null, Is.EqualTo(""));
            Assert.That(TooltipFormat.Plain(TooltipFormat.Of().Says("One.").Says("Two.")), Is.EqualTo("One.\nTwo."), "a second Says adds a line");
        }
    }
}
