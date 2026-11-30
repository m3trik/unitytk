using System.Linq;
using NUnit.Framework;
using UnityEditor.ShortcutManagement;

namespace M3trik.Unitytk.Tools.Manifests.Tests
{
    /// <summary>
    /// <see cref="ToolShortcuts"/> over the Manifest window's keys (<see cref="ManifestShortcuts"/>): each is a shortcut
    /// Unity's Shortcut Manager lists, and a tooltip names the key it is bound to now. Reads only: no key is rebound here
    /// (a binding is the person's, kept for every project on the machine).
    /// </summary>
    public class ToolShortcutsTests
    {
        static readonly string[] Ids =
        {
            ManifestShortcuts.AssessId, ManifestShortcuts.BuildId, ManifestShortcuts.NewSceneId, ManifestShortcuts.ReadId,
        };

        [Test]
        public void Each_of_the_windows_keys_is_a_shortcut_unitys_manager_lists_under_the_tool()
        {
            var listed = ShortcutManager.instance.GetAvailableShortcutIds().ToList();
            foreach (string id in Ids)
            {
                Assert.That(listed, Does.Contain(id), "declared, so a person finds and rebinds it in Edit > Shortcuts");
                Assert.That(id, Does.StartWith(ManifestShortcuts.Prefix), "listed with the window's other keys");
            }
            Assert.That(Ids.Distinct().Count(), Is.EqualTo(Ids.Length));
        }

        [Test]
        public void A_tooltip_names_the_key_its_control_is_bound_to_now()
        {
            foreach (string id in Ids)
            {
                string bound = ShortcutManager.instance.GetShortcutBinding(id).ToString();
                string key = ToolShortcuts.Key(id);
                // A person may have unbound one: then its tooltip says its words alone.
                Assert.That(key, Is.EqualTo(ShortcutManager.instance.GetShortcutBinding(id).keyCombinationSequence.Any() ? bound : ""));
                Assert.That(ToolShortcuts.Tip("Does it.", id), Is.EqualTo(key.Length == 0 ? "Does it." : $"Does it. ({key})"));
                Assert.That(ToolShortcuts.Tip("Builds 3 steps.\n• change A\n• change B", id),
                            Is.EqualTo(key.Length == 0 ? "Builds 3 steps.\n• change A\n• change B" : $"Builds 3 steps. ({key})\n• change A\n• change B"),
                            "a tooltip of several lines names its key with its summary, never after its last detail");
                // A control whose words are not said yet (Build before an assessment): no key standing alone.
                Assert.That(ToolShortcuts.Tip("", id), Is.Empty);
                Assert.That(ToolShortcuts.Tip(null, id), Is.Empty);
            }
            Assert.That(ToolShortcuts.Key("unitytk/Manifest/No Such Key"), Is.Empty, "no such shortcut: nothing to name");
            Assert.That(ToolShortcuts.Tip("Does it.", "unitytk/Manifest/No Such Key"), Is.EqualTo("Does it."));
            Assert.That(ToolShortcuts.Tip("Does it.", null), Is.EqualTo("Does it."));
        }
    }
}
