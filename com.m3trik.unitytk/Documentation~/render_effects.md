# Render effects

Three components, in `M3trik.Unitytk.RenderEffects`, each keyed in the Animation window on its own field
or filled by a delivery's `render_effects` record (the [RenderEffects sample](samples.md#samples) carries every channel):

| Component | On | Field a clip keys | What it does |
|:---|:---|:---|:---|
| **Fade** | a subtree root | `alpha` (0..1) | The opacity of every renderer under it, multiplied by every Fade above (a `CanvasGroup`'s nesting). At 1 the materials are as authored: opaque, sorted with the opaque pass, writing depth, casting shadows. Below 1 each renderer wears its material's blended twin; at 0 it is hidden. |
| **Highlight** | a subtree root | `intensity` (0..1) | A glow from `colorDim` (at 0) to `color` (at 1) added to each material's uniform emission. Over a mapped emission the map is set aside while the intensity is above 0 and is back at rest. `pulse` swings the glow on its own within the intensity. |
| **Emission Track** | any object, naming a `material` | `weight` (0..1) | The material's emission, `color` x `strength` x `weight`, its map kept, on every renderer in scope wearing it (the nearest Animator's hierarchy). Each material a delivery's record animates the emission of arrives with a track. One with named `states` (an indicator light's off, green, amber...) is drawn a glow card while lit, at each renderer wearing its material: a soft disc in the emission's color, never under 8 px across, for every camera (`IndicatorGlow`), so a few-millimeter lens reads from where a person stands, with bloom off. |

A visibility is the node's own active state, stepped: one curve hides the whole subtree, lights and colliders
included.

**The player.** A `RenderEffectsPlayer` on the model's root holds the delivery's curves, each a clip, a target, a
channel and an `AnimationCurve` the inspector shows, and sets each value from the clips that play now, mixed as the
Animator mixes their motion. It writes a value only as it changes, so what a script sets (a `FadeTo`,
`EmissionTrack.SetState`) stands until the take moves it, and a value no playing clip states is as it was before
one did.

**The writer.** The outermost enabled Fade or Highlight writes every renderer under it; a nested one holds
its value. A renderer wears a twin of its material only while an effect over it is active: one twin per
material and state, shared by every renderer the root covers (a 2,000-renderer building with 20 materials
wears 20), instanced from a template made in the editor, so a player build keeps the shader variants it
draws with. At rest every renderer is back on its shared material. No property block, no shader of its own:
batching is kept. `Apply()` puts the values on screen now, for a script that cannot wait for the frame's end.

**Edit Mode.** Outside play mode an effect shows only when asked: an inspector edit, `Apply()` (from a script
or an agent), or a clip previewed in the Animation window or a Timeline, during which every effect in the open
scenes shows the values it samples. One editor-side keeper holds what each shows and gives the renderers
their materials back (and shows what it hid) when the effect is removed, disabled or deactivated, its
inspector closes or the preview stops, and before a scene is saved or closed, a prefab is written (dragged
into the Project window, or an instance's overrides applied), scripts reload or play mode starts: a preview
never reaches a saved scene or prefab. An effect in a prefab or model asset shows nothing (open the
prefab, or place it in a scene).

**The import** reads the record (never a node's attributes), adds the components and the player, and makes the
twins into the model, with the table its effects reference (`MaterialTwins`). It changes no clip. A file whose one
top-level node holds the carrier has that node folded into the model's root by Unity's import (the root takes the
file's name), so the channels the record names on it are left out, said in the import log. A delivery with the
carrier at the top level beside its nodes is never folded. Each target joins its node by its name, else the one node
whose name after its namespace it is; a tie is left out and said.

**Actions** (`RenderEffectsActions`, each with a dry run and one undo step): `KeyFade` and `KeyPulse` key a
fade or a pulse on a clip of the project's own, adding the component (a target in a prefab asset is refused:
key it in Prefab Mode or on an instance); `PrepareMaterials` makes the twins of a
hierarchy's effects into an asset and gives it to them (a manifest's build runs it for the effects it makes;
by hand, **Tools ▸ unitytk ▸ Render Effects ▸ Prepare Materials**, on the selection; the inspector offers it
where twins are missing).

**Pipelines.** Built-in and URP, through their hosts' blend switches and their rows of the kernel's table
(`LitTable`). A GLB's or a USDZ's model keeps the materials its importer made: two more rows name their slots
(glTF's own, as glTFast's shaders spell them, and UsdPreviewSurface's, as Unity's USD importer's does), so it
fades, glows and emits as an FBX's does. HDRP's row names its emission slots, so a twin there sets an emissive map aside and writes
its emission color; its blend switch belongs to an HDRP host, which the package does not ship, so in an HDRP
project no twin is made: an effect shows only as hidden at 0, said once at import.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
