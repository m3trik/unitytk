# The import contract

Every producer stamps its data as string attributes on one shared, hidden
carrier node named **`data_export`**; those attributes ride into the FBX as **user
properties** and land on the `data_export` GameObject of the imported prefab. Each
controller here is an `AssetPostprocessor` that reads its channel via
`OnPostprocessGameObjectWithUserProperties`, the property named exactly as the channel. The `materials` record
is the exception: Unity hands the properties over only after it has made the materials, so that record is read
off the binary FBX itself in `OnPreprocessModel`. A delivery states every record on one carrier. An older one of an assembly carries one `NS:data_export` per referenced module (or a grouped module's own `data_export` under its group) beside the scene's own. The scene's own carrier, the root-level `data_export`, is read; a module's or a numbered copy's (`data_export1`, `data_export.001`) is read only for a channel the scene's lacks, the GLB pipeline's rule, so both deliverables read one record. Any other node carrying a property of a channel's name (an artist's custom attribute) is no carrier:

| Channel (user property) | What it holds | Consumer |
|---|---|---|
| [`animation`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#animation) | Per shot, what its clip cannot hold: its description and metadata. A clip is the file's take for the shot, one take per shot | `ShotList` |
| [`lightmaps`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#lightmaps) | Each baked object's map, read through its second UV set, and its rect in it; the probe. The probe's `environment` and `highlights` extensions are not read here (see [Lightmaps](what_these_files_do.md#lightmaps)) | `LightmapsImporter`, `LightmapSet` |
| [`rendering`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#rendering) | The lighting the file was approved under. Read here: `renderer` (the look) and, for a lightmapped file, `environment.source` and `probeIntensity`, `keyLight.disabledWhen` (its Lightmap Set) and `lightmappedMaterials.envMapIntensity` and `reflectionNormalization`; the rest is the web viewer's | `LooksImporter`, `SceneLook`; `LightmapsImporter`, `LightmapSet` |
| [`audio`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#audio) | Per clip, each sound it plays and when; the SHA-256 of each audio file the FBX embeds | `AnimationAudioImporter`, `AnimationAudioPlayer` |
| [`materials`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#materials) | Literal glTF 2.0 materials, each named for the FBX material it describes, each image by the name the FBX embeds it under | `MaterialsImporter` (on import, see [Materials](materials.md#materials)) |
| [`render_effects`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#render_effects) | Each take's animation of a node (`visibility`, `opacity`, `highlight`) or a material (`emission`, `tint_r`, `tint_g`, `tint_b`), and each track's and material's settings | `RenderEffectsImporter` (see [Render effects](render_effects.md#render-effects)): `RenderEffectsPlayer`, `Fade`, `Highlight`, `EmissionTrack` |
| [`shadows`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#shadows) | Each plane's nodes, its horizon map, canvas and fade. A plane's `silhouette` extension is not read here: Unity plays the horizon map | `ShadowPlaneImporter`, `ShadowPlane` |
| [`articulation`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#articulation) | Each rig's joints, their pivots and limits, and what grabs them | `ArticulatedRig`, `ArticulatedJoint` |
| [`lods`](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/deliverable_format.md#lods) | Each LOD group's level nodes and one screen-relative switch height per level (Unity's `screenRelativeTransitionHeight`) | `LodsImporter` |

Each importer reads its record under the key above, declared once in `UnitytkRecords` (`Core/UnitytkRecords.cs`), through the record's typed reader (`<Shape>.g.cs`), generated from pythontk's declaration: unitytk reads the current version only. A record of any other version, or one that fails its declared shape (a required key left out, a null where none is allowed, a value of another type or outside its choices), is refused whole, with a warning that says to re-export the file from a current exporter or, for a newer version, to update the package.

The records are declared once, in pythontk's `SceneRecords`, and published as JSON
Schema with a version per record (each channel above links its keys and version): the readers here are generated from it, and any
producer that writes a delivery to it delivers to unitytk. Every value is in glTF's
frame (meters, +Y up, quaternions), and whatever a reader would otherwise convert,
guess or match arrives fixed at the source (literal glTF materials, lightmaps on the
second UV set, one take per shot, times in seconds). What only one reader uses is a
declared, optional extension the others ignore.

> **Important:** the records ship only when the export includes the carrier. An FBX
> written without `data_export` carries no records, and a reimport of such an FBX
> removes the components an earlier import added, as stale.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
