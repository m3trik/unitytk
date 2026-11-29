using M3trik.Unitytk.Core;
using M3trik.Unitytk.Kernel;
using M3trik.Unitytk.Manifests;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// A kit setting's tooltip: what it does, what it takes, its value now and where that comes from. Before (2026-11-27) a
    /// behavior's entries said "Its own editor, in a window of its own" and a setting only its attribute's words.
    /// </summary>
    public class SettingTipsTests
    {
        static readonly System.Type Kit = typeof(ToolTestSettings);

        [Test]
        public void A_settings_tooltip_says_what_it_does_what_it_takes_and_its_value_with_its_level()
        {
            string pace = SettingTips.For(Kit, nameof(ToolTestSettings.pace), ("2", ManifestsActions.SettingLevel.Sheet));
            Assert.That(TooltipFormat.Plain(pace), Is.EqualTo("Pace\nHow fast the task goes.\n\nTakes: 0 or more\nNow: 2 (sheet's row)"));
            Assert.That(SettingTips.Takes(Kit.GetField(nameof(ToolTestSettings.press))), Is.EqualTo("Click, Hold To Play, Timed Press"), "a choice: its names");
            Assert.That(SettingTips.For(Kit, "no_such_setting"), Is.Empty);
            Assert.That(TooltipFormat.Plain(SettingTips.For(Kit, nameof(ToolTestSettings.show), note: "Its row's words set it.")),
                        Does.EndWith("\n\nIts row's words set it."));
        }

        [Test]
        public void A_settings_value_stands_out_and_a_colour_shows_itself()
        {
            // 2026-11-27 (user): the tooltips had no text or colour formatting, which readability needs.
            Assert.That(SettingTips.For(Kit, nameof(ToolTestSettings.pace), ("2", ManifestsActions.SettingLevel.Sheet)),
                        Does.Contain($"{TooltipFormat.Hl("2")} {TooltipFormat.Hl("(sheet's row)", TooltipFormat.Muted)}"),
                        "its value in the accent, where it comes from muted");
            Assert.That(SettingTips.Line(typeof(Probe), nameof(Probe.tint), ("1, 0, 0, 1", ManifestsActions.SettingLevel.Kit)),
                        Does.StartWith("<color=#FF0000>■</color> #FF0000"), "a colour: a swatch of itself, then its #RRGGBB");
        }

        [Test]
        public void A_value_reads_as_a_person_reads_it()
        {
            Assert.That(SettingTips.Shown(Kit.GetField(nameof(ToolTestSettings.press)), "HoldToPlay"), Is.EqualTo("Hold To Play"));
            Assert.That(SettingTips.Shown(null, ""), Is.EqualTo("none"));
            Assert.That(SettingTips.Shown(typeof(Probe).GetField(nameof(Probe.on)), "false"), Is.EqualTo("off"));
            Assert.That(SettingTips.Shown(typeof(Probe).GetField(nameof(Probe.tint)), "1, 0, 0, 1"), Is.EqualTo("#FF0000"), "a colour as a person writes one");
        }

        [Test]
        public void A_settings_value_comes_from_the_nearest_level_that_sets_it()
        {
            var manifest = ScriptableObject.CreateInstance<Manifest>();
            try
            {
                string pace = nameof(ToolTestSettings.pace);
                Assert.That(ManifestsActions.SettingOf(manifest, Kit, pace), Is.EqualTo(("1", ManifestsActions.SettingLevel.Kit)));
                var own = (ToolTestSettings)ManifestsActions.AddSettings(manifest, Kit, new OpContext());
                own.pace = 3f;
                Assert.That(ManifestsActions.SettingOf(manifest, Kit, pace), Is.EqualTo(("3", ManifestsActions.SettingLevel.Manifest)));
                Assert.That(ManifestsActions.SetTune(manifest, "A01", "BOLT", "test_marker", pace, "4", new OpContext()), Is.True);
                Assert.That(ManifestsActions.SettingOf(manifest, Kit, pace, "A01", "BOLT", -1, "test_marker"),
                            Is.EqualTo(("4", ManifestsActions.SettingLevel.Own)), "one object's own, over the manifest's");
                Assert.That(ManifestsActions.SettingOf(manifest, Kit, pace, "A01", "LID", -1, "test_marker"),
                            Is.EqualTo(("3", ManifestsActions.SettingLevel.Manifest)), "and no other object's");
                Assert.That(TooltipFormat.Plain(SettingTips.Summary("Marker: every row", "", Kit, new[] { pace }, n => ManifestsActions.SettingOf(manifest, Kit, n),
                                                                    "Click: set them.")),
                            Is.EqualTo("Marker: every row\n\nPace: 3 (this manifest)\n\nClick: set them."));
                Object.DestroyImmediate(own);
            }
            finally
            {
                Object.DestroyImmediate(manifest);
            }
        }

        sealed class Probe
        {
            public bool on;
            public Color tint;
        }
    }
}
