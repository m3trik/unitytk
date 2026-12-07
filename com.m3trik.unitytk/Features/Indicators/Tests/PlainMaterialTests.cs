using System.Collections.Generic;
using System.Text.RegularExpressions;
using M3trik.Unitytk.Kernel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Utils;

namespace M3trik.Unitytk.Indicators.Tests
{
    /// <summary>The material a part this feature draws wears: a new one on the pipeline's Lit, lit in its color or glowing it as it is.</summary>
    public class PlainMaterialTests
    {
        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made) Object.DestroyImmediate(made);
            _made.Clear();
        }

        T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        // User 2026-11-28: "The default for arrows, rings, and similar should all be the same color". Lit in its color and
        // glowing twice it, the course's arrow came out a pale cyan beside the highlight ring's blue of the same color: a cue
        // that glows shows its color as it is, as the ring does, with nothing lit or glinting over it.
        [Test]
        public void A_plain_material_is_a_new_one_on_the_pipelines_Lit_lit_in_its_colour_or_glowing_it_as_it_is()
        {
            // It was read off a primitive made for it (in a player too, where a primitive's is not the pipeline's).
            IRenderPipelineHost host = RenderPipelineHosts.Current ?? RenderPipelineHosts.BuiltIn;
            Material plain = Made(PlainMaterial.Of("Ring", new Color(1f, 0.5f, 0f, 1f), glows: true, host: host));
            Assert.That(plain.shader, Is.SameAs(Shader.Find(host.LitShader)), "the pipeline's own Lit, by its host's name");
            Assert.That(plain.name, Is.EqualTo("Ring"));
            // An emission is linear light, which a color as stored is not (walk19: the arrow came out lighter than the ring).
            Assert.That(MaterialColor.Get(plain, host.Lit.EmissionColor), Is.EqualTo(MaterialColor.Decode(new Color(1f, 0.5f, 0f, 1f))).Using(ColorEqualityComparer.Instance),
                        "glowing its colour as it is, in linear light, as a highlight writes its own");
            Assert.That(plain.GetColor(host.Lit.BaseColor), Is.EqualTo(Color.black), "nothing lit over it");
            if (host.Lit.Smoothness != null && plain.HasProperty(host.Lit.Smoothness))
                Assert.That(plain.GetFloat(host.Lit.Smoothness), Is.Zero, "and no glint");
            Assert.That(plain.IsKeywordEnabled(host.Lit.EmissionKeyword), Is.True);
            Assert.That(plain.globalIlluminationFlags, Is.EqualTo(MaterialGlobalIlluminationFlags.None), "none of it baked");

            Material dull = Made(PlainMaterial.Of("Dull", Color.grey, host: host));
            Assert.That(dull, Is.Not.SameAs(plain), "each its own");
            Assert.That(dull.GetColor(host.Lit.BaseColor), Is.EqualTo(Color.grey), "lit in its colour");
            Assert.That(dull.IsKeywordEnabled(host.Lit.EmissionKeyword), Is.False, "no glow: its emission as the shader has it");
            PlainMaterial.Paint(null, Color.red);  // nothing to paint: no throw
        }

        // Where the pipeline's Lit is not in the project or build, the arrow and the ring were made with no material
        // (drawn magenta, or not at all) and nothing said why.
        [Test]
        public void A_plain_material_with_no_shader_to_be_on_is_none_and_said_once()
        {
            var host = new PureRenderPipelineHost("Lit-less") { LitShader = "Hidden/UnitytkTests/No Such Lit" };
            LogAssert.Expect(LogType.Warning, new Regex(Regex.Escape("the Lit-less pipeline's Lit ('Hidden/UnitytkTests/No Such Lit')") +
                                                        ".*" + Regex.Escape("'Ring (no shader)'")));
            Assert.That(PlainMaterial.Of("Ring (no shader)", Color.white, host: host), Is.Null);
            Assert.That(PlainMaterial.Of("Ring (no shader)", Color.white, host: host), Is.Null, "made again: none again");
            LogAssert.NoUnexpectedReceived();  // said once
        }
    }
}
