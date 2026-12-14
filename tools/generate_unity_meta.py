#!/usr/bin/env python3
"""Create deterministic Unity .meta files for source assets (no Unity install required)."""
from __future__ import annotations

import argparse
import hashlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets"
IGNORED_PARTS = {"Generated"}


def guid_for(relative: Path) -> str:
    return hashlib.md5(("Ben10.PhaseZero:" + relative.as_posix()).encode("utf-8")).hexdigest()


def body_for(path: Path, is_folder: bool) -> str:
    if is_folder:
        importer = "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}"
    elif path.suffix == ".cs":
        importer = (
            "MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n"
            "  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}"
        )
    elif path.suffix == ".shader":
        importer = (
            "ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n"
            "  nonModifiableTextures: []\n  preprocessorOverride: 0"
        )
    elif path.suffix == ".asmdef":
        importer = "AssemblyDefinitionImporter:\n  externalObjects: {}"
    elif path.suffix in {".b10mesh", ".glb"}:
        importer = "DefaultImporter:\n  externalObjects: {}"
    else:
        importer = "TextScriptImporter:\n  externalObjects: {}"
    return (
        "fileFormatVersion: 2\n"
        f"guid: {guid_for(path.relative_to(ROOT))}\n"
        f"{importer}\n"
        "  userData:\n"
        "  assetBundleName:\n"
        "  assetBundleVariant:\n"
    )


def expected_items():
    for path in sorted(ASSETS.rglob("*")):
        if any(part in IGNORED_PARTS for part in path.parts):
            continue
        if path.suffix == ".meta":
            continue
        if path.name in {"PhaseZero.unity", "PhaseZeroShaderRegistry.asset"} or path.name.startswith("PhaseTwo") and path.suffix == ".unity":
            continue
        relative = path.relative_to(ROOT).as_posix()
        if relative.startswith(("Assets/StreamingAssets/PhaseTwo/times-square/", "Assets/StreamingAssets/PhaseTwo/manhattan/")):
            continue
        yield path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    missing = []
    guids = {}
    for item in expected_items():
        meta = Path(str(item) + ".meta")
        expected = body_for(item, item.is_dir())
        if not meta.exists():
            missing.append(meta)
            if not args.check:
                meta.write_text(expected)
        content = meta.read_text() if meta.exists() else expected
        for line in content.splitlines():
            if line.startswith("guid: "):
                guid = line.split(": ", 1)[1].strip()
                if guid in guids:
                    raise SystemExit(f"Duplicate GUID: {meta} and {guids[guid]}")
                guids[guid] = meta
    if args.check and missing:
        raise SystemExit("Missing .meta files:\n" + "\n".join(str(p) for p in missing))
    print(f"OK Unity metadata | {len(guids)} unique GUIDs | created={0 if args.check else len(missing)}")


if __name__ == "__main__":
    main()
