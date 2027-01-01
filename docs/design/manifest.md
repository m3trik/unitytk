# The manifest's design

A build sheet and its delivery become a built Unity scene in two halves that meet at one file, the plan: Python reads
the sheet, and C# builds the plan's rows.

```
build sheet (CSV, or a sheet's URL) ─┐
                                     ├─ sheet.sync ─► plan.json + the delivery, staged under Assets ─► Manifest: Assess / Build ─► the scene
delivery (FBX, GLB or USD) ──────────┘   Python: unitytk.sheets                                        C#: Features/Manifests, each row its kit's builder
```

## The plan between the halves

`SheetPlan` is the contract, declared once in Python, its C# reader generated (`m3trik/scripts/sync_unity_contracts.py`)
and refused whole at any version but the one the editor reads. It holds what the plan was read from (the sheet's and
the delivery's file names and digests, the clause templates' digest, what the sheet was read with) and the steps in
sheet order, each with its values and its rows as actions: a row's word is its `behavior`, with its targets, take,
fields, settings and issues. It names no kit's data: a kit's own data is its settings, kept in the manifest.

## The Python half: `unitytk/sheets/`

| Part | Its role |
|:---|:---|
| `SheetInputs` | What a sheet is read with (sheet, template, deliveries, extras, name rules, aliases, options, retired IDs, base folder); kept by the manifest that builds it, taken by each operation as arguments |
| `SheetPlan` | The plan: read from a sheet and its delivery, written, loaded |
| `ReadingSpec` | How one template's sheet is read, as data (`sheets/readings/*.json`): strictness, name rules, the step ID's shape, the column order |
| The cell reading | A sheet in the format, read by its cells as written: no phrase matched, no name inferred |
| `ClauseBook`, `ClauseSpec` | A sheet of sentences, read by regex templates (`sheets/clauses/*.json`, and a project's own beside its sheet); each declares its `roles` and the groups that name a node |
| `DeliveryIndex` | The delivery's node paths, takes and object names, read from the FBX, GLB or USD with no DCC and no Unity |
| `NodeMatcher` | Which node a phrase names, in ordered tiers; a tie is stated, never guessed |
| `SheetSync`, `SheetCheck`, `SheetConverter` | The operations `sheet.sync` (stage the plan, the delivery and the sounds into a project), `sheet.check` (the strict check) and `sheet.convert` (a sheet of sentences rewritten in cells) |

No word is known by its name: every template, the built-in ones too, takes part by the roles it declares, so a
project's own template takes part fully.

## The Unity half: `Features/Manifests/` and `Tools/Manifests/`

| Part | Its role |
|:---|:---|
| `Manifest` | The asset a sheet's build is kept by: what its sheet is read with, its plan, delivery and scene, locked steps, each kit's settings, and the edits, values and adjustments a person made |
| `ManifestScene` | The delivery's instance in the scene, its takes, and what a build's builders share |
| `IManifestBehavior`, `[ManifestBehavior]` | One builder per word, found by its attribute wherever it is compiled: `Check` says what keeps a row from being built, `Apply` builds it through the features' own actions. The attribute says what the behavior does and which settings and fields are its own |
| `IManifestKit` | What a kit builds around its rows (before and after them), and what it keeps itself (a moved helper) |
| `ManifestsActions` | Every change: `Create`, `Assess` (the build's dry run), `Build`, `Reset`, the edits (`SetOff`, `SetAssigned`, `SetTune`, `SetCell`, `SetSetting`...), the adjustments, and `Stale` / `ReadAgain` (the plan against its inputs) |
| `ManifestStatus`, `ManifestAssessment` | The statuses with their severity and words; an assessment's steps, rows and build plan |
| `ManifestWindow`, `ManifestLines` | The window, and what it shows as plain lines, which a test or an agent reads |

## Extending it

- **A sheet's own wording** for a known behavior: a clause template in the project's `clauses/` folder beside its
  sheet, no code; it wins over a built-in of its name.
- **A new behavior**: its template and a builder, `[ManifestBehavior("<name>", About = "...")] class X :
  IManifestBehavior`, in the project's own editor assembly. The builder says what it holds (`scene.Hold(part)`); the
  attribute's `Settings`, `RowSettings`, `NodeFields`, `FieldLabels` and `ChipFields` say what the window shows. A
  kit's own attribute derives from `ManifestBehaviorAttribute` to carry its traits (the Tasks kit's `[TaskBehavior]`).
- **A kit**: an `IManifestKit` beside its behaviors and a `ScriptableObject` of its settings. A part it builds once
  that no row causes is a `[ManifestSharedPart]`; a spot it offers to **Edit in Scene** goes through `IManifestAdjust`;
  a new scene's setup (a camera rig, the delivery's look) is a `[ManifestSceneSetup]` method.
- **A word the sheet uses for a node**: an alias (`aliases={"the highlighted area": "LATCH"}`), or the manifest's
  **Renamed**.

## Links

- [Manifest](../tools/manifest.md): the window, for a person building a scene.
- [A kit](kit.md): where a kit's code goes and how it is extended.
- [The Tasks kit](../reference/tasks.md): the first kit.
- [Build sheets](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/build_sheets.md): the format the Python
  half reads.
