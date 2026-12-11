# Importing a delivery

1. Drop your FBX file into any folder under `Assets/`.
2. Nothing else to place: the FBX carries its maps, lightmaps and audio inside it, and the importers extract them beside it (see [where embedded media land](setup.md#where-embedded-media-land)).
3. Unity reimports automatically. When it finishes:
   - The nodes the **render_effects** record animates get a `Fade` or a `Highlight`, each animated material an `EmissionTrack`, and the **prefab root** a `RenderEffectsPlayer` holding every curve — they fade, glow and switch on and off as a clip plays (see [Render effects](render_effects.md#render-effects)).
   - A model whose **audio** record cues sounds gets an `AnimationAudioPlayer` on its root, holding each clip's cues: each starts as its clip reaches it and stops at its stop.

Both players follow whatever plays the model's clips: its Animator's controller, a Timeline, a legacy
Animation, or a Playables graph that says what it plays (`ITakeSource`). They keep time through a seek, a loop, a
cross-fade and a paused or slowed state, in a built player too, and in Edit Mode while the Animation window or a
Timeline previews a clip (the effects, with the sounds silent).

## A GLB or a USDZ

unitytk imports neither format: a project's own importer does (glTFast, Unity's USD importer, any other), and
unitytk never replaces it. What the file says beyond the format's own content is on the same `data_export` node, and
no importer gives other code a hook into the model it makes, so one action gives the **placed** model the rest:

1. Place the model in a scene or a prefab.
2. Select it, then **Tools ▸ unitytk ▸ Deliveries ▸ Attach Records** (`PlacedRecords.Attach`; a manifest's build runs
   it by itself). Its sounds and lightmaps are extracted beside the file; its root gets the same two players, its shots,
   its Lightmap Set with the reflection probe, and its look; its nodes and materials get their components, its shadow
   planes and articulated rigs among them. Run it again
   after the file is exported again; a second run changes nothing.

The import says so in the Console for a file that carries such records. Without it the model is what its importer
made of it: its meshes, materials and clips, all of them the format's own.

| What | An FBX | A GLB or a USDZ |
|:---|:---|:---|
| `animation`, `audio`, `render_effects`, `lightmaps`, `rendering`, `shadows`, `articulation` | On the model at import | On the placed model, by Attach Records |
| Materials, lights, cameras | Written by unitytk from the records | The format's own content, as its importer reads it; a surface a map lights stays on that importer's shader, so URP's Baked Lit rule ([Lightmaps](what_these_files_do.md#lightmaps)) is the FBX's alone |
| `lods` | On the model at import | Not read |
| A clip per shot | One per take | A GLB's: one per animation. A USD is one timeline, so its import cuts one clip per shot into `<file>_usdz Shots.asset` beside it, each kept in place when the file is imported again or moved |

**A GLB for Unity holds PNG textures.** glTFast imports a GLB whose textures are WebP as nothing at all. With the KTX
package it reads KTX2, but Unity itself decodes neither, so a GLB's lightmaps are read from PNG alone: Attach Records
names the ones it could not read.

**A USD stands half a turn around.** Unity's FBX import and glTFast mirror X; Unity's USD importer mirrors Z (as its FBX
import does with Bake Axis Conversion on), so the same model faces the other way. Everything here that places or aims by
a part's own axes follows the import (`Imports.Turned`, `Imports.Facing`), as it is when the part is built. What is
yours, such as a scene's directional light, stands where you put it and lights the model's other side.

## How to verify it worked

1. Drag the FBX from the Project window into your Scene.
2. Select the prefab root and its children — check the Inspector for:
   - **Fade** / **Highlight** components (on the nodes that fade or glow)
   - **Render Effects Player** and **Animation Audio Player** components on the root (where the file's takes animate effects, or cue sounds): each lists what it plays, by clip
3. Press **Play** — opacity fades and the clips' sounds should play automatically.

## Retroactive Fix (Already-Imported FBX)

If the FBX was imported *before* these scripts existed in the project:

1. Select the FBX in the Project window and right-click → **Reimport**: every
   channel's importer runs again. Do the same for every model, whichever importer is
   its own, after switching the project's render pipeline or its color space: a
   material is written for the ones it was imported under.

An instance of a model plays its sounds through the player its import put on
the model's root; an object of your own whose clips cue sounds gets one with
`AnimationAudioActions.AddPlayer` (or Add Component ▸ Audio ▸ Animation Audio Player). A sound that
plays for as long as something keeps it switched on is a **Sound Cue**
(`AnimationAudioActions.AddSoundCue`): it plays each time it is switched on and stops as it is
switched off, flat and once by default; its spatial blend and looping are its own, and with **Set Source**
cleared it plays its AudioSource as that is set up.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
