# !/usr/bin/python
# coding=utf-8
"""SheetInputs -- what a build sheet is read with: the sheet, its template's choice, its delivery and the
delivery's own names.

The values belong to the scene a sheet sets up and are kept there: Unity's manifest asset holds them, as a
DCC's Shot Manifest keeps its own in its scene's store. The template is a preset, chosen here by name (a
built-in one or the user's own, pythontk's ``Mapping.templates``). No file holds them: each operation that reads
a sheet takes them as its arguments (``sheet.check``, ``sheet.convert``, ``sheet.sync``), and a staged plan
records them (``PlanSource.inputs``), so a manifest made from it reads its sheet again the same way.

Paths are full, or read from the current folder (a manifest hands over full ones). The files a sheet names (a
step's recording, its narration) and the project's own clause templates (``clauses/``) are read beside the
sheet, or under :attr:`SheetInputs.base`.

A typed :class:`~pythontk.SchemaSpec`, so this one declaration validates them.
"""

import os
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Dict, List, Mapping, Optional, Union

import pythontk as ptk

from unitytk.sheets.delivery_index import DeliveryIndex
from unitytk.sheets.reading_spec import ReadingSpec
from unitytk.sheets.sheet_plan import DEFAULT_TEMPLATE

SchemaSpec = ptk.SchemaSpec
_field = SchemaSpec.spec_field

#: The folder of a project's own clause templates, beside its sheet (or under its base).
CLAUSES = "clauses"


def _alias_cycles(value: Any) -> List[str]:
    """Each chain of *value*'s renamed nodes (``{old name: new name}``, names ignoring case) that comes back to
    a name it passed: such an old name names nothing."""
    if not isinstance(value, dict):
        return []
    renamed = {str(old).casefold(): str(new) for old, new in value.items()}
    errors, said = [], set()
    for old in value:
        chain, at = [str(old)], str(old).casefold()
        while at in renamed and at not in said:
            new = renamed[at]
            chain.append(new)
            if new.casefold() in {c.casefold() for c in chain[:-1]}:
                errors.append(
                    "%s goes round in a cycle: map each old name to a name the delivery has" % " -> ".join(chain)
                )
                said |= {c.casefold() for c in chain}
                break
            at = new.casefold()
    return errors


@dataclass
class SheetInputs(SchemaSpec):
    """What a sheet is read with: what its plan, its check, its conversion and its staging read."""

    TYPED = True

    sheet: str = _field(
        help="The sequence sheet: a CSV's path, or its URL.",
        required=True,
        example="docs/door_service.csv",
    )
    mapping: str = _field(
        help="The sheet's template, by name: `interactive`, `linear`, `default` or one of the user's own.",
        example="interactive",
        default=DEFAULT_TEMPLATE,
    )
    deliveries: List[str] = _field(
        help="The FBX, GLB or USD files the delivery is, in order (their takes in that order).",
        example=["exports/assembly.fbx"],
        default_factory=list,
    )
    extras: List[str] = _field(
        help=(
            "Files whose nodes join the delivery but whose takes no step plays (an older delivery's arrows "
            "with their own bounce takes, its viewpoints, its panel anchors)."
        ),
        example=["exports/viewpoints.glb"],
        default_factory=list,
    )
    names: Dict[str, Any] = _field(
        help=(
            "The delivery's own name rules, over its template's reading's (`ReadingSpec.names`): `inline`, "
            "`viewpoint` and `arrow` regexes, and `suffixes`, the node-name endings its builds use, where it "
            "names them another way."
        ),
        validate=ReadingSpec.validate_names,
        example={"viewpoint": "^(VIEW_|USER_POS_)", "suffixes": ["GRP", "GEO", "MSH"]},
        default_factory=dict,
    )
    aliases: Dict[str, str] = _field(
        help="Renamed nodes, `{old name: new name}`: a row listing the old name reads the new one.",
        validate=_alias_cycles,
        example={"DOOR_OLD": "RED_DOOR"},
        default_factory=dict,
    )
    options: Dict[str, Any] = _field(
        help=(
            'The template\'s option values (`{"audio": "narrate"}`: each step\'s recording, else its '
            "narration, in `recordings/` and `narration/` beside the sheet)."
        ),
        example={"audio": "narrate"},
        default_factory=dict,
    )
    retired: List[str] = _field(
        help="Retired step IDs, as the sheet writes them: no step carries one again, no jump goes to one.",
        example=["B04"],
        default_factory=list,
    )
    base: str = _field(
        help=(
            "Where the files the sheet names (its recordings, its narration) and the project's own clause "
            "templates (`clauses/`) are read from; empty: the sheet's own folder (the current folder for a URL)."
        ),
        example="",
        default="",
    )

    @classmethod
    def read(cls, values: Mapping[str, Any]) -> "SheetInputs":
        """*values* as inputs, validated; a value of None is left at its default.

        Raises:
            ValueError: A value fails its declaration, or a key names no input (the message names each).
        """
        data = {k: v for k, v in dict(values).items() if v is not None}
        known = {field.name for field in cls.describe()}
        stray = sorted(k for k in data if k not in known)
        if stray:
            raise ValueError(
                f"{', '.join(repr(k) for k in stray)} {'is' if len(stray) == 1 else 'are'} no input a sheet is read "
                f"with: give {', '.join(sorted(known))}"
            )
        result = cls.validate(data)
        if not result.ok:
            raise ValueError(f"the sheet's inputs do not hold: {result}")
        return cls.from_dict(data)

    @staticmethod
    def _path(value: str) -> str:
        """*value* made full as named (no link or junction followed: the manifest names it so), or a URL as it is."""
        return value if "://" in value else os.path.abspath(value)

    def sheet_path(self) -> str:
        """The sheet: its full path, or its URL."""
        return self._path(self.sheet)

    def delivery_paths(self) -> List[str]:
        """The delivery's files' full paths, in order."""
        return [self._path(d) for d in self.deliveries]

    def extra_paths(self) -> List[str]:
        """The extra files' full paths (their nodes join the delivery), in order."""
        return [self._path(e) for e in self.extras]

    def folder(self) -> Path:
        """Where the files the sheet names are read from: :attr:`base`, else the sheet's folder (the current
        folder for a sheet read from a URL)."""
        if self.base:
            return Path(self._path(self.base))
        if "://" in self.sheet:
            return Path.cwd()
        return Path(self.sheet_path()).parent

    def clauses_path(self) -> Optional[str]:
        """The project's own clause templates' folder (:data:`CLAUSES` under :meth:`folder`); None where there is none."""
        found = self.folder() / CLAUSES
        return str(found) if found.is_dir() else None

    def reached_from(self, project: Union[str, Path]) -> Dict[str, Any]:
        """These inputs as *project* reaches them: each path from its folder (``/`` separated; the full one on
        another drive), the template always, any other value left at its default left out. What a staged plan
        records."""
        root = os.path.abspath(project)

        def reach(value: str) -> str:
            if "://" in value:
                return value
            try:
                return Path(os.path.relpath(self._path(value), root)).as_posix()
            except ValueError:
                return Path(self._path(value)).as_posix()

        out: Dict[str, Any] = {"sheet": reach(self.sheet), "mapping": self.mapping}
        for key in ("deliveries", "extras"):
            if getattr(self, key):
                out[key] = [reach(v) for v in getattr(self, key)]
        for key in ("names", "aliases", "options"):
            if getattr(self, key):
                out[key] = dict(getattr(self, key))
        if self.retired:
            out["retired"] = list(self.retired)
        if self.base:
            out["base"] = reach(self.base)
        return out

    def index(self) -> DeliveryIndex:
        """The delivery the files make together (an extra file's nodes, what they wear and what could not be
        read of it, not its takes), its renamed nodes read."""
        extras = [DeliveryIndex.from_file(p) for p in self.extra_paths()]
        extras = [
            DeliveryIndex(i.paths, (), i.name, kinds=i.kinds, worn=i.worn, states=i.states, issues=i.issues)
            for i in extras
        ]
        return DeliveryIndex.merged(
            [DeliveryIndex.from_file(p) for p in self.delivery_paths()] + extras,
            self.aliases,
        )

    def template(self) -> Dict:
        """The sheet's mapping template (pythontk's ``Mapping.load_mapping``)."""
        from pythontk.core_utils.engines.shots.manifest.mapping import Mapping

        return Mapping.load_mapping(self.mapping)

    def reading(self) -> ReadingSpec:
        """The template's reading, the delivery's own name rules over its ``names`` (its strictness its own)."""
        return ReadingSpec.load(self.mapping).with_names(self.names)

    def book(self, reading: Optional[ReadingSpec] = None):
        """The clause templates the sheet is read with: the built-in ones and the project's own
        (:meth:`clauses_path`), with *reading*'s step shape (these inputs' reading where None)."""
        from unitytk.sheets.clause_book import ClauseBook

        return ClauseBook(folder=self.clauses_path(), step=(reading or self.reading()).step_id)

    def plan(self, book=None, index: Optional[DeliveryIndex] = None):
        """The sheet's plan (:meth:`SheetPlan.from_sheet` over the sheet, the delivery and its names).

        Parameters:
            book: As :meth:`SheetPlan.from_sheet`; :meth:`book` where None.
            index: The delivery, read already; :meth:`index` where None.
        """
        from unitytk.sheets.sheet_plan import SheetPlan

        reading = self.reading()
        plan = SheetPlan.from_sheet(
            self.sheet_path(),
            index or self.index(),
            mapping=self.template(),
            reading=reading,
            options=self.options,
            aliases=self.aliases,
            book=book or self.book(reading),
            base=str(self.folder()),
            retired=self.retired,
        )
        if book is None and self.clauses_path():  # read with the project's own templates: their folder, by name
            plan.source.clauses = CLAUSES
        return plan

    def check(self, alone: bool = False, book=None):
        """The sheet's strict check (:class:`SheetCheck`), its retired IDs among the rules.

        Parameters:
            alone: Check the sheet alone (before the delivery exists), not against the delivery.
            book: As :meth:`SheetPlan.from_sheet`; :meth:`book` where None.
        """
        from unitytk.sheets.sheet_check import SheetCheck

        reading = self.reading()
        delivery: Optional[DeliveryIndex] = (
            None if alone or not (self.deliveries or self.extras) else self.index()
        )
        return SheetCheck.run(
            self.sheet_path(),
            delivery,
            mapping=self.template(),
            reading=reading,
            options=self.options,
            aliases=self.aliases,
            book=book or self.book(reading),
            retired=self.retired,
            base=str(self.folder()),
        )
