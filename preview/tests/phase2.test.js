import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { crc32, decodeB10Mesh, fetchVerifiedMesh, sha256Hex, toThreeGeometry } from '../src/phase2.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const region = path.join(root, 'Assets/StreamingAssets/PhaseTwo/times-square-sample');
const manifest = JSON.parse(fs.readFileSync(path.join(region, 'manifest.json'), 'utf8'));
const exact = bytes => bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);

describe('Phase Two B10P2MSH and official NYC artifact', () => {
  it('computes the standard CRC32 check vector', () => {
    expect(crc32(new TextEncoder().encode('123456789'))).toBe(0xCBF43926);
  });

  it('decodes and SHA-verifies every committed Unity tile payload', async () => {
    let files = 0;
    for (const tile of manifest.tiles) {
      for (const record of Object.values(tile.files)) {
        const bytes = fs.readFileSync(path.join(region, record.path));
        const buffer = exact(bytes);
        const decoded = decodeB10Mesh(buffer);
        expect(decoded.vertexCount).toBe(record.vertices);
        expect(decoded.indexCount / 3).toBe(record.triangles);
        expect(await sha256Hex(buffer)).toBe(record.sha256);
        const geometry = toThreeGeometry(decoded);
        expect(geometry.groups.length).toBe(decoded.submeshes.length);
        expect(geometry.boundingBox.isEmpty()).toBe(false);
        geometry.dispose();
        files++;
      }
    }
    expect(files).toBe(16);
    expect(manifest.statistics.compiled_buildings).toBe(10);
    expect(manifest.statistics.compiled_street_segments).toBe(19);
  });

  it('preserves outward triangle normals in the real Lyceum/Americas meshes', () => {
    const record = manifest.tiles.flatMap(tile => Object.values(tile.files)).find(file => file.path.endsWith('lod0.b10mesh'));
    const { positions, normals, indices } = decodeB10Mesh(fs.readFileSync(path.join(region, record.path)));
    for (let i = 0; i < indices.length; i += 3) {
      const a = indices[i] * 3, b = indices[i + 1] * 3, c = indices[i + 2] * 3;
      const ux = positions[b] - positions[a], uy = positions[b + 1] - positions[a + 1], uz = positions[b + 2] - positions[a + 2];
      const vx = positions[c] - positions[a], vy = positions[c + 1] - positions[a + 1], vz = positions[c + 2] - positions[a + 2];
      const dot = (uy * vz - uz * vy) * normals[a] + (uz * vx - ux * vz) * normals[a + 1] + (ux * vy - uy * vx) * normals[a + 2];
      expect(dot).toBeGreaterThan(0);
    }
  });

  it('rejects CRC corruption before rendering', () => {
    const record = manifest.tiles[0].files.lod0;
    const corrupted = new Uint8Array(fs.readFileSync(path.join(region, record.path)));
    corrupted[40] ^= 0x20;
    expect(() => decodeB10Mesh(corrupted)).toThrow(/CRC32/);
  });

  it('rejects a SHA-256 mismatch even when the mesh CRC is valid', async () => {
    const record = { ...manifest.tiles[0].files.lod0, sha256: '0'.repeat(64) };
    const bytes = fs.readFileSync(path.join(region, manifest.tiles[0].files.lod0.path));
    const fetchImpl = async () => new Response(bytes, { status: 200 });
    await expect(fetchVerifiedMesh('./fake.b10mesh', record, fetchImpl)).rejects.toThrow(/SHA-256/);
  });

  it('keeps fixture provenance explicit about incomplete coverage and metric units', () => {
    expect(manifest.complete_official_extract).toBe(false);
    expect(manifest.units).toContain('0.3048');
    expect(manifest.sources.map(source => source.dataset_id).sort()).toEqual(['5zhs-2jue', 'inkn-q76z']);
    expect(manifest.mission.enemy_spawns).toHaveLength(3);
    expect(manifest.vertical_accuracy).toContain('flat datum');
  });
});
