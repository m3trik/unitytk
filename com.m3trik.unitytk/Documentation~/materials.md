# Materials

A delivery states its materials in its `materials` record as **literal glTF 2.0**
(the [channel table](import_contract.md) has its shape):
any glTF reader reads it, and the Khronos glTF Validator checks it as it stands.
On import, `MaterialsImporter` finds each record material by name among the model's
materials (Unity's import writes a namespaced `ns:Mat` as `ns_Mat`; `MaterialRecord.Find`
joins either spelling) and writes it through the kernel's **one material writer**
(`MaterialWriter`, grown from the render-pipeline host): the pipeline's own Lit, by
a small declared table of each pipeline's property and keyword names (`LitTable`:
Built-in `Standard` and `Unlit/*`, URP `Lit` and `Unlit`, HDRP `HDRP/Lit` and
`HDRP/Unlit`). No custom shader and no property block touch the material, so SRP
batching, Unity's inspectors and every pipeline tool keep working.

| glTF | Unity, through the pipeline's own Lit |
|---|---|
| `baseColorFactor`, `baseColorTexture` | the base color (linear, stored sRGB-encoded) and base map; its alpha the opacity |
| `metallicRoughnessTexture` (roughness G, metal B), `occlusionTexture` (R), the factors | one **mask** in Unity's layout, R metal, G occlusion, B 1, A smoothness, the factors baked in: Standard's and URP Lit's metallic map and occlusion map, HDRP Lit's mask map. Repacked at import into a texture the import owns (a sub-asset of the model, rebuilt with it), which depends on its source images |
| `normalTexture` (+ `scale`) | the normal map (imported as one on its first import) and its strength |
| `emissiveFactor` x `KHR_materials_emissive_strength` | the HDR emission color, above 1 kept (linear where the shader flags it `[HDR]`, as URP Lit's is, which Unity shows as stored), and the emission map |
| `alphaMode` OPAQUE / MASK / BLEND, `alphaCutoff` | opaque; cut out at the cutoff; blended through the host's blend switch (Built-in Fade, URP Transparent) |
| `doubleSided` | both faces (URP `_Cull`, HDRP `_DoubleSidedEnable`); Built-in's Standard draws front faces alone, said |
| `KHR_materials_unlit` | the pipeline's Unlit (Built-in's four `Unlit/*`; theirs take no tint over a map, said) |
| `KHR_texture_transform` | the maps' tiling and offset, turned from glTF's UV space (origin top left) into Unity's; one transform per material (the base color map's) |

An image the record names is found by file name in the model's media folders,
after the one extraction its first import asks for; one still missing reads as
absent (a color or emission its factor alone, a flat normal, no occlusion, metal
and roughness dielectric and matte) and is warned. A material the record names that
the model has none of is warned. A v1 record is refused with its fix (re-export). A
pipeline no unitytk host serves (HDRP, until its door registers one) keeps Unity's
own import, said once per session. Samplers (wrap, filter) are the texture
importer's settings in Unity, not the material's: they are not read.

**Actions on any material** (`MaterialsActions`, each with an optional `OpContext`:
a dry run, one undo step, issues), for a Unity user with no DCC as much as for a
delivery:

- `Apply(material, gltf, name, imageFolder)` -- write a glTF material (a `.gltf`
  file's JSON, its defaults filled, or a `materials` record) onto a material of the
  project's own; its mask is written beside it as a PNG.
- `PackMetallicSmoothness(material, metallicRoughness, occlusion)` -- pack glTF's
  layout into Unity's mask, written beside the image, and bind it.
- `FixTextureRoles(material, fullSize = null)` -- import each bound texture in its slot's role
  (normal map, linear data, sRGB color); with full size (`fullSize`, left out: the project's
  setting, Project Settings > unitytk > Materials), one still at the project's default cap (its
  default texture import preset's, else Unity's 2048) at its own size.

A delivery's maps keep the project's import cap, as every texture does, unless the project
asks for them at their own size: **Project Settings ▸ unitytk ▸ Materials ▸ Full Size**
(`MaterialsSettings.fullSize`, saved with the project), which each map's first import reads.
- `Reapply(modelPath)` -- write a model's record onto the project materials its
  import is remapped to (extracted materials).

Prior art: glTFast's material generators and UnityGLTF's importer map the same glTF
model per pipeline, but onto shader graphs of their own, which a Unity user would
not recognize and the effects writer would have to learn; glTFast stays an opt-in
door for reading GLB files, not built. The [Materials sample](samples.md#samples) shows each
row.

## Links

- [The package's README](../README.md): what it is, and every page of its manual.
