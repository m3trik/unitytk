# unitytk/unitytk/sheets

**Role**: A build sheet and its delivery read into the plan Unity builds from (`SheetPlan`), the strict check (`SheetCheck`), the staging (`SheetSync`) and the converter of older sheets (`SheetConverter`). No Unity and no DCC runs here.

**Nav**: [← unitytk](../../AGENTS.md) · [← root](../../../AGENTS.md) · [the manifest's design](../../docs/design/manifest.md) · the format and its rules: [build sheets](../../../pythontk/docs/reference/formats/build_sheets.md), [pythontk's manifest rules](../../../pythontk/pythontk/core_utils/engines/shots/manifest/AGENTS.md)

## Rules

- **The format is pythontk's.** A word, its cells and its settings are declared in pythontk's templates and checked by `ptk.ManifestActions`; nothing here declares, renames or re-checks them. A change to the format starts there.
- **A cell row is read as written.** Its word is its `behavior`, its Settings keep the sheet's names, its names are bound to their nodes, its chip is pythontk's; `_cell_reading.py` names no word and no behavior. What a row becomes is the kit's block of its word's name (`IManifestBlock.Expand`), never a translation here.
- **Everything the template declares is carried or listed.** `tests/test_sheet_spec.py` holds each word to the kit's block of its name and each setting to what that block reads; a setting no block reads yet is a named gap there (`NOT_CARRIED`), which only shrinks.
- **Names are exact in a cell sheet**: a name is found as written or it is an issue. `NodeMatcher`, the phrase templates (`clauses/`) and the hand-following serve the tolerant reading and the converter alone.
- **Row order carries no meaning**: rows are handed on as the sheet writes them; a block places what it makes (as its step starts or ends) and a take follows the one its `after` names, never by position.
- **A sentence becomes cells in one place**: `SheetConverter` (`_cell_writing.py`). It lists by cell what it could not decide and never invents a value the old sheet does not say (a state, a viewpoint).
- **An issue names its cell** by the sheet's own header, with its fix; a warning (a row built anyway) is listed apart.
- **The plan is the contract** (`SheetPlan`, a `SchemaSpec` naming no kit's data): what Unity needs is added there and generated (`m3trik/scripts/sync_unity_contracts.py`), never passed beside it. A kit's own data is its settings in the manifest, never the plan's.
- **The reader places nothing**: a row's helper is the node its With names; no position is computed here or written into the plan.
- **A project's sheet stays the project's**: a real task lives outside the repo (`UNITYTK_TEST_ASSETS`), its names and paths in no file or test; fixtures are synthetic.

**Proof**: `python unitytk/tests/run_tests.py test_sheet_cells test_sheet_spec test_sheet_converter test_sheet_plan test_sheet_check` after any change here; a change the plan carries differently also runs the kit's Edit Mode tests ([the package's map](../../com.m3trik.unitytk/AGENTS.md)).
