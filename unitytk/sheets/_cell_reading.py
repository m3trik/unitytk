# !/usr/bin/python
# coding=utf-8
"""A row read by its cells, as the sheet writes it.

A sheet in the cell format writes each row as an action word and its cells (pythontk's
``ManifestActions``: Target, With, Clip, Members, Label, To, Settings). A word is a building block,
and the plan carries its row as written: the block (the word), its Settings by the sheet's own names
and its cells, each name found exactly in the delivery (a node's own name, the end of its path, or a
declared alias), so the kit's builder for the block reads the row as its author wrote it. Nothing
here names a word or a behavior, or says what a row becomes in Unity: that is the block's builder's
(the Tasks kit's), and the strict check reads a row by the primitives pythontk declares its word of
(:meth:`_CellReading.roles`).

What a row's cells hold, in its clause (:class:`~unitytk.sheets.clause_book.Clause`):

- ``targets``: its Target's names, bound to their nodes by the plan.
- ``with``: the one node its With names (two are an issue: which is never guessed).
- ``members``: every node its Members names, as paths.
- each setting of type ``object`` (``where``): the one node it names, as a path, beside the setting
  as written.
- ``label``: its Label, as written; ``to``: its To, as written (a step's ID, or ``next``, ``restart``,
  ``exit``, ``retry``), the plan making a step's ID its jump.
- ``helpers``: the names of a placing row's own helpers, where it names none (``where`` empty).
"""

from __future__ import annotations

from typing import Dict, List, Mapping, Optional, Sequence, Tuple

import pythontk as ptk

from unitytk.sheets.clause_book import Clause

#: One problem with a row: its cell's header, and what is wrong with its fix.
Issue = Tuple[str, str]


class _CellReading:
    """Cell rows read as written.

    Parameters:
        reading: The reading (its name rules; unused by a cell row beyond them).
        index: The delivery's nodes (a cell's names are found in it).
        warning: What leads an issue that is a warning.
        unread: The behavior of a row nothing reads.
        actions: The template's words (pythontk's ``actions``): each word's settings and their types.
    """

    #: How many of the nodes sharing a name an issue spells out; it counts the rest.
    SHOWN = 5
    #: The cells a row may fill.
    CELLS = ("target", "with", "clip", "members", "label", "to")
    #: The roles a row of a word has (what the strict check reads it by), from the primitives its word is made of
    #: (pythontk's ``acts``): ``(primitive, kind)``, the roles. A row's own cells add theirs (:meth:`roles`).
    ROLES: Dict[Tuple[str, str], Tuple[str, ...]] = {
        ("look", "highlight"): ("shows", "plural"),
        ("look", "pointer"): ("points", "plural"),
        ("effect", "appear"): ("plural",),
        ("effect", "go"): ("releases", "plural"),
        ("effect", "grab"): ("takes",),
        ("effect", "return"): ("releases", "plural"),
        ("effect", "advance"): ("advances",),
        ("trigger", "answer"): ("entered", "entry"),
        ("effect", "move"): ("destination",),
        ("look", "list"): ("lists",),
        ("effect", "check"): ("ticks",),
    }
    #: The triggers by which a row has the user act on its target: a word made of one and of playing a take uses it.
    ACTING = ("select", "hold", "near")

    def __init__(self, reading, index, warning: str, unread: str, actions: Optional[Mapping[str, Mapping]] = None):
        self.reading = reading
        self.actions: Mapping[str, Mapping] = actions or {}
        self.index = index
        self.warning = warning
        self.unread = unread

    def roles(self, word: str, settings: Optional[Mapping[str, str]] = None, label: str = "") -> set:
        """The roles a row of *word* has, by the primitives its template declares the word of (its ``acts``) and its
        own cells: a use's ``trigger=near`` places, an answer's ``*`` is any other value. Empty for a word its
        template does not declare."""
        acts = (self.actions.get(word) or {}).get("acts") or {}
        found = set()
        for primitive, kind in acts.items():
            found.update(self.ROLES.get((primitive, kind), ()))
        if acts.get("effect") == "play" and acts.get("trigger") in self.ACTING:
            found.add("uses")
            if str((settings or {}).get("trigger", "")).casefold() == "near":
                found.add("places")
        if "entered" in found and label.strip() == "*":
            found.add("otherwise")
        return found

    @staticmethod
    def _cell(row: Mapping, key: str) -> List[str]:
        """The names or text of *row*'s cell *key*, as a list; a key that is no cell is the setting of
        that name, the object it names (``where``)."""
        if key == "target":
            return list(row.get("assets") or ())
        if key not in _CellReading.CELLS:
            value = str((row.get("settings") or {}).get(key, "")).strip()
            return [value] if value else []
        value = row.get(key)
        if isinstance(value, (list, tuple)):
            return list(value)
        return [line.strip() for line in str(value or "").splitlines() if line.strip()]

    def _objects(self, word: str) -> List[str]:
        """The settings of *word* that name an object (their declared type ``object``: ``where``)."""
        declared = (self.actions.get(word) or {}).get("settings") or {}
        return [name for name, spec in declared.items() if isinstance(spec, Mapping) and spec.get("type") == "object"]

    def exact(self, name: str, column: str) -> Tuple[List[str], List[Issue]]:
        """``(paths, issues)`` for *name*, a cell's: the one node of that name (``DeliveryIndex.named``: its own
        name, the end of its path, or a declared alias), never a match by words; each issue at *column*."""
        found = self.index.named(name)
        if len(found) == 1:
            spelled = self.index.spelling(name)
            return found, [(column, "%sthe delivery spells %s as %s: write it as the scene does, whose tools tell "
                                    "names apart by case" % (self.warning, name, spelled))] if spelled else []
        if not found:
            return [], [(column, "the delivery has no %s: correct the name, or have the artist add it" % name)]
        shown = [self.index.shortest(p) for p in found[: self.SHOWN]]
        if len(found) > len(shown):
            shown.append("and %s more" % (len(found) - len(shown)))
        return [], [(column, "%s names %s nodes: write the one meant as the end of its path that tells it apart (%s)"
                     % (name, len(found), ", ".join(shown)))]

    def _own_helper(self, row: Mapping, helpers: Sequence[str]) -> Mapping:
        """*row*, a placing row that names no helper (its ``where`` empty), as if it named its own where
        the delivery has it: the name every reader of the sheet gives it (*helpers*' first, :meth:`_helpers`),
        which the Shot Manifest makes. Where the delivery has none (or several), the row is read as written
        and Unity makes its own."""
        if not helpers or len(self.index.named(helpers[0])) != 1:
            return row
        named = dict(row)
        named["settings"] = dict(row.get("settings") or {}, where=helpers[0])
        return named

    @staticmethod
    def _helpers(row: Mapping, step_id: str, step_rows: Sequence[Mapping] = ()) -> List[str]:
        """The names of *row*'s own helpers, one per Target, where it is a placing row that names none (its ``where``
        empty): ``ptk.ManifestPlacement.helper_names``, the one rule every tool names a step's helpers by
        (``VIEW_<step>_<target>``; a target another row of the step shares a name with, by the end of its path that
        tells it apart), so what Unity makes for the row is named as the Shot Manifest makes it. None for any
        other row.

        Parameters:
            row: One of *step_rows*.
            step_id: Its step's ID.
            step_rows: Every row of its step (none: *row* alone).
        """
        rows = list(step_rows) or [row]
        names = ptk.ManifestPlacement.helper_names(step_id, rows) if step_id else []
        at = next((i for i, each in enumerate(rows) if each is row), None)
        if at is None or names[at] is None:
            return []
        # Its other Targets told apart as its first is: from every Target of the step's rows of its purpose.
        among = [t for each, name in zip(rows, names) if name and each.get("places") == row.get("places")
                 for t in each.get("assets") or ()]
        return [names[at]] + [ptk.ManifestPlacement.helper_name(row["places"], step_id, t, among)
                              for t in list(row.get("assets") or ())[1:]]

    def read(self, row: Mapping, step_rows: Sequence[Mapping], headers: Mapping[str, str], step_id: str = ""):
        """``(clauses, issues)`` for one cell row: its one clause, as written.

        Parameters:
            row: The row as pythontk's reader made it (``word``, ``assets``, ``with``, ``clip``,
                ``label``, ``to``, ``settings``, ``says``, ``issues``, ``warnings``).
            step_rows: Every row of its step.
            headers: ``{cell key: header}`` for the issues (``action``, ``with``, ``settings``).
            step_id: Its step's ID: a placing row that names no helper takes its own by it, where the
                delivery has it (:meth:`_own_helper`), and its helpers' names (``helpers``, :meth:`_helpers`)
                for what Unity makes where it does not.

        Returns:
            Its clause (none for a row that only lists a shot's member) and its issues (pythontk's, each at its cell,
            a warning led by the warning mark).
        """
        word = row.get("word", "")
        if not word and not row.get("issues"):
            return [], []  # a row that only lists a shot's member: nothing here is built from it
        helpers = self._helpers(row, step_id, step_rows)
        row = self._own_helper(row, helpers)
        text = row.get("says") or row.get("text") or word
        notes = (row.get("text") or "").strip()  # its Notes cell: for people, carried and never read
        issues: List[Issue] = list(row.get("issues") or ())
        issues += [(head, self.warning + why) for head, why in row.get("warnings") or ()]
        if word not in self.actions:  # a word its template does not declare: pythontk's check says so
            return [Clause(self.unread, text, template="cells", notes=notes)], issues
        settings = {k: str(v) for k, v in (row.get("settings") or {}).items()}
        fields: Dict[str, object] = {"targets": self._cell(row, "target")}
        nodes: List[str] = []
        label = "\n".join(self._cell(row, "label"))
        if label:
            fields["label"] = label
        to = ", ".join(self._cell(row, "to"))
        if to:
            fields["to"] = to
        for name in ["with"] + self._objects(word):
            found = self._cell(row, name)
            if len(found) > 1:  # a field that is one node: which of them is never guessed
                head = headers.get(name) or (headers.get("settings", "Settings") if name not in self.CELLS else name.title())
                issues.append((head, "%s takes one name here: keep one, and write each other on a row of its own" % head))
            elif found:
                fields[name] = found[0]
                nodes.append(name)
        members = []
        for each in self._cell(row, "members"):  # a name it lacks is said once, with the row's others (_RowReading.missing)
            members += self.exact(each, headers.get("members") or "Members")[0]
        if members:
            fields["members"] = members
        if helpers:
            fields["helpers"] = helpers
        chip = ptk.ManifestActions.chip(
            word, self.actions.get(word), settings, {"clip": row.get("clip") or "", "label": label, "to": to}
        )
        take = bool((self.actions.get(word) or {}).get("take")) and bool(row.get("clip"))
        clause = Clause(word, text, fields, take, "cells", settings, nodes, notes, chip)
        return [clause], issues
