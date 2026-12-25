"""Strict comparison of native asset-audit results with reviewed local allowances.

The allowances name assets by the sha256 of their path (the repository holds no game asset paths); a report's paths are hashed
the same way before the comparison."""
import hashlib
import re
from pathlib import Path, PurePosixPath

KINDS = {"prefab_missing": ".prefab", "scene_missing": ".unity", "scriptable_missing": ".asset", "pink_material": ".mat"}
HASH = re.compile(r"[0-9a-f]{64}")
TOTAL = re.compile(r"TOTAL prefabs (\d+) \(with missing scripts (\d+)\), scenes (\d+) \((\d+)\), ScriptableObjects missing script (\d+), pink materials (\d+)")


def _path(value, kind):
    if not isinstance(value, str):
        raise ValueError("Invalid audit asset path")
    parts = PurePosixPath(value).parts
    if (not value.startswith("Assets/") or "\\" in value or ":" in value or ".." in parts
            or PurePosixPath(value).as_posix() != value or not value.endswith(KINDS[kind])):
        raise ValueError("Invalid audit asset path: " + value)
    return value


def path_hash(path):
    return hashlib.sha256(path.encode("utf-8")).hexdigest()


def _hash(value):
    if not isinstance(value, str) or not HASH.fullmatch(value):
        raise ValueError("Invalid audit asset path hash")
    return value


def _expected(policy):
    if policy.get("Format") != 2:
        raise ValueError("Unsupported audit allowance policy")
    counts = policy["AssetCounts"]
    if any(type(counts.get(k)) is not int or counts[k] < 1 for k in ("Prefabs", "Scenes")):
        raise ValueError("Invalid reviewed asset counts")
    findings = set()
    for rule in policy["Rules"]:
        kind, count = rule["Kind"], rule["Count"]
        if (kind not in KINDS or type(count) is not int or count < 1
                or not isinstance(rule.get("Reason"), str) or not rule["Reason"].strip()
                or not isinstance(rule.get("PathHashes"), list) or not rule["PathHashes"]):
            raise ValueError("Invalid audit allowance rule")
        reported_type = rule.get("ReportedType", "")
        if kind == "scriptable_missing":
            if reported_type not in ("null", "MonoBehaviour", "ScriptableObject") or count != 1:
                raise ValueError("Invalid ScriptableObject allowance")
        elif reported_type or (kind == "pink_material" and count != 1):
            raise ValueError("Invalid audit allowance type or count")
        for digest in rule["PathHashes"]:
            finding = (kind, _hash(digest), count, reported_type)
            if finding in findings or any(f[:2] == finding[:2] for f in findings):
                raise ValueError("Duplicate audit allowance")
            findings.add(finding)
    return findings, counts


def parse_report(report):
    lines = [line for line in report.splitlines() if line.strip()]
    if len(lines) < 3 or not lines[0].startswith("BDSP full audit ") or lines[-1] != "BDSP_FULL_AUDIT_DONE":
        raise ValueError("Incomplete native asset audit report")
    total = TOTAL.fullmatch(lines[-2])
    if total is None:
        raise ValueError("Missing native asset audit totals")
    totals = tuple(map(int, total.groups()))
    findings = set()
    for line in lines[1:-2]:
        match = re.fullmatch(r"(PREFAB|SCENE) MISSING ([1-9]\d*) (Assets/.+)", line)
        if match:
            kind = "prefab_missing" if match[1] == "PREFAB" else "scene_missing"
            finding = (kind, _path(match[3], kind), int(match[2]), "")
        else:
            match = re.fullmatch(r"SO MISSING SCRIPT (Assets/.+) \(type (null|MonoBehaviour|ScriptableObject)\)", line)
            if match:
                finding = ("scriptable_missing", _path(match[1], "scriptable_missing"), 1, match[2])
            elif line.startswith("PINK "):
                finding = ("pink_material", _path(line[5:], "pink_material"), 1, "")
            else:
                raise ValueError("Unknown native audit row: " + line[:200])
        if finding in findings or any(f[:2] == finding[:2] for f in findings):
            raise ValueError("Duplicate native audit finding")
        findings.add(finding)
    actual_counts = tuple(sum(f[0] == kind for f in findings) for kind in KINDS)
    if actual_counts != (totals[1], totals[3], totals[4], totals[5]) or totals[1] > totals[0] or totals[3] > totals[2]:
        raise ValueError("Native audit totals disagree with its findings")
    return findings, totals


def file_stamp(path):
    """A receipt written this run must differ even when its filename is reused within the same minute."""
    path = Path(path)
    if not path.exists():
        return None
    info = path.stat()
    return info.st_mtime_ns, info.st_size, hashlib.sha256(path.read_bytes()).hexdigest()


def check_report(report, policy, allow_variable_prefabs=False):
    expected, counts = _expected(policy)
    findings, totals = parse_report(report)
    named = {(f[0], path_hash(f[1])) + f[2:]: f for f in findings}
    hashed = set(named)
    if hashed != expected:
        # a new finding shows its path (this machine's report); a gone one only its allowance hash
        messages = ["  NEW  " + str(named[f]) for f in sorted(hashed - expected)[:30]]
        messages += ["  GONE " + str(f) for f in sorted(expected - hashed)[:30]]
        raise ValueError("Asset audit differs from reviewed allowances:\n" + "\n".join(messages))
    if (not allow_variable_prefabs and totals[0] != counts["Prefabs"]) or totals[2] != counts["Scenes"]:
        raise ValueError("Native audit asset counts differ from reviewed counts")
    return {"Findings": len(findings), "Prefabs": totals[0], "Scenes": totals[2]}
