// ----------------------------------------------------------------------------
// Part of the unitytk core's contracts (M3trik.Unitytk.Contracts): a record two
// features read -- the Looks importer its renderer section, the Lightmaps importer
// its environment, key light and lightmapped materials' sections -- and a feature
// compiles against the core alone.
//
// The record's types are generated beside this file (RenderingRecord.g.cs, from
// pythontk's declaration, with CurrentVersion, the one version read; its lighting
// recipe's names and policy values in RenderingPolicy.g.cs); this half is the
// reader's policy: a setting a file leaves out takes the policy's value.
// ----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;

namespace M3trik.Unitytk.Contracts
{
    /// <summary>
    /// The <c>rendering</c> record -- the lighting the scene was approved under, by section -- its generated shape
    /// (<c>RenderingRecord.g.cs</c>) and this reader's policy: a setting read off a section, the policy's value
    /// (<c>RenderingPolicy</c>) where the file states none.
    /// </summary>
    /// <remarks>
    /// Prior art: none to adopt: the record is the hand-off's own (pythontk's <c>HandoffRecord.rendering_record</c>),
    /// read by its generated reader as every record is (<see cref="UnitytkRecords.Read{T}"/>).
    /// </remarks>
    public static partial class RenderingRecord
    {
        /// <summary>
        /// The record <paramref name="json"/> holds, read the one way a record is read (its generated shape, at
        /// <see cref="CurrentVersion"/> alone, under its carrier key <see cref="UnitytkRecords.Rendering"/>); null when
        /// <paramref name="json"/> is empty or the record is refused, with why in <paramref name="refusal"/>.
        /// </summary>
        /// <param name="where">The file, for the refusal.</param>
        public static Shape.Payload Read(string json, string where, out string refusal)
            => UnitytkRecords.Read(UnitytkRecords.Rendering, json, CurrentVersion, Shape.Payload.Read, where, out refusal);

        /// <summary>Whether <paramref name="record"/> states its section <paramref name="section"/>.</summary>
        public static bool States(Shape.Payload record, string section) => Section(record, section) != null;

        /// <summary>
        /// The name <paramref name="record"/> states for <paramref name="setting"/> in its
        /// <paramref name="section"/>; <paramref name="policy"/> where it states none (or no string).
        /// </summary>
        public static string Text(Shape.Payload record, string section, string setting, string policy)
            => Section(record, section) is IDictionary<string, object> s && s.TryGetValue(setting, out object value) && value is string text
                ? text : policy;

        /// <summary>
        /// The number <paramref name="record"/> states for <paramref name="setting"/> in its
        /// <paramref name="section"/>; <paramref name="policy"/> where it states none (or no number).
        /// </summary>
        public static float Number(Shape.Payload record, string section, string setting, float policy)
            => Section(record, section) is IDictionary<string, object> s && s.TryGetValue(setting, out object value)
               && value is IConvertible number && !(value is string) && !(value is bool)
                ? Convert.ToSingle(number, CultureInfo.InvariantCulture) : policy;

        /// <summary>
        /// The section <paramref name="section"/> names, where the record states it: an empty one states it, each
        /// setting the policy's.
        /// </summary>
        static IDictionary<string, object> Section(Shape.Payload record, string section)
        {
            if (record == null) return null;
            return section switch
            {
                RenderingPolicy.Renderer.Section => record.renderer,
                RenderingPolicy.Environment.Section => record.environment,
                RenderingPolicy.KeyLight.Section => record.keyLight,
                RenderingPolicy.LightmappedMaterials.Section => record.lightmappedMaterials,
                _ => null,
            };
        }
    }
}
