using System.Collections.Generic;
using System.Runtime.CompilerServices;
using M3trik.Unitytk.Kernel;
using UnityEngine;

[assembly: InternalsVisibleTo("M3trik.Unitytk.Indicators.Tests")]

namespace M3trik.Unitytk.Indicators
{
    // The material a part this feature draws itself (an arrow, a ring) wears: a new one on the render pipeline's own Lit,
    // lit in a color, or glowing it as it is (a cue: what shows is its color, as a highlight's ring shows it, with nothing lit
    // or glinting over it). Its maker destroys it.
    internal static class PlainMaterial
    {
        // A new material named name on host's Lit (null host: the current pipeline's), lit in color or glowing it (Paint);
        // null, said once, where no host serves the pipeline, or the project (a player: its build) holds no such shader. The
        // shader by its host's name, as the material writer finds it, holds in a player too, where a primitive's material
        // is not the pipeline's (and an Unlit no scene material wears may be left out of a build).
        internal static Material Of(string name, Color color, bool glows = false, IRenderPipelineHost host = null)
        {
            if (host == null) host = RenderPipelineHosts.Current;
            Shader lit = host != null ? Shader.Find(host.LitShader) : null;
            if (lit == null)
            {
                Warn(host == null
                    ? $"no render-pipeline host serves the {RenderPipelineHosts.NameOf(null)} pipeline, so '{name}' has no material and is not drawn as it should be"
                    : $"the {host.Name} pipeline's Lit ('{host.LitShader}') is not in this project or build, so '{name}' has no material " +
                      "and is not drawn as it should be: include the shader (a material of the project's on it, or Always Included Shaders)");
                return null;
            }
            var made = new Material(lit) { name = name };
            Paint(made, color, glows, host);
            return made;
        }

        // Color material (its base color, by the names of host's Lit and Unlit; null host: the current one), or, where it
        // glows, have it glow that color as it is: its emission the color, switched on as the pipeline's Lit reads it
        // (MaterialWriter.SwitchEmission), none of it baked into a lightmap, its base black and its surface rough, so no light
        // lands on it or glints over it (lit and glowing twice its color, an arrow showed a pale cyan beside a ring's blue).
        // A slot its shader lacks is left out.
        internal static void Paint(Material material, Color color, bool glows = false, IRenderPipelineHost host = null)
        {
            if (material == null) return;
            LitTable table = (host ?? RenderPipelineHosts.Current)?.Lit;
            if (table == null) return;
            bool glowing = glows && Has(material, table.EmissionColor);
            Color lit = glowing ? Color.black : color;
            foreach (string property in new[] { table.BaseColor, table.MetaColor, table.UnlitColor })
                if (Has(material, property)) material.SetColor(property, lit);
            if (!glowing) return;
            if (Has(material, table.Smoothness)) material.SetFloat(table.Smoothness, 0f);
            MaterialWriter.SwitchEmission(material, table, Has(material, table.EmissionMap) && material.GetTexture(table.EmissionMap) != null);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            MaterialColor.Set(material, table.EmissionColor, MaterialColor.Decode(color));  // the light a highlight's glow of that color gives
        }

        static bool Has(Material material, string property) => property != null && material.HasProperty(property);

        // Each refusal said once a session (a part is made again each time it shows).
        static readonly HashSet<string> _warned = new HashSet<string>();

        // Unity's: with domain reload off as play mode starts, a static outlives edit mode: each is said again.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _warned.Clear();

        static void Warn(string message)
        {
            if (_warned.Add(message)) Debug.LogWarning("Indicators: " + message + ".");
        }
    }
}
