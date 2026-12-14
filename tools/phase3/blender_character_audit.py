#!/usr/bin/env python3
"""Blender 4.x headless FBX rig/animation auditor for Phase Three.

blender -b --python tools/phase3/blender_character_audit.py -- \
  --manifest RawAssets/Characters/character_pack.json

This inspects geometry and skeletons only; it does not claim a Unity/GPU visual pass.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path, PurePosixPath
import re
import sys

import bpy
from mathutils import Vector

SCRIPT = Path(__file__).resolve()
REPO = SCRIPT.parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.phase3.prepare_characters import (  # noqa: E402
    REQUIRED_BONES, atomic_write, canonical_json, needed_pack_entries, resolve_inside, sha256_file,
)

# Normalized source names -> Unity Humanoid slot. Explicit manifest bone_map overrides win.
ALIASES = {
    "Hips": ("hips", "pelvis", "hip", "rootpelvis"),
    "Spine": ("spine", "spine0", "spinebase"),
    "Chest": ("chest", "spine1", "spine01", "spinechest"),
    "UpperChest": ("upperchest", "spine2", "spine02"),
    "Neck": ("neck", "neck1"),
    "Head": ("head",),
    "LeftUpperArm": ("leftarm", "upperarml", "leftupperarm", "lupperarm", "shoulderl"),
    "LeftLowerArm": ("leftforearm", "forearml", "leftlowerarm", "lowerarml", "llowerarm"),
    "LeftHand": ("lefthand", "handl", "lhand"),
    "RightUpperArm": ("rightarm", "upperarmr", "rightupperarm", "rupperarm", "shoulderr"),
    "RightLowerArm": ("rightforearm", "forearmr", "rightlowerarm", "lowerarmr", "rlowerarm"),
    "RightHand": ("righthand", "handr", "rhand"),
    "LeftUpperLeg": ("leftupleg", "thighl", "leftupperleg", "upperlegl", "lthigh"),
    "LeftLowerLeg": ("leftleg", "shinl", "leftlowerleg", "lowerlegl", "lshin", "calfL".lower()),
    "LeftFoot": ("leftfoot", "footl", "lfoot"),
    "RightUpperLeg": ("rightupleg", "thighr", "rightupperleg", "upperlegr", "rthigh"),
    "RightLowerLeg": ("rightleg", "shinr", "rightlowerleg", "lowerlegr", "rshin", "calfr"),
    "RightFoot": ("rightfoot", "footr", "rfoot"),
    "LeftToes": ("lefttoebase", "toel", "lefttoes", "balll"),
    "RightToes": ("righttoebase", "toer", "righttoes", "ballr"),
    "LeftShoulder": ("leftshoulder", "claviclel", "shoulderclaviclel"),
    "RightShoulder": ("rightshoulder", "clavicler", "shoulderclavicler"),
}


def normalize_bone_name(name: str) -> str:
    leaf = name.split(":")[-1].split("|")[-1]
    leaf = re.sub(r"^(DEF|ORG|MCH)[-_]", "", leaf, flags=re.IGNORECASE)
    return re.sub(r"[^a-z0-9]", "", leaf.lower())


def map_humanoid_bones(bones, overrides=None) -> dict[str, str]:
    by_normalized = {}
    for bone in bones:
        by_normalized.setdefault(normalize_bone_name(bone.name), bone.name)
    result = {}
    for human_name, aliases in ALIASES.items():
        for alias in aliases:
            normalized = normalize_bone_name(alias)
            if normalized in by_normalized:
                result[human_name] = by_normalized[normalized]
                break
    for human_name, source_name in (overrides or {}).items():
        result[human_name] = source_name
    return result


def take_name(action_name: str) -> str:
    return action_name.split("|")[-1]


def stable_float(value: float) -> float:
    # FBX stores float32 and skin-bound rigs reconstruct a few ULPs differently from armature-only clips.
    # 1e-4 quantization (0.1 mm) tolerates that round-off while still hashing the actual bind pose.
    rounded = round(float(value), 4)
    return 0.0 if abs(rounded) < 0.00005 else rounded


def matrix_values(matrix) -> list[list[float]]:
    return [[stable_float(value) for value in row] for row in matrix]


def skeleton_signature(armature) -> str:
    """Hash hierarchy AND metric rest/bind transforms, not merely bone names."""
    rows = []
    for bone in armature.data.bones:
        relative = bone.parent.matrix_local.inverted() @ bone.matrix_local if bone.parent else bone.matrix_local
        rows.append([
            bone.name, bone.parent.name if bone.parent else "",
            [stable_float(v) for v in bone.head_local],
            [stable_float(v) for v in bone.tail_local],
            matrix_values(bone.matrix_local), matrix_values(relative), bool(bone.use_deform),
        ])
    rows.sort(key=lambda row: row[0])
    return hashlib.sha256(canonical_json(rows)).hexdigest()


def inspect_tpose(armature, bone_map: dict[str, str]) -> bool:
    scores = []
    for upper, lower in (("LeftUpperArm", "LeftLowerArm"), ("RightUpperArm", "RightLowerArm")):
        if upper not in bone_map or lower not in bone_map:
            return False
        bone = armature.data.bones.get(bone_map[upper])
        if bone is None:
            return False
        direction = (bone.tail_local - bone.head_local).normalized()
        # Blender rest space: Z up, lateral X. T-pose arms are predominantly horizontal X.
        scores.append(abs(direction.x) >= 0.62 and abs(direction.z) <= 0.42)
    return all(scores)


def world_mesh_bounds(mesh_objects, depsgraph):
    minimum = [math.inf, math.inf, math.inf]
    maximum = [-math.inf, -math.inf, -math.inf]
    found = False
    for obj in mesh_objects:
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        try:
            for vertex in mesh.vertices:
                point = obj.matrix_world @ vertex.co
                found = True
                for axis in range(3):
                    minimum[axis] = min(minimum[axis], point[axis])
                    maximum[axis] = max(maximum[axis], point[axis])
        finally:
            evaluated.to_mesh_clear()
    if not found:
        return [0.0] * 3, [0.0] * 3
    return [round(v, 5) for v in minimum], [round(v, 5) for v in maximum]


def activate_action(scene, armature, action) -> None:
    animation = armature.animation_data_create()
    for track in animation.nla_tracks:
        track.mute = True
    animation.action = action
    slots = getattr(action, "slots", None)
    if slots and len(slots) and hasattr(animation, "action_slot"):
        object_slots = [slot for slot in slots if getattr(slot, "target_id_type", "OBJECT") == "OBJECT"]
        animation.action_slot = (object_slots or list(slots))[0]
    bpy.context.view_layer.update()


def sample_pose(scene, armature, frame: float) -> dict:
    whole = math.floor(frame)
    scene.frame_set(whole, subframe=float(frame - whole))
    bpy.context.view_layer.update()
    result = {}
    for pose_bone in armature.pose.bones:
        world = armature.matrix_world @ pose_bone.matrix
        translation = world.to_translation()
        rotation = world.to_quaternion().normalized()
        values = list(translation) + list(rotation)
        if not all(math.isfinite(value) for value in values):
            raise RuntimeError(f"Non-finite pose transform at frame {frame}: {pose_bone.name}")
        result[pose_bone.name] = (translation.copy(), rotation)
    return result


def inspect_clip_requests(scene, armature, actions, requests, bone_map) -> list[dict]:
    if not requests:
        return []
    hips_name = bone_map.get("Hips")
    if not hips_name:
        raise RuntimeError("Animation audit requires a mapped Hips bone")
    results = []
    for request in sorted(requests, key=lambda item: item["request"]):
        take = request.get("take")
        if take is None:
            if len(actions) != 1:
                raise RuntimeError(f"{request['request']}: take is required for a multi-take FBX")
            take = next(iter(actions))
        if take not in actions:
            raise RuntimeError(f"{request['request']}: take {take!r} was not imported")
        action = actions[take]
        activate_action(scene, armature, action)
        first, last = (float(value) for value in request["frames"])
        count = max(4, min(33, int(math.ceil(last - first)) + 1))
        frames = [first + (last - first) * index / (count - 1) for index in range(count)]
        samples = [sample_pose(scene, armature, frame) for frame in frames]
        hips = [sample[hips_name][0] for sample in samples]
        planar_range = math.hypot(
            max(point.x for point in hips) - min(point.x for point in hips),
            max(point.y for point in hips) - min(point.y for point in hips),
        )
        vertical_range = max(point.z for point in hips) - min(point.z for point in hips)
        hips_start_rotation = samples[0][hips_name][1]
        up_start = (hips_start_rotation @ Vector((0.0, 1.0, 0.0))).normalized()
        forward_start = Vector((0.0, -1.0, 0.0))
        forward_start = (forward_start - up_start * forward_start.dot(up_start)).normalized()
        yaw_values = []
        for sample in samples:
            delta_world = sample[hips_name][1] @ hips_start_rotation.inverted()
            forward = delta_world @ forward_start
            yaw_values.append(math.degrees(math.atan2(forward.x, -forward.y)))
        reference_yaw = math.degrees(math.atan2(forward_start.x, -forward_start.y))
        yaw_range = max(abs((yaw - reference_yaw + 180.0) % 360.0 - 180.0) for yaw in yaw_values)
        pose_range_angle = 0.0
        for bone_name in samples[0]:
            first_rotation = samples[0][bone_name][1]
            for sample in samples[1:]:
                angle = first_rotation.rotation_difference(sample[bone_name][1]).angle
                pose_range_angle = max(pose_range_angle, math.degrees(min(angle, math.tau - angle)))
        seam_translation = 0.0
        seam_angle = 0.0
        if request.get("loop"):
            for bone_name in samples[0]:
                bone_start_position, bone_start_rotation = samples[0][bone_name]
                end_position, end_rotation = samples[-1][bone_name]
                seam_translation = max(seam_translation, (end_position - bone_start_position).length)
                angle = bone_start_rotation.rotation_difference(end_rotation).angle
                seam_angle = max(seam_angle, math.degrees(min(angle, math.tau - angle)))
        results.append({
            "request": request["request"], "role": request["role"], "take": take, "frames": [first, last],
            "loop": bool(request.get("loop")),
            "pose_range_max_angle_deg": round(pose_range_angle, 5),
            "loop_seam_max_translation_m": round(seam_translation, 6),
            "loop_seam_max_angle_deg": round(seam_angle, 5),
            "root_planar_range_m": round(planar_range, 6),
            "root_vertical_range_m": round(vertical_range, 6),
            "root_yaw_range_deg": round(yaw_range, 5),
            "sample_count": count,
        })
    scene.frame_set(scene.frame_start)
    return results


def audit_current_scene(source_path: Path, root: Path, relative: str, bone_overrides=None, clip_requests=None) -> dict:
    scene = bpy.context.scene
    scene.frame_set(scene.frame_start)
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    armatures = [obj for obj in scene.objects if obj.type == "ARMATURE"]
    mesh_objects = [obj for obj in scene.objects if obj.type == "MESH"]
    skinned = [obj for obj in mesh_objects if any(mod.type == "ARMATURE" for mod in obj.modifiers)]
    vertices = triangles = unweighted = non_normalized = max_influences = degenerate = without_uv = material_slots = 0
    for obj in mesh_objects:
        mesh = obj.data
        mesh.calc_loop_triangles()
        vertices += len(mesh.vertices)
        triangles += len(mesh.loop_triangles)
        degenerate += sum(1 for tri in mesh.loop_triangles if tri.area < 1e-12)
        if not mesh.uv_layers:
            without_uv += 1
        material_slots += sum(1 for slot in obj.material_slots if slot.material is not None)
        if obj in skinned:
            for vertex in mesh.vertices:
                weights = [group.weight for group in vertex.groups if group.weight > 1e-6]
                if not weights:
                    unweighted += 1
                max_influences = max(max_influences, len(weights))
                if weights and abs(sum(weights) - 1.0) > 0.02:
                    non_normalized += 1
    bones = armatures[0].data.bones if len(armatures) == 1 else []
    bone_map = map_humanoid_bones(bones, bone_overrides) if len(armatures) == 1 else {}
    minimum, maximum = world_mesh_bounds(skinned or mesh_objects, depsgraph)

    actions = []
    actions_by_take = {}
    seen_takes = set()
    for action in sorted(bpy.data.actions, key=lambda item: item.name):
        name = take_name(action.name)
        if name in seen_takes:
            raise RuntimeError(f"Duplicate FBX take name after Blender prefix cleanup: {name}")
        seen_takes.add(name)
        actions_by_take[name] = action
        start, end = (float(action.frame_range[0]), float(action.frame_range[1]))
        actions.append({
            "name": name, "blender_action": action.name,
            "frame_start": start, "frame_end": end,
            "seconds": round(max(0.0, end - start) / scene.render.fps, 5),
        })

    external = {}
    packed_bytes = 0
    missing = []
    for image in bpy.data.images:
        if image.users == 0 or image.source not in {"FILE", "TILED"}:
            continue
        if image.packed_file is not None:
            packed_bytes += int(image.packed_file.size)
            continue
        raw = image.filepath
        if not raw:
            continue
        candidate = Path(bpy.path.abspath(raw)).resolve()
        if not candidate.is_file():
            missing.append(raw)
            continue
        try:
            rel = candidate.relative_to(root.resolve()).as_posix()
        except ValueError as exc:
            raise RuntimeError(f"Texture escapes character pack root: {candidate}") from exc
        if rel not in external:
            external[rel] = {"path": rel, "sha256": sha256_file(candidate), "bytes": candidate.stat().st_size}
    clip_audits = inspect_clip_requests(scene, armatures[0], actions_by_take, clip_requests or [], bone_map) \
        if len(armatures) == 1 else []
    sockets = sorted(obj.name for obj in scene.objects if obj.name.startswith("SOCKET_"))
    non_uniform = []
    negative_scale = []
    for obj in scene.objects:
        scale = obj.matrix_world.to_scale()
        if min(scale) < 0:
            negative_scale.append(obj.name)
        if max(scale) - min(scale) > 0.002:
            non_uniform.append(obj.name)
    bone_list = [bone.name for bone in bones]
    report = {
        "schema": 1,
        "auditor": "blender_character_audit.py/1",
        "blender_version": bpy.app.version_string,
        "source_file": relative,
        "source_sha256": sha256_file(source_path),
        "source_bytes": source_path.stat().st_size,
        "coordinate_audit": "Blender Z-up world bounds; Unity FBX importer performs final axis conversion",
        "vertices": vertices,
        "triangles": triangles,
        "degenerate_triangles": degenerate,
        "meshes": len(mesh_objects),
        "meshes_without_uvs": without_uv,
        "skinned_meshes": len(skinned),
        "armatures": len(armatures),
        "bones": len(bone_list),
        "bone_names": bone_list,
        "skeleton_hash": skeleton_signature(armatures[0]) if len(armatures) == 1 else "",
        "humanoid_map": bone_map,
        "missing_humanoid_bones": [name for name in REQUIRED_BONES if name not in bone_map],
        "tpose_compatible": inspect_tpose(armatures[0], bone_map) if len(armatures) == 1 else False,
        "unweighted_vertices": unweighted,
        "non_normalized_vertices": non_normalized,
        "max_bone_influences": max_influences,
        "material_slots": material_slots,
        "material_names": sorted({slot.material.name for obj in mesh_objects for slot in obj.material_slots if slot.material}),
        "bounds_min_blender": minimum,
        "bounds_max_blender": maximum,
        "height_m": round(maximum[2] - minimum[2], 5),
        "fps": float(scene.render.fps) / float(scene.render.fps_base),
        "animations": actions,
        "clip_audits": clip_audits,
        "sockets": sockets,
        "external_textures": sorted(external.values(), key=lambda item: item["path"]),
        "packed_texture_count": sum(1 for image in bpy.data.images if image.users and image.packed_file is not None),
        "packed_texture_bytes": packed_bytes,
        "texture_bytes": packed_bytes + sum(item["bytes"] for item in external.values()),
        "missing_textures": sorted(missing),
        "non_uniform_scale_objects": non_uniform,
        "negative_scale_objects": negative_scale,
    }
    if non_uniform or negative_scale:
        report["warnings"] = ["Apply object scales before final import; Unity prefab normalization is uniform only."]
    return report


def audit_file(source_path: Path, root: Path, relative: str, bone_overrides=None, clip_requests=None) -> dict:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    # Preserve authored FBX frame numbers; Blender's default anim_offset=1 shifts every slice.
    bpy.ops.import_scene.fbx(filepath=str(source_path), use_anim=True, anim_offset=0.0)
    return audit_current_scene(source_path, root, relative, bone_overrides, clip_requests)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, required=True)
    parser.add_argument("--only", help="Optional single source relative path")
    parser.add_argument("--stamp-hashes", action="store_true",
                        help="After every audit passes, atomically fill active source SHA-256 fields; rights remain unchanged")
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    args = parser.parse_args(argv)
    if args.only and args.stamp_hashes:
        raise RuntimeError("--stamp-hashes requires a full-pack audit and cannot be combined with --only")
    manifest_path = args.manifest.resolve()
    root = manifest_path.parent
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    rigs, animation_sets = needed_pack_entries(manifest)
    jobs = {}
    for rig in rigs:
        source = rig["source"]
        relative = source["file"]
        overrides = rig.get("bone_map", {})
        key = (relative, source["audit"])
        if key in jobs and jobs[key]["overrides"] != overrides:
            raise RuntimeError(f"Conflicting bone_map overrides for shared audit {relative}")
        jobs[key] = {"label": rig["id"], "overrides": overrides, "clips": []}
    for animation_set in animation_sets:
        for role, clip in animation_set["clips"].items():
            key = (clip["file"], clip["audit"])
            job = jobs.setdefault(key, {"label": f"{animation_set['id']}.{role}", "overrides": None, "clips": []})
            if job["overrides"] is not None:
                raise RuntimeError(f"A rig source/audit cannot also be reused as an animation clip source: {key[0]}")
            job["clips"].append({
                "request": f"{animation_set['id']}.{role}", "role": role,
                "take": clip.get("take"), "frames": clip.get("frames", []), "loop": clip.get("loop", False),
            })
    reports = []
    for (relative, audit_relative), job in sorted(jobs.items()):
        if args.only and relative != args.only:
            continue
        label = job["label"]
        source_path = resolve_inside(root, relative, label)
        report = audit_file(source_path, root, relative, job["overrides"], job["clips"])
        output = resolve_inside(root, audit_relative, f"{label}.audit")
        atomic_write(output, canonical_json(report))
        reports.append({
            "source": relative, "audit": audit_relative, "triangles": report["triangles"],
            "bones": report["bones"], "height_m": report["height_m"], "takes": len(report["animations"]),
            "missing_bones": report["missing_humanoid_bones"], "warnings": report.get("warnings", []),
        })
        print(f"AUDIT {relative}: {report['triangles']} tris, {report['bones']} bones, {len(report['animations'])} takes -> {output}")
    if args.stamp_hashes:
        hashes = {relative: sha256_file(resolve_inside(root, relative, "hash-stamp")) for relative, _ in jobs}
        for rig in rigs:
            rig["source"]["sha256"] = hashes[rig["source"]["file"]]
        for animation_set in animation_sets:
            for clip in animation_set["clips"].values():
                clip["sha256"] = hashes[clip["file"]]
        atomic_write(manifest_path, canonical_json(manifest))
        print(f"STAMPED {len(hashes)} active source hashes into {manifest_path}; licence/review status was not changed")
    print(json.dumps({"status": "PASS", "blender": bpy.app.version_string,
                      "scope": "Geometry/rig audit only; no Unity/GPU render", "hashes_stamped": args.stamp_hashes,
                      "reports": reports}, indent=2))


if __name__ == "__main__":
    main()
