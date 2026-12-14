#!/usr/bin/env python3
"""Register a validated Blender-edited B10P2MSH tile as an atomic LOD0 override."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import sys

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.phase2.build_city import payload_set_sha256
from tools.phase2.download_nyc import canonical_json
from tools.phase2.mesh import read_mesh_bytes


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--region", type=Path, required=True, help="Compiled region directory containing manifest.json")
    parser.add_argument("--tile", required=True, help="Tile ID, e.g. t_0_0")
    parser.add_argument("--mesh", type=Path, required=True, help="Blender-exported .b10mesh")
    parser.add_argument("--remove", action="store_true", help="Remove this tile's hero override")
    args = parser.parse_args(argv)
    manifest_path = args.region / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    tile = next((entry for entry in manifest.get("tiles", []) if entry.get("id") == args.tile), None)
    if tile is None:
        parser.error(f"Unknown tile {args.tile}")
    if not args.remove and not tile.get("building_ids"):
        parser.error("Cannot attach a building hero override to a road-only tile")
    destination = args.region / "heroes" / f"{args.tile}.b10mesh"
    if args.remove:
        previous = tile["files"].pop("hero", None)
        if previous and "mesh_payload_bytes" in manifest.get("statistics", {}):
            manifest["statistics"]["mesh_payload_bytes"] -= previous["bytes"]
        if destination.exists():
            destination.unlink()
        provenance_path = destination.with_suffix(".provenance.json")
        if provenance_path.exists():
            provenance_path.unlink()
    else:
        payload = args.mesh.read_bytes()
        parsed = read_mesh_bytes(payload)
        if parsed["vertex_count"] > 250_000:
            parser.error("Hero tile exceeds the 250k-vertex streaming budget")
        destination.parent.mkdir(parents=True, exist_ok=True)
        temp = destination.with_suffix(".tmp")
        temp.write_bytes(payload)
        temp.replace(destination)
        previous = tile["files"].get("hero")
        if "mesh_payload_bytes" in manifest.get("statistics", {}):
            manifest["statistics"]["mesh_payload_bytes"] += len(payload) - (previous["bytes"] if previous else 0)
        tile["files"]["hero"] = {
            "path": destination.relative_to(args.region).as_posix(),
            "bytes": len(payload),
            "sha256": hashlib.sha256(payload).hexdigest(),
            "vertices": parsed["vertex_count"],
            "triangles": parsed["index_count"] // 3,
            "source": "Blender-edited LOD0 hero override; collision remains the simplified surveyed footprint",
        }
        sidecar = args.mesh.with_suffix(".provenance.json")
        if sidecar.is_file():
            shutil.copyfile(sidecar, destination.with_suffix(".provenance.json"))
    manifest["payload_set_sha256"] = payload_set_sha256(manifest["tiles"])
    temp_manifest = manifest_path.with_suffix(".tmp")
    temp_manifest.write_bytes(canonical_json(manifest))
    temp_manifest.replace(manifest_path)
    print(f"{'removed' if args.remove else 'registered'} hero override: {args.tile}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
