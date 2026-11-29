using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Kernel.URP.Tests")]

namespace M3trik.Unitytk.Kernel.URP
{
    /// <summary>
    /// The ghost of URP's Lit (<see cref="MaterialWriter.GhostOf"/>, a <see cref="TwinState.Shaped"/> twin's shader),
    /// made on import from the project's own Lit (<see cref="Lit"/>), as the Lightmaps feature makes Baked Lit of it: the
    /// stub asset (<see cref="Stub"/>) imports as Lit made a ghost (<see cref="Derive"/>). Every other line is Lit's as
    /// installed, so a twin keeps every value, keyword and pass of its original's, and Lit's blend switch drives it. A
    /// Lit laid out otherwise (no anchor it inserts at) fails the import, naming the file and URP's version, and a shaped
    /// ghost then fades evenly.
    /// </summary>
    /// <remarks>
    /// Prior art: the Lightmaps feature's <c>BakedLitImporter</c> (a <c>ScriptedImporter</c> writing a shader's source
    /// from Lit's, <c>ShaderUtil.CreateShaderAsset(context, source, false)</c> recording its includes as the import's
    /// dependencies), whose remarks weigh a copy of Lit shipped in the package (pinned to one URP) and a Shader Graph
    /// (no way into the forward pass) and take neither; so neither is taken here.
    /// </remarks>
    [ScriptedImporter(Version, Extension, ImportQueueOffset)]
    public sealed class GhostLitImporter : ScriptedImporter
    {
        /// <summary>Bump when what the import makes of Lit changes.</summary>
        const int Version = 1;

        /// <summary>Ahead of the assets whose import reads it (a twins table's templates), as Baked Lit's import is.</summary>
        const int ImportQueueOffset = -1000;

        /// <summary>The stub's extension: the asset this importer makes Lit's ghost of.</summary>
        internal const string Extension = "ghostlit";

        /// <summary>The stub asset, which imports as Lit's ghost (its main object the shader).</summary>
        internal const string Stub = "Packages/com.m3trik.unitytk/Kernel/URP/GhostLit.ghostlit";

        /// <summary>URP's Lit as the project installs it: what its ghost is made of.</summary>
        internal const string Lit = "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";

        /// <summary>The ghost's own code (its grade, its fragment and its depth pass), included in its passes.</summary>
        internal const string Code = "Packages/com.m3trik.unitytk/Kernel/Runtime/Ghost.hlsl";

        // Where it inserts: the shader's name, its properties, its forward pass's opening, fragment and include of
        // LitForwardPass.hlsl.
        static readonly Regex Name = new Regex("^(\\s*Shader\\s+)\"([^\"]+)\"", RegexOptions.Multiline);
        static readonly Regex Opening = new Regex("^[ \\t]*Pass[ \\t]*\\r?$", RegexOptions.Multiline);
        const string Properties = "Properties";
        const string ForwardPass = "Name \"ForwardLit\"";
        const string ForwardFragment = "#pragma fragment LitPassFragment";
        const string ForwardInclude = "#include \"Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl\"";

        /// <inheritdoc/>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            ctx.DependsOnSourceAsset(Lit);
            string made = Derive(File.ReadAllText(Path.GetFullPath(Lit)), out string missing);
            if (made == null)
            {
                ctx.LogImportError(Refusal(missing, UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Lit)?.version));
                return;
            }
            Shader shader = ShaderUtil.CreateShaderAsset(ctx, made, false);
            ctx.AddObjectToAsset("shader", shader);
            ctx.SetMainObject(shader);
        }

        /// <summary>
        /// The ghost of a shader made of URP's Lit (<paramref name="source"/>: its text, Lit's own or one made of it, as
        /// Baked Lit is): renamed <see cref="MaterialWriter.GhostOf"/> its name, the ghost's values among its properties, a
        /// depth pass before its forward pass (<c>SRPDefaultUnlit</c>, which URP draws ahead of an object's forward pass),
        /// and that pass's fragment graded (<see cref="Code"/>'s <c>GhostPassFragment</c>, over Lit's own). Null where an
        /// anchor is not found, <paramref name="missing"/> naming it.
        /// </summary>
        /// <param name="source">The shader's source.</param>
        /// <param name="missing">What is not in it, where it returns null.</param>
        public static string Derive(string source, out string missing)
        {
            missing = null;
            if (source == null) throw new ArgumentNullException(nameof(source));
            Match named = Name.Match(source);
            int properties = source.IndexOf(Properties, StringComparison.Ordinal);
            int open = properties < 0 ? -1 : source.IndexOf('{', properties);
            int pass = source.IndexOf(ForwardPass, StringComparison.Ordinal);
            int end = pass < 0 ? -1 : source.IndexOf("ENDHLSL", pass, StringComparison.Ordinal);
            int fragment = pass < 0 ? -1 : source.IndexOf(ForwardFragment, pass, StringComparison.Ordinal);
            int include = pass < 0 ? -1 : source.IndexOf(ForwardInclude, pass, StringComparison.Ordinal);
            Match opening = null;
            if (pass >= 0)
                foreach (Match m in Opening.Matches(source.Substring(0, pass))) opening = m;
            if (!named.Success) missing = "its name (Shader \"...\")";
            else if (open < 0 || open > pass) missing = "its properties";
            else if (pass < 0 || opening == null) missing = $"its forward pass ({ForwardPass})";
            else if (fragment < 0 || fragment > end) missing = $"its forward pass's {ForwardFragment}";
            else if (include < 0 || include > end) missing = $"its forward pass's {ForwardInclude}";
            if (missing != null) return null;

            string newline = source.Contains("\r\n") ? "\r\n" : "\n";
            string made = source;
            // From the last anchor to the first, so each earlier one stands where it was found.
            string indent = Indent(made, include);
            int afterInclude = made.IndexOf('\n', include) + 1;
            made = made.Insert(afterInclude, $"{indent}#include \"{Code}\"{newline}");
            made = made.Insert(include, $"#ifndef REQUIRES_WORLD_SPACE_POS_INTERPOLATOR{newline}{indent}" +
                                        $"#define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR{newline}{indent}#endif{newline}{indent}");
            made = made.Remove(fragment, ForwardFragment.Length).Insert(fragment, "#pragma fragment GhostPassFragment");
            made = made.Insert(opening.Index, DepthPass(Indent(made, opening.Index + opening.Value.IndexOf('P')), newline));
            string inside = Indent(made, open) + "    ";
            made = made.Insert(open + 1, newline +
                $"{inside}[HideInInspector] _GhostRim(\"Ghost Rim (its opacity over the middle's)\", Float) = 1.0{newline}" +
                $"{inside}[HideInInspector] _GhostFalloff(\"Ghost Falloff (the share of the way in from its rim)\", Float) = 0.5{newline}" +
                $"{inside}[HideInInspector] _GhostDepth(\"Ghost Nearest Surface Alone (depth first)\", Float) = 0.0");
            Group name = named.Groups[2];
            return made.Substring(0, name.Index) + MaterialWriter.GhostOf(name.Value) + made.Substring(name.Index + name.Length);
        }

        // The depth pass, its lines at indent.
        static string DepthPass(string indent, string newline)
        {
            string[] lines =
            {
                "Pass",
                "{",
                "    Name \"GhostDepth\"",
                "    Tags { \"LightMode\" = \"SRPDefaultUnlit\" }",
                "    ZWrite [_GhostDepth]",
                "    ColorMask 0",
                "    Cull [_Cull]",
                "",
                "    HLSLPROGRAM",
                "    #pragma target 2.0",
                "    #pragma vertex GhostDepthVertex",
                "    #pragma fragment GhostDepthFragment",
                "    #pragma multi_compile_instancing",
                "    #include_with_pragmas \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl\"",
                "    #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"",
                "    #define M3TRIK_GHOST_DEPTH_PASS",
                $"    #include \"{Code}\"",
                "    ENDHLSL",
                "}",
                "",
            };
            var text = new System.Text.StringBuilder();
            foreach (string line in lines) text.Append(line.Length > 0 ? indent + line : "").Append(newline);
            return text.ToString();
        }

        // The whitespace that starts the line at index, up to it.
        static string Indent(string text, int index)
        {
            int line = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
            int at = line;
            while (at < index && (text[at] == ' ' || text[at] == '\t')) at++;
            return text.Substring(line, at - line);
        }

        /// <summary>The import's error where <paramref name="missing"/> is not in Lit (URP <paramref name="version"/>).</summary>
        internal static string Refusal(string missing, string version)
            => $"Lit's ghost is made of URP's Lit ({Lit}, URP {version ?? "unknown"}), and {missing} is not in it: this URP " +
               "lays Lit out otherwise, so no ghost is made and a shaped ghost fades evenly. Update GhostLitImporter for it " +
               "(the Kernel's URP door).";
    }
}
