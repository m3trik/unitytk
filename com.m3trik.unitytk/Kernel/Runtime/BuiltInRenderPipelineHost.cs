using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// The Built-in render pipeline as unitytk's features ask it: the default
    /// <see cref="IRenderPipelineHost"/>, serving a project with no pipeline asset.
    /// </summary>
    /// <remarks>
    /// Prior art: the blend switch is the Standard shader inspector's own
    /// (<c>StandardShaderGUI.SetupMaterialWithBlendMode</c>, its Fade mode), which a
    /// script cannot call outside the editor (a Shader Graph's material: the graph's own inspector's); <c>Camera.Render</c> is the documented
    /// way to render a camera on demand in this pipeline.
    /// </remarks>
    public sealed class BuiltInRenderPipelineHost : IRenderPipelineHost
    {
        /// <inheritdoc/>
        public string Name => "Built-in";

        /// <inheritdoc/>
        public bool Serves(RenderPipelineAsset pipeline) => pipeline == null;

        /// <inheritdoc/>
        public LitTable Lit => LitTable.BuiltIn;

        /// <inheritdoc/>
        public string BaseColorProperty => Lit.BaseColor;

        /// <inheritdoc/>
        public string BaseMapProperty => Lit.BaseMap;

        /// <inheritdoc/>
        public string UnlitShader(bool blended) => blended ? Lit.UnlitBlended : Lit.Unlit;

        /// <inheritdoc/>
        public string LitShader => Lit.Lit;

        /// <inheritdoc/>
        public bool Draws(Shader shader) => RenderPipelineHosts.Tagged(shader, "");

        /// <inheritdoc/>
        public bool SetBlended(Material material, bool blended)
        {
            // The switch is four properties, and a shader holding them all is one the Standard
            // inspector's Fade drives: a custom shader with a _Mode but its blending written in
            // its passes would take the keyword, tag and queue with no blend to show for them.
            if (material != null && material.HasProperty("_BUILTIN_Surface")) return SetGraphBlended(material, blended);
            if (material == null || !material.HasProperty("_Mode") || !material.HasProperty("_SrcBlend")
                || !material.HasProperty("_DstBlend") || !material.HasProperty("_ZWrite")) return false;
            // Standard, Standard (Specular setup) and Autodesk Interactive: Fade, or Opaque.
            material.SetFloat("_Mode", blended ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)(blended ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetFloat("_DstBlend", (float)(blended ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_ZWrite", blended ? 0f : 1f);
            material.DisableKeyword("_ALPHATEST_ON");
            if (blended) material.EnableKeyword("_ALPHABLEND_ON");
            else material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetOverrideTag("RenderType", blended ? "Transparent" : "");
            material.renderQueue = blended ? (int)RenderQueue.Transparent : -1;
            return true;
        }

        // A Shader Graph's material that may override its surface (a USD importer's), as the graph's own inspector writes it
        // for this pipeline (Shader Graph's BuiltInBaseShaderGUI.SetupSurface): Transparent by alpha, or Opaque.
        static bool SetGraphBlended(Material material, bool blended)
        {
            bool clipped = material.HasProperty("_BUILTIN_AlphaClip") && material.GetFloat("_BUILTIN_AlphaClip") > 0.5f;
            void Set(string property, float value) { if (material.HasProperty(property)) material.SetFloat(property, value); }
            Set("_BUILTIN_Surface", blended ? 1f : 0f);
            Set("_BUILTIN_Blend", 0f);
            Set("_BUILTIN_SrcBlend", (float)(blended ? BlendMode.SrcAlpha : BlendMode.One));
            Set("_BUILTIN_DstBlend", (float)(blended ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            Set("_BUILTIN_ZWrite", blended ? 0f : 1f);
            if (blended) material.EnableKeyword("_BUILTIN_SURFACE_TYPE_TRANSPARENT");
            else material.DisableKeyword("_BUILTIN_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_BUILTIN_ALPHAPREMULTIPLY_ON");
            material.SetOverrideTag("RenderType", blended ? "Transparent" : clipped ? "TransparentCutout" : "Opaque");
            int queue = (int)(blended ? RenderQueue.Transparent : clipped ? RenderQueue.AlphaTest : RenderQueue.Geometry);
            material.renderQueue = queue + (material.HasProperty("_BUILTIN_QueueOffset") ? (int)material.GetFloat("_BUILTIN_QueueOffset") : 0);
            return true;
        }

        /// <inheritdoc/>
        /// <remarks>None: the Standard inspector's modes blend by alpha (Fade, Transparent) or cut, and the pipeline's
        /// unlit shaders blend by a state written in their passes.</remarks>
        public bool SetAdditive(Material material) => false;

        /// <inheritdoc/>
        public int DisplaySize => 0;

        /// <inheritdoc/>
        public System.IDisposable Display(Texture2D display, float scale, out string why, DisplayOptions options = null)
        {
            why = "the Built-in pipeline has no post-processing stack of its own to show a display transform through";
            return null;
        }

        /// <inheritdoc/>
        /// <remarks>Never: it has no rendering layers (a light's Culling Mask reads a renderer's GameObject layer, which is
        /// what its physics and cameras read too).</remarks>
        public bool LightsByLayer => false;

        /// <inheritdoc/>
        public uint LightLayers(Light light) => light == null ? 0u : uint.MaxValue;

        /// <inheritdoc/>
        public void Render(Camera camera, RenderTexture target)
        {
            RenderTexture was = camera.targetTexture;
            camera.targetTexture = target;
            try
            {
                camera.Render();
            }
            finally
            {
                camera.targetTexture = was;
            }
        }
    }
}
