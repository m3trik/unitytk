"""Write the foreign GLB: a small scene whose records follow the published format guide alone.

The fixture of the package's ``ForeignDeliveryTests``: a file the package's own writers did not
make, so the Unity side is held to the format, not to the code that writes it. Standard library
only; it imports nothing of the workspace (``test_foreign_glb`` holds both that and the committed
fixture's bytes).

Usage: ``python write_foreign_glb.py [OUT]``; OUT defaults to the committed fixture, ``-`` writes
the bytes to stdout.

Scene (meters, +Y up, glTF's frame):
    Floor                   a 4 m quad, lightmapped (TEXCOORD_1)
    Cabinet > Door > Knob   an articulated door (hinge joint 'Door', grab part 'Knob'), lightmapped
    Crate > Crate_LOD0      an LOD group (MSFT_lod -> Crate_LOD1, a node no scene reaches)
    Lamp                    a point light, the shadow's source
    CrateShadow             a ground quad: the crate's shadow plane
    data_export             the records' carrier, each record JSON text in its extras
Clips: 'Open' (2 s) and 'Close' (2 s).

Each object a record points at carries its id ('data_export_id' in its extras): this export's stamp,
which the carrier holds bare, and a number; the record names it by that id.
"""

import hashlib
import json
import math
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURE = os.path.join(
    HERE, os.pardir, "com.m3trik.unitytk", "Tools", "Deliveries", "Tests", "foreign.glb.bytes"
)


# --------------------------------------------------------------------------- media


def stored_zlib(data):
    """A zlib stream of stored (uncompressed) deflate blocks: the same bytes from every zlib."""
    out = bytearray(b"\x78\x01")
    blocks = [data[i : i + 65535] for i in range(0, len(data), 65535)] or [b""]
    for n, block in enumerate(blocks):
        out += bytes([1 if n == len(blocks) - 1 else 0])
        out += struct.pack("<HH", len(block), len(block) ^ 0xFFFF) + block
    return bytes(out + struct.pack(">I", zlib.adler32(data) & 0xFFFFFFFF))


def png_bytes(width, height, rows, channels):
    """Encode 8-bit rows (each a list of width*channels values) as a PNG."""
    color_type = {3: 2, 4: 6}[channels]
    raw = b"".join(b"\x00" + bytes(r) for r in rows)

    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, color_type, 0, 0, 0)
    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", ihdr)
        + chunk(b"IDAT", stored_zlib(raw))
        + chunk(b"IEND", b"")
    )


def srgb_encode(linear):
    linear = max(0.0, min(1.0, linear))
    if linear <= 0.0031308:
        s = 12.92 * linear
    else:
        s = 1.055 * linear ** (1 / 2.4) - 0.055
    return int(round(s * 255))


#: The floor's map is HDR, carried as a PNG: its decoded linear texels times this are the map.
LIGHTMAP_SCALE = 1.5


def cabinet_lightmap_png():
    """16x16 LDR map that is the file itself (no scale): a vertical falloff, sRGB-encoded."""
    n = 16
    rows = []
    for j in range(n):
        light = 0.25 + 0.6 * (1.0 - j / (n - 1))
        rows.append([srgb_encode(light)] * (3 * n))
    return png_bytes(n, n, rows, 3)


def floor_lightmap_png():
    """32x32: a warm pool of light under the lamp, dim at the edges (linear / scale, sRGB)."""
    n = 32
    rows = []
    for j in range(n):
        row = []
        for i in range(n):
            u, v = (i + 0.5) / n, (j + 0.5) / n
            d = math.hypot(u - 0.75, v - 0.62)
            light = 0.15 + 1.1 * math.exp(-(d * d) / 0.08)  # linear, up to ~1.25
            rgb = (light * 1.0, light * 0.93, light * 0.82)
            row.extend(srgb_encode(c / LIGHTMAP_SCALE) for c in rgb)
        rows.append(row)
    return png_bytes(n, n, rows, 3)


def exr_bytes(width, height, pixel):
    """A scanline OpenEXR, NO_COMPRESSION, channels B, G, R as half floats.

    pixel(x, y) -> (r, g, b) linear, y = 0 the top row (+Y for an equirect).
    """

    def attr(name, typ, data):
        return name.encode() + b"\x00" + typ.encode() + b"\x00" + struct.pack("<i", len(data)) + data

    chl = b""
    for ch in ("B", "G", "R"):
        chl += ch.encode() + b"\x00" + struct.pack("<iB3xii", 1, 0, 1, 1)  # HALF
    chl += b"\x00"
    box = struct.pack("<iiii", 0, 0, width - 1, height - 1)
    header = (
        struct.pack("<ii", 20000630, 2)
        + attr("channels", "chlist", chl)
        + attr("compression", "compression", b"\x00")
        + attr("dataWindow", "box2i", box)
        + attr("displayWindow", "box2i", box)
        + attr("lineOrder", "lineOrder", b"\x00")
        + attr("pixelAspectRatio", "float", struct.pack("<f", 1.0))
        + attr("screenWindowCenter", "v2f", struct.pack("<ff", 0.0, 0.0))
        + attr("screenWindowWidth", "float", struct.pack("<f", 1.0))
        + b"\x00"
    )
    line_size = width * 3 * 2
    chunk_size = 8 + line_size
    first = len(header) + 8 * height
    offsets = b"".join(struct.pack("<Q", first + y * chunk_size) for y in range(height))
    body = b""
    for y in range(height):
        px = [pixel(x, y) for x in range(width)]
        data = b""
        for c in (2, 1, 0):  # B, G, R
            data += b"".join(struct.pack("<e", p[c]) for p in px)
        body += struct.pack("<ii", y, line_size) + data
    return header + offsets + body


def probe_exr():
    """32x16 equirect sky over a ground: linear HDR, top row +Y."""
    w, h = 32, 16

    def pixel(x, y):
        elev = 1.0 - 2.0 * (y + 0.5) / h  # +1 top, -1 bottom
        if elev > 0:
            k = elev
            return (0.9 + 0.6 * k, 1.0 + 0.7 * k, 1.2 + 1.3 * k)
        return (0.30, 0.28, 0.25)

    return exr_bytes(w, h, pixel)


def chime_wav():
    """0.6 s, 880 Hz, mono 16-bit PCM at 22050 Hz, 10 ms fades."""
    rate, secs, freq = 22050, 0.6, 880.0
    n = int(rate * secs)
    fade = int(rate * 0.01)
    frames = bytearray()
    for i in range(n):
        env = min(1.0, i / fade, (n - 1 - i) / fade)
        s = 0.3 * env * math.sin(2 * math.pi * freq * i / rate)
        frames += struct.pack("<h", int(s * 32767))
    fmt = struct.pack("<HHIIHH", 1, 1, rate, rate * 2, 2, 16)
    data = (
        b"WAVE"
        + b"fmt "
        + struct.pack("<I", len(fmt))
        + fmt
        + b"data"
        + struct.pack("<I", len(frames))
        + bytes(frames)
    )
    return b"RIFF" + struct.pack("<I", len(data)) + data


# The crate's shadow horizon map: an S x S footprint, K = 1 span, tiles [spans | distance | pyramid].
H_SIZE = 16
H_SPANS = 1
H_BOUNDS = [-0.5, 0.5, -0.5, 0.5]
H_SCALE = 1.0  # meters at 65535
CRATE_HALF = 0.25
CRATE_HEIGHT = 0.5


def horizon_png():
    S, K = H_SIZE, H_SPANS
    a0, a1, b0, b1 = H_BOUNDS
    pa, pb = (a1 - a0) / S, (b1 - b0) / S
    p = min(pa, pb)

    def solid(i, j):
        ca = a0 + (i + 0.5) * pa
        cb = b0 + (j + 0.5) * pb
        return abs(ca) <= CRATE_HALF and abs(cb) <= CRATE_HALF

    solids = [(i, j) for j in range(S) for i in range(S) if solid(i, j)]
    hi_w = int(math.ceil(CRATE_HEIGHT / H_SCALE * 65535))
    top8 = int(math.ceil(CRATE_HEIGHT / H_SCALE * 255))
    rows = []
    for j in range(S):
        row = []
        # tile 0: span lo (R,G), hi (B,A)
        for i in range(S):
            if solid(i, j):
                row.extend([0, 0, hi_w >> 8, hi_w & 0xFF])
            else:
                row.extend([0, 0, 0, 0])
        # tile K: distance D to the nearest solid pixel (w(R,G)/64 in p), its hull top B, bottom A
        for i in range(S):
            d = min(math.hypot((i - si) * pa, (j - sj) * pb) for si, sj in solids) / p
            w = min(65535, int(round(d * 64)))
            row.extend([w >> 8, w & 0xFF, top8, 0])
        # tile K+1: the min/max pyramid, which a reader may ignore: left zero
        row.extend([0, 0, 0, 0] * S)
        rows.append(row)
    return png_bytes(S * (K + 2), S, rows, 4)


# --------------------------------------------------------------------------- geometry


def box(size, center=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    cx, cy, cz = center
    faces = [
        ((1, 0, 0), (0, 0, -1), (0, 1, 0)),
        ((-1, 0, 0), (0, 0, 1), (0, 1, 0)),
        ((0, 1, 0), (1, 0, 0), (0, 0, -1)),
        ((0, -1, 0), (1, 0, 0), (0, 0, 1)),
        ((0, 0, 1), (1, 0, 0), (0, 1, 0)),
        ((0, 0, -1), (-1, 0, 0), (0, 1, 0)),
    ]
    half = (sx / 2, sy / 2, sz / 2)
    pos, nrm, uv, idx = [], [], [], []
    for n, u, v in faces:
        hn = sum(abs(n[k]) * half[k] for k in range(3))
        hu = sum(abs(u[k]) * half[k] for k in range(3))
        hv = sum(abs(v[k]) * half[k] for k in range(3))
        base = len(pos)
        for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pos.append(
                tuple(
                    (cx, cy, cz)[k] + n[k] * hn + u[k] * hu * s + v[k] * hv * t for k in range(3)
                )
            )
            nrm.append(n)
            uv.append(((s + 1) / 2, 1 - (t + 1) / 2))
        idx += [base, base + 1, base + 2, base, base + 2, base + 3]
    return pos, nrm, uv, idx


def quad_xz(size):
    """A quad in local X/Z facing +Y, centered on the origin."""
    h = size / 2
    pos = [(-h, 0, h), (h, 0, h), (h, 0, -h), (-h, 0, -h)]
    nrm = [(0, 1, 0)] * 4
    uv = [(0, 1), (1, 1), (1, 0), (0, 0)]  # glTF UVs, origin top-left
    idx = [0, 1, 2, 0, 2, 3]
    return pos, nrm, uv, idx


# --------------------------------------------------------------------------- glTF builder


class Builder:
    def __init__(self):
        self.bin = bytearray()
        self.views = []
        self.accessors = []

    def align(self):
        while len(self.bin) % 4:
            self.bin += b"\x00"

    def view(self, data, name=None, extras=None, target=None):
        self.align()
        v = {"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)}
        if target:
            v["target"] = target
        if name:
            v["name"] = name
        if extras:
            v["extras"] = extras
        self.bin += data
        self.views.append(v)
        return len(self.views) - 1

    def floats(self, rows, typ, target=None, minmax=False):
        width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[typ]
        flat = []
        for r in rows:
            flat.extend([r] if width == 1 else list(r))
        data = struct.pack("<%df" % len(flat), *flat)
        acc = {
            "bufferView": self.view(data, target=target),
            "componentType": 5126,
            "count": len(rows),
            "type": typ,
        }
        if minmax:
            cols = [[r] if width == 1 else list(r) for r in rows]
            acc["min"] = [min(c[k] for c in cols) for k in range(width)]
            acc["max"] = [max(c[k] for c in cols) for k in range(width)]
        self.accessors.append(acc)
        return len(self.accessors) - 1

    def indices(self, idx):
        data = struct.pack("<%dH" % len(idx), *idx)
        self.accessors.append(
            {
                "bufferView": self.view(data, target=34963),
                "componentType": 5123,
                "count": len(idx),
                "type": "SCALAR",
            }
        )
        return len(self.accessors) - 1

    def mesh(self, name, geo, material, uv1=False):
        pos, nrm, uv, idx = geo
        attrs = {
            "POSITION": self.floats(pos, "VEC3", 34962, minmax=True),
            "NORMAL": self.floats(nrm, "VEC3", 34962),
            "TEXCOORD_0": self.floats(uv, "VEC2", 34962),
        }
        if uv1:
            attrs["TEXCOORD_1"] = self.floats(uv, "VEC2", 34962)
        return {
            "name": name,
            "primitives": [
                {"attributes": attrs, "indices": self.indices(idx), "material": material}
            ],
        }


def quat_y(deg):
    r = math.radians(deg) / 2
    return (0.0, math.sin(r), 0.0, math.cos(r))


def dumps(obj):
    return json.dumps(obj, separators=(",", ":"), ensure_ascii=False)


# --------------------------------------------------------------------------- the scene


def build():
    """The GLB's bytes."""
    b = Builder()

    materials = [
        {
            "name": "Paint",
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.8, 0.35, 0.1, 1.0],
                "metallicFactor": 0.0,
                "roughnessFactor": 0.6,
            },
            "emissiveFactor": [1.0, 0.5, 0.0],
            "extensions": {"KHR_materials_emissive_strength": {"emissiveStrength": 2.0}},
        },
        {
            "name": "FloorMat",
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.5, 0.5, 0.5, 1.0],
                "metallicFactor": 0.0,
                "roughnessFactor": 0.9,
            },
        },
        {
            "name": "ShadowMat",
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.0, 0.0, 0.0, 1.0],
                "metallicFactor": 0.0,
                "roughnessFactor": 1.0,
            },
            "alphaMode": "BLEND",
            "extensions": {"KHR_materials_unlit": {}},
        },
    ]
    PAINT, FLOOR, SHADOW = 0, 1, 2

    meshes = [
        b.mesh("Floor", quad_xz(4.0), FLOOR, uv1=True),  # 0
        b.mesh("Cabinet", box((0.6, 1.0, 0.4)), PAINT, uv1=True),  # 1
        b.mesh("Door", box((0.6, 1.0, 0.02), (0.3, 0.0, 0.01)), PAINT),  # 2
        b.mesh("Knob", box((0.04, 0.04, 0.04)), PAINT),  # 3
        b.mesh("Crate_LOD0", box((0.5, 0.5, 0.5), (0, 0.25, 0)), PAINT),  # 4
        b.mesh("Crate_LOD1", box((0.46, 0.46, 0.46), (0, 0.23, 0)), PAINT),  # 5
        b.mesh("CrateShadow", quad_xz(2.0), SHADOW),  # 6
    ]

    DOOR_T = [-0.3, 0.0, 0.2]
    nodes = [
        {"name": "Floor", "mesh": 0},  # 0
        {"name": "Cabinet", "mesh": 1, "translation": [-1.0, 0.5, -0.5], "children": [2]},  # 1
        {"name": "Door", "mesh": 2, "translation": DOOR_T, "children": [3]},  # 2
        {"name": "Knob", "mesh": 3, "translation": [0.5, 0.0, 0.04]},  # 3
        {"name": "Crate", "translation": [1.0, 0.0, 0.5], "children": [5]},  # 4
        {
            "name": "Crate_LOD0",
            "mesh": 4,
            "extensions": {"MSFT_lod": {"ids": [6]}},
            "extras": {"MSFT_screencoverage": [0.3, 0.05]},
        },  # 5
        {"name": "Crate_LOD1", "mesh": 5},  # 6: no scene reaches it (MSFT_lod)
        {
            "name": "Lamp",
            "translation": [2.0, 2.5, 1.0],
            "extensions": {"KHR_lights_punctual": {"light": 0}},
        },  # 7
        {"name": "CrateShadow", "mesh": 6, "translation": [1.0, 0.0001, 0.5]},  # 8
        {"name": "data_export"},  # 9: the carrier; its extras are filled below
    ]
    STAMP = "5ca1ab1e0d0c"
    IDS = {}
    for node in nodes:
        if node["name"] in ("Floor", "Cabinet", "Door", "Knob", "Crate", "Lamp", "CrateShadow"):
            IDS[node["name"]] = f"{STAMP}.{len(IDS) + 1}"
            node["extras"] = {"data_export_id": IDS[node["name"]]}
    DOOR, CRATE, DATA = 2, 4, 9

    # ---- animations: each take a glTF animation of its clip's name, both 2 s long
    animations = []

    # Open: the door swings 0 -> -90 deg; Paint's emission 0 -> 1 (KHR_animation_pointer);
    # the crate's presence held at 1 (stepped scale, the visibility transport)
    t3 = b.floats([0.0, 1.0, 2.0], "SCALAR", minmax=True)
    t2 = b.floats([0.0, 2.0], "SCALAR", minmax=True)
    open_rot = b.floats([quat_y(0), quat_y(-45), quat_y(-90)], "VEC4")
    open_em = b.floats([(0.0, 0.0, 0.0), (1.0, 0.5, 0.0)], "VEC3")
    open_scale = b.floats([(1.0, 1.0, 1.0), (1.0, 1.0, 1.0)], "VEC3")
    animations.append(
        {
            "name": "Open",
            "samplers": [
                {"input": t3, "output": open_rot, "interpolation": "LINEAR"},
                {"input": t2, "output": open_em, "interpolation": "LINEAR"},
                {"input": t2, "output": open_scale, "interpolation": "STEP"},
            ],
            "channels": [
                {"sampler": 0, "target": {"node": DOOR, "path": "rotation"}},
                {
                    "sampler": 1,
                    "target": {
                        "path": "pointer",
                        "extensions": {
                            "KHR_animation_pointer": {"pointer": "/materials/%d/emissiveFactor" % PAINT}
                        },
                    },
                },
                {"sampler": 2, "target": {"node": CRATE, "path": "scale"}},
            ],
        }
    )
    # Close: the door swings back; the crate hides at 1 s (visibility, stepped scale)
    close_rot = b.floats([quat_y(-90), quat_y(-45), quat_y(0)], "VEC4")
    close_scale = b.floats([(1.0, 1.0, 1.0), (0.0, 0.0, 0.0), (0.0, 0.0, 0.0)], "VEC3")
    animations.append(
        {
            "name": "Close",
            "samplers": [
                {"input": t3, "output": close_rot, "interpolation": "LINEAR"},
                {"input": t3, "output": close_scale, "interpolation": "STEP"},
            ],
            "channels": [
                {"sampler": 0, "target": {"node": DOOR, "path": "rotation"}},
                {"sampler": 1, "target": {"node": CRATE, "path": "scale"}},
            ],
        }
    )

    # ---- media: each file a bufferView named by its file name, extras.mimeType
    wav = chime_wav()
    # An HDR map carried as a web picture keeps the map's own name (.exr): the bytes are the PNG,
    # extras.scale gives the range back.
    b.view(floor_lightmap_png(), name="floor_lightmap.exr", extras={"mimeType": "image/png", "scale": LIGHTMAP_SCALE})
    # An LDR map that is the file itself: a .png, no scale.
    b.view(cabinet_lightmap_png(), name="cabinet_lightmap.png", extras={"mimeType": "image/png"})
    b.view(probe_exr(), name="probe.exr", extras={"mimeType": "image/x-exr"})
    b.view(horizon_png(), name="crate_horizon.png", extras={"mimeType": "image/png"})
    b.view(wav, name="chime.wav", extras={"mimeType": "audio/wav"})

    # ---- records
    records = {}
    records["animation"] = {
        "version": 3,
        "shots": [
            {
                "clip": "Open",
                "description": "The cabinet door swings open; the crate glows and a chime sounds.",
                "metadata": {"section": "A", "step": 1},
            },
            {
                "clip": "Close",
                "description": "The door swings shut; the crate is taken away.",
                "metadata": {"section": "A", "step": 2},
            },
        ],
        "fps": 30.0,
        "extras": {"note": "kept by its writer, asked for by no reader"},
    }
    records["audio"] = {
        "version": 3,
        "cues": [{"clip": "Open", "sound": "chime.wav", "time": 0.5, "offset": 0.0, "stop": 1.1}],
        "media": {"chime.wav": hashlib.sha256(wav).hexdigest()},
    }
    records["lightmaps"] = {
        "version": 5,
        "objects": [
            {
                "name": "Floor",
                "name_id": IDS["Floor"],
                "map": "floor_lightmap.exr",
                "scaleOffset": [1.0, 1.0, 0.0, 0.0],
                "hierarchy": ["Floor"],
            },
            {
                "name": "Cabinet",
                "name_id": IDS["Cabinet"],
                "map": "cabinet_lightmap.png",
                "scaleOffset": [1.0, 1.0, 0.0, 0.0],
                "hierarchy": ["Cabinet"],
            },
        ],
        "probe": {
            "map": "probe.exr",
            "position": [0.0, 1.2, 0.0],
            "box": {"min": [-2.0, 0.0, -2.0], "max": [2.0, 3.0, 2.0]},
        },
    }
    records["shadows"] = {
        "version": 5,
        "planes": [
            {
                "name": "CrateShadow",
                "name_id": IDS["CrateShadow"],
                "source": "Lamp",
                "source_id": IDS["Lamp"],
                "contact": "Crate",
                "contact_id": IDS["Crate"],
                "intensity": 0.8,
                "source_type": "point",
                "source_size": 0.1,
                "source_angle": 0.0,
                "follow_source": False,
                "ground": 0.0,
                "radius": round(math.hypot(CRATE_HALF, CRATE_HALF), 6),
                "height": CRATE_HEIGHT,
                "max_stretch": 6.0,
                "canvas": [-1.0, 1.0, -0.5, 0.5],
                "falloff_power": 1.2,
                "fade_height": 2.0,
                "source_ramp": 0.01,
                "horizon": {
                    "size": H_SIZE,
                    "spans": H_SPANS,
                    "bounds": H_BOUNDS,
                    "height_scale": H_SCALE,
                    "frame_a": [1.0, 0.0, 0.0],
                    "frame_b": [0.0, 0.0, 1.0],
                    "texture": "crate_horizon.png",
                    "rect": [1.0, 1.0, 0.0, 0.0],
                },
            }
        ],
    }
    records["articulation"] = {
        "version": 3,
        "rigs": [
            {
                "name": "CabinetRig",
                "joints": [
                    {
                        "name": "Door",
                        "name_id": IDS["Door"],
                        "parent": None,
                        "t": DOOR_T,  # a root joint's rest: the GLB node's own local
                        "q": [0.0, 0.0, 0.0, 1.0],
                        "anchor": {"t": [0.0, 0.0, 0.0], "q": [0.0, 0.0, 0.0, 1.0]},
                        "rotate_order": "xyz",
                        "channels": [{"channel": "ry", "min": -110.0, "max": 0.0, "weight": 1.0}],
                    }
                ],
                "grab": [{"node": "Knob", "node_id": IDS["Knob"], "joint": 0}],
            }
        ],
    }
    records["render_effects"] = {
        "version": 4,
        "tracks": [{"node": "Crate", "node_id": IDS["Crate"], "highlight_color": [0.0, 0.33, 0.87]}],
        "materials": [
            {
                "material": "Paint",
                "emission_color": [1.0, 0.5, 0.0],
                "emission_strength": 2.0,
                "states": [
                    {"name": "on", "tint": [1.0, 1.0, 1.0], "weight": 1.0},
                    {"name": "off", "tint": [1.0, 1.0, 1.0], "weight": 0.0},
                ],
            }
        ],
        "curves": [
            {
                "clip": "Open",
                "target": "Crate",
                "target_id": IDS["Crate"],
                "channel": "highlight",
                "keys": [[0.0, 0.0, "linear"], [1.0, 1.0, "linear"], [2.0, 0.0, "step"]],
            },
            {"clip": "Open", "target": "Paint", "channel": "emission", "keys": [[0.0, 0.0, "linear"], [2.0, 1.0, "step"]]},
            {
                "clip": "Close",
                "target": "Crate",
                "target_id": IDS["Crate"],
                "channel": "visibility",
                "keys": [[0.0, 1.0, "step"], [1.0, 0.0, "step"], [2.0, 0.0, "step"]],
            },
        ],
    }
    # A rendering record whose tone mapping no Unity look shows: refused, the project's own look stands.
    records["rendering"] = {
        "version": 1,
        "renderer": {"toneMapping": "neutral", "exposure": 1.0},
        "environment": {"intensity": 1.0, "color": [0.5, 0.55, 0.6]},
        "keyLight": {"intensity": 2.0, "color": [1.0, 0.96, 0.9], "direction": [-0.4, -0.8, -0.45]},
        "lightmappedMaterials": {"intensity": 1.0},
    }
    # A record key the format does not define: a reader ignores it.
    records["weather"] = {"version": 1, "sky": "overcast", "wind": 3.5}

    texts = {k: dumps(v) for k, v in records.items()}
    nodes[DATA]["extras"] = {"data_export_id": STAMP, **texts}

    handoff = {
        "version": 4,
        "instructions": (
            "Geometry, materials, lights (KHR_lights_punctual), LODs (MSFT_lod) and the takes (one "
            "glTF animation per clip) are the glTF's own. Each other record is JSON text under its "
            "key in the extras of the node 'data_export'; the files they name are bufferViews named "
            "by file name."
        ),
        "assembly": [
            {"part": "geometry", "data": [], "spec": "Floor, Cabinet/Door/Knob, Crate (2 LODs), CrateShadow; meters, +Y up."},
            {"part": "materials", "data": [], "spec": "Paint (emissive x2), FloorMat, ShadowMat (unlit, blend)."},
        ]
        + [
            {"part": k, "data": ["data_export.%s" % k], "spec": "the %s record" % k}
            for k in texts
        ],
        "records": {k: len(t.encode("utf-8")) for k, t in texts.items()},
        "left_out": [],
        "extras": {"source": {"application": "writer", "version": "1.0"}},
    }

    gltf = {
        "asset": {"version": "2.0", "generator": "write_foreign_glb.py", "extras": {"handoff": handoff}},
        "extensionsUsed": [
            "KHR_lights_punctual",
            "KHR_materials_emissive_strength",
            "KHR_materials_unlit",
            "KHR_animation_pointer",
            "MSFT_lod",
        ],
        "extensions": {
            "KHR_lights_punctual": {
                "lights": [{"name": "Lamp", "type": "point", "color": [1.0, 0.95, 0.85], "intensity": 8.0}]
            }
        },
        "scene": 0,
        "scenes": [{"name": "Room", "nodes": [0, 1, CRATE, 7, 8, DATA]}],
        "nodes": nodes,
        "meshes": meshes,
        "materials": materials,
        "animations": animations,
        "accessors": b.accessors,
        "bufferViews": b.views,
        "buffers": [{"byteLength": 0}],
    }
    b.align()
    gltf["buffers"][0]["byteLength"] = len(b.bin)

    js = dumps(gltf).encode("utf-8")
    js += b" " * ((4 - len(js) % 4) % 4)
    binc = bytes(b.bin)
    total = 12 + 8 + len(js) + 8 + len(binc)
    return (
        struct.pack("<III", 0x46546C67, 2, total)
        + struct.pack("<II", len(js), 0x4E4F534A)
        + js
        + struct.pack("<II", len(binc), 0x004E4942)
        + binc
    )


def main(argv):
    out = argv[0] if argv else FIXTURE
    glb = build()
    if out == "-":
        sys.stdout.buffer.write(glb)
        return
    with open(out, "wb") as f:
        f.write(glb)
    print("wrote %s (%d bytes)" % (os.path.normpath(out), len(glb)))


if __name__ == "__main__":
    main(sys.argv[1:])
