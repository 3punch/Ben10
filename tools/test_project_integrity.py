from __future__ import annotations

import hashlib
import json
import re
import unittest
from pathlib import Path

from generate_unity_meta import expected_items

ROOT = Path(__file__).resolve().parents[1]


class ProjectIntegrityTests(unittest.TestCase):
    def test_unity_version_and_package_pins(self):
        version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text()
        self.assertIn("6000.3.30f1", version)
        manifest = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
        self.assertEqual("17.3.0", manifest["com.unity.render-pipelines.universal"])
        self.assertEqual("1.6.0", manifest["com.unity.test-framework"])
        self.assertEqual("2.0.0", manifest["com.unity.ugui"])
        self.assertNotIn("com.unity.render-pipelines.high-definition", manifest)

    def test_every_source_asset_has_a_unique_deterministic_meta(self):
        seen = {}
        count = 0
        for item in expected_items():
            meta = Path(str(item) + ".meta")
            self.assertTrue(meta.is_file(), f"Missing {meta.relative_to(ROOT)}")
            match = re.search(r"^guid: ([0-9a-f]{32})$", meta.read_text(), re.MULTILINE)
            self.assertIsNotNone(match, f"Malformed GUID in {meta}")
            guid = match.group(1)
            self.assertNotIn(guid, seen, f"Duplicate GUID in {meta} and {seen.get(guid)}")
            seen[guid] = meta
            count += 1
        self.assertGreaterEqual(count, 40)

    def test_editor_and_test_code_cannot_leak_into_runtime_assembly(self):
        runtime_files = list((ROOT / "Assets/Scripts").rglob("*.cs"))
        self.assertGreaterEqual(len(runtime_files), 20)
        for path in runtime_files:
            if "Editor" in path.parts:
                continue
            text = path.read_text()
            self.assertNotIn("using UnityEditor", text, path)
            self.assertNotIn("NUnit.Framework", text, path)
        editor = json.loads((ROOT / "Assets/Scripts/Editor/Ben10.PhaseZero.Editor.asmdef").read_text())
        tests = json.loads((ROOT / "Assets/Tests/EditMode/Ben10.PhaseZero.EditModeTests.asmdef").read_text())
        self.assertEqual(["Editor"], editor["includePlatforms"])
        self.assertEqual(["Editor"], tests["includePlatforms"])
        self.assertIn("Ben10.PhaseZero", editor["references"])
        self.assertIn("nunit.framework.dll", tests["precompiledReferences"])

    def test_preview_consumes_shared_data_without_a_second_layout_copy(self):
        config = (ROOT / "preview/vite.config.js").read_text()
        main = (ROOT / "preview/src/main.js").read_text()
        self.assertIn("../Assets/Resources/PhaseZero", config)
        self.assertIn("./data/city_layout.json", main)
        self.assertIn("./data/tuning.json", main)
        duplicated = list((ROOT / "preview").rglob("city_layout.json"))
        self.assertEqual([], [p for p in duplicated if "node_modules" not in p.parts and "dist" not in p.parts])

    def test_windows_build_is_mono_lz4hc_and_packages_data_folder(self):
        build_cs = (ROOT / "Assets/Scripts/Editor/PhaseZeroBuild.cs").read_text()
        setup_cs = (ROOT / "Assets/Scripts/Editor/PhaseZeroProjectSetup.cs").read_text()
        powershell = (ROOT / "tools/build_windows.ps1").read_text()
        self.assertIn("BuildTarget.StandaloneWindows64", build_cs)
        self.assertIn("BuildOptions.CompressWithLz4HC", build_cs)
        self.assertIn("ScriptingImplementation.Mono2x", setup_cs)
        self.assertIn("ResourceReloader.ReloadAllNullIn", setup_cs)
        self.assertIn("Get-ChildItem $BuildDir -Recurse -File", powershell)
        self.assertRegex(powershell, r"\$Payload = Get-ChildItem \$BuildDir\s*\|")

    def test_phase_two_is_isolated_reproducible_and_uses_shared_streaming_assets(self):
        requirements = (ROOT / "tools/requirements-phase2.txt").read_text()
        self.assertIn("shapely==2.1.2", requirements)
        self.assertIn("mapbox-earcut==1.0.3", requirements)
        fixture = json.loads((ROOT / "tools/phase2/fixtures/PROVENANCE.json").read_text())
        self.assertEqual({"5zhs-2jue", "inkn-q76z"}, {item["id"] for item in fixture["sources"]})
        for source in fixture["sources"]:
            digest = hashlib.sha256((ROOT / "tools/phase2/fixtures" / source["file"]).read_bytes()).hexdigest()
            self.assertEqual(source["sha256"], digest)
        city = json.loads((ROOT / "Assets/StreamingAssets/PhaseTwo/times-square-sample/manifest.json").read_text())
        self.assertEqual(2, city["schema"])
        self.assertFalse(city["complete_official_extract"])
        self.assertEqual(10, city["statistics"]["compiled_buildings"])
        vite = (ROOT / "preview/vite.config.js").read_text()
        self.assertIn("../Assets/StreamingAssets/PhaseTwo", vite)
        self.assertIn("nyc.html", vite)
        duplicated_meshes = [p for p in (ROOT / "preview").rglob("*.b10mesh") if not {"dist", "node_modules"}.intersection(p.parts)]
        self.assertEqual([], duplicated_meshes)
        bootstrap = (ROOT / "Assets/Scripts/World/PhaseTwoBootstrap.cs").read_text()
        setup = (ROOT / "Assets/Scripts/Editor/PhaseTwoProjectSetup.cs").read_text()
        self.assertIn("PhaseZeroGame", bootstrap)
        self.assertIn("PhaseZeroProjectSetup.ScenePath, true", setup)

    def test_phase_three_is_optional_licensed_and_cannot_ship_raw_fbx(self):
        example = json.loads((ROOT / "tools/phase3/character_pack.example.json").read_text())
        self.assertTrue(example["characters"])
        self.assertTrue(all(not character["active"] for character in example["characters"]))
        self.assertTrue(all(character["rights"]["status"] == "pending" for character in example["characters"]))
        self.assertTrue(all(not character["rights"]["contains_actor_likeness"] for character in example["characters"]))
        ignore = (ROOT / ".gitignore").read_text()
        self.assertIn("/RawAssets/*", ignore)
        self.assertIn("/Assets/Generated/", ignore)
        self.assertEqual([], list((ROOT / "Assets").rglob("*.fbx")) + list((ROOT / "RawAssets").rglob("*.fbx")))
        factory = (ROOT / "Assets/Scripts/Characters/CharacterVisualFactory.cs").read_text()
        for method in ("CreateBen", "CreateChromastone", "CreateDnaAlien"):
            self.assertIn("ProceduralCharacter." + method, factory)
        self.assertIn("FindForRuntime", factory)
        importer = ROOT / "Assets/Scripts/Editor/PhaseThreeCharacterImporter.cs"
        self.assertIn("Editor", importer.parts)
        importer_text = importer.read_text()
        self.assertIn("AvatarBuilder.BuildHumanAvatar", importer_text)
        self.assertIn("CopyVerifiedSource", importer_text)
        self.assertIn("prepare_characters.py", importer_text)
        self.assertIn("VerifyApprovedPack", importer_text)
        build = (ROOT / "Assets/Scripts/Editor/PhaseZeroBuild.cs").read_text()
        self.assertIn("PhaseThreeCharacterImporter.PrepareForBuild", build)
        self.assertIn("PhaseThreeCharacterImporter.CopyCreditsToBuild", build)
        playmode = json.loads((ROOT / "Assets/Tests/PlayMode/Ben10.PhaseZero.PlayModeTests.asmdef").read_text())
        self.assertNotIn("Ben10.PhaseZero.Editor", playmode["references"])
        self.assertIn("Ben10.PhaseZero", playmode["references"])


if __name__ == "__main__":
    unittest.main()
