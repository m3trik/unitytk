# Extending the package: its anatomy

This page is for whoever adds to the package. The package is laid out the way the
workspace's code standard lays out every unit (`m3trik/docs/design/CODE_STANDARD.md`
section 0, "one holon at every scale"), in Unity's spelling.

**Parts, lowest first.** Each part is its own assembly, and a reference points down only.
The compiler enforces the order, and `check_layers.py` refuses a reference
that would make a peer compile.

| Part | Holds | May use | Assembly |
|:---|:---|:---|:---|
| `Core/` | Pure building blocks: JSON, the version-checked record reader, the run contract's types (`Outcome`, `Issue`, `Change`, `OpCall`, `OpRequest`, generated from pythontk), `RunRules`, the import-order table and the persisted-strings list | nothing | `M3trik.Unitytk.Core` (`noEngineReferences`, tested by `dotnet test`) |
| `Kernel/` | `OpContext`; the three operations (`unity.csharp.exec`, `unity.scene.view`, `unity.project.doctor`) and their batch and session servers; the provider registry (`[Provides]`, `Provided`); the import gate (`Imports.IsDelivery`: an FBX, a GLB and a USDZ are); the clock every take's follower reads (`TakeClock`, `TakePlayer`); the import log; the render-pipeline host and its stand-in (`PureRenderPipelineHost`) | Core | `M3trik.Unitytk.Kernel` (editor) and a runtime twin; doors such as `M3trik.Unitytk.Kernel.URP` |
| `Contracts/` | The interfaces features meet through (`IRecordSource`, `IModelMedia`, ...), each with its `Pure*` stand-in | Core, Kernel | `M3trik.Unitytk.Contracts` (and `.Editor`) |
| `Features/<Feature>/` | One capability: `Model/` (a host-free port, `noEngineReferences`), `Runtime/` (components), `Editor/` (its actions and importer), a door per outside package (`XRI/`, `URP/`), `Tests/` | Core, Kernel, Contracts; never a peer feature | `M3trik.Unitytk.<Feature>[.Model/.Editor/.<Door>]` |
| `Tools/<family>/` | Menus and windows over the features' actions; view state only (the Manifest window, the launchpad for [a scene a build sheet sets up](https://github.com/m3trik/unitytk/blob/main/docs/tools/manifest.md), is one) | anything below | an editor assembly referencing only the features it serves |
| `Kits/<Kit>/` | Recipes over several features' actions, and prefab kits: the one part that composes features ([a kit](https://github.com/m3trik/unitytk/blob/main/docs/design/kit.md); the Tasks kit holds the behaviors a [task's sheet rows](https://github.com/m3trik/unitytk/blob/main/docs/reference/tasks.md) read as, which the [manifest](https://github.com/m3trik/unitytk/blob/main/docs/tools/manifest.md) builds) | the features' public API | `M3trik.Unitytk.Kits.<Kit>.Editor` (and `.Tests`) |
| `Samples~/<Sample>/` | A feature's [sample](../../com.m3trik.unitytk/Documentation~/samples.md#samples): its delivery (generated) and its demo recipe | the feature's public API | `M3trik.Unitytk.Samples.<Sample>` (and `.Editor`), compiled where the sample is imported |

The foundation (Core, Kernel and Contracts) changes only with the maintainer's
approval. Agents build everything above it. Prototypes live in the owned
project's `Assets/Sandbox/` (`unity_project.build`), which nothing references; a
prototype graduates by being rebuilt in its home.

**An action** is how a feature does something to a project. It is one public static
method in the feature's editor assembly: plain values in, a plain result out, XML
comments, and an optional `OpContext ctx`. The method asks `ctx` before each change:
`ctx == null || ctx.ShouldChange(obj, what)` before a scene edit, `ShouldCreate`
and `ShouldDelete` before an object is made or removed, and `ShouldWrite(path, what)`
before a file is written. In a dry run each ask lists the change and returns false.
A menu item calls the action in one line through `OpContext.RunMenu(title, ctx => ...)`,
which gives one undo group, a progress bar with Cancel, and the issues in the
Console. An agent finds the action with `api.search` and calls it from code run by
`unity.csharp.exec`. Nothing declares an action: only the kernel declares operations
(`[Operation]` is internal to it). A feature's editor code never calls `Undo.*`,
a progress bar or `Debug.Log` directly; it goes through `OpContext` and the kernel's
import log, and the kernel-bypass check holds that.

**A need** is an action parameter of a contract type that defaults to its provider:
`if (records == null) records = Provided.One<IRecordSource>();`. A provider marks
itself `[Provides(typeof(IRecordSource))]`. A test passes a stand-in, and every
other caller passes nothing.

**A door** is the only assembly that may reference an outside package. It is
`autoReferenced: false` and compiles only when its package is present
(`versionDefines` plus `defineConstraints`), so an upgrade of that package lands
in the door alone.

The package's **surface** is every name a project will depend on, not only the
public types. Until a project uses unitytk only the GUIDs are held; from then on,
each of these grows by addition:

- each script's **GUID** (its committed `.meta`);
- the **serialized field names** a saved scene or prefab holds (rename one only
  with `[FormerlySerializedAs]`);
- the public C# API, which `api.search` reads and `check_api_surface.py` reports
  per release;
- the menu paths (Tools ▸ unitytk ...);
- the persisted strings (the `data_export` node, the `_Media` folder suffix, the
  `unitytk.extracted-by:` mark, the `Library/unitytk/` memo).

**A generated record type** (`<Shape>.g.cs`, beside the code that reads the
record) is one half of a `partial class`. It holds the record's declared shape,
with one nested class per declared object under `<Shape>.Shape` and a field per
key, read off the parsed JSON tree and refusing a value that fails the shape. It
also holds `CurrentVersion`, the declared version, the one the record is read at.
The hand-written half keeps the reader's policy: what a value means once read (a
null where the shape allows one, a unit, a placement). Every reader reads its
record the same way, `UnitytkRecords.Read(key, json, <Shape>.CurrentVersion,
<Shape>.Shape.Payload.Read, ...)`; no importer parses a record or spells a version
of its own. Never edit a `.g.cs`: change the declaration in pythontk and re-run
`m3trik/scripts/sync_scene_records.py` (`sync_operation_contract.py` for the run
contract's types).

**The type toolbox**, in C#:

| Need | C# |
|:---|:---|
| value object | a `readonly struct` |
| vocabulary | an `enum` (generated, where it names channels) |
| JSON payload shape | a class with public fields, generated from the declaration (not `JsonUtility`, which cannot say null) |
| structural contract | an `interface`, with its `Pure*` stand-in |
| distinct ids | a `readonly struct` wrapping the int |
| variants | an abstract class plus a registry |
| identity in saved data | the GUID in the `.meta`; `[FormerlySerializedAs]` on a renamed field |

**A new file** ships with a committed `.meta` that carries a GUID of its own: Unity
mints one for a file without it in each project that imports the package (an
immutable package's file gets none at all), so a reference to it would differ
from project to project. **A new part** names its prior art: what it weighed, and why each was or
was not adopted, goes under `Prior art:` in its main type's `<remarks>`.

## Links

- [The foundation](foundation.md), [a feature](feature.md), [a contract](contract.md), [a door](door.md),
  [a tool](tool.md) and [a kit](kit.md): each kind of part in half a page.
- [The package's README](../../com.m3trik.unitytk/README.md): what it is, and its manual.
