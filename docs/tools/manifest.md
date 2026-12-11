# Manifest

![Build: the delivery placed, lit by its own lightmaps, every row built; then a behavior's settings changed for one part from its chip](../images/unity_manifest_build.gif)

Build a Unity scene from a build sheet and the delivery its steps act on, and keep the scene in line as either
changes: a line per step, each object's behaviors as chips. Open it from `Tools > unitytk > Manifest`; a manifest is
an asset (`Create > unitytk > Manifest`), and the window's **?** gives its steps. [Watch the whole demo](../images/unity_manifest.mp4):
a sheet and the FBX Maya's Scene Exporter wrote from it, staged into a new project, assessed, built, adjusted, read
again after the sheet changed, and played.

## What sets it apart

- **Each row is a behavior a kit builds.** A row's word (`use`, `point`, `travel`) is built by the builder a kit
  registers under that word, out of plain Unity components a developer then tunes. The [Tasks kit](../reference/tasks.md)
  is the first set; a project registers its own beside it, and the manifest names none.
- **An update is one click.** Where the sheet, what it is read with or the delivery changed since the plan was read,
  Build offers to read it again first, and only what differs is staged and rebuilt.
- **What a person changes stays.** Each build records what it gave each part. A field changed since, or a placed
  helper moved, is an adjustment every later build keeps and builds over, while a later change to the sheet still
  reaches the part underneath; **Revert** puts it back.
- **Edits never touch the sheet.** A behavior turned off, given or taken away, a cell rewritten, a value set for a row
  or one object: the manifest keeps each as an edit, every build goes by it, and **Export** lists it for the sheet's
  owner.
- **It says whose fix each problem is.** A row that waits on a person (a name the delivery lacks, a missing take, a
  row the sheet's reader could not read) is never counted by Build, and **Export** collects these rows as Markdown
  for whoever owns the sheet or the delivery.

## How it behaves

- **It builds what its sheet outlines, and nothing else.** Each row's behavior on the delivery's nodes, the helpers a
  row places, and the kit's own parts (the Tasks kit: the user's rig where the scene has none, the placard, the
  voice) are its. The delivery's content (models, materials, takes, bakes), the scene around the build (lights,
  cameras, post-processing) and the project's settings are someone else's, and the window says nothing of them.
- **The manifest keeps what its sheet is read with**: the sheet (a CSV's path or its URL), its template, the
  template's options and the delivery's files (FBX, GLB or USD), as a scene keeps its own data. No file beside the
  sheet holds them, so a template stays a preset any sheet is read with.
- **Reading the sheet needs Python.** **Read the Sheet Again** runs the sheet reader (`sheet.sync`), which stages the
  plan, the delivery's files and each step's sound beside the manifest, writing only what differs. It refuses a folder
  outside `Assets`, two delivery files of one name and a sound outside the sheet's folder. Where Python cannot run,
  the window says why; **⋮ > Copy the Read Command** gives the command for a terminal.
- **A task is its manifest**, however its inputs change. Its plan is staged under one name, which names the objects
  its build makes (`Task (<name>)`). A sheet renamed or replaced, or a delivery exported under a new name, is pointed
  at and read again: the next Build swaps the placed delivery node by node (Unity's Replace Prefab Asset), so what the
  build and a person put on its nodes stays.
- **Assess is Build's dry run**, so the table and Build cannot disagree. It runs again by itself after a change in the
  scene while it is quick, and every cell's tooltip says why a row stands where it does.
- **Build** works in the manifest's own scene: it places the delivery, lit by the lightmaps baked where it was made,
  builds every ready row in plan order, and saves. A second build changes nothing, and a locked step is left as it is.
  A step whose rows changed is wired anew; what a dropped row built stays in the scene, switched off. **Build in a
  New Scene** (**⋮**) builds it afresh, with or without the adjustments.
- **A value has one chain**: the kit's, the task's, every row's, the row's, one object's. Each value says its level,
  and its right-click menu reverts it to the level below or applies it up the chain.
- **Edit in Scene.** A spot a row placed (a viewpoint, a tool's working spot, a picture's card) is moved in the Scene
  view with the scene posed as its step finds it, the row's own take scrubbed in a panel. The move is an adjustment.
- **A row's status** is a `ManifestStatus` word: built, not built, to update or locked; six that wait on a person (a
  name that is no node, a name several nodes answer to, a missing take, a sheet issue, an incomplete row, an unknown
  behavior); warned; off; *in the delivery*, a look keyed into the takes where the delivery was made, so it is built
  once; and the two edits, added and adjusted, which keep their check and are edged in the edit color.

![The viewpoint dragged a step back reads adjusted here; a highlight turned off for one object; Build keeps both](../images/unity_manifest_adjust.gif)

To try it with no sheet of your own: `Tools > unitytk > Samples > Task Demo` makes the Tasks sample's manifest and
leaves its scene built.

## Scripting

```python
from unitytk.sheets import SheetSync
SheetSync.sync("sheets/door_service.csv", "path/to/UnityProject",  # the plan, the delivery and the sounds, staged
               deliveries=["exports/cabinet.fbx"], options={"audio": "narrate"})
```

```csharp
// unity.csharp.exec, in the editor the tooling keeps
var plan = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/door_service/door_service.plan.json");
var manifest = M3trik.Unitytk.Manifests.ManifestsActions.Create(plan);
var assessed = M3trik.Unitytk.Manifests.ManifestsActions.Assess(manifest);   // each row's status, changes and parts
M3trik.Unitytk.Manifests.ManifestsActions.SetOff(manifest, new[] { "point" }, true);  // no arrows in this project
M3trik.Unitytk.Manifests.ManifestsActions.Build(manifest, new M3trik.Unitytk.Kernel.OpContext());
```

`api.describe` reads every action (`ManifestsActions.SetAssigned`, `Adjustments`, `RevertAdjustments`, `ReadAgain`...).

## Links

- [Build sheets](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/build_sheets.md): the format, its
  templates, their words and the strict check.
- [The Tasks kit](../reference/tasks.md): what each word builds.
- [The manifest's design](../design/manifest.md): its two halves, the plan between them, and how a kit extends it.
- [Shot Manifest](https://github.com/m3trik/tentacle/blob/main/docs/tools/shot_manifest.md): the DCC's tool for the
  same sheet, whose layout and words this window shares.
