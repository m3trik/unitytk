# !/usr/bin/python
# coding=utf-8
"""DeliveryIndex -- a delivery's nodes and takes, as a plan names them.

A plan names nodes by their path in the delivery (``A|B|C``, from the file's top
level down) and clips by their take's name. This holds both, read alike from the
delivery's FBX (:meth:`from_fbx`, pythontk's ``FbxFile``: no DCC, no Unity), its GLB
(:meth:`from_glb`) or its USD (:meth:`from_usd`), several files as one (:meth:`merged`)
or handed in (:meth:`__init__`, from any other reader: Unity's imported hierarchy, a
test).

The objects a sheet's words can name are grouped by their **object name**: a node
name with its rig and layout suffixes taken off (``DOOR_GRP``, ``DOOR_LOC`` and
``DOOR_GEO`` are all the object ``DOOR``), each object standing for its **own node**:
the node of its chain named the object itself (``DOOR`` under its offset group
``DOOR_GRP``: the node a rig's takes move), where that holds every mesh of the chain,
else the top-most node of the chain, whose subtree is the object. Two
separate chains of one object name are two objects, which a phrase alone cannot
tell apart. That is the tolerant reading's (:meth:`DeliveryIndex.find`); a sheet in
cells names a node exactly (:meth:`DeliveryIndex.named`): its own name, the end of its
path, or a declared alias.
"""

import re
from bisect import bisect_left
from pathlib import Path
from typing import Any, Callable, Dict, Iterable, List, Mapping, Optional, Tuple, Union

#: Node-name endings that say how a node is built, not what it is: a chain's
#: group, geometry, pivot, rig and joints share its object's name.
SUFFIXES = (
    "GRP",
    "GROUP",
    "GEO",
    "GEOM",
    "MESH",
    "LOC",
    "PIVOT",
    "RIG",
    "JNT",
    "JOINT",
    "CTRL",
    "CTL",
    "SHAPE",
)

#: The channels whose change of value moves a node in a take.
MOTION = ("Lcl Translation", "Lcl Rotation", "Lcl Scaling", "Visibility")
#: The change of value under which a keyed channel holds still.
MOTION_TOLERANCE = 1e-5


class _Branches:
    """Node paths in the order that puts what stands at or under a node side by side, so that a
    subtree is found by bisection and no other path is read."""

    def __init__(self, paths: Iterable[str]):
        self._paths = tuple(paths)
        # "|" as the lowest character: a node's subtree comes before any name its own begins (A|B before AB).
        self._rows = sorted((p.replace("|", "\0"), n) for n, p in enumerate(self._paths))

    def under(self, top: str) -> List[str]:
        """The paths at *top* and under it, in the order they were given."""
        key = top.replace("|", "\0")
        start, end = bisect_left(self._rows, (key,)), bisect_left(self._rows, (key + "\1",))
        return [self._paths[n] for n in sorted(n for _, n in self._rows[start:end])]


class _DeliveryIndexInternal:
    """Internal helpers for :class:`DeliveryIndex`."""

    @staticmethod
    def _leaf(path: str) -> str:
        return path.rsplit("|", 1)[-1]

    @staticmethod
    def _is_carrier(path: str) -> bool:
        """Whether the node *path* is a carrier of the delivery's records (the scene's own, a module's
        ``NS:data_export``, an import's numbered copy): never an object a sheet names."""
        import pythontk as ptk

        return ptk.SceneStoreBase.is_carrier(path)

    def own_node(self, path: str) -> str:
        """The node that is the object of the chain *path* tops: the shallowest node at or under *path* named the
        object itself, ignoring case (``SCREWDRIVER`` in ``SCREWDRIVER_GRP``: the node a rig's takes move and a hand
        holds), where it holds every node under *path* that wears a material (none known: every one) and no take
        moves a node above it in the chain (``LCKR_DOOR_LOC``, the door's pivot, over ``LCKR_DOOR``: what moves is
        named, never a node under it); else *path*.

        Parameters:
            path: A node's path in this delivery: a chain's top (a group), or any node.
        """
        top = path
        obj = self.name_of(self._leaf(path))
        if not obj:
            return top
        wanted = obj.casefold()
        named = [p for p in self._nodes.under(top) if self._leaf(p).casefold() == wanted]
        if not named:
            return top
        node = own = min(named, key=lambda p: p.count("|"))
        if len(self._wearing.under(own)) < len(self._wearing.under(top)):
            return top
        while node != top:
            node = node.rpartition("|")[0]
            if node in self._moving:
                return top
        return own

    @classmethod
    def _top_most(cls, paths: List[str]) -> List[str]:
        """The paths of *paths* with no other of them above (one per chain)."""
        tops: List[str] = []
        known = set()
        for path in sorted(paths, key=lambda p: p.count("|")):
            above = path.rpartition("|")[0]
            while above and above not in known:
                above = above.rpartition("|")[0]
            if not above:
                tops.append(path)
                known.add(path)
        return tops

    @staticmethod
    def _records(fbx) -> Dict[str, str]:
        """``{channel: JSON text}`` the carriers' user properties hold, read with their paths: the
        scene's own carrier first, then a module's (``SceneStoreBase.is_carrier``), the first to hold
        a channel giving it."""
        import pythontk as ptk

        store = ptk.SceneStoreBase
        found = [
            item
            for item in fbx.user_property_items(paths=True)
            if store.is_carrier(item[0])
        ]
        found.sort(key=lambda item: not store.is_scene_carrier(item[0]))
        out: Dict[str, str] = {}
        for _, name, value in found:
            text = (
                value.decode("utf-8", "replace") if isinstance(value, bytes) else value
            )
            if isinstance(text, str):
                out.setdefault(name, text)
        return out

    @staticmethod
    def _specs() -> Tuple[Any, ...]:
        """The records a plan reads off a delivery, as ``SceneRecords`` declares them: the takes' shots
        (``animation``) and the lights' states (``render_effects``)."""
        import pythontk as ptk

        return (ptk.SceneRecords.SHOTS, ptk.SceneRecords.VISIBILITY)

    @classmethod
    def _accepted(cls, records: Mapping[str, Any]) -> Tuple[Dict[str, Any], List[str]]:
        """``({channel: record}, refusals)``: each record of *records* (``{channel: JSON text}``) this reads
        (:meth:`_specs`) that a reader reads, and a sentence with its fix for each one it refuses (not JSON, or of
        another version than ``SceneRecords`` declares): pythontk's ``SceneRecords.accepted``, the one decision
        and sentence of every reader, made once per record (:meth:`_read` reads what it accepts). The contract
        has its reader refuse such a record, so it is read as absent, and this says so (Unity's reader:
        ``UnitytkRecords.Read``). It is held to the shape its version declares, as Unity's generated reader holds
        it (a required field missing refuses the whole record there), so no step is planned from a record no
        import builds."""
        import pythontk as ptk

        read: Dict[str, Any] = {}
        refused: List[str] = []
        for spec in cls._specs():
            record, refusal = ptk.SceneRecords.accepted(spec, records.get(spec.key), reader="unitytk")
            if refusal:
                refused.append(refusal)
            elif record is not None:
                read[spec.key] = record
        return read, refused

    @staticmethod
    def _motion(
        read: Callable[[], Tuple[Dict[str, Tuple[str, ...]], List[Dict[str, Any]]]],
    ) -> Tuple[Dict[str, Tuple[str, ...]], List[Dict[str, Any]], List[str]]:
        """``(moved, jumps, issues)``: what each take moves and the takes that end on the next one's setup, as *read*
        gives them; where the file's keys cannot be read, neither, and the issue saying so."""
        try:
            return (*read(), [])
        except ValueError as exc:  # a malformed curve: nothing of the takes' motion can be told
            return (
                {},
                [],
                [
                    f"the delivery's keys cannot be read ({exc}): what each take moves and where it ends "
                    "are unchecked; export it again"
                ],
            )

    @classmethod
    def _moved(cls, keys, paths: List[str]) -> Dict[str, Tuple[str, ...]]:
        """``{take: node paths}`` each take moves: a keyed channel of :data:`MOTION` whose values differ, from
        *keys* (``FbxFile.take_keys``); ``{}`` where no take keys any (such a file states no motion)."""
        if not any(keys.values()):
            return {}
        by_leaf: Dict[str, List[str]] = {}
        for path in paths:
            by_leaf.setdefault(cls._leaf(path), []).append(path)
        out: Dict[str, Tuple[str, ...]] = {}
        for take, channels in keys.items():
            moving: Dict[str, None] = {}  # in the file's order, each name once
            for (target, _prop, _comp), curve in channels.items():
                values = [key[1] for key in curve]
                if values and max(values) - min(values) > MOTION_TOLERANCE:
                    moving[target.split("#", 1)[0]] = None
            # ``name#uid`` where names repeat: every node of that name.
            out[take] = tuple(dict.fromkeys(path for name in moving for path in by_leaf.get(name, ())))
        return out


class DeliveryIndex(_DeliveryIndexInternal):
    """A delivery's node paths and take names.

    Parameters:
        paths: Every node's path, ``|`` joined from the file's top level down.
        takes: The take (clip) names, in the file's order.
        name: The delivery's file name.
        descriptions: ``{take: description}`` where the delivery states them
            (its ``animation`` record).
        kinds: ``{path: node kind}`` where known (an FBX Model's: ``Mesh``,
            ``Null``, ``Camera``, ``LimbNode``).
        keyed: ``{step ID: (object name, behavior) pairs}`` the delivery's own build keyed into the
            step's takes (each Shot Manifest behaviors entry's ``mode``): a plan of the same sheet
            leaves them to the delivery.
        steps: ``{take: step ID}`` where the delivery records the step each take
            plays (its ``animation`` record's shot metadata).
        moved: ``{take: node paths}`` the nodes each take moves (a keyed
            transform or visibility whose value changes); a take absent from it
            moves what is not known.
        jumps: The takes that end on the next take's setup, as
            ``FbxFile.take_setup_jumps`` and ``GlbReader``'s report them (``{take,
            next, target, frame, shown, properties}``); none where the delivery was not read
            for them.
        aliases: ``{old name: new name}`` for renamed nodes: :meth:`find` reads
            an old name as its new one (what the sheet is read with names them).
        suffixes: The build suffixes an object name drops (:data:`SUFFIXES` if
            None): a project naming its nodes ``DOOR_MSH`` states ``["MSH"]``.
        issues: What the delivery could not be read for, each a sentence with its fix (its keys: then
            :attr:`moved` and :attr:`jumps` state nothing; a record of another version than
            ``SceneRecords`` declares: then nothing of it); a plan read against it carries them.
        worn: ``{path: material names}`` each node wears, where known.
        states: ``{material name: state names}`` the delivery's ``render_effects`` record gives a
            material's emission (its emissive group's states), by the name after the last ``:``.
    """

    def __init__(
        self,
        paths: Iterable[str],
        takes: Iterable[str] = (),
        name: str = "",
        descriptions: Optional[Mapping[str, str]] = None,
        kinds: Optional[Mapping[str, str]] = None,
        steps: Optional[Mapping[str, str]] = None,
        moved: Optional[Mapping[str, Iterable[str]]] = None,
        aliases: Optional[Mapping[str, str]] = None,
        suffixes: Optional[Iterable[str]] = None,
        jumps: Optional[Iterable[Mapping[str, Any]]] = None,
        keyed: Optional[Mapping[str, Iterable[Tuple[str, str]]]] = None,
        issues: Iterable[str] = (),
        worn: Optional[Mapping[str, Iterable[str]]] = None,
        states: Optional[Mapping[str, Iterable[str]]] = None,
    ):
        self.issues: Tuple[str, ...] = tuple(issues)
        self.worn: Dict[str, Tuple[str, ...]] = {p: tuple(m) for p, m in (worn or {}).items()}
        self.states: Dict[str, Tuple[str, ...]] = {
            str(m).rsplit(":", 1)[-1]: tuple(s) for m, s in (states or {}).items()
        }
        self.keyed: Dict[str, Tuple[Tuple[str, str], ...]] = {
            s: tuple((str(n).lower(), str(b)) for n, b in pairs)
            for s, pairs in (keyed or {}).items()
        }
        self.jumps: Tuple[Dict[str, Any], ...] = tuple(dict(j) for j in jumps or ())
        self.paths: Tuple[str, ...] = tuple(
            p for p in paths if p and not self._is_carrier(p)
        )
        self.takes: Tuple[str, ...] = tuple(takes)
        self.name = name
        self.descriptions: Dict[str, str] = dict(descriptions or {})
        self.kinds: Dict[str, str] = dict(kinds or {})
        self.steps: Dict[str, str] = dict(steps or {})
        self.moved: Dict[str, Tuple[str, ...]] = {
            t: tuple(p) for t, p in (moved or {}).items()
        }
        self.aliases: Dict[str, str] = dict(aliases or {})
        self.suffixes: Tuple[str, ...] = (
            tuple(suffixes) if suffixes is not None else SUFFIXES
        )
        self._suffix_rx = self._suffix_pattern(self.suffixes)
        self._moving = frozenset(p for nodes in self.moved.values() for p in nodes)  # what any take moves
        self._nodes, self._wearing = _Branches(self.paths), _Branches(self.worn)
        chains: Dict[str, List[str]] = {}
        for path in self.paths:
            chains.setdefault(self.name_of(path), []).append(path)
        self.objects: Dict[str, Tuple[str, ...]] = {
            obj: tuple(self.own_node(top) for top in self._top_most(found))
            for obj, found in chains.items()
            if obj
        }
        # Built once, so a name is looked up among the nodes that share its last name, never every path.
        self._known = frozenset(self.paths)
        self._by_leaf: Dict[str, List[str]] = {}
        for path in self.paths:
            self._by_leaf.setdefault(self._leaf(path).casefold(), []).append(path)
        self._by_object: Dict[str, List[str]] = {}
        for obj, tops in self.objects.items():
            self._by_object.setdefault(obj.casefold(), []).extend(tops)
        self._renamed = {old.casefold(): new for old, new in self.aliases.items()}
        # Each name a sheet may write for a node, as the delivery (or its aliases) spells it.
        self._spelled: Dict[str, List[str]] = {}
        for name in [self._leaf(p) for p in self.paths] + list(self.aliases):
            spelled = self._spelled.setdefault(name.casefold(), [])
            if name not in spelled:
                spelled.append(name)

    @classmethod
    def from_fbx(cls, path: Union[str, Path]) -> "DeliveryIndex":
        """Read *path*'s nodes, takes, what each take moves (its keys) and
        (where its ``animation`` record, of the version ``SceneRecords.SHOTS``
        declares, has them) the takes' descriptions and steps; a record of
        another version is read as absent and said in :attr:`issues`."""
        import pythontk as ptk

        fbx = ptk.FbxFile.load(
            str(path), raw_payloads=False
        )  # its media are never read here
        paths, kinds, by_id, materials = [], {}, {}, {}
        for record in fbx.iter_objects():
            if record.get("name") == "Material" and record.get("props"):
                materials[record["props"][0]] = fbx.object_name(record) or ""
            if record.get("name") != "Model":
                continue
            node = fbx.object_path(record)
            if not node:
                continue
            paths.append(node)
            if record.get("props"):
                by_id[record["props"][0]] = node
            props = record.get("props") or []
            if len(props) > 2 and isinstance(props[2], (bytes, str)):
                kind = (
                    props[2].decode("utf-8", "replace")
                    if isinstance(props[2], bytes)
                    else props[2]
                )
                kinds[node] = kind
        worn: Dict[str, List[str]] = {}
        for kind, child, parent, _prop in fbx.connections():
            if kind == "OO" and child in materials and parent in by_id:
                worn.setdefault(by_id[parent], []).append(materials[child])
        read, refused = cls._accepted(cls._records(fbx))
        moved, jumps, issues = cls._motion(lambda: (cls._moved(fbx.take_keys(MOTION), paths), fbx.take_setup_jumps()))
        return cls(
            paths,
            fbx.take_names(),
            Path(path).name,
            kinds=kinds,
            moved=moved,
            jumps=jumps,
            issues=[f"{Path(path).name}: {i}" for i in refused + issues],
            worn=worn,
            **cls._read(read),
        )

    @classmethod
    def _read(cls, read: Mapping[str, Any]) -> Dict[str, Any]:
        """What a delivery's records give a plan, as :meth:`__init__` takes it (``descriptions``, ``steps``,
        ``keyed``, ``states``): *read* is ``{channel: record}``, each record a reader has accepted
        already (:meth:`_accepted`, ``MeshConvert.glb_record``) -- one decision per record, never made again
        here; a record it lacks states nothing."""
        import pythontk as ptk

        descriptions: Dict[str, str] = {}
        steps: Dict[str, str] = {}
        keyed: Dict[str, List[Tuple[str, str]]] = {}
        shots = read.get(ptk.SceneRecords.SHOTS.key)
        for shot in (shots.get("shots") if isinstance(shots, dict) else None) or []:
            if not isinstance(shot, dict) or not shot.get("clip"):
                continue
            if shot.get("description"):
                descriptions[shot["clip"]] = shot["description"]
            metadata = shot.get("metadata") if isinstance(shot.get("metadata"), dict) else {}
            step = metadata.get("step")
            if isinstance(step, str) and step:
                legal = ptk.StrUtils.to_legal_name(step)
                steps[shot["clip"]] = legal
                # What the delivery's own build keyed into the step's takes, object by object
                # (each behaviors entry's mode): a plan of the same sheet leaves those to it.
                for entry in metadata.get("behaviors") or []:
                    if (
                        isinstance(entry, dict)
                        and entry.get("mode") == "key"
                        and entry.get("name")
                        and entry.get("behavior")
                    ):
                        keyed.setdefault(legal, []).append((entry["name"], entry["behavior"]))
        return {
            "descriptions": descriptions,
            "steps": steps,
            "keyed": keyed,
            "states": cls._states(read.get(ptk.SceneRecords.VISIBILITY.key)),
        }

    @staticmethod
    def _states(record: Any) -> Dict[str, Tuple[str, ...]]:
        """``{material: state names}`` the ``render_effects`` record *record* (as a reader accepted it; ``None``:
        none) gives each material's emission."""
        if not isinstance(record, dict):
            return {}
        out: Dict[str, Tuple[str, ...]] = {}
        for entry in record.get("materials") or []:
            if not isinstance(entry, dict) or not entry.get("material"):
                continue
            names = tuple(s["name"] for s in entry.get("states") or [] if isinstance(s, dict) and s.get("name"))
            if names:
                out[str(entry["material"])] = names
        return out

    @classmethod
    def from_glb(cls, path: Union[str, Path]) -> "DeliveryIndex":
        """Read a GLB as :meth:`from_fbx` reads its FBX, through pythontk's ``GlbReader``: its nodes by the same paths
        (a converter's root stands for the file's top level), a node holding a mesh a ``Mesh``, a camera a
        ``Camera``; its animations as the takes, what each moves and which end on the next one's setup; the materials
        each node wears. Its records give what an FBX's do (:meth:`_read`), each read -- and accepted, once -- where
        the GLB holds it (``MeshConvert.glb_record``: its ``data_export`` node's, else the converted carrier's); a
        record a reader refuses is read as absent and said in :attr:`issues`. A GLB states no frame rate, so a setup
        jump's frames are counted at the ``animation`` record's, else at 30 a second."""
        import pythontk as ptk

        reader = ptk.GlbReader.load(str(path))
        gltf = reader.gltf
        name = Path(path).name
        refused: List[str] = []
        read: Dict[str, Any] = {}
        for spec in cls._specs():
            record = ptk.MeshConvert.glb_record(gltf, spec, say=refused.append, reader="unitytk")
            if record is not None:
                read[spec.key] = record
        nodes = gltf.get("nodes") or []
        names = [n.get("name") or str(i) for i, n in enumerate(nodes)]
        materials = [m.get("name") or str(i) for i, m in enumerate(gltf.get("materials") or [])]
        paths, kinds, worn = {}, {}, {}
        for i, node in enumerate(nodes):
            chain, at = [names[i]], reader.parent_of(i)
            while at is not None and len(chain) <= len(nodes):
                chain.append(names[at])
                at = reader.parent_of(at)
            if chain[-1] == ptk.SceneRecords.GLB_CONVERTER_ROOT:
                chain.pop()
            if not chain:
                continue
            paths[i] = "|".join(reversed(chain))
            kinds[paths[i]] = "Mesh" if "mesh" in node else "Camera" if "camera" in node else "Null"
            if "mesh" in node:
                parts = gltf["meshes"][node["mesh"]].get("primitives") or []
                wears = dict.fromkeys(materials[p["material"]] for p in parts if "material" in p)
                if wears:
                    worn[paths[i]] = list(wears)
        takes = reader.animations()

        def motion():
            if not any(a.get("channels") for a in gltf.get("animations") or []):
                return {}, []
            moved: Dict[str, Dict[str, None]] = {}
            for i, take in enumerate(takes):  # glTF lets two animations share a name
                moved.setdefault(take, {}).update((paths[n], None) for n in reader.moving_nodes(i) if n in paths)
            shots = read.get(ptk.SceneRecords.SHOTS.key) or {}
            return {take: tuple(at) for take, at in moved.items()}, reader.take_setup_jumps(float(shots.get("fps") or 30.0))

        moved, jumps, issues = cls._motion(motion)
        return cls(
            list(paths.values()),
            takes,
            name,
            kinds=kinds,
            moved=moved,
            jumps=jumps,
            issues=[f"{name}: {i}" for i in refused + issues],
            worn=worn,
            **cls._read(read),
        )

    @classmethod
    def from_usd(cls, path: Union[str, Path]) -> "DeliveryIndex":
        """Read a USD (a ``.usdz`` package or a layer) as the GLB it converts to (``MeshConvert.usd_to_glb``, which
        needs ``usd-core``: ``pip install pythontk[usd]``), its shots the takes: :meth:`from_glb`."""
        import pythontk as ptk

        with ptk.TempArtifacts.scoped("unity_delivery") as temp:
            glb = ptk.MeshConvert.usd_to_glb(str(path), temp.path(extension=".glb"), lightmaps=False)
            index = cls.from_glb(glb)
        name = Path(path).name
        said = [name + issue[len(index.name) :] for issue in index.issues]
        return index._copy(name=name, issues=said)

    @classmethod
    def from_file(cls, path: Union[str, Path]) -> "DeliveryIndex":
        """:meth:`from_glb` for a ``.glb``, :meth:`from_usd` for a USD, else :meth:`from_fbx`."""
        import pythontk as ptk

        ending = Path(path).suffix.lower()
        if ending == ".glb":
            return cls.from_glb(path)
        return cls.from_usd(path) if ptk.GlbPipeline.reads_usd(str(path)) else cls.from_fbx(path)

    @staticmethod
    def _suffix_pattern(suffixes: Iterable[str]) -> "re.Pattern":
        words = (
            "|".join(re.escape(s.strip("_")) for s in suffixes if s.strip("_"))
            or "(?!)"
        )
        return re.compile(r"(?:_(?:%s)(?:_?\d+)?)+$" % words, re.I)

    @classmethod
    def object_name(cls, node: str, suffixes: Optional[Iterable[str]] = None) -> str:
        """*node*'s object name: its build suffixes off (``DOOR_GEO`` -> ``DOOR``).

        Parameters:
            node: A node's name or path.
            suffixes: The build suffixes (:data:`SUFFIXES` if None).
        """
        name = node.rsplit("|", 1)[-1].rsplit(":", 1)[-1]
        stripped = cls._suffix_pattern(SUFFIXES if suffixes is None else suffixes).sub(
            "", name
        )
        return stripped or name

    def name_of(self, node: str) -> str:
        """*node*'s object name by this delivery's own suffixes (:meth:`object_name`)."""
        name = node.rsplit("|", 1)[-1].rsplit(":", 1)[-1]
        return self._suffix_rx.sub("", name) or name

    def with_suffixes(self, suffixes: Iterable[str]) -> "DeliveryIndex":
        """This delivery grouped by other build *suffixes*: everything else kept.

        Parameters:
            suffixes: The build suffixes an object name drops.
        """
        return self._copy(suffixes=suffixes)

    def subset(self, paths: Iterable[str]) -> "DeliveryIndex":
        """The nodes of *paths* alone, as this delivery reads them: its build suffixes and renamed
        nodes kept (what a row's own names make of the delivery).

        Parameters:
            paths: Node paths of this delivery.
        """
        return self._copy(paths=paths)

    def _copy(self, **changed) -> "DeliveryIndex":
        """This index with *changed* constructor arguments, every other one kept."""
        args = dict(
            paths=self.paths,
            takes=self.takes,
            name=self.name,
            descriptions=self.descriptions,
            kinds=self.kinds,
            steps=self.steps,
            moved=self.moved,
            aliases=self.aliases,
            suffixes=self.suffixes,
            jumps=self.jumps,
            keyed=self.keyed,
            issues=self.issues,
            worn=self.worn,
            states=self.states,
        )
        args.update(changed)
        return type(self)(**args)

    def named(self, node: str) -> List[str]:
        """The paths *node* names exactly, as a sheet in cells names a node: a path as it stands, else a
        path's tail (``SOLENOID_LOC|PCB_LIGHTS_GRP``: each node whose path ends with those names,
        ``ptk.NodeNames.ends``), else a node's own name (a node and the nodes of its name inside it are one,
        the outermost), else what a renamed node's old name (:attr:`aliases`) now names. Names ignore case,
        and where several nodes answer, those spelled as written win (``bolt`` beside ``BOLT``); nothing is
        inferred (a build suffix is a name's own: ``DOOR`` names no ``DOOR_GRP``).

        Parameters:
            node: A name, a path's tail or a path.
        """
        return self._lookup(node, tolerant=False)

    def find(self, node: str) -> List[str]:
        """The object paths *node* names, the tolerant way a sheet of sentences and the converter read a name:
        :meth:`named`'s, else an object name (its build suffixes off, :meth:`name_of`) and every chain it
        heads; names ignoring case.

        Parameters:
            node: A name, an object name, a path's tail or a path.
        """
        return self._lookup(node, tolerant=True)

    def _lookup(self, node: str, tolerant: bool) -> List[str]:
        """:meth:`named` (*tolerant*: :meth:`find`), a renamed node's old name followed to its new one; a
        name met twice on the way (an alias cycle, which :class:`SheetInputs` refuses) names nothing."""
        seen = set()
        while node:
            found = self._exact(node) or (self._object(node) if tolerant else [])
            if found:
                return found
            seen.add(node.casefold())
            node = self._renamed.get(node.casefold(), "")
            if node.casefold() in seen:
                return []
        return []

    def _exact(self, node: str) -> List[str]:
        """The paths *node* names as a path, a path's tail or a node's own name (:meth:`named`, no alias)."""
        if node in self._known:
            return [node]
        names = [n for n in node.split("|") if n]
        if not names:
            return []
        candidates = self._by_leaf.get(names[-1].casefold(), [])
        if len(names) > 1:
            import pythontk as ptk

            wanted = "|".join(names).casefold()
            found = [p for p in candidates if ptk.NodeNames.ends(wanted, p.casefold().split("|"))]
            same = [p for p in found if p.split("|")[-len(names):] == names]
            return same or found
        same = [p for p in candidates if self._leaf(p) == node]
        return self._top_most(same or candidates)

    def _object(self, node: str) -> List[str]:
        """The own nodes of the chains whose object name *node* is (ignoring case; one spelled as written wins)."""
        if node in self.objects:
            return list(self.objects[node])
        return list(self._by_object.get(node.casefold(), []))

    def spelling(self, node: str) -> str:
        """*node* as the delivery spells it, where :meth:`named` found it by ignoring case alone
        (``bolt`` for ``BOLT``); empty where it is written as the delivery spells it, or names
        nothing. A DCC's tools tell names apart by case, so a sheet read by both writes it as
        the scene does."""
        if node in self._known:
            return ""
        if "|" in node:
            found = self.named(node)
            if len(found) != 1:
                return ""
            spelled = "|".join(found[0].split("|")[-len([n for n in node.split("|") if n]):])
            return "" if spelled == node.strip("|") else spelled
        own = self._spelled.get(node.casefold(), [])
        return "" if not own or node in own else own[0]

    def states_of(self, path: str) -> List[str]:
        """The states of the indicator light the node at *path* shows: those the delivery's ``render_effects``
        record gives the first material its subtree wears that has some (the node's own first, then the
        nodes under it in the file's order); empty where it gives none of them (the record absent, or a
        material with no states: Unity's build gives a track it makes the defaults).

        Parameters:
            path: A node's path in this delivery.
        """
        for node in [path] + self._nodes.under(path):
            for material in self.worn.get(node, ()):
                found = self.states.get(material.rsplit(":", 1)[-1])
                if found:
                    return list(found)
        return []

    def shortest(self, path: str) -> str:
        """The node at *path* as a sheet names it (what :meth:`named` reads back as it): its own name where no
        other node shares it, else the fewest trailing names of its path that no other node's
        path ends with (``SOLENOID_LOC|PCB_LIGHTS_GRP``), else the path.

        Parameters:
            path: A node's path in this delivery.
        """
        names = path.split("|")
        for n in range(1, len(names)):
            tail = "|".join(names[-n:])
            if self.named(tail) == [path]:
                return tail
        return path

    def arrows_at(
        self, path: str, pattern: Optional[str] = None, step: str = ""
    ) -> List[str]:
        """The authored arrows pointing at the node *path*: each object whose name *pattern* matches, its
        ``part`` group naming *path*'s object (renamed nodes read), by its own node; where the pattern
        has a ``step`` group, those for *step* first.

        Parameters:
            path: The node an arrow points at.
            pattern: The arrow names' regex, its ``part`` group the part (none: no arrow is known).
            step: The step's ID (legal-named), for a pattern with a ``step`` group.
        """
        import pythontk as ptk

        if not pattern:
            return []
        rx = re.compile(pattern)
        found: List[str] = []
        mine: List[str] = []
        for obj, tops in self.objects.items():
            match = rx.search(obj)
            part = match.groupdict().get("part") if match else None
            if not part or path not in self.find(part):
                continue
            found += tops
            said = match.groupdict().get("step")
            if (
                said
                and step
                and ptk.StrUtils.to_legal_name(said.upper()).startswith(step)
            ):
                mine += tops
        return mine or found

    @classmethod
    def merged(
        cls,
        indexes: Iterable["DeliveryIndex"],
        aliases: Optional[Mapping[str, str]] = None,
    ) -> "DeliveryIndex":
        """One delivery of several files: every file's nodes, takes (in the files' order), descriptions,
        kinds, steps, motion, take-end jumps, keyed behaviors, the materials each node wears, each material's
        states and issues; named by its files' names.

        Parameters:
            indexes: Each file's index (:meth:`from_fbx`).
            aliases: As :class:`DeliveryIndex`'s.
        """
        indexes = list(indexes)
        joined: Dict[str, Dict] = {
            "descriptions": {},
            "kinds": {},
            "steps": {},
            "moved": {},
            "keyed": {},
            "worn": {},
            "states": {},
        }
        for index in indexes:
            for key, into in joined.items():
                if key == "keyed":  # a step two files state entries for keeps both files'
                    for step, pairs in getattr(index, key).items():
                        into[step] = tuple(
                            dict.fromkeys(into.get(step, ()) + tuple(pairs))
                        )
                else:
                    into.update(getattr(index, key))
        return cls(
            [p for i in indexes for p in i.paths],
            [t for i in indexes for t in i.takes],
            ", ".join(i.name for i in indexes if i.name),
            aliases=aliases,
            suffixes=indexes[0].suffixes if indexes else None,
            jumps=[j for i in indexes for j in i.jumps],
            issues=[issue for i in indexes for issue in i.issues],
            **joined,
        )
