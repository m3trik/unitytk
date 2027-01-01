# !/usr/bin/python
# coding=utf-8
"""The defects unitytk works around in Unity, each still there
(``unitytk/unitytk/upstream_patches.py``).

The sweep: every entry's probe reproduces its defect with plain Unity C#, in an
editor this test starts, so the Unity that fixes one fails this test and names the
entry to delete.
"""

import os
import re
import sys
import unittest
from unittest import mock

try:
    from .base_test import EnvSkip, PackageSources, UnityEnv, UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import EnvSkip, PackageSources, UnityEnv, UnityTkTestCase

import pythontk as ptk

from unitytk import upstream_patches

PATCHES = {name: getattr(upstream_patches, name) for name in upstream_patches.__all__}


class TestUnitytksOwnPatches(UnityTkTestCase):
    @EnvSkip.unless(UnityEnv.available(), "no Unity 6000.3 or newer installed")
    def test_each_is_still_needed(self):
        for name, patch in PATCHES.items():
            with self.subTest(name):
                verdict = patch.verdict()
                self.assertIsNone(verdict, verdict)

    def test_every_entry_is_listed(self):
        """An entry left out of ``__all__`` is one no sweep probes."""
        found = {n for n, v in vars(upstream_patches).items() if isinstance(v, ptk.UpstreamPatch)}
        self.assertEqual(found, set(PATCHES))

    def test_none_replaces_anything(self):
        """Each defect is in Unity's own code: an entry names the C# of ours that
        works around it, and swaps nothing."""
        for name, patch in PATCHES.items():
            with self.subTest(name), patch.applied() as active:
                self.assertFalse(active)

    def test_the_code_an_entry_retires_names_it_back(self):
        """The reason names the file to change once Unity is cured, and that file the
        entry: a reader of either finds the other."""
        for name, patch in PATCHES.items():
            with self.subTest(name):
                files = re.findall(r"[\w/]+\.cs\b", patch.reason)
                self.assertTrue(files, "the reason names no C# file")
                for file in files:
                    with open(PackageSources.path(file), encoding="utf-8-sig") as fh:
                        self.assertIn(name, fh.read(), file)

    def test_what_the_first_drawing_probe_concludes(self):
        """A cured Unity retires the entry; a wrong control is never an answer."""
        right, wrong = "r-- -g- --b rgb", "-g- -g- -g- -g-"

        def probed(*drawn):
            return mock.patch.object(upstream_patches, "_in_an_editor", return_value=[*drawn, right])

        with probed(wrong, right):
            self.assertTrue(upstream_patches.FIRST_DRAWING.still_needed())
        with probed(right, right):
            self.assertFalse(upstream_patches.FIRST_DRAWING.still_needed())
        with probed(wrong, wrong), self.assertRaisesRegex(RuntimeError, "cannot tell"):
            upstream_patches.FIRST_DRAWING.still_needed()


if __name__ == "__main__":
    unittest.main()
