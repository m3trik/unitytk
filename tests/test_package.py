# !/usr/bin/python
# coding=utf-8
"""The package root: a declaration, never an import (CODE_STANDARD section 4).

``import unitytk`` is paid by every consumer that only wants one name (a DCC's
tool reading ``UnityCli``): an eager ``__init__`` loaded every
module of the package -- and pythontk's under them -- on that import.
"""

import os
import sys
import unittest

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase


class TestPackageRoot(UnityTkTestCase):
    def test_plain_import_loads_only_declarations(self):
        """``import unitytk`` loads no implementation module and no third-party
        package, of unitytk or of the packages below it."""
        from pythontk.core_utils.module_resolver import import_footprint

        self.assertEqual(
            import_footprint("unitytk"), {"modules": [], "third_party": []}
        )

    def test_the_unity_package_and_the_python_package_carry_one_version(self):
        """One release publishes both (PyPI and the Package Manager), and no
        check held them equal: ``package.json`` could ship a version behind
        the wheel's. Added: 2026-11-08"""
        import json

        import unitytk

        root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        with open(os.path.join(root, "com.m3trik.unitytk", "package.json"), encoding="utf-8-sig") as fh:
            self.assertEqual(json.load(fh)["version"], unitytk.__version__)

    def test_the_unity_tooltips_wear_pythontks_palette(self):
        """``Core/TooltipFormat.cs`` restates pythontk's ``TooltipFormat``
        colours so a tooltip reads alike in every tool: held equal here.
        Added: 2026-11-27"""
        import re

        from pythontk.str_utils import tooltip_format

        root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        with open(os.path.join(root, "com.m3trik.unitytk", "Core", "TooltipFormat.cs"), encoding="utf-8") as fh:
            restated = dict(re.findall(r'public const string (\w+) = "(#[0-9a-fA-F]{6})";', fh.read()))
        self.assertEqual(
            restated,
            {
                "Title": tooltip_format._C_TITLE,
                "Accent": tooltip_format._C_ACCENT,
                "Muted": tooltip_format._C_MUTED,
                "NoteColor": tooltip_format._C_NOTE,
            },
        )

    def test_the_unity_manifests_edits_wear_the_shot_manifests_colour(self):
        """An edit reads alike in both manifests: ``EditorLook``'s edit colour
        (and its style sheet's) is pythontk's ``StepStatus.EDIT_COLOR``.
        Added: 2026-11-27"""
        import re

        from pythontk import StepStatus

        root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "com.m3trik.unitytk", "Tools", "Manifests")
        with open(os.path.join(root, "EditorLook.cs"), encoding="utf-8") as fh:
            restated = re.search(r'\["edit"\] = "(#[0-9a-fA-F]{6})"', fh.read()).group(1)
        with open(os.path.join(root, "EditorLook.uss"), encoding="utf-8") as fh:
            sheet = re.search(r"--unitytk-edit: (#[0-9a-fA-F]{6});", fh.read()).group(1)
        self.assertEqual((restated.upper(), sheet.upper()), (StepStatus.EDIT_COLOR.upper(),) * 2)

    def test_every_public_name_resolves_from_the_root(self):
        """Lazy, not missing: each name in ``__all__`` loads its module on first
        use, and is the class that module defines."""
        import unitytk

        for name in unitytk.__all__:
            value = getattr(unitytk, name)
            self.assertTrue(
                value.__module__.startswith("unitytk."), f"{name}: {value!r}"
            )


if __name__ == "__main__":
    unittest.main()
