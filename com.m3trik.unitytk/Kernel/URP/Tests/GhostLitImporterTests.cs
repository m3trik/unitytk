using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace M3trik.Unitytk.Kernel.URP.Tests
{
    /// <summary>
    /// <see cref="GhostLitImporter"/>: URP Lit's ghost, made of the project's own Lit on import, found by its name as a
    /// shaped twin finds it, its depth pass first and every pass and property of Lit's after; a Lit laid out otherwise is
    /// refused, what it lacks named.
    /// </summary>
    public class GhostLitImporterTests
    {
        // Added 2026-11-28: the user's shaped ghost (graded from its middle, its inside optionally hidden), over URP's Lit.
        [Test]
        public void Lits_ghost_is_made_of_the_installed_Lit_its_depth_pass_first_and_compiles()
        {
            var ghost = AssetDatabase.LoadAssetAtPath<Shader>(GhostLitImporter.Stub);
            var lit = AssetDatabase.LoadAssetAtPath<Shader>(GhostLitImporter.Lit);
            Assert.That(ghost, Is.Not.Null, "the stub imports as a shader");
            Assert.That(ghost.name, Is.EqualTo(MaterialWriter.GhostOf(lit.name)));
            Assert.That(Shader.Find(ghost.name), Is.SameAs(ghost), "found by its name");
            Assert.That(ShaderUtil.ShaderHasError(ghost), Is.False, string.Join("; ", ShaderUtil.GetShaderMessages(ghost).Select(m => m.message)));
            // Its passes as written (its first subshader's), whichever pipeline draws now.
            Assert.That(Passes(ghost), Is.EqualTo(new[] { "GhostDepth" }.Concat(Passes(lit))), "its depth pass, then every pass of Lit's");
            var properties = Enumerable.Range(0, ghost.GetPropertyCount()).Select(ghost.GetPropertyName).ToList();
            foreach (string property in new[] { "_BaseColor", "_BaseMap", "_Surface", "_GhostRim", "_GhostFalloff", "_GhostDepth" })
                Assert.That(properties, Does.Contain(property));
        }

        static string[] Passes(Shader shader)
        {
            ShaderData.Subshader subshader = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            return Enumerable.Range(0, subshader.PassCount).Select(i => subshader.GetPass(i).Name).ToArray();
        }

        [Test]
        public void A_Lit_laid_out_otherwise_is_refused_naming_what_it_lacks()
        {
            string lit = File.ReadAllText(Path.GetFullPath(GhostLitImporter.Lit));
            Assert.That(GhostLitImporter.Derive(lit, out string none), Is.Not.Null.And.Contains("#pragma fragment GhostPassFragment"));
            Assert.That(none, Is.Null);
            Assert.That(GhostLitImporter.Derive(lit.Replace("#pragma fragment LitPassFragment", "#pragma fragment Other"), out string missing), Is.Null);
            Assert.That(missing, Does.Contain("LitPassFragment"));
            Assert.That(GhostLitImporter.Refusal(missing, "17.3.0"), Does.Contain("URP 17.3.0").And.Contain(GhostLitImporter.Lit));
        }
    }
}
