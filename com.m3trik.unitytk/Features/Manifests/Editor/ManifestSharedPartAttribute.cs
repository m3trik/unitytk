using System;
using System.Globalization;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// Declares one part a kit builds once for the whole task, outside any step (<see cref="ManifestAssessment.shared"/>):
    /// a panel the steps' pages show on, the user's rig, a debug panel. The Manifest window lists each where a person sees,
    /// selects and sets it (<see cref="Settings"/>; <see cref="Switch"/> turns it off): a task setting in its Settings panel,
    /// a part that serves a behavior's rows in that behavior (<see cref="Behavior"/>), so what a build makes once is as
    /// visible and adjustable as what a row makes. Put on the kit's class (its
    /// <see cref="IManifestKit"/>), once a part; read through <see cref="ManifestBehaviors.SharedParts(IManifestKit)"/>.
    /// What the kit holds once with nothing to see or set (the sequence its steps run in) needs none: it is listed as built.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class ManifestSharedPartAttribute : Attribute
    {
        /// <summary>Declare a part the kit builds once for the whole task, named <paramref name="name"/>, held as <paramref name="part"/>.</summary>
        /// <param name="name">Its name, unique among the kit's shared parts (snake_case): what the manifest keys it by.</param>
        /// <param name="part">What a build holds for it (<see cref="ManifestScene.Hold"/>): a component's type, its own (two kits each
        /// holding a bare object could not be told apart).</param>
        public ManifestSharedPartAttribute(string name, Type part)
        {
            Name = name;
            Part = part;
        }

        /// <summary>Its name.</summary>
        public string Name { get; }

        /// <summary>What a build holds for it: the held components of this type are its.</summary>
        public Type Part { get; }

        /// <summary>Its name as a label; empty: its name in words.</summary>
        public string Label { get; set; } = "";

        /// <summary>What it is, in a sentence: what the manifest says of it wherever it is listed.</summary>
        public string About { get; set; } = "";

        /// <summary>
        /// The behavior whose rows it serves (a block's name: <c>placard</c> for the panel its pages show on): listed in that
        /// behavior's component with what it built, its settings that behavior's values for every row. Empty: a task setting.
        /// </summary>
        public string Behavior { get; set; } = "";

        /// <summary>The fields of its kit's settings (<see cref="IManifestKit.Settings"/>) that set it, by name. Null: none.</summary>
        public string[] Settings { get; set; }

        /// <summary>
        /// A setting of <see cref="Settings"/> that turns it off: a <see cref="bool"/> (off where false), or an enum (off at
        /// its <c>None</c>). Empty: it is built wherever the kit needs it.
        /// </summary>
        public string Switch { get; set; } = "";

        /// <summary>Its label: <see cref="Label"/>, else its name in words (<c>debug_tools</c> as <c>Debug Tools</c>).</summary>
        public string Title
        {
            get
            {
                if (!string.IsNullOrEmpty(Label)) return Label;
                string[] words = (Name ?? "").Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < words.Length; i++) words[i] = char.ToUpper(words[i][0], CultureInfo.InvariantCulture) + words[i].Substring(1);
                return string.Join(" ", words);
            }
        }

        /// <summary>Whether <see cref="Switch"/> is a setting a person ticks on or off (a <see cref="bool"/>).</summary>
        /// <param name="settings">The kit's settings type.</param>
        public bool Ticks(Type settings)
            => !string.IsNullOrEmpty(Switch) && settings?.GetField(Switch)?.FieldType == typeof(bool);

        /// <summary>Whether a <see cref="Switch"/> value (as <see cref="ManifestsActions.SettingOf"/> gives it) turns it off.</summary>
        /// <param name="value">The switch's value as text; null: no switch, on.</param>
        public static bool IsOff(string value)
            => string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "None", StringComparison.Ordinal);
    }
}
