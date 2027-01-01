# The foundation: Core, Kernel, Contracts

**Belongs:** what every part builds on, in five folders.

`Core/`, engine-free building blocks, tested by `dotnet test` in `tests/core_dotnet`:

- JSON, the record reader (`UnitytkRecords`), the run contract's generated types, `RunRules`, `ImportOrder`, `PersistedStrings` and `ProviderRule`.
- `DeliveryFile`: the one reader of a delivery's carrier and embedded files in each format (a binary FBX, a GLB, a USDZ).
- `RecordIds`: the one lookup of what a record points at, by the id each object carries in its file, held to pythontk's by its golden cases.
- `RecordNames`: how what no file points at by an id finds its node: a sheet's word, and a delivery's own objects in a model another importer made (`DeliveryFile.Objects`).
- `GltfFrame`: glTF's frame as Unity's import lands a delivery (the axis its importer mirrors, the UV origin, a record's lengths at the import's scale).

`Kernel/Editor/`:

- `OpContext`, with its edits (`OpContextEdits`: `Create` an object, `GetOrAdd` a component, `Edit` what is there; each asks before it acts, `Create` only where it is given what to say, else its caller has asked), the one plan key a part's action asks by (`OpContextEdits.Key`) and `PlannedObject`, what an action is handed for an object a dry run only planned. A plan names a change by its object's path and knows the object and its scene, so two of one path are planned apart: hand an ask the object, or the `PlannedObject`, never its path.
- The three operations and their servers, and the provider registry.
- `Imports`, the import gate: a delivery's frame (`Imports.Frame`), which way its parts face (`Imports.Turned`) and the one name of what is made beside it (`Imports.Beside`). Beside it, `ImportLog`.
- `SceneRoots`: a scene's top-level objects by name.
- `OpenScenes`: what stands in the open scenes. It refuses an object handed to an action that is in none (a prefab asset's), and gives every component of a kind there, never an editor preview's.
- `MediaFiles`: a record's file found in a model's media.
- `PersistentCalls`: the one reader of an event's saved calls (what each calls and passes, and whether a call is wired already).
- `AssetFolders`: the folders an action writes into.
- `SaveSuspension`: the one hook around a write of a scene or a prefab. Before the write, each `ISaveSuspended` in the open scenes, and each editor keeper added, gives back what the file would save of it; after, each one asked takes it again, the last first. One that throws is said, and the rest are still asked.
- `FrameOverlay`: what an editor preview changes on a scene's objects, there only while a camera draws them. A preview makes one from the two things it does (put on, take off), tells it of each of its inspectors (`Open`, `Close`) and sets it `Active` while it shows something with none open. Whoever puts it on takes it off before anything else can run, so between frames every object is its own and nothing a preview shows can be saved, copied, undone or built. `Keep` holds where an object it moves stands and puts it back; `AsDrawn` reads the objects with every one on, as a camera would draw them; its `order` puts what moves objects on before what reads where they stand. `Cover` has a renderer it moves or hides drawn as it puts it (a skin in a scriptable pipeline, any renderer under URP's GPU Resident Drawer). A click finds an object where it is drawn: the internal `ScenePicking` answers the one hook Unity asks before its own pick, `HandleUtility.pickClosestGameObjectDelegate`, which is internal and read by name there alone, and makes the pick through `AsDrawn`. Where that finds nothing, and in a Unity without the hook, a click finds the object where its scene holds it, as a marquee selection does, and `FrameOverlayTests` fails there. In Play Mode none is put on, nor for a reflection probe's camera (a bake keeps its picture), and while none is active nothing runs.
- `VectorIcons` and `VectorIcon`: the editor's icon set, the ecosystem's shared SVGs, copied into `Kernel/Editor/Icons/` by `sync_unity_icons.py` and never edited by hand.

`Kernel/Runtime/`:

- `TakeClock`: the clock of the takes a model plays, each clip with its time and weight, whatever plays it. `ITakeSource` is a graph that says what it plays; `TakePlayer` follows them, previewed in Edit Mode by `TakePreview`.
- `IRenderPipelineHost`: the render-pipeline host, with the registry its doors fill and a display transform's `DisplayOptions`.
- `CameraDrawing`: the one subscriber to Unity's per-camera render callbacks, a door's listeners too. It gives each camera a render draws before the first of them starts, then each starting and ending its drawing, whichever pipeline raises which; `Listeners` counts who listens.
- `MaterialWriter`: the one material writer, grown from the host. It writes a glTF material (`LitSurface`) onto the pipeline's own Lit through the declared table `LitTable`, one row per pipeline; `MaskMap` is the mask repack.
- The scene helpers several parts ask: what is seen of a part (`SceneBounds`, and its renderers for a component that asks every frame), the viewer's eyes (`Viewer`), what a panel before them hides (`PanelCover`), the scene's switched-on component of a kind and the freeing of what a component made (`SceneObjects`) and what a component that edits a scene it must not save implements (`ISaveSuspended`).

`Contracts/`, the interfaces features meet through ([contract](contract.md)), each with its `Pure*` stand-in beside it:

- At runtime: how a player of steps acts on a step's parts (`IStepActor`, `PureStepActor`) and where a scene's commands go (`ICommandSurface`, `PureCommandSurface`).
- In `Contracts/Editor/`: a delivery's records and media (`IRecordSource` and `IModelMedia`, with theirs), the clips that play each of its takes (`ModelTakes`, with those cut from a file of one timeline, `ShotClips`) and what a placed model is given where its importer gives it none (`IPlacedRecord`, `PlacedRecords`).
- The readers of the records two features read: `AnimationRecord` (with `TakeSpan`), `MaterialRecord` and `RenderingRecord`, in the namespace `M3trik.Unitytk.Contracts`, as every new type there is.

`Kernel/URP/`, the foundation's one door: URP's host (`UniversalRenderPipelineHost`), registered as it loads where URP is installed.

**Does not:** name a feature, a client or a project.

**Changing it:** stop and ask: the maintainer approves every foundation change. A helper earns a place here on its second use by two parts. A new public name is published (`check_api_surface.py` reports it); a persisted string goes in `PersistedStrings`.

**Checked by:** `dotnet test`; the kernel's Edit Mode tests (`Kernel/Tests`); the live kernel tests (`test_unity_kernel_live`); `check_layers.py` (Core references nothing, the kernel only Core).

## Links

- [A contract](contract.md), [a door](door.md), [a feature](feature.md), [a tool](tool.md), [a kit](kit.md): the parts on it.
- [Where code goes](../../com.m3trik.unitytk/AGENTS.md): the package's rules, a table per question.
