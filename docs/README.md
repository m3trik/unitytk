[![License: LGPL v3+](https://img.shields.io/badge/License-LGPL%20v3%2B-blue.svg)](https://github.com/m3trik/unitytk/blob/main/COPYING.LESSER)
[![PyPI](https://img.shields.io/pypi/v/unitytk.svg)](https://pypi.org/project/unitytk/)
[![Python](https://img.shields.io/badge/Python-3.9+-blue.svg)](https://www.python.org/downloads/)
[![Unity](https://img.shields.io/badge/Unity-6.3+-orange.svg)](https://unity.com/releases/editor/archive)
[![Tests](https://img.shields.io/badge/Tests-146%20passed-brightgreen.svg)](../tests/)
![Platform](https://img.shields.io/badge/Platform-Windows%2C%20Linux-lightgrey.svg)

# unitytk

**A modular behavior system for Unity that sets up imported assets from a build sheet: one click builds a playable scene, and every part of it stays editable.**

A [build sheet](https://github.com/m3trik/pythontk/blob/main/docs/reference/formats/build_sheets.md) is a spreadsheet of what a scene does: a row per step, then a row for each thing that happens in it (grab a tool, use it on a part). The [Manifest](https://github.com/m3trik/unitytk/blob/main/docs/tools/manifest.md) window builds each row as a behavior on a model exported from [Maya](https://github.com/m3trik/mayatk) or [Blender](https://github.com/m3trik/blendertk), out of plain Unity components a developer then tunes. The [Tasks kit](https://github.com/m3trik/unitytk/blob/main/docs/reference/tasks.md) is the first set of behaviors; a project registers its own.

## What's in it

| Part | What it holds |
|---|---|
| `Features/Manifests/`, `Tools/` | The [Manifest](https://github.com/m3trik/unitytk/blob/main/docs/tools/manifest.md): a sheet's plan, each row's status, settings and kept adjustments; its window; menus that author lightmaps, shadows and rigs with no DCC |
| `Kits/Tasks/` | The [Tasks kit](https://github.com/m3trik/unitytk/blob/main/docs/reference/tasks.md): a builder per word of the sheet |
| `Features/`, a task's parts | Steps, the hand and tools, targets, clip players, the panel, picture-in-picture, viewpoints, arrows and rings, placement |
| `Features/`, on import | [Lightmaps](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/Documentation~/what_these_files_do.md#lightmaps), shadow planes, [materials](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/Documentation~/materials.md), [render effects](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/Documentation~/render_effects.md), animation audio, shots, [articulated rigs](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/Documentation~/articulated_rigs.md) posed by hand within their joint limits, LODs, lights, the approved tone mapping, the metadata carrier |
| `Kernel/`, `Core/`, `Contracts/` | Under every feature: dry runs and undo, the render-pipeline hosts, the generated readers, the Python bridge |
| `unitytk`, `unitytk.sheets` (Python) | `UnityHost`, project install and build, the C# compile check; sheet check, convert and sync |

## Install

<!-- embed:docs/USER_GUIDE.md#quick-start -->
<!-- Embedded from docs/USER_GUIDE.md#quick-start by m3trik/scripts/sync_doc_blocks.py: edit it there, never here. -->
In Unity's Package Manager, **+ ▸ Install package from git URL**:

```
https://github.com/m3trik/unitytk.git?path=/com.m3trik.unitytk
```

Add a release's tag (`#v<version>`) to the URL to pin it. Unity 6.3 and later, Built-in or URP, no package dependencies.

To see a build, import the Tasks sample (**Package Manager ▸ unitytk ▸ Samples**) and run **Tools ▸ unitytk ▸ Samples ▸ Task Demo**. A sheet of your own starts at **Create ▸ unitytk ▸ Manifest**; reading it needs `pip install unitytk`.
<!-- /embed -->

## For scripts and agents

`UnityHost` runs C# in a Unity editor the tooling starts and owns, never one someone has open. Over MCP an agent runs the whole loop: `sheet_check` names a sheet's problems by cell and fix, `sheet_sync` stages it, `unity_csharp_exec` calls Assess and Build, and `unity_scene_view` shows the result.

```bash
pip install "pythontk[mcp]" unitytk
claude mcp add ops -- python -m pythontk ops mcp
claude mcp add ops-apply -- python -m pythontk ops mcp --apply
```

Other clients: the [agent setup](https://github.com/m3trik/m3trik/blob/main/docs/design/AGENT_INSTRUCTIONS.md#elsewhere).

## Links

- **[User guide](https://github.com/m3trik/unitytk/blob/main/docs/USER_GUIDE.md)**: the quick start, a GLB or a USDZ, the samples, driving Unity from Python.
- **[The Unity package](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/README.md)**: each import feature in full, and extending it.
- **[Tool examples](https://github.com/m3trik/m3trik/blob/main/docs/TOOL_DEMOS.md)**: one build sheet followed from Maya to the built Unity scene.
- **[Contributing](https://github.com/m3trik/unitytk/blob/main/AGENTS.md)**, the **[changelog](https://github.com/m3trik/unitytk/blob/main/CHANGELOG.md)** and the **[issues](https://github.com/m3trik/unitytk/issues)**.

<!-- diagram:ecosystem/unitytk -->
<!-- Generated by m3trik/scripts/generate_readme_diagrams.py from the workspace's declarations: change those and re-run it, never this block. -->
<p align="center">
<a href="https://github.com/m3trik/m3trik#readme"><picture><source media="(prefers-color-scheme: dark)" srcset="https://raw.githubusercontent.com/m3trik/m3trik/main/docs/diagrams/ecosystem-unitytk-dark.svg"><source media="(prefers-color-scheme: light)" srcset="https://raw.githubusercontent.com/m3trik/m3trik/main/docs/diagrams/ecosystem-unitytk-light.svg"><img alt="unitytk (highlighted) in the ecosystem: uitk requires pythontk; unitytk requires pythontk; mayatk requires uitk; blendertk requires uitk; tentacle requires uitk; extapps requires uitk; tentacle installs mayatk as its [maya] extra; tentacle installs blendertk as its [blender] extra; tentacle opens extapps by name (its [apps] extra) and never imports it; mayatk and blendertk share a mirrored API. tentacle and extapps are products, which nothing imports." src="https://raw.githubusercontent.com/m3trik/m3trik/main/docs/diagrams/ecosystem-unitytk-light.svg" width="781"></picture></a>
</p>
<!-- /diagram:ecosystem/unitytk -->

## License

LGPL-3.0 or later: see [COPYING.LESSER](https://github.com/m3trik/unitytk/blob/main/COPYING.LESSER) and [COPYING](https://github.com/m3trik/unitytk/blob/main/COPYING). The Unity package's C# ([`com.m3trik.unitytk/`](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/LICENSE.md)) is MIT, so it can ship inside Unity player builds.
