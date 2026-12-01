using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;

namespace M3trik.Unitytk.Manifests
{
    /// <summary>
    /// The behaviors this editor can build: every <see cref="IManifestBehavior"/> marked
    /// <see cref="ManifestBehaviorAttribute"/> (or a kit's attribute deriving from it), by its name;
    /// and the kits (<see cref="IManifestKit"/>) that build around them.
    /// </summary>
    /// <remarks>
    /// Prior art: the kernel's provider registry (<c>Provided</c>) serves a contract from
    /// ONE provider, and counts a second as an error; a behavior is one of many, each keyed by
    /// name, so this registry reads Unity's own type index (<c>TypeCache.GetTypesDerivedFrom</c> of
    /// <see cref="IManifestBehavior"/>, keeping those marked with the attribute, a class's several marks
    /// each a name), keyed by the attribute's name.
    /// Instances live for the domain, rebuilt after a reload: the one kind of mutable static
    /// state the C# rules allow.
    /// </remarks>
    public static class ManifestBehaviors
    {
        static Dictionary<string, Type> _types;
        static Dictionary<string, ManifestBehaviorAttribute> _marks;  // each behavior's attribute, by its name
        static List<IManifestKit> _kits;
        static readonly Dictionary<string, IManifestBehavior> _instances =
            new Dictionary<string, IManifestBehavior>(StringComparer.Ordinal);

        /// <summary>
        /// The behavior a saved name means now: a part's name its block's (<see cref="ManifestBehaviorAttribute.Of"/>), a
        /// renamed behavior's former name (<see cref="ManifestBehaviorAttribute.Former"/>) its current one; any other
        /// name as it is.
        /// </summary>
        /// <param name="saved">A behavior's name as a manifest saved it.</param>
        public static string Current(string saved) => Saved(saved).behavior;

        /// <summary>
        /// Whether two names say one behavior (<see cref="Saved"/>): what a manifest keys a row's switch, edit and own values
        /// by, so a value saved under a part's or a former name (<c>take</c>) and a row named either way (a sentence sheet's
        /// <c>take</c>, a row as written's <c>grab</c>) meet. A block meets each of its parts; two parts of one block
        /// (<c>pause</c>, <c>goto</c>) stay two.
        /// </summary>
        /// <param name="a">A behavior's name.</param>
        /// <param name="b">Another.</param>
        public static bool Same(string a, string b)
        {
            if (a == b) return true;
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            var (blockA, partA) = Saved(a);
            var (blockB, partB) = Saved(b);
            return blockA == blockB && (partA.Length == 0 || partB.Length == 0 || partA == partB);
        }

        /// <summary>
        /// The blocks whose parts a manifest once kept values for as the family <paramref name="family"/> (a part's
        /// <see cref="ManifestBehaviorAttribute.Family"/>: <c>fade</c> was <c>fade_in</c> and <c>fade_out</c>, now
        /// <c>show</c>'s and <c>hide</c>'s), where no block keeps that family now; empty for any other name.
        /// </summary>
        /// <param name="family">A family's name as a manifest saved it.</param>
        public static IReadOnlyList<string> Regrouped(string family)
        {
            var blocks = new List<string>();
            if (string.IsNullOrEmpty(family)) return blocks;
            foreach (string name in Types().Keys)
            {
                ManifestBehaviorAttribute mark = _marks[name];
                if (mark.Family == family && !string.IsNullOrEmpty(mark.Of) && FamilyOf(mark.Of) != family && !blocks.Contains(mark.Of))
                    blocks.Add(mark.Of);
            }
            blocks.Sort(StringComparer.Ordinal);
            return blocks;
        }

        /// <summary>
        /// What a saved name means now: its block, and the part of it the name was, where it was one (a manifest saved
        /// before its builders were folded into blocks: <c>pause</c> is <c>button</c>'s part <c>pause</c>); empty
        /// where the name is a block's own, or a former name of one.
        /// </summary>
        /// <param name="saved">A behavior's name as a manifest saved it.</param>
        public static (string behavior, string part) Saved(string saved)
        {
            if (string.IsNullOrEmpty(saved)) return (saved, "");
            if (Types().ContainsKey(saved))
            {
                string of = _marks[saved].Of;
                return string.IsNullOrEmpty(of) ? (saved, "") : (of, saved);
            }
            foreach (string name in Names())
            {
                string[] former = Mark(name)?.Former;
                if (former != null && Array.IndexOf(former, saved) >= 0) return (name, "");
            }
            return (saved, "");
        }

        /// <summary>The name <paramref name="action"/> is built through: its part, else its block.</summary>
        /// <param name="action">A plan action.</param>
        public static string BuiltBy(SheetPlan.Shape.PlanAction action)
            => action == null ? null : string.IsNullOrEmpty(action.part) ? action.behavior : action.part;

        /// <summary>The builder of <paramref name="action"/>: its part's, else its block's; null when this editor has none.</summary>
        /// <param name="action">A plan action.</param>
        public static IManifestBehavior Find(SheetPlan.Shape.PlanAction action) => Find(BuiltBy(action));

        /// <summary>The attribute <paramref name="action"/>'s builder is marked with: its part's, else its block's.</summary>
        /// <param name="action">A plan action.</param>
        public static ManifestBehaviorAttribute Mark(SheetPlan.Shape.PlanAction action) => Mark(BuiltBy(action));

        /// <summary>The parts of block <paramref name="block"/> (<see cref="ManifestBehaviorAttribute.Of"/>), sorted; none for one built by its own alone.</summary>
        /// <param name="block">A block's name.</param>
        public static IReadOnlyList<string> Parts(string block)
        {
            Types();
            var parts = new List<string>();
            foreach (var each in _marks)
                if (each.Value.Of == block && !string.IsNullOrEmpty(block)) parts.Add(each.Key);
            parts.Sort(StringComparer.Ordinal);
            return parts;
        }

        /// <summary>The builder of <paramref name="behavior"/>; null when this editor has none.</summary>
        /// <param name="behavior">A plan action's behavior.</param>
        /// <exception cref="InvalidOperationException">Two classes claim the behavior: the message names both.</exception>
        public static IManifestBehavior Find(string behavior)
        {
            if (string.IsNullOrEmpty(behavior)) return null;
            if (_instances.TryGetValue(behavior, out IManifestBehavior known)) return known;
            if (!Types().TryGetValue(behavior, out Type type)) return null;
            var made = (IManifestBehavior)Activator.CreateInstance(type);
            _instances[behavior] = made;
            return made;
        }

        /// <summary>
        /// The attribute <paramref name="behavior"/>'s builder is marked with: a kit's own (deriving from
        /// <see cref="ManifestBehaviorAttribute"/>) carries what its behaviors say about themselves; null
        /// where this editor has no builder for it.
        /// </summary>
        /// <param name="behavior">A plan action's behavior.</param>
        public static ManifestBehaviorAttribute Mark(string behavior)
        {
            Types();
            return !string.IsNullOrEmpty(behavior) && _marks.TryGetValue(behavior, out ManifestBehaviorAttribute mark) ? mark : null;
        }

        /// <summary>Every behavior this editor can build, sorted: the blocks (and a step's own), never a block's part (<see cref="Parts"/>).</summary>
        public static IReadOnlyList<string> Names()
        {
            var names = new List<string>();
            foreach (var each in Types())
                if (string.IsNullOrEmpty(_marks[each.Key].Of)) names.Add(each.Key);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>
        /// The behavior <paramref name="behavior"/> is a way of setting (its mark's
        /// <see cref="ManifestBehaviorAttribute.Family"/>: <c>fade_in</c> is <c>fade</c>), else itself.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        public static string FamilyOf(string behavior)
        {
            string now = Current(behavior);  // a part's family is its block's: a sentence sheet's fade_in reads show's values
            ManifestBehaviorAttribute mark = Mark(now);
            return mark != null && !string.IsNullOrEmpty(mark.Family) && !string.IsNullOrEmpty(mark.Variant) ? mark.Family : now;
        }

        /// <summary>
        /// The behaviors of <paramref name="behavior"/>'s family, sorted (<c>fade_in</c>: <c>fade_in</c>,
        /// <c>fade_out</c>); itself alone where it has none: what one switch turns off or on.
        /// </summary>
        /// <param name="behavior">A behavior's name.</param>
        public static IReadOnlyList<string> Family(string behavior)
        {
            string family = FamilyOf(behavior);
            var members = new List<string>();
            foreach (string name in Names())
                if (name == behavior || (family != behavior && FamilyOf(name) == family)) members.Add(name);
            if (!members.Contains(behavior)) members.Add(behavior);
            return members;
        }

        /// <summary>
        /// The kits that take part in a build of <paramref name="plan"/>: each <see cref="IManifestKit"/>
        /// one of the plan's rows belongs to, by type name (a stable order). A row is a kit's when its
        /// behavior's builder is compiled in the kit's assembly, or is marked with the kit's own attribute
        /// (a project's behavior marked with a kit's own attribute is that kit's).
        /// </summary>
        /// <param name="plan">The plan.</param>
        public static IReadOnlyList<IManifestKit> Kits(SheetPlan.Shape.Payload plan)
        {
            var used = new HashSet<Assembly>();
            if (plan != null && plan.steps != null)
                foreach (var step in plan.steps)
                    if (step.actions != null)
                        foreach (var action in step.actions)
                            if (action != null && Types().TryGetValue(action.behavior ?? "", out Type type))
                            {
                                used.Add(type.Assembly);
                                used.Add(_marks[action.behavior].GetType().Assembly);  // a kit's own attribute: its behavior wherever it is compiled
                            }
            var taking = new List<IManifestKit>();
            foreach (IManifestKit kit in AllKits())
                if (used.Contains(kit.GetType().Assembly)) taking.Add(kit);
            return taking;
        }

        /// <summary>
        /// The kit <paramref name="behavior"/> is one of: the kit compiled beside its attribute (a kit's own attribute
        /// marks its behaviors wherever they are compiled), else the one compiled beside its builder; null where
        /// neither assembly holds a kit, or this editor has no builder for it.
        /// </summary>
        /// <param name="behavior">A plan action's behavior.</param>
        public static IManifestKit KitOf(string behavior)
        {
            if (string.IsNullOrEmpty(behavior) || !Types().TryGetValue(behavior, out Type type)) return null;
            return KitIn(_marks[behavior].GetType().Assembly) ?? KitIn(type.Assembly);
        }

        /// <summary>
        /// The settings of <paramref name="settings"/> (a kit's) that the behaviors of more than one family list for every row
        /// of them (<see cref="ManifestBehaviorAttribute.KitSettings"/>), each with those families, sorted: one value drives
        /// them all (a cue's colour, every highlight's, arrow's and ring's; a take's speed): the kit's value, the group's, kept
        /// among its own settings, which every family linked to it builds by; a family may be given its own
        /// (<see cref="ManifestsActions.SetShared"/>), and a row or one object its own still over that
        /// (<see cref="ManifestBehaviorAttribute.ObjectSettings"/>).
        /// </summary>
        /// <param name="settings">A kit's settings type.</param>
        public static IReadOnlyDictionary<string, IReadOnlyList<string>> SharedSettings(Type settings)
        {
            var by = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            if (settings == null) return new Dictionary<string, IReadOnlyList<string>>();
            foreach (string name in Names())
            {
                if (SettingsOf(name) != settings) continue;
                foreach (string setting in Mark(name).KitSettings())
                {
                    if (!by.TryGetValue(setting, out SortedSet<string> families)) by[setting] = families = new SortedSet<string>(StringComparer.Ordinal);
                    families.Add(FamilyOf(name));
                }
            }
            var shared = new Dictionary<string, IReadOnlyList<string>>();
            foreach (var each in by)
                if (each.Value.Count > 1) shared[each.Key] = new List<string>(each.Value);
            return shared;
        }

        /// <summary>
        /// The settings type the fields <paramref name="behavior"/> names as its own settings
        /// (<see cref="ManifestBehaviorAttribute.Settings"/>) are of: its kit's (<see cref="KitOf"/>); null where it
        /// names none, belongs to no kit, or its kit keeps no settings.
        /// </summary>
        /// <param name="behavior">A plan action's behavior.</param>
        public static Type SettingsOf(string behavior)
        {
            string[] named = Mark(behavior)?.Settings;
            return named == null || named.Length == 0 ? null : KitOf(behavior)?.Settings;
        }

        /// <summary>
        /// What <paramref name="kit"/> builds once for the whole task, as its class declares it
        /// (<see cref="ManifestSharedPartAttribute"/>), in the order declared; none where it declares none.
        /// </summary>
        /// <param name="kit">A kit.</param>
        public static IReadOnlyList<ManifestSharedPartAttribute> SharedParts(IManifestKit kit)
            => kit == null ? Array.Empty<ManifestSharedPartAttribute>()
                           : (ManifestSharedPartAttribute[])Attribute.GetCustomAttributes(kit.GetType(), typeof(ManifestSharedPartAttribute), false);

        // The kit compiled in assembly (the first by type name); null where it holds none.
        internal static IManifestKit KitIn(Assembly assembly)
        {
            foreach (IManifestKit kit in AllKits())
                if (kit.GetType().Assembly == assembly) return kit;
            return null;
        }

        /// <summary>Every kit this editor holds, by type name.</summary>
        public static IReadOnlyList<IManifestKit> AllKits()
        {
            if (_kits != null) return _kits;
            var found = new List<IManifestKit>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IManifestKit>())
            {
                if (type.IsAbstract || type.IsInterface) continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    throw new InvalidOperationException(
                        $"{type.FullName} is an IManifestKit with no public constructor without parameters: give it one");
                found.Add((IManifestKit)Activator.CreateInstance(type));
            }
            found.Sort((a, b) => string.CompareOrdinal(a.GetType().FullName, b.GetType().FullName));
            return _kits = found;
        }

        static Dictionary<string, Type> Types()
        {
            if (_types != null) return _types;
            var found = new Dictionary<string, Type>(StringComparer.Ordinal);
            var marks = new Dictionary<string, ManifestBehaviorAttribute>(StringComparer.Ordinal);
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IManifestBehavior>())
            {
                var own = (ManifestBehaviorAttribute[])type.GetCustomAttributes(typeof(ManifestBehaviorAttribute), false);
                if (own.Length == 0 || type.IsAbstract) continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    throw new InvalidOperationException(
                        $"{type.FullName} is marked as a manifest behavior but has no public constructor " +
                        "without parameters: give it one, or take the attribute off");
                foreach (ManifestBehaviorAttribute mark in own)
                {
                    if (found.TryGetValue(mark.Name, out Type other) && other != type)
                        throw new InvalidOperationException(
                            $"the manifest behavior '{mark.Name}' is claimed by {other.FullName} and {type.FullName}: " +
                            "one builder per behavior; give one of them another name");
                    found[mark.Name] = type;
                    marks[mark.Name] = mark;
                }
            }
            _marks = marks;
            return _types = found;
        }
    }
}
