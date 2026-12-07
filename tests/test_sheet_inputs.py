# !/usr/bin/python
# coding=utf-8
"""Tests for ``unitytk.sheets.SheetInputs``: what a sheet is read with (its template, its delivery's files,
the delivery's own name patterns, renamed nodes and retired step IDs: values its scene keeps, no file), the
delivery its files make together, and the plan and check it reads."""

import hashlib
import json
import os
import struct
from pathlib import Path
import sys

try:
    from .base_test import UnityTkTestCase
except ImportError:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from base_test import UnityTkTestCase

from test_sheet_plan import write_delivery

from unitytk.sheets import SheetInputs, DeliveryIndex, SheetCheck, SheetPlan

SHEET = """Step,Step Contents,Asset Names,Animation Clip Names
A01,"User is teleported to USER_POS_1, facing the door","USER_POS_1
DOOR",
A02,Selecting the old door triggers Door Animation,OLD_DOOR,
A03,Selecting 'Back' triggers step A05,,
"""


def write_glb(path, nodes, animations=(), records=None, carried=None, released=None):
    """A GLB of *nodes* (``[(name, [child indices])]``) and named *animations*, no binary chunk; *records*
    (``{key: record}``) ride a ``data_export`` node at the scene's root, each its JSON text, as a delivered GLB
    carries them; *carried* (``{key: record}``) a ``data_export`` carrier's user properties as JSON text, as
    FBX2glTF transcribes them before the conversion carries them; *released* (``{key: record}``) the root
    extras, where a file written before 2026-12-05 holds them."""
    gltf = {
        "asset": {"version": "2.0"},
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": n, **({"children": c} if c else {})} for n, c in nodes],
        "animations": [{"name": a, "channels": [], "samplers": []} for a in animations],
    }
    if records:
        gltf["nodes"].append({"name": "data_export", "extras": {k: json.dumps(v) for k, v in records.items()}})
        gltf["scenes"][0]["nodes"].append(len(gltf["nodes"]) - 1)
    if released:
        gltf["extras"] = dict(released)
    if carried:
        props = {k: {"type": "eFbxString", "value": json.dumps(v)} for k, v in carried.items()}
        gltf["nodes"].append({"name": "data_export", "extras": {"fromFBX": {"userProperties": props}}})
        gltf["scenes"][0]["nodes"].append(len(gltf["nodes"]) - 1)
    body = json.dumps(gltf).encode("utf-8")
    body += b" " * (-len(body) % 4)
    with open(path, "wb") as fh:
        fh.write(
            struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(body))
            + struct.pack("<I4s", len(body), b"JSON")
            + body
        )
    return path


def write_moving_glb(path):
    """A cabinet as a converter's GLB holds it, under its ``RootNode``: a ``DOOR`` and a ``LAMP`` with a mesh each,
    the takes ``A02`` (20 frames of 30: the door holds shut, then jumps open on its last frame; the lamp is hidden from
    the middle, by ``KHR_node_visibility`` and the stepped scale beside it) and ``A03`` (the door swings on from
    open)."""
    accessors, views, blob = [], [], b""

    def accessor(rows, kind, component=5126):
        nonlocal blob
        flat = [c for r in rows for c in (r if isinstance(r, tuple) else (r,))]
        view = struct.pack("<%d%s" % (len(flat), "f" if component == 5126 else "B"), *flat)
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(view)})
        blob += view + b"\0" * (-len(view) % 4)
        entry = {"bufferView": len(views) - 1, "componentType": component, "count": len(rows), "type": kind}
        if kind != "VEC4":
            columns = list(zip(*[r if isinstance(r, tuple) else (r,) for r in rows]))
            entry.update(min=[min(c) for c in columns], max=[max(c) for c in columns])
        accessors.append(entry)
        return len(accessors) - 1

    triangle = accessor([(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0)], "VEC3")
    mesh = lambda material: {"primitives": [{"attributes": {"POSITION": triangle}, "material": material}]}  # noqa: E731

    def clip(name, frames, door, shown=None):
        times = accessor([i / 30.0 for i in range(frames + 1)], "SCALAR")
        samplers = [{"input": times, "output": accessor([door(i) for i in range(frames + 1)], "VEC3")}]
        channels = [{"sampler": 0, "target": {"node": 2, "path": "translation"}}]
        if shown:
            on = accessor([0.0, 10 / 30.0], "SCALAR")
            pointer = {"KHR_animation_pointer": {"pointer": "/nodes/3/extensions/KHR_node_visibility/visible"}}
            samplers += [
                {"input": on, "output": accessor([(1.0,) * 3, (0.0,) * 3], "VEC3"), "interpolation": "STEP"},
                {"input": on, "output": accessor([1, 0], "SCALAR", 5121), "interpolation": "STEP"},
            ]
            channels += [
                {"sampler": 1, "target": {"node": 3, "path": "scale"}},
                {"sampler": 2, "target": {"path": "pointer", "extensions": pointer}},
            ]
        return {"name": name, "samplers": samplers, "channels": channels}

    gltf = {
        "asset": {"version": "2.0"},
        "extensionsUsed": ["KHR_node_visibility", "KHR_animation_pointer"],
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [
            {"name": "RootNode", "children": [1]},
            {"name": "CABINET", "children": [2, 3]},
            {"name": "DOOR", "mesh": 0},
            {"name": "LAMP", "mesh": 1, "extensions": {"KHR_node_visibility": {"visible": True}}},
        ],
        "materials": [{"name": "steel"}, {"name": "glass"}],
        "meshes": [mesh(0), mesh(1)],
        "animations": [
            clip("A02", 20, lambda i: (0.5 if i == 20 else 0.0, 0.0, 0.0), shown=True),
            clip("A03", 10, lambda i: (0.5 + i * 0.05, 0.0, 0.0)),
        ],
        "accessors": accessors,
        "bufferViews": views,
    }
    gltf["buffers"] = [{"byteLength": len(blob)}]
    body = json.dumps(gltf).encode("utf-8")
    body += b" " * (-len(body) % 4)
    with open(path, "wb") as fh:
        fh.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(body) + 8 + len(blob)))
        fh.write(struct.pack("<I4s", len(body), b"JSON") + body + struct.pack("<I4s", len(blob), b"BIN\0") + blob)
    return path


class DeliveryFormatsTestCase(UnityTkTestCase):
    """A sheet is planned and checked against any of a delivery's three files alike: their nodes by the same paths,
    what each take moves, what each part wears, and the takes that end on the next one's setup. A GLB stated its nodes
    and takes alone, and a USD was read as an FBX and refused. Added: 2026-12-06"""

    def _facts(self, index):
        return (
            [p for p in index.paths],
            list(index.takes),
            {t: sorted(p) for t, p in index.moved.items()},
            {p: list(m) for p, m in index.worn.items()},
            [(j["take"], j["next"], j["target"], j["shown"]) for j in index.jumps],
            index.issues,
        )

    FACTS = (
        ["CABINET", "CABINET|DOOR", "CABINET|LAMP"],
        ["A02", "A03"],
        {"A02": ["CABINET|DOOR", "CABINET|LAMP"], "A03": ["CABINET|DOOR"]},
        {"CABINET|DOOR": ["steel"], "CABINET|LAMP": ["glass"]},
        [("A02", "A03", "DOOR", 0)],
        (),
    )

    def test_a_glb_states_what_its_takes_move_and_where_they_end(self):
        glb = write_moving_glb(os.path.join(self.create_temp_dir(), "d.glb"))
        self.assertEqual(self._facts(DeliveryIndex.from_file(glb)), self.FACTS)

    def test_animations_of_one_name_move_what_each_moves(self):
        """glTF lets two share a name; the last one's nodes stood for both. Added: 2026-12-06"""
        import pythontk as ptk

        glb = write_moving_glb(os.path.join(self.create_temp_dir(), "d.glb"))
        with ptk.MeshConvert.open_glb(glb) as edit:
            for animation in edit.gltf["animations"]:
                animation["name"] = "A02"
            edit.dirty = True
        self.assertEqual(DeliveryIndex.from_file(glb).moved, {"A02": ("CABINET|DOOR", "CABINET|LAMP")})

    def test_an_fbx_of_it_states_the_same(self):
        import pythontk as ptk

        glb = write_moving_glb(os.path.join(self.create_temp_dir(), "d.glb"))
        fbx = ptk.MeshConvert.gltf_to_fbx(glb, records=True, manifest=False)
        self.assertEqual(self._facts(DeliveryIndex.from_file(fbx)), self.FACTS)

    def test_a_usd_states_what_its_glb_does(self):
        try:
            from pxr import Usd  # noqa: F401
        except ImportError:
            self.skipTest("usd-core is not installed")
        usd = os.path.join(self.create_temp_dir(), "d.usda")
        mesh = (
            "int[] faceVertexCounts = [3]\nint[] faceVertexIndices = [0, 1, 2]\n"
            "point3f[] points = [(0, 0, 0), (1, 0, 0), (0, 1, 0)]\n"
        )
        keys = ", ".join(f"{i}: ({50 if i >= 20 else 0}, 0, 0)" for i in range(21))
        keys += ", " + ", ".join(f"{30 + i}: ({50 + i * 5}, 0, 0)" for i in range(11))
        shots = [{"clip": "A02", "start": 0.0, "end": 20 / 30.0}, {"clip": "A03", "start": 1.0, "end": 40 / 30.0}]
        record = json.dumps(json.dumps({"version": 3, "fps": 30.0, "shots": shots}))
        with open(usd, "w", encoding="utf-8") as fh:
            fh.write(
                "#usda 1.0\n(\n  metersPerUnit = 0.01\n  upAxis = \"Y\"\n  timeCodesPerSecond = 30\n"
                "  startTimeCode = 0\n  endTimeCode = 40\n)\n"
                'def Xform "CABINET" {\n'
                f'def Mesh "DOOR" (prepend apiSchemas = ["MaterialBindingAPI"]) {{\n{mesh}'
                "rel material:binding = </Looks/steel>\n"
                f"double3 xformOp:translate.timeSamples = {{{keys}}}\n"
                'uniform token[] xformOpOrder = ["xformOp:translate"]\n}\n'
                f'def Mesh "LAMP" {{\n{mesh}'
                'token visibility.timeSamples = {0: "inherited", 10: "invisible", 30: "invisible"}\n}\n}\n'
                'def Scope "Looks" {\ndef Material "steel" {\ntoken outputs:surface.connect = '
                "</Looks/steel/s.outputs:surface>\n"
                'def Shader "s" {\nuniform token info:id = "UsdPreviewSurface"\ntoken outputs:surface\n}\n}\n}\n'
                f'def Scope "data_export" {{\ncustom string userProperties:animation = {record}\n}}\n'
            )
        index = DeliveryIndex.from_file(usd)
        self.assertEqual((index.name, index.issues), ("d.usda", ()))
        self.assertEqual(index.takes, ("A02", "A03"))
        self.assertEqual([p for p in index.paths if p.startswith("CABINET")], self.FACTS[0])
        self.assertEqual({t: sorted(p) for t, p in index.moved.items()}, self.FACTS[2])
        self.assertEqual(index.worn, {"CABINET|DOOR": ("steel",)})
        self.assertEqual([(j["take"], j["next"], j["target"], j["shown"]) for j in index.jumps], self.FACTS[4])

    def test_a_glb_whose_keys_cannot_be_read_says_so(self):
        import pythontk as ptk
        from unittest import mock

        glb = write_moving_glb(os.path.join(self.create_temp_dir(), "d.glb"))
        with mock.patch.object(ptk.GlbReader, "moving_nodes", side_effect=ValueError("A02: the keys")):
            index = DeliveryIndex.from_file(glb)
        self.assertEqual((index.moved, index.jumps), ({}, ()))
        self.assertIn("d.glb: the delivery's keys cannot be read (A02: the keys)", index.issues[0])


class DeliveryIndexMergedTestCase(UnityTkTestCase):
    def test_a_glb_delivery_names_its_nodes_by_path_and_its_animations_as_takes(self):
        glb = write_glb(
            os.path.join(self.create_temp_dir(), "views.glb"),
            [("VIEWS", [1, 2]), ("USER_POS_1", []), ("USER_POS_2", [])],
            ["Bounce"],
        )
        index = DeliveryIndex.from_file(glb)
        self.assertEqual(
            (index.paths, index.takes, index.name),
            (
                ("VIEWS", "VIEWS|USER_POS_1", "VIEWS|USER_POS_2"),
                ("Bounce",),
                "views.glb",
            ),
        )

    def test_merged_holds_every_files_nodes_and_takes_in_order(self):
        a = DeliveryIndex(
            ["CABINET", "CABINET|DOOR_GRP"],
            ["A01", "A02"],
            "a.fbx",
            steps={"A01": "A01"},
            moved={"A01": ["CABINET|DOOR_GRP"]},
        )
        b = DeliveryIndex(["VIEWS", "VIEWS|USER_POS_1"], ["B01"], "b.fbx")
        merged = DeliveryIndex.merged([a, b])
        self.assertEqual(merged.paths, a.paths + b.paths)
        self.assertEqual(merged.takes, ("A01", "A02", "B01"))
        self.assertEqual(
            (merged.name, merged.steps, merged.moved),
            ("a.fbx, b.fbx", {"A01": "A01"}, {"A01": ("CABINET|DOOR_GRP",)}),
        )
        self.assertEqual(merged.find("USER_POS_1"), ["VIEWS|USER_POS_1"])

    def test_a_projects_delivery_keeps_what_each_node_wears_and_its_lights_states(self):
        """``DeliveryIndex.merged`` left out ``worn`` and ``states``, and a project's delivery is always merged
        (``SheetInputs.index``): ``sheet.check``, ``sheet.sync`` and the Manifest window's read-again never saw a
        light's states. Added: 2026-11-26"""
        from unittest import mock

        folder = self.create_temp_dir()
        inputs = SheetInputs.read(
            {
                "sheet": os.path.join(folder, "task.csv"),
                "deliveries": [os.path.join(folder, "a.fbx")],
                "extras": [os.path.join(folder, "b.fbx")],
            }
        )
        files = {
            "a.fbx": DeliveryIndex(["CABINET", "CABINET|LAMP_GRP"], [], "a.fbx", worn={"CABINET|LAMP_GRP": ["AC:lamp_mat"]},
                                   states={"lamp_mat": ["off", "amber"]}),
            "b.fbx": DeliveryIndex(["PANEL", "PANEL|LED_GRP"], [], "b.fbx", worn={"PANEL|LED_GRP": ["led_mat"]},
                                   states={"led_mat": ["off", "green"]}),
        }
        with mock.patch.object(DeliveryIndex, "from_file", side_effect=lambda p: files[os.path.basename(p)]):
            index = inputs.index()
        self.assertEqual((index.states_of("CABINET|LAMP_GRP"), index.states_of("PANEL|LED_GRP")),
                         (["off", "amber"], ["off", "green"]))

    def test_a_glb_delivery_is_read_by_the_plan_and_the_check(self):
        """``SheetPlan.from_sheet`` and ``sheet.check delivery=`` read every delivery as an FBX, so a GLB failed in
        the FBX reader (a project's read either). Added: 2026-11-26"""
        folder = self.create_temp_dir()
        glb = write_glb(os.path.join(folder, "d.glb"), [("CABINET", [1]), ("DOOR_GRP", [])])
        sheet = os.path.join(folder, "s.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write("Step,Step Name,Voice,Action,Target,Settings\nA01,Look,Look.,,,\n,,,highlight,DOOR_GRP,\n")
        plan = SheetPlan.from_sheet(sheet, glb, mapping="interactive")
        self.assertEqual((plan.steps[0].actions[0].targets, plan.issues), (["CABINET|DOOR_GRP"], []))
        self.assertEqual(SheetCheck.check(sheet=sheet, delivery=glb)["items"], [])

    def test_a_glb_delivery_reads_its_records_as_an_fbx_delivery_does(self):
        """A GLB delivery carries its records on its ``data_export`` node (pythontk's conversion writes them
        there; a file written before, in its root extras), and the plan read none of them: no take's description
        or step, and a record it could not read unsaid. Each is read as an FBX's is, in the version
        ``SceneRecords`` declares alone; another is refused with the same sentence. Added: 2026-12-04"""
        import pythontk as ptk

        spec = ptk.SceneRecords
        version = spec.VISIBILITY.version
        glb = write_glb(
            os.path.join(self.create_temp_dir(), "d.glb"),
            [("CABINET", [1]), ("DOOR_GRP", [])],
            ["A02"],
            records={
                spec.SHOTS.key: {
                    "version": spec.SHOTS.version,
                    "fps": 24.0,
                    "shots": [{"clip": "A02", "description": "The door opens", "metadata": {"step": "A02"}}],
                },
                spec.VISIBILITY.key: {"version": version + 1, "materials": []},
            },
        )
        index = DeliveryIndex.from_file(glb)
        self.assertEqual((index.descriptions, index.steps), ({"A02": "The door opens"}, {"A02": "A02"}))
        self.assertEqual(
            list(index.issues),
            [
                f"d.glb: the delivery's render_effects record is version {version + 1} and this reads "
                f"version {version} only: nothing of it is read; update unitytk to read it"
            ],
        )

    #: A delivery's records as a GLB carries them: the take's step, and the lamp's states.
    @staticmethod
    def _glb_records():
        import pythontk as ptk

        spec = ptk.SceneRecords
        return {
            spec.SHOTS.key: {
                "version": spec.SHOTS.version,
                "fps": 30.0,
                "shots": [{"clip": "A02", "description": "The door opens", "metadata": {"step": "A02"}}],
            },
            spec.VISIBILITY.key: {
                "version": spec.VISIBILITY.version,
                "tracks": [],
                "materials": [
                    {
                        "material": "AC:lamp_mat",
                        "channels": ["emission"],
                        "states": [
                            {"name": "off", "tint": [0.0, 0.0, 0.0], "weight": 0.0},
                            {"name": "amber", "tint": [1.0, 0.5, 0.0], "weight": 1.0},
                        ],
                    }
                ],
            },
        }

    def test_a_glb_delivery_reads_its_lights_states(self):
        """A GLB's ``render_effects`` record gives what an FBX's does: each material's states. Added: 2026-12-04"""
        glb = write_glb(
            os.path.join(self.create_temp_dir(), "d.glb"),
            [("CABINET", [1]), ("DOOR_GRP", [])],
            ["A02"],
            records=self._glb_records(),
        )
        index = DeliveryIndex.from_file(glb)
        self.assertEqual(
            (index.states, index.issues),
            ({"lamp_mat": ("off", "amber")}, ()),
        )

    def test_a_glb_converted_before_the_carry_reads_its_carriers_records(self):
        """A GLB whose records still ride the converted carrier (none in its root extras) is read from the
        carrier, as every pythontk reader of the file reads it (``MeshConvert.glb_record``). Added: 2026-12-04"""
        glb = write_glb(
            os.path.join(self.create_temp_dir(), "d.glb"),
            [("CABINET", [1]), ("DOOR_GRP", [])],
            ["A02"],
            carried=self._glb_records(),
        )
        index = DeliveryIndex.from_file(glb)
        self.assertNotIn("CABINET|data_export", index.paths)
        self.assertEqual(
            (index.descriptions, index.steps, index.states, index.issues),
            (
                {"A02": "The door opens"},
                {"A02": "A02"},
                {"lamp_mat": ("off", "amber")},
                (),
            ),
        )

    def test_a_glb_record_its_shape_refuses_is_refused_and_said(self):
        """A GLB's ``animation`` record with no ``fps`` is refused as an FBX's is, as Unity's reader refuses it:
        nothing of it is planned, and the refusal is said with its fix. Added: 2026-12-04"""
        import pythontk as ptk

        spec = ptk.SceneRecords.SHOTS
        records = self._glb_records()
        del records[spec.key]["fps"]
        glb = write_glb(os.path.join(self.create_temp_dir(), "d.glb"), [("CABINET", [])], ["A02"], records=records)
        index = DeliveryIndex.from_file(glb)
        self.assertEqual((index.descriptions, index.steps), ({}, {}))
        self.assertEqual(
            list(index.issues),
            [
                f"d.glb: the delivery's {spec.key} record fails the shape version {spec.version} declares "
                f"({spec.key}: missing required key 'fps'): nothing of it is read; export the delivery again"
            ],
        )

    def test_each_record_of_a_glb_is_accepted_once(self):
        """One decision per record: a GLB's records were accepted where the GLB holds them, again by the reading
        of every record, and the audio and render_effects records a third time where their fields were read.
        Added: 2026-12-04"""
        from unittest import mock

        import pythontk as ptk

        glb = write_glb(
            os.path.join(self.create_temp_dir(), "d.glb"), [("CABINET", [])], ["A02"], records=self._glb_records()
        )
        accepted = ptk.SceneRecords.accepted
        held = []

        def counted(item, payload, **kwargs):
            if payload is not None:
                held.append(ptk.SceneRecords.resolve(item).key)
            return accepted(item, payload, **kwargs)

        with mock.patch.object(ptk.SceneRecords, "accepted", side_effect=counted):
            index = DeliveryIndex.from_file(glb)
        self.assertEqual(index.states, {"lamp_mat": ("off", "amber")})
        self.assertEqual(sorted(held), sorted(self._glb_records()))

    def test_an_authored_arrow_is_found_by_the_part_it_points_at_its_steps_first(self):
        index = DeliveryIndex(
            [
                "CABINET",
                "CABINET|DOOR_GRP",
                "CABINET|KEY_GRP",
                "ARROWS",
                "ARROWS|DOOR_ARROW_GRP",
                "ARROWS|DOOR_ARROW_GRP|DOOR_ARROW",
                "ARROWS|A01_KEY_ARROW",
                "ARROWS|B01_KEY_ARROW",
            ]
        )
        arrow = "^(?P<part>.+)_ARROW$"
        self.assertEqual(
            index.arrows_at("CABINET|DOOR_GRP", arrow),
            ["ARROWS|DOOR_ARROW_GRP|DOOR_ARROW"],
            "the arrow's own node, inside its group (DeliveryIndex.own_node)",
        )
        self.assertEqual(
            index.arrows_at("CABINET|DOOR_GRP"),
            [],
            "no pattern stated: no arrow is known",
        )
        stepped = r"^(?P<step>[A-Z]+\d+(?:_\d+)?)_(?P<part>.+?)_ARROW$"
        self.assertEqual(
            index.arrows_at("CABINET|KEY_GRP", stepped, "B01"), ["ARROWS|B01_KEY_ARROW"]
        )
        self.assertEqual(index.arrows_at("CABINET|LID", arrow), [])

    def test_a_projects_build_suffixes_group_its_nodes_into_objects(self):
        index = DeliveryIndex(
            ["UNIT", "UNIT|DOOR_MSH", "UNIT|DOOR_MSH|DOOR_NULL"],
            suffixes=["MSH", "NULL"],
        )
        self.assertEqual(index.find("DOOR"), ["UNIT|DOOR_MSH"])
        self.assertEqual(index.name_of("UNIT|DOOR_MSH"), "DOOR")
        self.assertEqual(
            DeliveryIndex(["UNIT|DOOR_MSH"]).find("DOOR"), [], "not a default suffix"
        )

    def test_a_renamed_nodes_old_name_finds_its_new_one(self):
        index = DeliveryIndex(
            ["CABINET", "CABINET|DOOR_GRP"], aliases={"OLD_DOOR": "DOOR"}
        )
        self.assertEqual(index.find("OLD_DOOR"), ["CABINET|DOOR_GRP"])
        self.assertEqual(
            index.find("old_door"), ["CABINET|DOOR_GRP"], "as any name, ignoring case"
        )


class SheetInputsTestCase(UnityTkTestCase):
    def setUp(self):
        super().setUp()
        self.dir = self.create_temp_dir()
        with open(
            os.path.join(self.dir, "task.csv"), "w", encoding="utf-8", newline=""
        ) as fh:
            fh.write(SHEET)
        write_delivery(os.path.join(self.dir, "assembly.fbx"), takes=["A02"])
        write_delivery(
            os.path.join(self.dir, "views.fbx"),
            nodes=[("VIEWS", "Null"), ("VIEWS|USER_POS_1", "Null")],
            takes=["USER_POS_BOB"],
        )
        # What a scene keeps and hands over: full paths.
        self.values = {
            "sheet": os.path.join(self.dir, "task.csv"),
            "mapping": "interactive",
            "deliveries": [os.path.join(self.dir, "assembly.fbx")],
            "extras": [os.path.join(self.dir, "views.fbx")],
            "names": {"viewpoint": "^(VIEW_|USER_POS_)"},
            "aliases": {"OLD_DOOR": "DOOR"},
            "retired": ["A05"],
        }
        self.task = SheetInputs.read(self.values)

    def test_the_inputs_read_their_files_where_they_name_them(self):
        self.assertEqual(self.task.sheet_path(), os.path.join(self.dir, "task.csv"))
        index = self.task.index()
        self.assertEqual(index.name, "assembly.fbx, views.fbx")
        self.assertIn("VIEWS|USER_POS_1", index.paths)
        self.assertEqual(
            index.takes,
            ("A02",),
            "an extra file's nodes join the delivery, its takes no step plays",
        )

    def test_a_path_not_full_is_read_from_the_current_folder_and_the_sheets_files_beside_the_sheet(self):
        """No settings file anchors a path any more: one not full is the current folder's (a manifest hands
        over full ones), and the files a sheet names are read beside the sheet, or under its base."""
        here = os.getcwd()
        os.chdir(self.dir)
        try:
            task = SheetInputs.read({"sheet": "task.csv", "deliveries": ["assembly.fbx"]})
            self.assertEqual(task.sheet_path(), os.path.abspath(os.path.join(self.dir, "task.csv")))
            self.assertEqual(task.delivery_paths(), [os.path.abspath(os.path.join(self.dir, "assembly.fbx"))])
        finally:
            os.chdir(here)
        self.assertEqual(str(self.task.folder()), self.dir, "the sheet's own folder")
        elsewhere = self.create_temp_dir()
        self.assertEqual(str(SheetInputs.read(dict(self.values, base=elsewhere)).folder()), os.path.abspath(elsewhere))
        self.assertEqual(SheetInputs.read({"sheet": "https://example.com/sheet.csv"}).folder(), Path.cwd(), "a URL has no folder")

    def test_a_path_through_a_link_is_kept_as_named(self):
        """A sheet reached through a junction or a link was read as its target's path, so the path its staged plan
        recorded no longer matched the one its manifest names, and the plan read as changed. Added: 2026-12-06"""
        real = Path(self.create_temp_dir())
        (real / "task.csv").write_text("Step,Step Contents\n", encoding="utf-8")
        link = Path(self.create_temp_dir()) / "link"
        if os.name == "nt":
            import _winapi

            _winapi.CreateJunction(str(real), str(link))
        else:
            os.symlink(real, link, target_is_directory=True)
        try:
            inputs = SheetInputs.read({"sheet": str(link / "task.csv")})
            self.assertEqual(
                (inputs.sheet_path(), inputs.folder()), (str(link / "task.csv"), link)
            )
            self.assertEqual(
                inputs.reached_from(link.parent / "Project")["sheet"], "../link/task.csv"
            )
        finally:
            os.rmdir(link) if os.name == "nt" else os.unlink(link)

    def test_what_a_staged_plan_records_is_each_path_as_the_project_reaches_it(self):
        project = os.path.join(self.dir, "Project")
        self.assertEqual(
            self.task.reached_from(project),
            {
                "sheet": "../task.csv",
                "mapping": "interactive",
                "deliveries": ["../assembly.fbx"],
                "extras": ["../views.fbx"],
                "names": {"viewpoint": "^(VIEW_|USER_POS_)"},
                "aliases": {"OLD_DOOR": "DOOR"},
                "retired": ["A05"],
            },
        )
        self.assertEqual(
            SheetInputs.read({"sheet": "https://example.com/sheet.csv"}).reached_from(project),
            {"sheet": "https://example.com/sheet.csv", "mapping": "interactive"},
            "a URL as it is; the template always; a value at its default left out",
        )

    def test_an_extra_file_keeps_what_could_not_be_read_of_it(self):
        """An extra file's index was rebuilt from its nodes, what they wear and their states alone, so a record
        of it that was refused (here its states' record, of a newer version) left no line: its states read as
        none and nothing said why."""
        import pythontk as ptk

        version = ptk.SceneRecords.VISIBILITY.version
        write_delivery(
            os.path.join(self.dir, "views.fbx"),
            nodes=[("VIEWS", "Null"), ("VIEWS|USER_POS_1", "Null"), ("data_export", "Null")],
            takes=["USER_POS_BOB"],
            records={"render_effects": json.dumps({"version": version + 1, "materials": []})},
        )
        self.assertEqual(
            list(self.task.index().issues),
            [
                f"views.fbx: the delivery's render_effects record is version {version + 1} and this reads "
                f"version {version} only: nothing of it is read; update unitytk to read it"
            ],
        )

    def test_the_plan_reads_the_tasks_patterns_and_renamed_nodes(self):
        steps = {s.id: s.actions[0] for s in self.task.plan().steps}
        teleport = steps["A01"]
        self.assertEqual(
            (teleport.targets, teleport.field("facing"), teleport.issues),
            (["VIEWS|USER_POS_1"], "CABINET|DOOR_GRP", []),
            "USER_POS_ is this task's viewpoint",
        )
        self.assertEqual(
            (steps["A02"].targets, steps["A02"].clip, steps["A02"].issues),
            (["CABINET|DOOR_GRP"], "A02", []),
            "OLD_DOOR is DOOR renamed",
        )

    def test_the_check_reports_a_jump_to_a_retired_step(self):
        check = self.task.check()
        retired = [i for i in check.items if "retired" in i.reason]
        self.assertEqual(
            [(i.step, i.row, i.severity) for i in retired], [("A03", 1, "error")]
        )
        self.assertTrue(retired[0].fix)
        self.assertFalse(
            [i for i in check.items if "has no step" in i.reason],
            "the reading knows the step is retired: said once, as that",
        )
        jump = next(a for s in self.task.plan().steps for a in s.actions if a.to == "A05")
        self.assertEqual(
            [SheetPlan.parse_issue(i)["reason"] for i in jump.issues],
            ["the jump goes to step A05, which is retired"],
            "the plan the project builds by says so too",
        )

    def test_a_step_still_carrying_a_retired_id_is_an_error(self):
        self.task.retired = ["A02"]
        retired = [i for i in self.task.check().items if "retired" in i.reason]
        self.assertEqual([(i.step, i.severity) for i in retired], [("A02", "error")])

    def test_a_tolerant_template_stays_tolerant_under_the_projects_patterns(self):
        self.task.mapping = "default"
        reading = self.task.reading()
        self.assertEqual(
            (reading.strict, reading.names["viewpoint"]), (False, "^(VIEW_|USER_POS_)")
        )
        self.assertFalse(self.task.check().strict, "its check reports and passes")

    def test_a_readings_suffixes_reach_the_delivery(self):
        sheet = os.path.join(self.dir, "suffixed.csv")
        with open(sheet, "w", encoding="utf-8", newline="") as fh:
            fh.write("Step,Step Contents,Asset Names\nA01,Highlight the door,DOOR\n")
        from unitytk.sheets import SheetPlan

        plan = SheetPlan.from_sheet(
            sheet,
            DeliveryIndex(["UNIT", "UNIT|DOOR_MSH"]),
            reading={"names": {"suffixes": ["MSH"]}},
        )
        self.assertEqual(
            (plan.steps[0].actions[0].targets, plan.steps[0].actions[0].issues),
            (["UNIT|DOOR_MSH"], []),
        )

    def test_a_projects_clause_templates_beside_its_sheet_read_it_and_the_plan_says_so(
        self,
    ):
        """A project's own wording lives beside its sheet (``clauses/``), so its sheet reads the same on every
        machine, and the plan's digest of its templates changes with them."""
        before = self.task.plan().source
        self.assertEqual((before.clauses, before.clauses_digest), ("", ""), "none yet: the plan names no folder")
        os.makedirs(os.path.join(self.dir, "clauses"))
        with open(
            os.path.join(self.dir, "clauses", "back.json"), "w", encoding="utf-8"
        ) as fh:
            json.dump(
                {
                    "behavior": "go_back",
                    "detect": [
                        "^selecting\\s+'(?P<label>[^']+)'\\s+triggers\\s+step\\s+(?P<to>{step})$"
                    ],
                    "order": 1,
                    "roles": ["advances"],
                },
                fh,
            )
        plan = self.task.plan()
        back = plan.steps[2].actions[0]
        self.assertEqual(
            (back.behavior, back.field("label"), back.to), ("go_back", "Back", "A05")
        )
        self.assertTrue(plan.source.clauses_digest)
        self.assertEqual(plan.source.clauses_digest, self.task.book().digest())
        # What a reader with the folder in hand makes again (the manifest's Stale): a line per file, its
        # name and its own digest, line endings aside.
        path = os.path.join(self.dir, "clauses", "back.json")
        with open(path, "rb") as fh:
            body = fh.read()
        line = "back.json " + hashlib.sha256(body.replace(b"\r\n", b"\n")).hexdigest()
        self.assertEqual(
            (plan.source.clauses, plan.source.clauses_digest),
            ("clauses", hashlib.sha256(line.encode("utf-8")).hexdigest()),
        )
        with open(path, "wb") as fh:
            fh.write(body.replace(b"\n", b"\r\n"))
        self.assertEqual(self.task.plan().source.clauses_digest, plan.source.clauses_digest)

    def test_the_name_rules_are_validated_and_a_suffix_list_reaches_the_reading(self):
        self.task.names = {"suffixes": ["MSH"], "viewpoint": "^(VIEW_|USER_POS_)"}
        self.assertEqual(self.task.reading().names["suffixes"], ["MSH"])
        for names in ({"suffixes": "MSH"}, {"viewpoint": "("}, {"arrows": "^A_"}):
            with self.subTest(names=names):
                with self.assertRaisesRegex(ValueError, "names"):
                    SheetInputs.read(dict(self.values, names=names))

    def test_the_operation_checks_a_sheet_with_its_inputs(self):
        out = SheetCheck.check(
            sheet=self.values["sheet"],
            delivery=self.values["deliveries"][0],
            extras=self.values["extras"],
            names=self.values["names"],
            aliases=self.values["aliases"],
            retired=self.values["retired"],
        )
        self.assertTrue(
            any("retired" in i["reason"] for i in out["items"]), out["report"]
        )
        with self.assertRaisesRegex(ValueError, "sheet="):
            SheetCheck.check()

    def test_an_alias_cycle_is_refused_naming_it(self):
        """``{"A": "B", "B": "A"}`` recursed until Python gave up, wherever a name was looked up. Added: 2026-11-26"""
        with self.assertRaisesRegex(ValueError, r"aliases: A -> B -> A goes round in a cycle: map each old name to a name the delivery has"):
            SheetInputs.read(dict(self.values, aliases={"A": "B", "b": "A", "OLD": "NEW"}))

    def test_a_value_no_input_names_is_refused_naming_the_inputs(self):
        """A settings file's ``extensions`` (each kit's own data) and a real task's top-level ``tools`` were read by
        nothing; a kit's data lives in the manifest that builds it. A value no input names is refused, naming
        what a sheet is read with."""
        for stray in ({"extensions": {"task": {}}}, {"tools": {"WRENCH": {"tip": [0, 0, 0.1]}}}):
            with self.subTest(stray=stray):
                with self.assertRaisesRegex(ValueError, r"no input a sheet is read with: give aliases, base, deliveries"):
                    SheetInputs.read(dict(self.values, **stray))
