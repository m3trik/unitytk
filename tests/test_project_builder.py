"""Tests for unitytk.project_builder: the owned test and demo project, made by
Unity's CLI and linked to this checkout's package by one manifest line. No
editor runs here: the CLI is a stand-in that makes the folders it would."""

import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

try:
    from .base_test import UnityEnv, UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityEnv, UnityTkTestCase

import pythontk as ptk

from unitytk.project_builder import ProjectBuilder
from unitytk.unity_cli import UnityCli
from unitytk.unity_project import UnityProject

RESULTS = """<?xml version="1.0" encoding="utf-8"?>
<test-run result="Failed(Child)">
  <test-case fullname="A.Passes" result="Passed" />
  <test-case fullname="A.Fails" result="Failed"><failure><message>expected 1</message></failure></test-case>
  <test-case fullname="A.Skips" result="Skipped" />
  <test-case fullname="A.Assumes" result="Inconclusive"><reason><message>this project draws with Built-in</message></reason></test-case>
</test-run>
"""

#: Unity exits 2 for this run too: an inconclusive test and no failure.
INCONCLUSIVE = """<?xml version="1.0" encoding="utf-8"?>
<test-run result="Passed">
  <test-case fullname="A.Passes" result="Passed" />
  <test-case fullname="A.Assumes" result="Inconclusive"><reason><message>Built-in only</message></reason></test-case>
</test-run>
"""

NOTHING = """<?xml version="1.0" encoding="utf-8"?>
<test-run result="Passed" />
"""


def _pipeline_asset(project, name, body: bytes, quality: bool = False) -> Path:
    """A URP pipeline asset at ``Assets/Settings/<name>.asset`` with its
    ``.meta``, named by the project's graphics settings (*quality*: by a
    quality level, as a template's PC and Mobile assets are)."""
    import uuid

    settings = Path(project, "Assets", "Settings")
    settings.mkdir(parents=True, exist_ok=True)
    asset = settings / f"{name}.asset"
    asset.write_bytes(body)
    guid = uuid.uuid4().hex
    (settings / f"{name}.asset.meta").write_text(f"fileFormatVersion: 2\nguid: {guid}\n", encoding="utf-8")
    which = "QualitySettings.asset" if quality else "GraphicsSettings.asset"
    key = "customRenderPipeline" if quality else "m_CustomRenderPipeline"
    path = Path(project, "ProjectSettings", which)
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("a", encoding="utf-8") as fh:
        fh.write(f"  {key}: {{fileID: 11400000, guid: {guid}, type: 2}}\n")
    return asset


def _made_by_cli(path, version=None, template=None, timeout=None, cancel=None):
    """What ``unity projects new`` leaves: an imported project with a manifest."""
    folder = Path(path)
    for name in ("Assets", "ProjectSettings", "Packages"):
        (folder / name).mkdir(parents=True, exist_ok=True)
    (folder / "Packages" / "manifest.json").write_text(
        json.dumps({"dependencies": {"com.unity.render-pipelines.universal": "17.3.0"}}), encoding="utf-8"
    )
    return str(folder)


class TestProjectBuilder(UnityTkTestCase):
    """Added: 2026-11-04"""

    def setUp(self):
        super().setUp()
        UnityEnv.a_drive_with_room(self)
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.cache = Path(self._tmp.name)
        patches = [
            patch.object(UnityCli, "editors", return_value={"6000.3.10f1": "C:/U/Unity.exe"}),
            patch.object(ptk.UserConfig, "cache_dir", side_effect=lambda *parts, **_: self.cache.joinpath(*parts)),
            patch.dict(os.environ, {ProjectBuilder.ENV_VAR: ""}),
            # The temp folder is deeper than a URP project may be; the guard's own test sets it back.
            patch.object(ProjectBuilder, "URP_ROOT_MAX", 10_000),
        ]
        for p in patches:
            p.start()
            self.addCleanup(p.stop)

    def _manifest(self, folder):
        return json.loads(Path(folder, "Packages", "manifest.json").read_text(encoding="utf-8"))

    def test_it_is_made_once_by_the_cli_from_the_editors_template_and_linked_here(self):
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
            folder = ProjectBuilder.build()
            ProjectBuilder.build()
        made.assert_called_once()
        self.assertEqual(made.call_args.kwargs["template"], "com.unity.template.urp-blank")
        self.assertEqual(made.call_args.kwargs["version"], "6000.3.10f1")
        manifest = self._manifest(folder)
        self.assertEqual(
            manifest["dependencies"]["com.m3trik.unitytk"],
            "file:" + ProjectBuilder.package_dir().resolve().as_posix(),
        )
        self.assertEqual(manifest["testables"], ["com.m3trik.unitytk"])
        for name, version in ProjectBuilder.DOOR_PACKAGES.items():
            self.assertEqual(manifest["dependencies"][name], version)
        self.assertEqual(manifest["dependencies"]["com.unity.render-pipelines.universal"], "17.3.0", "the template's kept")

    def test_a_new_project_holds_what_the_cli_adds_to_the_version_it_is_tested_with(self):
        """The CLI adds ``com.unity.pipeline`` at its newest, and 1.2.0 does not
        compile in 6000.3.10f1 (``RuntimeHitTest.cs(104)``), so nothing in a new
        project did. One that is there keeps the version it states.
        Fixed: 2026-12-23"""

        def newest(path, **kwargs):
            _made_by_cli(path, **kwargs)
            manifest = self._manifest(path)
            manifest["dependencies"].update({"com.unity.pipeline": "1.2.0", "com.unity.cinemachine": "3.1.8"})
            Path(path, "Packages", "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")

        with patch.object(UnityCli, "create_project", side_effect=newest):
            folder = ProjectBuilder.build()
            manifest = self._manifest(folder)
            self.assertEqual(manifest["dependencies"]["com.unity.pipeline"], "1.0.1")
            self.assertEqual(manifest["dependencies"]["com.unity.cinemachine"], "3.1.8", "the rest is as it was made")
            for own in ("1.2.0", "0.9.0"):
                manifest["dependencies"]["com.unity.pipeline"] = own
                Path(folder, "Packages", "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
                ProjectBuilder.build()
                self.assertEqual(self._manifest(folder)["dependencies"]["com.unity.pipeline"], own)
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli):
            bare = ProjectBuilder.build(key="bare")
        self.assertNotIn("com.unity.pipeline", self._manifest(bare)["dependencies"], "one the CLI left out stays out")

    def test_builtin_takes_the_builtin_template_in_a_folder_of_its_own(self):
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
            urp = ProjectBuilder.build()
            builtin = ProjectBuilder.build(pipeline="builtin")
        self.assertNotEqual(urp, builtin)
        self.assertEqual(made.call_args.kwargs["template"], "com.unity.template.3d")
        with self.assertRaisesRegex(ValueError, "not one of"):
            ProjectBuilder.build(pipeline="hdrp")

    def test_a_dry_run_makes_and_writes_nothing(self):
        ctx = ptk.OpContext(dry_run=True)
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
            folder = ProjectBuilder.build(ctx=ctx)
        made.assert_not_called()
        self.assertFalse(Path(folder).exists())
        self.assertEqual([c.kind for c in ctx.changes], ["create"])

    def test_an_open_project_is_never_written(self):
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli):
            folder = ProjectBuilder.build()
        before = self._manifest(folder)
        before["dependencies"].pop("com.m3trik.unitytk")
        Path(folder, "Packages", "manifest.json").write_text(json.dumps(before), encoding="utf-8")
        with patch.object(ProjectBuilder, "open_by", return_value="its Temp/UnityLockfile is held"), patch.object(
            ProjectBuilder, "RELEASE_WAIT", 0.0
        ):
            with self.assertRaisesRegex(RuntimeError, "never close it yourself"):
                ProjectBuilder.build()
        self.assertNotIn("com.m3trik.unitytk", self._manifest(folder)["dependencies"])

    def test_a_key_builds_a_project_of_its_own_beside_the_owned_one(self):
        """Added: 2026-11-08"""
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
            owned = ProjectBuilder.build()
            keyed = ProjectBuilder.build(key="e2e")
            ProjectBuilder.build(key="e2e")
        self.assertEqual(made.call_count, 2, "each made once")
        self.assertEqual(Path(keyed), Path(owned).with_name("Unitytk-e2e"))
        self.assertEqual(self._manifest(keyed)["testables"], ["com.m3trik.unitytk"], "linked alike")
        for bad in ("", "e2e/../x", "a" * 17):
            with self.assertRaisesRegex(ValueError, "project key"):
                ProjectBuilder.folder("6000.3.10f1", key=bad)

    def test_no_editor_at_the_floor_says_what_to_install(self):
        with patch.object(UnityCli, "editors", return_value={"2022.3.40f1": "C:/U/2022/Unity.exe"}):
            with self.assertRaisesRegex(FileNotFoundError, "6000.3 or newer"):
                ProjectBuilder.build()

    def test_test_results_are_counted_with_their_failures(self):
        path = self.cache / "results.xml"
        path.write_text(RESULTS, encoding="utf-8")
        outcome = ProjectBuilder.parse(str(path))
        self.assertEqual(
            (outcome["total"], outcome["passed"], outcome["failed"], outcome["skipped"], outcome["inconclusive"]),
            (4, 1, 1, 1, 1),
        )
        self.assertEqual(outcome["failures"], [{"name": "A.Fails", "message": "expected 1"}])
        self.assertFalse(outcome["ok"])

    def test_the_verdict_is_the_results_files_not_the_exit_code(self):
        """Unity exits 2 for an inconclusive test as for a failed one, and a run
        of no test is no pass: an inconclusive case is reported, not failed.
        Added: 2026-11-04"""
        path = self.cache / "results.xml"
        path.write_text(INCONCLUSIVE, encoding="utf-8")
        outcome = ProjectBuilder.parse(str(path))
        self.assertTrue(outcome["ok"])
        self.assertEqual(outcome["inconclusives"], [{"name": "A.Assumes", "message": "Built-in only"}])
        path.write_text(NOTHING, encoding="utf-8")
        outcome = ProjectBuilder.parse(str(path))
        self.assertEqual(outcome["total"], 0)
        self.assertFalse(outcome["ok"], "0 of 0 is not a pass")

    def test_a_run_reads_its_verdict_from_its_results(self):
        """Added: 2026-11-04"""
        project = _made_by_cli(self.cache / "P")
        (Path(project) / "ProjectSettings" / "ProjectVersion.txt").write_text(
            "m_EditorVersion: 6000.3.10f1\n", encoding="utf-8"
        )

        def run(exe, args, **_):
            Path(args[args.index("-testResults") + 1]).write_text(INCONCLUSIVE, encoding="utf-8")
            return subprocess.CompletedProcess(args, 2)

        with patch.object(ptk.AppLauncher, "run", side_effect=run) as launched:
            outcome = ProjectBuilder.test(project=project)
        self.assertEqual(launched.call_args[0][0], "C:/U/Unity.exe", "the editor the project names")
        self.assertEqual((outcome["code"], outcome["ok"], outcome["inconclusive"]), (2, True, 1))

    def test_the_first_build_reports_its_progress_and_a_cancel_takes_the_half_made_project_away(self):
        """Its first build takes minutes inside an operation call: progress
        through the context, and a cancel stops the CLI (CODE_STANDARD
        section 15). Added: 2026-11-04"""
        heard = []
        ctx = ptk.OpContext(on_progress=lambda fraction, message: heard.append((fraction, message)))
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
            ProjectBuilder.build(ctx=ctx)
        self.assertEqual([f for f, _ in heard], [0.0, 1.0])
        self.assertIn("about 4 minutes", heard[0][1])
        self.assertIsNotNone(made.call_args.kwargs["cancel"], "the CLI hears the cancel")

        scope = ptk.CancelScope()
        ctx = ptk.OpContext(scope=scope)

        def cancelled(path, cancel=None, **_):
            _made_by_cli(path)
            scope.cancel("stop")
            cancel()

        with patch.object(UnityCli, "create_project", side_effect=cancelled), patch.object(
            UnityCli, "unregister", return_value=True
        ) as forgot:
            with self.assertRaises(ptk.OperationCancelled):
                ProjectBuilder.build(pipeline="builtin", ctx=ctx)
        folder = ProjectBuilder.folder("6000.3.10f1", "builtin")
        self.assertFalse(folder.exists(), "no half-made project is left to refuse the next build")
        forgot.assert_called_once_with(str(folder))

    def test_a_folder_that_holds_no_project_is_refused_and_left_alone(self):
        """The make's cleanup deleted whatever was at the folder when the CLI
        failed there, a folder this call never made included. Added: 2026-11-08"""
        folder = ProjectBuilder.folder("6000.3.10f1")
        folder.mkdir(parents=True)
        (folder / "notes.txt").write_text("someone's", encoding="utf-8")
        with patch.object(UnityCli, "create_project", side_effect=RuntimeError("a folder that exists")) as made:
            with self.assertRaisesRegex(RuntimeError, "holds no Unity project"):
                ProjectBuilder.build()
        made.assert_not_called()
        self.assertTrue((folder / "notes.txt").is_file())

    def test_its_projects_stand_on_a_drive_with_room_whatever_this_machines_has(self):
        """Measured 2026-12-08: this suite fakes Unity and builds in a temp folder, yet 13 of its tests
        failed on a machine whose drive had 3.9 GB free (the builder asks for 4): the room check read
        the real drive. The suite stands on a drive of its own (``UnityEnv.a_drive_with_room``)."""
        self.assertEqual(UnityProject.free_bytes(self.cache), UnityEnv.ROOMY_BYTES)

    def test_a_drive_without_room_for_a_project_is_refused_before_unity_starts(self):
        """Measured 2026-11-24: a drive at 327 MB free let Unity's CLI run two
        minutes and die in its package import (ENOSPC). Added: 2026-11-24"""
        full = SimpleNamespace(free=UnityProject.ROOM_BYTES - 1)
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made, patch(
            "shutil.disk_usage", return_value=full
        ):
            with self.assertRaisesRegex(UnityProject.NoRoom, r"GB free.*UNITYTK_TEMP_PROJECTS"):
                ProjectBuilder.build()
        made.assert_not_called()
        self.assertFalse(ProjectBuilder.folder("6000.3.10f1").exists())

    def test_a_failed_make_takes_away_only_what_it_made(self):
        """Added: 2026-11-08"""
        def fails(path, **_):
            _made_by_cli(path)
            raise RuntimeError("Unknown template")

        with patch.object(UnityCli, "create_project", side_effect=fails), patch.object(
            UnityCli, "unregister", return_value=True
        ) as forgot:
            with self.assertRaisesRegex(RuntimeError, "Unknown template"):
                ProjectBuilder.build()
        folder = ProjectBuilder.folder("6000.3.10f1")
        self.assertFalse(folder.exists())
        self.assertEqual(sorted(p.name for p in folder.parent.iterdir() if p.name != folder.name + ".lock"), [])
        forgot.assert_called_once_with(str(folder))

    def test_a_half_made_project_a_killed_build_left_is_made_again(self):
        """A build killed mid-make (no cleanup ran) left a folder that passes
        ``is_project``: its marker says this tooling made it. Added: 2026-11-08"""
        folder = ProjectBuilder.folder("6000.3.10f1")
        _made_by_cli(folder)
        (folder / "Assets" / "half.txt").write_text("x", encoding="utf-8")
        ProjectBuilder._pending(folder).write_text("4242", encoding="utf-8")
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made, patch.object(
            UnityCli, "unregister", return_value=True
        ):
            ProjectBuilder.build()
        made.assert_called_once()
        self.assertFalse((folder / "Assets" / "half.txt").exists())
        self.assertFalse(ProjectBuilder._pending(folder).exists())

    def test_a_leftover_that_could_not_be_removed_is_never_taken_for_a_project(self):
        """The cleanup's ``rmtree`` ignored its errors: a project a held file
        kept half of passed ``is_project`` on the next build. Added: 2026-11-08"""
        def fails(path, **_):
            _made_by_cli(path)
            raise RuntimeError("Unknown template")

        folder = ProjectBuilder.folder("6000.3.10f1")
        with patch("shutil.rmtree"), patch.object(ProjectBuilder, "REMOVE_TRIES", 1), patch.object(
            UnityCli, "unregister", return_value=True
        ):
            with patch.object(UnityCli, "create_project", side_effect=fails):
                with self.assertRaisesRegex(RuntimeError, "Unknown template"):
                    ProjectBuilder.build()
            self.assertTrue(ProjectBuilder.is_project(folder), "the stand-in removal left it")
            with patch.object(UnityCli, "create_project", side_effect=_made_by_cli) as made:
                with self.assertRaisesRegex(RuntimeError, "could not be removed"):
                    ProjectBuilder.build()
            made.assert_not_called()

    def test_two_builds_of_one_project_take_turns(self):
        """Two runs building the one project at once both made it. Added: 2026-11-08"""
        import threading

        started, release = threading.Event(), threading.Event()

        def slow(path, **_):
            started.set()
            release.wait(10)
            return _made_by_cli(path)

        results, errors = [], []

        def build():
            try:
                results.append(ProjectBuilder.build())
            except Exception as error:  # noqa: BLE001
                errors.append(error)

        with patch.object(UnityCli, "create_project", side_effect=slow) as made, patch.object(
            ProjectBuilder, "LOCK_POLL", 0.01
        ):
            first = threading.Thread(target=build)
            first.start()
            self.assertTrue(started.wait(10))
            second = threading.Thread(target=build)
            second.start()
            second.join(0.3)
            self.assertTrue(second.is_alive(), "the second build waits for the first")
            release.set()
            first.join(10)
            second.join(10)
        self.assertEqual(errors, [])
        self.assertEqual(made.call_count, 1)
        self.assertEqual(len(set(results)), 1)

    def _project(self):
        project = _made_by_cli(self.cache / "P")
        (Path(project) / "ProjectSettings" / "ProjectVersion.txt").write_text(
            "m_EditorVersion: 6000.3.10f1\n", encoding="utf-8"
        )
        return project

    def test_a_run_that_wrote_no_results_says_why_with_the_logs_end(self):
        """Added: 2026-11-08"""
        project = self._project()

        def run(exe, args, **_):
            log = Path(args[args.index("-logFile") + 1])
            log.write_text("starting\nAssets/A.cs(1,1): error CS0246: no type Foo\nAborting\n", encoding="utf-8")
            return subprocess.CompletedProcess(args, 1)

        with patch.object(ptk.AppLauncher, "run", side_effect=run):
            with self.assertRaises(RuntimeError) as raised:
                ProjectBuilder.test(project=project)
        message = str(raised.exception)
        self.assertIn("wrote no test results", message)
        self.assertIn("do not compile", message)
        self.assertIn("Aborting", message, "the log's last lines")
        self.assertIn("editor.log", message)

    def test_a_run_past_its_timeout_ends_the_editors_tree_and_says_so(self):
        """``AppLauncher.run``'s ``TimeoutExpired`` was neither documented nor
        caught: a traceback after an hour, the import workers left behind.
        Added: 2026-11-08"""
        project = self._project()

        def run(exe, args, **_):
            Path(args[args.index("-logFile") + 1]).write_text("importing\nstill importing\n", encoding="utf-8")
            raise subprocess.TimeoutExpired(exe, 5.0)

        with patch.object(ptk.AppLauncher, "run", side_effect=run) as launched:
            with self.assertRaisesRegex(RuntimeError, r"did not finish within 5 s(.|\n)*still importing"):
                ProjectBuilder.test(project=project, timeout=5.0)
        self.assertTrue(launched.call_args.kwargs["hidden"], "in a job that ends everything it started")
        self.assertEqual(launched.call_args.kwargs["timeout"], 5.0)

    def test_a_finished_run_whose_editor_is_slow_to_close_counts(self):
        """Its results were whole, and the run was told as one that did not run. Half a results
        file is no finished run. Added: 2026-12-24"""
        project = self._project()

        def slow(written):
            def run(exe, args, **_):
                Path(args[args.index("-logFile") + 1]).write_text("closing\n", encoding="utf-8")
                Path(args[args.index("-testResults") + 1]).write_text(written, encoding="utf-8")
                raise subprocess.TimeoutExpired(exe, 5.0)

            return patch.object(ptk.AppLauncher, "run", side_effect=run)

        with slow(INCONCLUSIVE):
            outcome = ProjectBuilder.test(project=project, timeout=5.0)
        self.assertEqual((outcome["code"], outcome["ok"], outcome["inconclusive"]), (None, True, 1))
        with slow(INCONCLUSIVE[: len(INCONCLUSIVE) // 2]):
            with self.assertRaisesRegex(RuntimeError, "did not finish within 5 s"):
                ProjectBuilder.test(project=project, timeout=5.0)

    def test_the_filter_is_unitys_test_filter(self):
        """Added: 2026-11-08"""
        project = self._project()

        def run(exe, args, **_):
            Path(args[args.index("-testResults") + 1]).write_text(INCONCLUSIVE, encoding="utf-8")
            return subprocess.CompletedProcess(args, 0)

        with patch.object(ptk.AppLauncher, "run", side_effect=run) as launched:
            ProjectBuilder.test(project=project, test_filter="Kernel.Json|Records")
            args = launched.call_args.kwargs.get("args") or launched.call_args[0][1]
            self.assertEqual(args[args.index("-testFilter") + 1], "Kernel.Json|Records")
            ProjectBuilder.test(project=project, platform="PlayMode")
            args = launched.call_args.kwargs.get("args") or launched.call_args[0][1]
            self.assertNotIn("-testFilter", args)
            self.assertEqual(args[args.index("-testPlatform") + 1], "PlayMode")

    def test_a_project_an_editor_has_open_is_never_tested(self):
        """Added: 2026-11-08"""
        project = self._project()
        with patch.object(ProjectBuilder, "open_by", return_value="Unity (pid 7) has it open"), patch.object(
            ptk.AppLauncher, "run"
        ) as launched:
            with self.assertRaisesRegex(RuntimeError, "never close it yourself"):
                ProjectBuilder.test(project=project)
        launched.assert_not_called()

    def test_a_folder_too_deep_for_urps_imports_is_refused_with_its_fix(self):
        """The margin is derived: MAX_PATH less URP's deepest import below a
        project root. Added: 2026-11-04"""
        from unitytk.unity_project import UnityProject

        self.assertEqual(UnityProject.URP_ROOT_MAX, UnityProject.MAX_PATH - UnityProject.URP_IMPORT_DEPTH)
        self.assertEqual(UnityProject.URP_ROOT_MAX, 101)
        deep = str(self.cache / ("d" * 120))
        with patch.dict(os.environ, {ProjectBuilder.ENV_VAR: deep}), patch.object(
            ProjectBuilder, "URP_ROOT_MAX", UnityProject.URP_ROOT_MAX
        ), patch.object(UnityCli, "create_project") as made:
            with self.assertRaisesRegex(ValueError, ProjectBuilder.ENV_VAR):
                ProjectBuilder.build()
            made.assert_not_called()
            # Built-in carries no URP: its own folder is no concern of URP's.
            with patch.object(UnityCli, "create_project", side_effect=_made_by_cli):
                ProjectBuilder.build(pipeline="builtin")

    def test_the_builder_and_the_host_share_one_project_layer_and_import_neither_way(self):
        """The manifest, the package line and the open guard have one home
        below both. Added: 2026-11-04"""
        import ast

        from unitytk.unity_host import UnityHost
        from unitytk.unity_project import UnityProject

        self.assertTrue(issubclass(ProjectBuilder, UnityProject) and issubclass(UnityHost, UnityProject))
        source = Path(__file__).resolve().parents[1] / "unitytk" / "project_builder.py"
        tree = ast.parse(source.read_text(encoding="utf-8"))
        imported = {node.module for node in ast.walk(tree) if isinstance(node, ast.ImportFrom) and node.module}
        self.assertNotIn("unitytk.unity_host", imported)

    def test_its_urp_pipeline_assets_smooth_their_edges_asked_first_once(self):
        """The URP template ships MSAA off: each pipeline asset gets 4x, its line
        endings kept, a plan writes nothing, a second run writes nothing.
        Added: 2026-11-21"""
        project = self.cache / "proj"
        pc = _pipeline_asset(project, "PC_RPAsset", b"MonoBehaviour:\r\n  m_RendererDataList:\r\n  - {fileID: 1}\r\n  m_MSAA: 1\r\n  m_RenderScale: 1\r\n",
                             quality=True)
        other = project / "Assets" / "Settings" / "Volume.asset"
        other.write_bytes(b"MonoBehaviour:\n  m_MSAA: 1\n")
        plan = ptk.OpContext(dry_run=True)
        self.assertEqual(ProjectBuilder.tune_pipeline(project, plan), [str(pc)])
        self.assertIn(b"m_MSAA: 1", pc.read_bytes(), "a plan writes nothing")
        self.assertEqual(ProjectBuilder.tune_pipeline(project), [str(pc)])
        self.assertIn(b"  m_MSAA: 4\r\n  m_RenderScale: 1\r\n", pc.read_bytes())
        self.assertEqual(other.read_bytes(), b"MonoBehaviour:\n  m_MSAA: 1\n", "no pipeline asset: left as it is")
        self.assertEqual(ProjectBuilder.tune_pipeline(project), [], "set already")

    def test_the_owned_project_is_tuned_and_a_keyed_one_keeps_its_rendering_unless_asked(self):
        """``build`` tuned every project's rendering, a person's keyed play
        project included; now the owned project by default, a keyed one only
        with ``tuned=True``, and ``tuned=False`` leaves the owned one alone.
        Added: 2026-11-24"""

        def made(path, **kwargs):
            folder = Path(_made_by_cli(path, **kwargs))
            _pipeline_asset(folder, "PC_RPAsset", b"MonoBehaviour:\n  m_RendererDataList:\n  - {fileID: 1}\n  m_MSAA: 1\n")
            return str(folder)

        def msaa(folder):
            return Path(folder, "Assets", "Settings", "PC_RPAsset.asset").read_bytes()

        with patch.object(UnityCli, "create_project", side_effect=made), patch.object(ProjectBuilder, "import_samples"):
            owned = ProjectBuilder.build()
            self.assertIn(b"m_MSAA: 4", msaa(owned), "the owned project: tuned")
            keyed = ProjectBuilder.build(key="play")
            self.assertIn(b"m_MSAA: 1", msaa(keyed), "a keyed project's rendering: its own")
            ProjectBuilder.build(key="play", tuned=True)
            self.assertIn(b"m_MSAA: 4", msaa(keyed), "tuned where asked")
            Path(owned, "Assets", "Settings", "PC_RPAsset.asset").write_bytes(msaa(owned).replace(b"m_MSAA: 4", b"m_MSAA: 2"))
            ProjectBuilder.build(tuned=False)
            self.assertIn(b"m_MSAA: 2", msaa(owned), "left alone where asked")

    def test_a_project_built_without_tests_offers_none_of_the_tests_behaviors(self):
        """The user (2026-11-30): the + menu offered "Test Tick" in their play
        project, which listed the package under ``testables`` as every built
        project did, so its tests' own behaviors compiled there. ``tests=False``
        takes the package out of it; the default keeps it for the projects that
        run its tests. Added: 2026-11-30"""
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli), patch.object(ProjectBuilder, "import_samples"):
            keyed = ProjectBuilder.build(key="play")
            self.assertEqual(self._manifest(keyed)["testables"], ["com.m3trik.unitytk"], "the default: its tests compile there")
            ProjectBuilder.build(key="play", tests=False)
            self.assertNotIn("testables", self._manifest(keyed), "taken out; the list empty, it goes")
            self.assertIn("com.m3trik.unitytk", self._manifest(keyed)["dependencies"], "the package itself stays")
        kept = ProjectBuilder.linked({"testables": ["com.other"]}, ProjectBuilder.package_dir(), tests=False)
        self.assertEqual(kept["testables"], ["com.other"], "another package's tests are the project's own")

    def test_a_newer_editors_own_packages_are_used(self):
        """An editor ships the packages made for it (no download, and older ones
        may not compile in it): a newer one of the package's doors is taken, an
        older one never. Added: 2026-12-25"""
        editor = self.cache / "Editor" / "Unity.exe"
        shipped = editor.parent / "Data/Resources/PackageManager/Editor/manifest.json"
        shipped.parent.mkdir(parents=True)
        shipped.write_text(json.dumps({"packages": {
            "com.unity.xr.interaction.toolkit": {"version": "3.10.0"}, "com.unity.inputsystem": {"version": "1.2.0"},
            "com.unity.test-framework": {"minimumVersion": "9.0.0"},
        }}), encoding="utf-8")
        with patch.object(UnityCli, "create_project", side_effect=_made_by_cli), patch.object(
            UnityCli, "editors", return_value={"6000.7.1f1": str(editor)}
        ), patch.object(ProjectBuilder, "import_samples"):
            wanted = self._manifest(ProjectBuilder.build(key="new"))["dependencies"]
        self.assertEqual(wanted["com.unity.xr.interaction.toolkit"], "3.10.0", "the editor's, by number and not by text")
        for name in ("com.unity.inputsystem", "com.unity.test-framework"):
            self.assertEqual(wanted[name], ProjectBuilder.DOOR_PACKAGES[name], "the version the package is tested with")

    def test_the_tuning_is_its_parameters(self):
        """Each tuned setting is a parameter, today's values its defaults.
        Added: 2026-11-24"""
        project = self.cache / "proj"
        pc = _pipeline_asset(project, "PC_RPAsset", b"MonoBehaviour:\n  m_RendererDataList:\n  - {fileID: 1}\n  m_MSAA: 1\n")
        written = ProjectBuilder.tune_pipeline(project, pipeline_settings={"m_MSAA": "8"})
        self.assertEqual(written, [str(pc)])
        self.assertIn(b"m_MSAA: 8", pc.read_bytes())

    def test_a_project_is_muted_asked_first_once_and_can_sound_again(self):
        """Tests and agent sessions run unattended: the global volume goes to 0
        (sources still play, so audio tests hold), line endings kept, a plan
        writes nothing, a second run writes nothing; ``muted=False`` undoes it.
        Added: 2026-11-21"""
        project = self.cache / "proj"
        (project / "ProjectSettings").mkdir(parents=True)
        audio = project / "ProjectSettings" / "AudioManager.asset"
        audio.write_bytes(b"AudioManager:\r\n  m_Volume: 1\r\n  m_DisableAudio: 0\r\n")
        self.assertEqual(ProjectBuilder.mute(project, ctx=ptk.OpContext(dry_run=True)), [str(audio)])
        self.assertIn(b"m_Volume: 1\r\n", audio.read_bytes(), "a plan writes nothing")
        self.assertEqual(ProjectBuilder.mute(project), [str(audio)])
        self.assertEqual(audio.read_bytes(), b"AudioManager:\r\n  m_Volume: 0\r\n  m_DisableAudio: 0\r\n")
        self.assertEqual(ProjectBuilder.mute(project), [], "muted already")
        self.assertEqual(ProjectBuilder.mute(project, muted=False), [str(audio)])
        self.assertIn(b"m_Volume: 1\r\n", audio.read_bytes())
        self.assertEqual(ProjectBuilder.mute(self.cache / "none"), [], "no project: nothing")

    def test_the_pipeline_assets_are_those_the_settings_name_and_no_other(self):
        """``tune_pipeline`` read every ``*.asset`` under ``Assets`` to find the
        pipeline assets; they are the ones the graphics and quality settings
        name, by GUID, and an asset that only looks like one (a copy no setting
        names, a sample's) is left as it is. Added: 2026-11-24"""
        project = self.cache / "proj"
        body = b"MonoBehaviour:\n  m_RendererDataList:\n  - {fileID: 1}\n  m_MSAA: 1\n"
        drawn = _pipeline_asset(project, "PC_RPAsset", body)
        level = _pipeline_asset(project, "Mobile_RPAsset", body, quality=True)
        unnamed = Path(project, "Assets", "Samples", "Copy_RPAsset.asset")
        unnamed.parent.mkdir(parents=True)
        unnamed.write_bytes(body)
        self.assertEqual(ProjectBuilder.pipeline_assets(project), sorted([drawn, level]))
        self.assertEqual(sorted(ProjectBuilder.tune_pipeline(project)), sorted([str(drawn), str(level)]))
        self.assertEqual(unnamed.read_bytes(), body, "no setting names it: left as it is")
        self.assertEqual(ProjectBuilder.pipeline_assets(self.cache / "none"), [], "no project: none")

    def test_its_urp_renderers_keep_the_templates_settings(self):
        """A tuned project's renderers stay as its template made them (its
        path, its screen-space occlusion): what a delivery needs of them, the
        package's own checks name, as in a person's project. Added: 2026-11-24"""
        project = self.cache / "proj"
        settings = project / "Assets" / "Settings"
        settings.mkdir(parents=True)
        renderer = settings / "PC_Renderer.asset"
        made = (
            b"--- !u!114 &1\r\nMonoBehaviour:\r\n  m_Name: PC_Renderer\r\n  m_RendererFeatures:\r\n  - {fileID: 2}\r\n  m_RenderingMode: 2\r\n"
            b"--- !u!114 &2\r\nMonoBehaviour:\r\n  m_Name: ScreenSpaceAmbientOcclusion\r\n  m_Active: 1\r\n"
        )
        renderer.write_bytes(made)
        self.assertEqual(ProjectBuilder.tune_pipeline(project), [])
        self.assertEqual(renderer.read_bytes(), made, "its Forward+ path and its occlusion kept")


class TestSampleImport(UnityTkTestCase):
    """The package's samples, copied in where the Package Manager imports
    them. A stand-in package with one sample. Added: 2026-11-05"""

    FILES = {
        "Model.fbx": b"a delivery",
        "Model.fbx.meta": b"fileFormatVersion: 2\nguid: 0123\n",
        "Editor.meta": b"fileFormatVersion: 2\nguid: 4567\n",
        "Editor/Recipe.cs": b"// the demo recipe\n",
        "Editor/Recipe.cs.meta": b"fileFormatVersion: 2\nguid: 89ab\n",
    }

    def setUp(self):
        super().setUp()
        UnityEnv.a_drive_with_room(self)
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name)
        self.package = root / "com.example.pkg"
        self.source = self.package / "Samples~" / "Demo"
        for rel, data in self.FILES.items():
            (self.source / rel).parent.mkdir(parents=True, exist_ok=True)
            (self.source / rel).write_bytes(data)
        self._manifest("1.2.0")
        self.project = root / "Project"
        (self.project / "Assets").mkdir(parents=True)

    def _manifest(self, version):
        (self.package / "package.json").write_text(
            json.dumps({"name": "com.example.pkg", "version": version, "displayName": "Pkg",
                        "samples": [{"displayName": "Demo", "description": "d", "path": "Samples~/Demo"}]}),
            encoding="utf-8",
        )

    def _imported(self, version="1.2.0"):
        return self.project / "Assets" / "Samples" / "Pkg" / version / "Demo"

    def test_each_sample_lands_where_the_package_manager_imports_it_whole(self):
        copied = ProjectBuilder.import_samples(self.project, self.package)
        self.assertEqual(copied, [str(self._imported())])
        for rel, data in self.FILES.items():
            self.assertEqual((self._imported() / rel).read_bytes(), data, rel)

    def test_an_unchanged_sample_is_left_with_what_its_recipe_built_and_a_changed_one_is_replaced(self):
        ProjectBuilder.import_samples(self.project, self.package)
        built = self._imported() / "Demo.unity"
        built.write_text("the demo scene", encoding="utf-8")
        self.assertEqual(ProjectBuilder.import_samples(self.project, self.package), [], "unchanged: no copy")
        self.assertTrue(built.is_file())

        (self.source / "Editor" / "Recipe.cs").write_bytes(b"// changed\n")
        (self.source / "Model.fbx").unlink()
        self.assertEqual(ProjectBuilder.import_samples(self.project, self.package), [str(self._imported())])
        self.assertEqual((self._imported() / "Editor" / "Recipe.cs").read_bytes(), b"// changed\n")
        self.assertFalse((self._imported() / "Model.fbx").exists(), "a re-import replaces the folder whole")
        self.assertFalse(built.exists())

    def test_a_replacement_is_delivered_in_place_of_the_samples_file_until_a_build_without_it(self):
        """Added: 2026-11-08"""
        twin = Path(self._tmp.name) / "twin"
        twin.mkdir()
        (twin / "Model.fbx").write_bytes(b"another producer's delivery")
        copied = ProjectBuilder.import_samples(self.project, self.package, replacements={"Demo": twin})
        self.assertEqual(copied, [str(self._imported())])
        self.assertEqual((self._imported() / "Model.fbx").read_bytes(), b"another producer's delivery")
        self.assertEqual(
            (self._imported() / "Editor" / "Recipe.cs").read_bytes(), self.FILES["Editor/Recipe.cs"], "the rest is the sample's"
        )
        self.assertEqual(ProjectBuilder.import_samples(self.project, self.package, replacements={"Demo": twin}), [], "unchanged")
        self.assertEqual(ProjectBuilder.import_samples(self.project, self.package), [str(self._imported())], "without it")
        self.assertEqual((self._imported() / "Model.fbx").read_bytes(), b"a delivery", "the sample's own again")

    def test_a_replacement_names_a_sample_and_only_its_files_before_anything_is_copied(self):
        """Added: 2026-11-08"""
        twin = Path(self._tmp.name) / "twin"
        twin.mkdir()
        with self.assertRaisesRegex(ValueError, "holds no file"):
            ProjectBuilder.import_samples(self.project, self.package, replacements={"Demo": twin})
        (twin / "Other.fbx").write_bytes(b"x")
        with self.assertRaisesRegex(ValueError, "holds no Other.fbx"):
            ProjectBuilder.import_samples(self.project, self.package, replacements={"Demo": twin})
        with self.assertRaisesRegex(ValueError, "named Nope"):
            ProjectBuilder.import_samples(self.project, self.package, replacements={"Nope": twin})
        self.assertFalse((self.project / "Assets" / "Samples").exists())

    def test_another_versions_samples_leave(self):
        ProjectBuilder.import_samples(self.project, self.package)
        self._manifest("1.3.0")
        ProjectBuilder.import_samples(self.project, self.package)
        self.assertTrue(self._imported("1.3.0").is_dir())
        self.assertFalse(self._imported("1.2.0").parent.exists(), "one version's assemblies, never two")

    def test_a_sample_the_package_no_longer_lists_leaves_and_a_folder_it_did_not_copy_stays(self):
        """Bug: a sample the package renamed stayed in the owned project beside the new one, its recipe
        no longer compiling: every editor run failed on it. Fixed: 2026-11-25"""
        ProjectBuilder.import_samples(self.project, self.package)
        own = self._imported().parent / "Mine"  # a folder a person made there: no stamp, not the builder's
        own.mkdir()
        (own / "Notes.txt").write_text("kept", encoding="utf-8")
        (self.source.parent / "Demo").rename(self.source.parent / "Tour")
        (self.package / "package.json").write_text(
            json.dumps({"name": "com.example.pkg", "version": "1.2.0", "displayName": "Pkg",
                        "samples": [{"displayName": "Tour", "description": "d", "path": "Samples~/Tour"}]}),
            encoding="utf-8",
        )
        Path(str(self._imported()) + ".meta").write_text("fileFormatVersion: 2\n", encoding="utf-8")
        plan = ptk.OpContext(dry_run=True)
        ProjectBuilder.import_samples(self.project, self.package, ctx=plan)
        self.assertEqual([c.kind for c in plan.changes], ["delete", "write"], "the sample that left, then the one that came")
        self.assertTrue(self._imported().is_dir(), "a dry run removes nothing")
        ProjectBuilder.import_samples(self.project, self.package)
        self.assertFalse(self._imported().exists(), "the sample the package no longer lists is gone")
        self.assertFalse(Path(str(self._imported()) + ".meta").exists(), "with its meta")
        self.assertTrue((self._imported().parent / "Tour" / "Editor" / "Recipe.cs").is_file())
        self.assertTrue((own / "Notes.txt").is_file(), "what the builder did not copy stays")

    def test_a_dry_run_plans_the_copy_and_writes_nothing(self):
        ctx = ptk.OpContext(dry_run=True)
        self.assertEqual(ProjectBuilder.import_samples(self.project, self.package, ctx=ctx), [])
        self.assertFalse((self.project / "Assets" / "Samples").exists())
        self.assertEqual([c.kind for c in ctx.changes], ["write"])

    def test_the_build_imports_this_checkouts_samples(self):
        with patch.object(UnityCli, "editors", return_value={"6000.3.10f1": "C:/U/Unity.exe"}), patch.object(
            ptk.UserConfig, "cache_dir", side_effect=lambda *parts, **_: Path(self._tmp.name).joinpath(*parts)
        ), patch.dict(os.environ, {ProjectBuilder.ENV_VAR: ""}), patch.object(
            ProjectBuilder, "URP_ROOT_MAX", 10_000
        ), patch.object(UnityCli, "create_project", side_effect=_made_by_cli):
            folder = ProjectBuilder.build()
        package = ProjectBuilder.package_dir()
        samples = ProjectBuilder.samples(package)
        self.assertTrue(samples, "the package lists its samples")
        for sample in samples:
            imported = ProjectBuilder.sample_folder(folder, package, sample)
            for path in Path(sample["source"]).rglob("*"):
                if path.is_file():
                    rel = path.relative_to(sample["source"])
                    self.assertEqual((imported / rel).read_bytes(), path.read_bytes(), rel)


if __name__ == "__main__":
    unittest.main()
