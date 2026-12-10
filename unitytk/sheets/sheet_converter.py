# !/usr/bin/python
# coding=utf-8
"""SheetConverter -- a sheet written before a format, rewritten in it.

The old sheet is read the tolerant way (by default the ``default`` template and its options)
against its delivery, and each row is written back in the target format (by default the
Interactive one) with what that reading bound: the names its words named in the names column (the
object's name, or the node's where two chains share it; every node a row's words name, and an
animation row's tool and the parts its take moves too, as the format asks), its take in the take
column, and each hint line whose phrase has the ``page`` role moved to the page column (its quoted
text). Every row's wording stays as written, so the strict reading of the result binds what the
tolerant one did; what it could not fill (a phrase naming no node, a row no phrase reads) is listed
by cell for the author (the strict check reports it too), as is each value the format has no column
for (a hint line where it has no hint column: a line moves to the page only where it has one).

The target is data: its columns are the target reading's :attr:`ReadingSpec.columns`, each headed as
the target template first names it, and a step ID is written as the target template's step pattern
reads it back.

By default the result is the format's cells (the reading's ``cell_columns``, written by
``_CellWriting``): a step's own row, its old Step Contents its Description, then a row per action with
its word, its names, its take and its settings, a row no phrase reads keeping its words in its Notes and
taking no word. This is the one place a sentence becomes cells: a person
reviews its guesses once, and no later read guesses again. It never invents a value the old sheet
does not say (a state, a viewpoint): that row is listed for a person instead.
"""

import csv
import io
import re
from pathlib import Path
from typing import Any, Dict, List, Mapping, Optional, Sequence

import pythontk as ptk

from unitytk.sheets._cell_writing import _CellWriting
from unitytk.sheets._row_reading import UNREAD
from unitytk.sheets.delivery_index import DeliveryIndex
from unitytk.sheets.reading_spec import ReadingSpec
from unitytk.sheets.sheet_plan import DEFAULT_TEMPLATE, SheetPlan

#: The template an old sheet is read with where none is named: the tolerant one.
SOURCE_TEMPLATE = "default"


class _SheetConverterInternal:
    """Internal helpers for :class:`SheetConverter`."""

    @staticmethod
    def _name(index: DeliveryIndex, path: str) -> str:
        """The name a row lists for the node *path*: its object's, else its node's, else the end of its path that
        tells it apart (``DeliveryIndex.shortest``)."""
        leaf = path.rsplit("|", 1)[-1]
        if index.find(index.name_of(leaf)) == [path]:
            return index.name_of(leaf)
        return index.shortest(path)

    @staticmethod
    def _moved_parts(index: DeliveryIndex, take: str, listed: List[str]) -> List[str]:
        """The nodes *take* moves that no node of *listed* holds or sits in, top-most first."""
        out: List[str] = []
        for node in sorted(index.moved.get(take, ()), key=lambda p: p.count("|")):
            if not any(
                node == p or node.startswith(p + "|") or p.startswith(node + "|")
                for p in listed + out
            ):
                out.append(node)
        return out

    @staticmethod
    def _spelling(step_id: str, patterns: List["re.Pattern"]) -> str:
        """*step_id* (legal-named) as the target template's step patterns read it back: as it is, else with
        an underscore read as a full stop (``B03_5`` -> ``B03.5``), the last first."""
        candidates = [step_id] + [
            step_id[:i] + "." + step_id[i + 1 :]
            for i in sorted(
                (i for i, c in enumerate(step_id) if c == "_"), reverse=True
            )
        ]
        for candidate in candidates:
            for pattern in patterns:
                match = pattern.match(candidate)
                if (
                    match
                    and ptk.StrUtils.to_legal_name(
                        match.group(1) if pattern.groups else candidate
                    )
                    == step_id
                ):
                    return candidate
        return step_id

    @classmethod
    def _rows(
        cls,
        step,
        actions,
        book,
        index: DeliveryIndex,
        hand: str,
        left: List[Dict[str, Any]],
    ):
        """``(rows, hint actions)``: each of *step*'s rows as ``(text, names, take)`` paired with the
        actions the tolerant reading made of it, the issues it left noted in *left*."""
        out, at = [], 0
        for n, row in enumerate(step.rows, 1):
            text = (row.get("text") or "").strip()
            if not text:
                out.append((text, list(row.get("assets") or []), ""))
                continue
            clauses = book.read(text, "contents") or [None]
            names: Dict[str, None] = {}
            take = ""
            for clause, action in zip(clauses, actions[at : at + len(clauses)]):
                nodes = clause.nodes if clause is not None else []
                paths = list(action.targets) + [
                    action.fields[g]
                    for g in nodes
                    if g != hand and action.fields.get(g)
                ]
                tool = action.fields.get(hand)
                if tool and (
                    action.clip or (clause is not None and clause.fields.get(hand))
                ):
                    paths.append(
                        tool
                    )  # an animation row lists its tool, the hand's too
                if action.clip:
                    paths += cls._moved_parts(index, action.clip, paths)
                names.update(dict.fromkeys(cls._name(index, p) for p in paths))
                take = take or action.clip or ""
                if action.behavior == UNREAD:
                    left.append(
                        {
                            "step": step.step_id,
                            "row": n,
                            "text": text,
                            "why": "no phrase reads it",
                        }
                    )
                elif action.issues:
                    left.append(
                        {
                            "step": step.step_id,
                            "row": n,
                            "text": text,
                            "why": "; ".join(action.issues),
                        }
                    )
            at += len(clauses)
            out.append((text, list(names) or list(row.get("assets") or []), take))
        return out, actions[at:]

    @staticmethod
    def _hint(step, hint_actions, book, index, to_page: bool = True):
        """``(hint lines, page lines, names, moved)``: *step*'s hint lines kept, those whose phrase has the
        ``page`` role (or that no phrase reads) moved to the page where the format has one (*to_page*: their
        ``label``, else the line), the names the kept ones bind, and how many moved."""
        hint, page, hinted, moved = [], [], {}, 0
        for line in (
            each.strip() for each in step.pass_through.get("hint", "").splitlines()
        ):
            if not line:
                continue
            read = book.read(line, "hint")
            count = len(read or [None])
            if not to_page or (
                read and "page" not in book.roles(read[0].behavior, read[0].settings)
            ):
                hint.append(line)
                for action in hint_actions[:count]:
                    hinted.update(
                        dict.fromkeys(
                            _SheetConverterInternal._name(index, p)
                            for p in action.targets
                        )
                    )
            else:
                page.append(read[0].fields.get("label") or line if read else line)
                moved += 1
            hint_actions = hint_actions[count:]
        return hint, page, hinted, moved


class SheetConverter(_SheetConverterInternal):
    """Rewrites an old sheet in a format (:meth:`convert`)."""

    @classmethod
    def convert(
        cls,
        sheet: str = "",
        delivery: str = "",
        out: str = "",
        mapping: str = SOURCE_TEMPLATE,
        to: str = DEFAULT_TEMPLATE,
        options: Optional[Mapping[str, Any]] = None,
        extras: Sequence[str] = (),
        names: Optional[Mapping[str, Any]] = None,
        aliases: Optional[Mapping[str, str]] = None,
        base: str = "",
        ctx: Optional["ptk.OpContext"] = None,
        cells: bool = True,
    ) -> Dict[str, Any]:
        """Rewrite *sheet* in the format *to* at *out*, from what its tolerant reading against *delivery*
        bound. A sheet already in cells is written in today's words instead (:meth:`_migrated`): each word it once
        wrote renamed, each note row folded into Notes, a step row's Notes its Description where it has no such
        column; nothing is read against the delivery.

        Parameters:
            sheet: The old sheet (CSV path or URL).
            delivery: Its delivery's FBX, GLB or USD; empty for a sheet already in cells.
            out: The converted sheet's path (CSV).
            mapping: The old sheet's template (``default``: the tolerant reading).
            to: The format to write: a template whose reading lists its columns (``interactive``, ``linear``).
            options: The old sheet's template options (as :meth:`SheetPlan.from_sheet`).
            extras: Files whose nodes join the delivery but whose takes no step plays. The sheet is read
                with these as its scene keeps them (:class:`SheetInputs`: its template's reading, the
                project's own clause templates beside it).
            names: The delivery's own name rules over the template's reading's.
            aliases: Renamed nodes, ``{old name: new name}``.
            base: Where the files the sheet names are read from; empty: the sheet's folder.
            ctx: Asked before the file is written: a dry run writes nothing.
            cells: Write the format's cells (a step's own row, then a row per action with its word and
                its names: the reading's ``cell_columns``); False writes the older sheet of sentences.

        Returns:
            ``{file, steps, rows, moved, left}``: the file, the steps and rows written, the hint lines
            moved to the page, and ``[{step, row, text, why}]`` for each row it could not fill and each value
            the format has no column for.

        Raises:
            ValueError: No sheet, delivery or out is named, or *to* names a format with no columns.
        """
        if cells and sheet and out:
            from pythontk.core_utils.engines.shots.manifest.mapping import Mapping as SheetMapping

            if SheetMapping.template_for(sheet):  # already in cells: today's words, nothing read against a delivery
                return cls._migrated(sheet, out, ctx)
        if not (sheet and delivery and out):
            raise ValueError(
                "name the old sheet, its delivery and where to write: sheet=, delivery=, out= "
                "(a sheet already in cells needs no delivery)"
            )
        from unitytk.sheets.sheet_inputs import SheetInputs

        loaded = SheetInputs.read(
            {
                "sheet": sheet,
                "mapping": mapping,
                "options": options,
                "deliveries": [delivery],
                "extras": list(extras or ()),
                "names": names,
                "aliases": aliases,
                "base": base,
            }
        )
        reading = loaded.reading()
        return cls._convert(
            loaded.sheet_path(),
            loaded.index(),
            out,
            loaded.template(),
            reading,
            loaded.aliases,
            to=to,
            options=loaded.options,
            book=loaded.book(reading),
            base=str(loaded.folder()),
            ctx=ctx,
            cells=cells,
        )

    @staticmethod
    def _migrated(sheet: str, out: str, ctx: Optional["ptk.OpContext"] = None) -> Dict[str, Any]:
        """*sheet*, already written in cells, in today's words at *out* (``ptk.ManifestActions.migrate``: each word a
        sheet once wrote renamed, each ``note`` row folded into the Notes of an action row of its step). A sheet with
        no Description column (one written while Notes was read as it) gains one after its Step Name, each step row's
        Notes moved into it; every other cell as it was. ``left`` lists each row a word was renamed on, for the person
        to read again.

        Parameters:
            sheet: The sheet (CSV path or URL).
            out: Where to write it (CSV).
            ctx: Asked before the file is written: a dry run writes nothing.
        """
        from pythontk.core_utils.engines.shots.manifest.mapping import Mapping as SheetMapping

        text = (ptk.RemoteFile.read_bytes(sheet) if ptk.RemoteFile.is_url(sheet) else Path(sheet).read_bytes()).decode("utf-8-sig")
        table = list(csv.reader(io.StringIO(text)))
        if not table:
            raise ValueError(f"{sheet} holds no rows: name the sheet to convert")
        header, body = table[0], [dict(zip(table[0], r)) for r in table[1:]]
        former = ptk.ManifestActions.former()
        left = [
            {"step": row.get("Step", ""), "row": n, "text": row.get("Action", ""),
             "why": "'%s' is now %s" % (row.get("Action", ""), "'%s'" % former[row["Action"].strip().lower()]
                                         if former[row["Action"].strip().lower()] else "a note: its words are Notes")}
            for n, row in enumerate(body, 2) if (row.get("Action") or "").strip().lower() in former
        ]
        template = SheetMapping.load_mapping(SheetMapping.template_for(sheet) or DEFAULT_TEMPLATE)
        if ReadingSpec.column_of(template, "description", header) is None:
            at = header.index("Step Name") + 1 if "Step Name" in header else 1
            header = header[:at] + ["Description"] + header[at:]
            # A step's own row (its Step filled, no action): its Notes were its description. Moved before the note rows fold
            # into Notes, so a production note never becomes a description.
            for row in body:
                if (row.get("Step") or "").strip() and not (row.get("Action") or "").strip() and not (row.get("Target") or "").strip():
                    row["Description"], row["Notes"] = row.get("Notes", ""), ""
        rows = ptk.ManifestActions.migrate(body)
        if "Notes" not in header and any(r.get("Notes") for r in rows):
            header = header + ["Notes"]
        path = Path(out)
        if ctx is None or ctx.should_write(str(path), "write the sheet in today's words"):
            path.parent.mkdir(parents=True, exist_ok=True)
            with open(path, "w", encoding="utf-8", newline="") as fh:
                writer = csv.writer(fh, lineterminator="\r\n" if "\r\n" in text else "\n")  # its lines as its tool wrote them
                writer.writerow(header)
                writer.writerows([[r.get(h, "") for h in header] for r in rows])
        steps = sum(1 for r in rows if (r.get("Step") or "").strip() and not r["Step"].strip().upper().startswith(("SECTION", "INTRO")))
        return {"file": str(path), "steps": steps, "rows": len(rows), "moved": 0, "left": left}

    @classmethod
    def _convert(
        cls,
        sheet: str,
        index: DeliveryIndex,
        out: str,
        mapping,
        reading,
        aliases: Optional[Dict[str, str]] = None,
        *,
        to: str = DEFAULT_TEMPLATE,
        options: Optional[Mapping[str, Any]] = None,
        book=None,
        base: Optional[str] = None,
        ctx: Optional["ptk.OpContext"] = None,
        cells: bool = True,
    ) -> Dict[str, Any]:
        """:meth:`convert` over a read delivery, a template (a name or a loaded mapping) and its reading."""
        from pythontk.core_utils.engines.shots.manifest.mapping import (
            Mapping as SheetMapping,
        )

        if not out:
            raise ValueError("name where to write the converted sheet: out=<csv>")
        if cells and SheetMapping.template_for(sheet):
            return cls._migrated(sheet, out, ctx)
        target, target_reading = SheetMapping.load_mapping(to), ReadingSpec.load(to)
        if not (target_reading.cell_columns if cells else target_reading.columns):
            raise ValueError(
                f"the format {to!r} lists no columns to write (its reading's columns): name another, "
                "or give its reading the columns"
            )
        steps, template = SheetPlan._steps(sheet, mapping, options, base)
        reading = SheetPlan._reading(mapping, reading)
        book = book or SheetPlan._book(reading)
        plan = SheetPlan._read_steps(
            steps,
            template,
            reading,
            index,
            sheet=sheet,
            aliases=aliases,
            book=book,
            base=base,
        )
        if cells:
            writer = _CellWriting(
                plan, index, target_reading.cell_columns, target, cls._moved_parts,
                audio={s.step_id: s.pass_through.get("audio_file", "") for s in steps},
            )
            table = [list(target_reading.cell_columns)] + writer.rows()
            path = Path(out)
            if ctx is None or ctx.should_write(str(path), "write the converted sheet"):
                path.parent.mkdir(parents=True, exist_ok=True)
                with open(path, "w", encoding="utf-8", newline="") as fh:
                    csv.writer(fh, lineterminator="\n").writerows(table)
            return {"file": str(path), "steps": len(steps), "rows": len(table) - 1, "moved": 0, "left": writer.left}
        planned = {s.id: s for s in plan.steps}
        columns = list(target_reading.columns)
        table: List[List[str]] = [[ReadingSpec.header(target, c) for c in columns]]
        left: List[Dict[str, Any]] = []
        moved, written, section = 0, 0, None
        patterns = [
            re.compile(p) for p in (target.get("columns") or {}).get("step_pattern", [])
        ]
        sections = [
            re.compile(p)
            for p in (target.get("columns") or {}).get("section_pattern", [])
        ]
        page = target_reading.source_of(target_reading.page) or target_reading.page
        own_page = reading.source_of(reading.page) or reading.page
        for step in steps:
            if (step.section, step.section_title) != section:
                section = (step.section, step.section_title)
                if step.section:
                    # A section with no title is written bare where the format reads it so (its own section patterns).
                    reads = any(
                        (m := p.match(step.section)) and m.group(1) == step.section
                        for p in sections
                    )
                    title = (
                        step.section
                        if reads and not step.section_title
                        else "SECTION %s: %s" % (step.section, step.section_title)
                    )
                    table.append([title] + [""] * (len(columns) - 1))
            actions = (
                list(planned[step.step_id].actions) if step.step_id in planned else []
            )
            rows, hint_actions = cls._rows(
                step, actions, book, index, reading.hand, left
            )
            hint, page_lines, hinted, count = cls._hint(
                step, hint_actions, book, index, page in columns
            )
            moved += count
            cells = step.pass_through
            if cells.get(own_page, "").strip():
                page_lines.insert(0, cells[own_page])
            listed = {name for _, names, _ in rows for name in names}
            extra = [
                name for name in hinted if name not in listed
            ]  # a hint's names, on a row of names alone
            if extra:
                rows.append(("", extra, ""))
            # The step's own cells, on its first row: the hint and the page as rewritten above.
            step_cells = {k: v for k, v in cells.items() if k not in ("hint", own_page)}
            step_cells.update(
                step_id=cls._spelling(step.step_id, patterns),
                step_name=cells.get("step_name", "") or step.name,
                audio=step.audio,
                hint="\n".join(hint),
            )
            step_cells[page] = "\n".join(page_lines)
            for i, (text, names, take) in enumerate(rows or [("", [], "")]):
                values = dict(
                    step_cells if i == 0 else {},
                    description=text,
                    assets="\n".join(names),
                    clip=take,
                    action="",
                )
                table.append([values.get(c, "") for c in columns])
                left += [
                    {
                        "step": step.step_id,
                        "row": i + 1,
                        "text": value,
                        "why": "the format has no %s column" % name,
                    }
                    for name, value in values.items()
                    if value and name not in columns
                ]
                written += 1

        path = Path(out)
        if ctx is None or ctx.should_write(str(path), "write the converted sheet"):
            path.parent.mkdir(parents=True, exist_ok=True)
            with open(path, "w", encoding="utf-8", newline="") as fh:
                csv.writer(fh).writerows(table)
        return {
            "file": str(path),
            "steps": len(steps),
            "rows": written,
            "moved": moved,
            "left": left,
        }
