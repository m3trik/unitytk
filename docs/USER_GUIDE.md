# unitytk user guide

Installing unitytk, a GLB or a USDZ, the samples, and driving Unity from Python.

## Quick start

In Unity's Package Manager, **+ ▸ Install package from git URL**:

```
https://github.com/m3trik/unitytk.git?path=/com.m3trik.unitytk
```

Add a release's tag (`#v<version>`) to the URL to pin it. Unity 6.3 and later, Built-in or URP, no package dependencies.

To see a build, import the Tasks sample (**Package Manager ▸ unitytk ▸ Samples**) and run **Tools ▸ unitytk ▸ Samples ▸ Task Demo**. A sheet of your own starts at **Create ▸ unitytk ▸ Manifest**; reading it needs `pip install unitytk`.

## A GLB or a USDZ

unitytk imports neither format: the project's own importer does (glTFast, Unity's USD importer), and unitytk never replaces it. Place the model in a scene, select it, then **Tools ▸ unitytk ▸ Deliveries ▸ Attach Records**: its root gets what an FBX gets on import (its players, shots, lightmaps, look, shadow planes and rigs), and its sounds and lightmaps are extracted beside the file. Run it again after the file is exported again; a second run changes nothing. A manifest's Build runs it by itself.

A GLB for Unity holds PNG textures: glTFast imports a GLB whose textures are WebP as nothing at all.

## The samples

The Tasks kit and several features each ship a sample: a small delivery to try it on. Import one from **Window ▸ Package Manager ▸ unitytk ▸ Samples ▸ Import**, then **Tools ▸ unitytk ▸ Samples ▸ \<name\> Demo** builds its scene and opens it.

## Driving Unity from Python

Every operation runs in a Unity editor the tooling starts, in the version the project names, and never in one someone has open on it:

```bash
python -m pythontk ops apply unity.csharp.exec "code=return Application.unityVersion;" --scene C:/path/to/UnityProject
```

With no `--scene`, the call runs in a project the tooling makes and owns. A project that does not install this unitytk is refused, with `unity_project.install` as the fix.

A build sheet is checked against its delivery before any scene exists, then staged into a project for the Manifest window to build:

```bash
python -m pythontk ops run sheet.check sheet=cabinet.csv delivery=cabinet.fbx
python -m pythontk ops apply sheet.sync sheet=cabinet.csv project=C:/path/to/UnityProject "deliveries=[\"cabinet.fbx\"]"
```

`python -m pythontk ops list` shows the rest; `ops describe <id>` reads one.

## Links

- **[Front page](https://github.com/m3trik/unitytk/blob/main/docs/README.md)**: what unitytk is, its parts, and the agent setup.
- **[The Unity package](https://github.com/m3trik/unitytk/blob/main/com.m3trik.unitytk/README.md)**: the import contract and each feature in full.
- **[The Manifest](https://github.com/m3trik/unitytk/blob/main/docs/tools/manifest.md)** and **[the Tasks kit](https://github.com/m3trik/unitytk/blob/main/docs/reference/tasks.md)**: a build sheet into a playable task.
