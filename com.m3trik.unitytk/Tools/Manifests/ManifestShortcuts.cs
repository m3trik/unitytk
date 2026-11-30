using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace M3trik.Unitytk.Tools.Manifests
{
    /// <summary>
    /// The Manifest window's keys: Assess, Build, Build in a New Scene and Read the Sheet Again, each acting on the
    /// window that has focus, each a shortcut of Unity's Shortcut Manager (<see cref="ToolShortcuts"/>), where a person
    /// gives it another key.
    /// </summary>
    static class ManifestShortcuts
    {
        /// <summary>Where the window's shortcuts are listed in Unity's Shortcut Manager.</summary>
        internal const string Prefix = "unitytk/Manifest/";

        internal const string AssessId = Prefix + "Assess";
        internal const string BuildId = Prefix + "Build";
        internal const string NewSceneId = Prefix + "Build in a New Scene";
        internal const string ReadId = Prefix + "Read the Sheet Again";

        [Shortcut(AssessId, typeof(ManifestWindow), KeyCode.F5)]
        static void Assess(ShortcutArguments args) => (args.context as ManifestWindow)?.Assess();

        [Shortcut(BuildId, typeof(ManifestWindow), KeyCode.Return, ShortcutModifiers.Action)]
        static void Build(ShortcutArguments args) => (args.context as ManifestWindow)?.Build();

        [Shortcut(NewSceneId, typeof(ManifestWindow), KeyCode.Return, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        static void NewScene(ShortcutArguments args) => (args.context as ManifestWindow)?.AskReset();

        [Shortcut(ReadId, typeof(ManifestWindow), KeyCode.R, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        static void Read(ShortcutArguments args) => (args.context as ManifestWindow)?.ReadAgain();
    }
}
