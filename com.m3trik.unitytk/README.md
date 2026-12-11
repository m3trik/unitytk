# unitytk — Unity import automation for DCC deliveries

C# components that automatically wire up **render effects** (fades, highlights, visibility and animated emission), **animation audio** (sounds played in time with the clips), **per-shot metadata**, **externally-baked lightmaps**, **ground shadow planes**, **grabbable articulated rigs**, and **materials** (stated as literal glTF 2.0, written onto the render pipeline's own Lit) when you import a delivery into Unity: an FBX, its media embedded in it, and the records on its `data_export` carrier. unitytk reads the delivery alone, whichever tool wrote it. Zero configuration required. All but the LODs is read from a **GLB** or a **USDZ** too, whichever importer makes its model ([Importing a delivery](Documentation~/importing.md#a-glb-or-a-usdz)).

Ships as one UPM package (`com.m3trik.unitytk`), installed by one line in a project's `Packages/manifest.json` (this version's git URL, `https://github.com/m3trik/unitytk.git?path=/com.m3trik.unitytk#v<version>`, or a checkout's folder, `file:`; `UnityHost.install` writes it) — visible in Unity's **Package Manager**, with all actions under **Tools ▸ unitytk**. Uninstall = remove that line (or remove the package in the Package Manager).

---

## The manual

- [The import contract](Documentation~/import_contract.md)
- [Setup](Documentation~/setup.md)
- [Importing a delivery](Documentation~/importing.md)
- [Samples](Documentation~/samples.md)
- [What These Files Do](Documentation~/what_these_files_do.md)
- [Render effects](Documentation~/render_effects.md)
- [Materials](Documentation~/materials.md)
- [Articulated rigs](Documentation~/articulated_rigs.md)
- [Extending the package: its anatomy](Documentation~/extending.md)
- [Troubleshooting](Documentation~/troubleshooting.md)

## License

The C# in this folder is **MIT**, unlike the rest of unitytk (LGPL-3.0-or-later): it installs into Unity projects and compiles into player builds, and the LGPL's relink requirement cannot be met in an IL2CPP build (Quest, iOS, WebGL), so a shipped app carries no LGPL obligation.

```text
MIT License

Copyright (c) 2026 m3trik@live.com

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
