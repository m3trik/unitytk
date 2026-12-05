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
        colors so a tooltip reads alike in every tool: held equal here.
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
        """An edit reads alike in both manifests: ``EditorLook``'s edit color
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


def _package_text(*parts):
    """The text of the Unity package's file at *parts*."""
    root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "com.m3trik.unitytk")
    with open(os.path.join(root, *parts), encoding="utf-8") as fh:
        return fh.read()


class TestRestatedNames(UnityTkTestCase):
    """The package's C# cannot import a Python declaration, so each name it
    restates is held to that declaration here."""

    def test_the_kernel_reads_the_run_folder_as_pythontk_writes_it(self):
        """``Core/RunRules.cs`` is the C# twin of pythontk's run-folder protocol:
        each file name and the request's format are the declarations'.
        Added: 2026-12-04"""
        import re

        import pythontk as ptk

        text = _package_text("Core", "RunRules.cs")
        restated = dict(re.findall(r'public const string (\w+File) = "([^"]*)";', text))
        restated["Format"] = int(re.search(r"public const int Format = (\d+);", text).group(1))
        self.assertEqual(
            restated,
            {
                "RequestFile": ptk.OpRequest.REQUEST_FILE,
                "EntryFile": ptk.BatchOperationHost.ENTRY_FILE,
                "OutcomeFile": ptk.OpRequest.OUTCOME_FILE,
                "CancelFile": ptk.BatchOperationHost.CANCEL_FILE,
                "SavingFile": ptk.BatchOperationHost.SAVING_FILE,
                "ProgressFile": ptk.SessionOperationHost.PROGRESS_FILE,
                "Format": ptk.OpRequest.FORMAT,
            },
        )

    def test_the_kernel_reads_the_flags_unity_host_starts_it_with(self):
        """``BatchServer`` and ``SessionServer`` read the flags ``UnityHost``
        passes, and ``UnityHost.BATCH_METHOD`` names ``BatchServer``'s entry.
        Added: 2026-12-04"""
        import re

        from unitytk.unity_host import UnityHost

        batch = _package_text("Kernel", "Editor", "BatchServer.cs")
        session = _package_text("Kernel", "Editor", "SessionServer.cs")
        read = set(re.findall(r'CommandLine\.Value\("([^"]+)"\)', batch + session))
        self.assertEqual(read, {UnityHost.RUN_FLAG, UnityHost.SERVE_FLAG, UnityHost.OWNER_FLAG})
        entry = ".".join(
            (
                re.search(r"^namespace ([\w.]+)", batch, re.M).group(1),
                re.search(r"public static class (\w+)", batch).group(1),
                re.search(r"public static void (\w+)\(\)", batch).group(1),
            )
        )
        self.assertEqual(UnityHost.BATCH_METHOD, entry)

    def test_the_carrier_is_pythontks_deliverable_carrier(self):
        """``PersistedStrings.Carrier`` is the node a DCC export's deliverable
        records ride: ``SceneStoreBase``'s deliverable carrier. Added: 2026-12-04"""
        import re

        import pythontk as ptk

        restated = re.search(r'public const string Carrier = "([^"]*)";', _package_text("Core", "PersistedStrings.cs"))
        self.assertEqual(restated.group(1), ptk.SceneStoreBase.name(ptk.Scope.DELIVERABLE))

    def test_the_shadow_plane_lifts_and_ramps_by_the_records_lengths(self):
        """``ShadowPlaneModel.GroundLift`` and ``SourceRamp`` are the meters
        ``ShadowRecord`` declares, which every producer and reader of the
        ``shadows`` record uses. Added: 2026-12-05"""
        import re

        import pythontk as ptk

        text = _package_text("Features", "ShadowPlane", "Model", "ShadowPlaneModel.cs")
        restated = {
            name: float(re.search(rf"public const double {name} = ([-+0-9.eE]+);", text).group(1))
            for name in ("GroundLift", "SourceRamp")
        }
        self.assertEqual(
            restated,
            {"GroundLift": ptk.ShadowRecord.GROUND_LIFT, "SourceRamp": ptk.ShadowRecord.SOURCE_RAMP},
        )

    def test_the_render_effects_importer_reads_the_declared_transport(self):
        """``RenderEffectsImporter`` splits a curve proxy's name and reads its
        channels as ``SceneRecords.TRANSPORT`` names them, a material's among
        them. Added: 2026-12-04"""
        import re

        import pythontk as ptk

        transport = ptk.SceneRecords.TRANSPORT
        text = _package_text("Features", "RenderEffects", "Editor", "RenderEffectsImporter.cs")
        consts = dict(re.findall(r'(\w+) = "([^"]*)"', " ".join(re.findall(r"internal const string ([^;]+);", text))))
        separator = consts.pop("Separator")
        body = re.search(r"bool MaterialChannel\(string channel\)\s*=>([^;]+);", text).group(1)
        material = {consts[name] for name in re.findall(r"channel == (\w+)", body)}
        self.assertEqual(
            (separator, set(consts.values()), material),
            (transport.separator, set(transport.channels), set(transport.material_channels)),
        )


if __name__ == "__main__":
    unittest.main()
