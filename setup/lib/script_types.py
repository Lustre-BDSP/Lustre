"""The game's per-type MonoScript table, read from the builder's own export.

The generated-DLL cutover rebinds every scene/prefab/asset script reference from the exported script GUID to Unity's identity
of the same type in the generated game DLL. This table supplies the exported GUID -> type half, so the cutover needs no restored
game source in the project. The exporter writes one script per serialized game type under
ExportedProject/Assets/Scripts/<assembly>/, with the GUID every exported asset references (normalise keeps game types' GUIDs,
see script_identity.build_map). Only each .meta's GUID and the type's declared namespace and name are read
(script_identity.primary_type), never a body. The table is built at setup time and stays in the setup's private work folder.
"""
from pathlib import Path

from scene_tween_yaml import SCENE_LIFECYCLE, SCENE_TWEEN
from script_identity import meta_guid, primary_type

# the exported assemblies the generated game DLL holds (AssetAssistant, nn and DebugLog are flattened into it)
GAME_ASSEMBLIES = ("Assembly-CSharp", "AssetAssistant", "nn", "DebugLog")
LEGACY_ANIMATION = {
    ("Assembly-CSharp", "DG.Tweening.DOTweenAnimation"): SCENE_TWEEN,
    ("DOTweenPro", "DG.Tweening.DOTweenVisualManager"): SCENE_LIFECYCLE,
}
LEGACY_NAMES = {"DOTweenPath", "DOTweenVisualManager", "DOTweenAnimation"}
LEGACY_ASSEMBLIES = ("DOTweenPro", "DOTweenPro.Scripts", "DOTweenProEditor", "DemiLib", "DemiEditor")
# types the Editor keeps unbound although the generated DLL has them
UNBOUND = {
    # Switch-only Wwise platform settings: its constructor reads PlatformSettings fields the a23 Wwise integration lacks, and
    # its one asset (MonoBehaviour/Switch.asset) is a reviewed unresolved reference (setup/data/audit_allowances.json)
    "AkSwitchSettings",
}


def export_scripts(setup_work):
    return Path(setup_work) / "export" / "ExportedProject" / "Assets" / "Scripts"


def read(scripts, free=False):
    """[{Guid, Assembly, Targets: [full type name]}] for every exported game script; refuses an incomplete export.
    free: for a checkout with the free DOTween (tween_route.py). The components of DOTween Pro then name Lustre's own in their place."""
    scripts = Path(scripts)
    rows, seen = [], {}
    for assembly in (*GAME_ASSEMBLIES, *(LEGACY_ASSEMBLIES if free else ())):
        root = scripts / assembly
        vendor_export = assembly in LEGACY_ASSEMBLIES
        if vendor_export and not root.exists() and not root.is_symlink():
            continue
        if not root.is_dir() or root.is_symlink():
            raise ValueError("Export lacks the game's script folder " + str(root) + " - run the export stage again")
        for meta in sorted(root.rglob("*.cs.meta")):
            if meta.is_symlink():
                raise ValueError("Exported script metadata is a symlink: " + str(meta))
            source = meta.with_suffix("")
            legacy = free and source.stem in LEGACY_NAMES and source.relative_to(root).parts[:-1] == ("DG", "Tweening")
            guid = meta_guid(meta).decode()
            if guid in seen:
                raise ValueError("Duplicate exported script GUID: %s and %s" % (seen[guid], meta))
            seen[guid] = meta
            # The export path and .meta identify the known legacy asset scripts. Never open those C# exports.
            if vendor_export or legacy:
                full_type = ".".join(source.relative_to(root).with_suffix("").parts)
            else:
                full_type = primary_type(source)
            if full_type not in UNBOUND:
                destination = LEGACY_ANIMATION.get((assembly, full_type)) if free else None
                targets = [] if vendor_export or legacy else [full_type]
                row = {"Guid": guid, "Assembly": assembly, "Targets": targets}
                if destination:
                    row.update(Targets=[destination], Migration=destination)
                rows.append(row)
    if not rows:
        raise ValueError("Export holds no game scripts: " + str(scripts))
    return rows


def binding_sources(rows, table):
    """The rows the cutover binds with: the table for every game script, `rows` (the disabled sources' own GUID/type rows:
    firstpass, DOTween Pro sources, this project's game-side code) for every other GUID."""
    guids = {row["Guid"] for row in table}
    return list(table) + [row for row in rows if row["Guid"] not in guids]
