# !/usr/bin/python
# coding=utf-8
"""Tests for the foreign GLB's writer (``write_foreign_glb.py``): the fixture of the package's
``ForeignDeliveryTests``, a file the package's own writers did not make. Its writer imports nothing
of this workspace, so the file is held to the published format alone, and the committed fixture is
what the writer writes, byte for byte."""

import ast
import importlib.util
import os
import subprocess
import sys
import sysconfig
import unittest
from pathlib import Path

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase

WRITER = Path(__file__).resolve().parent / "write_foreign_glb.py"
FIXTURE = (
    Path(__file__).resolve().parent.parent
    / "com.m3trik.unitytk"
    / "Tools"
    / "Deliveries"
    / "Tests"
    / "foreign.glb.bytes"
)


class ForeignGlbTestCase(UnityTkTestCase):
    def test_the_writer_imports_the_standard_library_alone(self):
        tree = ast.parse(WRITER.read_text(encoding="utf-8"))
        names = set()
        for node in ast.walk(tree):
            if isinstance(node, ast.Import):
                names.update(a.name.split(".")[0] for a in node.names)
            elif isinstance(node, ast.ImportFrom):
                self.assertEqual(node.level, 0, "a relative import reaches the workspace")
                names.add(node.module.split(".")[0])
            elif isinstance(node, ast.Call) and getattr(node.func, "id", "") == "__import__":
                self.fail("a dynamic import hides what it reads")
        self.assertTrue(names, "the writer imports something")
        stdlib = os.path.normcase(sysconfig.get_paths()["stdlib"])
        for name in sorted(names):
            spec = importlib.util.find_spec(name)
            origin = os.path.normcase(spec.origin or "") if spec else ""
            built_in = spec is not None and spec.origin in ("built-in", "frozen")
            in_stdlib = origin.startswith(stdlib) and "site-packages" not in origin
            self.assertTrue(built_in or in_stdlib, f"{name}: not the standard library ({origin})")

    def test_running_it_writes_the_committed_fixture_byte_for_byte(self):
        # Isolated (-I): no PYTHONPATH, no user site, not even the script's own folder on its path.
        written = subprocess.run(
            [sys.executable, "-I", str(WRITER), "-"], capture_output=True, check=True
        ).stdout
        committed = FIXTURE.read_bytes()
        self.assertEqual(written[:4], b"glTF")
        self.assertEqual(
            len(written), len(committed), "run write_foreign_glb.py to write the fixture again"
        )
        self.assertTrue(written == committed, "run write_foreign_glb.py to write the fixture again")


if __name__ == "__main__":
    unittest.main()
