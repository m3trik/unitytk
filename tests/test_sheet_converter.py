# !/usr/bin/python
# coding=utf-8
"""Tests for ``unitytk.sheets.SheetConverter``: a sheet written before the format, rewritten in the
Interactive format from what the tolerant reading bound, so the strict reading binds the same."""

import csv
import os
import sys

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase

from test_sheet_plan import SHEET, write_delivery

import functools

from unitytk.sheets import ReadingSpec, SheetConverter, SheetPlan


#: The older writer, a sheet of sentences: what these tests hold until that format goes.
_sentences = functools.partial(SheetConverter.convert, cells=False)

class SheetConverterTestCase(UnityTkTestCase):
    def setUp(self):
        super().setUp()
        self.dir = self.create_temp_dir()
        self.sheet = os.path.join(self.dir, "task.csv")
        with open(self.sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write(SHEET)
        self.fbx = write_delivery(
            os.path.join(self.dir, "cabinet.fbx"),
            keys={
                "A01_1": {
                    "CABINET|CABINET_LATCHES_GRP|LATCH_UPPER_GRP": [0.0, 1.0],
                    "CABINET|SCREWS|SCREW_UPPER": [0.0, 1.0],
                }
            },
        )
        self.out = os.path.join(self.dir, "task_interactive.csv")
        self.result = _sentences(self.sheet, self.fbx, self.out)
        with open(self.out, encoding="utf-8", newline="") as fh:
            self.rows = list(csv.reader(fh))
        self.head = self.rows[0]

    def _cells(self, text):
        row = next(
            r
            for r in self.rows
            if len(r) > 2 and r[self.head.index("Description")] == text
        )
        return dict(zip(self.head, row))

    def _step(self, step_id):
        return dict(zip(self.head, next(r for r in self.rows if r and r[0] == step_id)))

    def test_it_writes_the_formats_columns_and_keeps_the_sections(self):
        self.assertEqual(
            self.head,
            [
                "Step",
                "Step Name",
                "Description",
                "Asset Names",
                "Action",
                "Animation Clip Names",
                "Text On Placard",
                "Hint",
                "Voice Support",
                "Audio Files",
            ],
            "the Interactive reading's columns, headed as its template names them",
        )
        self.assertEqual(len(self.head), len(ReadingSpec.load("interactive").columns))
        firsts = [r[0] for r in self.rows]
        self.assertIn("INTRO", firsts)
        self.assertIn("SECTION A: Open the cabinet", firsts)
        self.assertIn("B02.5", firsts, "a branch is written as the format spells it")

    def test_each_row_lists_what_its_words_bound_and_names_its_take(self):
        cells = self._cells(
            "Selecting the top latch triggers Top Latch Open Animation and returns the key to hand"
        )
        self.assertEqual(
            (cells["Asset Names"].splitlines()[:2], cells["Animation Clip Names"]),
            (["LATCH_UPPER", "KEY"], "A01_1"),
        )

    def test_an_animation_row_lists_the_parts_its_take_moves(self):
        cells = self._cells(
            "Selecting the top latch triggers Top Latch Open Animation and returns the key to hand"
        )
        self.assertEqual(
            cells["Asset Names"].splitlines(), ["LATCH_UPPER", "KEY", "SCREW_UPPER"]
        )

    def test_placard_text_in_the_hint_moves_to_the_placard(self):
        a02 = self._step("A02")
        self.assertEqual((a02["Text On Placard"], a02["Hint"]), ("Select the door", ""))
        self.assertEqual(
            self._step("A01")["Hint"],
            "-Bouncing arrow pointing at the key on the table",
        )

    def test_the_strict_reading_of_the_result_binds_what_the_tolerant_reading_did(self):
        # The tolerant reading names the kit's parts, the strict one each row's word as written (its block builds it,
        # BlocksTests): what both bind is a step's takes and the nodes its rows name, wherever a row names them.
        before = SheetPlan.from_sheet(self.sheet, self.fbx, mapping="default")
        after = SheetPlan.from_sheet(self.out, self.fbx, mapping="interactive")

        def nodes(action) -> set:
            named = set(action.targets)
            for key in ("tool", "facing", "side_of", "with", "where"):  # a phrase's fields, then a cell row's
                value = action.fields.get(key)
                named |= set(value) if isinstance(value, list) else {value} if value else set()
            return named

        for old, new in zip(before.steps, after.steps):
            with self.subTest(step=old.id):
                kept = [a for a in old.actions if not a.issues and a.behavior != "placard"]
                if any(a.behavior == "placard" for a in old.actions):
                    # A placard line in the hint is the step's placard text now, no action.
                    self.assertTrue(new.field("placard"), old.id)
                self.assertEqual(sorted(a.clip for a in kept if a.clip), sorted(a.clip for a in new.actions if a.clip))
                self.assertLessEqual(set().union(*map(nodes, kept)), set().union(*map(nodes, new.actions)))

    def test_what_it_could_not_fill_is_reported_by_cell(self):
        left = {(i["step"], i["row"]) for i in self.result["left"]}
        self.assertIn(("B01", 3), left, "the toolbox lid names no node")
        self.assertIn(("B03", 2), left, "no phrase reads the jig")
        self.assertEqual(self.result["file"], self.out)

    def test_the_sheets_inputs_read_it_as_its_scene_keeps_them(self):
        """What a sheet is read with arrives as arguments (no settings file): a node the sheet still calls by its
        old name is read through its alias. Revised 2026-12-06, when the settings file left the project (its
        alias then named a node no row wrote, so it proved nothing)."""
        renamed = os.path.join(self.dir, "renamed.csv")
        with open(renamed, "w", encoding="utf-8", newline="") as fh:
            fh.write(SHEET.replace("the door", "the hatch"))
        out = os.path.join(self.dir, "by_inputs.csv")

        def a02():
            with open(out, encoding="utf-8", newline="") as fh:
                rows = list(csv.reader(fh))
            return [r[rows[0].index("Asset Names")] for r in rows if "hatch" in ",".join(r)]

        unread = _sentences(renamed, self.fbx, out)
        self.assertIn(("A02", 1), {(i["step"], i["row"]) for i in unread["left"]}, "no node is called the hatch")
        self.assertEqual(a02(), ["", ""])
        read = _sentences(renamed, self.fbx, out, aliases={"HATCH": "DOOR_GRP"})
        self.assertNotIn("A02", {i["step"] for i in read["left"]})
        self.assertEqual(a02(), ["DOOR", "DOOR"], "the hatch, read through its alias")
        with self.assertRaisesRegex(ValueError, "sheet="):
            _sentences(out=out)

    def test_the_target_format_and_the_old_sheets_options_are_data(self):
        from unittest import mock

        from pythontk.core_utils.engines.shots.manifest.mapping import Mapping

        out = os.path.join(self.dir, "linear.csv")
        resolve = Mapping.resolve
        seen = []

        def spy(sheet, mapping, options=None, base=None):
            seen.append(dict(options or {}))
            return resolve(sheet, mapping, options=options, base=base)

        with mock.patch.object(Mapping, "resolve", side_effect=spy):
            _sentences(
                self.sheet, self.fbx, out, to="linear", options={"audio": "text"}
            )
        with open(out, encoding="utf-8", newline="") as fh:
            head = next(csv.reader(fh))
        self.assertEqual(
            head,
            [
                "Step",
                "Step Name",
                "Description",
                "Asset Names",
                "Animation Clip Names",
                "Voice Support",
                "Audio Files",
            ],
            "the Linear reading's columns",
        )
        self.assertEqual(
            seen, [{"audio": "text"}], "the old sheet read once, with its options"
        )
        with self.assertRaisesRegex(ValueError, "lists no columns"):
            _sentences(self.sheet, self.fbx, out, to="default")

    def test_what_the_format_has_no_column_for_is_left_with_its_reason(self):
        result = _sentences(
            self.sheet, self.fbx, os.path.join(self.dir, "linear.csv"), to="linear"
        )
        dropped = {
            (i["step"], i["row"], i["text"]): i["why"]
            for i in result["left"]
            if i["why"].startswith("the format has no")
        }
        self.assertEqual(
            dropped,
            {
                ("A01", 1, "-Bouncing arrow pointing at the key on the table"): (
                    "the format has no hint column"
                ),
                ("A02", 1, 'Placard text reads "Select the door"'): (
                    "the format has no hint column"
                ),
            },
            "a format with no page keeps a page line in the hint; with no hint either, it is left",
        )
        self.assertEqual(result["moved"], 0, "nothing moves to a page the format lacks")

    def test_a_dry_run_plans_the_write_and_writes_nothing(self):
        import pythontk as ptk

        out = os.path.join(self.dir, "planned.csv")
        ctx = ptk.OpContext(dry_run=True)
        _sentences(self.sheet, self.fbx, out, ctx=ctx)
        self.assertFalse(os.path.exists(out))
        self.assertEqual([c.kind for c in ctx.changes], ["write"])


class ConvertedSpansTestCase(UnityTkTestCase):
    def test_a_converted_checklist_is_an_item_a_line_and_its_ticks_read_against_it(self):
        """The fold's re-review (2026-11-29): a sentence checklist's items, copied to the list's Label on one line, read as
        one item once a list as written splits by line alone, and its strict check named each tick as held by no list."""
        from unitytk.sheets import SheetCheck

        folder = self.create_temp_dir()
        sheet = os.path.join(folder, "task.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write("Step,Step Contents,Asset Names\n"
                     "A01,\"A checklist appears on the placard: 'Door open', 'Lid checked'\",\n"
                     "A02,Checklist item 'Door open' gets a check mark,\n"
                     "A03,Checklist item 'Lid checked' gets a check mark,\n")
        fbx = write_delivery(os.path.join(folder, "task.fbx"))
        out = os.path.join(folder, "cells.csv")
        SheetConverter.convert(sheet, fbx, out)
        with open(out, encoding="utf-8", newline="") as fh:
            rows = list(csv.reader(fh))
        listed = [r for r in rows[1:] if r[rows[0].index("Action")] == "list"]
        self.assertEqual([r[rows[0].index("Label")] for r in listed], ["Door open\nLid checked"], "an item a line")
        check = SheetCheck.run(out, fbx)
        self.assertEqual([i.line() for i in check.items if "list" in i.reason], [], "each tick held by the list before it")

    def test_an_old_sheets_span_is_written_where_it_differs_from_the_words_default_and_a_note_is_notes(self):
        """Revision 4.2 (2026-11-27): a display lasts its step and a checklist until its last check, by default. An old
        sheet's picture stayed until the next replaced it (or to the end); its checklist until a row took it away. The
        converter writes ``until`` where the old sheet's differs, leaves what it cannot say for a person, and writes a
        note row's words in the Notes of the row above it."""
        folder = self.create_temp_dir()
        sheet = os.path.join(folder, "task.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write("Step,Step Contents,Asset Names\n"
                     "A01,PiP screen shows the door,DOOR\n"
                     ",Note: film the real door,\n"
                     ",Checklist appears on placard: Open it,\n"
                     "A02,PiP screen shows the lid,LID\n"
                     ",Checklist item 'Open it' gets a check mark,\n"
                     "A03,The checklist goes away,\n"
                     ",PiP screen fades away,\n"
                     "A04,PiP screen shows the door,DOOR\n"
                     "A05,Highlight the door,DOOR\n")
        fbx = write_delivery(os.path.join(folder, "task.fbx"))
        out = os.path.join(folder, "cells.csv")
        result = SheetConverter.convert(sheet, fbx, out)
        with open(out, encoding="utf-8", newline="") as fh:
            rows = list(csv.reader(fh))
        head = rows[0]
        made = [dict(zip(head, r)) for r in rows[1:] if r[head.index("Action")]]
        shown = [(r["Action"], r["Settings"]) for r in made if r["Action"] in ("picture", "list")]
        self.assertEqual(shown, [("picture", "until=A02"), ("list", "until=A03"), ("picture", "until=A03"), ("picture", "")],
                         "replaced as the next shows, taken away by a row: said; to the end: left")
        self.assertEqual(made[0]["Notes"], "film the real door", "a note row's words: Notes")
        a01 = dict(zip(head, next(r for r in rows if r[0] == "A01")))
        self.assertTrue(a01["Description"].startswith("PiP screen shows the door"), "the old Step Contents: its Description")
        self.assertNotIn("note", [r["Action"] for r in made])
        self.assertIn(("A04", "it stayed on show to the task's end, and a picture now goes as its step ends: say until when "
                              "(Settings until=<a step's ID>), or leave it so"),
                      [(i["step"], i["why"]) for i in result["left"]])


class CellColumnsTestCase(UnityTkTestCase):
    def test_the_cells_are_written_under_the_starters_header(self):
        """A reading's ``cell_columns`` restate its template's header, which nothing held them to. Added: 2026-11-26"""
        from pythontk.core_utils.engines.shots.manifest.mapping import Mapping

        for template in ("interactive", "linear"):
            with self.subTest(template=template):
                with open(Mapping.starter_sheet(template), encoding="utf-8", newline="") as fh:
                    header = next(csv.reader(fh))
                self.assertEqual(ReadingSpec.load(template).cell_columns, header)

    def test_a_timed_press_its_sheet_gives_no_seconds_is_left_for_a_person(self):
        """A timed press whose old sheet said no seconds was written ``hold=1.5``, a value the sheet never said (the
        kit's own default). Added: 2026-11-26"""
        import json

        folder = self.create_temp_dir()
        os.makedirs(os.path.join(folder, "clauses"))
        with open(os.path.join(folder, "clauses", "press_long.json"), "w", encoding="utf-8") as fh:
            json.dump({"behavior": "use", "order": 1, "clip": True, "roles": ["uses"],
                       "settings": {"useTrigger": "TimedPress"},
                       "detect": [r"^pressing\s+(?P<targets>.+?)\s+a\s+while\s+triggers\s+(?P<phrase>.+?)\s+animation$"]},
                      fh)
        with open(os.path.join(folder, "task.csv"), "w", encoding="utf-8", newline="") as fh:
            fh.write("Step,Step Contents,Asset Names,Animation Clip Names\n"
                     "A01,Pressing the door a while triggers Door Open Animation,DOOR,A01\n")
        write_delivery(os.path.join(folder, "task.fbx"), takes=["A01"])
        out = os.path.join(folder, "cells.csv")
        task = dict(sheet=os.path.join(folder, "task.csv"), delivery=os.path.join(folder, "task.fbx"), mapping="default")
        result = SheetConverter.convert(out=out, **task)
        with open(out, encoding="utf-8", newline="") as fh:
            rows = list(csv.reader(fh))
        use = dict(zip(rows[0], next(r for r in rows if "use" in r)))
        self.assertEqual((use["Target"], use["Clip"], use["Settings"]), ("DOOR_GRP", "A01", ""))
        self.assertEqual([(i["step"], i["why"]) for i in result["left"]],
                         [("A01", "say how long the press is held: Settings hold=<seconds>")])
        # With its seconds: held for a time, as the format's child is written (trigger=hold and hold=; pythontk's use.json),
        # never hold= alone, which a click takes not (2026-11-29).
        with open(os.path.join(folder, "clauses", "press_long.json"), "w", encoding="utf-8") as fh:
            json.dump({"behavior": "use", "order": 1, "clip": True, "roles": ["uses"],
                       "settings": {"useTrigger": "TimedPress", "hold": "2"},
                       "detect": [r"^pressing\s+(?P<targets>.+?)\s+a\s+while\s+triggers\s+(?P<phrase>.+?)\s+animation$"]},
                      fh)
        result = SheetConverter.convert(out=out, **task)
        with open(out, encoding="utf-8", newline="") as fh:
            rows = list(csv.reader(fh))
        use = dict(zip(rows[0], next(r for r in rows if "use" in r)))
        self.assertEqual((use["Settings"], result["left"]), ("trigger=hold; hold=2", []))

    def test_a_sheet_already_in_cells_is_written_in_todays_words(self):
        """A sheet in cells written before revision 5 (``take``, ``teleport``, a ``note`` row) was read through the
        tolerant reading as if it were sentences: nothing wrote it in today's words, though the guide said
        ``ManifestActions.migrate`` does. Added: 2026-11-29"""
        folder = self.create_temp_dir()
        sheet, out = os.path.join(folder, "old_cells.csv"), os.path.join(folder, "cells.csv")
        header = "Step,Step Name,Voice,Placard,Audio,Action,Target,With,Clip,Members,Label,To,Settings,Notes"
        with open(sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write("\n".join([
                header,
                "A01,Open,Open it.,,,,,,,,,,,The unit faces the user.",
                ",,,,,teleport,CABINET,,,,,,where=VIEW_FRONT,",
                ",,,,,take,KEY_GRP,,,,,,,",
                ",,,,,note,,,,,,,,Film the real key.",
                ",,,,,use,LATCH_GRP,KEY_GRP,A01,,,,,",
                "A02,Close,Close it.,,,,,,,,,,,",
                ",,,,,note,,,,,,,,Only a note.",
            ]) + "\n")
        result = SheetConverter.convert(sheet, "", out, mapping="interactive")  # in cells: no delivery is read
        with open(out, encoding="utf-8", newline="") as fh:
            rows = list(csv.reader(fh))
        written = header.split(",")
        self.assertEqual(rows[0], written[:2] + ["Description"] + written[2:], "a Description column, after Step Name")
        self.assertEqual((rows[1][2], rows[1][14]), ("The unit faces the user.", ""), "a step row's Notes: its Description")
        a02 = next(r for r in rows if r[0] == "A02")
        self.assertEqual((a02[2], a02[14]), ("", "Only a note."), "a note row folds into Notes, never the Description (the review)")
        self.assertEqual([(r[6], r[7], r[14]) for r in rows[1:] if r[6]],
                         [("travel", "CABINET", ""), ("grab", "KEY_GRP", "Film the real key."), ("use", "LATCH_GRP", "")],
                         "each old word renamed, the note row's words the Notes of the row above it")
        self.assertEqual([(i["row"], i["why"]) for i in result["left"]],
                         [(3, "'teleport' is now 'travel'"), (4, "'take' is now 'grab'"), (5, "'note' is now a note: its words are Notes"),
                          (8, "'note' is now a note: its words are Notes")])
        self.assertEqual((result["steps"], result["moved"]), (2, 0))
