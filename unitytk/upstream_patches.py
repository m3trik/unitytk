# !/usr/bin/python
# coding=utf-8
"""Defects in Unity that unitytk works around, each with the probe that retires it.

ONE home per package (the rule in pythontk's AGENTS.md): every entry is a
:class:`pythontk.UpstreamPatch`, and ``tests/test_upstream_patches.py`` sweeps them,
so the editor that fixes one upstream fails that test and names the entry to delete.

Each defect is in Unity's own code, so no entry replaces anything
(:meth:`~pythontk.UpstreamPatch.applied` is a no-op): its reason names the C# of ours
that works around the defect, which names the entry back, and its probe runs plain
Unity C#, none of ours in it, in an editor the tooling starts (:class:`~unitytk.UnityHost`,
the owned URP project). Nothing here runs at import.
"""

import re
from pathlib import Path

import pythontk as ptk

from unitytk.project_builder import ProjectBuilder
from unitytk.unity_host import UnityHost

__all__ = ["FIRST_DRAWING"]


def _editor_version() -> str:
    """The editor a probe runs in, the newest installed (``"6000.3.10"``)."""
    return re.match(r"[\d.]+", ProjectBuilder.newest_editor())[0]


#: Unity: the editor a probe runs in, and the oldest unitytk supports. A raised floor
#: makes the sweep name what goes with the editors it drops.
UNITY = {"version": _editor_version, "oldest": ".".join(map(str, ProjectBuilder.FLOOR))}


def _in_an_editor(code: str):
    """What the C# *code* returns, run in an editor of the tooling's own.

    Raises:
        FileNotFoundError: No supported editor is installed.
        RuntimeError: The code did not run to its end.
    """
    ProjectBuilder.newest_editor()  # none here: said as such, before a run is set up
    catalog = ptk.OperationCatalog.load(
        Path(__file__).with_name("editor_operations.json"),
        hosts={"unity": UnityHost.operation_host()},
    )
    try:
        out = catalog.run("unity.csharp.exec", {"code": code}, apply=True)
    finally:
        catalog.close()
    if out.status != "done":
        raise RuntimeError(f"the probe did not run in Unity: {out.error}")
    return out.result["value"]


FIRST_DRAWING = ptk.UpstreamPatch(
    name="URP: the first drawing with a newly compiled shader gives every object one material's values",
    target="unitytk:UnityHost.operation_host",
    reason=(
        "The first time URP draws with a lit shader the editor has just compiled, every "
        "object using it gets the values of ONE of their materials: four quads of four "
        "colors come out all green. The next drawing is right, and so is a built player "
        "(measured on 6000.3.10 with Simple Lit and Lit, through the SRP Batcher). An "
        "image of a scene is what an agent judges it by, so SceneCapture.View "
        "(Kernel/Editor/SceneCapture.cs) draws twice and keeps the second. When the "
        "oldest editor draws right the first time, delete its first host.Render and "
        "this entry; the test of it (SceneCaptureTests, Kernel/URP/Tests) stays."
    ),
    tracker="https://issuetracker.unity3d.com",
    **UNITY,
)


@FIRST_DRAWING.detects
def _first_drawing_mixes_materials() -> bool:
    """Four quads of four colors, drawn twice with URP's Simple Lit under a name no
    editor has compiled: the second drawing is the control."""
    first, second, right = _in_an_editor(_FOUR_QUADS)
    if second != right:
        raise RuntimeError(f"the second drawing is wrong too ({second}): the probe cannot tell")
    return first != right


#: Returns the channels each quad shows in the first and the second drawing, and those
#: of its own material. Everything it makes is gone when it returns.
_FOUR_QUADS = """
const string lit = "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLit.shader";
if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null) throw new Exception("the project does not draw with URP");
string text = System.IO.File.ReadAllText(System.IO.Path.GetFullPath(lit));
string named = text.Replace("Shader \\"Universal Render Pipeline/Simple Lit\\"", "Shader \\"Hidden/Probe/" + Guid.NewGuid().ToString("N") + "\\"");
if (named == text) throw new Exception("Simple Lit is not where the probe reads it");
var made = new List<UnityEngine.Object>();
var active = RenderTexture.active;
try
{
    var shader = ShaderUtil.CreateShaderAsset(named, false);
    made.Add(shader);
    var eye = new GameObject("PROBE_EYE").AddComponent<Camera>();
    made.Add(eye.gameObject);
    eye.enabled = false;
    eye.orthographic = true;
    eye.orthographicSize = 1f;
    eye.transform.position = new Vector3(0f, -5000f, -6f);  // far from what the open scene holds
    var colors = new[] { Color.red, Color.green, Color.blue, Color.white };
    for (int i = 0; i < colors.Length; i++)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        made.Add(quad);
        quad.transform.position = new Vector3(i - 1.5f, -5000f, 0f);
        var material = new Material(shader);
        made.Add(material);
        material.SetColor("_BaseColor", Color.black);
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", colors[i]);
        quad.GetComponent<Renderer>().sharedMaterial = material;
    }
    var target = new RenderTexture(80, 40, 24, RenderTextureFormat.ARGB32);
    made.Add(target);
    var image = new Texture2D(80, 40, TextureFormat.RGB24, false);
    made.Add(image);
    eye.targetTexture = target;
    Func<Color, string> channels = c => (c.r > 0.5f ? "r" : "-") + (c.g > 0.5f ? "g" : "-") + (c.b > 0.5f ? "b" : "-");
    Func<string> draw = () =>
    {
        eye.Render();
        RenderTexture.active = target;
        image.ReadPixels(new Rect(0, 0, 80, 40), 0, 0);
        image.Apply();
        return string.Join(" ", colors.Select((_, i) => channels(image.GetPixel(10 + 20 * i, 20))));
    };
    string first = draw(), second = draw();
    return new[] { first, second, string.Join(" ", colors.Select(channels)) };
}
finally
{
    RenderTexture.active = active;
    made.Reverse();
    foreach (var thing in made) UnityEngine.Object.DestroyImmediate(thing);
}
"""
