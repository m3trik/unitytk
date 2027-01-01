# !/usr/bin/python
# coding=utf-8
"""The indicator glow's two twins hold one rule.

An indicator light is drawn a glow card by every runtime that reads a
delivery's indicators: the WebXR viewer (pythontk's
``net_utils/preview/kernel/indicators.js``) and the Unity package
(``RenderEffects/Runtime/IndicatorGlow.cs``), whose summary says it draws the
same. Nothing held them to it: the C# restated the viewer's least on-screen
size, halo and lit threshold by hand. These read both files and compare: the
constants, the card added over the scene as the viewer's additive blending
draws it, the light's size measured the same way (its mesh's bounding sphere
times its largest world scale), and a flat light's card folded by one rule.
"""
import importlib.util
import os
import re
import unittest

_PACKAGE = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "com.m3trik.unitytk")
CSHARP = os.path.join(_PACKAGE, "Features", "RenderEffects", "Runtime", "IndicatorGlow.cs")


def _viewer() -> str:
    """The viewer's twin, where pythontk (unitytk's automation's one dependency) holds it."""
    spec = importlib.util.find_spec("pythontk")
    if spec is None or not spec.submodule_search_locations:
        raise AssertionError("pythontk is not importable: install unitytk's dependencies")
    return os.path.join(list(spec.submodule_search_locations)[0], "net_utils", "preview", "kernel", "indicators.js")


def _read(path: str) -> str:
    with open(path, encoding="utf-8") as handle:
        return handle.read()


def _js_constant(text: str, name: str) -> float:
    match = re.search(rf"\bconst\s+{name}\s*=\s*([0-9.]+)\s*;", text)
    if match is None:
        raise AssertionError(f"indicators.js declares no {name}: the viewer's rule moved; read it again")
    return float(match.group(1))


def _cs_constant(text: str, name: str) -> float:
    match = re.search(rf"\bconst\s+float\s+{name}\s*=\s*([0-9.]+)f?\s*;", text)
    if match is None:
        raise AssertionError(f"IndicatorGlow.cs declares no {name}")
    return float(match.group(1))


class TestIndicatorGlowTwin(unittest.TestCase):
    def setUp(self):
        self.js = _read(_viewer())
        self.cs = _read(CSHARP)

    def test_its_constants_are_the_viewers(self):
        """The least on-screen size, the halo, the lit threshold and the fold of
        a flat light's card: one value each, on both sides. Added: 2026-11-26"""
        for js, cs in (
            ("MIN_PIXELS", "MinPixels"), ("HALO", "Halo"), ("LIT", "LitAbove"),
            ("FLAT", "Flat"), ("LIFT", "Lift"), ("STRETCH", "Stretch"),
        ):
            with self.subTest(constant=js):
                self.assertEqual(_cs_constant(self.cs, cs), _js_constant(self.js, js))

    def test_the_card_is_added_over_the_scene_as_the_viewers(self):
        """The viewer adds its card (``THREE.AdditiveBlending``); the package asks
        its pipeline's additive switch. Added: 2026-11-26"""
        self.assertIn("THREE.AdditiveBlending", self.js)
        self.assertRegex(self.cs, r"\.SetAdditive\(")

    def test_a_lights_size_is_measured_as_the_viewer_measures_it(self):
        """Each light is an island of its mesh, welded alike (to a hundred-
        thousandth of a unit), measured as three.js's bounding sphere (its box's
        center, its farthest vertex) times its largest world scale, on both
        sides: a mesh of fourteen lights is fourteen cards (2026-11-27: one card
        the whole mesh's size washed the view). Added: 2026-11-26"""
        self.assertRegex(self.js, r"function islands\(geometry, channel = 0\)")
        self.assertRegex(self.cs, r"List<\(Vector3 center, float radius, Vector3 half, Rect patch\)> Islands\(Mesh mesh")
        self.assertIn("* 1e5)", self.js)
        self.assertIn("* 1e5f", self.cs)
        self.assertRegex(self.js, r"radius\s*\*\s*Math\.max\(scale\.x,\s*scale\.y,\s*scale\.z\)")
        self.assertRegex(self.cs, r"radius\s*\*\s*largest")

    def test_each_lights_card_takes_the_hue_of_its_own_part_of_the_map(self):
        """A lens colored by its emission map glowed white: each light's card
        is tinted by the part of the map that light wears, on both sides.
        Added: 2026-12-30"""
        self.assertRegex(self.js, r"hue: hueOf\(map, patch\)")
        self.assertRegex(self.js, r"\.multiply\(hue\)")
        self.assertIn("Hue(track.material, lights[i].patch)", self.cs)
        self.assertIn("MaterialWriter.EmissionHue(material, patch,", self.cs)

    def test_the_card_is_occluded_at_its_lights_center_as_the_viewers(self):
        """The card stands at its light's center, depth-tested, never moved toward
        the eye: moved by the light's radius, its lower half stood before the case
        the light sits in, which could not hide it. Added: 2026-11-27"""
        self.assertRegex(self.js, r"depthTest:\s*true")
        self.assertRegex(self.js, r"mesh\.localToWorld\(world\.copy\(centre\)\);\s*card\.position\.copy\(world\);")
        self.assertNotIn("addScaledVector(toEye", self.js)
        self.assertRegex(self.cs, r"position\s*=\s*center\s*;")
        self.assertRegex(self.cs, r"_ZTest")

    def test_a_flat_lights_card_is_folded_onto_its_face_as_the_viewers(self):
        """A light flat as its box is placed (its thin side at most FLAT of its
        narrower other) has its card folded at its own face and no further, its
        far half on that face, stretched as the view foreshortens it: a card
        facing the eye at the center of a lens flush in a panel was cut in half
        by the panel. Added: 2026-12-23"""
        self.assertRegex(self.js, r"lengths\[thin\] > FLAT \* narrow")
        self.assertRegex(self.cs, r"thin\.magnitude > Flat \* narrow")
        self.assertIn("addScaledVector(normal, depth + LIFT * size)", self.js)
        self.assertIn("position + normal * (depth + Lift * size)", self.cs)
        self.assertIn("Math.min(1 / Math.max(cos, 1e-4), STRETCH)", self.js)
        self.assertIn("Mathf.Min(1f / Mathf.Max(cos, 1e-4f), Stretch)", self.cs)


if __name__ == "__main__":
    unittest.main()
