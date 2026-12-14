#!/usr/bin/env python3
"""Verify and atomically sync a large local NYC build into Unity StreamingAssets."""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import shutil
import sys

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.phase2.build_city import verify_output  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
ALLOWED = {"times-square", "manhattan"}


def sync_region(source: Path, name: str) -> tuple[Path, int]:
    if name not in ALLOWED:
        raise ValueError(f"Region name must be one of {sorted(ALLOWED)} to keep bulk data Git-ignored")
    source = source.resolve()
    destination_root = (ROOT / "Assets/StreamingAssets/PhaseTwo").resolve()
    destination = destination_root / name
    if source == destination or source in destination.parents or destination in source.parents:
        raise ValueError("Source and StreamingAssets destination must be separate, non-nested directories")
    manifest = verify_output(source)
    staging = destination_root / f".{name}.staging"
    backup = destination_root / f".{name}.backup"
    for path in (staging, backup):
        if path.exists():
            shutil.rmtree(path)
    destination_root.mkdir(parents=True, exist_ok=True)
    shutil.copytree(source, staging, ignore=shutil.ignore_patterns("*.meta", ".*"))
    verify_output(staging)
    payload_bytes = sum(path.stat().st_size for path in staging.rglob("*") if path.is_file())
    try:
        if destination.exists():
            destination.rename(backup)
        staging.rename(destination)
    except Exception:
        if not destination.exists() and backup.exists():
            backup.rename(destination)
        raise
    if backup.exists():
        shutil.rmtree(backup)
    print(json.dumps({
        "synced": str(destination.relative_to(ROOT)),
        "unity_region_folder": f"PhaseTwo/{name}",
        "web_query": f"nyc.html?region={name}",
        "region_id": manifest["region_id"],
        "buildings": manifest["statistics"]["compiled_buildings"],
        "tiles": len(manifest["tiles"]),
        "payload_mib": round(payload_bytes / (1024 * 1024), 2),
    }, indent=2))
    if payload_bytes > 1150 * 1024 * 1024:
        print("WARNING: city payload exceeds the provisional 1.15 GB final-game city budget.", file=sys.stderr)
    return destination, payload_bytes


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--name", choices=sorted(ALLOWED), required=True)
    args = parser.parse_args(argv)
    sync_region(args.input, args.name)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
