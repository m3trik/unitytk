# !/usr/bin/python
# coding=utf-8
"""Tests for a sheet in the cell format read into a plan (``unitytk/sheets/_cell_reading.py``).

A row with an Action is read by its cells as written, never by a phrase: its word is its block, its
Settings keep the sheet's names, its names are bound to their nodes, and its chip says it as
pythontk's does. What a row becomes in Unity (a button's choice, the pad an answer brings, a span's
end, a ring) is its block's builder's, proven in the kit's ``BlocksTests``. The oracles: the Tasks
sample reads to its committed plan, and its old sheet of sentences converts to it."""

import csv
import io
import os
import sys
import tempfile
import unittest
from collections import Counter
from pathlib import Path

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase

from unitytk.sheets import SheetPlan

FOLDER = Path(__file__).resolve().parent.parent / "com.m3trik.unitytk" / "Samples~" / "Tasks"
HEADER = "Step,Step Name,Voice,Placard,Audio,Action,Target,With,Clip,Members,Label,To,Settings,Notes"
#: The cell format's header as the converter writes it: HEADER, a step's Description after its name.
WRITTEN = "Step,Step Name,Description,Voice,Placard,Audio,Action,Target,With,Clip,Members,Label,To,Settings,Notes"

#: The Tasks sample's task as it was written before the cell format: a sheet of sentences, its names a node's
#: object name (the tolerant reading's).
SENTENCES = (
    "Step,Step Name,Step Contents,Asset Names,Action,Animation Clip Names,Text On Placard,Hint,Voice Support,Audio Files",
    "INTRO,,,,,,,,,",
    "IN_01,Welcome,The cabinet stands in front of you with its tools on the table.,,note,,,,Welcome to the cabinet service task.,",
    ",,Auto Advance,,,,,,,",
    "IN_02,Begin,Selecting 'Begin' triggers step advancement,,,,,,Select 'Begin' to start.,",
    "SECTION A: Open the cabinet,,,,,,,,,",
    "A01,Unlock the latches,Highlight the Cabinet Latches,CABINET_LATCHES,,,,-Bouncing arrow pointing at the key on the table,"
    "Unlock both latches with the key.,",
    ",,The user is teleported to the front view,VIEW_FRONT,,,,,,",
    ",,Selecting the key places it in hand,KEY,,,,,,",
    ',,Selecting the top latch triggers Top Latch Open Animation and returns the key to hand,"LATCH_UPPER\nKEY",,A01_1,,,,',
    ',,Selecting the bottom latch triggers Bottom Latch Open Animation and returns the key to hand,"LATCH_LOWER\nKEY",,A01_2,,,,',
    ",,Return the key to the table,KEY,,,,,,",
    ",,Auto Advance when both latches are open,,,,,,,",
    "A02,Open the door,Highlight the door,DOOR,,,Select the door to open it,,Now open the door.,",
    ",,Selecting the door triggers Door Open Animation,DOOR,,A02,,,,",
    ",,Auto Advance,,,,,,,",
    "SECTION B: Replace the bolt,,,,,,,,,",
    "B01,Remove the bolt,Highlight the bolt,BOLT,,,,-Bouncing arrow pointing at the wrench on the table,Remove the bolt with the wrench.,",
    ",,The user is teleported to the back view,VIEW_BACK,,,,,,",
    ",,Selecting the wrench places it in hand,WRENCH,,,,,,",
    ',,Selecting the bolt with wrench in hand triggers Bolt Removal Animation,"BOLT\nWRENCH",,B01_1,,,,',
    ",,Trigger Lid Open Animation,LID,,B01_2,,,,",
    ",,The bolt fades away,BOLT,,,,,,",
    ",,Return the wrench to the table,WRENCH,,,,,,",
    ",,Auto Advance,,,,,,,",
    "B02,Test the lamp,Selecting the button triggers step advancement,BUTTON,,,,,Press the button.,",
    "B03,Did it light?,YES and NO buttons appear on the placard screen,,,,Did the lamp light?,,Did the lamp light?,",
    ",,Selecting 'YES' triggers step advancement to step B04,,,,,,,",
    ",,Selecting 'NO' triggers step advancement to step B03.5,,,,,,,",
    "B03.5,Wrong answer,Selecting 'Try Again' triggers step advancement to step B03,,,,,,That is not right. Try again.,",
    "B04,Done,Selecting 'Exit' ends the task,,,,,,Well done.,",
)


def _as_written(row: str) -> list:
    """*row* as the sheet writes it. A test writes a step and its first action on one line for
    brevity; a sheet writes the step's own row, then the action on the row below it."""
    cells = next(csv.reader(io.StringIO(row)))
    if len(cells) != len(HEADER.split(",")) or not cells[0] or not any(cells[5:11]):
        return [cells]
    return [cells[:5] + [""] * 9, [""] * 5 + cells[5:]]


def _made(action) -> bool:
    """Whether *action* is a row its step makes (``placard``, ``voice``, ``advance``: the word's ``made``)."""
    from pythontk.core_utils.engines.shots.manifest.manifest_actions import ManifestActions

    return bool((ManifestActions.built_in().get(action.behavior) or {}).get("made"))


def _plan(*rows: str, delivery=None, mapping: str = "interactive", made: bool = False) -> SheetPlan:
    """The plan of *rows* (each as :func:`_as_written` writes it): the rows the sheet writes, and with *made* the rows each
    step makes of its own cells and rows after them."""
    fd, path = tempfile.mkstemp(suffix=".csv")
    with os.fdopen(fd, "w", encoding="utf-8", newline="") as handle:
        writer = csv.writer(handle, lineterminator="\n")
        writer.writerow(HEADER.split(","))
        for row in rows:
            writer.writerows(_as_written(row))
    try:
        given = delivery if delivery is not None and not isinstance(delivery, (str, os.PathLike)) else None
        plan = SheetPlan.from_sheet(path, given or str(delivery or FOLDER / "cabinet.fbx"), mapping=mapping)
    finally:
        os.remove(path)
    if not made:
        for step in plan.steps:
            step.actions = [a for a in step.actions if not _made(a)]
    return plan


def _shape(action, without=()):
    """An action as what a builder is handed: no text, and none of the fields one format alone gives (a sentence's
    phrase; a cell row's ``helpers``, its own helpers' names derived from its Target cell)."""
    fields = {k: v for k, v in action.fields.items() if k not in ("phrase", "helpers") + tuple(without)}
    return (action.behavior, action.chip, tuple(action.targets), action.clip, action.to, bool(action.restart),
            tuple(sorted((k, str(v)) for k, v in fields.items())), tuple(sorted(action.settings.items())))


def _leaf(path) -> str:
    return str(path or "").split("|")[-1]


def _said(action, *fields):
    """*action* as written, short: its word, its chip, its Settings, then each of *fields* by its node's own name."""
    return (action.behavior, action.chip, action.settings) + tuple(
        [_leaf(v) for v in action.fields[f]] if isinstance(action.fields.get(f), list) else _leaf(action.fields.get(f, ""))
        for f in fields
    )


class SampleInCellsTestCase(UnityTkTestCase):
    def test_the_sample_reads_clean_to_its_committed_plan_each_row_as_written(self):
        # Read as its recipe reads it: the sample's own choice, a page on every step (the course's pages option).
        again = SheetPlan.from_sheet(str(FOLDER / "cabinet.csv"), str(FOLDER / "cabinet.fbx"), mapping="interactive",
                                     options={"pages": "every"})
        committed = SheetPlan.load(FOLDER / "cabinet.plan.json")
        self.assertEqual(again.issues, [])
        self.assertEqual([a.issues + a.warnings for s in again.steps for a in s.actions if a.issues or a.warnings], [])
        self.assertEqual([[_shape(a) for a in s.actions] for s in again.steps],
                         [[_shape(a) for a in s.actions] for s in committed.steps])
        self.assertEqual([s.id for s in again.steps], ["IN_01", "IN_02", "A01", "A02", "B01", "B02", "B03", "B03A", "B04"])
        steps = {s.id: s for s in again.steps}
        # Each row its block, in the order the sheet writes it: what stands at its step's start is its block's to say.
        self.assertEqual([a.behavior for a in steps["A01"].actions if not _made(a)],
                         ["travel", "highlight", "point", "grab", "use", "use", "return"])
        travel = steps["A01"].actions[0]
        self.assertEqual((_leaf(travel.fields["where"]), travel.settings, [_leaf(t) for t in travel.targets]),
                         ("VIEW_FRONT", {"where": "VIEW_FRONT"}, ["CABINET"]), "its where bound to its node, its Settings as written")
        play = next(a for a in steps["B01"].actions if a.behavior == "play")
        self.assertEqual((play.settings, [_leaf(m) for m in play.fields["members"]]), ({"after": "B01_1"}, ["LID_GRP"]))
        # Then the rows its step makes of its own cells and rows (revision 7): a step offering a choice shows a page, and waits.
        self.assertEqual([a.chip for a in steps["B03"].actions], ["Button 'YES' \u2192 B04", "Button 'NO' \u2192 B03A", "Placard", "Voice"])
        self.assertEqual([a.behavior for a in steps["A01"].actions if _made(a)], ["placard", "voice", "advance"],
                         "a page on every step; a step offering no choice goes on")
        self.assertEqual((steps["IN_01"].description, steps["IN_01"].notes),
                         ("The cabinet stands in front of you with its tools on the table.", ""), "its Description, no Notes")

    def test_rows_stand_where_the_sheet_writes_them_and_a_chained_take_says_which_by_its_after(self):
        plan = _plan(
            "B01,Remove,Remove the bolt.,,,play,,,B01_2,LID_GRP,,,after=B01_1,",
            ",,,,,button,,,,,Next,next,,",
            ",,,,,use,BOLT_GRP,WRENCH_GRP,B01_1,,,,,",
            ",,,,,travel,CABINET,,,,,,where=VIEW_BACK,",
            ",,,,,travel,CABINET,,,,,,where=VIEW_FRONT; when=end,",
        )
        self.assertEqual([(a.behavior, a.clip or _leaf(a.fields.get("where")), a.settings) for a in plan.steps[0].actions], [
            ("play", "B01_2", {"after": "B01_1"}), ("button", "", {}), ("use", "B01_1", {}),
            ("travel", "VIEW_BACK", {"where": "VIEW_BACK"}), ("travel", "VIEW_FRONT", {"where": "VIEW_FRONT", "when": "end"}),
        ], "a row's place means nothing: its moment and its take's after are its block's to read")


class ConvertedToCellsTestCase(UnityTkTestCase):
    """``sheet.convert``: a sheet of sentences rewritten in cells, each sentence its word as the format writes it."""

    def _converted(self, sheet: str, delivery: str):
        from unitytk.sheets import SheetConverter

        out = os.path.join(self.create_temp_dir(), "cells.csv")
        result = SheetConverter.convert(sheet, delivery, out, mapping="interactive")
        with open(out, encoding="utf-8", newline="") as handle:
            return result, list(csv.reader(handle)), out

    def test_the_sample_task_in_sentences_converts_to_the_sample_in_cells(self):
        sheet = os.path.join(self.create_temp_dir(), "cabinet.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as handle:
            handle.write("\n".join(SENTENCES) + "\n")
        result, rows, out = self._converted(sheet, str(FOLDER / "cabinet.fbx"))
        self.assertEqual(result["left"], [], "nothing for a person to decide")
        self.assertEqual(rows[0], WRITTEN.split(","))
        rows = [r[:2] + r[3:] for r in rows]  # its Description aside, the columns as HEADER's
        self.assertEqual([r for r in rows[1:] if r[0] and any(r[5:11])], [], "a step's row holds no action")
        # A step the old format numbered with a dot is spelled as every tool spells it, and its jumps with it.
        self.assertIn("B03A", [r[0] for r in rows])
        self.assertIn(["NO", "B03A"], [[r[10], r[11]] for r in rows])
        # What a sentence said by its place, the cells say: the take a lid's plays after; a note beside what the step does
        # anyway (it goes on) is its step's Notes, never lost.
        named = {r[0]: r for r in rows if r[0]}
        self.assertEqual(named["IN_01"][13], "The cabinet stands in front of you with its tools on the table.",
                         "a note row beside what the step does anyway: its step's Notes")
        self.assertIn(("play", "after=B01_1"), [(r[5], r[12]) for r in rows])

        def by_step(table):
            """Each step's action rows as the sample writes them, but what the sentences never said (a travel's Target,
            a take's Members) and the Notes the converter keeps of each sentence."""
            out, step = {}, None
            for r in table[1:]:
                if r[0] and not r[0].startswith(("SECTION", "INTRO")):
                    step = r[0]
                if r[5]:
                    out.setdefault(step, Counter())[(r[5], "" if r[5] == "travel" else r[6], r[7], r[8], r[10], r[11], r[12])] += 1
            return out

        with open(FOLDER / "cabinet.csv", encoding="utf-8", newline="") as handle:
            sample = [r[:2] + r[3:] for r in csv.reader(handle)]
        self.assertEqual(by_step(rows), by_step(sample), "the converted sheet is the sample's, row for row")
        cells = SheetPlan.from_sheet(out, str(FOLDER / "cabinet.fbx"), mapping="interactive")
        self.assertEqual(cells.issues, [])
        self.assertEqual([i for s in cells.steps for a in s.actions for i in a.issues + a.warnings], [])

    def test_a_hide_row_becomes_its_show_rows_span_and_what_is_undecided_is_left_by_row(self):
        sheet = os.path.join(self.create_temp_dir(), "old.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as handle:
            handle.write(
                "Step,Step Name,Step Contents,Asset Names,Action,Animation Clip Names,Text On Placard,Hint,Voice Support,Audio Files\n"
                "A01,Look,PiP screen shows the door,DOOR,,,,,Look at the door.,\n"
                ",,The button turns on,BUTTON,,,,,,\n"
                ",,Wave at the cabinet,,,,,,,\n"
                "A02,Go on,PiP screen fades away,,,,,,Good.,\n"
            )
        result, rows, _ = self._converted(sheet, str(FOLDER / "cabinet.fbx"))
        self.assertEqual(rows[1][:3], ["A01", "Look", "PiP screen shows the door The button turns on Wave at the cabinet"],
                         "the old Step Contents: its Description")
        rows = [r[:2] + r[3:] for r in rows]  # its Description aside, the columns as HEADER's
        by_action = {r[5]: r for r in rows[1:] if r[5]}
        self.assertEqual(by_action["picture"][12], "until=A02", "the picture's own row says until when")
        self.assertEqual([r[5] for r in rows[1:] if r[5]], ["picture", "highlight"], "the hide row is no row")
        # A row no phrase reads keeps its words, with no word of its own, and is left for a person.
        self.assertIn("Wave at the cabinet", [r[13] for r in rows[1:] if not r[5] and not r[0]])
        self.assertEqual([item["step"] for item in result["left"]], ["A01"])


class WordsTestCase(UnityTkTestCase):
    def _one(self, *rows):
        plan = _plan(*rows)
        return plan.steps[0].actions

    def test_a_button_is_carried_as_written_its_restart_the_first_steps_jump(self):
        actions = self._one(
            "A01,Ask,Ready?,,,button,,,,,Go,next,,",
            ",,,,,button,,,,,Leave,exit,,",
            ",,,,,button,,,,,Again,restart,,",
            ",,,,,button,,,,,Wait,next,when=start,",
        )
        self.assertEqual([(a.behavior, a.fields.get("label"), a.fields.get("to"), a.to, bool(a.restart), a.settings) for a in actions],
                         [("button", "Go", "next", None, False, {}), ("button", "Leave", "exit", None, False, {}),
                          ("button", "Again", "restart", "A01", True, {}), ("button", "Wait", "next", None, False, {"when": "start"})])
        self.assertEqual([a.chip for a in actions], ["Button 'Go' \u2192 next", "Button 'Leave' \u2192 exit",
                                                    "Button 'Again' \u2192 restart", "Button at start 'Wait' \u2192 next"])

    def test_a_question_and_a_typed_answer_are_their_rows_as_written(self):
        # Which button is the question's right answer, and the pad an answer brings, are their blocks' (BlocksTests).
        actions = self._one(
            "Q01,Question,Which tool?,Which tool?,,button,,,,,Wrench,next,,",
            ",,,,,button,,,,,Key,retry,reply=Not that one.,",
        )
        self.assertEqual([(a.behavior, a.fields, a.settings) for a in actions],
                         [("button", {"label": "Wrench", "to": "next"}, {}),
                          ("button", {"label": "Key", "to": "retry"}, {"reply": "Not that one."})])
        answers = self._one(
            "C10,Dial,Enter the number.,,,answer,,,,,11,C11,,",
            ",,,,,answer,,,,,*,C10,,",
            "C11,Right,Correct.,,,,,,,,,,,",
        )
        self.assertEqual([(a.behavior, a.fields.get("label"), a.to, a.settings) for a in answers],
                         [("answer", "11", "C11", {}), ("answer", "*", "C10", {})])

    def test_each_word_hands_on_its_settings_and_cells_as_written(self):
        actions = self._one(
            "A01,Open,Open it.,,,use,BUTTON_GRP,,A01_1,,,,trigger=hold,",
            ",,,,,use,DOOR_GRP,KEY_GRP,A01_2,,,,trigger=near,",
            ",,,,,travel,CABINET,,,,,,where=VIEW_FRONT; ring=step,",
            ",,,,,picture,BOLT_GRP,,,,,,until=A02,",
            ",,,,,set,BUTTON_GRP,,,,,,state=amber,",
            "A02,Next,Go on.,,,,,,,,,,,",
        )
        self.assertEqual([_said(a, "with", "where") for a in actions], [
            ("use", "Use A01_1 hold", {"trigger": "hold"}, "", ""),  # its chip says the take it plays
            ("use", "Use A01_2 near", {"trigger": "near"}, "KEY_GRP", ""),
            ("travel", "Travel ring VIEW_FRONT", {"where": "VIEW_FRONT", "ring": "step"}, "", "VIEW_FRONT"),
            ("picture", "Picture", {"until": "A02"}, "", ""),
            ("set", "Set", {"state": "amber"}, "", ""),
        ])
        self.assertEqual(actions[3].fields["helpers"], ["CAM_A01_BOLT_GRP"], "a picture naming no camera: its own, as every tool names it")
        self.assertEqual([i for a in actions for i in a.issues + a.warnings if "has no" in i or "takes no" in i], [])
        self.assertEqual(_plan("A01,Open,Open it.,,,picture,BOLT_GRP,,,,,,until=A02,", "A02,Next,Go on.,,,highlight,DOOR_GRP,,,,,,,")
                         .steps[1].actions[0].behavior, "highlight", "no row is made for a span's end: its block makes it")

    def test_a_ghost_and_a_list_carry_their_span_on_their_own_row(self):
        """``ghost | DOOR``: the builder that makes the part see-through brings it back as its span ends, so the
        span rides the row that shows it (its ``until``), never a second row. Added: 2026-11-27"""
        plan = _plan(
            "A01,Explain,This is the lid.,,,ghost,DOOR_GRP,,,,,,until=A02,",
            ',,,,,list,,,,,"Door, Lid",,until=A02,',
            "A02,Next,Go on.,,,ghost,LID_GRP,,,,,,,",
        )
        ghost, listed = plan.steps[0].actions
        self.assertEqual((ghost.behavior, ghost.settings, ghost.warnings), ("ghost", {"until": "A02"}, []))
        self.assertEqual((listed.behavior, listed.fields, listed.settings), ("list", {"label": "Door, Lid"}, {"until": "A02"}))
        self.assertEqual([(a.behavior, a.settings) for a in plan.steps[1].actions], [("ghost", {})], "no closing row is made")
        # A row that takes the list away lists nothing: its settings' own template speaks for it (a sentence's reading).
        from unitytk.sheets.clause_book import ClauseBook

        book = ClauseBook()
        self.assertEqual(book.roles("checklist"), {"lists"})
        self.assertEqual(book.roles("checklist", {"checklistShow": "Hide"}), set())
        self.assertEqual(book.roles("answer", {"answerKind": "Otherwise"}), {"advances", "entered", "otherwise"})

    def test_a_name_is_found_exactly_and_each_issue_names_its_cell(self):
        actions = self._one(
            "A01,Open,Open it.,,,use,HATCH,SPANNER,A02,,,,,",
            ",,,,,hilight,DOOR_GRP,,,,,,,",
            ",,,,,highlight,DOOR_GRP,,,,,,style=steady,",
        )
        issues = [i for a in actions for i in a.issues]
        self.assertTrue(any(i.startswith("row 1 (Target): the delivery has no HATCH") for i in issues), issues)
        self.assertTrue(any(i.startswith("row 1 (With): the delivery has no SPANNER") for i in issues), issues)
        self.assertTrue(any(i.startswith("row 2 (Action): 'hilight' is no action") for i in issues), issues)
        self.assertEqual(actions[1].behavior, "unread")
        # An object a setting names is said at Settings, where it is written (a real task: at Target).
        placed = [i for a in self._one("A01,Open,Open it.,,,travel,DOOR_GRP,,,,,,where=VIEW_GONE,") for i in a.issues]
        self.assertTrue(any(i.startswith("row 1 (Settings): the delivery has no VIEW_GONE") for i in placed), placed)
        # A setting is handed on by the sheet's own name (a highlight's style, 2026-11-25).
        self.assertEqual((actions[2].settings, actions[2].warnings), ({"style": "steady"}, []))
        # A picture's own camera, named as where it is taken from, is handed on as a node (2026-11-26: it was a named gap).
        (shown,) = self._one("A01,Open,Open it.,,,picture,DOOR_GRP,,,,,,where=VIEW_FRONT,")
        self.assertEqual((_leaf(shown.fields.get("where")), shown.chip, shown.warnings, shown.issues), ("VIEW_FRONT", "Picture VIEW_FRONT", [], []))

    def test_a_name_two_nodes_share_is_told_apart_by_the_end_of_its_path(self):
        # The real task (2026-11-26): the installed solenoid's lights group shares its name with the spare's, and only
        # its whole path, eight names long, told them apart.
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["ROOM", "ROOM|RACK", "ROOM|RACK|SOLENOID_LOC", "ROOM|RACK|SOLENOID_LOC|PCB_LIGHTS_GRP",
                               "ROOM|SPARES", "ROOM|SPARES|SOLENOID_SPARE", "ROOM|SPARES|SOLENOID_SPARE|PCB_LIGHTS_GRP"],
                              [], "d.fbx")
        installed, spare = "ROOM|RACK|SOLENOID_LOC|PCB_LIGHTS_GRP", "ROOM|SPARES|SOLENOID_SPARE|PCB_LIGHTS_GRP"
        self.assertEqual(index.named("SOLENOID_LOC|PCB_LIGHTS_GRP"), [installed])
        self.assertEqual(index.named("solenoid_loc|pcb_lights_grp"), [installed], "names ignore case, as a name does")
        self.assertEqual(index.spelling("solenoid_loc|pcb_lights_grp"), "SOLENOID_LOC|PCB_LIGHTS_GRP")
        self.assertEqual(index.named("RACK|PCB_LIGHTS_GRP"), [], "a tail is the path's last names, none skipped")
        self.assertEqual(sorted(index.named("PCB_LIGHTS_GRP")), [installed, spare])
        self.assertEqual((index.shortest(installed), index.shortest("ROOM|RACK")), ("SOLENOID_LOC|PCB_LIGHTS_GRP", "RACK"))
        plan = _plan("A01,Open,Open it.,,,highlight,SOLENOID_LOC|PCB_LIGHTS_GRP,,,,,,,", ",,,,,highlight,PCB_LIGHTS_GRP,,,,,,,",
                     delivery=index)
        told, shared = plan.steps[0].actions
        self.assertEqual((told.targets, told.issues), ([installed], []))
        self.assertEqual(shared.issues, ["row 2 (Target): PCB_LIGHTS_GRP names 2 nodes: write the one meant as the end of its "
                                         "path that tells it apart (SOLENOID_LOC|PCB_LIGHTS_GRP, SOLENOID_SPARE|PCB_LIGHTS_GRP)"])

    def test_a_cell_names_a_node_as_the_delivery_spells_it_never_by_its_object_name(self):
        """``DOOR`` found ``CABINET|DOOR_GRP`` with nothing said, so a sheet read clean here named nothing in the DCC's
        Shot Manifest, which finds a node as written. Added: 2026-11-26"""
        from unitytk.sheets import DeliveryIndex

        actions = self._one("A01,Open,Open it.,,,highlight,DOOR,,,,,,,", ",,,,,grab,KEY_GRP,,,,,,,")
        self.assertEqual([i for a in actions for i in a.issues],
                         ["row 1 (Target): the delivery has no DOOR: correct the name, or have the artist add it"])
        index = DeliveryIndex(["A|bolt", "B|BOLT", "C|DOOR_GRP", "C|DOOR_GRP|DOOR_GEO"], aliases={"OLD_DOOR": "DOOR_GRP"})
        self.assertEqual((index.named("bolt"), index.named("BOLT")), (["A|bolt"], ["B|BOLT"]), "the name as written wins")
        self.assertEqual(sorted(index.named("Bolt")), ["A|bolt", "B|BOLT"], "neither as written: both, said as such")
        self.assertEqual((index.named("DOOR"), index.find("DOOR")), ([], ["C|DOOR_GRP"]), "an object name is a sentence's")
        self.assertEqual(index.named("old_door"), ["C|DOOR_GRP"], "a declared alias, ignoring case")
        self.assertEqual(index.spelling("door_grp"), "DOOR_GRP")

    def test_an_alias_cycle_names_nothing(self):
        """``{"A": "B", "B": "A"}`` (a settings file's renamed nodes) recursed until Python gave up. Added: 2026-11-26"""
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["ROOT|C_GRP"], aliases={"A": "B", "B": "A", "D": "d"})
        self.assertEqual((index.find("A"), index.named("B"), index.named("D")), ([], [], []))

    def test_a_name_is_looked_up_among_the_nodes_sharing_its_last_name(self):
        """20,000 nodes: 300 tails took 23 s and a 200-row sheet 4 s, each name tested against every path; the
        index itself took minutes, each object's own node looked for in every path (2026-12-30).
        Added: 2026-11-26"""
        import time

        from unitytk.sheets import DeliveryIndex

        paths = ["ROOT"] + ["ROOT|G%d" % g for g in range(200)]
        paths += ["ROOT|G%d|PART_%d_GRP" % (g, n) for g in range(200) for n in range(100)]
        started = time.process_time()
        index = DeliveryIndex(paths)
        for n in range(100):
            self.assertEqual(index.named("G%d|PART_%d_GRP" % (n, n)), ["ROOT|G%d|PART_%d_GRP" % (n, n)])
            self.assertEqual(index.spelling("part_%d_grp" % n), "PART_%d_GRP" % n)
            self.assertEqual(index.shortest("ROOT|G%d|PART_%d_GRP" % (n, n)), "G%d|PART_%d_GRP" % (n, n))
        self.assertLess(time.process_time() - started, 3.0)

    def test_a_node_whose_name_begins_anothers_holds_only_its_own_nodes(self):
        """Its subtree is a run of the sorted paths: ``DOOR_GRP2``, ``DOOR_GRP 2`` and ``DOOR_GRP!`` stand outside
        ``DOOR_GRP``'s. Added: 2026-12-30"""
        from unitytk.sheets import DeliveryIndex

        beside = ["DOOR_GRP2", "DOOR_GRP 2", "DOOR_GRP!"]
        paths = ["DOOR_GRP"] + beside + ["DOOR_GRP|A|DOOR"] + ["%s|DOOR" % b for b in beside]
        worn = {"%s|DOOR" % b: ["steel"] for b in beside}
        index = DeliveryIndex(paths, worn=worn)
        self.assertEqual(index.own_node("DOOR_GRP"), "DOOR_GRP|A|DOOR")

    def test_a_name_many_nodes_share_is_told_with_the_first_few(self):
        """1,000 bolts of one name made a sentence of 1,000 paths, and 12 s to write it. Added: 2026-12-30"""
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["ROOM"] + ["ROOM|G%d|BOLT" % n for n in range(1000)], [], "d.fbx")
        issues = _plan("A01,Open,Open it.,,,point,BOLT,,,,,,,", delivery=index).steps[0].actions[0].issues
        self.assertEqual(issues, [
            "row 1 (Target): BOLT names 1000 nodes: write the one meant as the end of its path that tells it apart "
            "(G0|BOLT, G1|BOLT, G2|BOLT, G3|BOLT, G4|BOLT, and 995 more)"])

    def test_what_a_take_moves_is_each_node_of_a_name_it_moves_once(self):
        """An FBX's keys name a node, never its path, so every node of that name counts, in the file's order.
        Added: 2026-12-30"""
        from unitytk.sheets import DeliveryIndex

        still, moves = [(0, 1.0), (1, 1.0)], [(0, 0.0), (1, 5.0)]
        keys = {"Open": {("BOLT#7", "Lcl Translation", "X"): moves, ("DOOR", "Lcl Rotation", "Y"): moves,
                         ("BOLT#7", "Lcl Translation", "Y"): moves, ("LID", "Visibility", ""): still}, "Rest": {}}
        paths = ["A|BOLT", "DOOR", "B|BOLT", "A|BOLT", "LID"]
        self.assertEqual(DeliveryIndex._moved(keys, paths), {"Open": ("A|BOLT", "B|BOLT", "DOOR"), "Rest": ()})

    def test_a_setting_is_handed_on_as_written_for_its_block_to_read_by_its_case(self):
        """``trigger=hold; hold=2`` lost its seconds, ``trigger=near; hold=2`` its hold, and ``when=start`` on a button
        leaving the task was dropped, each with nothing said (2026-11-26). The row as written reaches its block, which
        reads it by the case its settings make and says what that case does not take (BlocksTests)."""
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["CABINET", "CABINET|DOOR_GRP", "CABINET|LID_GRP", "CABINET|BOLT_GRP", "TABLE|KEY_GRP"],
                              ["A01_1", "A01_2", "A01_3"], "d.fbx")
        actions = _plan(
            "A01,Open,Open it.,,,use,DOOR_GRP,,A01_1,,,,trigger=hold; hold=2,",
            ",,,,,use,LID_GRP,KEY_GRP,A01_2,,,,trigger=near; hold=2,",
            ",,,,,button,,,,,Leave,exit,when=start,",
            delivery=index,
        ).steps[0].actions
        self.assertEqual([(a.behavior, a.chip, a.settings) for a in actions], [
            ("use", "Use A01_1 timed hold", {"trigger": "hold", "hold": "2"}),
            ("use", "Use A01_2 near", {"trigger": "near", "hold": "2"}),
            ("button", "Button at start 'Leave' \u2192 exit", {"when": "start"}),
        ])

    def test_an_arrow_two_nodes_share_is_told_apart_by_the_end_of_its_path(self):
        """``where=ARROW1`` with two ARROW1 nodes bound the first with nothing said. Added: 2026-11-26"""
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["ROOM", "ROOM|A", "ROOM|A|ARROW1", "ROOM|B", "ROOM|B|ARROW1", "ROOM|DOOR_GRP"], [], "d.fbx")
        shared, told = _plan("A01,Open,Open it.,,,point,DOOR_GRP,,,,,,where=ARROW1,",
                             ",,,,,point,DOOR_GRP,,,,,,where=b|arrow1,", delivery=index).steps[0].actions
        self.assertEqual((shared.issues, shared.fields.get("where")), (
            ["row 1 (Settings): ARROW1 names 2 nodes: write the one meant as the end of its path that tells it apart "
             "(A|ARROW1, B|ARROW1)"], None))
        self.assertEqual((told.issues, told.fields.get("where"), told.warnings), ([], "ROOM|B|ARROW1", [
            "row 2 (Settings): the delivery spells b|arrow1 as B|ARROW1: write it as the scene does, whose tools tell "
            "names apart by case"]))

    def test_a_cell_that_names_one_node_takes_one(self):
        """With ``KEY_GRP`` and ``LID_GRP`` made the key the tool and dropped the lid with nothing said. Added: 2026-11-26.
        A travel facing two Targets is its block's to refuse (BlocksTests): the format reads a Target of many."""
        actions = self._one('A01,Open,Open it.,,,use,DOOR_GRP,"KEY_GRP\nLID_GRP",A02,,,,,',
                            ',,,,,travel,"CABINET\nDOOR_GRP",,,,,,,')
        self.assertEqual([i for a in actions for i in a.issues], [
            "row 1 (With): With takes one name here: keep one, and write each other on a row of its own",
        ])
        self.assertEqual([_leaf(t) for t in actions[1].targets], ["CABINET", "DOOR_GRP"])

    def test_a_members_name_the_delivery_lacks_is_its_cells_issue(self):
        """``play`` with Members ``NOPE_GRP`` read clean where the delivery states no motion, and said "the take moves
        none of this row's NOPE_GRP: re-export it" where it does. Added: 2026-11-26"""
        from unitytk.sheets import DeliveryIndex

        for moved in ({}, {"A01": ("CABINET|LID_GRP",)}):
            with self.subTest(moved=moved):
                index = DeliveryIndex(["CABINET", "CABINET|LID_GRP"], ["A01"], "d.fbx", moved=moved)
                (action,) = _plan("A01,Open,Open it.,,,play,,,A01,NOPE_GRP,,,,", delivery=index).steps[0].actions
                self.assertEqual((action.issues, action.warnings), (
                    ["row 1 (Members): the delivery has no NOPE_GRP: correct the name, or have the artist add it"], []))

    def test_a_placing_row_that_names_no_helper_takes_its_own_where_the_delivery_has_it(self):
        # One name per row, derived from what it says (ptk.ManifestPlacement.helper_name), so the camera the Shot
        # Manifest made in the DCC for a picture that names none is the one Unity takes the picture from.
        from unitytk.sheets._cell_reading import _CellReading

        class Delivery:
            def named(self, name):
                return {"CAM_A01_DOOR": ["ROOT|CABINET|DOOR|CAM_A01_DOOR"], "CAM_A01_LID": ["A|CAM_A01_LID", "B|CAM_A01_LID"]}.get(name, [])

        reader = _CellReading.__new__(_CellReading)
        reader.index = Delivery()

        def own(row):
            return reader._own_helper(row, reader._helpers(row, "A01", [row]))

        row = {"word": "picture", "places": "view", "assets": ["CABINET|DOOR"], "settings": {"until": "A02"}}
        self.assertEqual(own(row)["settings"], {"until": "A02", "where": "CAM_A01_DOOR"}, "read as if written")
        self.assertNotIn("where", own(dict(row, assets=["CABINET|HINGE"]))["settings"], "none delivered: Unity makes its own")
        self.assertNotIn("where", own(dict(row, assets=["LID"]))["settings"], "two delivered: none is guessed")
        named = dict(row, settings={"where": "CAM_WIDE"})
        self.assertEqual(own(named)["settings"]["where"], "CAM_WIDE", "a row's own `where` is never replaced")
        self.assertNotIn("where", own(dict(row, places=""))["settings"], "a word that places nothing")

    def test_two_targets_of_a_step_sharing_a_name_get_a_helper_each(self):
        """``pip PANEL|LATCH`` and ``pip DOOR|LATCH`` in one step both named their camera ``CAM_A01_LATCH``, one
        object for two pictures, where the DCC's Shot Manifest names each by the end of its path that tells it apart
        (``ptk.ManifestPlacement.helper_names``). Added: 2026-11-26"""
        from unitytk.sheets import DeliveryIndex

        index = DeliveryIndex(["ROOT", "ROOT|PANEL", "ROOT|PANEL|LATCH", "ROOT|DOOR", "ROOT|DOOR|LATCH",
                               "ROOT|DOOR|LATCH|CAM_A01_DOOR_LATCH"], [], "d.fbx")
        panel, door = _plan("A01,Look,Look.,,,picture,PANEL|LATCH,,,,,,,", ",,,,,picture,DOOR|LATCH,,,,,,,",
                            delivery=index).steps[0].actions
        self.assertEqual((panel.fields["helpers"], panel.fields.get("where")), (["CAM_A01_PANEL_LATCH"], None),
                         "none delivered: Unity makes its own, under the DCC's name")
        self.assertEqual((door.fields["helpers"], door.fields.get("where"), door.settings),
                         (["CAM_A01_DOOR_LATCH"], "ROOT|DOOR|LATCH|CAM_A01_DOOR_LATCH", {"where": "CAM_A01_DOOR_LATCH"}),
                         "the DCC's camera, taken: read as if the row named it")
        self.assertEqual([i for a in (panel, door) for i in a.issues + a.warnings], [])

    def test_a_member_row_builds_nothing_a_list_is_one_field_and_a_default_written_out_is_no_stray_setting(self):
        actions = self._one(
            "A01,Open,Open it.,,,hide,BOLT_GRP,,,,,,,",
            ",,,,,,LID_GRP,,,,,,,",
            ',,,,,list,,,,,"Lights\nPower",,,',
            ",,,,,travel,CABINET,,,,,,where=VIEW_FRONT; when=start,",
        )
        self.assertEqual([a.behavior for a in actions], ["hide", "list", "travel"], "as written; a Target alone is no row")
        self.assertEqual(actions[1].fields, {"label": "Lights\nPower"}, "a list's Label an item a line, as written")
        self.assertEqual([i for a in actions for i in a.issues + a.warnings], [])

    def test_a_teleport_stands_on_the_helper_it_names_and_a_spot_is_placed_only_where_it_names_none(self):
        named, unnamed = self._one(
            "A01,Go,Step up.,,,travel,CABINET,,,,,,where=VIEW_FRONT,",
            ",,,,,travel,CABINET,,,,,,when=end,",
        )
        # A helper named: the user stands on it (its where, bound); its Target what they face, as written.
        self.assertEqual(([_leaf(t) for t in named.targets], _leaf(named.fields["where"])), (["CABINET"], "VIEW_FRONT"))
        # None named: the build places one facing the part, once, named as every tool names the row's own helper.
        self.assertEqual(([_leaf(t) for t in unnamed.targets], unnamed.fields.get("where"), unnamed.fields["helpers"]),
                         (["CABINET"], None, ["VIEW_A01_CABINET"]))
        self.assertNotIn("helpers", named.fields, "a row that names its helper has no other")

    def test_the_arrow_name_rule_is_a_sentence_sheets_alone(self):
        from unitytk.sheets import DeliveryIndex, SheetCheck

        index = DeliveryIndex(["CABINET", "CABINET|DOOR_GRP", "ARROWS", "ARROWS|LID_ARROW"], [], "d.fbx")
        fd, path = tempfile.mkstemp(suffix=".csv")
        with os.fdopen(fd, "w", encoding="utf-8", newline="") as handle:
            handle.write(HEADER + "\nA01,Open,Open it.,,,,,,,,,,,\n,,,,,highlight,DOOR_GRP,,,,,,,\n")
        try:
            check = SheetCheck.run(path, delivery=index)
        finally:
            os.remove(path)
        # LID_ARROW names a part the delivery lacks: a sentence sheet's rule. In cells a row names its arrow.
        self.assertEqual([item.line() for item in check.items], [])

    def test_a_linear_sheets_member_row_is_no_action(self):
        plan = _plan("A01,Open,The bolt comes out.,,,hide,BOLT_GRP,,,,,,,", ",,,,,,LID_GRP,,,,,,,", mapping="linear")
        actions = plan.steps[0].actions
        self.assertEqual([(a.behavior, a.issues, a.warnings) for a in actions], [("hide", [], [])])


class DisplayTestCase(UnityTkTestCase):
    def test_a_display_carries_its_image_or_video_and_needs_no_target_beside_one(self):
        # Revision 4.2, phase 4 (2026-11-27): a display shows a part close up, an image or a video.
        for setting in ("image=media/intro.png", "video=media/intro.mp4"):
            with self.subTest(setting=setting):
                shown = _plan("A01,Intro,Watch.,,,picture,,,,,The intro,,%s," % setting).steps[0].actions[0]
                name, _, value = setting.partition("=")
                self.assertEqual((shown.behavior, shown.settings.get(name), shown.targets, shown.issues, shown.warnings),
                                 ("picture", value, [], [], []))


class NotesTestCase(UnityTkTestCase):
    def test_a_rows_notes_ride_on_its_own_action_and_its_steps_line_holds_what_names_no_object(self):
        plan = _plan(
            "A01,Open,Open it.,,,,,,,,,,,Film the real latch.",
            ",,,,,highlight,DOOR_GRP,,,,,,,Glows gold on site.",
            ",,,,,answer,,,,,11,A01,,Ask the lead for the code.",
            ",,,,,select,BUTTON_GRP,,,,,,,",
        )
        step = plan.steps[0]
        # The step's line: its own Notes, then those of its rows that name no object (the Shot Manifest's step).
        self.assertEqual(step.notes, "Film the real latch.; Ask the lead for the code.")
        # A row's Notes on its own action (never on the pad its block brings: BlocksTests); a row with none carries none.
        self.assertEqual(sorted((a.behavior, a.notes) for a in step.actions),
                         [("answer", "Ask the lead for the code."), ("highlight", "Glows gold on site."), ("select", "")])
        self.assertTrue(SheetPlan.validate(plan.to_dict()).ok)
        again = SheetPlan.from_dict(plan.to_dict())
        self.assertEqual([a.notes for a in again.steps[0].actions], [a.notes for a in step.actions])
        self.assertEqual(again.steps[0].notes, step.notes)


if __name__ == "__main__":
    unittest.main()
