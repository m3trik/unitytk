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
        static void Assess(ShortcutArguments args) => On(args, window => window.Assess());

        [Shortcut(BuildId, typeof(ManifestWindow), KeyCode.F7)]  // Unity refuses Enter for a shortcut: F7, an IDE's build key
        static void Build(ShortcutArguments args) => On(args, window => window.Build());

        [Shortcut(NewSceneId, typeof(ManifestWindow), KeyCode.F7, ShortcutModifiers.Shift)]
        static void NewScene(ShortcutArguments args) => On(args, window => window.AskReset());

        [Shortcut(ReadId, typeof(ManifestWindow), KeyCode.R, ShortcutModifiers.Action | ShortcutModifiers.Shift)]
        static void Read(ShortcutArguments args) => On(args, window => window.ReadAgain());

        // The window a key was pressed in, acted on; nothing where it is gone (Unity's own null: never ?. on an Object).
        static void On(ShortcutArguments args, System.Action<ManifestWindow> act)
        {
            if (args.context is ManifestWindow window && window != null) act(window);
        }
    }
}
