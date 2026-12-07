using UnityEngine;
using UnityEngine.Rendering;

namespace M3trik.Unitytk.Kernel
{
    /// <summary>
    /// A color as a material stores it, for every writer of one (the kernel's
    /// <see cref="MaterialWriter"/>, the render effects' color fields). Colors are
    /// linear in a delivery and its records. A material's property holds one
    /// sRGB-encoded (<see cref="Encode"/>): Unity converts it to linear on upload in a
    /// Linear project and shows it as is in a Gamma one. A property its shader flags
    /// <c>[HDR]</c> (URP Lit's emission; not Standard's) is never converted, so in a
    /// Linear project it holds the linear color itself. <see cref="Set"/> and
    /// <see cref="Get"/> keep that rule, by the shader's own flag.
    /// </summary>
    /// <remarks>
    /// Prior art: Unity's <c>Color.gamma</c> is the encoding itself; this keeps the
    /// alpha out of it (alpha is never encoded) and gives every writer one call.
    /// </remarks>
    public static class MaterialColor
    {
        /// <summary>
        /// <paramref name="linear"/> sRGB-encoded, as a color field a person picks (and any
        /// property but an <c>[HDR]</c> one) holds it: a component above 1 kept, the alpha as
        /// given (alpha is never encoded).
        /// </summary>
        public static Color Encode(Color linear)
        {
            var c = linear.gamma;
            c.a = linear.a;
            return c;
        }

        /// <summary>
        /// <paramref name="stored"/>, a color encoded so, back in linear terms: <see cref="Encode"/>'s inverse, the
        /// alpha as given.
        /// </summary>
        public static Color Decode(Color stored)
        {
            var c = stored.linear;
            c.a = stored.a;
            return c;
        }

        /// <summary>
        /// Whether <paramref name="material"/>'s <paramref name="property"/> holds a color linear: its shader flags it
        /// <c>[HDR]</c>, in a Linear project. Allocates nothing.
        /// </summary>
        public static bool StoresLinear(Material material, string property)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear || material == null || material.shader == null) return false;
            int index = material.shader.FindPropertyIndex(property);
            return index >= 0 && (material.shader.GetPropertyFlags(index) & ShaderPropertyFlags.HDR) != 0;
        }

        /// <summary>Have <paramref name="material"/>'s <paramref name="property"/> show <paramref name="linear"/>, stored as it stores a color.</summary>
        public static void Set(Material material, string property, Color linear)
            => material.SetColor(property, StoresLinear(material, property) ? linear : Encode(linear));

        /// <summary>The color <paramref name="material"/>'s <paramref name="property"/> shows, linear: <see cref="Set"/>'s inverse.</summary>
        public static Color Get(Material material, string property)
        {
            Color stored = material.GetColor(property);
            return StoresLinear(material, property) ? stored : Decode(stored);
        }
    }
}
