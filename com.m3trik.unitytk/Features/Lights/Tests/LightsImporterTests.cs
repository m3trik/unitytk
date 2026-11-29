using M3trik.Unitytk.Core;
using NUnit.Framework;
using UnityEngine;

namespace M3trik.Unitytk.Lights.Tests
{
    /// <summary>
    /// A delivery's punctual lights read at the scene's scale: their light falls off with the square of the
    /// distance, in the file's unit before the import and in metres after it.
    /// </summary>
    public class LightsImporterTests
    {
        GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        Light Add(LightType type, float intensity)
        {
            var light = new GameObject(type.ToString()).AddComponent<Light>();
            light.transform.SetParent(_root.transform);
            light.type = type;
            light.intensity = intensity;
            return light;
        }

        [Test]
        public void A_centimetre_files_point_and_spot_lights_light_the_scene_as_they_lit_the_file()
        {
            _root = new GameObject("delivery");
            Light spot = Add(LightType.Spot, 17877.87f), point = Add(LightType.Point, 3000f);
            Light sun = Add(LightType.Directional, 1.5f);

            int changed = LightsImporter.ToScene(_root, GltfFrame.Default);

            Assert.That(changed, Is.EqualTo(2));
            // At 1.78 m below, the spot gives the work what it gave it at 178 cm in the file: I / d^2 alike.
            Assert.That(spot.intensity / (1.78f * 1.78f), Is.EqualTo(17877.87f / (178f * 178f)).Within(1e-4f));
            Assert.That(point.intensity, Is.EqualTo(0.3f).Within(1e-6f));
            Assert.That(sun.intensity, Is.EqualTo(1.5f), "a directional light has no falloff");
        }

        [Test]
        public void A_file_kept_in_its_units_or_in_metres_is_left_as_it_is()
        {
            _root = new GameObject("delivery");
            Light spot = Add(LightType.Spot, 12f);

            Assert.That(LightsImporter.ToScene(_root, new GltfFrame(true, 1.0, 1.0)), Is.EqualTo(0));
            Assert.That(LightsImporter.ToScene(_root, new GltfFrame(false, 1.0, 1.0)), Is.EqualTo(0));
            Assert.That(spot.intensity, Is.EqualTo(12f));
        }

        [Test]
        public void A_delivered_lights_shadow_is_soft_edged_as_the_file_drew_it()
        {
            _root = new GameObject("delivery");
            Light spot = Add(LightType.Spot, 12f);
            spot.shadows = LightShadows.Hard;  // as Unity's FBX import reads a file's shadow switch
            Light dark = Add(LightType.Point, 12f);  // casts none

            LightsImporter.ToScene(_root, new GltfFrame(true, 1.0, 1.0));

            Assert.That(spot.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(dark.shadows, Is.EqualTo(LightShadows.None));
        }

        [Test]
        public void The_scale_factor_counts_as_the_unit_does()
        {
            _root = new GameObject("delivery");
            Light spot = Add(LightType.Spot, 4f);

            LightsImporter.ToScene(_root, new GltfFrame(false, 1.0, 2.0));  // a file unit lands as 2

            Assert.That(spot.intensity, Is.EqualTo(16f).Within(1e-5f));
        }
    }
}
