#!/usr/bin/env python3
"""Optional real-Blender mesh/GLB round-trip gate (requires Blender or the bpy wheel).

Example with Blender CLI:
  blender -b --python tools/phase2/validate_blender_roundtrip.py -- \
    --region Assets/StreamingAssets/PhaseTwo/times-square-sample --tile t_0_0
This validates geometry/export only; it is not a GPU material-render test.
"""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import shutil
import struct
import sys
from types import SimpleNamespace

import bpy
from mathutils import Vector

SCRIPT = Path(__file__).resolve()
REPO = SCRIPT.parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.phase2.blender_tile_bridge import to_blender, to_unity  # noqa: E402
from tools.phase2.build_city import verify_output  # noqa: E402
from tools.phase2.mesh import read_mesh_bytes  # noqa: E402
from tools.phase2.register_hero import main as register_hero  # noqa: E402


def triangle_centroids(parsed):
    result = Counter()
    positions, indices = parsed["positions"], parsed["indices"]
    for offset in range(0, len(indices), 3):
        ids = [indices[offset + k] * 3 for k in range(3)]
        centroid = tuple(round(sum(positions[index + axis] for index in ids) / 3.0, 3) for axis in range(3))
        result[centroid] += 1
    return result


def world_bounds(objects):
    points = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    return ([min(point[axis] for point in points) for axis in range(3)],
            [max(point[axis] for point in points) for axis in range(3)])


def read_glb_json(path: Path):
    payload = path.read_bytes()
    magic, version, length = struct.unpack_from("<4sII", payload)
    if magic != b"glTF" or version != 2 or length != len(payload):
        raise ValueError("Malformed GLB header")
    chunk_length, chunk_type = struct.unpack_from("<I4s", payload, 12)
    if chunk_type != b"JSON":
        raise ValueError("GLB first chunk is not JSON")
    return json.loads(payload[20:20 + chunk_length]), payload


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--region", type=Path, required=True)
    parser.add_argument("--tile", default="t_0_0")
    parser.add_argument("--work-dir", type=Path)
    parser.add_argument("--report", type=Path)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    args = parser.parse_args(argv)
    import tempfile
    temporary = None
    if args.work_dir:
        work = args.work_dir
        if work.exists():
            shutil.rmtree(work)
        work.mkdir(parents=True)
    else:
        temporary = tempfile.TemporaryDirectory(prefix="ben10-blender-gate-")
        work = Path(temporary.name)
    try:
        to_blender(SimpleNamespace(region=args.region, tile=args.tile, output_dir=work, save_blend=True))
        manifest = json.loads((args.region / "manifest.json").read_text(encoding="utf-8"))
        descriptor = next(tile for tile in manifest["tiles"] if tile["id"] == args.tile)
        source_record = descriptor["files"]["lod0"]
        original = read_mesh_bytes((args.region / source_record["path"]).read_bytes())
        bpy.ops.wm.open_mainfile(filepath=str(work / f"{args.tile}.blend"))
        base = next(obj for obj in bpy.context.scene.objects if obj.type == "MESH")
        roof_z = max(vertex.co.z for vertex in base.data.vertices)
        bpy.ops.mesh.primitive_cube_add(size=2.0, location=(0.0, 0.0, roof_z + 1.0))
        edit = bpy.context.active_object
        edit.name = "Validation_Rooftop_Unit_6x6x2m"
        edit.scale = (3.0, 3.0, 1.0)
        edit.data.materials.append(bpy.data.materials["P2_04_Roof"])
        base.select_set(True)
        edit.select_set(True)
        expected_min, expected_max = world_bounds([base, edit])
        to_unity(SimpleNamespace(output_dir=work, name=None))
        unity_path = work / f"{args.tile}.hero.b10mesh"
        glb_path = work / f"{args.tile}.hero.glb"
        exported = read_mesh_bytes(unity_path.read_bytes())
        if exported["index_count"] != original["index_count"] + 36:
            raise AssertionError("Rooftop edit did not add exactly 12 triangles")
        missing = triangle_centroids(original) - triangle_centroids(exported)
        if missing:
            raise AssertionError(f"Round-trip lost/altered {sum(missing.values())} source triangles")
        gltf, glb_payload = read_glb_json(glb_path)
        if len(gltf.get("meshes", [])) != 2:
            raise AssertionError("Expected base + edited mesh nodes in GLB")

        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=str(glb_path))
        imported = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
        actual_min, actual_max = world_bounds(imported)
        max_axis_error = max(abs(a - b) for a, b in zip(expected_min + expected_max, actual_min + actual_max))
        if max_axis_error > 0.001:
            raise AssertionError(f"GLB axis/bounds round-trip error {max_axis_error}m")

        region_copy = work / "registered-region"
        shutil.copytree(args.region, region_copy)
        if register_hero(["--region", str(region_copy), "--tile", args.tile, "--mesh", str(unity_path)]) != 0:
            raise AssertionError("Hero registration failed")
        verified = verify_output(region_copy)
        report = {
            "status": "PASS",
            "blender_version": bpy.app.version_string,
            "scope": "Headless geometry, .blend reopen, edit, B10P2MSH and glTF import/export; no GPU render",
            "tile": args.tile,
            "source_triangles": original["index_count"] // 3,
            "edited_triangles": exported["index_count"] // 3,
            "glb_bytes": len(glb_payload),
            "glb_sha256": hashlib.sha256(glb_payload).hexdigest(),
            "unity_sha256": hashlib.sha256(unity_path.read_bytes()).hexdigest(),
            "max_glb_world_bounds_error_m": max_axis_error,
            "registered_region_tiles": len(verified["tiles"]),
        }
        text = json.dumps(report, indent=2)
        print(text)
        if args.report:
            args.report.write_text(text + "\n", encoding="utf-8")
    finally:
        if temporary:
            temporary.cleanup()


if __name__ == "__main__":
    main()
