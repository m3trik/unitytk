# Setup

1. Install the package with Unity's Package Manager: **Window ▸ Package Manager ▸
   + ▸ Install package from git URL**, then

   ```
   https://github.com/m3trik/unitytk.git?path=/com.m3trik.unitytk#v<version>
   ```

   That adds one line to the project's `Packages/manifest.json`, naming a version;
   Unity downloads that version into the project's read-only `Library/PackageCache/`,
   and `packages-lock.json` pins it. Updating is changing the tag, when the project's
   owner chooses. From a checkout, a `file:` line names the folder instead
   (`"com.m3trik.unitytk": "file:C:/path/to/unitytk/com.m3trik.unitytk"`), which
   `python -m pythontk ops apply unity_project.install project=<project>` writes.

   Every file and folder ships with its `.meta`, so each script carries the same
   **fixed GUID** in every project: a prefab or scene carried from one project to
   another keeps its scripts.

2. Audio needs no placing: a delivery embeds each sound's file in the FBX under its name, with its SHA-256 in the record, and the importer extracts it beside the FBX (reimporting that FBX once). A same-named library clip already in the project (MP3/WAV: beside the FBX, an `Audio/` subfolder, `Assets/Audio/`) is used instead only when it is the same file -- its bytes hash alike; another model's extraction is never taken, nor a `door.wav` that only shares the name. An FBX that embeds no audio still binds a same-named library clip by name.

That's it — drop FBX files anywhere under `Assets/` as usual. There is nothing
to configure: every FBX, GLB and USDZ is read as a delivery (the kernel's one gate,
`Imports.IsDelivery`), each feature acting on the record it reads, and the Lights feature reading
each point and spot light at the scale the file's unit lands at ([What These Files Do](what_these_files_do.md#what-these-files-do)).

## What an import never changes

The importers **never touch a model's import settings up front**: channel
detection works with Unity's default settings. No clip is ever changed: the sounds and effects a
take carries are played by components on the model's root, from the clip that
plays. Render effects never edit a material: a renderer wears its
material's twin while an effect over it is active, and its own material again
at rest.
The materials are a carrier channel too, read off the FBX itself (it arrives
before any other, ahead of the material descriptions): a model whose
`data_export` carries a `materials` record has each material it names written
from its glTF material (see [Materials](materials.md#materials)), and the images those
materials name are extracted beside it (one reimport). A model without one, and
a material the record does not name, keep Unity's own import, untouched.

## Where embedded media land

An FBX's embedded files -- its maps, its
reflection probe and the probe's highlight copies, its shadow maps, its
audio -- are extracted beside it, or, when its folder holds another FBX, into
a folder of its own beside it, `<model>_Media/` (`CarrierImport.MediaFolder`).
Records name their files by file name, and two deliverables can name
different files alike -- a standard and a moody bake of one room both embed
`Room_Lightmap.exr` -- so in one folder the second bound the first's.
Every lookup reads the model's own folder first; a model that comes to share
its folder moves its media there on its next import, and the copies it left
beside it can be deleted. Audio is matched by content: the record carries
each embedded clip's SHA-256, and a same-named clip is reused only when its
bytes hash alike and nothing will rewrite or take it away -- a library's,
never another model's extraction (that model's re-export overwrites it in
place, or its `<model>_Media/` goes), nor an unmarked file lying beside
another FBX (an older release's extraction, which may be deleted) -- else the
model's own is extracted. With no digest, the model's own copy binds first,
then a same-named clip in its own folder, then one elsewhere by name.

An extraction never writes over a file the model did not extract. Unity
extracts every file an FBX embeds -- a material's own maps too, which no
record names -- in place, keeping the GUID of a file already there, so a
library's `wood.png` or another model's `door.wav` beside a lone model would
take its bytes for everything bound to it. So a lone model's media land first
in `<model>_Media/`, are imported there, and the exact names that landed
decide: when one names a file beside the model that it did not extract, they
stay in `<model>_Media/` (as do its later extractions); else each moves beside
it -- a new file marked its own, one it extracted before given the new bytes
in place, GUID and settings kept. A file a model extracted beside itself is
marked in its importer's `userData` (`unitytk.extracted-by:<model GUID>`, in
the `.meta`, so every checkout agrees). A file extracted before 2026-10-31
carries no mark, so it is not the model's own: the model's next extraction
goes into `<model>_Media/`, and the old copy beside it can be deleted -- no
other model binds an unmarked file lying beside an FBX.

One texture convention gets sensible **defaults on first import only** — the
shadow horizon map (`*_horizon`: linear, alpha kept as data, no
mips, clamp, point, NPOT size kept, uncompressed, RGBA32 on Standalone and
Android — the shader bit-tests its texels). These apply when the file has no
`.meta` yet; afterwards the settings
are yours, and a reimport will never revert an Inspector change you made.
Textures are matched purely by that filename suffix, so rename a texture if you
want it left alone entirely.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
