using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using M3trik.Unitytk.Core;
using M3trik.Unitytk.Manifests;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace M3trik.Unitytk.Tools.Manifests
{
    // A kit setting's tooltip, one way in every window (Core.TooltipFormat): what it does (its own [Tooltip]), what it takes
    // (its type and bounds), and its value now with the level it comes from (ManifestsActions.SettingOf).
    internal static class SettingTips
    {
        // Each level's words, as a tooltip says where a value comes from.
        static readonly Dictionary<ManifestsActions.SettingLevel, string> Levels = new Dictionary<ManifestsActions.SettingLevel, string>
        {
            [ManifestsActions.SettingLevel.Kit] = "kit default",
            [ManifestsActions.SettingLevel.Manifest] = "this manifest",
            [ManifestsActions.SettingLevel.Behavior] = "this behavior's own",
            [ManifestsActions.SettingLevel.Sheet] = "sheet's row",
            [ManifestsActions.SettingLevel.Own] = "set here",
        };

        // What field takes, in a few words: a choice's names, a number's bounds, on or off, a colour, text.
        internal static string Takes(FieldInfo field)
        {
            if (field == null) return "";
            Type type = field.FieldType;
            if (type.IsEnum) return string.Join(", ", Enum.GetNames(type).Select(ObjectNames.NicifyVariableName));
            if (type == typeof(bool)) return "on or off";
            if (type == typeof(float) || type == typeof(int))
            {
                var range = field.GetCustomAttribute<RangeAttribute>();
                if (range != null) return $"{Number(range.min)} to {Number(range.max)}";
                var least = field.GetCustomAttribute<MinAttribute>();
                if (least != null) return $"{Number(least.min)} or more";
                return type == typeof(int) ? "a whole number" : "a number";
            }
            if (type == typeof(Color)) return "a colour";
            if (type == typeof(string)) return "text";
            if (type == typeof(string[])) return "a list of words";
            if (type == typeof(Vector3)) return "x, y, z";
            return "";
        }

        // A value as a person reads it: a colour as #RRGGBB, a flag as on or off, a choice by its words; "none" for empty.
        internal static string Shown(FieldInfo field, string value)
        {
            if (string.IsNullOrEmpty(value)) return "none";
            Type type = field?.FieldType;
            if (type == typeof(bool)) return value == "true" ? "on" : value == "false" ? "off" : value;
            if (type != null && type.IsEnum) return ObjectNames.NicifyVariableName(value);
            if (type == typeof(Color))
            {
                float[] rgba = value.Split(',').Select(c => float.TryParse(c.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : -1f).ToArray();
                if (rgba.Length >= 3 && rgba.All(c => c >= 0f)) return "#" + ColorUtility.ToHtmlStringRGB(new Color(rgba[0], rgba[1], rgba[2]));
            }
            return value;
        }

        // The setting name of type as one line: its value in the accent colour (a colour as a swatch of itself and its #RRGGBB),
        // then its level, muted ("2 (sheet's row)").
        internal static string Line(Type type, string name, (string value, ManifestsActions.SettingLevel level) now)
        {
            FieldInfo field = Field(type, name);
            string shown = Shown(field, now.value);
            string value = field?.FieldType == typeof(Color) && shown.StartsWith("#", StringComparison.Ordinal)
                ? TooltipFormat.Hl("■", shown) + " " + shown
                : TooltipFormat.Hl(shown);
            return $"{value} {TooltipFormat.Hl($"({Levels[now.level]})", TooltipFormat.Muted)}";
        }

        // Setting name of type's tooltip: what it does, what it takes, its value now (null: not said) and note.
        internal static string For(Type type, string name, (string value, ManifestsActions.SettingLevel level)? now = null, string note = null)
        {
            FieldInfo field = Field(type, name);
            if (field == null) return "";
            TooltipFormat tip = TooltipFormat.Of(ObjectNames.NicifyVariableName(name))
                .Says(field.GetCustomAttribute<TooltipAttribute>()?.tooltip)
                .Row("Takes", Takes(field));
            if (now.HasValue) tip.Row("Now", Line(type, name, now.Value));
            return tip.Note(note);
        }

        // A tooltip summing up settings names of type for a menu entry or a button that opens them: a line each, its value
        // and level (now: each one's), under title and words.
        internal static string Summary(string title, string words, Type type, IEnumerable<string> names,
                                       Func<string, (string value, ManifestsActions.SettingLevel level)> now, string hint)
        {
            TooltipFormat tip = TooltipFormat.Of(title).Says(words);
            foreach (string name in names ?? Enumerable.Empty<string>())
                if (Field(type, name) != null) tip.Row(ObjectNames.NicifyVariableName(name), Line(type, name, now(name)));
            return tip.Hint(hint);
        }

        // tip on field (a PropertyField) and on each element it builds: its label keeps its attribute's words otherwise.
        internal static void Put(VisualElement field, string tip)
        {
            field.tooltip = tip;
            field.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                foreach (VisualElement each in field.Query<VisualElement>().ToList()) each.tooltip = tip;
            });
        }

        static FieldInfo Field(Type type, string name)
            => type == null || string.IsNullOrEmpty(name) ? null : type.GetField(name, BindingFlags.Public | BindingFlags.Instance);

        static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
