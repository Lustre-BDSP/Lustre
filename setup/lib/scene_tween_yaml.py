"""Migrate Unity YAML from the game's exported animation assets to the owned SceneTween fields.

The supported Switch binding codes and settings match the binary converter in Packs.cs. Field names are read from the
user's asset serialization. Object IDs, object references, easing curves and UnityEvent payloads are copied as YAML.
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


def migrate(document, kind):
    items = list(FIELD.finditer(document))
    fields = {m[1]: document[m.end():items[i + 1].start() if i + 1 < len(items) else len(document)]
              for i, m in enumerate(items)}
    if len(fields) != len(items):
        raise ValueError("duplicate serialized field")
    line = b"\r\n" if b"\r\n" in document[:document.find(b"\n") + 1] else b"\n"
    owned = {key: value for key, value in fields.items() if key in NATIVE_FIELDS}
    if b"m_EditorClassIdentifier" in owned:
        owned[b"m_EditorClassIdentifier"] = line
    if kind == SCENE_LIFECYCLE:
        if any(int(fields[key].strip()) for key in (b"preset", b"onEnableBehaviour", b"onDisableBehaviour")):
            raise ValueError("unverified activation settings")
    else:
        owned.update(animation(fields, line))
    return document[:items[0].start()] + b"".join(b"  " + key + b":" + (value if value.endswith(line) else value + line)
                                                   for key, value in owned.items())


def rewrite(raw, mapping):
    """Replace only the fields of the legacy MonoBehaviour documents; keep document IDs and links unchanged."""
    if not any(row.get("Migration") for row in mapping.values()):
        return raw
    headers = list(HEADER.finditer(raw))
    result, last = [], 0
    for i, header in enumerate(headers):
        if header[1] != b"114":
            continue
        end = headers[i + 1].start() if i + 1 < len(headers) else len(raw)
        document = raw[header.start():end]
        script = SCRIPT.search(document)
        if script is None:
            continue
        kind = mapping.get(script[1].decode(), {}).get("Migration")
        if not kind or header[3]:  # stripped instances inherit fields from the migrated prefab
            continue
        try:
            rewritten = migrate(document, kind)
        except (KeyError, ValueError) as error:
            raise ValueError(f"object {header[2].decode()} ({kind}): {error}") from error
        result.extend((raw[last:header.start()], rewritten))
        last = end
    return b"".join((*result, raw[last:]))
