import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';

const DEG = Math.PI / 180;
const UP = new THREE.Vector3(0, 1, 0);
const unitBox = new THREE.BoxGeometry(1, 1, 1);
const unitCylinder = new THREE.CylinderGeometry(1, 1, 1, 10);
const scratchMatrix = new THREE.Matrix4();
const scratchQuat = new THREE.Quaternion();
const scratchScale = new THREE.Vector3();
const scratchPosition = new THREE.Vector3();

function rng(seed) {
  let state = seed >>> 0;
  return () => {
    state += 0x6D2B79F5;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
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

function facadeTextures(style) {
  const bases = ['#776d64', '#515d66', '#70625d', '#777b79'];
  const random = rng(7100 + style * 97);
  const map = canvasTexture(256, 512, (ctx, w, h) => {
    ctx.fillStyle = bases[style]; ctx.fillRect(0, 0, w, h);
    const grad = ctx.createLinearGradient(0, 0, w, 0);
    grad.addColorStop(0, 'rgba(0,0,0,.18)'); grad.addColorStop(.5, 'rgba(255,255,255,.06)'); grad.addColorStop(1, 'rgba(0,0,0,.2)');
    ctx.fillStyle = grad; ctx.fillRect(0, 0, w, h);
    for (let i = 0; i < 900; i++) {
      const v = Math.floor(random() * 35);
      ctx.fillStyle = `rgba(${v},${v},${v},${random() * .09})`;
      ctx.fillRect(random() * w, random() * h, 1 + random() * 4, 1 + random() * 5);
    }
    const columns = style === 1 ? 5 : 4;
    const rows = 8;
    for (let y = 0; y < rows; y++) {
      ctx.fillStyle = 'rgba(0,0,0,.18)'; ctx.fillRect(0, y * h / rows, w, 3);
      for (let x = 0; x < columns; x++) {
        const cw = w / columns, rh = h / rows;
        const padX = style === 1 ? 7 : 18;
        const wx = x * cw + padX, wy = y * rh + 15;
        const ww = cw - padX * 2, wh = rh - 28;
        ctx.fillStyle = style === 1 ? '#213a48' : '#182831';
        ctx.fillRect(wx - 3, wy - 3, ww + 6, wh + 6);
        const glass = ctx.createLinearGradient(wx, wy, wx + ww, wy + wh);
        glass.addColorStop(0, '#253c49'); glass.addColorStop(.55, '#172b39'); glass.addColorStop(1, '#52606a');
        ctx.fillStyle = glass; ctx.fillRect(wx, wy, ww, wh);
        if (style !== 1) {
          ctx.fillStyle = 'rgba(190,200,196,.24)'; ctx.fillRect(wx + ww * .48, wy, 2, wh);
          ctx.fillStyle = 'rgba(0,0,0,.24)'; ctx.fillRect(wx, wy + wh - 3, ww, 3);
        }
      }
    }
  });
  const randomLights = rng(9100 + style * 41);
  const emissive = canvasTexture(256, 512, (ctx, w, h) => {
    ctx.fillStyle = '#000'; ctx.fillRect(0, 0, w, h);
    const columns = style === 1 ? 5 : 4, rows = 8;
    for (let y = 0; y < rows; y++) for (let x = 0; x < columns; x++) {
      if (randomLights() > .31) continue;
      const cw = w / columns, rh = h / rows, padX = style === 1 ? 7 : 18;
      ctx.fillStyle = randomLights() > .35 ? '#ffd18a' : '#8fd5e8';
      ctx.globalAlpha = .35 + randomLights() * .55;
      ctx.fillRect(x * cw + padX, y * rh + 15, cw - padX * 2, rh - 28);
    }
    ctx.globalAlpha = 1;
  });
  return { map, emissive };
}

function asphaltTexture() {
  const random = rng(10010);
  return canvasTexture(256, 256, (ctx, w, h) => {
    ctx.fillStyle = '#272b33'; ctx.fillRect(0, 0, w, h);
    for (let i = 0; i < 6500; i++) {
      const c = 32 + Math.floor(random() * 32);
      ctx.fillStyle = `rgba(${c},${c + 2},${c + 5},.32)`;
      ctx.fillRect(random() * w, random() * h, 1.5, 1.5);
    }
  });
}

function plazaTexture() {
  return canvasTexture(256, 256, (ctx, w, h) => {
    ctx.fillStyle = '#77767a'; ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = 'rgba(30,35,40,.25)'; ctx.lineWidth = 2;
    for (let x = 0; x <= w; x += 32) { ctx.beginPath(); ctx.moveTo(x, 0); ctx.lineTo(x, h); ctx.stroke(); }
    for (let y = 0; y <= h; y += 32) { ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y); ctx.stroke(); }
  });
}

function storefrontTexture() {
  const random = rng(430);
  return canvasTexture(512, 128, (ctx, w, h) => {
    ctx.fillStyle = '#101d26'; ctx.fillRect(0, 0, w, h);
    for (let i = 0; i < 8; i++) {
      const x = i * 64;
      ctx.fillStyle = i % 3 === 0 ? '#4b233c' : '#152f3d'; ctx.fillRect(x + 4, 10, 56, 108);
      const colors = ['#f48bce', '#72e6ff', '#ffd278', '#6effac'];
      ctx.fillStyle = colors[i % colors.length]; ctx.globalAlpha = .35; ctx.fillRect(x + 9, 22, 46, 70); ctx.globalAlpha = 1;
      ctx.fillStyle = '#e6fff3'; ctx.font = 'bold 10px Arial'; ctx.textAlign = 'center';
      ctx.fillText(['NYC DELI', 'OMNI TECH', 'PIZZA', 'BROADWAY'][i % 4], x + 32, 109);
      ctx.fillStyle = '#080d12'; ctx.fillRect(x + 61, 0, 3, h);
      if (random() > .5) { ctx.fillStyle = 'rgba(255,255,255,.14)'; ctx.fillRect(x + 13, 26, 4, 58); }
    }
  });
}

function transformed(geometry, x, y, z, sx = 1, sy = 1, sz = 1, yaw = 0) {
  const clone = geometry.clone();
  scratchQuat.setFromAxisAngle(UP, yaw * DEG);
  scratchMatrix.compose(scratchPosition.set(x, y, z), scratchQuat, scratchScale.set(sx, sy, sz));
  clone.applyMatrix4(scratchMatrix);
  return clone.index ? clone.toNonIndexed() : clone;
}

function stripGeometry(geometry) {
  const g = geometry.index ? geometry.toNonIndexed() : geometry;
  for (const key of Object.keys(g.attributes)) if (!['position', 'normal', 'uv', 'color'].includes(key)) g.deleteAttribute(key);
  if (!g.attributes.uv) g.setAttribute('uv', new THREE.BufferAttribute(new Float32Array(g.attributes.position.count * 2), 2));
  return g;
}

function withColor(geometry, hex) {
  const color = new THREE.Color(hex);
  const array = new Float32Array(geometry.attributes.position.count * 3);
  for (let i = 0; i < array.length; i += 3) { array[i] = color.r; array[i + 1] = color.g; array[i + 2] = color.b; }
  geometry.setAttribute('color', new THREE.BufferAttribute(array, 3));
  return geometry;
}

class Batch {
  constructor(material, parent, { shadow = false, receive = true } = {}) {
    this.material = material; this.parent = parent; this.shadow = shadow; this.receive = receive; this.parts = [];
  }
  add(geometry) { this.parts.push(stripGeometry(geometry)); }
  box(x, y, z, w, h, d, yaw = 0) { this.add(transformed(unitBox, x, y, z, w, h, d, yaw)); }
  cylinder(x, y, z, radius, height, yaw = 0) { this.add(transformed(unitCylinder, x, y, z, radius, height, radius, yaw)); }
  finish(name) {
    if (!this.parts.length) return null;
    const geometry = mergeGeometries(this.parts, false);
    this.parts.forEach(part => part.dispose());
    geometry.computeBoundingSphere();
    const mesh = new THREE.Mesh(geometry, this.material);
    mesh.name = name; mesh.castShadow = this.shadow; mesh.receiveShadow = this.receive;
    this.parent.add(mesh);
    return mesh;
  }
}

function buildingWalls(building) {
  const box = new THREE.BoxGeometry(building.width, building.height, building.depth).toNonIndexed();
  const positions = box.attributes.position;
  const normals = box.attributes.normal;
  const uv = box.attributes.uv;
  const wallVertices = [], wallNormals = [], wallUvs = [];
  for (let i = 0; i < positions.count; i++) {
    const face = Math.floor(i / 6);
    if (face === 2 || face === 3) continue;
    wallVertices.push(positions.getX(i) + building.x, positions.getY(i) + building.height / 2, positions.getZ(i) + building.z);
    wallNormals.push(normals.getX(i), normals.getY(i), normals.getZ(i));
    const horizontal = (face < 2 ? building.depth : building.width) / 14;
    uv.setXY(i, uv.getX(i) * horizontal, uv.getY(i) * building.height / 28);
    wallUvs.push(uv.getX(i), uv.getY(i));
  }
  box.dispose();
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute(wallVertices, 3));
  geometry.setAttribute('normal', new THREE.Float32BufferAttribute(wallNormals, 3));
  geometry.setAttribute('uv', new THREE.Float32BufferAttribute(wallUvs, 2));
  const colors = ['#c6b8a5', '#8ea6b2', '#ba9a8d', '#b9bcb4'];
  return withColor(geometry, colors[building.style] || colors[0]);
}

function addStorefrontWalls(batch, b) {
  if (b.height < 8) return;
  const offset = .03, bottom = .2, height = 3.9;
  for (const side of [-1, 1]) {
    const zPlane = new THREE.PlaneGeometry(b.width / 12, 1);
    // Plane UVs already span 0..1; stretch horizontally by the number of bays.
    const uv = zPlane.attributes.uv;
    for (let i = 0; i < uv.count; i++) uv.setX(i, uv.getX(i) * b.width / 12);
    const geometry = new THREE.PlaneGeometry(b.width, height);
    const uv2 = geometry.attributes.uv;
    for (let i = 0; i < uv2.count; i++) uv2.setX(i, uv2.getX(i) * b.width / 12);
    zPlane.dispose();
    batch.add(transformed(geometry, b.x, bottom + height / 2, b.z + side * (b.depth / 2 + offset), 1, 1, 1, side < 0 ? 180 : 0));
    geometry.dispose();
    const sideGeo = new THREE.PlaneGeometry(b.depth, height);
    const uv3 = sideGeo.attributes.uv;
    for (let i = 0; i < uv3.count; i++) uv3.setX(i, uv3.getX(i) * b.depth / 12);
    batch.add(transformed(sideGeo, b.x + side * (b.width / 2 + offset), bottom + height / 2, b.z, 1, 1, 1, side * 90));
    sideGeo.dispose();
  }
}

function makeSignTexture(text, palette) {
  const palettes = [
    ['#071d18', '#67ff9c', '#d8ffe7'], ['#260b24', '#ff76db', '#fff0fc'],
    ['#091d31', '#5fdcff', '#effcff'], ['#2c1710', '#ffaf55', '#fff4d8'],
  ];
  const [bg, accent, ink] = palettes[palette % palettes.length];
  return canvasTexture(768, 256, (ctx, w, h) => {
    ctx.fillStyle = bg; ctx.fillRect(0, 0, w, h);
    const gradient = ctx.createLinearGradient(0, 0, w, h);
    gradient.addColorStop(0, 'rgba(255,255,255,.09)'); gradient.addColorStop(.5, 'rgba(255,255,255,0)'); gradient.addColorStop(1, accent + '33');
    ctx.fillStyle = gradient; ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = accent; ctx.lineWidth = 8; ctx.strokeRect(10, 10, w - 20, h - 20);
    ctx.fillStyle = accent; ctx.fillRect(26, 30, 9, h - 60);
    ctx.font = `900 ${text.length > 11 ? 66 : 82}px Arial`;
    ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillStyle = ink;
    ctx.shadowColor = accent; ctx.shadowBlur = 20;
    ctx.fillText(text, w / 2 + 8, h / 2 + 3, w - 90);
    ctx.shadowBlur = 0; ctx.font = '600 18px monospace'; ctx.fillStyle = accent;
    ctx.fillText('TIMES SQUARE  •  NEW YORK CITY', w / 2 + 8, h - 30);
  }, false);
}

function createSky(root) {
  const material = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false, fog: false,
    uniforms: {
      topColor: { value: new THREE.Color('#192c50') },
      horizonColor: { value: new THREE.Color('#d18475') },
      groundColor: { value: new THREE.Color('#252132') },
    },
    vertexShader: `varying vec3 vDir; void main(){ vDir = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }`,
    fragmentShader: `
      varying vec3 vDir; uniform vec3 topColor; uniform vec3 horizonColor; uniform vec3 groundColor;
      void main(){
        float h = normalize(vDir).y;
        vec3 c = h > 0.0 ? mix(horizonColor, topColor, pow(clamp(h * 1.65, 0.0, 1.0), 0.65)) : mix(horizonColor, groundColor, clamp(-h*4.0,0.0,1.0));
        float band = exp(-abs(h - 0.08) * 18.0) * 0.12;
        c += vec3(1.0,0.44,0.22) * band;
        gl_FragColor = vec4(c,1.0);
      }`,
  });
  const sky = new THREE.Mesh(new THREE.SphereGeometry(1100, 32, 16), material);
  sky.frustumCulled = false; sky.renderOrder = -1000; root.add(sky);
}

export function createWorld(scene, layout) {
  const root = new THREE.Group();
  root.name = 'TimesSquare_500m_SharedLayout';
  root.rotation.y = layout.rotationDegrees * DEG;
  scene.add(root);
  scene.fog = new THREE.FogExp2('#293044', .00165);
  createSky(root);

  const hemisphere = new THREE.HemisphereLight('#9fbce8', '#302531', 1.65);
  root.add(hemisphere);
  const sun = new THREE.DirectionalLight('#ffd0a5', 3.1);
  sun.position.set(-120, 190, -90); sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  Object.assign(sun.shadow.camera, { left: -110, right: 110, top: 110, bottom: -110, near: 20, far: 430 });
  sun.shadow.bias = -.00035; sun.shadow.normalBias = .035;
  root.add(sun, sun.target);

  const maxAniso = 4;
  const asphaltMap = asphaltTexture(); asphaltMap.repeat.set(80, 80); asphaltMap.anisotropy = maxAniso;
  const plazaMap = plazaTexture(); plazaMap.repeat.set(20, 20);
  const asphaltMat = new THREE.MeshStandardMaterial({ map: asphaltMap, roughness: .88, metalness: .06 });
  const sidewalkMat = new THREE.MeshStandardMaterial({ color: '#8b8c91', roughness: .9 });
  const paintMat = new THREE.MeshBasicMaterial({ color: '#d5cba6' });
  const roofMat = new THREE.MeshStandardMaterial({ map: plazaMap, color: '#66646a', roughness: .86 });
  const plazaMat = new THREE.MeshStandardMaterial({ map: plazaMap, color: '#aaa5a0', roughness: .8 });
  const metalMat = new THREE.MeshStandardMaterial({ color: '#303942', roughness: .46, metalness: .68 });
  const glowMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffe7b0').multiplyScalar(2.4) });
  const woodMat = new THREE.MeshStandardMaterial({ color: '#735543', roughness: .92 });
  const redMat = new THREE.MeshStandardMaterial({ color: '#a62e3b', roughness: .52, metalness: .12 });
  const kioskMat = new THREE.MeshStandardMaterial({ color: '#24353d', roughness: .55, metalness: .4 });
  const shopMap = storefrontTexture();
  const shopMat = new THREE.MeshStandardMaterial({ map: shopMap, emissiveMap: shopMap, emissive: '#ffffff', emissiveIntensity: .55, roughness: .25, metalness: .25, side: THREE.DoubleSide });

  const asphalt = new Batch(asphaltMat, root);
  const sidewalks = new Batch(sidewalkMat, root);
  const paint = new Batch(paintMat, root, { receive: false });
  const roofs = new Batch(roofMat, root, { shadow: true });
  const plaza = new Batch(plazaMat, root);
  const shops = new Batch(shopMat, root);
  const metal = new Batch(metalMat, root, { shadow: true });
  const glow = new Batch(glowMat, root, { receive: false });
  const wood = new Batch(woodMat, root, { shadow: true });
  const redSteps = new Batch(redMat, root, { shadow: true });
  const kiosks = new Batch(kioskMat, root, { shadow: true });

  asphalt.box(0, -.14, 0, 1800, .12, 1800);
  asphalt.box(0, -.06, 0, 500, .12, 500);
  const sidewalkRects = [];
  const { avenues, streets } = layout;
  for (let xi = 0; xi < avenues.positions.length - 1; xi++) {
    const left = avenues.positions[xi] + avenues.width / 2;
    const right = avenues.positions[xi + 1] - avenues.width / 2;
    for (let zi = 0; zi < streets.positions.length - 1; zi++) {
      const top = streets.positions[zi] + streets.width / 2;
      const bottom = streets.positions[zi + 1] - streets.width / 2;
      const rect = { minX: left, maxX: right, minZ: top, maxZ: bottom };
      sidewalkRects.push(rect);
      sidewalks.box((left + right) / 2, .025, (top + bottom) / 2, right - left, .05, bottom - top);
    }
  }
  for (const x of avenues.positions) for (let z = -240; z < 240; z += 13) paint.box(x, .008, z, .18, .015, 4.5);
  for (const z of streets.positions) for (let x = -240; x < 240; x += 13) paint.box(x, .009, z, 4.5, .015, .18);
  for (const avenue of [-80, 80]) for (const street of [-80, 80]) for (let s = -3; s <= 3; s++) {
    paint.box(avenue + s * 1.4, .012, street + 8, .75, .018, 3.2);
    paint.box(avenue + 9, .012, street + s * 1.25, 3.2, .018, .7);
  }
  const broadway = layout.broadway;
  const bdx = broadway.bx - broadway.ax, bdz = broadway.bz - broadway.az;
  const blen = Math.hypot(bdx, bdz), byaw = Math.atan2(bdx, bdz) / DEG;
  const bx = (broadway.ax + broadway.bx) / 2, bz = (broadway.az + broadway.bz) / 2;
  asphalt.box(bx, .005, bz, broadway.width, .015, blen, byaw);
  const nx = bdz / blen, nz = -bdx / blen;
  for (const side of [-1, 1]) paint.box(bx + nx * side * 7.05, .017, bz + nz * side * 7.05, .22, .012, blen, byaw);

  plaza.cylinder(0, .018, 0, layout.plazaRadius + .7, .036);
  plaza.cylinder(0, .031, 0, layout.plazaRadius, .062);

  const facadeBatches = [0, 1, 2, 3].map(style => {
    const { map, emissive } = facadeTextures(style);
    const material = new THREE.MeshStandardMaterial({
      map, emissiveMap: emissive, emissive: '#ffffff', emissiveIntensity: style === 1 ? .75 : .48,
      vertexColors: true, roughness: style === 1 ? .32 : .8, metalness: style === 1 ? .36 : .05,
    });
    return new Batch(material, root, { shadow: true });
  });
  const obstacles = [];
  for (const b of layout.buildings) {
    facadeBatches[b.style % 4].add(buildingWalls(b));
    roofs.box(b.x, b.height - .12, b.z, b.width, .24, b.depth);
    addStorefrontWalls(shops, b);
    if (b.parapet) {
      roofs.box(b.x, b.height + .4, b.z - b.depth / 2 + .18, b.width, .8, .36);
      roofs.box(b.x, b.height + .4, b.z + b.depth / 2 - .18, b.width, .8, .36);
      roofs.box(b.x - b.width / 2 + .18, b.height + .4, b.z, .36, .8, b.depth);
      roofs.box(b.x + b.width / 2 - .18, b.height + .4, b.z, .36, .8, b.depth);
    }
    obstacles.push({ id: b.id, minX: b.x - b.width / 2, maxX: b.x + b.width / 2, minZ: b.z - b.depth / 2, maxZ: b.z + b.depth / 2, minY: 0, maxY: b.height, yaw: 0 });
  }
  for (const p of layout.roofProps) {
    const scale = Math.max(.4, p.scale);
    if (p.type === 'waterTower') {
      for (const x of [-1, 1]) for (const z of [-1, 1]) metal.box(p.x + x * .9 * scale, p.y + 1.4 * scale, p.z + z * .9 * scale, .16 * scale, 2.8 * scale, .16 * scale);
      wood.cylinder(p.x, p.y + 4 * scale, p.z, 1.65 * scale, 2.8 * scale);
      metal.cylinder(p.x, p.y + 5.5 * scale, p.z, 1.72 * scale, .18 * scale);
    } else {
      metal.box(p.x, p.y + .65 * scale, p.z, 3 * scale, 1.3 * scale, 2.1 * scale, p.yaw);
      metal.box(p.x, p.y + 1.36 * scale, p.z, 2.4 * scale, .12 * scale, 1.5 * scale, p.yaw);
    }
  }
  for (const lamp of layout.lamps) {
    const fx = Math.sin(lamp.yaw * DEG), fz = Math.cos(lamp.yaw * DEG);
    metal.cylinder(lamp.x, .35, lamp.z, .22, .6);
    metal.cylinder(lamp.x, 2.95, lamp.z, .085, 5.5);
    metal.box(lamp.x + fx * .42, 5.6, lamp.z + fz * .42, .11, .11, .95, lamp.yaw);
    glow.box(lamp.x + fx * .78, 5.48, lamp.z + fz * .78, .34, .15, .58, lamp.yaw);
  }
  for (const p of layout.props) {
    const target = p.type === 'redSteps' ? redSteps : p.type === 'kiosk' ? kiosks : metal;
    target.box(p.x, p.y + p.height / 2 + .05, p.z, p.width, p.height, p.depth, p.yaw);
    if (p.type === 'kiosk') {
      glow.box(p.x, p.y + p.height - .35, p.z, p.width * .86, .45, p.depth + .03, p.yaw);
    } else if (p.type === 'redSteps') {
      for (let step = 0; step < 6; step++) {
        const localZ = -p.depth / 2 + (step + .5) * p.depth / 6;
        const c = Math.cos(p.yaw * DEG), s = Math.sin(p.yaw * DEG);
        redSteps.box(p.x + s * localZ, .15 + step * .31, p.z + c * localZ, p.width, .3 + step * .04, p.depth / 6, p.yaw);
      }
    }
    if (p.solid) obstacles.push({
      id: p.type, x: p.x, z: p.z, width: p.width, depth: p.depth,
      minY: p.y, maxY: p.y + p.height, yaw: p.yaw * DEG,
    });
  }
  const signMeshes = [];
  for (const sign of layout.signs) {
    metal.box(sign.x, sign.y, sign.z, sign.width + .3, sign.height + .3, .22, sign.yaw);
    const texture = makeSignTexture(sign.text, sign.palette);
    const material = new THREE.MeshStandardMaterial({ map: texture, emissiveMap: texture, emissive: '#ffffff', emissiveIntensity: 1.35, roughness: .4 });
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(sign.width, sign.height), material);
    mesh.position.set(sign.x + Math.sin(sign.yaw * DEG) * .13, sign.y, sign.z + Math.cos(sign.yaw * DEG) * .13);
    mesh.rotation.y = sign.yaw * DEG;
    root.add(mesh); signMeshes.push(mesh);
  }

  const skylineMat = new THREE.MeshStandardMaterial({ color: '#263247', roughness: .65, metalness: .22, emissive: '#111927', emissiveIntensity: .5 });
  const skyline = new Batch(skylineMat, root);
  for (const b of layout.skyline) skyline.box(b.x, b.height / 2 - 1, b.z, b.width, b.height, b.depth);

  asphalt.finish('Asphalt'); sidewalks.finish('Sidewalks'); paint.finish('LanePaint');
  roofs.finish('Roofs'); plaza.finish('Plaza'); shops.finish('Storefronts');
  facadeBatches.forEach((batch, i) => batch.finish(`Facades_${i}`));
  metal.finish('StreetMetal'); glow.finish('PracticalLights'); wood.finish('WaterTowers');
  redSteps.finish('TKTS_RedSteps'); kiosks.finish('Kiosks'); skyline.finish('DistantSkyline');

  function groundHeight(x, z, currentY = 0) {
    let height = 0;
    if (x * x + z * z < layout.plazaRadius ** 2) height = .062;
    for (const rect of sidewalkRects) {
      if (x >= rect.minX && x <= rect.maxX && z >= rect.minZ && z <= rect.maxZ) { height = Math.max(height, .05); break; }
    }
    if (currentY > .2) {
      for (const b of obstacles) {
        if (b.yaw) continue;
        if (x > b.minX && x < b.maxX && z > b.minZ && z < b.maxZ && currentY >= b.maxY - .6) height = Math.max(height, b.maxY);
      }
    }
    return height;
  }

  return {
    root, obstacles, groundHeight, sun, signMeshes,
    stats: { buildings: layout.buildings.length, signs: layout.signs.length, skyline: layout.skyline.length },
  };
}

function standard(color, roughness = .55, metalness = .08, emissive = null, intensity = 0) {
  return new THREE.MeshStandardMaterial({ color, roughness, metalness, emissive: emissive || '#000000', emissiveIntensity: intensity });
}

function limb(parent, material, radiusTop, radiusBottom, length, x, y, z) {
  const pivot = new THREE.Group(); pivot.position.set(x, y, z); parent.add(pivot);
  const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radiusTop, radiusBottom, length, 8), material);
  mesh.position.y = -length / 2; mesh.castShadow = true; pivot.add(mesh);
  return pivot;
}

function part(parent, geometry, material, x, y, z, sx = 1, sy = 1, sz = 1) {
  const mesh = new THREE.Mesh(geometry, material);
  mesh.position.set(x, y, z); mesh.scale.set(sx, sy, sz); mesh.castShadow = true; mesh.receiveShadow = true;
  parent.add(mesh); return mesh;
}

function createBen() {
  const group = new THREE.Group(); group.name = 'Ben_UltimateAlien_Procedural';
  const skin = standard('#c98d6b', .72), hair = standard('#3a241b', .85);
  const jacket = standard('#18231f', .62), green = standard('#42c86b', .48), white = standard('#d7e1dc', .7);
  const trousers = standard('#485348', .85), shoes = standard('#1a2020', .65);
  const torso = part(group, new THREE.BoxGeometry(.56, .68, .3), jacket, 0, 1.22, 0);
  part(group, new THREE.BoxGeometry(.12, .66, .315), green, -.2, 1.22, 0);
  part(group, new THREE.BoxGeometry(.12, .66, .315), green, .2, 1.22, 0);
  part(group, new THREE.BoxGeometry(.23, .5, .325), white, 0, 1.2, 0);
  const head = part(group, new THREE.SphereGeometry(.2, 16, 12), skin, 0, 1.77, .015, .9, 1.1, .9);
  part(group, new THREE.SphereGeometry(.205, 12, 8, 0, Math.PI * 2, 0, Math.PI * .55), hair, 0, 1.84, -.01, .96, .9, .98);
  const eyeMat = standard('#182b20', .3, 0, '#69ff8d', .45);
  part(group, new THREE.SphereGeometry(.026, 8, 6), eyeMat, -.07, 1.8, .173);
  part(group, new THREE.SphereGeometry(.026, 8, 6), eyeMat, .07, 1.8, .173);
  const leftArm = limb(group, jacket, .095, .075, .56, -.37, 1.49, 0);
  const rightArm = limb(group, jacket, .095, .075, .56, .37, 1.49, 0);
  part(leftArm, new THREE.SphereGeometry(.085, 10, 8), skin, 0, -.58, 0);
  part(rightArm, new THREE.SphereGeometry(.085, 10, 8), skin, 0, -.58, 0);
  const watch = part(leftArm, new THREE.CylinderGeometry(.105, .105, .09, 12), green, 0, -.48, 0);
  watch.rotation.z = Math.PI / 2;
  part(leftArm, new THREE.CylinderGeometry(.065, .065, .095, 12), standard('#07180f', .25, .3, '#5aff8c', 2.8), 0, -.48, 0).rotation.z = Math.PI / 2;
  const leftLeg = limb(group, trousers, .12, .085, .78, -.16, .9, 0);
  const rightLeg = limb(group, trousers, .12, .085, .78, .16, .9, 0);
  part(leftLeg, new THREE.BoxGeometry(.19, .12, .32), shoes, 0, -.79, .07);
  part(rightLeg, new THREE.BoxGeometry(.19, .12, .32), shoes, 0, -.79, .07);
  return { group, torso, head, leftArm, rightArm, leftLeg, rightLeg, form: 'Ben', height: 1.92 };
}

function createChromastone() {
  const group = new THREE.Group(); group.name = 'Chromastone_Procedural_Crystal';
  const crystal = standard('#7c287f', .22, .45, '#cf4cdb', .42);
  const dark = standard('#251538', .3, .5);
  const glow = standard('#f6b3ff', .15, .3, '#f083ff', 4.5);
  const cyan = standard('#9ff5ff', .15, .25, '#64eaff', 5);
  const torso = part(group, new THREE.OctahedronGeometry(.58, 0), crystal, 0, 1.38, 0, .8, 1.12, .52);
  part(group, new THREE.BoxGeometry(.44, .28, .32), dark, 0, .96, 0);
  const core = part(group, new THREE.OctahedronGeometry(.13, 0), glow, 0, 1.44, .3, 1, 1.3, .55);
  const head = part(group, new THREE.OctahedronGeometry(.26, 0), crystal, 0, 2.04, 0, .78, 1.08, .78);
  part(group, new THREE.ConeGeometry(.12, .5, 5), crystal, 0, 2.35, -.03).rotation.x = -.16;
  part(group, new THREE.BoxGeometry(.19, .035, .035), cyan, 0, 2.07, .205);
  const leftArm = limb(group, crystal, .12, .085, .68, -.44, 1.62, 0);
  const rightArm = limb(group, crystal, .12, .085, .68, .44, 1.62, 0);
  for (const side of [-1, 1]) {
    const shard = part(group, new THREE.ConeGeometry(.13, .68, 5), crystal, side * .43, 1.87, -.14);
    shard.rotation.z = -side * .55; shard.rotation.x = -.25;
  }
  part(leftArm, new THREE.OctahedronGeometry(.13, 0), glow, 0, -.69, 0, .85, 1.2, .85);
  part(rightArm, new THREE.OctahedronGeometry(.13, 0), glow, 0, -.69, 0, .85, 1.2, .85);
  const leftLeg = limb(group, dark, .15, .1, .88, -.19, .96, 0);
  const rightLeg = limb(group, dark, .15, .1, .88, .19, .96, 0);
  part(leftLeg, new THREE.OctahedronGeometry(.15, 0), crystal, 0, -.48, .03, .9, 1.7, .9);
  part(rightLeg, new THREE.OctahedronGeometry(.15, 0), crystal, 0, -.48, .03, .9, 1.7, .9);
  part(leftLeg, new THREE.OctahedronGeometry(.14, 0), crystal, 0, -.9, .08, .85, .6, 1.5);
  part(rightLeg, new THREE.OctahedronGeometry(.14, 0), crystal, 0, -.9, .08, .85, .6, 1.5);
  return { group, torso, head, core, leftArm, rightArm, leftLeg, rightLeg, form: 'Chromastone', height: 2.45 };
}

export function createDNAlien(index = 0) {
  const group = new THREE.Group(); group.name = `DNAlien_${index + 1}`;
  const skin = standard('#a6b84e', .52, .04), belly = standard('#ced47a', .68);
  const dark = standard('#3d4d2d', .65), glow = standard('#bfff65', .18, .1, '#a4ff47', 3.8);
  const torso = part(group, new THREE.SphereGeometry(.42, 12, 10), skin, 0, 1.18, 0, 1.1, 1.18, .75);
  torso.rotation.x = .2;
  part(group, new THREE.SphereGeometry(.32, 12, 8), belly, 0, 1.15, .19, .9, 1.05, .55);
  const head = part(group, new THREE.SphereGeometry(.28, 12, 10), skin, 0, 1.66, .17, 1, .92, 1.12);
  const mouth = part(group, new THREE.SphereGeometry(.13, 10, 8), dark, 0, 1.56, .42, 1.2, .55, .65);
  part(group, new THREE.SphereGeometry(.045, 8, 6), glow, -.11, 1.73, .39);
  part(group, new THREE.SphereGeometry(.045, 8, 6), glow, .11, 1.73, .39);
  const leftArm = limb(group, skin, .12, .075, .72, -.44, 1.42, .02);
  const rightArm = limb(group, skin, .12, .075, .72, .44, 1.42, .02);
  leftArm.rotation.z = -.3; rightArm.rotation.z = .3;
  const leftLeg = limb(group, dark, .14, .09, .74, -.2, .86, 0);
  const rightLeg = limb(group, dark, .14, .09, .74, .2, .86, 0);
  const tentacles = [];
  for (let i = 0; i < 4; i++) {
    const tentacle = part(group, new THREE.ConeGeometry(.045, .36, 6), skin, (i - 1.5) * .07, 1.38, .47);
    tentacle.rotation.x = Math.PI * .82; tentacles.push(tentacle);
  }
  return { group, torso, head, mouth, leftArm, rightArm, leftLeg, rightLeg, tentacles, form: 'DNAlien', height: 1.9 };
}

export function createPlayerModels(parent) {
  const ben = createBen(), chromastone = createChromastone();
  parent.add(ben.group, chromastone.group);
  chromastone.group.visible = false;
  return { ben, chromastone };
}

export function animateCharacter(model, time, speed, { flying = false, attacking = false, shield = false, hurt = false } = {}) {
  const stride = Math.min(1, speed / 5);
  const swing = Math.sin(time * (7 + stride * 3)) * .72 * stride;
  model.leftLeg.rotation.x = flying ? -.22 : swing;
  model.rightLeg.rotation.x = flying ? .28 : -swing;
  model.leftArm.rotation.x = flying ? -.5 : -swing * .75;
  model.rightArm.rotation.x = attacking ? -1.38 : shield ? -1.1 : flying ? -.5 : swing * .75;
  model.leftArm.rotation.z = shield ? -.48 : model.form === 'DNAlien' ? -.3 : -.05;
  model.rightArm.rotation.z = shield ? .48 : model.form === 'DNAlien' ? .3 : .05;
  model.torso.rotation.z = hurt ? Math.sin(time * 50) * .08 : Math.sin(time * 3) * .015;
  model.group.position.y = (flying ? Math.sin(time * 3.2) * .06 : Math.abs(Math.sin(time * 9)) * .035 * stride);
  if (model.tentacles) model.tentacles.forEach((t, i) => { t.rotation.z = Math.sin(time * 7 + i) * .22; });
}

export function createBeacon(parent, data) {
  const group = new THREE.Group(); group.name = 'HighbreedSignalBeacon';
  group.position.set(data.x, data.y + .06, data.z); parent.add(group);
  const metal = standard('#1d2d38', .3, .78);
  const crystalMat = standard('#db79ff', .15, .35, '#ee71ff', 5.2);
  const ringMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ed8aff').multiplyScalar(2.8), transparent: true, opacity: .9, blending: THREE.AdditiveBlending, depthWrite: false });
  part(group, new THREE.CylinderGeometry(2.3, 2.65, .42, 16), metal, 0, .21, 0);
  part(group, new THREE.CylinderGeometry(1.25, 1.75, .55, 12), metal, 0, .68, 0);
  const crystal = part(group, new THREE.OctahedronGeometry(.75, 0), crystalMat, 0, 2.25, 0, .75, 2.2, .75);
  const rings = [];
  for (let i = 0; i < 3; i++) {
    const ring = part(group, new THREE.TorusGeometry(1.35 + i * .24, .045, 6, 48), ringMat, 0, 1.35 + i * .72, 0);
    ring.rotation.x = Math.PI / 2 + (i - 1) * .35; rings.push(ring);
  }
  const shieldMaterial = new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending,
    uniforms: { color: { value: new THREE.Color('#a16cff') }, time: { value: 0 }, opacity: { value: .42 } },
    vertexShader: `varying vec3 vN; varying vec3 vV; varying vec3 vP; void main(){ vec4 mv=modelViewMatrix*vec4(position,1.0); vN=normalize(normalMatrix*normal); vV=normalize(-mv.xyz); vP=position; gl_Position=projectionMatrix*mv; }`,
    fragmentShader: `varying vec3 vN; varying vec3 vV; varying vec3 vP; uniform vec3 color; uniform float time; uniform float opacity;
      void main(){ float f=pow(1.0-abs(dot(normalize(vN),normalize(vV))),2.4); float lines=step(.92,fract((vP.y+sin(vP.x*7.0+time)*.08)*5.0)); float a=(f*.65+lines*.08+.025)*opacity; gl_FragColor=vec4(color*(1.3+f*1.8),a); }`,
  });
  const shield = new THREE.Mesh(new THREE.SphereGeometry(3.1, 32, 20), shieldMaterial);
  shield.position.y = 1.8; shield.scale.y = .82; group.add(shield);
  const light = new THREE.PointLight('#dc70ff', 14, 18, 2); light.position.y = 2.3; group.add(light);
  let unlocked = false, completed = false;
  return {
    group, shield, crystal,
    reset() {
      unlocked = completed = false; shield.visible = true;
      crystalMat.color.set('#db79ff'); crystalMat.emissive.set('#ee71ff'); crystalMat.emissiveIntensity = 5.2;
      ringMat.color.set('#ed8aff').multiplyScalar(2.8); light.color.set('#dc70ff'); light.intensity = 14;
      rings.forEach(ring => ring.scale.setScalar(1));
    },
    setUnlocked() {
      unlocked = true; shield.visible = false;
      crystalMat.color.set('#62ffab'); crystalMat.emissive.set('#3dff99');
      ringMat.color.set('#62ffab').multiplyScalar(2.4); light.color.set('#55ff9c');
    },
    complete() { completed = true; crystalMat.emissiveIntensity = .8; light.intensity = 2; },
    update(time, progress) {
      shieldMaterial.uniforms.time.value = time;
      shieldMaterial.uniforms.opacity.value = .38 + Math.sin(time * 3) * .06;
      crystal.rotation.y = time * (completed ? .3 : 1.1);
      crystal.position.y = 2.25 + Math.sin(time * 2.2) * .14;
      rings.forEach((ring, i) => { ring.rotation.z = time * (.35 + i * .2) * (i % 2 ? -1 : 1); ring.scale.setScalar(1 - progress * .7); });
      if (unlocked && !completed) crystalMat.emissiveIntensity = 4 + progress * 5;
    },
  };
}

export function createShieldMesh() {
  const material = new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending,
    uniforms: { time: { value: 0 }, impact: { value: 0 } },
    vertexShader: `varying vec3 vN; varying vec3 vV; varying vec3 vP; void main(){ vec4 mv=modelViewMatrix*vec4(position,1.0); vN=normalize(normalMatrix*normal); vV=normalize(-mv.xyz); vP=position; gl_Position=projectionMatrix*mv; }`,
    fragmentShader: `varying vec3 vN; varying vec3 vV; varying vec3 vP; uniform float time; uniform float impact;
      void main(){ float f=pow(1.0-abs(dot(normalize(vN),normalize(vV))),2.1); float grid=step(.94,fract(vP.y*8.0+time*.3))*step(.5,abs(sin(vP.x*14.0))); vec3 c=mix(vec3(.2,1.0,.65),vec3(.75,.35,1.0),f); gl_FragColor=vec4(c*(1.5+f*2.0+impact*2.0), f*.55+grid*.12+.035+impact*.12); }`,
  });
  const mesh = new THREE.Mesh(new THREE.SphereGeometry(1.22, 24, 16), material);
  mesh.scale.set(1, 1.15, .8); mesh.visible = false;
  return mesh;
}

export class Effects {
  constructor(parent) {
    this.parent = parent; this.items = [];
    this.sparkGeometry = new THREE.TetrahedronGeometry(.07, 0);
    this.sparkMaterials = new Map();
    this.beamMaterial = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ee8cff').multiplyScalar(3.5), transparent: true, opacity: .9, blending: THREE.AdditiveBlending, depthWrite: false });
    this.beam = new THREE.Mesh(new THREE.CylinderGeometry(1, 1, 1, 10, 1, true), this.beamMaterial);
    this.beam.visible = false; this.beam.frustumCulled = false; parent.add(this.beam);
    this.beamCore = new THREE.Mesh(new THREE.CylinderGeometry(1, 1, 1, 8, 1, true), new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffffff').multiplyScalar(4), blending: THREE.AdditiveBlending, transparent: true, depthWrite: false }));
    this.beamCore.visible = false; this.beamCore.frustumCulled = false; parent.add(this.beamCore);
  }
  burst(position, color = '#8effb0', count = 12, speed = 5) {
    if (!this.sparkMaterials.has(color)) this.sparkMaterials.set(color, new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(2.5), transparent: true, blending: THREE.AdditiveBlending, depthWrite: false }));
    const material = this.sparkMaterials.get(color);
    for (let i = 0; i < count; i++) {
      const mesh = new THREE.Mesh(this.sparkGeometry, material.clone());
      mesh.position.copy(position); mesh.scale.setScalar(.7 + Math.random() * 1.5); this.parent.add(mesh);
      const velocity = new THREE.Vector3(Math.random() - .5, Math.random() * .85, Math.random() - .5).normalize().multiplyScalar(speed * (.4 + Math.random()));
      this.items.push({ mesh, velocity, life: .35 + Math.random() * .35, maxLife: .7 });
    }
  }
  ring(position, color = '#70ffad', radius = 4) {
    const material = new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(2.5), transparent: true, blending: THREE.AdditiveBlending, side: THREE.DoubleSide, depthWrite: false });
    const mesh = new THREE.Mesh(new THREE.RingGeometry(.88, 1, 48), material);
    mesh.rotation.x = -Math.PI / 2; mesh.position.copy(position); mesh.position.y += .1; this.parent.add(mesh);
    this.items.push({ mesh, ring: true, radius, life: .5, maxLife: .5 });
  }
  setBeam(start, end, visible, width = .14) {
    this.beam.visible = this.beamCore.visible = visible;
    if (!visible) return;
    const delta = end.clone().sub(start), length = delta.length();
    const midpoint = start.clone().addScaledVector(delta, .5);
    const quaternion = new THREE.Quaternion().setFromUnitVectors(UP, delta.normalize());
    for (const [mesh, scale] of [[this.beam, width], [this.beamCore, width * .36]]) {
      mesh.position.copy(midpoint); mesh.quaternion.copy(quaternion); mesh.scale.set(scale, length, scale);
    }
  }
  update(dt) {
    for (let i = this.items.length - 1; i >= 0; i--) {
      const item = this.items[i]; item.life -= dt;
      if (item.life <= 0) { this.parent.remove(item.mesh); item.mesh.material.dispose(); if (item.ring) item.mesh.geometry.dispose(); this.items.splice(i, 1); continue; }
      const t = 1 - item.life / item.maxLife;
      if (item.ring) item.mesh.scale.setScalar(.3 + t * item.radius);
      else { item.velocity.y -= 8 * dt; item.mesh.position.addScaledVector(item.velocity, dt); item.mesh.rotation.x += dt * 8; }
      item.mesh.material.opacity = Math.max(0, item.life / item.maxLife);
    }
  }
  clear() {
    for (const item of this.items) { this.parent.remove(item.mesh); item.mesh.material.dispose(); if (item.ring) item.mesh.geometry.dispose(); }
    this.items.length = 0; this.setBeam(new THREE.Vector3(), new THREE.Vector3(), false);
  }
}
