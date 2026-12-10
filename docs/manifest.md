# A scene from a build sheet: the manifest

A **build sheet** lists what a scene does, a step at a time: a row for the step, then a row per thing that happens in it (the word `use`, its Target `DOOR`, its Clip `A02`). A **delivery** (an FBX of the scene, one take per animated row) carries what the steps act on. unitytk turns the two into a built Unity scene and keeps it in line as either changes. Each row is read as a **behavior**, built by whatever builder a kit registers under its name, so nothing here is specific to one kind of project: the [Tasks kit](tasks.md) is the first set of behaviors, and a project adds its own beside it.

```
build sheet (CSV, or a sheet's URL) ─┐
                                     ├─ sheet.sync ─► plan.json + the delivery, staged under Assets ─► Manifest: Assess / Build ─► the scene
delivery (FBX: nodes and takes) ─────┘   Python: unitytk.sheets                                        C#: Features/Manifests, each row its kit's builder
```

The sheet is the one the [Shot Manifest](https://github.com/m3trik/mayatk/blob/main/docs/shot_manifest.md) builds shots from in the DCC, read by the same parser. The two work hand in hand (a take the artist names from the sheet is the take a row plays here), and neither needs the other: this one reads the sheet itself, and a delivery from any tool.

[Watch the whole demo](images/unity_manifest.mp4): a sheet and the FBX delivery Maya's Scene Exporter wrote from it, staged into a new project, assessed, built, adjusted, read again after the sheet changed, and played. Each section below embeds its part.

## What a manifest builds, and what it leaves alone

A manifest builds what its sheet's rows and its own settings outline, and nothing else. A build neither checks, fixes nor changes anything outside that line, and the window says nothing about it.

| In scope: built, assessed, adjusted | Out of scope: someone else's |
|:---|:---|
| Each row's behavior on the delivery's nodes: what is selected, held, played, highlighted, pointed at, shown and said | The delivery's content (models, pivots, materials, textures, bakes, takes) as the DCC made it. A row that cannot be built as written says so; how the content looks is its maker's |
| What a row places, kept where a person moves it: viewpoints, arrows, pictures, pages, a tool's working spot | The scene around the build: lights, cameras, post-processing, a person's own objects. A delivery's baked lighting is its Lightmap Set's |
| The kit's own parts: the user's rig where the scene has none, the placard, the voice, the debug panel | The project: its render pipeline, quality, input and player settings |

So what is off in a built scene is the sheet's (a row to change), a setting's (an adjustment the manifest keeps), or out of scope (fixed where it was made).

## From a sheet to a built scene

0. **Start the sheet** (a new task). `python -m pythontk ops apply sheet.new out=<sheet.csv>` writes the Interactive template's starter, a small task that uses every word and passes the check, to rename and fill. `python -m pythontk ops run sheet.check sheet=<sheet.csv>` holds it to the format before any scene exists.
1. **Make its manifest.** In Unity, `Create > unitytk > Manifest`, then open it (`Tools > unitytk > Manifest`). In **Settings**, under **Read the Sheet With**, name the sheet (a CSV's path or its URL), its template, the template's options and the delivery's files (FBX, GLB or USD). The manifest keeps them, as a scene keeps its own data: no file beside the sheet holds them, so the template stays a preset any sheet is read with.
2. **Read it.** **Read the Sheet Again** reads the sheet into its plan and copies the plan, the delivery's files and each step's sound beside the manifest, and the manifest takes the plan, its delivery and its scene. Only what differs is written, so the same read is the first setup and every update. Before writing anything it refuses a folder outside `Assets`, two delivery files of one name, and a sound outside the sheet's folder. Where the sheet narrates, it names the voiced steps with no sound yet, with `narration.render` as the fix: render or record the lines beside the sheet, read again, Build. The read is the sheet reader's `sheet.sync`, which also runs in a terminal (`python -m pythontk ops apply sheet.sync sheet=<the sheet> project=<the Unity project> ...`; the **⋮** menu's **Copy the Read Command** gives the manifest's own, its inputs in one file in the project's `Temp` folder, `--args @<file>`, which any shell passes whole); **New...** makes a manifest from a plan staged there, keeping what its sheet was read with.
3. **Assess.** The table shows every step with its rows and where each stands in the open scene. Nothing is changed.
4. **Build.** The delivery is placed, every row that can be built is built, and the scene is saved as the manifest's. Build works in the manifest's own scene: a new manifest's first Build makes it beside the plan, and where another scene is open (the template's, which Unity opens again at its start), Build opens the manifest's first, the open one's changes saved as you say. A later build changes only what differs and keeps what a person adjusted.

![Build: the delivery placed, lit by its own lightmaps, every row built; then a behavior's settings changed for one part from its chip](images/unity_manifest_build.gif)
*Build places the delivery, lit by the lightmaps baked where it was made, and builds every row. Then the screwdriver's Highlight chip opens its component below the table, Highlight Neutral is ticked for that object alone, the chip is edged as an edit, and Build (1) builds that one row again.*

**An update is one click.** Where the sheet, what Settings reads it with (a template, an option), the project's clause templates or its delivery changed since the plan was read, **Build** asks whether to build the updated sheet (read again and staged from the window, as step 1 does) or the one loaded; **Don't ask again** keeps the answer, and the **⋮** menu's *When the Sheet Changed* sets it back. **Read the Sheet Again**, on the notice or in the **⋮** menu, reads it without building. Reading needs the Python automation on the machine; where it cannot run, the window says why, offers the command to copy, and builds nothing.

**One task, however its inputs change.** A task is its manifest. Its plan is staged under one name (`<name>.plan.json`: the manifest's name at the first read, `course` for `course.manifest.asset`, so two manifests of one sheet keep a plan each), kept on every read after it, and the plan's name names the objects its build makes (`Task (<name>)`, `Placard (<name>)`...). Everything the manifest reads is a version of the task, so an update is the same manifest built again:

- **The sheet is edited, renamed or replaced**: point the manifest's Sheet at it if its name changed, read it again, render the narration of any reworded line, and Build. Only what changed is rebuilt, and adjustments stay.
- **The delivery is re-exported under a new name**: point the manifest's Sources at it and read again. The window says so, and the next Build moves the manifest onto it, swapping the placed instance (Unity's Replace Prefab Asset, each node matched by its place in the hierarchy), so what the build and a person put on its nodes stays. The old staged copy goes, with its media folder, once nothing places it: an open scene, the manifest's saved scene or another manifest beside it keeps it, and the build says which. A node the new export lacks loses what was on it; the exporter's hierarchy check (**New Nodes Pass**) stops such an export before it ships.
- **A new task** is a new manifest.

![The sheet changed: the notice, Read Again, Build (1)](images/unity_manifest_sheet_changes.gif)
*The sheet's owner gives step B02 placard text of its own: Assess notices the sheet changed, Read Again stages it, B02 reads to update, and Build (1) builds that step alone.*

Build leaves its scene playable. The delivery brings its own lighting: its lightmap set switches off scene lights that would light its baked surfaces twice, keeps those surfaces out of realtime shadows, and lights what no map covers by the room the maps were baked in ([the package README](../com.m3trik.unitytk/README.md)). A kit adds what its rows need to run (the Tasks kit: a user's rig where the scene has none).

To try it with no sheet of your own, `Tools > unitytk > Samples > Task Demo` (the [Tasks sample](tasks.md#the-sample-task-tested-then-played)) makes its task's manifest and leaves its scene open with every row built; the Manifest window shows it (a window already open, once you pick it).

## The Manifest window

`Tools > unitytk > Manifest` shares its layout and words with the Shot Manifest, so a person who knows one reads the other. It shows the open scene's own manifest, switching when another scene opens, else the one it last showed in this project.

![Assess on a staged plan: each step's objects, each behavior a chip in its state's color](images/unity_manifest_assess.gif)
*The window on a plan staged from a sheet and its delivery, nothing in the scene yet: Assess, Expand > All, every row not built yet, the fades teal (keyed into the delivery's takes in Maya), and Build counting five steps.*

| Part | Holds |
|:---|:---|
| The top row | The manifest (pick one, or **New…** from a plan), **Settings**, **?** (how it is used) and **⋮**: Build in a New Scene, Open Scene, Show Asset, Revert All Edits, each behavior's switch for the whole manifest, the window's options, and *When the Sheet Changed*. Under it, the sheet, delivery and scene it was read from, then notices: a plan that cannot be read, no delivery, a scene that is not the open one (**Open Its Scene**), a sheet changed since it was read (**Read the Sheet Again**, or **Copy the Read Command** from the **⋮** menu for a terminal), and what the last run said that no row says (a refusal, a failed setup). A warning a build raises on one row is said on that row alone. |
| **Settings** | The manifest's own values, in the detail. Its files (plan, delivery, extras, scene, sheet, asset folder). **Task Settings**: a card for each part the task builds once that no row causes (the Tasks kit's Rig and Debug Tools), with its switch, state, settings and what it built. Each kit's settings for the whole task, including values several behaviors share (the cue color: every highlight, arrow and ring); **Customize** keeps a copy in the manifest, and until then the kit's defaults build. **Behaviors**: each behavior the plan uses, with its switch for the whole manifest, its eye (its chips shown or hidden: a view, each person's own), its values for every row (**Every Row**) and the part it builds once for its rows (the Placard behavior's Placard Panel). **Edits that fit no row** (one kept for a row the sheet no longer writes), each with **Move To** and **Revert**. |
| Select / Expand / Collapse / Hide / Show | The Shot Manifest's five menus, and a search field. **Hide > Steps With Nothing to Do** is the Issues view. |
| The table | Step, Status, Section, Name, Description, Behaviors, Objects, and Notes (hidden until shown from the header's menu): a line per step, and under it a line for each object its rows act on. An object's Behaviors cell holds the behaviors the step gives it, as chips; the step's own line holds those that name no object (it goes on by itself, it offers Next). Each line and chip carries its state's glyph in its color: a green check built, a blue dot for Build to do, a sand triangle a warning, a red cross an error; gray and struck through where off; a lavender edge where it holds an edit, said beside its state, so a built row keeps its check, as the Shot Manifest's redlines do. Every cell's tooltip says why. Notes are the sheet's, for people, never built. Double-click a name, description or Notes cell to edit it in place; elsewhere, to frame the line in the Scene view. |
| The detail, under the table | The selected line, as Unity's Inspector shows a GameObject. First its own cells as fields (a step's Name, Description, **Locked** and Notes; an object's node, re-bound by typing another or **From Selection**), each change kept as an edit with **Sheet's** to go back. A step's voice, page words and where it goes are its Voice, Placard and Advance (or button) behaviors'. Then a component per behavior: a fold, a tick that turns it off here, its state, its menu, its issues (**Copy** where the fix is the sheet's or the delivery's owner's), the sheet's words, its values, its row's fields, the parts it built (**Select**, **Properties…**) and what a build would change. Several lines selected show the components they share. A chip's click shows its behavior alone (**Show the Whole Line** for the rest). Under them **Add Behavior**, and on a step's line **Add Object**. With nothing selected: what a build would do as a whole. |
| The foot | The summary, **Export** (the issues for the sheet's owner as Markdown, or the table as shown), **Assess** and **Build (N)**: the count of what a build would change, its plan in the tooltip. |

A row's status is one of these (`ManifestStatus`, the same words from code):

| Status | Says | Means |
|:---|:---|:---|
| `valid` | (a check) | Built, as the sheet says. |
| `missing` | not built | Not in the scene yet: Build makes it. |
| `update` | to update | The scene differs from the sheet here (a part taken away, a setting changed): Build brings it in line. |
| `locked` | locked | Its step is locked: Build leaves it as it is. |
| `missing_object` | not in scene | A name it uses is no node of the delivery. |
| `ambiguous_object` | ambiguous name | Several nodes answer to a name it uses. |
| `missing_take` | take missing | The delivery carries no take of the name it plays. |
| `sheet` | sheet issue | The sheet's reader could not read the row: its fix is the sheet's. |
| `unbuildable` | incomplete row | Its builder says it cannot be built as written. |
| `unknown_behavior` | unknown behavior | No builder has its behavior's name. |
| `warned` | warning | Built; something about it may be wrong. |
| `off` | off | Turned off in this project (its behavior, or this object's): Build leaves it out. |
| `added` | (a check; an edit) | Added in this project: the sheet does not give the object this behavior. |
| `adjusted` | (a check; an edit) | Built, and a part it holds was changed in the scene since (a field edited, a helper moved): every build keeps the change, and **Revert** on the part gives it what the build gave it. |
| `upstream` | in the delivery | Keyed into the step's takes where the delivery was made (a behavior's `mode: key`), so it is left to the delivery and the two manifests build each behavior once; the row's other objects are built here. |

The six before `warned` wait on a person: no build resolves them, Build never counts them, and Export collects them for whoever owns the sheet or the delivery. `added` and `adjusted` are edits, not severities: the row is valid, its chip edged in the edit color (the Shot Manifest's redline color), and **Select > Rows with Edits** and **Expand > Steps with Edits** find them. One adjustment warns: a spot adjusted here that the sheet now places by other words keeps the adjustment and says so (**Revert** takes the new placement). The window edits what the Unity project owns (the manifest, its kits' settings, its locks, which behaviors it builds, what a person adjusts in the scene) and nothing upstream: a sheet's fix is made in the sheet.

- **It stays current.** After a change in the scene, an undo or a new staging, the window assesses again by itself while an assessment is quick; on a large scene it says the scene changed and leaves Assess to you (*Assess as the Scene Changes* in the menu).
- **An assessment is the build's own dry run**, so what the table says and what Build then does cannot differ (the detail's *Build would* lists a row's changes).
- **A row's right-click menu leads with its fix**: **Build** for steps to build (those steps alone, with what they share), **Copy Fix** for a row that waits on a person. Then **Select … in Scene**, **Frame … in Scene**, the line's behaviors, **Place Again** for a part a kit placed by a search (an arrow, a viewpoint, a picture's camera: its placement and any move of it go, and the next build searches anew), **Lock '…'** or **Unlock '…'**, and **Copy … to Clipboard** (step IDs and object names).
- **Selection goes both ways**: double-click a line to select its parts in the scene; select an object in the scene and its row is selected here (*Options > Follow Scene Selection*).
- **Keys**, while the window has focus: Assess F5, Build F7, Build in a New Scene Shift+F7, Read the Sheet Again Ctrl+Shift+R. They are Unity Shortcut Manager bindings (Edit ▸ Shortcuts, under `unitytk/Manifest`; *Options ▸ Shortcuts…* opens it), so each is rebound where every editor key is, and each control's tooltip names its current key.
- **Build in a New Scene...** (the **⋮** menu) builds the manifest anew in an empty scene, keeping or discarding the adjustments. Unity's default camera and sun are left out: a kit makes the camera its rows need, the delivery brings its lighting, and a light of your own is yours to add. It is refused while a step is locked, since a new scene holds nothing of a locked step to leave as it is.

### Behaviors

An object has as many behaviors in a step as the sheet's rows give it (the keys are highlighted, pointed at and taken in one step), and the window works them as the Shot Manifest does:

- **Chips.** Each behavior is a chip in its state's color, saying its row as pythontk's chips do: its block, the take it plays (*Use A01_1*, *Play B06_2 after*: which clip a row sets off is on the row, never left to a tooltip), the children its settings make, then its Label and To (*Button 'Go' → next*, *Use A07 timed hold*, *Travel after next, ring*). A behavior with several rows on a line (a step's answers, its buttons) is one chip naming each row's key (*Answer '*' → C10A, '11' → C11*), its component listing the rows, each with its own tick, values and menu. A long label ends in an ellipsis; the tooltip has it whole, with every field the row gives. **Options ▸ Chip Labels** sets how much shows (Type Only, Short, Medium the default, Long, Full). Click a chip to open its component; right-click for its menu: its fix first, then **Turn Off for 'X'**, **Turn Off Everywhere**, **Properties…** of what it built, **Settings…** and **From the Sheet** (its choice, the step it goes to, its take, what is in hand).
- **Give one or take one away.** **+** at the end of a cell opens a checkbox list that stays open, and what you tick is one edit as it closes: for an object, what its node can build; for a step, the behaviors that name no object (going on, a choice). Its words are grouped under their headings (Placard, Interact, Hints, Scene), and its search field filters them (Enter ticks the first). **Add Object** on a step gives it a node the sheet does not (the one selected in the scene), then its first behavior. The sheet is not changed: the manifest keeps each difference as an edit, every build goes by it, the chip shows it (gray and struck, or edged in the edit color), Export lists it for the sheet's owner, and **Revert 'X'** or **Revert All Edits** goes back. Cells written here are edits the same way: a step's name (built as its page's heading), its description and Notes (never built), an object's node (its rows and their edits move to another).
- **Turn one off for the whole manifest**: **Behaviors** in the **⋮** menu or in Settings. A build leaves out every row of a behavior that is off. Which are off is the manifest's, shared with the project; in the Shot Manifest it is each person's setting, so two people could build one scene differently.
- **Set its values where they belong.** One chain: the kit's, the task's, every row's (Settings' **Behaviors**, **Every Row**), the row's, one object's. A component gives its object any of the behavior's settings (a button held to play, an arrow's color) and its row's fields (the take it plays, the step it goes to: what a behavior added here needs), each kept as an edit. Each value says its level; one set at the line's own level carries the edit color's bar, as Unity bars a prefab override, and its right-click menu reverts it to the level below or applies it up the chain. A row that names one object is one level with it; **Apply to Its Row** tells them apart where a row names several. A setting the behavior keeps for its row as a whole (a take's window and speed) is set for the row from any of its objects, and refused for one object alone unless that object is a row of its own (added here, or given a take of its own). A name that is no setting of the kit is never dropped silently: in the sheet's row it is left out with a note on the row; set here, it is refused. **Properties…** opens what the behavior built in one step (a highlight's color, an arrow's size, a take's speed), from its component or either menu.
- **Edit in Scene.** A spot a row placed (a tool's working spot on the part it works on, a place to stand) is moved in the Scene view. Its inspector (the chip's **Edit**, or the spot selected) has Unity's component-tool toggle, **Edit in Scene**, its position and rotation to type, and whether it was moved from where its build placed it (**Back to Placed**). While it is on, the spot's handle moves and turns it, each drag one undo step, and the scene stands as the row's step finds it: every take before it at its end, the row's own take scrubbed in a Scene view panel, the tool drawn at its spot. A step's page spot shows the page itself, at the size the user sees it; a picture's row offers its card's spot and its camera, the picture shown as either moves. A spot several steps work at (a screw taken out, then put back in) is one spot: the panel offers each of those steps to stand the scene at, and moving it moves it for them all. The move is an adjustment, kept across builds; the panel's **Revert** puts it back. Nothing posed is saved: the pose is Unity's animation preview, ended by Play, a script reload, a scene closing, an assessment or a build.

### What you change in the scene stays

Every build records what it gave each part it holds (the plain fields of its components: a number, a flag, a text, a choice, a color, a vector). A field that differs from that record is a person's adjustment (where a page comes up, how long a press is held, a page's wording): its row reads *adjusted here* at once, and the next build keeps it and builds over it, so no build undoes it, while a later change to the sheet or a setting still reaches the part underneath. A helper the build placed (an arrow, a viewpoint, a picture's camera) stays where a person moves it, kept relative to the part it is placed by, so it follows the part into a new delivery. **Revert** on a part's row gives back what the build gave it; **Revert All Edits** takes every adjustment with the edits. A field a behavior keeps as its object's setting (an arrow's size and color) is that setting instead, edited and reverted with the settings. **Build in a New Scene...** can carry the adjustments over.

![A viewpoint dragged a step back in the Scene view reads adjusted here; a highlight turned off for one object; Build keeps both](images/unity_manifest_adjust.gif)
*The viewpoint step IN_01 brings the user to (the delivery's own, which its row names), dragged a step back for a wider view: its row reads adjusted here. SCREW_4's highlight is turned off for it alone, Build keeps both, and Revert on the viewpoint's card puts it back where the delivery has it.*

A step whose rows changed since it was built (one turned off or taken away, a row the sheet dropped, a take renamed) is wired anew by the next build, so nothing of a row it no longer has stays live. What that row built is left in the scene, switched off; **Build in a New Scene...** leaves it out altogether.

## The Python half: `unitytk/sheets/`

| Part | Does |
|:---|:---|
| `SheetPlan` | The contract (version 6), naming no kit's data: what the plan was read from (the sheet's and the delivery's file names and digests, the clause templates' digest, and once staged its name and what the sheet was read with, each path as the project reaches it), and the steps in sheet order with their values (`voice`, `placard`, `hint`, `sound`, `to`) and their rows as actions (`behavior`, `chip`, `text`, `targets`, `clip`, `to`, `fields`, `settings`, `issues`, `upstream`, `warnings`). A kit's own data is its settings in the manifest, never the plan's. A row's `fields` are its clause template's groups (a sentence sheet) or its cells' values (`label`, `to`, `with`, `where`, `members`, `helpers`). `from_sheet(sheet, delivery)` reads one; `write` / `load`. Its C# reader is generated (`m3trik/scripts/sync_unity_contracts.py`); `SheetPlan.Field`, `FieldList` and `SetField` read and set values by name in C#. |
| `ReadingSpec` | How a template's sheet is read, as data in `sheets/readings/*.json` (`default.json`, with `<template>.json` over it): strictness, the name rules (`inline`, `suffixes`, `viewpoint`, `arrow`), a step ID's shape, which step values the plan carries, the Action cell's words, how a question's options are marked, the phrase matcher's vocabulary, and the format's column order. |
| `_CellReading` | A row of a sheet in the format ([build sheets](https://github.com/m3trik/pythontk/blob/main/docs/build_sheets.md#rows-a-step-then-what-happens-in-it): a step's own row, then a row per action: Action, Target, With, Clip, Members, Label, To, Settings), read as written: its word is its `behavior`, its Settings keep the sheet's names, its names are bound to nodes exactly, and its `chip` is pythontk's. Nothing here says what a word builds: that is the kit's block of its name ([the Tasks kit](tasks.md)). Each issue names its cell by the sheet's own header; a row's order carries no meaning. `tests/test_sheet_spec.py` holds every word the templates declare to the kit's block of its name, and every setting to what that block reads or to its list of named gaps. |
| `ClauseBook`, `ClauseSpec` | One row in, the behavior it is out: regex templates (`sheets/clauses/*.json`, and a project's own in `clauses/` beside its sheet), so a project's wording needs no code. Each template declares its `roles` (what the reading and the check do with its rows) and its `nodes` (the groups that name a node). A row no template reads stays in the plan as `unread`. |
| `DeliveryIndex` | The delivery's node paths, takes and object names (`DOOR_GRP`, `DOOR_LOC` and `DOOR_GEO` are the object `DOOR`), read from the FBX by pythontk's `FbxFile`: no DCC, no Unity. A cell's name is looked up exactly (`named`: a node's own name, the end of its path, or an alias; case ignored, the name as written winning, a differing spelling a warning); a sentence's name the tolerant way (`find`). |
| `NodeMatcher` | Which node a phrase names, in ordered tiers ("the door" in a step that highlights the red door is the red door; "the top latch" is `LATCH_UPPER`). A tie or a vaguer word is stated, never guessed; a one-letter typo is read past and stated; `aliases` name what no rule finds. |
| `SheetSync` | `sheet.sync`: the plan, the delivery's files and the files its steps name (a step's sound) staged into a Unity project, only what differs written. |

The sheet is read by the Shot Manifest's parser (`Mapping.resolve`), so one sheet builds the DCC's shots and the task alike; its format is pythontk's [build sheets](https://github.com/m3trik/pythontk/blob/main/docs/build_sheets.md) guide. A sheet in the format is read by its cells, as written: no phrase is matched and no name inferred, since each cell says what it is. [A sheet of sentences](https://github.com/m3trik/pythontk/blob/main/docs/build_sheets.md#a-sheet-of-sentences) is read by phrase:

- **A strict reading** (`strict: true`: `mapping="interactive"` or `"linear"`) reads row by row. A row's words bind only to the names it lists in Asset Names or writes inline, and a plural phrase binds every listed name carrying its head noun; a modifier that contradicts the matched name is an error; a destination must match the reading's viewpoint pattern, and `, facing <object>` turns the viewpoint toward that object. An animation row's take is its Animation Clip Names cell (or, alone in its step, the step's ID), checked against the delivery: its place, its name, the step the export records for it, and what its keys move. A `points` row uses the delivery's authored arrow for each target where it has one (the reading's `names.arrow` pattern), shown bobbing in place, else the kit makes one. Every issue names its cell and fix (`row 3 (Asset Names): <reason>: <fix>`); a warning, a row built anyway, is listed apart.
- **Any other sheet** is read tolerantly: a step's clip rows name their takes as the Shot Manifest names its shots (the step's ID for one, `<step>_<n>` for several), and the hand is followed as the sheet runs, so a `uses` row names what the hand holds.
- **No behavior is known by its name.** Every template, the built-in ones too, takes part by the `roles` it declares (`plural`, `shows`, `points`, `takes`, `uses`, `places`, `releases`, `destination`, `advances`, `continues`, `on_page`, `page`, `entry`, `entered`, `otherwise`, `questions`, `lists`, `ticks`), so a project's own template takes part fully: its behavior is an Action word, its `clip` says it plays a take, and its roles add it to the readings and the checks.

### The strict check

`SheetCheck.run(sheet, delivery=None)` (the operation `sheet.check`: `python -m pythontk ops run sheet.check sheet=<csv> [delivery=<fbx>] [takes=<csv>]`) checks a sheet at each hand-off, with neither Unity nor a DCC: alone before it goes to the artist, and with the exported FBX before delivery. Each item names its cell (step, row, column by the template's own header), its severity, the reason and a fix. Beyond the reading's own issues, it flags:

- a column no field takes;
- a jump back past a take (an error) or forward past one (a warning);
- what the templates' roles key: a `continues` row beside an `advances` one, an `on_page` row on an empty page, an `entered` row with no `entry` or no `otherwise` row, a question without exactly one marked option, a `questions` row with no question after it, a `lists` row with no items and no `ticks` rows after it, a tick no list holds;
- an animation row with no take (its cells give a step its shot in the Shot Manifest);
- an arrow (`<PART>_ARROW`) whose part the delivery lacks;
- a take that ends on the next take's first pose, so played alone it shows the next step's setup: the item names the row, the frame and where to cut.

A strict reading fails on an error; the `default` one reports and passes. Every reader takes the Interactive template where none is named. `SheetPlan.take_list(sheet)` is the take list the artist builds from (`write_takes` saves it as a CSV). Run the check where the sheet lives, never in a public CI run: client sheets stay out of public logs.

### What a sheet is read with

A sheet is read with its inputs (`SheetInputs`), which no file beside it holds: the manifest that builds it keeps them (Unity's Manifest asset, the DCC Shot Manifest's scene), and each operation takes them as its arguments. A template is a preset any sheet is read with, chosen by name.

| Input | Holds |
|:---|:---|
| `sheet`, `mapping` | The sheet (a CSV's path or its URL) and its template. |
| `deliveries` | The FBX, GLB or USD files the delivery is, read together as one. |
| `extras` | Files whose nodes join the delivery but whose takes no step plays (an older delivery's arrows, viewpoints, panel anchors). One dropped from the list leaves its manifest on the next build, its instance and staged copy with it. |
| `names` | The project's name rules over its reading's (`viewpoint`, `arrow` with its `part` group, `inline`, `suffixes`). |
| `aliases` | `{old name: new name}` for renamed nodes; a cycle is refused. |
| `options` | The template's options: `{"audio": "narrate"}` gives each step its recording, else its narration, from `recordings/` and `narration/` beside the sheet (a `pronounce.json` there says words as written). |
| `retired` | Step IDs no step carries again and no jump goes to. |
| `base` | Where the files the sheet names are read from (its recordings, its narration, the project's own clause templates in `clauses/`): by default the sheet's folder, or the current one for a URL's sheet. A project's clause templates are never a per-user folder, so the sheet reads the same on every machine; the manifest says its plan is stale when one changes. |

A path not full is read from the current folder (Unity's reader runs in the project's). With narration on, `python -m pythontk ops apply narration.render` speaks the sheet's lines (pythontk's [narration](https://github.com/m3trik/pythontk/blob/main/docs/narration.md)), and the strict check reports a voiced step with no sound yet. `SheetInputs.read({...}).plan()` reads the plan and `.check()` checks it; `sheet.check`, `sheet.convert` and `sheet.sync` take the same inputs by name. A tolerant reading stays tolerant under a project's name rules.

### A sheet written before the format

`SheetConverter.convert(sheet, delivery, out)` (the operation `sheet.convert`; it takes the sheet's other inputs by name, `options=` the old template's options) rewrites a sheet of sentences in the format (`to=`, the Interactive template by default) from what the tolerant reading bound. Each step gets its own row (a dotted ID respelled with a letter, `B03.5` to `B03A`, with every row that goes to it), then a row per action: its word, the nodes its words named in Target and With, its take in Clip and what the take moves beyond those in Members, a button's Label and To, and its settings (`trigger=hold`, `trigger=near`). Each row's old wording is kept in its Notes, which nothing reads. Rows the format does not need are folded away: a step that goes on by itself and a page's buttons need none, a ring shown then hidden is its teleport's `ring=` span, a picture hidden later its `until=`. A row no phrase reads keeps its words, takes no word, and is listed by step for a person, as is anything the old sheet does not say: no value is invented. `cells=False` writes the older sheet of sentences instead.

## The Unity half: `Features/Manifests/` and `Tools/Manifests/`

| Type | Does |
|:---|:---|
| `SheetPlan` | The plan file, read through its generated shape (`Read`, `Load`) at the one version this editor reads, or refused whole with what to do. |
| `Manifest` | The asset a sheet's build is kept by: what its sheet is read with (`sheet`, `mapping`, `options`, `sources`, `extraSources`, `names`, `renamed`, `retired`, `sheetFolder`), its plan, the delivery's model and extras, the scene, the locked steps, each kit's settings, the behaviors that are off (`off`), its differences from the sheet (`edits`), each object's own values (`tunes`), what the last build gave each part (`built`), what a person changed since (`adjusted`), and the helpers a person moved (`moved`). `ManifestsActions.Create(plan)` makes one beside a plan: the first file the plan was read against is its model, each other one an extra, and what the plan says its sheet was read with is its own. Its inspector edits what a person sets by hand; the rest changes through the actions alone. |
| `ManifestScene` | The delivery's instance in the scene, its takes, the files the plan names (`Asset<T>(path)`), and what a build's builders share (the plan, a kit's settings and state, `Hold`: what a row holds). |
| `IManifestBehavior`, `[ManifestBehavior]` | One builder per behavior, found by its attribute wherever it is compiled; its kit is the one compiled beside it. `Check` says what keeps a row from being built, `Apply` builds it through the features' own actions. The attribute says what the behavior does (`About`), which of its kit's settings are its own (`Settings`) and which of those its row's as a whole (`RowSettings`), which row fields a person may set (`Fields`), which name nodes (`NodeFields`) or takes (`TakeFields`, `clip` by default) for an assessment to find, how the window labels them (`FieldLabels`) and what its chip says (`ChipFields`, `Suffix`). |
| `IManifestKit` | What a kit builds around its rows: `Begin` before any row, `End` after, `Keep` and `Forget` for what a person adjusted, `Kept` and `Revert` for what it keeps itself (a moved helper), `PlaceAgain` to search anew for what it placed, `Settings` for its settings type. It takes part in a build of every plan that holds one of its rows, and of no other. |
| `ManifestsActions.Assess`, `Problems` | Each row with whether it can be built, what a build would change and what it holds; changes nothing. `Problems` says what keeps one row from being built, for a builder whose row depends on another's (a marker of a later teleport's viewpoint). |
| `ManifestsActions.Build` | The kits' shared parts, then each ready row through its builder, in plan order; the rest raised as issues. A kit makes what its rows need as part of the build (the Tasks kit: the twins its fades and highlights draw with), so nothing is run by hand after it. A dry run plans, a menu run is one undo step, a second build changes nothing; `only` builds the named steps, and a locked step is left as it is. |
| `ManifestsActions.Reset` | The manifest built anew in a new scene, then the kits' `[ManifestSceneSetup]` methods. |
| `ManifestsActions.SetOff`, `SetAssigned`, `Assignable`, `Effective` | A behavior off for the whole manifest; a behavior given to or taken from one object of a step; what an object can be given; the plan as the manifest builds it (the sheet's rows, less what is off, plus what was added). |
| `ManifestsActions.SetTune`, `SetRowField`, `SetCell`, `SetSetting`, `SetEveryRow` | An object's own values and row fields, a line's cells, a kit's setting for the task, a behavior's value for every row: each kept as an edit. |
| `ManifestsActions.Adjustments`, `RevertAdjustments`, `PlaceAgain` | What a person changed on built parts; each part as the build gave it again; a placed part searched for anew on the next build. |
| `ManifestsActions.Stale`, `SyncCommand`, `ReadAgain` | Whether what Settings reads the sheet with (against the inputs the plan records), the sheet, the project's clause templates or a delivery file changed since the plan was read, or what could not be told; the command that reads them again with what the manifest keeps; and `ReadAgain`, which runs it from the editor (a manifest with no plan yet takes the one it stages under its own name) (`python` found as a terminal finds it, a launcher's `python.bat` shim included) and reports the reader's outcome (done, staged in part, canceled, failed). |
| `ManifestStatus`, `ManifestAssessment` | The statuses with their severity, words and sentence; an assessment's steps, rows, build plan and summary. |
| `ManifestWindow`, `ManifestLines` (`Tools/Manifests/`) | The window, and what it shows as plain lines (a test, or an agent, reads the same lines). |

## Extending it

- **A sheet's own wording** for a known behavior: a clause template in the project's `clauses/` folder beside its sheet, no code; it wins over a built-in of its name.
- **A new behavior**: its template and a builder, `[ManifestBehavior("<name>", About = "<what a row of it does>")] class X : IManifestBehavior`, in a project's own editor assembly. A behavior describes itself, so the window names none: the builder says what it holds (`scene.Hold(part)`), listed under the behavior with Select and Edit; `Settings` names its own fields of its kit's settings, opened as the behavior's settings (`RowSettings` those its row has as a whole, read as `scene.Settings(step, "", row)`); `NodeFields` the row fields that name nodes (checked as its targets are; no other field is taken for a node); `FieldLabels` and `ChipFields` how the window shows them. A kit's own attribute derives from `ManifestBehaviorAttribute` to carry what its behaviors say about themselves (the Tasks kit's `[TaskBehavior("inspect", ActsOn = true)]`).
- **A kit**: an `IManifestKit` beside its behaviors, for what they share, and a `ScriptableObject` of its settings. A part it builds once that no row causes is marked `[ManifestSharedPart]` (a Task Settings card; with `Behavior`, the part that behavior builds once for its rows); it offers its spots to **Edit in Scene** through `IManifestAdjust`; and it sets up a new scene (a camera rig, the delivery's look) in a `[ManifestSceneSetup(typeof(MyKit))]` method, handed the run's context (with no kit named, the kit compiled beside it).
- **A word the sheet uses for a node**: `from_sheet(..., aliases={"the highlighted area": "LATCH"})`, or the manifest's **Renamed**.

## From code (agents)

```python
from unitytk.sheets import SheetSync
SheetSync.sync("sheets/door_service.csv", "path/to/UnityProject",  # the plan, the delivery and the sounds, staged
               deliveries=["exports/cabinet.fbx"], options={"audio": "narrate"})
```

```csharp
// unity.csharp.exec, in the editor the tooling keeps
var plan = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/door_service/door_service.plan.json");
var manifest = M3trik.Unitytk.Manifests.ManifestsActions.Create(plan);
var assessed = M3trik.Unitytk.Manifests.ManifestsActions.Assess(manifest);   // each row's Status, changes and parts
M3trik.Unitytk.Manifests.ManifestsActions.SetOff(manifest, new[] { "arrow" }, true);                 // no arrows in this project
M3trik.Unitytk.Manifests.ManifestsActions.SetAssigned(manifest, "A01", "CABINET|DOOR_GRP", "highlight", true);  // one more highlight
M3trik.Unitytk.Manifests.ManifestsActions.Build(manifest, new M3trik.Unitytk.Kernel.OpContext());
var adjusted = M3trik.Unitytk.Manifests.ManifestsActions.Adjustments(manifest);   // what a person changed on built parts: part, field, value, built
M3trik.Unitytk.Manifests.ManifestsActions.RevertAdjustments(manifest);                                  // each part as the build gave it again
```
