# RawAssets (not committed)

Place large downloaded source files here (OpenGeoWorld GLB exports, NYC Open Data archives,
licensed FBX downloads, and uncompressed textures). This folder is intentionally outside
`Assets/` and ignored by Git so raw downloads do not enter Unity builds or consume Git history.

Record source URL, author, licence, download date, and changes in `docs/ASSET_PROVENANCE.md`
before moving any cleaned asset into `Assets/`.

## Phase Three character packs

Use `RawAssets/Characters/` for original/approved character FBX, animation FBX and textures:

1. Copy `tools/phase3/character_pack.example.json` to `RawAssets/Characters/character_pack.json`.
2. Activate only the character(s) being upgraded. Complete real rights/provenance fields; never
   mark a pending or actor-likeness asset as approved. Account-gated downloads and acceptance of
   Mixamo/Sketchfab/Asset Store terms remain the user's responsibility. Never store credentials here.
3. Keep every referenced source/texture inside this pack folder. Raw Mixamo or non-redistributable
   files stay local and are not included in Git or distributed as source assets.
4. Run Blender audit and hash stamping, then the fail-closed validator:

   ```bash
   blender -b --python tools/phase3/blender_character_audit.py -- \
     --manifest RawAssets/Characters/character_pack.json --stamp-hashes
   python3 tools/phase3/prepare_characters.py --manifest RawAssets/Characters/character_pack.json
   ```

5. Keep Python 3 on `PATH` (or set `BEN10_PYTHON` to its executable): Unity reruns the checked-in validator and rejects stale/edited plan or credits files. Import the generated `import_plan.json` from Unity's
   `Ben10 → Characters (Phase Three) → Import Approved Character Pack...` menu.

Full rig/clip budgets, socket conventions, incremental fallback and Unity CLI commands are in
[`docs/PHASE_THREE_CHARACTERS.md`](../docs/PHASE_THREE_CHARACTERS.md). Without an approved local
Catalog, all three original procedural characters remain available.
