"""Migrate Unity YAML from the game's exported animation assets to the owned SceneTween fields.

The supported Switch binding codes and settings match the binary converter in Packs.cs. Field names are read from the
user's asset serialization. Object references and other YAML data keep their identities. Prefab and UnityEvent changes are planned before writing.
"""
import re


SCENE_TWEEN = "Lustre.Animation.SceneTween"
SCENE_LIFECYCLE = "Lustre.Animation.SceneTweenLifecycle"
SOURCE_SCRIPTS = {
    SCENE_TWEEN: "Assets/Scripts/_Ours/Player/Animation/SceneTween.cs",
    SCENE_LIFECYCLE: "Assets/Scripts/_Ours/Player/Animation/SceneTweenLifecycle.cs",
}

# SceneTween.Property values, keyed by the observed animation, target and forced-target codes.
PROPERTIES = {
    (1, 5, 0): 0, (5, 11, 0): 1, (7, 2, 0): 2, (7, 3, 2): 2, (6, 3, 0): 3,
    (7, 3, 0): 4, (7, 3, 3): 4, (2, 11, 0): 5, (3, 11, 0): 6, (4, 11, 0): 7, (12, 5, 0): 8,
}
HEADER = re.compile(rb"(?m)^--- !u!(\d+) &(-?\d+)( stripped)?\r?$")
FIELD = re.compile(rb"(?m)^  ([A-Za-z_]\w*):")
SCRIPT = re.compile(rb"(?m)^  m_Script:[ \t]*\{fileID:[ \t]*11500000,[ \t]*guid:[ \t]*([0-9a-f]{32})"
                    rb"(?:,[ \t]*type:[ \t]*\d+)?\}[ \t]*\r?$")
REFERENCE = re.compile(rb"\{\s*fileID:\s*(-?\d+)(?:,\s*guid:\s*[0-9a-f]{32},\s*type:\s*\d+)?\s*\}")
NATIVE_FIELDS = {
    b"m_ObjectHideFlags", b"m_CorrespondingSourceObject", b"m_PrefabInstance", b"m_PrefabAsset",
    b"m_PrefabParentObject", b"m_PrefabInternal", b"m_GameObject", b"m_Enabled", b"m_EditorHideFlags",
    b"m_Script", b"m_Name", b"m_EditorClassIdentifier",
}
FIELDS = {
    b"subject": b"target", b"vectorDestination": b"endValueV3", b"opacityDestination": b"endValueFloat",
    b"colorDestination": b"endValueColor", b"seconds": b"duration", b"wait": b"delay", b"easing": b"easeType",
    b"easingCurve": b"easeCurve", b"rotationMode": b"optionalRotationMode", b"playOnStart": b"autoPlay",
    b"relative": b"isRelative", b"from": b"isFrom", b"unscaledTime": b"isIndependentUpdate", b"autoKill": b"autoKill",
    b"tweenId": b"id", b"loops": b"loops", b"loopType": b"loopType",
}


def animation(fields, line):
    def value(key):
        return fields[key].strip()

    def number(key):
        return int(value(key))

    def point(key):
        ref = REFERENCE.fullmatch(value(key))
        return ref is not None and int(ref[1]) != 0

    mode = tuple(number(key) for key in (b"animationType", b"targetType", b"forcedTargetType"))
    property_id = PROPERTIES.get(mode)
    if (property_id is None or (property_id in (0, 5) and number(b"optionalBool0"))
            or (property_id == 1 and not number(b"optionalBool0"))):
        raise ValueError(f"unverified animation kind or options {mode}")
    if (any(not number(key) for key in (b"isActive", b"isValid", b"tweenTargetIsTargetGO"))
            or any(number(key) for key in (b"isSpeedBased", b"useTargetAsV3", b"updateType"))):
        raise ValueError("unsupported timing or target settings")
    easing = number(b"easeType")
    if easing not in range(38) or number(b"loopType") not in range(3) or number(b"optionalRotationMode") not in range(4):
        raise ValueError("unknown standard DOTween enum value")
    for event in (b"hasOnStart", b"hasOnPlay", b"hasOnUpdate", b"hasOnStepComplete", b"hasOnTweenCreated"):
        if number(event):
            raise ValueError("unsupported UnityEvent " + event.decode())
    if not point(b"target") or (not number(b"targetIsSelf") and not point(b"targetGO")):
        raise ValueError("missing animation target")

    output = {new: fields[old] for new, old in FIELDS.items()}
    output[b"property"] = b" " + str(property_id).encode() + line
    output[b"useEasingCurve"] = b" 1" + line if easing == 37 else b" 0" + line
    if property_id == 1:
        scale = value(b"endValueFloat")
        output[b"vectorDestination"] = b" {x: %s, y: %s, z: %s}" % (scale, scale, scale) + line
    if property_id == 8:
        if number(b"isFrom") or number(b"isRelative") or number(b"optionalInt0") < 2:
            raise ValueError("unverified shake options")
        output[b"shakeVibrato"] = fields[b"optionalInt0"]
        output[b"shakeRandomness"] = fields[b"optionalFloat0"]
        output[b"shakeSnapping"] = fields[b"optionalBool0"]
    for flag, old, new in ((b"hasOnComplete", b"onComplete", b"completed"), (b"hasOnRewind", b"onRewind", b"rewound")):
        if number(flag):
            output[new] = fields[old]
    return output


CONTROLS = {
    b"DOComplete": b"Complete", b"DOKill": b"Stop", b"DOPlayBackwards": b"Reverse",
    b"DOPlayForward": b"Play", b"DORestart": b"Restart", b"DORewind": b"Rewind",
}
CALLBACK_TYPES = {
    b"DG.Tweening.DOTweenAnimation": SCENE_TWEEN, SCENE_TWEEN.encode(): SCENE_TWEEN,
    b"DG.Tweening.DOTweenVisualManager": SCENE_LIFECYCLE, SCENE_LIFECYCLE.encode(): SCENE_LIFECYCLE,
}
TARGET = re.compile(rb"(?m)^([ \t]*)- m_Target:[ \t]*(" + REFERENCE.pattern + rb")")
OVERRIDE = re.compile(rb"(?m)^([ \t]*)- target:[ \t]*(" + REFERENCE.pattern + rb")")
ORIGIN = re.compile(rb"(?m)^  m_CorrespondingSourceObject:[ \t]*(" + REFERENCE.pattern + rb")")
SOURCE_PREFAB = re.compile(rb"(?m)^  m_SourcePrefab:[ \t]*(" + REFERENCE.pattern + rb")")
OVERRIDE_FIELDS = {old: new for new, old in FIELDS.items()}


def documents(raw):
    headers = list(HEADER.finditer(raw))
    for i, header in enumerate(headers):
        end = headers[i + 1].start() if i + 1 < len(headers) else len(raw)
        yield header, end, raw[header.start():end]


def fields_of(document):
    items = list(FIELD.finditer(document))
    fields = {m[1]: document[m.end():items[i + 1].start() if i + 1 < len(items) else len(document)]
              for i, m in enumerate(items)}
    if len(fields) != len(items):
        raise ValueError("duplicate serialized field")
    return items, fields


class PrefabGraph:
    """Component identities from the pre-cutover YAML, including stripped proxies in prefab variants."""

    def __init__(self):
        self.by_guid, self.objects, self.instances = {}, {}, {}

    def add(self, relative, raw, scripts, guid=None):
        if guid:
            other = self.by_guid.setdefault(guid, relative)
            if other != relative:
                raise ValueError(f"{relative}: duplicate prefab GUID also used by {other}")
        records = self.objects[relative] = {}
        instances = self.instances[relative] = []
        for header, _, document in documents(raw):
            if header[1] == b"1001":
                prefab = SOURCE_PREFAB.search(document)
                if prefab:
                    guid = ref_guid(prefab[1])
                    if guid:
                        instances.append((int(header[2]), guid))
            script = SCRIPT.search(document) if header[1] == b"114" else None
            role, legacy = scripts.get(script[1], ("", False)) if script else ("", False)
            origin = ORIGIN.search(document) if header[3] else None
            fields = fields_of(document)[1] if legacy and not header[3] else None
            records[int(header[2])] = (role, legacy, fields, origin[1] if origin else None)

    def target(self, relative, reference):
        match = REFERENCE.fullmatch(reference)
        if not match or int(match[1]) == 0:
            return None
        guid = ref_guid(reference)
        source = self.by_guid.get(guid) if guid else relative
        return self._target(source, int(match[1]), set())

    def _target(self, source, file_id, visited):
        if source is None or source in visited:
            return None
        visited = visited | {source}
        record = self.objects.get(source, {}).get(file_id)
        if record is not None:
            role, legacy, fields, origin = record
            if origin:
                match = REFERENCE.fullmatch(origin)
                guid = ref_guid(origin)
                if match and guid:
                    inherited = self._target(self.by_guid.get(guid), int(match[1]), visited)
                    if inherited is not None:
                        return inherited
                if not role:
                    return None
            return role, legacy, fields

        # Unity derives inherited fileIDs by XOR with the PrefabInstance's local ID.
        # A saved variant need not write a stripped document for every inherited component.
        candidates = []
        for instance, guid in self.instances.get(source, ()):
            inherited = self._target(self.by_guid.get(guid), file_id ^ instance, visited)
            if inherited is not None:
                candidates.append(inherited)
        if len(candidates) > 1 and any(candidate[1] for candidate in candidates):
            raise ValueError(f"ambiguous inherited animation fileID {file_id}")
        return candidates[0] if len(candidates) == 1 else None


def ref_guid(reference):
    # The outer patterns also capture the full pointer. Its optional GUID is separate from the fileID.
    match = re.search(rb"guid:\s*([0-9a-f]{32})", reference)
    return match[1] if match else None


def scalar(block, name):
    return re.search(rb"(?m)^[ \t]*" + name + rb":[ \t]*([^\r\n]*?)[ \t]*\r?$", block)


def rewrite_event(raw, graph, relative, line):
    calls = list(TARGET.finditer(raw))
    out, last = [], 0
    for i, call in enumerate(calls):
        stop = calls[i + 1].start() if i + 1 < len(calls) else len(raw)
        body = raw[call.end():stop]
        target = graph.target(relative, call[2])
        state = scalar(body, b"m_CallState")
        if int(call[3]) == 0 or (state and state[1] == b"0"):
            continue
        typename = scalar(body, b"m_TargetAssemblyTypeName")
        name = typename[1].strip(bytes((39, 34))).split(b",")[0].strip() if typename else b""
        role = target[0] if target is not None else CALLBACK_TYPES.get(name, "")
        if role not in SOURCE_SCRIPTS:
            continue
        method = scalar(body, b"m_MethodName")
        if not method or not method[1]:
            continue
        original = method[1].strip(bytes((39, 34)))
        new = CONTROLS.get(original, original if original in CONTROLS.values() else None)
        mode = scalar(body, b"m_Mode")
        if role != SCENE_TWEEN or new is None or not mode or mode[1] not in (b"0", b"1"):
            raise ValueError("unsupported persistent callback on a migrated component: " + original.decode(errors="replace"))
        identity = b"Lustre.Animation.SceneTween, Lustre.Player"
        writes = [(method.start(1), method.end(1), new)]
        if typename:
            writes.append((typename.start(1), typename.end(1), identity))
        else:
            writes.append((method.start(), method.start(), call[1] + b"  m_TargetAssemblyTypeName: " + identity + line))
        out.extend((raw[last:call.end()], apply_edits(body, sorted(writes))))
        last = stop
    return b"".join((*out, raw[last:]))


def migrate(document, kind, graph=None, relative=None):
    items, fields = fields_of(document)
    line = b"\r\n" if b"\r\n" in document[:document.find(b"\n") + 1] else b"\n"
    owned = {key: value for key, value in fields.items() if key in NATIVE_FIELDS}
    if b"m_EditorClassIdentifier" in owned:
        owned[b"m_EditorClassIdentifier"] = line
    if kind == SCENE_LIFECYCLE:
        if any(int(fields[key].strip()) for key in (b"preset", b"onEnableBehaviour", b"onDisableBehaviour")):
            raise ValueError("unverified activation settings")
    else:
        migrated = animation(fields, line)
        if graph:
            for field in (b"completed", b"rewound"):
                if field in migrated:
                    migrated[field] = rewrite_event(migrated[field], graph, relative, line)
        owned.update(migrated)
    return document[:items[0].start()] + b"".join(b"  " + key + b":" + (value if value.endswith(line) else value + line)
                                                   for key, value in owned.items())


def override_paths(name, value, fields):
    field, separator, leaf = name.partition(b".")
    if field in NATIVE_FIELDS:
        if field in (b"m_Script", b"m_EditorClassIdentifier"):
            raise ValueError("unsupported scene tween identity override")
        return [(name, value)]
    if not fields or not all(key in fields for key in (b"animationType", b"targetType", b"forcedTargetType")):
        raise ValueError("missing inherited scene animation layout for " + name.decode())
    prop = PROPERTIES.get(tuple(int(fields[key].strip()) for key in (b"animationType", b"targetType", b"forcedTargetType")))
    if prop is None:
        raise ValueError("unverified inherited animation kind")
    if field in OVERRIDE_FIELDS:
        if separator and field not in (b"endValueV3", b"endValueColor", b"easeCurve"):
            raise ValueError("unsupported nested scene animation override " + name.decode())
        paths = [(OVERRIDE_FIELDS[field] + separator + leaf, value)]
        if field == b"easeType":
            easing = int(value)
            if easing not in range(38):
                raise ValueError("unknown standard DOTween enum value")
            paths.append((b"useEasingCurve", b"1" if easing == 37 else b"0"))
        if (field == b"loopType" and int(value) not in range(3)
                or field == b"optionalRotationMode" and int(value) not in range(4)):
            raise ValueError("unknown standard DOTween enum value")
        if prop == 1 and field == b"endValueFloat":
            paths.extend((b"vectorDestination." + axis, value) for axis in (b"x", b"y", b"z"))
        if (prop == 1 and field == b"endValueV3") or (prop == 8 and field in (b"isFrom", b"isRelative") and int(value)):
            raise ValueError("unsupported override for this animation kind: " + name.decode())
        return paths
    if prop == 8 and not separator:
        if field == b"optionalInt0" and int(value) >= 2:
            return [(b"shakeVibrato", value)]
        if field == b"optionalFloat0":
            return [(b"shakeRandomness", value)]
        if field == b"optionalBool0" and int(value) in (0, 1):
            return [(b"shakeSnapping", value)]
    raise ValueError("unsupported scene animation override " + name.decode())


def rewrite_overrides(document, graph, relative):
    changes = []
    for match in OVERRIDE.finditer(document):
        target = graph.target(relative, match[2])
        if target is None or not target[1]:
            continue
        indent = match[1] + b"  "
        tail = re.match(rb"\r?\n" + indent + rb"propertyPath:[ \t]*([^\r\n]*)\r?\n" + indent +
                        rb"value:[ \t]*([^\r\n]*)\r?\n" + indent + rb"objectReference:[ \t]*(" +
                        REFERENCE.pattern + rb")([ \t]*\r?\n|[ \t]*$)", document[match.end():])
        if not tail:
            raise ValueError("unreadable override on a migrated component")
        name, value = tail[1].strip(bytes((39, 34))), tail[2].strip()
        if name in NATIVE_FIELDS and name not in (b"m_Script", b"m_EditorClassIdentifier"):
            continue
        if target[0] == SCENE_LIFECYCLE:
            raise ValueError("unsupported scene lifecycle override " + name.decode())
        paths = override_paths(name, value, target[2])
        if len(paths) > 1 and int(tail[4]) != 0:
            raise ValueError("unexpected object reference on a scalar scene animation override")
        end = match.end() + tail.end()
        original = document[match.start():end]
        line = b"\r\n" if b"\r\n" in original else b"\n"
        rows = [original[:match.end() - match.start()] + line + indent + b"propertyPath: " + path + line
                + indent + b"value:" + (b" " + scalar_value if scalar_value else b"") + line
                + indent + b"objectReference: " + (tail[3] if i == 0 else b"{fileID: 0}") + line
                for i, (path, scalar_value) in enumerate(paths)]
        changes.append((match.start(), end, b"".join(rows)))
    return apply_edits(document, changes)


def apply_edits(raw, edits):
    result, last = [], 0
    for start, end, replacement in edits:
        if not last <= start <= end <= len(raw):
            raise ValueError("overlapping or invalid scene animation edits")
        result.extend((raw[last:start], replacement))
        last = end
    return b"".join((*result, raw[last:]))


def plan_edits(raw, mapping, graph=None, relative=""):
    kinds = {guid.encode(): (row["Migration"], True) for guid, row in mapping.items() if row.get("Migration")}
    if graph is None:
        if not kinds:
            return []
        graph = PrefabGraph()
        graph.add(relative, raw, kinds)
    edits = []
    for header, end, document in documents(raw):
        try:
            if header[1] == b"1001":
                rewritten = rewrite_overrides(document, graph, relative)
            elif header[1] == b"114" and not header[3]:
                script = SCRIPT.search(document)
                if script is None or script[1] not in kinds:
                    continue
                rewritten = migrate(document, kinds[script[1]][0], graph, relative)
            else:
                continue
        except (KeyError, ValueError) as error:
            raise ValueError(f"object {header[2].decode()}: {error}") from error
        if rewritten != document:
            edits.append((header.start(), end, rewritten))
    return edits


def rewrite(raw, mapping):
    return apply_edits(raw, plan_edits(raw, mapping))
