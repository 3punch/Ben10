#!/usr/bin/env python3
"""Fast C# syntax gate for machines without Unity. This is NOT a Unity API/compiler check."""
from __future__ import annotations

import sys
from pathlib import Path

try:
    import tree_sitter_c_sharp
    from tree_sitter import Language, Parser
except ImportError:
    raise SystemExit(
        "Optional dependency missing. Run:\n"
        "  python -m pip install -r tools/requirements-validation.txt"
    )

ROOT = Path(__file__).resolve().parents[1]
parser = Parser(Language(tree_sitter_c_sharp.language()))
files = sorted((ROOT / "Assets").rglob("*.cs"))
failed = []
for path in files:
    source = path.read_bytes()
    tree = parser.parse(source)
    if tree.root_node.has_error:
        failed.append(path.relative_to(ROOT))

for path in failed:
    print(f"SYNTAX ERROR: {path}", file=sys.stderr)
print(f"C# syntax only: {len(files) - len(failed)}/{len(files)} files parsed")
if failed:
    raise SystemExit(1)
print("Unity compilation, asmdef resolution, shaders and runtime behaviour still require Unity 6000.3.30f1.")
