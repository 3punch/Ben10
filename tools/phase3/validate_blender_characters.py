#!/usr/bin/env python3
"""End-to-end original-FBX -> Blender audit -> validated plan gate (Blender 4.x / bpy).

  blender -b --python tools/phase3/validate_blender_characters.py -- \
    --work-dir /tmp/ben10-phase3-gate --report /tmp/ben10-phase3-gate-report.json

This is a geometry/rig/curve/import-plan test, not a Unity Humanoid or GPU runtime claim.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

import bpy

SCRIPT = Path(__file__).resolve()
REPO = SCRIPT.parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.phase3 import blender_character_audit as auditor  # noqa: E402
from tools.phase3.generate_synthetic_pack import generate  # noqa: E402
from tools.phase3.prepare_characters import (  # noqa: E402
    CharacterPackError, atomic_write, build_plan, canonical_json, main as prepare_main,
)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work-dir", type=Path)
    parser.add_argument("--report", type=Path)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    args = parser.parse_args(argv)
    temporary = None
    if args.work_dir:
        work = args.work_dir.resolve()
        if work.exists() and any(work.iterdir()):
            raise RuntimeError(f"Refusing to overwrite non-empty validation directory: {work}")
        work.mkdir(parents=True, exist_ok=True)
    else:
        temporary = tempfile.TemporaryDirectory(prefix="ben10-phase3-blender-")
        work = Path(temporary.name)
    try:
        manifest_path = generate(work)
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        expected_ben_hash = manifest["characters"][0]["source"]["sha256"]
        manifest["characters"][0]["source"]["sha256"] = "0" * 64
        manifest_path.write_bytes(canonical_json(manifest))
        previous_argv = sys.argv
        try:
            sys.argv = ["blender_character_audit.py", "--manifest", str(manifest_path), "--stamp-hashes"]
            auditor.main()
        finally:
            sys.argv = previous_argv
        if json.loads(manifest_path.read_text(encoding="utf-8"))["characters"][0]["source"]["sha256"] != expected_ben_hash:
            raise AssertionError("--stamp-hashes did not atomically repair the active source hash")
        if prepare_main(["--manifest", str(manifest_path)]) != 0:
            raise AssertionError("Validator rejected the generated original pack")
        plan, credits = build_plan(manifest_path)
        rig_audit_path = work / "audits/rigs/ben.fbx.audit.json"
        animation_audit_path = work / "audits/animations/library.fbx.audit.json"
        rig_audit = json.loads(rig_audit_path.read_text(encoding="utf-8"))
        animation_audit = json.loads(animation_audit_path.read_text(encoding="utf-8"))
        if rig_audit["skeleton_hash"] != animation_audit["skeleton_hash"]:
            raise AssertionError("Matching rest rigs produced different skeleton hashes")
        walk = next(item for item in animation_audit["clip_audits"] if item["role"] == "walk")
        death = next(item for item in animation_audit["clip_audits"] if item["role"] == "death")
        if walk["pose_range_max_angle_deg"] < 12 or death["pose_range_max_angle_deg"] < 30:
            raise AssertionError("FBX curve sampling did not observe the authored gait/death motion")

        # A fresh interpreter with another hash seed must reproduce every byte, not just metrics.
        replay = work / "determinism-replay"
        environment = dict(os.environ, PYTHONHASHSEED="73129")
        replay_run = subprocess.run(
            [sys.executable, str(REPO / "tools/phase3/generate_synthetic_pack.py"), "--output", str(replay)],
            env=environment, text=True, capture_output=True,
        )
        if replay_run.returncode != 0:
            raise AssertionError(f"Determinism replay failed:\n{replay_run.stdout}\n{replay_run.stderr}")
        replay_sources = [entry["source"]["file"] for entry in manifest["characters"]] + [
            clip["file"] for clip in manifest["animation_sets"][0]["clips"].values()
        ]
        for relative in set(replay_sources) | {"character_pack.json"}:
            if (work / relative).read_bytes() != (replay / relative).read_bytes():
                raise AssertionError(f"Synthetic fixture is not byte-reproducible across hash seeds: {relative}")

        # Feed the real Blender report through a negative gate; always restore the passing audit.
        original_audit_bytes = animation_audit_path.read_bytes()
        try:
            corrupted = json.loads(original_audit_bytes)
            next(item for item in corrupted["clip_audits"] if item["role"] == "walk")["loop_seam_max_angle_deg"] = 55.0
            animation_audit_path.write_bytes(canonical_json(corrupted))
            try:
                build_plan(manifest_path)
            except CharacterPackError as error:
                if "loop seam" not in str(error):
                    raise
            else:
                raise AssertionError("A broken real-audit loop seam was accepted")
        finally:
            animation_audit_path.write_bytes(original_audit_bytes)

        # Bone names/parents alone are insufficient: moving a bind tail must change the hash.
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(work / "rigs/ben.fbx"), use_anim=False)
        armature = next(obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
        original_hash = auditor.skeleton_signature(armature)
        bpy.context.view_layer.objects.active = armature
        armature.select_set(True)
        bpy.ops.object.mode_set(mode="EDIT")
        armature.data.edit_bones["Head"].tail.z += 0.02
        bpy.ops.object.mode_set(mode="OBJECT")
        mutated_hash = auditor.skeleton_signature(armature)
        if mutated_hash == original_hash:
            raise AssertionError("skeleton_hash ignored a rest/bind transform mutation")
        if build_plan(manifest_path)[0] != plan:
            raise AssertionError("Plan changed after restoring the audit")

        report = {
            "status": "PASS",
            "blender_version": bpy.app.version_string,
            "scope": "Original FBX geometry/skin/rest-rig/action-curve audit and Python intake; no Unity/GPU runtime",
            "characters": [entry["id"] for entry in plan["characters"]],
            "rigs": len(plan["rigs"]), "clips": sum(len(item["clips"]) for item in plan["animation_sets"]),
            "source_bytes": plan["source_bytes"], "plan_sha256": plan["plan_sha256"],
            "skeleton_hash": original_hash, "rest_hash_mutation_detected": True,
            "real_audit_loop_rejection": True, "atomic_hash_stamping_verified": True,
            "byte_reproducible_across_hash_seeds": True,
            "walk_pose_range_deg": walk["pose_range_max_angle_deg"],
            "death_pose_range_deg": death["pose_range_max_angle_deg"],
            "max_loop_seam_translation_m": max(item["loop_seam_max_translation_m"] for item in animation_audit["clip_audits"]),
            "max_loop_seam_angle_deg": max(item["loop_seam_max_angle_deg"] for item in animation_audit["clip_audits"]),
            "credits_characters": len(credits), "work_dir": str(work),
        }
        report_path = args.report or (work / "validation-report.json")
        atomic_write(report_path, canonical_json(report))
        print("PHASE THREE BLENDER GATE: " + json.dumps(report, indent=2))
    finally:
        if temporary is not None:
            temporary.cleanup()


if __name__ == "__main__":
    main()
