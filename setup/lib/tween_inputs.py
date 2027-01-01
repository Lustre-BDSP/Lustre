"""Reject legacy vendor inputs before copying product or reference data."""
from pathlib import Path


STANDARD_ARCHIVE = "DOTween_1_3_055.zip"


def standard_archive(config):
    return Path(config.get("dotween") or Path.home() / "Downloads" / STANDARD_ARCHIVE)


LEGACY_ASSEMBLIES = {
    "dotweenpro.dll", "dotweenpro.scripts.dll", "dotweenproeditor.dll",
    "demilib.dll", "demieditor.dll",
}


def legacy_tween_input(name):
    name = name.lower().removesuffix(".bytes")
    return name in LEGACY_ASSEMBLIES or name in {"dotweenpro", "dotweenprosources"}


def reject_legacy_tween_inputs(root):
    for item in Path(root).rglob("*"):
        if legacy_tween_input(item.name):
            raise ValueError(f"legacy DOTween input in the free-only build: {item}")
