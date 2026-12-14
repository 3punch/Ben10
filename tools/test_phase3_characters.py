from __future__ import annotations

import copy
from datetime import date
import hashlib
import json
from pathlib import Path
import tempfile
import unittest

from tools.phase3.prepare_characters import (
    CharacterPackError, REQUIRED_BONES, build_plan, canonical_json, main, sha256_file,
)

ROOT = Path(__file__).resolve().parents[1]


def rights(title: str) -> dict:
    today = date.today().isoformat()
    return {
        "title": title, "author": "Original Test Author",
        "source_url": "https://example.com/asset", "license": "CC-BY-4.0",
        "license_url": "https://creativecommons.org/licenses/by/4.0/",
        "download_date": today, "reviewed_by": "Unit Test Reviewer", "reviewed_date": today,
        "status": "approved", "packaged_game_use_allowed": True, "modification_allowed": True,
        "raw_redistribution_allowed": False, "contains_actor_likeness": False,
        "ip_risk_acknowledged": True, "attribution": "Original Test Author, CC BY 4.0",
        "modifications": "Humanoid map, metric scale and URP material conversion.",
        "third_party_notices": "None",
    }


class CharacterPackTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="ben10-character-test-")
        self.root = Path(self.temporary.name)
        self.manifest_path = self.root / "character_pack.json"
        self.write_valid_pack()

    def tearDown(self):
        self.temporary.cleanup()

    def manifest_template(self):
        clip_frames = {
            "idle": (1, 31), "walk": (33, 73), "run": (75, 107), "jump": (109, 129),
            "fall": (131, 151), "flight": (153, 193), "melee": (195, 215), "beam": (217, 257),
            "shield": (259, 299), "spit": (301, 321), "hit": (323, 335), "death": (337, 377),
        }
        looping = {"idle", "walk", "run", "fall", "flight", "beam", "shield"}
        clips = {}
        for role, frames in clip_frames.items():
            clips[role] = {
                "file": "animations/library.fbx", "sha256": "ANIM_HASH",
                "audit": "audits/animations/library.fbx.audit.json", "take": "Library",
                "frames": list(frames), "loop": role in looping,
                "release_time": 0.45 if role == "spit" else 0.25 if role == "melee" else 0.0,
            }
        characters = []
        for cid, height in (("ben", 1.9), ("chromastone", 2.25), ("dnalien", 1.9)):
            characters.append({
                "id": cid, "active": True,
                "source": {"file": f"rigs/{cid}.fbx", "sha256": f"{cid}_HASH", "audit": f"audits/rigs/{cid}.fbx.audit.json"},
                "rights": rights(cid), "animation_set": "shared-humanoid",
                "target_height_m": height, "height_tolerance_m": 0.3,
                "procedural_omnitrix": cid != "dnalien",
                "budgets": {"max_triangles": 45000, "max_bones": 100, "max_materials": 8,
                            "max_skinned_meshes": 4, "max_texture_bytes": 33554432},
                "sockets": {}, "materials": [],
            })
        return {
            "schema": 1, "pack_id": "unit-test-pack-v1", "noncommercial_project": True,
            "characters": characters,
            "animation_sets": [{"id": "shared-humanoid", "avatar_rig": "ben", "rights": rights("Animations"), "clips": clips}],
        }

    def write_valid_pack(self, manifest=None):
        manifest = manifest or self.manifest_template()
        bone_names = list(REQUIRED_BONES)
        skeleton_hash = hashlib.sha256(canonical_json(sorted((name, "") for name in bone_names))).hexdigest()
        for character in manifest["characters"]:
            if not character.get("active") and character["id"] != "ben":
                continue
            source = character["source"]
            if source["sha256"].startswith("REPLACE"):
                continue
            payload = f"validated fake FBX bytes: {character['id']}".encode()
            path = self.root / source["file"]
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(payload)
            digest = hashlib.sha256(payload).hexdigest()
            source["sha256"] = digest
            height = character["target_height_m"]
            audit = {
                "schema": 1, "source_file": source["file"], "source_sha256": digest,
                "vertices": 9000, "triangles": 18000, "degenerate_triangles": 0,
                "meshes": 1, "meshes_without_uvs": 0, "skinned_meshes": 1, "armatures": 1,
                "bones": len(bone_names), "bone_names": bone_names, "skeleton_hash": skeleton_hash,
                "humanoid_map": {name: name for name in REQUIRED_BONES}, "tpose_compatible": True,
                "unweighted_vertices": 0, "non_normalized_vertices": 0, "max_bone_influences": 4,
                "material_slots": 3, "height_m": height, "fps": 30.0, "animations": [],
                "sockets": ["SOCKET_Muzzle", "SOCKET_Chest", "SOCKET_Omnitrix"],
                "external_textures": [], "packed_texture_count": 0, "packed_texture_bytes": 0,
                "texture_bytes": 0, "missing_textures": [], "negative_scale_objects": [],
            }
            audit_path = self.root / source["audit"]
            audit_path.parent.mkdir(parents=True, exist_ok=True)
            audit_path.write_bytes(canonical_json(audit))
        animation_path = self.root / "animations/library.fbx"
        animation_path.parent.mkdir(parents=True, exist_ok=True)
        animation_path.write_bytes(b"validated fake animation FBX")
        animation_hash = sha256_file(animation_path)
        clip_audits = []
        for animation_set in manifest["animation_sets"]:
            for role, clip in animation_set["clips"].items():
                clip_audits.append({
                    "request": f"{animation_set['id']}.{role}", "role": role, "take": "Library",
                    "frames": clip["frames"], "loop": clip["loop"],
                    "pose_range_max_angle_deg": 25.0 if role in {"walk", "run"} else 8.0,
                    "loop_seam_max_translation_m": 0.002, "loop_seam_max_angle_deg": 1.5,
                    "root_planar_range_m": 0.01, "root_vertical_range_m": 0.04,
                    "root_yaw_range_deg": 1.0, "sample_count": 17,
                })
        animation_audit = {
            "schema": 1, "source_file": "animations/library.fbx", "source_sha256": animation_hash,
            "armatures": 1, "bones": len(bone_names), "bone_names": bone_names,
            "skeleton_hash": skeleton_hash, "fps": 30.0,
            "animations": [{"name": "Library", "frame_start": 1.0, "frame_end": 377.0, "seconds": 12.53}],
            "clip_audits": clip_audits,
        }
        audit_path = self.root / "audits/animations/library.fbx.audit.json"
        audit_path.parent.mkdir(parents=True, exist_ok=True)
        audit_path.write_bytes(canonical_json(animation_audit))
        for animation_set in manifest["animation_sets"]:
            for clip in animation_set["clips"].values():
                clip["sha256"] = animation_hash
        self.manifest_path.write_bytes(canonical_json(manifest))
        return manifest

    def read_manifest(self):
        return json.loads(self.manifest_path.read_text())

    def test_complete_three_character_pack_is_deterministic_and_does_not_copy_sources(self):
        first, credits = build_plan(self.manifest_path)
        second, _ = build_plan(self.manifest_path)
        self.assertEqual(first, second)
        self.assertEqual(["ben", "chromastone", "dnalien"], [c["id"] for c in first["characters"]])
        self.assertEqual(12, len(first["animation_sets"][0]["clips"]))
        self.assertTrue(first["keep_sources_git_ignored"])
        self.assertIn("Original Test Author", credits)
        self.assertFalse((self.root / "Assets").exists())
        self.assertEqual(17, len(first["rigs"][0]["bone_map"]))

    def test_disabled_example_is_valid_empty_fallback_plan(self):
        plan, credits = build_plan(ROOT / "tools/phase3/character_pack.example.json")
        self.assertEqual([], plan["characters"])
        self.assertIn("procedural fallback", credits)

    def test_pending_unknown_licence_and_actor_likeness_are_rejected(self):
        for mutate, message in (
            (lambda m: m["characters"][0]["rights"].update(status="pending"), "approved"),
            (lambda m: m["characters"][0]["rights"].update(license="CC-BY-NC-ND-4.0"), "policy"),
            (lambda m: m["characters"][0]["rights"].update(contains_actor_likeness=True), "likeness"),
        ):
            with self.subTest(message=message):
                self.write_valid_pack()
                manifest = self.read_manifest()
                mutate(manifest)
                self.manifest_path.write_bytes(canonical_json(manifest))
                with self.assertRaisesRegex(CharacterPackError, message):
                    build_plan(self.manifest_path)

    def test_hash_mismatch_and_path_traversal_are_rejected(self):
        path = self.root / "rigs/ben.fbx"
        path.write_bytes(b"tampered")
        with self.assertRaisesRegex(CharacterPackError, "SHA-256 mismatch"):
            build_plan(self.manifest_path)
        self.write_valid_pack()
        manifest = self.read_manifest()
        manifest["characters"][0]["source"]["file"] = "../outside.fbx"
        self.manifest_path.write_bytes(canonical_json(manifest))
        with self.assertRaisesRegex(CharacterPackError, "unsafe path"):
            build_plan(self.manifest_path)

    def test_nonstandard_nonfinite_json_is_rejected_fail_closed(self):
        for target in ("manifest", "audit"):
            with self.subTest(target=target):
                self.write_valid_pack()
                if target == "manifest":
                    path = self.manifest_path
                    payload = self.read_manifest()
                    payload["characters"][0]["target_height_m"] = float("nan")
                else:
                    path = self.root / "audits/rigs/ben.fbx.audit.json"
                    payload = json.loads(path.read_text())
                    payload["height_m"] = float("inf")
                path.write_text(json.dumps(payload), encoding="utf-8")  # Python's permissive NaN/Infinity extension.
                with self.assertRaises(CharacterPackError):
                    build_plan(self.manifest_path)
                self.assertEqual(2, main(["--manifest", str(self.manifest_path), "--check"]))

    def test_rig_budget_skinning_and_humanoid_contract_are_enforced(self):
        cases = (
            ("triangles", 90000, "triangles"),
            ("unweighted_vertices", 4, "skin weights"),
            ("non_normalized_vertices", 2, "normalize"),
            ("max_bone_influences", 8, "influences"),
            ("tpose_compatible", False, "T-pose"),
        )
        for key, value, message in cases:
            with self.subTest(key=key):
                self.write_valid_pack()
                audit_path = self.root / "audits/rigs/ben.fbx.audit.json"
                audit = json.loads(audit_path.read_text())
                audit[key] = value
                audit_path.write_bytes(canonical_json(audit))
                with self.assertRaisesRegex(CharacterPackError, message):
                    build_plan(self.manifest_path)
        self.write_valid_pack()
        audit_path = self.root / "audits/rigs/ben.fbx.audit.json"
        audit = json.loads(audit_path.read_text())
        del audit["humanoid_map"]["LeftHand"]
        audit_path.write_bytes(canonical_json(audit))
        with self.assertRaisesRegex(CharacterPackError, "LeftHand"):
            build_plan(self.manifest_path)

    def test_character_specific_clip_contract_lists_missing_roles(self):
        for cid, role in (("ben", "melee"), ("chromastone", "flight"), ("dnalien", "spit")):
            with self.subTest(cid=cid):
                manifest = self.manifest_template()
                for character in manifest["characters"]:
                    character["active"] = character["id"] == cid
                del manifest["animation_sets"][0]["clips"][role]
                self.write_valid_pack(manifest)
                with self.assertRaisesRegex(CharacterPackError, role):
                    build_plan(self.manifest_path)

    def test_clip_loop_range_and_avatar_skeleton_are_checked(self):
        manifest = self.read_manifest()
        manifest["animation_sets"][0]["clips"]["death"]["loop"] = True
        self.manifest_path.write_bytes(canonical_json(manifest))
        with self.assertRaisesRegex(CharacterPackError, "loop"):
            build_plan(self.manifest_path)
        self.write_valid_pack()
        audit_path = self.root / "audits/animations/library.fbx.audit.json"
        audit = json.loads(audit_path.read_text())
        audit["skeleton_hash"] = "0" * 64
        audit_path.write_bytes(canonical_json(audit))
        with self.assertRaisesRegex(CharacterPackError, "skeleton differs"):
            build_plan(self.manifest_path)

    def test_clip_motion_seam_and_release_contract_are_enforced(self):
        for key, value, message in (
            ("loop_seam_max_angle_deg", 48.0, "loop seam"),
            ("root_planar_range_m", 1.8, "in-place"),
            ("root_yaw_range_deg", 75.0, "root yaw"),
            ("pose_range_max_angle_deg", 0.0, "static"),
        ):
            with self.subTest(key=key):
                self.write_valid_pack()
                audit_path = self.root / "audits/animations/library.fbx.audit.json"
                audit = json.loads(audit_path.read_text())
                walk = next(item for item in audit["clip_audits"] if item["role"] == "walk")
                walk[key] = value
                audit_path.write_bytes(canonical_json(audit))
                with self.assertRaisesRegex(CharacterPackError, message):
                    build_plan(self.manifest_path)
        for role in ("melee", "spit"):
            with self.subTest(role=role):
                self.write_valid_pack()
                manifest = self.read_manifest()
                manifest["animation_sets"][0]["clips"][role]["release_time"] = 0.0
                self.manifest_path.write_bytes(canonical_json(manifest))
                with self.assertRaisesRegex(CharacterPackError, "release_time"):
                    build_plan(self.manifest_path)

    def test_cli_writes_atomically_and_check_mode_has_no_side_effects(self):
        output = self.root / "out/import_plan.json"
        credits = self.root / "out/ATTRIBUTION.txt"
        self.assertEqual(0, main(["--manifest", str(self.manifest_path), "--check", "--output", str(output)]))
        self.assertFalse(output.exists())
        self.assertEqual(0, main(["--manifest", str(self.manifest_path), "--output", str(output), "--credits", str(credits)]))
        first = output.read_bytes()
        self.assertEqual(0, main(["--manifest", str(self.manifest_path), "--output", str(output), "--credits", str(credits)]))
        self.assertEqual(first, output.read_bytes())
        self.assertFalse(list(output.parent.glob("*.tmp")))


if __name__ == "__main__":
    unittest.main()
