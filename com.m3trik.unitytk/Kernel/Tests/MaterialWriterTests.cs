using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Kernel.Tests
{
    /// <summary>
    /// The one material writer, row by row of the declared table: Built-in's
    /// Standard and Unlit shaders (in any project: they are always there), URP's Lit
    /// and Unlit (in the URP project; inconclusive in a Built-in one), and HDRP's row
    /// against stand-in shaders holding HDRP Lit's and Unlit's property names (no
    /// project here has HDRP), and the glTF and USD importers' shaders the same way. Each row: the base color, the mask with its occlusion,
    /// the normal map, emission above 1, the three alpha modes, double-sided, unlit,
    /// the UV transform, a complete state (nothing an earlier mapping left survives),
    /// and no write where there is no host or shader; and per row the effects' twins
    /// (blended, glowing with the emission map set aside, emitting with it kept), the
    /// original untouched, and a twin's values (alpha times the fade, the emission given).
    /// </summary>
    public class MaterialWriterTests
    {
        const string Folder = "Assets/UnitytkMaterialWriterTests";

        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var made in _made) Object.DestroyImmediate(made);
            _made.Clear();
            AssetDatabase.DeleteAsset(Folder);
        }

        T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        Material Blank() => Made(new Material(Shader.Find("Unlit/Color")) { name = "Written" });

        Texture2D Map(string name) => Made(new Texture2D(4, 4) { name = name });

        static void AssertColor(Color stored, Color linear, string why)
        {
            var encoded = MaterialColor.Encode(linear);
            Assert.That(new[] { stored.r, stored.g, stored.b, stored.a },
                        Is.EqualTo(new[] { encoded.r, encoded.g, encoded.b, encoded.a }).Within(1e-4f), why);
        }

        // What a property shows, linear: Unity converts a color on upload in a Linear project, but not one its shader
        // flags [HDR], which is shown as stored (rendered 2026-12-06: URP Lit's _EmissionColor at 0.25 shows 0.25, Standard's,
        // which has no flag, shows 0.05).
        static void AssertShows(Material m, string property, Color linear, string why)
        {
            bool hdr = (m.shader.GetPropertyFlags(m.shader.FindPropertyIndex(property)) & ShaderPropertyFlags.HDR) != 0;
            Color stored = m.GetColor(property);
            Color shown = hdr && QualitySettings.activeColorSpace == ColorSpace.Linear ? stored : MaterialColor.Decode(stored);
            Assert.That(new[] { shown.r, shown.g, shown.b }, Is.EqualTo(new[] { linear.r, linear.g, linear.b }).Within(1e-3f), why);
        }

        // -- Built-in --------------------------------------------------------------------

        [Test]
        public void Built_in_writes_standard_from_the_factors()
        {
            var m = Blank();
            var losses = new List<string>();
            var surface = new LitSurface { baseColor = new Color(0.25f, 0.5f, 0.75f, 0.6f), metallic = 0.3f, roughness = 0.4f, alpha = LitAlpha.Blend };
            Assert.That(MaterialWriter.Write(m, surface, RenderPipelineHosts.BuiltIn, losses), Is.True);
            Assert.That(m.shader.name, Is.EqualTo("Standard"));
            AssertColor(m.GetColor("_Color"), surface.baseColor, "the linear factor, encoded, its alpha the opacity");
            Assert.That(m.GetFloat("_Glossiness"), Is.EqualTo(0.6f).Within(1e-5f), "1 - roughness");
            float metal = QualitySettings.activeColorSpace == ColorSpace.Linear ? Mathf.LinearToGammaSpace(0.3f) : 0.3f;
            Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(metal).Within(1e-5f), "Standard's [Gamma] metal, encoded");
            Assert.That(m.GetFloat("_Mode"), Is.EqualTo(2f), "BLEND: Standard's Fade");
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
            Assert.That(m.IsKeywordEnabled("_METALLICGLOSSMAP"), Is.False, "no mask: the factors alone");
            Assert.That(losses, Is.Empty);
        }

        [Test]
        public void Built_in_binds_the_mask_as_its_metallic_and_occlusion_map()
        {
            var m = Blank();
            var mask = Map("Ball_ORM_MetallicSmoothness");
            var surface = new LitSurface { maskMap = mask, maskHasOcclusion = true };
            MaterialWriter.Write(m, surface, RenderPipelineHosts.BuiltIn);
            Assert.That(m.GetTexture("_MetallicGlossMap"), Is.SameAs(mask));
            Assert.That(m.IsKeywordEnabled("_METALLICGLOSSMAP"), Is.True);
            Assert.That(m.GetFloat("_GlossMapScale"), Is.EqualTo(1f), "smoothness is the map's alpha as packed");
            Assert.That(m.GetFloat("_SmoothnessTextureChannel"), Is.EqualTo(0f), "smoothness from the metallic map's alpha");
            Assert.That(m.GetTexture("_OcclusionMap"), Is.SameAs(mask), "occlusion read from the mask's G");
            Assert.That(m.GetFloat("_OcclusionStrength"), Is.EqualTo(1f));

            var noOcclusion = Blank();
            MaterialWriter.Write(noOcclusion, new LitSurface { maskMap = mask }, RenderPipelineHosts.BuiltIn);
            Assert.That(noOcclusion.GetTexture("_OcclusionMap"), Is.Null, "a mask with a white G binds no occlusion");
        }

        [Test]
        public void Built_in_cuts_out_a_mask_and_says_double_sided_is_lost()
        {
            var m = Blank();
            var losses = new List<string>();
            MaterialWriter.Write(m, new LitSurface { alpha = LitAlpha.Mask, alphaCutoff = 0.3f, doubleSided = true },
                                 RenderPipelineHosts.BuiltIn, losses);
            Assert.That(m.GetFloat("_Mode"), Is.EqualTo(1f), "Standard's Cutout");
            Assert.That(m.IsKeywordEnabled("_ALPHATEST_ON"), Is.True);
            Assert.That(m.GetFloat("_Cutoff"), Is.EqualTo(0.3f).Within(1e-6f));
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.AlphaTest));
            Assert.That(m.GetTag("RenderType", false), Is.EqualTo("TransparentCutout"));
            Assert.That(m.doubleSidedGI, Is.True);
            Assert.That(losses, Has.Some.Contains("double-sided"), "Standard draws its front faces alone");
        }

        [Test]
        public void Emission_above_one_is_kept_and_turned_on_and_none_turns_it_off()
        {
            var m = Blank();
            var glow = new Color(4f, 2f, 0.5f, 1f);
            var map = Map("Glow_Emissive");
            MaterialWriter.Write(m, new LitSurface { emission = glow, emissionMap = map }, RenderPipelineHosts.BuiltIn);
            AssertShows(m, "_EmissionColor", glow, "the HDR color, factor x strength");
            Assert.That(m.GetColor("_EmissionColor").r, Is.GreaterThan(1f), "above 1 kept");
            Assert.That(m.GetTexture("_EmissionMap"), Is.SameAs(map));
            Assert.That(m.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(m.globalIlluminationFlags, Is.EqualTo(MaterialWriter.Emitting));

            MaterialWriter.Write(m, new LitSurface(), RenderPipelineHosts.BuiltIn);
            Assert.That(m.IsKeywordEnabled("_EMISSION"), Is.False);
            Assert.That(m.GetTexture("_EmissionMap"), Is.Null, "the earlier map does not survive");
            Assert.That(m.globalIlluminationFlags, Is.EqualTo(MaterialGlobalIlluminationFlags.EmissiveIsBlack));
        }

        // A status light delivered dark lost its map, so the state that lit it showed a plain white disc.
        [Test]
        public void A_light_dark_at_rest_keeps_the_map_what_lights_it_shows_through()
        {
            var map = Map("Lamp_Emissive");
            foreach (IRenderPipelineHost host in new[] { RenderPipelineHosts.BuiltIn, RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn })
            {
                var m = Written(new LitSurface { emissionMap = map }, host);
                Assert.That(m.GetTexture(host.Lit.EmissionMap), Is.SameAs(map), host.Name);
                Assert.That(MaterialWriter.EmissionOf(m, host).maxColorComponent, Is.EqualTo(0f), host.Name + ": dark");
                Assert.That(m.globalIlluminationFlags, Is.EqualTo(MaterialGlobalIlluminationFlags.EmissiveIsBlack), host.Name);

                var lit = Made(MaterialWriter.Twin(m, TwinState.Emitting, host));
                Assert.That(lit.GetTexture(host.Lit.EmissionMap), Is.SameAs(map), host.Name + ": lit through its map");
                Assert.That(lit.IsKeywordEnabled(host.Lit.EmissionKeyword), Is.True, host.Name);
            }
        }

        [Test]
        public void Built_in_unlit_picks_its_shader_by_map_and_alpha_and_says_what_it_loses()
        {
            var map = Map("Sign_BaseColor");
            var m = Blank();
            var losses = new List<string>();
            MaterialWriter.Write(m, new LitSurface { unlit = true, baseMap = map, alpha = LitAlpha.Blend }, RenderPipelineHosts.BuiltIn, losses);
            Assert.That(m.shader.name, Is.EqualTo("Unlit/Transparent"));
            Assert.That(m.GetTexture("_MainTex"), Is.SameAs(map));
            Assert.That(losses, Is.Empty);

            MaterialWriter.Write(m, new LitSurface { unlit = true, baseMap = map, alpha = LitAlpha.Mask, alphaCutoff = 0.4f },
                                 RenderPipelineHosts.BuiltIn, losses);
            Assert.That(m.shader.name, Is.EqualTo("Unlit/Transparent Cutout"));
            Assert.That(m.GetFloat("_Cutoff"), Is.EqualTo(0.4f).Within(1e-6f));

            MaterialWriter.Write(m, new LitSurface { unlit = true, baseMap = map, baseColor = Color.red }, RenderPipelineHosts.BuiltIn, losses);
            Assert.That(m.shader.name, Is.EqualTo("Unlit/Texture"));
            Assert.That(losses, Has.Some.Contains("no tint"));

            losses.Clear();
            MaterialWriter.Write(m, new LitSurface { unlit = true, baseColor = new Color(0f, 1f, 0f, 0.5f), alpha = LitAlpha.Blend },
                                 RenderPipelineHosts.BuiltIn, losses);
            Assert.That(m.shader.name, Is.EqualTo("Unlit/Color"));
            AssertColor(m.GetColor("_Color"), new Color(0f, 1f, 0f, 0.5f), "its color");
            Assert.That(losses, Has.Some.Contains("draws opaque"));
        }

        [Test]
        public void The_uv_transform_tiles_every_map_it_binds_and_a_write_is_a_complete_state()
        {
            var m = Blank();
            var normal = Map("Ball_Normal");
            MaterialWriter.Write(m, new LitSurface { normalMap = normal, normalScale = 0.5f }, RenderPipelineHosts.BuiltIn);
            Assert.That(m.GetTexture("_BumpMap"), Is.SameAs(normal));
            Assert.That(m.GetFloat("_BumpScale"), Is.EqualTo(0.5f));
            Assert.That(m.IsKeywordEnabled("_NORMALMAP"), Is.True);

            var color = Map("Tile_BaseColor");
            MaterialWriter.Write(m, new LitSurface { baseMap = color, tiling = new Vector2(3f, 2f), offset = new Vector2(0.25f, -1.5f) },
                                 RenderPipelineHosts.BuiltIn);
            Assert.That(m.GetTextureScale("_MainTex"), Is.EqualTo(new Vector2(3f, 2f)));
            Assert.That(m.GetTextureOffset("_MainTex"), Is.EqualTo(new Vector2(0.25f, -1.5f)));
            Assert.That(m.GetTexture("_BumpMap"), Is.Null, "the earlier normal map does not survive");
            Assert.That(m.IsKeywordEnabled("_NORMALMAP"), Is.False);
        }

        [Test]
        public void With_no_base_map_the_base_property_still_carries_the_uv_transform()
        {
            // The pipeline's Lit reads one transform for every map, the base map's
            // (_MainTex_ST in Built-in, _BaseMap_ST in URP): a material with a normal map
            // alone tiles by it too.
            var m = Blank();
            var surface = new LitSurface { normalMap = Map("Tile_Normal"), tiling = new Vector2(3f, 2f), offset = new Vector2(0.5f, 0.25f) };
            Assert.That(MaterialWriter.Write(m, surface, RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn), Is.True);
            var table = (RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn).Lit;
            Assert.That(m.GetTexture(table.BaseMap), Is.Null, "no base map is bound");
            Assert.That(m.GetTextureScale(table.BaseMap), Is.EqualTo(new Vector2(3f, 2f)));
            Assert.That(m.GetTextureOffset(table.BaseMap), Is.EqualTo(new Vector2(0.5f, 0.25f)));
            Assert.That(m.GetTextureScale(table.NormalMap), Is.EqualTo(new Vector2(3f, 2f)));
        }

        [Test]
        public void No_host_or_no_shader_writes_nothing()
        {
            var m = Blank();
            Assert.That(MaterialWriter.Write(m, new LitSurface(), null), Is.False, "a pipeline no door serves");
            var missing = new PureRenderPipelineHost { Lit = LitTable.HighDefinition };
            Assert.That(MaterialWriter.Write(m, new LitSurface(), missing), Is.False, "HDRP's shaders are not in this project");
            Assert.That(m.shader.name, Is.EqualTo("Unlit/Color"), "untouched");
        }

        [Test]
        public void Equivalent_holds_a_written_material_to_what_a_second_write_makes()
        {
            var surface = new LitSurface { baseColor = Color.gray, emission = Color.red, alpha = LitAlpha.Mask };
            var a = Blank();
            var b = Blank();
            MaterialWriter.Write(a, surface, RenderPipelineHosts.BuiltIn);
            MaterialWriter.Write(b, surface, RenderPipelineHosts.BuiltIn);
            Assert.That(MaterialWriter.Equivalent(a, b), Is.True);
            surface.alphaCutoff = 0.9f;
            MaterialWriter.Write(b, surface, RenderPipelineHosts.BuiltIn);
            Assert.That(MaterialWriter.Equivalent(a, b), Is.False);
        }

        // -- URP ------------------------------------------------------------------------

        static IRenderPipelineHost Universal()
        {
            var host = RenderPipelineHosts.Current;
            Assume.That(host != null && host.Lit == LitTable.Universal, "URP's own host: the URP project's test");
            return host;
        }

        [Test]
        public void Urp_writes_its_lit_with_the_mask_occlusion_and_meta_pair()
        {
            var host = Universal();
            var m = Blank();
            var color = Map("Ball_BaseColor");
            var mask = Map("Ball_ORM_MetallicSmoothness");
            var normal = Map("Ball_Normal");
            var surface = new LitSurface
            {
                baseColor = new Color(0.8f, 0.2f, 0.1f, 1f), baseMap = color, maskMap = mask, maskHasOcclusion = true,
                normalMap = normal, emission = new Color(3f, 3f, 3f, 1f),
            };
            Assert.That(MaterialWriter.Write(m, surface, host), Is.True);
            Assert.That(m.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(m.GetFloat("_WorkflowMode"), Is.EqualTo(1f), "metallic");
            AssertColor(m.GetColor("_BaseColor"), surface.baseColor, "its base color");
            Assert.That(m.GetTexture("_BaseMap"), Is.SameAs(color));
            Assert.That(m.GetTexture("_MainTex"), Is.SameAs(color), "the hidden pair URP bakes lighting from");
            AssertColor(m.GetColor("_Color"), surface.baseColor, "the hidden pair's color");
            Assert.That(m.GetTexture("_MetallicGlossMap"), Is.SameAs(mask));
            Assert.That(m.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), Is.True);
            Assert.That(m.GetFloat("_Smoothness"), Is.EqualTo(1f), "scales the mask's alpha");
            Assert.That(m.GetTexture("_OcclusionMap"), Is.SameAs(mask));
            Assert.That(m.IsKeywordEnabled("_OCCLUSIONMAP"), Is.True);
            Assert.That(m.GetTexture("_BumpMap"), Is.SameAs(normal));
            Assert.That(m.IsKeywordEnabled("_NORMALMAP"), Is.True);
            Assert.That(m.IsKeywordEnabled("_EMISSION"), Is.True);
            AssertShows(m, "_EmissionColor", surface.emission, "shown as it is stated, above 1 too");
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.Geometry));
        }

        [Test]
        public void Urp_blends_cuts_and_draws_both_faces_by_its_own_switches()
        {
            var host = Universal();
            var m = Blank();
            MaterialWriter.Write(m, new LitSurface { alpha = LitAlpha.Blend, doubleSided = true }, host);
            Assert.That(m.GetFloat("_Surface"), Is.EqualTo(1f), "Transparent");
            Assert.That(m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), Is.True);
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
            Assert.That(m.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off));

            var losses = new List<string>();
            MaterialWriter.Write(m, new LitSurface { alpha = LitAlpha.Mask, alphaCutoff = 0.25f }, host, losses);
            Assert.That(m.GetFloat("_Surface"), Is.EqualTo(0f));
            Assert.That(m.GetFloat("_AlphaClip"), Is.EqualTo(1f));
            Assert.That(m.IsKeywordEnabled("_ALPHATEST_ON"), Is.True);
            Assert.That(m.GetFloat("_Cutoff"), Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.AlphaTest));
            Assert.That(m.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Back));
            Assert.That(losses, Is.Empty);
        }

        [Test]
        public void Urp_unlit_is_its_unlit_shader_tinted_and_blended()
        {
            var host = Universal();
            var m = Blank();
            var map = Map("Sign_BaseColor");
            var losses = new List<string>();
            MaterialWriter.Write(m, new LitSurface { unlit = true, baseMap = map, baseColor = new Color(1f, 0f, 0f, 0.5f), alpha = LitAlpha.Blend },
                                 host, losses);
            Assert.That(m.shader.name, Is.EqualTo("Universal Render Pipeline/Unlit"));
            Assert.That(m.GetTexture("_BaseMap"), Is.SameAs(map));
            Assert.That(m.GetFloat("_Surface"), Is.EqualTo(1f));
            Assert.That(losses, Is.Empty, "URP's Unlit tints and blends");
        }

        // -- HDRP: its row, against stand-ins holding HDRP's property names -----------------

        const string HdrpLit = "Hidden/UnitytkTests/HDRP Lit Stand-in";
        const string HdrpUnlit = "Hidden/UnitytkTests/HDRP Unlit Stand-in";

        // Its keywords declared, as the real shader's are: a material holds no keyword its shader lacks.
        static void StandIn(string name, string properties, params string[] keywords)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            string file = $"{Folder}/{Path.GetFileName(name).Replace(' ', '_')}.shader";
            File.WriteAllText(file, $"Shader \"{name}\" {{ Properties {{ {properties} }} SubShader {{ Pass {{ CGPROGRAM\n" +
                                    "#pragma vertex vert\n#pragma fragment frag\n" +
                                    string.Concat(keywords.Select(k => "#pragma shader_feature_local " + k + "\n")) +
                                    "float4 vert(float4 v : POSITION) : SV_POSITION { return v; }\n" +
                                    "fixed4 frag() : SV_Target { return 1; }\nENDCG } } }");
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
        }

        static PureRenderPipelineHost Hdrp()
        {
            StandIn(HdrpLit,
                "_BaseColor (\"c\", Color) = (1,1,1,1) _BaseColorMap (\"t\", 2D) = \"white\" {} _Metallic (\"f\", Float) = 0 " +
                "_Smoothness (\"f\", Float) = 0.5 _MaskMap (\"t\", 2D) = \"white\" {} _MetallicRemapMin (\"f\", Float) = 0.2 " +
                "_MetallicRemapMax (\"f\", Float) = 0.8 _SmoothnessRemapMin (\"f\", Float) = 0.2 _SmoothnessRemapMax (\"f\", Float) = 0.8 " +
                "_AORemapMin (\"f\", Float) = 0.2 _AORemapMax (\"f\", Float) = 0.8 _NormalMap (\"t\", 2D) = \"bump\" {} " +
                "_NormalScale (\"f\", Float) = 1 [HDR] _EmissiveColor (\"c\", Color) = (0,0,0,1) _EmissiveColorMap (\"t\", 2D) = \"white\" {} " +
                "_UseEmissiveIntensity (\"f\", Float) = 1 _AlphaCutoffEnable (\"f\", Float) = 0 _AlphaCutoff (\"f\", Float) = 0.5 " +
                "_CullMode (\"f\", Float) = 2 _DoubleSidedEnable (\"f\", Float) = 0",
                "_MASKMAP", "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_EMISSIVE_COLOR_MAP", "_ALPHATEST_ON", "_DOUBLESIDED_ON");
            StandIn(HdrpUnlit,
                "_UnlitColor (\"c\", Color) = (1,1,1,1) _UnlitColorMap (\"t\", 2D) = \"white\" {} _AlphaCutoffEnable (\"f\", Float) = 0 " +
                "_AlphaCutoff (\"f\", Float) = 0.5 _CullMode (\"f\", Float) = 2 _DoubleSidedEnable (\"f\", Float) = 0",
                "_ALPHATEST_ON", "_DOUBLESIDED_ON");
            Assert.That(Shader.Find(HdrpLit), Is.Not.Null, "the stand-in imported");
            return new PureRenderPipelineHost("HDRP-like") { Lit = LitTable.HighDefinition.WithShaders(HdrpLit, HdrpUnlit) };
        }

        [Test]
        public void Hdrps_row_binds_its_mask_map_normal_emission_clip_and_faces()
        {
            var host = Hdrp();
            var m = Blank();
            var color = Map("Ball_BaseColor");
            var mask = Map("Ball_ORM_MetallicSmoothness");
            var normal = Map("Ball_Normal");
            var surface = new LitSurface
            {
                baseColor = new Color(0.5f, 0.5f, 0.5f, 1f), baseMap = color, maskMap = mask, maskHasOcclusion = true,
                normalMap = normal, normalScale = 0.7f, emission = new Color(5f, 0f, 0f, 1f), alpha = LitAlpha.Mask,
                alphaCutoff = 0.35f, doubleSided = true,
            };
            Assert.That(MaterialWriter.Write(m, surface, host), Is.True);
            Assert.That(m.shader.name, Is.EqualTo(HdrpLit));
            Assert.That(m.GetTexture("_BaseColorMap"), Is.SameAs(color));
            Assert.That(m.GetTexture("_MaskMap"), Is.SameAs(mask), "HDRP's mask map is Unity's layout exactly");
            Assert.That(m.IsKeywordEnabled("_MASKMAP"), Is.True);
            foreach (string remap in new[] { "_MetallicRemap", "_SmoothnessRemap", "_AORemap" })
            {
                Assert.That(m.GetFloat(remap + "Min"), Is.EqualTo(0f), remap + " at identity");
                Assert.That(m.GetFloat(remap + "Max"), Is.EqualTo(1f), remap + " at identity");
            }
            Assert.That(m.GetTexture("_NormalMap"), Is.SameAs(normal));
            Assert.That(m.GetFloat("_NormalScale"), Is.EqualTo(0.7f).Within(1e-6f));
            Assert.That(m.IsKeywordEnabled("_NORMALMAP") && m.IsKeywordEnabled("_NORMALMAP_TANGENT_SPACE"), Is.True);
            AssertShows(m, "_EmissiveColor", surface.emission, "shown as it is stated, above 1 too");
            Assert.That(m.GetFloat("_UseEmissiveIntensity"), Is.EqualTo(0f), "the color carries the intensity");
            Assert.That(m.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "a keyword for the map alone, and it has none");
            Assert.That(m.GetFloat("_AlphaCutoffEnable"), Is.EqualTo(1f));
            Assert.That(m.GetFloat("_AlphaCutoff"), Is.EqualTo(0.35f).Within(1e-6f));
            Assert.That(m.IsKeywordEnabled("_ALPHATEST_ON"), Is.True);
            Assert.That(m.GetFloat("_CullMode"), Is.EqualTo((float)CullMode.Off));
            Assert.That(m.GetFloat("_DoubleSidedEnable"), Is.EqualTo(1f));
            Assert.That(m.IsKeywordEnabled("_DOUBLESIDED_ON"), Is.True);
            Assert.That(host.Blended, Has.Count.EqualTo(1).And.Contains((m, false)), "the host's switch, opaque");
            Assert.That(m.renderQueue, Is.EqualTo((int)RenderQueue.AlphaTest));
        }

        [Test]
        public void Hdrps_row_writes_unlit_to_its_own_color_and_map()
        {
            var host = Hdrp();
            var m = Blank();
            var map = Map("Sign_BaseColor");
            MaterialWriter.Write(m, new LitSurface { unlit = true, baseMap = map, baseColor = Color.green, alpha = LitAlpha.Blend }, host);
            Assert.That(m.shader.name, Is.EqualTo(HdrpUnlit));
            Assert.That(m.GetTexture("_UnlitColorMap"), Is.SameAs(map));
            AssertColor(m.GetColor("_UnlitColor"), Color.green, "its color");
            Assert.That(host.Blended, Has.Some.EqualTo((m, true)), "blended through the host's switch");
        }

        // -- the effects' twins ------------------------------------------------------------

        Material Written(LitSurface surface, IRenderPipelineHost host)
        {
            var m = Blank();
            Assert.That(MaterialWriter.Write(m, surface, host), Is.True);
            return m;
        }

        [Test]
        public void Built_in_twins_blend_glow_and_emit_by_their_own_switches_the_original_untouched()
        {
            var host = RenderPipelineHosts.BuiltIn;
            var map = Map("Glow_Emissive");
            var original = Written(new LitSurface { emission = Color.white, emissionMap = map }, host);
            Assert.That(MaterialWriter.Twin(original, TwinState.None, host), Is.Null, "at rest the original is its own");

            var faded = Made(MaterialWriter.Twin(original, TwinState.Blended, host));
            Assert.That(faded.name, Is.EqualTo("Written (Blended)"));
            Assert.That(faded.GetFloat("_Mode"), Is.EqualTo(2f), "the Standard inspector's Fade");
            Assert.That(faded.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
            Assert.That(faded.GetFloat("_ZWrite"), Is.EqualTo(0f));
            Assert.That(faded.GetTexture("_EmissionMap"), Is.SameAs(map), "a fade keeps the map");

            var glowing = Made(MaterialWriter.Twin(original, TwinState.Glowing | TwinState.Emitting, host));
            Assert.That(glowing.name, Is.EqualTo("Written (Glowing)"), "a glow takes an emission's place");
            Assert.That(glowing.GetTexture("_EmissionMap"), Is.Null, "the map set aside");
            Assert.That(glowing.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(glowing.renderQueue, Is.EqualTo(original.renderQueue), "opaque still");

            var emitting = Made(MaterialWriter.Twin(original, TwinState.Emitting | TwinState.Blended, host));
            Assert.That(emitting.name, Is.EqualTo("Written (Blended+Emitting)"));
            Assert.That(emitting.GetTexture("_EmissionMap"), Is.SameAs(map), "an emission keeps its map");

            Assert.That(original.GetFloat("_Mode"), Is.EqualTo(0f), "the original is never changed");
            Assert.That(original.GetTexture("_EmissionMap"), Is.SameAs(map));
            Assert.That(original.renderQueue, Is.LessThan((int)RenderQueue.Transparent));
            Assert.That(MaterialWriter.EmissionMapped(original, host), Is.True);
            Assert.That(MaterialWriter.EmissionOf(original, host).r, Is.EqualTo(1f).Within(1e-4f), "its uniform emission, linear");
        }

        [Test]
        public void A_twins_values_are_its_originals_alpha_times_the_fade_and_the_emission_given()
        {
            var host = RenderPipelineHosts.BuiltIn;
            var original = Written(new LitSurface { baseColor = new Color(0.2f, 0.4f, 0.6f, 0.8f), alpha = LitAlpha.Opaque }, host);
            var twin = Made(MaterialWriter.Twin(original, TwinState.Blended | TwinState.Glowing, host));
            MaterialWriter.SetTwinValues(twin, original, host, 0.5f, new Color(2f, 1f, 0f, 1f));
            Color stored = original.GetColor("_Color");
            Assert.That(twin.GetColor("_Color").a, Is.EqualTo(stored.a * 0.5f).Within(1e-5f), "the original's alpha times the fade");
            Assert.That(twin.GetColor("_Color").r, Is.EqualTo(stored.r).Within(1e-5f), "its color kept");
            AssertShows(twin, "_EmissionColor", new Color(2f, 1f, 0f, 1f), "the emission given");
            Assert.That(original.GetColor("_Color").a, Is.EqualTo(stored.a), "the original untouched");
        }

        // A full highlight's glow added to a red door read pink (walked 2026-11-28): drawn neutral, the glow reads as its own color.
        [Test]
        public void A_neutral_twin_shows_a_neutral_base_and_its_originals_again_when_not()
        {
            var host = RenderPipelineHosts.BuiltIn;
            Texture2D paint = Map("Paint");
            var original = Written(new LitSurface { baseColor = new Color(0.8f, 0.1f, 0.1f, 0.9f), baseMap = paint, alpha = LitAlpha.Blend }, host);
            var twin = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
            Color stored = original.GetColor("_Color");
            MaterialWriter.SetTwinValues(twin, original, host, 1f, new Color(0f, 0f, 1f, 1f), neutral: true);
            Color neutral = twin.GetColor("_Color");
            Assert.That((neutral.r, neutral.g, neutral.b), Is.EqualTo((MaterialWriter.NeutralColor.r, MaterialWriter.NeutralColor.g, MaterialWriter.NeutralColor.b)),
                        "a neutral base");
            Assert.That(neutral.a, Is.EqualTo(stored.a).Within(1e-5f), "its own opacity kept");
            Assert.That(twin.GetTexture("_MainTex"), Is.Null, "its map set aside");
            MaterialWriter.SetTwinValues(twin, original, host, 1f, new Color(0f, 0f, 1f, 1f));
            Assert.That(twin.GetColor("_Color"), Is.EqualTo(stored).Using(new UnityEngine.TestTools.Utils.ColorEqualityComparer(1e-4f)), "its own color again");
            Assert.That(twin.GetTexture("_MainTex"), Is.SameAs(paint), "and its own map");
            Assert.That(original.GetTexture("_MainTex"), Is.SameAs(paint), "the original untouched");
        }

        // scripts-a6's frames (2026-11-29): a neutral highlight easing out went gray, then its own color in one frame. A
        // neutral base is a share: its color that far from the original's to the neutral gray, its map kept until it is
        // wholly neutral (a twin cannot weigh a map: it goes once the color has).
        [Test]
        public void A_twin_part_way_neutral_shows_its_color_part_way_to_gray_and_keeps_its_map_until_wholly_neutral()
        {
            var host = RenderPipelineHosts.BuiltIn;
            Texture2D paint = Map("Paint");
            var original = Written(new LitSurface { baseColor = new Color(0.8f, 0.1f, 0.1f, 0.9f), baseMap = paint, alpha = LitAlpha.Blend }, host);
            var twin = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
            Color stored = original.GetColor("_Color");
            MaterialWriter.SetTwinValues(twin, original, host, 1f, new Color(0f, 0f, 1f, 1f), 0.5f);
            Color half = twin.GetColor("_Color");
            Assert.That(half.r, Is.EqualTo((stored.r + MaterialWriter.NeutralColor.r) / 2f).Within(1e-4f), "half way to gray");
            Assert.That(half.g, Is.EqualTo((stored.g + MaterialWriter.NeutralColor.g) / 2f).Within(1e-4f));
            Assert.That(half.a, Is.EqualTo(stored.a).Within(1e-5f), "its own opacity kept");
            Assert.That(twin.GetTexture("_MainTex"), Is.SameAs(paint), "its map kept part way");
            MaterialWriter.SetTwinValues(twin, original, host, 1f, new Color(0f, 0f, 1f, 1f), 1f);
            Assert.That(twin.GetTexture("_MainTex"), Is.Null, "wholly neutral: its map set aside");
            MaterialWriter.SetTwinValues(twin, original, host, 1f, new Color(0f, 0f, 1f, 1f), 0f);
            Assert.That(twin.GetColor("_Color"), Is.EqualTo(stored).Using(new UnityEngine.TestTools.Utils.ColorEqualityComparer(1e-4f)), "none: its own");
            Assert.That(twin.GetTexture("_MainTex"), Is.SameAs(paint));
        }

        // The user, 2026-11-28: a ghost "from the center ... the edges of the door remain somewhat opaque", its inner
        // geometry optionally hidden. Its twin is the pipeline's Lit wrapped, every value kept; another shader is not wrapped.
        [Test]
        public void A_shaped_twin_wears_its_shaders_ghost_every_value_kept_and_a_shader_with_none_fades_evenly()
        {
            var host = RenderPipelineHosts.BuiltIn;
            var original = Written(new LitSurface { baseColor = new Color(0.8f, 0.1f, 0.1f, 1f), baseMap = Map("Paint") }, host);
            Assert.That(MaterialWriter.Normalized(TwinState.Shaped), Is.EqualTo(TwinState.Shaped | TwinState.Blended),
                        "a shaped see-through is a blended one");
            var losses = new List<string>();
            var shaped = Made(MaterialWriter.Twin(original, TwinState.Shaped, host, losses));
            Assert.That(shaped.shader.name, Is.EqualTo(MaterialWriter.GhostOf("Standard")), "Standard's ghost");
            Assert.That(shaped.name, Is.EqualTo("Written (Shaped)"));
            Assert.That(losses, Is.Empty, string.Join("; ", losses));
            Assert.That(shaped.GetTexture("_MainTex"), Is.SameAs(original.GetTexture("_MainTex")), "every value its original's");
            Assert.That(shaped.GetColor("_Color"), Is.EqualTo(original.GetColor("_Color")));
            Assert.That(shaped.renderQueue, Is.EqualTo((int)RenderQueue.Transparent), "blended by the pipeline's own switch");
            Assert.That(shaped.GetFloat("_Mode"), Is.EqualTo(2f), "the Standard inspector's Fade");
            var box = Matrix4x4.Scale(new Vector3(2f, 3f, 4f));
            MaterialWriter.SetShape(shaped, box, 1.7f, 0.4f, nearest: true);
            Assert.That((shaped.GetFloat("_GhostRim"), shaped.GetFloat("_GhostFalloff"), shaped.GetFloat("_GhostDepth")),
                        Is.EqualTo((1.7f, 0.4f, 1f)), "its rim over its middle, its grade's reach, its nearest surface alone");
            Assert.That(shaped.GetMatrix("_GhostSpace"), Is.EqualTo(box), "its box");
            Assert.That(original.shader.name, Is.EqualTo("Standard"), "the original untouched");

            var sign = Made(new Material(Shader.Find("Unlit/Color")) { name = "Sign" });
            var evenly = Made(MaterialWriter.Twin(sign, TwinState.Shaped, host, losses));
            Assert.That(evenly.shader, Is.SameAs(sign.shader), "a shader it does not wrap is kept");
            Assert.That(losses, Has.Some.Contains("has no ghost"), "and said");
        }

        [Test]
        public void A_twin_is_one_whether_the_editor_validated_its_original_or_not_and_its_validation_keeps_it()
        {
            // Built-in's Default-Material ships RealtimeEmissive | EmissiveIsBlack with no _EMISSION, which the editor's
            // validation of a material asset (Standard's inspector, on the asset's first property read) turns into
            // emission on; a material in memory is never validated. A twin states no emission one way, so neither counts.
            var host = RenderPipelineHosts.BuiltIn;
            var shipped = Made(new Material(Shader.Find("Standard"))
            {
                name = "Shipped",
                globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive | MaterialGlobalIlluminationFlags.EmissiveIsBlack,
            });
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(Folder));
            var validated = new Material(shipped) { name = "Validated" };
            AssetDatabase.CreateAsset(validated, Folder + "/Validated.mat");
            validated.GetColor("_Color");  // its first read: the editor validates it
            Assume.That(validated.IsKeywordEnabled("_EMISSION"), "this editor validates a material asset on its first read");
            foreach (TwinState state in new[] { TwinState.Blended, TwinState.Glowing, TwinState.Blended | TwinState.Glowing })
            {
                Material twin = Made(MaterialWriter.Twin(shipped, state, host));
                Assert.That(MaterialWriter.Equivalent(Made(MaterialWriter.Twin(validated, state, host)), twin), Is.True,
                            $"{state}: one twin of the original, validated or not");
                Material kept = MaterialWriter.Twin(shipped, state, host);
                AssetDatabase.CreateAsset(kept, $"{Folder}/Kept {(int)state}.mat");
                kept.GetColor("_Color");  // kept as an asset, as a table keeps it: validated on its first read
                Assert.That(MaterialWriter.Equivalent(kept, twin), Is.True, $"{state}: its validation leaves the kept twin as made");
            }
            Material faded = Made(MaterialWriter.Twin(validated, TwinState.Blended, host));
            Assert.That(faded.IsKeywordEnabled("_EMISSION"), Is.False, "no emission shown, none stated");
            Assert.That(faded.globalIlluminationFlags, Is.EqualTo(MaterialGlobalIlluminationFlags.EmissiveIsBlack), "as a write states none");
        }

        // A glow at half its weight read brighter than half, and a blue one pale: the writer stored an emission encoded where
        // the shader shows it as stored.
        [Test]
        public void An_emission_shows_as_given_whether_its_shader_converts_the_color_or_not()
        {
            var glow = new Color(0.25f, 0.5f, 3f, 1f);
            foreach (string flag in new[] { "", "[HDR] " })
            {
                string name = "Hidden/UnitytkTests/Emission " + (flag == "" ? "Plain" : "HDR") + " Stand-in";
                StandIn(name, "_BaseColor (\"c\", Color) = (1,1,1,1) " + flag + "_EmissionColor (\"c\", Color) = (0,0,0,1)", "_EMISSION");
                var host = new PureRenderPipelineHost { Lit = LitTable.Universal };
                var original = Made(new Material(Shader.Find(name)) { name = "Lamp" });
                var twin = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
                MaterialWriter.SetTwinValues(twin, original, host, 1f, glow);
                AssertShows(twin, "_EmissionColor", glow, name);
                Color read = MaterialWriter.EmissionOf(twin, host);
                Assert.That(new[] { read.r, read.g, read.b }, Is.EqualTo(new[] { glow.r, glow.g, glow.b }).Within(1e-3f), name + ": read back as given");
            }
        }

        // A leaf cut out of its card faded by its cutoff, not its opacity: below it the whole card was clipped away, and
        // alpha-to-coverage dropped the rest.
        [Test]
        public void A_cut_out_material_fades_with_its_shape_kept()
        {
            var host = Universal();
            var leaf = Written(new LitSurface { alpha = LitAlpha.Mask, alphaCutoff = 0.4f, baseMap = Map("Leaf") }, host);
            Assert.That(leaf.GetFloat("_AlphaToMask"), Is.EqualTo(1f), "premise: a cut surface covers by its alpha");
            var faded = Made(MaterialWriter.Twin(leaf, TwinState.Blended, host));
            Assert.That(faded.GetFloat("_AlphaToMask"), Is.EqualTo(0f), "a blended one does not (URP's own inspector's rule)");
            MaterialWriter.SetTwinValues(faded, leaf, host, 0.25f, null);
            Assert.That(faded.GetFloat("_Cutoff"), Is.EqualTo(0.1f).Within(1e-5f), "its cutoff fades with its opacity: the same shape");
            MaterialWriter.SetTwinValues(faded, leaf, host, 1f, null);
            Assert.That(faded.GetFloat("_Cutoff"), Is.EqualTo(0.4f).Within(1e-5f));
        }

        // -- the shaders a project's glTF and USD importers give a model -----------------------

        const string GltfLit = "Hidden/UnitytkTests/glTF Lit Stand-in";
        const string UsdLit = "Hidden/UnitytkTests/USD Preview Stand-in";

        // glTF's own names, as the glTF importers' shaders spell them (glTFast 6.21's graph: each flag and keyword as there).
        static Material Gltf()
        {
            StandIn(GltfLit,
                "[MainColor] baseColorFactor (\"c\", Color) = (1,1,1,1) [MainTexture] baseColorTexture (\"t\", 2D) = \"white\" {} " +
                "[HDR] emissiveFactor (\"c\", Color) = (0,0,0,1) emissiveTexture (\"t\", 2D) = \"white\" {}", "_EMISSIVE", "_EMISSION");
            return new Material(Shader.Find(GltfLit)) { name = "Lamp" };
        }

        // UsdPreviewSurface's, as Unity's USD importer spells them: its colors [HDR], its opacity a value of its own, and a
        // map's UsdUVTexture scale and bias beside it, the emission's strength in the scale.
        static Material Usd()
        {
            StandIn(UsdLit,
                "[HDR] _DiffuseColor (\"c\", Color) = (1,1,1,1) _DiffuseColorMap (\"t\", 2D) = \"white\" {} " +
                "_DiffuseTextureScale (\"v\", Vector) = (1,1,1,1) _DiffuseTextureBias (\"v\", Vector) = (0,0,0,0) " +
                "[HDR] _EmissiveColor (\"c\", Color) = (0,0,0,1) _EmissiveColorMap (\"t\", 2D) = \"white\" {} " +
                "_EmissiveTextureScale (\"v\", Vector) = (1,1,1,1) _EmissiveTextureBias (\"v\", Vector) = (0,0,0,0) " +
                "_Opacity (\"f\", Float) = 1", "_EMISSION");
            return new Material(Shader.Find(UsdLit)) { name = "Lamp" };
        }

        // LEDs and highlights stayed dark on a GLB's model: the pipeline's table names none of its shader's slots.
        [Test]
        public void A_gltf_importers_material_glows_emits_and_fades_by_the_standards_names()
        {
            var host = new PureRenderPipelineHost { Lit = LitTable.Universal };
            var original = Made(Gltf());
            var map = Map("Lamp_Emissive");
            original.SetColor("baseColorFactor", new Color(0.5f, 0.5f, 0.5f, 0.8f));
            original.SetColor("emissiveFactor", new Color(0.5f, 0.25f, 0f, 1f));
            original.SetTexture("emissiveTexture", map);
            Assert.That(MaterialWriter.EmissionOf(original, host), Is.EqualTo(Color.black), "its keyword off: it emits nothing");
            original.EnableKeyword("_EMISSIVE");
            Assert.That(MaterialWriter.EmissionOf(original, host).r, Is.EqualTo(0.5f).Within(1e-4f), "its factor, as the shader shows it");
            Assert.That(MaterialWriter.EmissionMapped(original, host), Is.True);

            var losses = new List<string>();
            var glowing = Made(MaterialWriter.Twin(original, TwinState.Blended | TwinState.Glowing, host, losses));
            Assert.That(losses, Is.Empty, string.Join("; ", losses));
            Assert.That(glowing.IsKeywordEnabled("_EMISSIVE"), Is.True, "its shader's own switch");
            Assert.That(glowing.GetTexture("emissiveTexture"), Is.Null, "the map set aside");
            MaterialWriter.SetTwinValues(glowing, original, host, 0.5f, new Color(0f, 0f, 2f, 1f), 1f);
            AssertShows(glowing, "emissiveFactor", new Color(0f, 0f, 2f, 1f), "the glow given");
            Assert.That(glowing.GetColor("baseColorFactor").a, Is.EqualTo(0.4f).Within(1e-4f), "its opacity times the fade");
            Assert.That(glowing.GetColor("baseColorFactor").g, Is.EqualTo(MaterialWriter.NeutralColor.g).Within(1e-4f), "neutral as asked");

            var emitting = Made(MaterialWriter.Twin(original, TwinState.Emitting, host));
            Assert.That(emitting.GetTexture("emissiveTexture"), Is.SameAs(map), "an emission keeps its map");
            StandIn("Hidden/UnitytkTests/glTF Unswitched Stand-in", "[HDR] emissiveFactor (\"c\", Color) = (0.5,0,0,1)");
            var unswitched = Made(new Material(Shader.Find("Hidden/UnitytkTests/glTF Unswitched Stand-in")));
            Assert.That(MaterialWriter.EmissionOf(unswitched, host).r, Is.EqualTo(0.5f).Within(1e-4f), "a shader with no such switch emits without one");
            // The glTF importer's shader for the Built-in pipeline switches its emission by Standard's keyword.
            StandIn("Hidden/UnitytkTests/glTF Built-in Stand-in", "baseColorFactor (\"c\", Color) = (1,1,1,1) [HDR] emissiveFactor (\"c\", Color) = (0.5,0,0,1)", "_EMISSION");
            var standard = Made(new Material(Shader.Find("Hidden/UnitytkTests/glTF Built-in Stand-in")));
            Assert.That(MaterialWriter.EmissionOf(standard, host), Is.EqualTo(Color.black), "off");
            Assert.That(Made(MaterialWriter.Twin(standard, TwinState.Glowing, host)).IsKeywordEnabled("_EMISSION"), Is.True, "on");
            var dark = Made(Gltf());
            Assert.That(Made(MaterialWriter.Twin(dark, TwinState.Blended, host)).IsKeywordEnabled("_EMISSIVE"), Is.False, "none shown, none stated");
        }

        [Test]
        public void A_usd_importers_material_glows_emits_and_fades_by_the_standards_names()
        {
            var host = new PureRenderPipelineHost { Lit = LitTable.Universal };
            var original = Made(Usd());
            var map = Map("Lamp_Emissive");
            var paint = Map("Lamp_Diffuse");
            original.SetTexture("_DiffuseColorMap", paint);
            original.SetVector("_DiffuseTextureScale", new Vector4(0.5f, 0.6f, 0.7f, 1f));
            original.SetFloat("_Opacity", 0.8f);
            original.SetColor("_EmissiveColor", Color.white);
            original.SetTexture("_EmissiveColorMap", map);
            original.SetVector("_EmissiveTextureScale", new Vector4(4f, 2f, 1f, 1f));
            original.SetVector("_EmissiveTextureBias", new Vector4(0.1f, 0.1f, 0.1f, 0f));
            Color own = MaterialWriter.EmissionOf(original, host);
            Assert.That(new[] { own.r, own.g, own.b }, Is.EqualTo(new[] { 4f, 2f, 1f }).Within(1e-4f), "its map's scale is its strength");

            var losses = new List<string>();
            var emitting = Made(MaterialWriter.Twin(original, TwinState.Emitting, host, losses));
            MaterialWriter.SetTwinValues(emitting, original, host, 1f, own);
            Assert.That(emitting.GetTexture("_EmissiveColorMap"), Is.SameAs(map), "an emission keeps its map");
            Color shown = emitting.GetColor("_EmissiveColor") * (Color)emitting.GetVector("_EmissiveTextureScale");
            Assert.That(new[] { shown.r, shown.g, shown.b }, Is.EqualTo(new[] { 4f, 2f, 1f }).Within(1e-3f), "its own emission shows as delivered, once");

            var glowing = Made(MaterialWriter.Twin(original, TwinState.Blended | TwinState.Glowing, host, losses));
            Assert.That(losses, Is.Empty, string.Join("; ", losses));
            MaterialWriter.SetTwinValues(glowing, original, host, 0.5f, new Color(0f, 0f, 2f, 1f), 1f);
            AssertShows(glowing, "_EmissiveColor", new Color(0f, 0f, 2f, 1f), "the glow given");
            Assert.That(glowing.GetTexture("_EmissiveColorMap"), Is.Null, "the map set aside");
            Assert.That(glowing.GetVector("_EmissiveTextureScale"), Is.EqualTo(Vector4.one), "its scale with it");
            Assert.That(glowing.GetVector("_EmissiveTextureBias"), Is.EqualTo(Vector4.zero), "and its bias");
            Assert.That(glowing.GetFloat("_Opacity"), Is.EqualTo(0.4f).Within(1e-4f), "its opacity, a value of its own, times the fade");
            AssertShows(glowing, "_DiffuseColor", MaterialColor.Decode(MaterialWriter.NeutralColor), "the same gray its other shaders show");
            Assert.That(glowing.GetTexture("_DiffuseColorMap"), Is.Null);
            Assert.That(glowing.GetVector("_DiffuseTextureScale"), Is.EqualTo(Vector4.one), "its map's scale set aside with it");
            MaterialWriter.SetTwinValues(glowing, original, host, 1f, new Color(0f, 0f, 2f, 1f));
            Assert.That(glowing.GetTexture("_DiffuseColorMap"), Is.SameAs(paint), "and back with it");
            Assert.That(glowing.GetVector("_DiffuseTextureScale"), Is.EqualTo(original.GetVector("_DiffuseTextureScale")));
            Assert.That(original.GetTexture("_EmissiveColorMap"), Is.SameAs(map), "the original untouched");
        }

        [Test]
        public void No_host_makes_no_twin()
        {
            var original = Blank();
            Assert.That(MaterialWriter.Twin(original, TwinState.Blended, null), Is.Null);
            Assert.That(MaterialWriter.Twin(original, TwinState.Blended, new PureRenderPipelineHost { Lit = null }), Is.Null);
        }

        [Test]
        public void Urp_twins_switch_its_surface_and_its_depth_prepass()
        {
            var host = Universal();
            var original = Written(new LitSurface(), host);
            var faded = Made(MaterialWriter.Twin(original, TwinState.Blended, host));
            Assert.That(faded.GetFloat("_Surface"), Is.EqualTo(1f), "Transparent");
            Assert.That(faded.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), Is.True);
            Assert.That(faded.GetShaderPassEnabled("DepthOnly"), Is.False, "no depth while blended");
            Assert.That(faded.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
            Assert.That(original.GetShaderPassEnabled("DepthOnly"), Is.True, "the original writes depth");
            var glowing = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
            Assert.That(glowing.IsKeywordEnabled("_EMISSION"), Is.True);
        }

        [Test]
        public void Hdrps_row_twins_set_its_emissive_map_aside_by_its_map_keyword()
        {
            var host = Hdrp();
            var map = Map("Glow_Emissive");
            var original = Written(new LitSurface { emission = Color.white, emissionMap = map }, host);
            Assert.That(original.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.True);
            var glowing = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
            Assert.That(glowing.GetTexture("_EmissiveColorMap"), Is.Null, "the map set aside");
            Assert.That(glowing.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "HDRP's keyword samples the map alone");
            var emitting = Made(MaterialWriter.Twin(original, TwinState.Emitting, host));
            Assert.That(emitting.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.True, "an emission keeps its map");
            var faded = Made(MaterialWriter.Twin(original, TwinState.Blended, host));
            Assert.That(host.Blended, Has.Some.EqualTo((faded, true)), "blended through the host's switch");
            MaterialWriter.SetTwinValues(glowing, original, host, 1f, new Color(0f, 3f, 0f, 1f));
            Assert.That(glowing.GetColor("_EmissiveColor").g, Is.GreaterThan(1f), "the emission color slot, above 1 kept");
        }

        // The one rule every writer of an emission keeps (a material's, a twin's, a plain glowing part's) had no test of its
        // own, nor HDRP's emitting twin of a material with no map.
        [Test]
        public void The_emission_switch_turns_its_keyword_on_by_its_rows_rule()
        {
            var builtIn = Written(new LitSurface(), RenderPipelineHosts.BuiltIn);
            Assert.That(builtIn.IsKeywordEnabled("_EMISSION"), Is.False, "premise: no emission written");
            MaterialWriter.SwitchEmission(builtIn, LitTable.BuiltIn, false);
            Assert.That(builtIn.IsKeywordEnabled("_EMISSION"), Is.True, "Built-in: an emission needs its keyword, mapped or not");

            var host = Hdrp();
            var hdrp = Written(new LitSurface(), host);
            MaterialWriter.SwitchEmission(hdrp, host.Lit, true);
            Assert.That(hdrp.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.True, "HDRP: a map to sample");
            MaterialWriter.SwitchEmission(hdrp, host.Lit, false);
            Assert.That(hdrp.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "no map: its keyword off");
            MaterialWriter.SwitchEmission(hdrp, null, true);
            Assert.That(hdrp.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "no table: nothing switched");
        }

        [Test]
        public void Hdrps_row_twins_of_a_material_with_no_emission_map_leave_its_map_keyword_off()
        {
            var host = Hdrp();
            var original = Written(new LitSurface { emission = Color.white }, host);
            var emitting = Made(MaterialWriter.Twin(original, TwinState.Emitting, host));
            Assert.That(emitting.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "an emission with no map: nothing to sample");
            Assert.That(emitting.globalIlluminationFlags, Is.EqualTo(MaterialWriter.Emitting));
            var glowing = Made(MaterialWriter.Twin(original, TwinState.Glowing, host));
            Assert.That(glowing.IsKeywordEnabled("_EMISSIVE_COLOR_MAP"), Is.False, "a glow samples no map");
        }

        // -- binding a mask alone ------------------------------------------------------------

        [Test]
        public void Bind_mask_binds_on_the_pipelines_lit_alone()
        {
            var m = Made(new Material(Shader.Find("Standard")));
            m.SetTextureScale("_MainTex", new Vector2(2f, 2f));
            var mask = Map("Ball_ORM_MetallicSmoothness");
            Assert.That(MaterialWriter.BindMask(m, mask, true, RenderPipelineHosts.BuiltIn), Is.True);
            Assert.That(m.GetTexture("_MetallicGlossMap"), Is.SameAs(mask));
            Assert.That(m.GetTexture("_OcclusionMap"), Is.SameAs(mask));
            Assert.That(m.GetTextureScale("_MetallicGlossMap"), Is.EqualTo(new Vector2(2f, 2f)), "the base map's tiling");
            Assert.That(MaterialWriter.BindMask(Blank(), mask, true, RenderPipelineHosts.BuiltIn), Is.False, "not on Standard");
        }
    }
}
