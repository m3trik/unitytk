# !/usr/bin/python
# coding=utf-8
"""Tests that a sheet's spec is declared once and every restatement follows it.

The spec is the template (pythontk's ``mapping/<template>.json``): its columns and its
actions, each word with its cells and settings. Everything else restates part of it and is
held to it here: the starter sheets an author copies, and the Unity package's builders (the
Tasks kit's C#), where each word is a block, registered by the word's own name, that reads its
row as written: its settings by the sheet's names."""

import os
import re
import sys
import unittest
from pathlib import Path

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase

from pythontk.core_utils.engines.shots.manifest.mapping import Mapping

from unitytk.sheets import SheetCheck

KIT = Path(__file__).resolve().parent.parent / "com.m3trik.unitytk" / "Kits" / "Tasks" / "Editor"

#: The settings a template declares that no block reads yet: each a gap, listed so it is closed on purpose (a setting
#: read leaves this list, and the test says so).
NOT_CARRIED: dict = {}
#: What the reader itself binds of a word's settings, beside the setting as written (an ``object`` setting: its node).
BOUND_BY_THE_READER = {"where"}
#: The package's constants a kit setting starts at, by their values (``ghostFalloff = Fade.DefaultFalloff``).
KIT_CONSTANTS = {"DefaultFalloff": "0.5"}
#: How a block reads its row as written (``Blocks``): a setting, or a cell, by its name.
_READS = re.compile(r"Blocks\.(?:Setting|Is|Written|SpanEnd|Stray|Cell)\(row,\s*(?:step,\s*plan,\s*)?([^,)]+)")
#: A sheet name a block hands on under the kit's (``Blocks.Kit(row, part, ("size", nameof(TaskSettings.ringSize)))``).
_RENAMES = re.compile(r'\("(\w+)",\s*nameof\(TaskSettings\.(\w+)\)\)')


def _actions(template: str) -> dict:
    return Mapping.load_mapping(template)["columns"]["actions"]


def _kit_constants() -> dict:
    """The kit's names for the plan's values (``TaskKit.Fields``): ``Image`` -> ``image``."""
    return dict(re.findall(r'(\w+) = "(\w+)"', (KIT / "TaskKit.cs").read_text(encoding="utf-8-sig")))


def _blocks() -> dict:
    """``{word: its block's C# source}``: every builder the kit registers by a name of its own (no ``Of``: no block's
    part) whose class is a block (``IManifestBlock``, ``TaskBlock``)."""
    found = {}
    for path in sorted((KIT / "Behaviors").glob("*.cs")):
        source = path.read_text(encoding="utf-8-sig")
        if not re.search(r"class \w+ : [^{]*\b(IManifestBlock|TaskBlock)\b", source):
            continue
        for mark in re.finditer(r'\[TaskBehavior\("(\w+)"(.*?)\)\]\s*(?=\[|internal|public)', source, re.S):
            if "Of = " not in mark.group(2):
                found[mark.group(1)] = source
    return found


def _settings_fields() -> dict:
    """``{field: initial value}`` of the kit's settings (``TaskSettings``), each public field's."""
    text = (KIT / "TaskSettings.cs").read_text(encoding="utf-8-sig")
    fields = {name: "" for name in re.findall(r"public\s+[\w.\[\]]+\s+(\w+)\s*(?:=|;)", text)}
    fields.update(dict(re.findall(r"public\s+[\w.\[\]]+\s+(\w+)\s*=\s*([^;]+);", text)))
    return fields


def _read_by(source: str) -> set:
    """The names a block's source reads of its row as written: through ``Blocks`` (a literal, or a ``TaskKit.Fields``
    name), and each name it hands on under the kit's."""
    constants = _kit_constants()
    names = set()
    for argument in _READS.findall(source):
        argument = argument.strip()
        if argument.startswith('"'):
            names.add(argument.strip('"'))
        elif argument.startswith("TaskKit.Fields."):
            names.add(constants.get(argument.rsplit(".", 1)[-1], argument))
    for listed in re.findall(r"foreach\s*\(\s*string\s+\w+\s+in\s+new\[\]\s*\{([^}]*)\}", source):  # { "hold", "release" }
        for literal in re.findall(r'"(\w+)"', listed):
            names.add(literal)
        for constant in re.findall(r"TaskKit\.Fields\.(\w+)", listed):
            names.add(constants.get(constant, constant))
    return names | {sheet for sheet, _ in _RENAMES.findall(source)}


class SpecTestCase(UnityTkTestCase):
    def test_every_word_of_the_templates_is_a_block_of_the_kit_and_no_other_name_is(self):
        declared = {w for name in ("interactive", "linear") for w in _actions(name) if w}
        self.assertEqual(set(_blocks()), declared)

    def test_every_setting_a_word_declares_is_read_by_its_block_or_is_a_listed_gap(self):
        blocks, held = _blocks(), set(_settings_fields())
        gaps = {}
        for word, declared in _actions("interactive").items():
            # A setting the kit's settings hold by the sheet's own name is handed on as it is (Blocks.Kit).
            read = _read_by(blocks[word]) | held | BOUND_BY_THE_READER
            missing = set(declared.get("settings") or {}) - read
            if missing:
                gaps[word] = missing
        self.assertEqual(gaps, NOT_CARRIED)

    def test_a_block_reads_only_what_its_word_declares(self):
        cells = {"target", "with", "clip", "members", "label", "to"}
        for word, source in _blocks().items():
            declared = _actions("interactive")[word]
            with self.subTest(word=word):
                self.assertEqual(_read_by(source) - cells - set(declared.get("settings") or {}), set())

    def test_a_kit_setting_a_word_passes_starts_at_the_words_default(self):
        """A row that leaves a setting out builds as the word declares (the kit's field holds the default the template
        names): the highlight's ``style`` default was changed to ``pulse`` in both and held by nothing. Added: 2026-11-28"""
        initial, blocks, checked = _settings_fields(), _blocks(), 0
        for word, declared in _actions("interactive").items():
            renamed = dict(_RENAMES.findall(blocks[word]))
            for sheet_name, spec in (declared.get("settings") or {}).items():
                field = renamed.get(sheet_name, sheet_name)
                default = (spec or {}).get("default")
                if default is None or not initial.get(field):
                    continue  # read by its block, not handed on; or a field no initial value is written for
                value = initial[field].strip().rsplit(".", 1)[-1]  # HighlightStyle.Pulse, true, 0.4f, Fade.DefaultFalloff
                value = KIT_CONSTANTS.get(value, value)
                wanted = {"on": "true", "off": "false"}.get(str(default).lower(), str(default).lower())  # a flag's
                with self.subTest(word=word, setting=sheet_name):
                    self.assertEqual(value.lower().rstrip("f"), wanted, f"TaskSettings.{field} starts at {initial[field]}")
                checked += 1
        self.assertGreater(checked, 1)


class StarterTestCase(UnityTkTestCase):
    def test_the_starter_sheets_follow_their_templates(self):
        for template in ("interactive", "linear"):
            steps = Mapping.resolve(str(Mapping.starter_sheet(template)), name=template)
            rows = [row for step in steps for row in step.rows]
            self.assertTrue(rows and all(row.get("cells") for row in rows), f"{template}: written in cells")
            self.assertEqual([i for row in rows for i in row["issues"] + row["warnings"]], [], template)
            self.assertEqual(Mapping.unmapped_columns(str(Mapping.starter_sheet(template)), Mapping.load_mapping(template)), [])
            written = {w for w, d in _actions(template).items() if not d.get("made")}
            self.assertEqual({row["word"] for row in rows}, written,
                             f"{template}: its starter shows every word a sheet writes (one its step makes is never written)")

    def test_the_interactive_starter_reads_clean_into_a_plan(self):
        check = SheetCheck.run(str(Mapping.starter_sheet("interactive")))
        self.assertEqual([item.line() for item in check.items], [])
        self.assertEqual(len(check.takes), 7)


if __name__ == "__main__":
    unittest.main()
