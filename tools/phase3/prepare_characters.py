#!/usr/bin/env python3
"""Validate an approved local FBX character pack and emit Unity's deterministic import plan.

No model is downloaded or copied by this command. Sources stay in RawAssets/Characters;
Unity's Editor importer later stages them into git-ignored Assets/Generated/Characters.
"""
from __future__ import annotations

import argparse
from datetime import date
import hashlib
import json
import math
from pathlib import Path, PurePosixPath
import re
import sys

SCHEMA = 1
CHARACTER_IDS = {"ben", "chromastone", "dnalien"}
LOOPING_CLIPS = {"idle", "walk", "run", "fall", "flight", "beam", "shield"}
ONE_SHOT_CLIPS = {"jump", "melee", "spit", "hit", "death"}
KNOWN_CLIPS = LOOPING_CLIPS | ONE_SHOT_CLIPS
CORE_CLIPS = ("idle", "walk", "run", "jump", "fall", "hit", "death")
CHARACTER_CLIPS = {
    "ben": ("melee",),
    "chromastone": ("flight", "beam", "shield"),
    "dnalien": ("melee", "spit"),
}
REQUIRED_BONES = (
    "Hips", "Spine", "Chest", "Neck", "Head",
    "LeftUpperArm", "LeftLowerArm", "LeftHand",
    "RightUpperArm", "RightLowerArm", "RightHand",
    "LeftUpperLeg", "LeftLowerLeg", "LeftFoot",
    "RightUpperLeg", "RightLowerLeg", "RightFoot",
)
ALLOWED_LICENSES = {
    "CC0-1.0", "CC-BY-3.0", "CC-BY-4.0", "Mixamo-EULA",
    "Unity-Asset-Store-EULA", "Custom-Approved",
}
VALID_SOCKET_BONES = set(REQUIRED_BONES) | {"UpperChest", "LeftToes", "RightToes"}
PACK_ID = re.compile(r"^[a-z0-9][a-z0-9-]{1,47}$")
SHA256 = re.compile(r"^[0-9a-f]{64}$")
MAX_RIG_BYTES = 128 * 1024 * 1024
MAX_ANIMATION_BYTES = 256 * 1024 * 1024
MAX_PACK_BYTES = 768 * 1024 * 1024


class CharacterPackError(ValueError):
    """A user-actionable manifest, rights, source, or rig-contract error."""


def canonical_json(value) -> bytes:
    return (json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":"), allow_nan=False) + "\n").encode("utf-8")


def strict_json_loads(payload: str | bytes):
    def reject_constant(constant: str):
        raise ValueError(f"non-finite JSON number {constant!r} is not allowed")

    return json.loads(payload, parse_constant=reject_constant)


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def audit_path_for(relative_file: str) -> str:
    return (PurePosixPath("audits") / f"{relative_file}.audit.json").as_posix()


def safe_relative(value: str, label: str) -> str:
    if not isinstance(value, str) or not value or "\\" in value or "\0" in value:
        raise CharacterPackError(f"{label}: expected a non-empty POSIX relative path")
    path = PurePosixPath(value)
    if path.is_absolute() or any(part in ("", ".", "..") for part in path.parts):
        raise CharacterPackError(f"{label}: unsafe path {value!r}")
    return path.as_posix()


def resolve_inside(root: Path, relative: str, label: str) -> Path:
    relative = safe_relative(relative, label)
    root = root.resolve()
    candidate = (root / relative).resolve()
    if root not in candidate.parents:
        raise CharacterPackError(f"{label}: path escapes character pack root")
    return candidate


def required_clips(character_id: str) -> tuple[str, ...]:
    return CORE_CLIPS + CHARACTER_CLIPS[character_id]


def needed_pack_entries(manifest: dict) -> tuple[list[dict], list[dict]]:
    """Return rigs needed for activation/avatars and animation sets referenced by active rigs."""
    characters = manifest.get("characters")
    sets = manifest.get("animation_sets")
    if not isinstance(characters, list) or not isinstance(sets, list):
        raise CharacterPackError("characters and animation_sets must be arrays")
    by_id = {}
    for character in characters:
        if not isinstance(character, dict) or character.get("id") not in CHARACTER_IDS:
            raise CharacterPackError(f"Unknown/malformed character id: {character!r}")
        cid = character["id"]
        if cid in by_id:
            raise CharacterPackError(f"Duplicate character id: {cid}")
        by_id[cid] = character
    sets_by_id = {}
    for animation_set in sets:
        if not isinstance(animation_set, dict) or not isinstance(animation_set.get("id"), str):
            raise CharacterPackError("Every animation set needs a string id")
        sid = animation_set["id"]
        if not PACK_ID.fullmatch(sid) or sid in sets_by_id:
            raise CharacterPackError(f"Invalid/duplicate animation set id: {sid}")
        sets_by_id[sid] = animation_set
    active = [c for c in characters if c.get("active", False)]
    referenced_sets = []
    needed_rigs = {c["id"]: c for c in active}
    for character in active:
        sid = character.get("animation_set")
        if sid not in sets_by_id:
            raise CharacterPackError(f"{character['id']}: unknown animation_set {sid!r}")
        animation_set = sets_by_id[sid]
        if animation_set not in referenced_sets:
            referenced_sets.append(animation_set)
        avatar_rig = animation_set.get("avatar_rig")
        if avatar_rig not in by_id:
            raise CharacterPackError(f"{sid}: unknown avatar_rig {avatar_rig!r}")
        needed_rigs[avatar_rig] = by_id[avatar_rig]
    return [needed_rigs[key] for key in sorted(needed_rigs)], referenced_sets


def validate_rights(rights: dict, label: str) -> None:
    if not isinstance(rights, dict):
        raise CharacterPackError(f"{label}: rights record is missing")
    required_text = ("title", "author", "source_url", "license", "license_url", "download_date",
                     "reviewed_by", "reviewed_date", "modifications")
    for key in required_text:
        if not isinstance(rights.get(key), str) or not rights[key].strip():
            raise CharacterPackError(f"{label}: rights.{key} is required")
    for key in ("source_url", "license_url"):
        if not rights[key].startswith("https://"):
            raise CharacterPackError(f"{label}: rights.{key} must be an https URL")
    for key in ("download_date", "reviewed_date"):
        try:
            parsed = date.fromisoformat(rights[key])
        except ValueError as exc:
            raise CharacterPackError(f"{label}: rights.{key} must be YYYY-MM-DD") from exc
        if parsed > date.today():
            raise CharacterPackError(f"{label}: rights.{key} cannot be in the future")
    if rights.get("status") != "approved":
        raise CharacterPackError(f"{label}: licence status must be 'approved' after manual review")
    if rights["license"] not in ALLOWED_LICENSES:
        raise CharacterPackError(f"{label}: licence {rights['license']!r} is not on the accepted packaged-game policy list")
    for key in ("packaged_game_use_allowed", "modification_allowed", "ip_risk_acknowledged"):
        if rights.get(key) is not True:
            raise CharacterPackError(f"{label}: rights.{key} must be true")
    if not isinstance(rights.get("raw_redistribution_allowed"), bool):
        raise CharacterPackError(f"{label}: rights.raw_redistribution_allowed must be explicitly true or false")
    if rights.get("contains_actor_likeness") is not False:
        raise CharacterPackError(f"{label}: actor/celebrity likeness is not accepted")
    if rights["license"] != "CC0-1.0" and not str(rights.get("attribution", "")).strip():
        raise CharacterPackError(f"{label}: exact attribution is required for {rights['license']}")


def load_source(root: Path, descriptor: dict, label: str, size_cap: int) -> tuple[dict, dict, str, int]:
    if not isinstance(descriptor, dict):
        raise CharacterPackError(f"{label}: source descriptor is missing")
    relative = safe_relative(descriptor.get("file"), f"{label}.file")
    if not relative.lower().endswith(".fbx"):
        raise CharacterPackError(f"{label}: Unity Phase Three accepts .fbx (convert glTF in Blender first)")
    path = resolve_inside(root, relative, label)
    if not path.is_file():
        raise CharacterPackError(f"{label}: missing source file {relative}")
    size = path.stat().st_size
    if size <= 0 or size > size_cap:
        raise CharacterPackError(f"{label}: file size {size} exceeds safety budget {size_cap}")
    expected_hash = str(descriptor.get("sha256", ""))
    if not SHA256.fullmatch(expected_hash):
        raise CharacterPackError(f"{label}: sha256 must be 64 lowercase hex characters")
    actual_hash = sha256_file(path)
    if actual_hash != expected_hash:
        raise CharacterPackError(f"{label}: SHA-256 mismatch for {relative}")
    audit_relative = safe_relative(descriptor.get("audit"), f"{label}.audit")
    audit_path = resolve_inside(root, audit_relative, f"{label}.audit")
    if not audit_path.is_file():
        raise CharacterPackError(f"{label}: missing Blender audit {audit_relative}; run blender_character_audit.py")
    try:
        audit = strict_json_loads(audit_path.read_text(encoding="utf-8"))
    except (ValueError, UnicodeDecodeError) as exc:
        raise CharacterPackError(f"{label}: malformed audit JSON") from exc
    if audit.get("schema") != SCHEMA or audit.get("source_file") != relative or audit.get("source_sha256") != actual_hash:
        raise CharacterPackError(f"{label}: audit does not match the exact source file/hash")
    record = {"file": relative, "sha256": actual_hash, "audit": audit_relative}
    return record, audit, audit_relative, size


def validate_rig(root: Path, character: dict) -> tuple[dict, dict, int]:
    cid = character["id"]
    source, audit, _, size = load_source(root, character.get("source"), f"{cid}.source", MAX_RIG_BYTES)
    budgets = character.get("budgets") or {}
    limits = {
        "triangles": ("max_triangles", 45000 if cid != "dnalien" else 35000),
        "bones": ("max_bones", 96),
        "material_slots": ("max_materials", 8),
        "skinned_meshes": ("max_skinned_meshes", 4),
        "texture_bytes": ("max_texture_bytes", 32 * 1024 * 1024),
    }
    for metric, (key, default) in limits.items():
        cap = budgets.get(key, default)
        if not isinstance(cap, int) or cap <= 0 or cap > default * 4:
            raise CharacterPackError(f"{cid}: invalid budget {key}")
        value = audit.get(metric)
        if not isinstance(value, int) or value < 0 or value > cap:
            raise CharacterPackError(f"{cid}: {metric}={value!r} exceeds/fails budget {cap}")
    if audit.get("skinned_meshes", 0) < 1 or audit.get("armatures") != 1:
        raise CharacterPackError(f"{cid}: expected one armature and at least one skinned mesh")
    if audit.get("unweighted_vertices", -1) != 0:
        raise CharacterPackError(f"{cid}: {audit.get('unweighted_vertices')} vertices have no skin weights")
    if audit.get("non_normalized_vertices", -1) != 0:
        raise CharacterPackError(f"{cid}: normalize skin weight sums in Blender before import")
    if audit.get("triangles", 0) > 0 and audit.get("degenerate_triangles", 0) / audit["triangles"] > 0.01:
        raise CharacterPackError(f"{cid}: more than 1% of triangles are degenerate")
    if audit.get("negative_scale_objects"):
        raise CharacterPackError(f"{cid}: negative object scales break normals/skinning: {audit['negative_scale_objects']}")
    if audit.get("max_bone_influences", 99) > 4:
        raise CharacterPackError(f"{cid}: more than 4 bone influences per vertex; normalize weights in Blender")
    if audit.get("missing_textures"):
        raise CharacterPackError(f"{cid}: missing external textures: {audit['missing_textures']}")
    bone_map = audit.get("humanoid_map") or {}
    mapped_names = []
    for bone in REQUIRED_BONES:
        mapped = bone_map.get(bone)
        if not isinstance(mapped, str) or not mapped or mapped not in (audit.get("bone_names") or []):
            raise CharacterPackError(f"{cid}: required Humanoid bone {bone} is not mapped")
        mapped_names.append(mapped)
    if len(set(mapped_names)) != len(mapped_names):
        raise CharacterPackError(f"{cid}: multiple Humanoid slots map to the same source bone")
    if not audit.get("tpose_compatible", False):
        raise CharacterPackError(f"{cid}: rest pose is not a recognizable T-pose for automatic Humanoid mapping")
    height = audit.get("height_m")
    target = float(character.get("target_height_m", {"ben": 1.9, "chromastone": 2.25, "dnalien": 1.9}[cid]))
    tolerance = float(character.get("height_tolerance_m", 0.35))
    if not (1.4 <= target <= 2.6 and 0.05 <= tolerance <= 0.6):
        raise CharacterPackError(f"{cid}: invalid target height/tolerance")
    if not isinstance(height, (int, float)) or isinstance(height, bool) or not math.isfinite(height) or \
            abs(height - target) > tolerance:
        raise CharacterPackError(f"{cid}: audited height {height!r}m is outside {target}±{tolerance}m; fix unit scale")
    textures = []
    for texture in audit.get("external_textures", []):
        rel = safe_relative(texture.get("path"), f"{cid}.texture")
        texture_path = resolve_inside(root, rel, f"{cid}.texture")
        if not texture_path.is_file() or sha256_file(texture_path) != texture.get("sha256"):
            raise CharacterPackError(f"{cid}: external texture missing/hash mismatch: {rel}")
        textures.append({"path": rel, "sha256": texture["sha256"], "bytes": texture_path.stat().st_size})
    actual_texture_bytes = sum(item["bytes"] for item in textures) + int(audit.get("packed_texture_bytes", 0))
    if actual_texture_bytes != audit.get("texture_bytes") or actual_texture_bytes > limits["texture_bytes"][1] * 4:
        raise CharacterPackError(f"{cid}: texture byte audit is stale or exceeds the hard safety cap")
    if (textures or audit.get("packed_texture_count", 0)) and audit.get("meshes_without_uvs", 0):
        raise CharacterPackError(f"{cid}: textured character has meshes without UV coordinates")
    rig = {
        "id": cid, **source,
        "target_height_m": target,
        "skeleton_hash": audit.get("skeleton_hash", ""),
        "triangles": audit["triangles"], "bones": audit["bones"],
        "max_triangles": int(budgets.get("max_triangles", limits["triangles"][1])),
        "max_bones": int(budgets.get("max_bones", limits["bones"][1])),
        "max_materials": int(budgets.get("max_materials", limits["material_slots"][1])),
        "max_skinned_meshes": int(budgets.get("max_skinned_meshes", limits["skinned_meshes"][1])),
        "texture_bytes": actual_texture_bytes,
        "packed_texture_count": int(audit.get("packed_texture_count", 0)),
        "bone_map": [{"human": key, "bone": bone_map[key]} for key in sorted(bone_map)],
        "textures": sorted(textures, key=lambda item: item["path"]),
    }
    if not SHA256.fullmatch(rig["skeleton_hash"]):
        raise CharacterPackError(f"{cid}: audit skeleton_hash is missing/invalid")
    return rig, audit, size


def validate_socket(socket: dict, cid: str, name: str, default_bone: str) -> dict:
    socket = socket or {}
    bone = socket.get("bone", default_bone)
    if bone not in VALID_SOCKET_BONES:
        raise CharacterPackError(f"{cid}.{name}: unsupported Humanoid bone {bone!r}")
    position = socket.get("position", [0.0, 0.0, 0.0])
    euler = socket.get("euler", [0.0, 0.0, 0.0])
    for values, label in ((position, "position"), (euler, "euler")):
        if not isinstance(values, list) or len(values) != 3 or not all(isinstance(v, (int, float)) and abs(v) <= 10 for v in values):
            raise CharacterPackError(f"{cid}.{name}.{label}: expected three finite metre/degree values")
    explicit = socket.get("explicit_name", f"SOCKET_{name.capitalize()}")
    if not re.fullmatch(r"[A-Za-z0-9_.-]{1,64}", explicit):
        raise CharacterPackError(f"{cid}.{name}: invalid explicit socket name")
    return {"bone": bone, "position": position, "euler": euler, "explicit_name": explicit}


# (planar X/Y range, vertical Z range, yaw range) in Blender metric world space.
CLIP_ROOT_LIMITS = {
    "idle": (0.10, 0.30, 8.0), "walk": (0.20, 0.35, 10.0), "run": (0.24, 0.40, 12.0),
    "jump": (0.22, 2.00, 15.0), "fall": (0.22, 2.00, 15.0), "flight": (0.24, 0.55, 15.0),
    "melee": (0.38, 0.70, 25.0), "beam": (0.18, 0.35, 12.0), "shield": (0.18, 0.35, 12.0),
    "spit": (0.28, 0.50, 15.0), "hit": (0.32, 0.60, 25.0), "death": (1.25, 2.00, 90.0),
}


def validate_clip_motion(label: str, role: str, audit: dict, take: str, first: float, last: float) -> None:
    matches = [item for item in audit.get("clip_audits", [])
               if item.get("request") == label and item.get("role") == role and item.get("take") == take
               and isinstance(item.get("frames"), list) and len(item["frames"]) == 2
               and abs(float(item["frames"][0]) - first) <= 0.01 and abs(float(item["frames"][1]) - last) <= 0.01]
    if len(matches) != 1:
        raise CharacterPackError(f"{label}: Blender clip_audits entry is missing/stale; rerun blender_character_audit.py")
    motion = matches[0]
    planar_cap, vertical_cap, yaw_cap = CLIP_ROOT_LIMITS[role]
    for key, cap, description in (
        ("root_planar_range_m", planar_cap, "in-place planar root travel"),
        ("root_vertical_range_m", vertical_cap, "vertical root travel"),
        ("root_yaw_range_deg", yaw_cap, "root yaw"),
    ):
        value = motion.get(key)
        if not isinstance(value, (int, float)) or not math.isfinite(value) or value < 0 or value > cap:
            raise CharacterPackError(f"{label}: {description} {value!r} exceeds {cap}; use an in-place clip/fix the take")
    pose_range = motion.get("pose_range_max_angle_deg")
    minimum_pose_range = 12.0 if role in {"walk", "run"} else 3.0 if role in {"jump", "melee", "spit", "hit", "death"} \
        else 0.1 if role == "idle" else 0.0
    if not isinstance(pose_range, (int, float)) or not math.isfinite(pose_range) or not (minimum_pose_range <= pose_range <= 180.0):
        raise CharacterPackError(f"{label}: pose motion range {pose_range!r}deg is static/invalid (minimum {minimum_pose_range}deg)")
    if role in LOOPING_CLIPS:
        translation = motion.get("loop_seam_max_translation_m")
        angle = motion.get("loop_seam_max_angle_deg")
        translation_cap = 0.10 if role in {"walk", "run"} else 0.08
        angle_cap = 22.0 if role in {"walk", "run"} else 16.0
        if not isinstance(translation, (int, float)) or not isinstance(angle, (int, float)) or \
                not (0 <= translation <= translation_cap and 0 <= angle <= angle_cap):
            raise CharacterPackError(
                f"{label}: loop seam mismatch translation={translation!r}m angle={angle!r}deg; choose matching cycle endpoints")


def validate_animation_set(root: Path, animation_set: dict, rigs: dict[str, dict]) -> tuple[dict, int]:
    sid = animation_set["id"]
    validate_rights(animation_set.get("rights"), f"animation_sets.{sid}")
    avatar_rig = animation_set["avatar_rig"]
    expected_skeleton = rigs[avatar_rig]["skeleton_hash"]
    clips_input = animation_set.get("clips")
    if not isinstance(clips_input, dict) or not clips_input:
        raise CharacterPackError(f"{sid}: clips object is empty")
    unknown = set(clips_input) - KNOWN_CLIPS
    if unknown:
        raise CharacterPackError(f"{sid}: unknown clip roles {sorted(unknown)}")
    clips = []
    bytes_total = 0
    source_cache = {}
    for role in sorted(clips_input):
        spec = clips_input[role]
        label = f"{sid}.{role}"
        cache_key = (spec.get("file"), spec.get("sha256"), spec.get("audit"))
        if cache_key in source_cache:
            source, audit, size = source_cache[cache_key]
        else:
            source, audit, _, size = load_source(root, spec, label, MAX_ANIMATION_BYTES)
            source_cache[cache_key] = (source, audit, size)
        if audit.get("armatures") != 1 or not audit.get("animations"):
            raise CharacterPackError(f"{label}: animation FBX needs one armature and at least one action/take")
        if audit.get("skeleton_hash") != expected_skeleton:
            raise CharacterPackError(f"{label}: skeleton differs from avatar_rig={avatar_rig}; retarget via a Humanoid clip rig instead of copying incompatible bones")
        fps = audit.get("fps")
        if not isinstance(fps, (int, float)) or not (1 <= fps <= 240):
            raise CharacterPackError(f"{label}: invalid audited FPS {fps!r}")
        takes = {item.get("name"): item for item in audit["animations"]}
        take = spec.get("take")
        if take is None and len(takes) == 1:
            take = next(iter(takes))
        if take not in takes:
            raise CharacterPackError(f"{label}: take {take!r} not found; available={sorted(takes)}")
        take_info = takes[take]
        frames = spec.get("frames", [take_info.get("frame_start"), take_info.get("frame_end")])
        if not isinstance(frames, list) or len(frames) != 2 or not all(isinstance(v, (int, float)) for v in frames):
            raise CharacterPackError(f"{label}: frames must be [first,last]")
        first, last = float(frames[0]), float(frames[1])
        if first < take_info["frame_start"] - 0.01 or last <= first or last > take_info["frame_end"] + 0.01:
            raise CharacterPackError(f"{label}: frame range {frames} is outside take {take!r}")
        duration = (last - first) / float(fps)
        if not (0.04 <= duration <= 15.0):
            raise CharacterPackError(f"{label}: clip duration {duration:.3f}s is outside 0.04–15s")
        expected_loop = role in LOOPING_CLIPS
        if spec.get("loop") is not expected_loop:
            raise CharacterPackError(f"{label}: loop must be {expected_loop} for this gameplay role")
        validate_clip_motion(label, role, audit, take, first, last)
        release_time = float(spec.get("release_time", 0.0))
        if not (0.0 <= release_time <= duration):
            raise CharacterPackError(f"{label}: release_time must lie inside the clip")
        if role in {"melee", "spit"} and release_time < 0.02:
            raise CharacterPackError(f"{label}: release_time is required to synchronize melee/spit impact timing")
        clips.append({
            "role": role, **source, "avatar_rig": avatar_rig, "take": take,
            "asset_name": f"{sid}_{role}", "first_frame": first, "last_frame": last,
            "fps": float(fps), "loop": expected_loop, "release_time": release_time,
        })
    bytes_total = sum(item[2] for item in source_cache.values())
    return {"id": sid, "avatar_rig": avatar_rig, "clips": clips}, bytes_total


def credit_entry(title: str, rights: dict, modifications: str) -> str:
    return (
        f"{title}\n"
        f"  Author/rightsholder: {rights['author']}\n"
        f"  Source: {rights['source_url']}\n"
        f"  Licence: {rights['license']} — {rights['license_url']}\n"
        f"  Attribution: {rights.get('attribution') or rights['author']}\n"
        f"  Modifications: {modifications}\n"
        f"  Raw source redistribution allowed: {str(rights['raw_redistribution_allowed']).lower()}\n"
    )


def build_plan(manifest_path: Path) -> tuple[dict, str]:
    manifest_path = manifest_path.resolve()
    root = manifest_path.parent
    try:
        manifest_bytes = manifest_path.read_bytes()
        manifest = strict_json_loads(manifest_bytes)
    except (OSError, UnicodeDecodeError, ValueError) as exc:
        raise CharacterPackError(f"Cannot read character manifest: {exc}") from exc
    if manifest.get("schema") != SCHEMA:
        raise CharacterPackError(f"Unsupported character pack schema {manifest.get('schema')!r}")
    pack_id = manifest.get("pack_id", "")
    if not PACK_ID.fullmatch(pack_id):
        raise CharacterPackError("pack_id must be 2–48 lowercase letters/digits/hyphens")
    if manifest.get("noncommercial_project") is not True:
        raise CharacterPackError("This review policy requires noncommercial_project=true; commercial use needs a new licence review")
    rigs_needed, sets_needed = needed_pack_entries(manifest)
    rigs = {}
    rig_audits = {}
    total_bytes = 0
    for character in rigs_needed:
        validate_rights(character.get("rights"), f"{character['id']} (rig/avatar)")
        rig, audit, size = validate_rig(root, character)
        rigs[rig["id"]] = rig
        rig_audits[rig["id"]] = audit
        total_bytes += size + rig["texture_bytes"]
    animation_sets = []
    for animation_set in sets_needed:
        plan_set, size = validate_animation_set(root, animation_set, rigs)
        animation_sets.append(plan_set)
        total_bytes += size
    if total_bytes > MAX_PACK_BYTES:
        raise CharacterPackError(f"Source pack {total_bytes} bytes exceeds {MAX_PACK_BYTES} safety cap")

    characters = []
    credits = [
        "Ben 10 Fan Project — Phase Three Character & Animation Credits",
        f"Pack: {pack_id}",
        "Ben 10 IP remains with its rightsholders; asset licences do not grant Ben 10 IP rights.",
        "Raw sources and generated Unity imports must remain out of Git unless their licences permit redistribution.",
        "",
    ]
    for character in sorted((c for c in manifest["characters"] if c.get("active", False)), key=lambda c: c["id"]):
        cid = character["id"]
        rights = character.get("rights")
        validate_rights(rights, cid)
        sid = character["animation_set"]
        plan_set = next(item for item in animation_sets if item["id"] == sid)
        available = {clip["role"] for clip in plan_set["clips"]}
        missing = sorted(set(required_clips(cid)) - available)
        if missing:
            raise CharacterPackError(f"{cid}: missing gameplay-critical clips: {', '.join(missing)}")
        sockets = character.get("sockets") or {}
        default_muzzle = "Head" if cid == "dnalien" else "RightHand"
        material_overrides = character.get("materials", [])
        if not isinstance(material_overrides, list):
            raise CharacterPackError(f"{cid}.materials must be an array")
        materials = []
        seen_material = set()
        for override in material_overrides:
            match = str(override.get("match", "")).strip()
            mode = override.get("alpha_mode", "opaque")
            if not match or match.lower() in seen_material or mode not in {"opaque", "clip", "blend"}:
                raise CharacterPackError(f"{cid}: invalid/duplicate material override {match!r}")
            seen_material.add(match.lower())
            cutoff = float(override.get("cutoff", 0.4))
            metallic = float(override.get("metallic", -1.0))
            smoothness = float(override.get("smoothness", -1.0))
            emission = float(override.get("emission_strength", 1.0))
            if not (0.0 < cutoff < 1.0 and -1.0 <= metallic <= 1.0 and -1.0 <= smoothness <= 1.0 and 0.0 <= emission <= 8.0):
                raise CharacterPackError(f"{cid}: material override values are outside safe ranges")
            materials.append({
                "match": match, "alpha_mode": mode,
                "cutoff": cutoff, "double_sided": bool(override.get("double_sided", False)),
                "metallic": metallic, "smoothness": smoothness, "emission_strength": emission,
            })
        texture_dimension = int(character.get("max_texture_dimension", 2048))
        if texture_dimension not in {512, 1024, 2048, 4096}:
            raise CharacterPackError(f"{cid}: max_texture_dimension must be 512/1024/2048/4096")
        characters.append({
            "id": cid, "rig_id": cid, "animation_set_id": sid,
            "target_height_m": rigs[cid]["target_height_m"],
            "procedural_omnitrix": bool(character.get("procedural_omnitrix", cid != "dnalien")),
            "max_texture_dimension": texture_dimension,
            "muzzle": validate_socket(sockets.get("muzzle"), cid, "muzzle", default_muzzle),
            "chest": validate_socket(sockets.get("chest"), cid, "chest", "Chest"),
            "omnitrix": validate_socket(sockets.get("omnitrix"), cid, "omnitrix", "LeftLowerArm" if cid == "ben" else "Chest"),
            "materials": materials,
            "source_sha256": rigs[cid]["sha256"],
            "explicit_sockets": sorted(rig_audits[cid].get("sockets", [])),
        })
        credits.append(credit_entry(f"Character: {cid} — {rights['title']}", rights, rights["modifications"]))
    for animation_set in sets_needed:
        rights = animation_set["rights"]
        credits.append(credit_entry(f"Animation set: {animation_set['id']} — {rights['title']}", rights, rights["modifications"]))
    if not characters:
        credits.append("No external character activated; runtime uses original procedural fallback rigs.\n")

    plan = {
        "schema": SCHEMA,
        "generator": "prepare_characters.py/1",
        "pack_id": pack_id,
        "manifest_sha256": hashlib.sha256(manifest_bytes).hexdigest(),
        "keep_sources_git_ignored": True,
        "source_bytes": total_bytes,
        "rigs": [rigs[key] for key in sorted(rigs)],
        "animation_sets": sorted(animation_sets, key=lambda item: item["id"]),
        "characters": characters,
        "clip_policy": {
            "walk_reference_speed": 2.0,
            "run_reference_speed": 6.5,
            "locomotion_fade_seconds": 0.14,
            "action_fade_seconds": 0.08,
        },
    }
    plan["plan_sha256"] = hashlib.sha256(canonical_json(plan)).hexdigest()
    return plan, "\n".join(credits).rstrip() + "\n"


def atomic_write(path: Path, payload: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_bytes(payload)
    temporary.replace(path)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, required=True)
    parser.add_argument("--output", type=Path, help="Default: <manifest folder>/import_plan.json")
    parser.add_argument("--credits", type=Path, help="Default: <manifest folder>/ATTRIBUTION.txt")
    parser.add_argument("--check", action="store_true", help="Validate only; do not write plan/credits")
    args = parser.parse_args(argv)
    try:
        plan, credits = build_plan(args.manifest)
        output = args.output or args.manifest.parent / "import_plan.json"
        credits_path = args.credits or args.manifest.parent / "ATTRIBUTION.txt"
        if not args.check:
            atomic_write(output, canonical_json(plan))
            atomic_write(credits_path, credits.encode("utf-8"))
        print(json.dumps({
            "status": "PASS", "pack_id": plan["pack_id"],
            "active_characters": [c["id"] for c in plan["characters"]],
            "rigs": len(plan["rigs"]),
            "animation_sets": len(plan["animation_sets"]),
            "clips": sum(len(item["clips"]) for item in plan["animation_sets"]),
            "source_bytes": plan["source_bytes"], "plan_sha256": plan["plan_sha256"],
            "output": None if args.check else str(output),
        }, indent=2))
        return 0
    except CharacterPackError as exc:
        print(f"CHARACTER PACK REJECTED: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
