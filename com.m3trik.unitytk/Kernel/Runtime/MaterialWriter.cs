using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// The one material writer: puts a glTF 2.0 material (<see cref="LitSurface"/>) on
    /// the render pipeline's own Lit, or its Unlit for an unlit one, through the
    /// pipeline's row of the declared table (<see cref="IRenderPipelineHost.Lit"/>,
    /// <see cref="LitTable"/>) and its host's blend switch
    /// (<see cref="IRenderPipelineHost.SetBlended"/>). It writes a complete state --
    /// the shader, every map slot (cleared first), the values, keywords, alpha mode,
    /// faces and the maps' tiling -- so nothing an earlier mapping left behind survives,
    /// and it never assigns a shader of its own (but to a shaped ghost's twin, its shader's ghost,
    /// <see cref="GhostOf"/>) or a property block. What the target
    /// cannot show is said, one sentence each, in the losses a caller passes. It also
    /// makes a material's twins (<see cref="Twin"/>: its copy in a state an effect asks
    /// for -- blended, glowing or emitting -- by the pipeline's own switches) and writes
    /// their values (<see cref="SetTwinValues"/>), so an effect sets the pipeline's own
    /// Lit's properties, as a material's own inspector would.
    /// </summary>
    /// <remarks>
    /// Prior art: glTFast's material generators (<c>BuiltInMaterialGenerator</c>,
    /// <c>UniversalRPMaterialGenerator</c>, <c>HighDefinitionRPMaterialGenerator</c>)
    /// and UnityGLTF's importer map the same glTF model per pipeline, but onto shader
    /// graphs of their own (glTFast's glTF graphs, UnityGLTF's PBRGraph), which give a
    /// Unity user materials they would not recognize, a package dependency, and a
    /// shader every other material writer would have to learn; so neither is
    /// adopted now, and glTFast stays an opt-in door for reading GLB files, not built.
    /// This maps onto the pipeline's own Lit by the names its own inspectors write
    /// (Built-in's <c>StandardShaderGUI</c>, URP's <c>BaseShaderGUI</c> and
    /// <c>LitShader</c>, HDRP's <c>LitGUI</c>), as Unity's model importer does for the
    /// materials it maps itself, so SRP batching and the pipeline's tools keep working.
    /// </remarks>
    public static class MaterialWriter
    {
        /// <summary>
        /// The lightmap flags of a material that shows its emission. Unity 6.7 split the realtime flag in two, and its
        /// pipelines' validation of a material asset switches the emission keyword off without the new one, asked for
        /// by name so the package compiles in the editors before it.
        /// </summary>
        public static readonly MaterialGlobalIlluminationFlags Emitting = MaterialGlobalIlluminationFlags.RealtimeEmissive
            | (Enum.TryParse("RealtimeDirectEmission", out MaterialGlobalIlluminationFlags direct) ? direct : 0);

        /// <summary>
        /// Write <paramref name="surface"/> onto <paramref name="material"/>, on the lit
        /// or unlit shader <paramref name="host"/>'s pipeline names. Returns false, the
        /// material untouched, where there is no host (a pipeline no door serves), the
        /// host names no table, or the project lacks the shader.
        /// </summary>
        /// <param name="material">The material to write.</param>
        /// <param name="surface">What to write.</param>
        /// <param name="host">The render pipeline's host (<see cref="RenderPipelineHosts.Current"/>), or null.</param>
        /// <param name="losses">Where each thing the target cannot show is said (null: not said).</param>
        /// <exception cref="ArgumentNullException"><paramref name="material"/> or <paramref name="surface"/> is null.</exception>
        public static bool Write(Material material, LitSurface surface, IRenderPipelineHost host, ICollection<string> losses = null)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (surface == null) throw new ArgumentNullException(nameof(surface));
            LitTable table = host?.Lit;
            if (table == null) return false;
            string shaderName = surface.unlit ? UnlitShader(table, surface) : table.Lit;
            Shader shader = Shader.Find(shaderName);
            if (shader == null) return false;

            material.shader = shader;
            material.shaderKeywords = new string[0];
            ClearMaps(material);
            var mapped = new List<string>();

            Color baseColor = surface.baseColor;
            if (surface.alpha == LitAlpha.Opaque) baseColor.a = 1f;
            if (surface.unlit)
            {
                SetColor(material, table.UnlitColor ?? table.BaseColor, baseColor);
                SetMap(material, table.UnlitMap ?? table.BaseMap, surface.baseMap, mapped);
                bool tinted = baseColor.r < 0.999f || baseColor.g < 0.999f || baseColor.b < 0.999f;
                if (!table.UnlitTints && surface.baseMap != null && tinted)
                    losses?.Add($"{shader.name} takes no tint over its map: its color factor is not shown");
                if (shaderName == table.UnlitUntextured && surface.alpha != LitAlpha.Opaque)
                    losses?.Add($"{shader.name} draws opaque: its opacity is not shown");
            }
            else
            {
                foreach (var pair in table.Fixed) SetFloat(material, pair.Key, pair.Value);
                SetColor(material, table.BaseColor, baseColor);
                SetMap(material, table.BaseMap, surface.baseMap, mapped);
                SetColor(material, table.MetaColor, baseColor);
                SetMap(material, table.MetaMap, surface.baseMap, mapped);
                Scalar(material, table.Metallic, surface.metallic);
                SetFloat(material, table.Smoothness, 1f - surface.roughness);
                if (surface.maskMap != null) Mask(material, table, surface.maskMap, surface.maskHasOcclusion, mapped);
                if (surface.normalMap != null)
                {
                    SetMap(material, table.NormalMap, surface.normalMap, mapped);
                    SetFloat(material, table.NormalScale, surface.normalScale);
                    foreach (string keyword in table.NormalKeywords) material.EnableKeyword(keyword);
                }
                Emission(material, table, surface, mapped);
            }
            Alpha(material, table, host, surface, shaderName, losses);
            Faces(material, table, surface, losses);
            // The pipelines' Lit reads ONE transform for every map, the base map's
            // (_BaseMap_ST, _MainTex_ST): it is set whether a base map is bound or
            // not, or a material whose maps are all others loses its tiling.
            foreach (string property in new[] { table.BaseMap, table.MetaMap, table.UnlitMap })
                if (Has(material, property) && !mapped.Contains(property)) mapped.Add(property);
            foreach (string property in mapped)
            {
                material.SetTextureScale(property, surface.tiling);
                material.SetTextureOffset(property, surface.offset);
            }
            return true;
        }

        /// <summary>
        /// Bind <paramref name="mask"/>, a mask in Unity's layout (<see cref="MaskMap"/>),
        /// on <paramref name="material"/> as its pipeline's Lit reads it -- the metal and
        /// smoothness map, and its occlusion where <paramref name="occlusion"/> -- leaving
        /// the rest of the material as it is. Returns false, the material untouched, where
        /// there is no table or the material is not on the pipeline's Lit.
        /// </summary>
        /// <param name="host">The render pipeline's host (<see cref="RenderPipelineHosts.Current"/>), or null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="material"/> or <paramref name="mask"/> is null.</exception>
        public static bool BindMask(Material material, Texture mask, bool occlusion, IRenderPipelineHost host)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (mask == null) throw new ArgumentNullException(nameof(mask));
            LitTable table = host?.Lit;
            if (table == null || material.shader == null || material.shader.name != table.Lit) return false;
            var mapped = new List<string>();
            Mask(material, table, mask, occlusion, mapped);
            // The mask follows the base map's tiling, as every main map does.
            Vector2 tiling = Has(material, table.BaseMap) ? material.GetTextureScale(table.BaseMap) : Vector2.one;
            Vector2 offset = Has(material, table.BaseMap) ? material.GetTextureOffset(table.BaseMap) : Vector2.zero;
            foreach (string property in mapped)
            {
                material.SetTextureScale(property, tiling);
                material.SetTextureOffset(property, offset);
            }
            return true;
        }

        // -- the effects' twins ---------------------------------------------------------

        /// <summary>
        /// A twin of <paramref name="original"/> for <paramref name="state"/>: a copy that
        /// differs only by what the state switches, through the table its shader answers to
        /// (<see cref="LitTable.Of"/>: <paramref name="host"/>'s, or that of the importer that made it) and the host's blend switch -- blended for <see cref="TwinState.Blended"/> (a material
        /// already drawn in a transparent queue stays as it is), and for <see cref="TwinState.Shaped"/> drawn by its
        /// shader's ghost (<see cref="GhostOf"/>; one with none fades evenly, said in <paramref name="losses"/>), its
        /// emission on and its
        /// emission map set aside for <see cref="TwinState.Glowing"/>, its emission on and
        /// its map kept for <see cref="TwinState.Emitting"/> (<see cref="Normalized"/>: a
        /// glow takes the place of an emission). An effect instances it while the effect
        /// is active and puts the original back at rest; one made in the editor is the
        /// template whose shader variant a player build keeps. A twin that adds no emission
        /// to an original showing none states it off as <see cref="Write"/> does (its
        /// keyword off, EmissiveIsBlack), whatever flags the original holds: Built-in's
        /// Default-Material ships RealtimeEmissive and EmissiveIsBlack with no emission
        /// keyword, which the editor's validation of a material asset (its shader's
        /// inspector, on the asset's first property read) turns into emission on, so a twin
        /// copying them would differ by whether it or its original had been read yet.
        /// Returns null for <see cref="TwinState.None"/> (the original is its own), or where
        /// there is no host or the host names no table (a pipeline no door serves).
        /// </summary>
        /// <param name="original">The material as authored.</param>
        /// <param name="state">What the effect asks of it.</param>
        /// <param name="host">The render pipeline's host (<see cref="RenderPipelineHosts.Current"/>), or null.</param>
        /// <param name="losses">Where each thing the twin cannot show is said (null: not said).</param>
        /// <exception cref="ArgumentNullException"><paramref name="original"/> is null.</exception>
        public static Material Twin(Material original, TwinState state, IRenderPipelineHost host, ICollection<string> losses = null)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            LitTable table = LitTable.Of(original, host);
            state = Normalized(state);
            if (table == null || state == TwinState.None) return null;
            var twin = new Material(original) { name = $"{original.name} ({TwinLabel(state)})" };
            string shader = original.shader != null ? original.shader.name : "its shader";
            if ((state & TwinState.Shaped) != 0) Ghost(twin, losses);
            if ((state & TwinState.Blended) != 0 && twin.renderQueue <= (int)RenderQueue.GeometryLast
                && !host.SetBlended(twin, true))
                losses?.Add($"{shader} has no blend switch the {host.Name} pipeline's host knows: an opacity below 1 is not shown");
            if ((state & (TwinState.Glowing | TwinState.Emitting)) != 0)
            {
                bool glowing = (state & TwinState.Glowing) != 0;
                // What is written is the whole emission, its map's strength in it (EmissionOf), so the map is read as it is.
                if (Has(twin, table.EmissionMap) && table.Sampled.TryGetValue(table.EmissionMap, out (string scale, string bias) read))
                {
                    twin.SetVector(read.scale, Vector4.one);
                    if (glowing) twin.SetVector(read.bias, Vector4.zero);
                }
                if (glowing && Has(twin, table.EmissionMap)) twin.SetTexture(table.EmissionMap, null);
                SwitchEmission(twin, table, Has(twin, table.EmissionMap) && twin.GetTexture(table.EmissionMap) != null);
                twin.globalIlluminationFlags = Emitting;
                if (!Has(twin, table.EmissionColor))
                    losses?.Add($"{shader} has no emission color a table names (the {host.Name} pipeline's, glTF's, UsdPreviewSurface's): an added glow or emission is not shown");
            }
            else if (Has(twin, table.EmissionColor) && !EmissionMapped(twin, host) && EmissionOf(twin, host).maxColorComponent <= 0f)
            {
                EmissionOff(twin, table);
            }
            return twin;
        }

        /// <summary>
        /// Switch <paramref name="material"/>'s emission on as <paramref name="table"/>'s Lit reads it: its keyword on
        /// where emission needs one at all (Built-in's and URP's), or only where it samples a map
        /// (<see cref="LitTable.EmissionKeywordForMapOnly"/>, HDRP's: off where <paramref name="mapped"/> is not), so
        /// every writer of an emission (a material's, a twin's glow, a plain glowing part's) keeps the one rule.
        /// Its color and lightmap flags are the caller's.
        /// </summary>
        /// <param name="material">The material.</param>
        /// <param name="table">Its pipeline's Lit (null: nothing switched).</param>
        /// <param name="mapped">Whether it has an emission map bound.</param>
        public static void SwitchEmission(Material material, LitTable table, bool mapped)
        {
            string keyword = material == null ? null : EmissionSwitch(material, table);
            if (keyword == null) return;
            if (!table.EmissionKeywordForMapOnly || mapped) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }

        // The keyword material's shader turns its emission on by: the row's, or its other where the shader declares that one.
        static string EmissionSwitch(Material material, LitTable table)
        {
            if (table?.EmissionKeywordElse == null || Declares(material, table.EmissionKeyword)) return table?.EmissionKeyword;
            return Declares(material, table.EmissionKeywordElse) ? table.EmissionKeywordElse : table.EmissionKeyword;
        }

        static bool Declares(Material material, string keyword)
            => material.shader != null && material.shader.keywordSpace.FindKeyword(keyword).isValid;

        /// <summary>
        /// <paramref name="state"/> as a twin is made for it: a glow takes the place of an
        /// emission (both turn emission on; the glow also sets the map aside), so an effect
        /// keys its twins by this.
        /// </summary>
        public static TwinState Normalized(TwinState state)
        {
            if ((state & TwinState.Shaped) != 0) state |= TwinState.Blended;  // a shaped see-through is a blended one
            return (state & TwinState.Glowing) != 0 ? state & ~TwinState.Emitting : state;
        }

        /// <summary>What every shader's ghost is named under (<see cref="GhostOf"/>).</summary>
        public const string GhostPrefix = "Hidden/m3trik/Ghost/";

        /// <summary>
        /// The name of <paramref name="shader"/>'s ghost: the shader a shaped see-through's twin wears
        /// (<see cref="TwinState.Shaped"/>), the shader itself with its output's opacity graded from the part's middle to its
        /// rim and a depth pass before it, for a part drawn by its nearest surface alone. Built-in's Standard has one
        /// (<c>GhostStandard.shader</c>); URP's Lit, and every Lit made of it (the Lightmaps feature's Baked Lit), have one
        /// made of the project's own Lit on import. A twin holds its ghost, so a player build keeps it.
        /// </summary>
        /// <param name="shader">The shader's name (<c>Standard</c>, <c>Universal Render Pipeline/Lit</c>).</param>
        public static string GhostOf(string shader) => GhostPrefix + shader;

        // Its shader's ghost on a twin, its queue kept (the blend switch then sets it); a shader with none is left, and
        // its ghost fades evenly.
        static void Ghost(Material twin, ICollection<string> losses)
        {
            string own = twin.shader != null ? twin.shader.name : null;
            Shader ghost = own != null ? Shader.Find(GhostOf(own)) : null;
            if (ghost == null)
            {
                losses?.Add($"{own ?? "its shader"} has no ghost ({GhostOf(own ?? "<its shader>")}): a shaped ghost fades evenly");
                return;
            }
            int queue = twin.renderQueue;
            twin.shader = ghost;
            twin.renderQueue = queue;
        }

        /// <summary>
        /// Write a shaped ghost's values onto <paramref name="twin"/> (a <see cref="TwinState.Shaped"/> twin's instance;
        /// a twin no ghost draws, <see cref="GhostOf"/>, is left): its part's box (<paramref name="space"/>, world to
        /// the box, -1 to 1 on each axis), its rim's opacity over its middle's (<paramref name="rim"/>: 1 an even
        /// see-through), the share of the way in from its rim the grade spans (<paramref name="falloff"/>), and whether it
        /// shows its nearest surface alone (<paramref name="nearest"/>: its depth drawn first). Values alone, as
        /// <see cref="SetTwinValues"/> writes them.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="twin"/> is null.</exception>
        public static void SetShape(Material twin, Matrix4x4 space, float rim, float falloff, bool nearest)
        {
            if (twin == null) throw new ArgumentNullException(nameof(twin));
            if (twin.shader == null || !twin.shader.name.StartsWith(GhostPrefix, StringComparison.Ordinal)) return;
            twin.SetMatrix("_GhostSpace", space);
            twin.SetFloat("_GhostRim", Mathf.Max(0f, rim));
            twin.SetFloat("_GhostFalloff", Mathf.Clamp01(falloff));
            twin.SetFloat("_GhostDepth", nearest ? 1f : 0f);
        }

        /// <summary>
        /// The base color a neutral twin shows (<see cref="SetTwinValues"/>), sRGB-encoded: a mid gray, its
        /// map set aside, so a glow added to it reads as its own color whatever the part's (a red door glows blue, not pink).
        /// </summary>
        public static readonly Color NeutralColor = new Color(0.5f, 0.5f, 0.5f, 1f);

        /// <summary>
        /// Write an effect's values onto <paramref name="twin"/>, an instance of
        /// <paramref name="original"/>'s twin: its opacity, the original's times
        /// <paramref name="alpha"/>, and, when given, its <paramref name="emission"/> (linear
        /// RGB, above 1 where brighter), each where the shader has the slot; its base color and map
        /// the original's, or, <paramref name="neutral"/>, <see cref="NeutralColor"/> and none. Values alone,
        /// never a keyword, pass or queue, so the instance keeps its template's variant. For
        /// a shader the table names it allocates nothing (an effect writes it every frame its
        /// value moves); another's main color is looked up by name.
        /// </summary>
        /// <param name="host">The render pipeline's host, or null: nothing is written.</param>
        /// <param name="neutral">Show a neutral base (<see cref="NeutralColor"/>, no map) in place of the original's.</param>
        /// <exception cref="ArgumentNullException"><paramref name="twin"/> or <paramref name="original"/> is null.</exception>
        public static void SetTwinValues(Material twin, Material original, IRenderPipelineHost host, float alpha, Color? emission, bool neutral = false)
            => SetTwinValues(twin, original, host, alpha, emission, neutral ? 1f : 0f);

        /// <summary>
        /// <see cref="SetTwinValues(Material, Material, IRenderPipelineHost, float, Color?, bool)"/>, its base
        /// <paramref name="neutral"/> of the way from the original's color to <see cref="NeutralColor"/> (0 to 1: a
        /// highlight easing in or out), its map the original's until the base is wholly neutral (a map cannot be weighed
        /// in a twin: it goes once the color has, where a glow at its peak covers it).
        /// </summary>
        /// <param name="neutral">How far its base is neutral, 0 (the original's) to 1 (<see cref="NeutralColor"/>, no map).</param>
        /// <exception cref="ArgumentNullException"><paramref name="twin"/> or <paramref name="original"/> is null.</exception>
        public static void SetTwinValues(Material twin, Material original, IRenderPipelineHost host, float alpha, Color? emission, float neutral)
        {
            if (twin == null) throw new ArgumentNullException(nameof(twin));
            if (original == null) throw new ArgumentNullException(nameof(original));
            LitTable table = LitTable.Of(original, host);
            if (table == null) return;
            alpha = Mathf.Clamp01(alpha);
            neutral = Mathf.Clamp01(neutral);
            bool slot = Opacity(twin, original, table.BaseColor, alpha, neutral);
            slot |= Opacity(twin, original, table.UnlitColor, alpha, neutral);
            Opacity(twin, original, table.MetaColor, alpha, neutral);
            // A shader the table does not name (a feature's own): its main color, as Unity's
            // Material.color reads it ([MainColor], else _Color).
            if (!slot) Opacity(twin, original, MainColor(original.shader), alpha, neutral);
            if (Has(twin, table.Opacity) && Has(original, table.Opacity))
                twin.SetFloat(table.Opacity, original.GetFloat(table.Opacity) * alpha);
            // A cut-out fades in its own shape: cut where the original is, however far its opacity has gone.
            if (Has(twin, table.Cutoff) && Has(original, table.Cutoff))
                twin.SetFloat(table.Cutoff, original.GetFloat(table.Cutoff) * alpha);
            BaseMap(twin, original, table, table.BaseMap, neutral);
            BaseMap(twin, original, table, table.UnlitMap, neutral);
            BaseMap(twin, original, table, table.MetaMap, neutral);
            if (!emission.HasValue || !Has(twin, table.EmissionColor)) return;
            Color e = emission.Value;
            e.a = 1f;
            MaterialColor.Set(twin, table.EmissionColor, e);
        }

        /// <summary>
        /// The uniform emission <paramref name="material"/> shows, linear RGB: its emission
        /// color as its shader shows it (<see cref="MaterialColor.Get"/>), its map not counted but the strength the map is
        /// read by is (<see cref="LitTable.Sampled"/>); black where its emission is off or no table names a slot for it
        /// (<see cref="LitTable.Of"/>).
        /// </summary>
        public static Color EmissionOf(Material material, IRenderPipelineHost host)
        {
            LitTable table = LitTable.Of(material, host);
            if (material == null || table == null || !Has(material, table.EmissionColor)) return Color.black;
            // A shader that declares no such keyword (another glTF importer's) shows its emission without one.
            string keyword = EmissionSwitch(material, table);
            if (keyword != null && !table.EmissionKeywordForMapOnly && !material.IsKeywordEnabled(keyword) && Declares(material, keyword))
                return Color.black;
            Color e = MaterialColor.Get(material, table.EmissionColor);
            if (EmissionMapped(material, host) && table.Sampled.TryGetValue(table.EmissionMap, out (string scale, string bias) read))
                e *= (Color)material.GetVector(read.scale);
            e.a = 1f;
            return e;
        }

        /// <summary>Whether <paramref name="material"/>'s emission is mapped: a texture in its table's emission map slot.</summary>
        public static bool EmissionMapped(Material material, IRenderPipelineHost host)
        {
            LitTable table = LitTable.Of(material, host);
            return material != null && table != null && Has(material, table.EmissionMap)
                   && material.GetTexture(table.EmissionMap) != null;
        }

        /// <summary>
        /// The hue <paramref name="material"/>'s emission map gives a light, linear RGB: the mean of the part of it the light
        /// wears, its largest channel brought to 1 (a mostly dark map is no dimmer a light); white where no map is bound,
        /// where that part is black, and where nothing draws (a run with no graphics device). Read off the graphics card, so
        /// the map need not be readable: ask once and keep the answer.
        /// </summary>
        /// <param name="material">The light's material.</param>
        /// <param name="patch">The part, in the light's own UVs (the material's tiling is applied here): one image may
        /// color many lights, each its own part of it. The whole image is (0, 0, 1, 1).</param>
        /// <param name="host">The render pipeline's host.</param>
        public static Color EmissionHue(Material material, Rect patch, IRenderPipelineHost host)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !EmissionMapped(material, host)) return Color.white;
            RenderTexture before = RenderTexture.active;
            RenderTexture level = null;
            var one = new Texture2D(1, 1, TextureFormat.RGBAHalf, false, true) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                LitTable table = LitTable.Of(material, host);
                Texture from = material.GetTexture(table.EmissionMap);
                string placed = Has(material, table.BaseMap) ? table.BaseMap : table.EmissionMap;  // the base map's tiling is every map's
                Vector2 tiling = material.GetTextureScale(placed), offset = material.GetTextureOffset(placed);
                for (int size = 256; size >= 1; size /= 2)  // the part, then each the mean of four of the one before
                {
                    RenderTexture next = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    next.filterMode = FilterMode.Bilinear;
                    if (level == null) Graphics.Blit(from, next, Vector2.Scale(patch.size, tiling), Vector2.Scale(patch.min, tiling) + offset);
                    else
                    {
                        Graphics.Blit(from, next);
                        RenderTexture.ReleaseTemporary(level);
                    }
                    from = level = next;
                }
                RenderTexture.active = level;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                Color mean = one.GetPixel(0, 0);
                float most = mean.maxColorComponent;
                return most > 1e-4f ? new Color(mean.r / most, mean.g / most, mean.b / most, 1f) : Color.white;
            }
            finally
            {
                RenderTexture.active = before;
                if (level != null) RenderTexture.ReleaseTemporary(level);
                if (Application.isPlaying) UnityEngine.Object.Destroy(one);
                else UnityEngine.Object.DestroyImmediate(one);
            }
        }

        static bool Opacity(Material twin, Material original, string property, float alpha, float neutral = 0f)
        {
            if (!Has(twin, property) || !Has(original, property)) return false;
            Color c = original.GetColor(property);
            if (neutral > 0f)
            {
                Color gray = MaterialColor.StoresLinear(twin, property) ? MaterialColor.Decode(NeutralColor) : NeutralColor;
                c = new Color(Mathf.Lerp(c.r, gray.r, neutral), Mathf.Lerp(c.g, gray.g, neutral), Mathf.Lerp(c.b, gray.b, neutral), c.a);
            }
            c.a *= alpha;
            twin.SetColor(property, c);
            return true;
        }

        // A twin's base map, and what it is read through: the original's, or none where its base is wholly neutral.
        static void BaseMap(Material twin, Material original, LitTable table, string property, float neutral)
        {
            if (!Has(twin, property) || !Has(original, property)) return;
            Texture own = neutral >= 1f ? null : original.GetTexture(property);
            if (twin.GetTexture(property) == own) return;
            twin.SetTexture(property, own);
            if (!table.Sampled.TryGetValue(property, out (string scale, string bias) read)) return;
            twin.SetVector(read.scale, own == null ? Vector4.one : original.GetVector(read.scale));
            twin.SetVector(read.bias, own == null ? Vector4.zero : original.GetVector(read.bias));
        }

        // The color property a shader marks [MainColor], else _Color, else null.
        static string MainColor(Shader shader)
        {
            if (shader == null) return null;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
                if ((shader.GetPropertyFlags(i) & ShaderPropertyFlags.MainColor) != 0) return shader.GetPropertyName(i);
            return shader.FindPropertyIndex("_Color") >= 0 ? "_Color" : null;
        }

        // The twin's name after its state: Blended or Shaped, Glowing, Emitting, or Blended+ or Shaped+ either.
        static string TwinLabel(TwinState state)
        {
            string glow = (state & TwinState.Glowing) != 0 ? "Glowing" : (state & TwinState.Emitting) != 0 ? "Emitting" : null;
            if ((state & TwinState.Blended) == 0) return glow;
            string see = (state & TwinState.Shaped) != 0 ? "Shaped" : "Blended";
            return glow == null ? see : see + "+" + glow;
        }

        /// <summary>
        /// Whether <paramref name="a"/> renders as <paramref name="b"/> does, by what a
        /// write sets: the shader, its keywords, render queue, <c>RenderType</c> tag, the
        /// passes the blend switch turns, the emission's global illumination, double-sided
        /// global illumination and every property of the shader, each map's tiling too.
        /// An action writes into a copy and changes the material only where they differ,
        /// so a second run plans nothing.
        /// </summary>
        public static bool Equivalent(Material a, Material b)
        {
            if (a == null || b == null) return a == b;
            if (a.shader != b.shader || a.renderQueue != b.renderQueue
                || a.GetTag("RenderType", false) != b.GetTag("RenderType", false)
                || a.globalIlluminationFlags != b.globalIlluminationFlags || a.doubleSidedGI != b.doubleSidedGI)
                return false;
            var keywords = new HashSet<string>(a.shaderKeywords);
            if (!keywords.SetEquals(b.shaderKeywords)) return false;
            foreach (string pass in Passes)
                if (a.GetShaderPassEnabled(pass) != b.GetShaderPassEnabled(pass)) return false;
            Shader shader = b.shader;
            if (shader == null) return true;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string name = shader.GetPropertyName(i);
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color:
                    case ShaderPropertyType.Vector:
                        if (a.GetVector(name) != b.GetVector(name)) return false;
                        break;
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        if (!Mathf.Approximately(a.GetFloat(name), b.GetFloat(name))) return false;
                        break;
                    case ShaderPropertyType.Int:
                        if (a.GetInteger(name) != b.GetInteger(name)) return false;
                        break;
                    case ShaderPropertyType.Texture:
                        if (a.GetTexture(name) != b.GetTexture(name) || a.GetTextureScale(name) != b.GetTextureScale(name)
                            || a.GetTextureOffset(name) != b.GetTextureOffset(name))
                            return false;
                        break;
                }
            }
            return true;
        }

        /// <summary>The passes a blend switch turns on or off (URP's depth prepass), compared by <see cref="Equivalent"/>.</summary>
        static readonly string[] Passes = { "DepthOnly", "ShadowCaster", "MotionVectors" };

        static string UnlitShader(LitTable table, LitSurface surface)
        {
            if (surface.baseMap == null && table.UnlitUntextured != null) return table.UnlitUntextured;
            if (surface.alpha == LitAlpha.Blend && table.UnlitBlended != null) return table.UnlitBlended;
            if (surface.alpha == LitAlpha.Mask && table.UnlitCutout != null) return table.UnlitCutout;
            return table.Unlit;
        }

        static void Mask(Material material, LitTable table, Texture mask, bool occlusion, List<string> mapped)
        {
            SetMap(material, table.MaskMap, mask, mapped);
            if (table.MaskKeyword != null) material.EnableKeyword(table.MaskKeyword);
            foreach (var pair in table.Masked) SetFloat(material, pair.Key, pair.Value);
            if (!occlusion || table.OcclusionMap == null) return;
            SetMap(material, table.OcclusionMap, mask, mapped);
            SetFloat(material, table.OcclusionStrength, 1f);
            if (table.OcclusionKeyword != null) material.EnableKeyword(table.OcclusionKeyword);
        }

        static void Emission(Material material, LitTable table, LitSurface surface, List<string> mapped)
        {
            bool emits = surface.emission.maxColorComponent > 0f;
            Color emission = emits ? surface.emission : Color.black;
            emission.a = 1f;
            SetColor(material, table.EmissionColor, emission);
            // Dark or not: what lights it later (a track's state, a clip) shows through it.
            SetMap(material, table.EmissionMap, surface.emissionMap, mapped);
            if (!emits)
            {
                EmissionOff(material, table);
                return;
            }
            SwitchEmission(material, table, surface.emissionMap != null);
            material.globalIlluminationFlags = Emitting;
        }

        // No emission, as a write and a twin state it: its keyword off and its lightmap flags EmissiveIsBlack alone,
        // the one state of none the editor's validation of a material asset keeps (its shader's inspector keeps
        // EmissiveIsBlack only alone or beside a black baked emission, and switches the emission keyword on without it).
        static void EmissionOff(Material material, LitTable table)
        {
            string keyword = EmissionSwitch(material, table);
            if (keyword != null) material.DisableKeyword(keyword);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        // The clip toggle first: URP's blend switch reads it to queue a cut surface.
        static void Alpha(Material material, LitTable table, IRenderPipelineHost host, LitSurface surface,
                          string shaderName, ICollection<string> losses)
        {
            bool clip = surface.alpha == LitAlpha.Mask, blend = surface.alpha == LitAlpha.Blend;
            SetFloat(material, table.AlphaClip, clip ? 1f : 0f);
            // Built-in's unlit shaders blend or cut by being the one that does.
            bool chosen = surface.unlit && (shaderName == table.UnlitBlended || shaderName == table.UnlitCutout
                                            || shaderName == table.UnlitUntextured);
            if (!chosen && !host.SetBlended(material, blend) && blend)
                losses?.Add($"{material.shader.name} has no blend switch the {host.Name} pipeline's host knows: its opacity is not shown");
            if (!clip) return;
            SetFloat(material, table.Cutoff, surface.alphaCutoff);
            if (table.AlphaTestKeyword != null) material.EnableKeyword(table.AlphaTestKeyword);
            foreach (var pair in table.Clipped) SetFloat(material, pair.Key, pair.Value);
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }

        static void Faces(Material material, LitTable table, LitSurface surface, ICollection<string> losses)
        {
            bool both = surface.doubleSided;
            if (Has(material, table.Cull))
                material.SetFloat(table.Cull, (float)(both ? CullMode.Off : CullMode.Back));
            else if (both)
                losses?.Add($"it is double-sided, and {material.shader.name} draws its front faces alone");
            SetFloat(material, table.DoubleSided, both ? 1f : 0f);
            if (table.DoubleSidedKeyword != null)
            {
                if (both) material.EnableKeyword(table.DoubleSidedKeyword);
                else material.DisableKeyword(table.DoubleSidedKeyword);
            }
            material.doubleSidedGI = both;
        }

        // Every map slot empty and untiled: a write states all of them.
        static void ClearMaps(Material material)
        {
            Shader shader = material.shader;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                string name = shader.GetPropertyName(i);
                material.SetTexture(name, null);
                material.SetTextureScale(name, Vector2.one);
                material.SetTextureOffset(name, Vector2.zero);
            }
        }

        // Whether the pipeline's table names the property and the material's shader has it.
        static bool Has(Material material, string property) => property != null && material.HasProperty(property);

        static void SetMap(Material material, string property, Texture texture, List<string> mapped)
        {
            if (texture == null || !Has(material, property)) return;
            material.SetTexture(property, texture);
            if (!mapped.Contains(property)) mapped.Add(property);
        }

        static void SetColor(Material material, string property, Color linear)
        {
            if (Has(material, property)) MaterialColor.Set(material, property, linear);
        }

        static void SetFloat(Material material, string property, float value)
        {
            if (Has(material, property)) material.SetFloat(property, value);
        }

        // A float as the shader means it: a [Gamma] property (Standard's _Metallic) is
        // converted to linear on upload in a Linear project, so it is written encoded there.
        static void Scalar(Material material, string property, float value)
        {
            if (property == null) return;
            int index = material.shader.FindPropertyIndex(property);
            if (index < 0) return;
            if ((material.shader.GetPropertyFlags(index) & ShaderPropertyFlags.Gamma) != 0
                && QualitySettings.activeColorSpace == ColorSpace.Linear)
                value = Mathf.LinearToGammaSpace(value);
            material.SetFloat(property, value);
        }
    }
}
