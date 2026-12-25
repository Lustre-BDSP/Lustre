"""The game's per-type MonoScript table, read from the builder's own export.

The generated-DLL cutover rebinds every scene/prefab/asset script reference from the exported script GUID to Unity's identity
of the same type in the generated game DLL. This table supplies the exported GUID -> type half, so the cutover needs no restored
game source in the project. The exporter writes one script per serialized game type under
ExportedProject/Assets/Scripts/<assembly>/, with the GUID every exported asset references (normalise keeps game types' GUIDs,
see script_identity.build_map). Only each .meta's GUID and the type's declared namespace and name are read
(script_identity.primary_type), never a body. The table is built at setup time and stays in the setup's private work folder.
"""
from pathlib import Path

from script_identity import meta_guid, primary_type

# the exported assemblies the generated game DLL holds (AssetAssistant, nn and DebugLog are flattened into it)
GAME_ASSEMBLIES = ("Assembly-CSharp", "AssetAssistant", "nn", "DebugLog")
# types the Editor keeps unbound although the generated DLL has them
UNBOUND = {
    # Switch-only Wwise platform settings: its constructor reads PlatformSettings fields the a23 Wwise integration lacks, and
    # its one asset (MonoBehaviour/Switch.asset) is a reviewed unresolved reference (setup/data/audit_allowances.json)
    "AkSwitchSettings",
}


def export_scripts(setup_work):
    return Path(setup_work) / "export" / "ExportedProject" / "Assets" / "Scripts"


def read(scripts):
    """[{Guid, Assembly, Targets: [full type name]}] for every exported game script; refuses an incomplete export."""
    scripts = Path(scripts)
    rows, seen = [], {}
    for assembly in GAME_ASSEMBLIES:
        root = scripts / assembly
        if not root.is_dir() or root.is_symlink():
            raise ValueError("Export lacks the game's script folder " + str(root) + " - run the export stage again")
        for meta in sorted(root.rglob("*.cs.meta")):
            if meta.is_symlink():
                raise ValueError("Exported script metadata is a symlink: " + str(meta))
            guid = meta_guid(meta).decode()
            if guid in seen:
                raise ValueError("Duplicate exported script GUID: %s and %s" % (seen[guid], meta))
            seen[guid] = meta
            full_type = primary_type(meta.with_suffix(""))
            if full_type not in UNBOUND:
                rows.append({"Guid": guid, "Assembly": assembly, "Targets": [full_type]})
    if not rows:
        raise ValueError("Export holds no game scripts: " + str(scripts))
    return rows


def binding_sources(rows, table):
    """The rows the cutover binds with: the table for every game script, `rows` (the disabled sources' own GUID/type rows:
    firstpass, DOTween Pro sources, this project's game-side code) for every other GUID."""
    guids = {row["Guid"] for row in table}
    return list(table) + [row for row in rows if row["Guid"] not in guids]
