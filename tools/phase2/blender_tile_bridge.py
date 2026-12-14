#!/usr/bin/env python3
"""Blender 4.x bridge for NYC hero tiles (run inside Blender, not system Python).

Import a compiled tile:
  blender -b --python tools/phase2/blender_tile_bridge.py -- to-blender \
    --region Assets/StreamingAssets/PhaseTwo/times-square --tile t_0_0 \
    --output-dir RawAssets/Heroes/t_0_0 --save-blend
After editing/saving the .blend:
  blender -b RawAssets/Heroes/t_0_0/t_0_0.blend --python \
    tools/phase2/blender_tile_bridge.py -- to-unity --output-dir RawAssets/Heroes/t_0_0
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path
import re
import sys

import bpy

SCRIPT = Path(__file__).resolve()
REPO = SCRIPT.parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.phase2 import GENERATOR_VERSION  # noqa: E402
from tools.phase2.mesh import MeshAccumulator, read_mesh_bytes  # noqa: E402

MATERIAL_NAMES = [
    "Facade_0", "Facade_1", "Facade_2", "Facade_3", "Roof",
    "Asphalt", "LanePaint", "Sidewalk", "Storefront",
]
COLORS = [
    (0.42, 0.35, 0.29, 1), (0.48, 0.46, 0.41, 1), (0.22, 0.34, 0.42, 1),
    (0.16, 0.25, 0.34, 1), (0.22, 0.24, 0.28, 1), (0.055, 0.065, 0.08, 1),
    (0.85, 0.72, 0.32, 1), (0.29, 0.31, 0.34, 1), (0.12, 0.35, 0.32, 1),
]


def unity_to_blender(point, origin=(0.0, 0.0, 0.0)):
    # Proper rotation (+90 degrees around X), determinant +1: winding is preserved.
    return (point[0] - origin[0], -(point[2] - origin[2]), point[1] - origin[1])


def blender_to_unity(point, origin):
    return (point[0] + origin[0], point[2] + origin[1], -point[1] + origin[2])


def direction_to_blender(normal):
    return (normal[0], -normal[2], normal[1])


def direction_to_unity(normal):
    return (normal[0], normal[2], -normal[1])


def material_id(material, obj) -> int:
    value = material.get("phase2_material") if material else obj.get("phase2_material")
    if value is None and material:
        match = re.match(r"P2_(\d{2})_", material.name)
        value = int(match.group(1)) if match else 0
    result = int(value or 0)
    if not 0 <= result <= 8:
        raise ValueError(f"Invalid Phase Two material ID {result} on {obj.name}")
    return result


def create_materials():
    result = []
    for index, name in enumerate(MATERIAL_NAMES):
        material = bpy.data.materials.new(f"P2_{index:02d}_{name}")
        material.diffuse_color = COLORS[index]
        material.use_nodes = True
        shader = material.node_tree.nodes.get("Principled BSDF")
        if shader:
            shader.inputs["Base Color"].default_value = COLORS[index]
            shader.inputs["Roughness"].default_value = 0.72 if index >= 4 else 0.42
            shader.inputs["Metallic"].default_value = 0.35 if index in (2, 3, 8) else 0.0
        material["phase2_material"] = index
        result.append(material)
    return result


def to_blender(args) -> None:
    manifest_path = args.region / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    tile = next((entry for entry in manifest.get("tiles", []) if entry.get("id") == args.tile), None)
    if tile is None:
        raise ValueError(f"Unknown tile {args.tile}")
    record = tile["files"].get("hero") or tile["files"]["lod0"]
    source = args.region / record["path"]
    payload = source.read_bytes()
    if hashlib.sha256(payload).hexdigest() != record["sha256"]:
        raise ValueError("Source tile SHA-256 mismatch")
    parsed = read_mesh_bytes(payload)
    positions = parsed["positions"]
    normals = parsed["normals"]
    uvs = parsed["uvs"]
    origin = tuple(float(v) for v in tile["center"])
    vertices = [unity_to_blender(positions[i:i + 3], origin) for i in range(0, len(positions), 3)]
    blender_normals = [direction_to_blender(normals[i:i + 3]) for i in range(0, len(normals), 3)]
    faces = []
    face_materials = []
    for submesh in parsed["submeshes"]:
        for offset in range(submesh.first_index, submesh.first_index + submesh.index_count, 3):
            faces.append(tuple(int(parsed["indices"][offset + k]) for k in range(3)))
            face_materials.append(submesh.material)

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    mesh = bpy.data.meshes.new(args.tile + "_SurveyedBase")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    materials = create_materials()
    for material in materials:
        mesh.materials.append(material)
    for polygon, material_index in zip(mesh.polygons, face_materials):
        polygon.material_index = material_index
        polygon.use_smooth = False
    try:
        mesh.normals_split_custom_set_from_vertices(blender_normals)
    except (AttributeError, RuntimeError):
        pass
    uv_layer = mesh.uv_layers.new(name="UVMap")
    for loop in mesh.loops:
        vertex_index = loop.vertex_index * 2
        uv_layer.data[loop.index].uv = (uvs[vertex_index], uvs[vertex_index + 1])
    obj = bpy.data.objects.new(args.tile + "_HeroWorkspace", mesh)
    bpy.context.collection.objects.link(obj)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene["phase2_region_id"] = manifest["region_id"]
    scene["phase2_tile_id"] = args.tile
    scene["phase2_origin_unity"] = list(origin)
    scene["phase2_source_sha256"] = record["sha256"]
    scene["phase2_source_file"] = record["path"]
    scene["phase2_doitt_ids"] = json.dumps(tile.get("building_ids", []))
    scene["phase2_attribution"] = manifest.get("attribution", "NYC OTI, NYC Open Data")
    scene["phase2_generator_version"] = GENERATOR_VERSION
    args.output_dir.mkdir(parents=True, exist_ok=True)
    glb_path = args.output_dir / f"{args.tile}.base.glb"
    bpy.ops.export_scene.gltf(filepath=str(glb_path), export_format="GLB", export_yup=True, use_selection=True)
    if args.save_blend:
        bpy.ops.wm.save_as_mainfile(filepath=str(args.output_dir / f"{args.tile}.blend"))
    print(f"Imported {len(vertices)} vertices / {len(faces)} triangles; GLB: {glb_path}")


def to_unity(args) -> None:
    scene = bpy.context.scene
    origin = tuple(float(v) for v in scene.get("phase2_origin_unity", (0.0, 0.0, 0.0)))
    if len(origin) != 3:
        raise ValueError("Malformed phase2_origin_unity scene property")
    tile_id = str(scene.get("phase2_tile_id", args.name or "hero_tile"))
    name = args.name or f"{tile_id}.hero"
    selected = [obj for obj in bpy.context.selected_objects if obj.type == "MESH"]
    objects = selected or [obj for obj in scene.objects if obj.type == "MESH"]
    if not objects:
        raise ValueError("No mesh objects selected/found for hero export")
    depsgraph = bpy.context.evaluated_depsgraph_get()
    accumulator = MeshAccumulator()
    source_objects = []
    for obj in sorted(objects, key=lambda item: item.name):
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        try:
            mesh.calc_loop_triangles()
            world = evaluated.matrix_world
            normal_matrix = world.to_3x3().inverted().transposed()
            reverse = world.determinant() < 0.0
            uv_layer = mesh.uv_layers.active.data if mesh.uv_layers.active else None
            corner_normals = getattr(mesh, "corner_normals", None)
            for triangle in mesh.loop_triangles:
                mat = obj.material_slots[triangle.material_index].material if obj.material_slots and triangle.material_index < len(obj.material_slots) else None
                mid = material_id(mat, obj)
                ids = []
                for loop_index in triangle.loops:
                    loop = mesh.loops[loop_index]
                    vertex = mesh.vertices[loop.vertex_index]
                    world_position = world @ vertex.co
                    if corner_normals is not None:
                        local_normal = corner_normals[loop_index].vector
                    else:
                        local_normal = vertex.normal
                    world_normal = (normal_matrix @ local_normal).normalized()
                    position = blender_to_unity(world_position, origin)
                    normal = direction_to_unity(world_normal)
                    if not all(math.isfinite(v) for v in (*position, *normal)):
                        raise ValueError(f"Non-finite transform on {obj.name}")
                    uv = uv_layer[loop_index].uv if uv_layer is not None else (0.0, 0.0)
                    ids.append(accumulator.vertex(position, normal, uv))
                if reverse:
                    ids[1], ids[2] = ids[2], ids[1]
                accumulator.by_material.setdefault(mid, []).extend(ids)
            source_objects.append(obj.name)
        finally:
            evaluated.to_mesh_clear()
    if not accumulator.positions:
        raise ValueError("Hero export produced no triangles")
    args.output_dir.mkdir(parents=True, exist_ok=True)
    mesh_path = args.output_dir / f"{name}.b10mesh"
    accumulator.write(mesh_path)
    # Round-trip parse is mandatory before a Unity import is attempted.
    parsed = read_mesh_bytes(mesh_path.read_bytes())
    provenance = {
        "schema": 1,
        "tile_id": tile_id,
        "region_id": scene.get("phase2_region_id", "unknown"),
        "base_source_file": scene.get("phase2_source_file", "external Blender scene"),
        "base_source_sha256": scene.get("phase2_source_sha256"),
        "base_doitt_ids": json.loads(scene.get("phase2_doitt_ids", "[]")),
        "origin_unity_m": list(origin),
        "coordinate_roundtrip": "Unity (x,y,z) -> Blender (x,-z,y) -> Unity; determinant +1",
        "blender_version": bpy.app.version_string,
        "blender_objects": source_objects,
        "vertices": parsed["vertex_count"],
        "triangles": parsed["index_count"] // 3,
        "unity_sha256": hashlib.sha256(mesh_path.read_bytes()).hexdigest(),
        "exported_utc": datetime.now(timezone.utc).replace(microsecond=0).isoformat(),
        "attribution": scene.get("phase2_attribution", "NYC OTI, NYC Open Data"),
        "collision_notice": "Hero override changes rendering only unless collision is explicitly rebuilt.",
    }
    mesh_path.with_suffix(".provenance.json").write_text(json.dumps(provenance, indent=2) + "\n", encoding="utf-8")
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    glb_path = args.output_dir / f"{name}.glb"
    bpy.ops.export_scene.gltf(filepath=str(glb_path), export_format="GLB", export_yup=True, use_selection=True)
    print(f"Exported Unity {parsed['vertex_count']} vertices / {parsed['index_count'] // 3} triangles: {mesh_path}")
    print(f"Exported glTF binary: {glb_path}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)
    importer = subparsers.add_parser("to-blender")
    importer.add_argument("--region", type=Path, required=True)
    importer.add_argument("--tile", required=True)
    importer.add_argument("--output-dir", type=Path, required=True)
    importer.add_argument("--save-blend", action="store_true")
    exporter = subparsers.add_parser("to-unity")
    exporter.add_argument("--output-dir", type=Path, required=True)
    exporter.add_argument("--name")
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = parser.parse_args(argv)
    if args.command == "to-blender":
        to_blender(args)
    else:
        to_unity(args)


if __name__ == "__main__":
    main()
