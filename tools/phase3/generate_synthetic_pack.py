#!/usr/bin/env python3
"""Generate original, blocky Humanoid FBX fixtures for the Phase Three intake gate.

Requires Blender 4.x or the bpy wheel. These are validation fixtures, not final game art.
  blender -b --python tools/phase3/generate_synthetic_pack.py -- --output /tmp/phase3-pack
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import math
import os
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector

SCRIPT = Path(__file__).resolve()
REPO = SCRIPT.parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.phase3.prepare_characters import canonical_json, sha256_file  # noqa: E402

CLIP_FRAMES = {
    "idle": (1, 31), "walk": (33, 73), "run": (75, 107), "jump": (109, 129),
    "fall": (131, 151), "flight": (153, 193), "melee": (195, 215), "beam": (217, 257),
    "shield": (259, 299), "spit": (301, 321), "hit": (323, 335), "death": (337, 377),
}
LOOPING = {"idle", "walk", "run", "fall", "flight", "beam", "shield"}
FIXTURE_DATE = os.environ.get("SOURCE_DATE", "2026-12-12")
FIXTURE_TIMESTAMP = datetime.datetime(2026, 1, 1, tzinfo=datetime.timezone.utc)


def base_bones(scale: float = 1.0):
    # Blender Z-up; character faces -Y. Names intentionally exercise the auditor aliases.
    rows = [
        ("Hips", None, (0, 0, .95), (0, 0, 1.07)),
        ("Spine", "Hips", (0, 0, 1.07), (0, 0, 1.25)),
        ("Chest", "Spine", (0, 0, 1.25), (0, 0, 1.43)),
        ("Neck", "Chest", (0, 0, 1.43), (0, 0, 1.52)),
        ("Head", "Neck", (0, 0, 1.52), (0, 0, 1.86)),
        ("LeftArm", "Chest", (.16, 0, 1.40), (.48, 0, 1.40)),
        ("LeftForeArm", "LeftArm", (.48, 0, 1.40), (.76, 0, 1.40)),
        ("LeftHand", "LeftForeArm", (.76, 0, 1.40), (.92, 0, 1.40)),
        ("RightArm", "Chest", (-.16, 0, 1.40), (-.48, 0, 1.40)),
        ("RightForeArm", "RightArm", (-.48, 0, 1.40), (-.76, 0, 1.40)),
        ("RightHand", "RightForeArm", (-.76, 0, 1.40), (-.92, 0, 1.40)),
        ("LeftUpLeg", "Hips", (.11, 0, .95), (.12, 0, .53)),
        ("LeftLeg", "LeftUpLeg", (.12, 0, .53), (.12, 0, .12)),
        ("LeftFoot", "LeftLeg", (.12, 0, .12), (.12, -.22, .055)),
        ("RightUpLeg", "Hips", (-.11, 0, .95), (-.12, 0, .53)),
        ("RightLeg", "RightUpLeg", (-.12, 0, .53), (-.12, 0, .12)),
        ("RightFoot", "RightLeg", (-.12, 0, .12), (-.12, -.22, .055)),
    ]
    return [(name, parent, Vector(head) * scale, Vector(tail) * scale) for name, parent, head, tail in rows]


def material(name: str, color, metallic=0.0, roughness=.5, emission=None):
    result = bpy.data.materials.new(name)
    result.use_nodes = True
    result.diffuse_color = (*color, 1.0)
    shader = result.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1.0)
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    if emission:
        shader.inputs["Emission Color"].default_value = (*emission, 1.0)
        shader.inputs["Emission Strength"].default_value = 1.5
    return result


def build_rig(character_id: str, height: float, animated: bool = False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = "Library" if animated else f"Synthetic_{character_id}"
    scene.render.fps = 30
    scene.render.fps_base = 1.0
    scene.frame_start = 1
    scene.frame_end = 377
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scale = height / 1.9
    armature_data = bpy.data.armatures.new("HumanoidSkeleton")
    armature = bpy.data.objects.new("Humanoid", armature_data)
    scene.collection.objects.link(armature)
    bpy.context.view_layer.objects.active = armature
    armature.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bones = base_bones(scale)
    if character_id == "dnalien" and not animated:
        for index in range(4):
            angle = index * math.tau / 4
            head = Vector((math.cos(angle) * .08 * scale, -.15 * scale, (1.59 + math.sin(angle) * .06) * scale))
            tail = head + Vector((math.cos(angle) * .07 * scale, -.26 * scale, math.sin(angle) * .05 * scale))
            bones.append((f"Tentacle_{index}", "Head", head, tail))
    for name, parent, head, tail in bones:
        bone = armature_data.edit_bones.new(name)
        bone.head = head
        bone.tail = tail
        if parent:
            bone.parent = armature_data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    armature.select_set(False)

    palettes = {
        "ben": [("Jacket", (.04, .32, .11)), ("Skin", (.65, .40, .25)), ("Denim", (.04, .11, .23)), ("OmnitrixGlow", (.1, .8, .25))],
        "chromastone": [("CrystalPurple", (.27, .045, .43)), ("CrystalMagenta", (.72, .06, .38)), ("CrystalGlow", (.15, .85, .35))],
        "dnalien": [("DNAArmour", (.045, .075, .08)), ("DNASkin", (.42, .53, .14)), ("DNAAcid", (.55, .9, .08))],
    }
    materials = []
    for index, (name, color) in enumerate(palettes[character_id]):
        emission = color if "Glow" in name or "Acid" in name else None
        materials.append(material(name, color, .3 if character_id == "chromastone" else .05, .28 if "Crystal" in name else .55, emission))
    pieces = []
    if not animated:
        for index, (name, _parent, head, tail) in enumerate(bones):
            direction = tail - head
            length = direction.length
            is_hand_foot = "Hand" in name or "Foot" in name
            width = (.15 if is_hand_foot else .18 if "Leg" in name or "UpLeg" in name else .16) * scale
            depth = (.22 if "Foot" in name else width) * scale
            if name in {"Hips", "Spine", "Chest"}:
                width, depth = (.38 if name != "Chest" else .48) * scale, .25 * scale
            elif name == "Head":
                width, depth = .32 * scale, .31 * scale
            elif name.startswith("Tentacle"):
                width = depth = .055 * scale
            bpy.ops.mesh.primitive_cube_add(size=1.0, location=(head + tail) * .5)
            piece = bpy.context.object
            piece.name = "Skin_" + name
            piece.rotation_mode = "QUATERNION"
            piece.rotation_quaternion = direction.to_track_quat("Y", "Z")
            piece.scale = (width, length + width * .18, depth)
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
            piece.data.materials.append(materials[index % min(2, len(materials))])
            group = piece.vertex_groups.new(name=name)
            group.add(list(range(len(piece.data.vertices))), 1.0, "REPLACE")
            pieces.append(piece)
        bpy.ops.object.select_all(action="DESELECT")
        for piece in pieces:
            piece.select_set(True)
        bpy.context.view_layer.objects.active = pieces[0]
        bpy.ops.object.join()
        mesh_object = bpy.context.object
        mesh_object.name = f"{character_id}_SyntheticSkinnedMesh"
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        mesh_object.parent = armature
        modifier = mesh_object.modifiers.new("HumanoidSkin", "ARMATURE")
        modifier.object = armature
        mesh_object.select_set(False)

        socket_specs = [
            ("SOCKET_Muzzle", "Head" if character_id == "dnalien" else "RightHand",
             Vector((0, -.46, 1.60)) * scale if character_id == "dnalien" else Vector((-.98, -.08, 1.40)) * scale),
            ("SOCKET_Chest", "Chest", Vector((0, -.18, 1.32)) * scale),
            ("SOCKET_Omnitrix", "Chest" if character_id == "chromastone" else "LeftForeArm",
             Vector((0, -.20, 1.31)) * scale if character_id == "chromastone" else Vector((.65, -.04, 1.40)) * scale),
        ]
        for name, bone_name, position in socket_specs:
            socket = bpy.data.objects.new(name, None)
            scene.collection.objects.link(socket)
            socket.empty_display_size = .06 * scale
            socket.parent = armature
            socket.parent_type = "BONE"
            socket.parent_bone = bone_name
            socket.matrix_world = Matrix.Translation(position)
        if character_id != "dnalien":
            # A tiny UV-mapped emissive box gives the material converter an extra slot without textures.
            bpy.ops.mesh.primitive_cube_add(size=.10 * scale, location=(.65 * scale, -.08 * scale, 1.40 * scale))
            badge = bpy.context.object
            badge.name = "SyntheticBadge"
            badge.data.materials.append(materials[-1])
            badge.parent = armature
            badge.parent_type = "BONE"
            badge.parent_bone = "Chest" if character_id == "chromastone" else "LeftForeArm"
            badge.matrix_world = Matrix.Translation(
                Vector((0, -.20, 1.31)) * scale if character_id == "chromastone" else Vector((.65, -.08, 1.40)) * scale)
            bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
            badge.select_set(False)
    if animated:
        animate_library(armature)
    bpy.context.view_layer.update()
    return armature


def pose_value(role: str, bone: str, t: float) -> tuple[float, float, float]:
    wave = math.sin(t * math.tau)
    opposite = -wave
    legs = {"LeftUpLeg": wave, "RightUpLeg": opposite,
            "LeftArm": opposite * .65, "RightArm": wave * .65}
    if role in {"walk", "run"}:
        amount = .48 if role == "walk" else .78
        if bone in {"LeftUpLeg", "RightUpLeg"}:
            return (legs[bone] * amount, 0, 0)
        if bone == "LeftLeg":
            return (max(0.0, -wave) * amount, 0, 0)
        if bone == "RightLeg":
            return (max(0.0, wave) * amount, 0, 0)
        if bone in {"LeftArm", "RightArm"}:
            return (legs[bone] * amount, 0, 0)
    if role == "idle":
        return (math.sin(t * math.tau) * .035, 0, 0) if bone in {"Chest", "Head"} else (0, 0, 0)
    if role == "jump":
        crouch = math.sin(t * math.pi)
        return (crouch * .65, 0, 0) if bone in {"LeftLeg", "RightLeg"} else (0, 0, -crouch * .3)
    if role == "fall":
        return (.18, 0, .18 if bone.startswith("Left") else -.18) if "Arm" in bone else (0, 0, 0)
    if role == "flight":
        return (.35 + .04 * wave, 0, 0) if bone in {"Spine", "Chest"} else (0, 0, .08 * wave)
    if role == "melee" and bone in {"RightArm", "RightForeArm", "Chest"}:
        pulse = math.sin(t * math.pi)
        return (-pulse * .7, pulse * .3, -pulse * .6)
    if role == "beam" and bone in {"RightArm", "RightForeArm"}:
        return (-.55, 0, -.75 + wave * .025)
    if role == "shield" and ("Arm" in bone or "ForeArm" in bone):
        return (-.45, 0, .55 if bone.startswith("Left") else -.55)
    if role == "spit" and bone in {"Head", "Neck", "Chest"}:
        pulse = math.exp(-((t - .66) / .18) ** 2)
        return (-pulse * .32, 0, 0)
    if role == "hit" and bone in {"Spine", "Chest", "Head"}:
        return (-math.sin(t * math.pi) * .28, 0, 0)
    if role == "death":
        if bone == "Hips":
            return (t * 1.42, 0, t * .18)
        if "Arm" in bone:
            return (0, 0, t * (.35 if bone.startswith("Left") else -.35))
    return (0, 0, 0)


def animate_library(armature) -> None:
    for pose_bone in armature.pose.bones:
        pose_bone.rotation_mode = "XYZ"
    armature.animation_data_create()
    action = bpy.data.actions.new("Humanoid|Library")
    armature.animation_data.action = action
    for role, (first, last) in CLIP_FRAMES.items():
        frames = sorted({first, last, *range(first, last + 1, 4)})
        for frame in frames:
            t = (frame - first) / (last - first)
            for bone in armature.pose.bones:
                bone.rotation_euler = pose_value(role, bone.name, t)
                bone.keyframe_insert(data_path="rotation_euler", frame=frame, group=bone.name)
    if hasattr(action, "fcurves"):
        for curve in action.fcurves:
            for key in curve.keyframe_points:
                key.interpolation = "LINEAR"
    bpy.context.scene.frame_set(1)


def install_deterministic_fbx_exporter() -> None:
    """Replace Blender's salted Python hash IDs and wall-clock header for fixture reproducibility only."""
    from io_scene_fbx import export_fbx_bin, fbx_utils

    def stable_key_to_uuid(uuids, key):
        if isinstance(key, int) and 0 <= key < 2**63:
            uuid = key
        else:
            payload = repr(key).encode("utf-8")
            uuid = int.from_bytes(hashlib.blake2b(payload, digest_size=8, person=b"Ben10P3").digest(), "big") & (2**63 - 1)
        if uuid > int(1e9):
            shortened = uuid % int(1e9)
            if shortened not in uuids:
                uuid = shortened
        if uuid in uuids:
            increment = 1 if uuid < 2**62 else -1
            while uuid in uuids:
                uuid += increment
        return fbx_utils.UUID(uuid)

    original_header = export_fbx_bin.fbx_header_elements

    def deterministic_header(root, scene_data, time=None):
        return original_header(root, scene_data, FIXTURE_TIMESTAMP)

    fbx_utils._key_to_uuid = stable_key_to_uuid
    export_fbx_bin.fbx_header_elements = deterministic_header


def export_fbx(path: Path, armature, animated: bool) -> None:
    from io_scene_fbx import fbx_utils

    fbx_utils._keys_to_uuids.clear()
    fbx_utils._uuids_to_keys.clear()
    path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.context.scene.objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = armature
    kwargs = dict(
        filepath=str(path), use_selection=True, object_types={"ARMATURE", "EMPTY"} if animated else {"ARMATURE", "MESH", "EMPTY"},
        axis_forward="-Z", axis_up="Y", apply_unit_scale=True, use_space_transform=True,
        use_mesh_modifiers=True, add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
        path_mode="AUTO", embed_textures=False, bake_anim=animated,
    )
    if animated:
        kwargs.update(
            bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
            bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
            bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
        )
    bpy.ops.export_scene.fbx(**kwargs)


def rights(title: str) -> dict:
    today = datetime.date.fromisoformat(FIXTURE_DATE).isoformat()
    return {
        "title": title, "author": "3punch/Ben10 synthetic fixture generator",
        "source_url": "https://github.com/3punch/Ben10", "license": "CC0-1.0",
        "license_url": "https://creativecommons.org/publicdomain/zero/1.0/",
        "download_date": today, "reviewed_by": "Automated original-fixture gate", "reviewed_date": today,
        "status": "approved", "packaged_game_use_allowed": True, "modification_allowed": True,
        "raw_redistribution_allowed": True, "contains_actor_likeness": False,
        "ip_risk_acknowledged": True, "attribution": "No attribution required (CC0 synthetic validation fixture)",
        "modifications": "Generated procedurally from primitives for validation only; not final character art.",
        "third_party_notices": "None",
    }


def generate(output: Path) -> Path:
    install_deterministic_fbx_exporter()
    output.mkdir(parents=True, exist_ok=True)
    characters = []
    for cid, height in (("ben", 1.9), ("chromastone", 2.25), ("dnalien", 1.9)):
        relative = f"rigs/{cid}.fbx"
        armature = build_rig(cid, height)
        export_fbx(output / relative, armature, False)
        source_hash = sha256_file(output / relative)
        characters.append({
            "id": cid, "active": True,
            "source": {"file": relative, "sha256": source_hash, "audit": f"audits/rigs/{cid}.fbx.audit.json"},
            "rights": rights(f"Original synthetic {cid} rig"), "animation_set": "synthetic-humanoid",
            "target_height_m": height, "height_tolerance_m": .12, "max_texture_dimension": 1024,
            "procedural_omnitrix": cid != "dnalien",
            "budgets": {"max_triangles": 5000, "max_bones": 40, "max_materials": 8,
                        "max_skinned_meshes": 2, "max_texture_bytes": 1024 * 1024},
            "sockets": {
                "muzzle": {"explicit_name": "SOCKET_Muzzle", "bone": "Head" if cid == "dnalien" else "RightHand"},
                "chest": {"explicit_name": "SOCKET_Chest", "bone": "Chest"},
                "omnitrix": {"explicit_name": "SOCKET_Omnitrix", "bone": "Chest" if cid == "chromastone" else "LeftLowerArm"},
            },
            "materials": [{"match": "Crystal", "alpha_mode": "opaque", "metallic": .35, "smoothness": .86, "emission_strength": 1.0}],
        })
    animation_relative = "animations/library.fbx"
    armature = build_rig("ben", 1.9, animated=True)
    export_fbx(output / animation_relative, armature, True)
    animation_hash = sha256_file(output / animation_relative)
    clips = {
        role: {"file": animation_relative, "sha256": animation_hash, "audit": "audits/animations/library.fbx.audit.json",
               "take": "Library", "frames": list(frames), "loop": role in LOOPING,
               "release_time": .45 if role == "spit" else .25 if role == "melee" else 0.0}
        for role, frames in CLIP_FRAMES.items()
    }
    manifest = {
        "schema": 1, "pack_id": "phase3-synthetic-validation", "noncommercial_project": True,
        "characters": characters,
        "animation_sets": [{"id": "synthetic-humanoid", "avatar_rig": "ben", "rights": rights("Original synthetic clips"), "clips": clips}],
    }
    path = output / "character_pack.json"
    path.write_bytes(canonical_json(manifest))
    return path


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    args = parser.parse_args(argv)
    manifest = generate(args.output.resolve())
    print(json.dumps({"status": "GENERATED", "manifest": str(manifest), "scope": "Synthetic validation fixture; not final art"}, indent=2))


if __name__ == "__main__":
    main()
