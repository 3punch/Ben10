import * as THREE from 'three';

const MAGIC = [66, 49, 48, 80, 50, 77, 83, 72]; // B10P2MSH
let crcTable;

export function crc32(bytes) {
  if (!crcTable) {
    crcTable = new Uint32Array(256);
    for (let i = 0; i < 256; i++) {
      let value = i;
      for (let bit = 0; bit < 8; bit++) value = value & 1 ? 0xEDB88320 ^ (value >>> 1) : value >>> 1;
      crcTable[i] = value >>> 0;
    }
  }
  let crc = 0xFFFFFFFF;
  for (let i = 0; i < bytes.length; i++) crc = crcTable[(crc ^ bytes[i]) & 0xFF] ^ (crc >>> 8);
  return (crc ^ 0xFFFFFFFF) >>> 0;
}

function exactArrayBuffer(input) {
  if (input instanceof ArrayBuffer) return input;
  if (ArrayBuffer.isView(input)) return input.buffer.slice(input.byteOffset, input.byteOffset + input.byteLength);
  throw new TypeError('Expected an ArrayBuffer or typed array');
}

export function decodeB10Mesh(input) {
  const buffer = exactArrayBuffer(input);
  const bytes = new Uint8Array(buffer);
  if (bytes.length < 28 || bytes.length > 64 * 1024 * 1024) throw new Error('Invalid B10P2MSH byte length');
  for (let i = 0; i < 8; i++) if (bytes[i] !== MAGIC[i]) throw new Error('B10P2MSH magic mismatch');
  const view = new DataView(buffer);
  const version = view.getUint32(8, true);
  const vertexCount = view.getUint32(12, true);
  const indexCount = view.getUint32(16, true);
  const submeshCount = view.getUint32(20, true);
  if (version !== 1 || vertexCount < 1 || vertexCount > 500000 || indexCount < 3 ||
      indexCount > 3000000 || indexCount % 3 || submeshCount < 1 || submeshCount > 12) {
    throw new Error('B10P2MSH version/count safety check failed');
  }
  const expectedLength = 24 + vertexCount * 32 + submeshCount * 16 + indexCount * 4 + 4;
  if (expectedLength !== bytes.length) throw new Error('B10P2MSH length mismatch');
  if (crc32(bytes.subarray(0, bytes.length - 4)) !== view.getUint32(bytes.length - 4, true)) {
    throw new Error('B10P2MSH CRC32 mismatch');
  }
  const positions = new Float32Array(buffer, 24, vertexCount * 3);
  const normals = new Float32Array(buffer, 24 + vertexCount * 12, vertexCount * 3);
  const uvs = new Float32Array(buffer, 24 + vertexCount * 24, vertexCount * 2);
  for (const array of [positions, normals, uvs]) {
    for (let i = 0; i < array.length; i++) if (!Number.isFinite(array[i])) throw new Error('Non-finite B10P2MSH vertex data');
  }
  let cursor = 24 + vertexCount * 32;
  const submeshes = [];
  let indexCursor = 0;
  for (let i = 0; i < submeshCount; i++) {
    const submesh = {
      firstIndex: view.getUint32(cursor, true),
      indexCount: view.getUint32(cursor + 4, true),
      material: view.getUint32(cursor + 8, true),
      flags: view.getUint32(cursor + 12, true),
    };
    cursor += 16;
    if (submesh.firstIndex !== indexCursor || !submesh.indexCount || submesh.indexCount % 3 ||
        submesh.firstIndex + submesh.indexCount > indexCount || submesh.material > 8) {
      throw new Error('Malformed B10P2MSH submesh');
    }
    indexCursor += submesh.indexCount;
    submeshes.push(submesh);
  }
  if (indexCursor !== indexCount) throw new Error('Incomplete B10P2MSH submesh coverage');
  const indices = new Uint32Array(buffer, cursor, indexCount);
  for (let i = 0; i < indices.length; i++) if (indices[i] >= vertexCount) throw new Error('B10P2MSH index outside vertex buffer');
  return { vertexCount, indexCount, positions, normals, uvs, submeshes, indices };
}

export async function sha256Hex(input, subtle = globalThis.crypto?.subtle) {
  if (!subtle) throw new Error('WebCrypto SHA-256 is unavailable in this context');
  const digest = await subtle.digest('SHA-256', exactArrayBuffer(input));
  return Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, '0')).join('');
}

export function toThreeGeometry(decoded) {
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(decoded.positions, 3));
  geometry.setAttribute('normal', new THREE.BufferAttribute(decoded.normals, 3));
  geometry.setAttribute('uv', new THREE.BufferAttribute(decoded.uvs, 2));
  geometry.setIndex(new THREE.BufferAttribute(decoded.indices, 1));
  for (const submesh of decoded.submeshes) geometry.addGroup(submesh.firstIndex, submesh.indexCount, submesh.material);
  geometry.computeBoundingBox();
  geometry.computeBoundingSphere();
  return geometry;
}

export async function fetchVerifiedMesh(url, record, fetchImpl = fetch) {
  const response = await fetchImpl(url);
  if (!response.ok) throw new Error(`${url}: HTTP ${response.status}`);
  const buffer = await response.arrayBuffer();
  if (buffer.byteLength !== record.bytes) throw new Error(`${url}: byte count differs from manifest`);
  const decoded = decodeB10Mesh(buffer); // Fail cheap CRC/structure checks before async digest.
  const hash = await sha256Hex(buffer);
  if (hash !== record.sha256.toLowerCase()) throw new Error(`${url}: SHA-256 mismatch`);
  if (decoded.vertexCount !== record.vertices || decoded.indexCount / 3 !== record.triangles) {
    throw new Error(`${url}: mesh counts differ from manifest`);
  }
  return decoded;
}

function canvasTexture(width, height, draw, repeat = true) {
  const canvas = document.createElement('canvas');
  canvas.width = width; canvas.height = height;
  const context = canvas.getContext('2d');
  draw(context, width, height);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  if (repeat) texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.anisotropy = 4;
  return texture;
}

function facadeTexture(style) {
  const palettes = [
    ['#72665a', '#282d32', '#c9b583'], ['#77756d', '#25333d', '#a9d4c8'],
    ['#334858', '#101c2a', '#8ed6d1'], ['#263746', '#0e1825', '#efc47d'],
  ];
  const [wall, dark, light] = palettes[style];
  return canvasTexture(256, 512, (ctx, w, h) => {
    ctx.fillStyle = wall; ctx.fillRect(0, 0, w, h);
    for (let floor = 0; floor < 8; floor++) {
      const y = floor * 64;
      ctx.fillStyle = style < 2 ? '#4b4843' : '#182835'; ctx.fillRect(0, y + 56, w, 8);
      for (let column = 0; column < 4; column++) {
        const x = column * 64;
        const lit = ((floor * 7 + column * 11 + style * 3) % 9) < 3;
        ctx.fillStyle = lit ? light : dark;
        ctx.fillRect(x + 10, y + 10, 44, 40);
        ctx.fillStyle = '#ffffff18'; ctx.fillRect(x + 13, y + 12, 4, 34);
        ctx.fillStyle = '#00000035'; ctx.fillRect(x + 32, y + 10, 3, 40);
      }
    }
  });
}

export function createPhaseTwoMaterials() {
  const facades = [0, 1, 2, 3].map(style => {
    const map = facadeTexture(style);
    return new THREE.MeshStandardMaterial({
      map, emissiveMap: map, emissive: style >= 2 ? '#8ab7bd' : '#d8b17b',
      emissiveIntensity: style >= 2 ? .32 : .22, roughness: style >= 2 ? .3 : .76,
      metalness: style >= 2 ? .42 : .06,
    });
  });
  const storefrontMap = canvasTexture(256, 128, (ctx, w, h) => {
    ctx.fillStyle = '#102c2a'; ctx.fillRect(0, 0, w, h);
    for (let x = 0; x < w; x += 64) {
      ctx.fillStyle = x % 128 ? '#a55375' : '#3dbb9b'; ctx.fillRect(x + 5, 8, 54, 16);
      ctx.fillStyle = '#172c36'; ctx.fillRect(x + 7, 31, 50, 88);
      ctx.fillStyle = '#8ad4c455'; ctx.fillRect(x + 11, 36, 18, 74);
    }
  });
  return [
    ...facades,
    new THREE.MeshStandardMaterial({ color: '#4c5059', roughness: .9 }),
    new THREE.MeshStandardMaterial({ color: '#252b33', roughness: .94, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 }),
    new THREE.MeshBasicMaterial({ color: '#d8bd67', polygonOffset: true, polygonOffsetFactor: -3, polygonOffsetUnits: -3 }),
    new THREE.MeshStandardMaterial({ color: '#777b83', roughness: .9, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 }),
    new THREE.MeshStandardMaterial({ map: storefrontMap, emissiveMap: storefrontMap, emissive: '#ffffff', emissiveIntensity: .65, roughness: .28, metalness: .3 }),
  ];
}
