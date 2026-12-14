import * as THREE from 'three';
import { createPhaseTwoMaterials, fetchVerifiedMesh, toThreeGeometry } from './phase2.js';

const $ = id => document.getElementById(id);
const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
const fa = new Intl.NumberFormat('fa-IR');

class NycDataExplorer {
  constructor(manifest, buildingDocument, baseUrl) {
    this.manifest = manifest;
    this.buildings = buildingDocument.buildings || [];
    this.baseUrl = baseUrl;
    this.tiles = new Map();
    this.keys = new Set();
    this.ready = false;
    this.dragging = false;
    this.dragDistance = 0;
    this.lodMode = 'auto';
    this.showLabels = true;
    this.labelItems = [];
    this.selected = null;
    this.fpsFrames = 0;
    this.fpsTime = 0;
    this.fps = 0;
    this.streamTimer = 0;
    this.clock = new THREE.Clock();
    this.initScene();
    this.bindControls();
    this.populateMetadata();
  }

  initScene() {
    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color('#263349');
    this.scene.fog = new THREE.FogExp2('#334054', .00165);
    this.camera = new THREE.PerspectiveCamera(58, innerWidth / innerHeight, .25, this.manifest.streaming.far_distance_m + 250);
    this.renderer = new THREE.WebGLRenderer({ canvas: $('nyc-canvas'), antialias: true, powerPreference: 'high-performance' });
    this.renderer.setPixelRatio(Math.min(devicePixelRatio || 1, 1.5));
    this.renderer.setSize(innerWidth, innerHeight, false);
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.12;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.materials = createPhaseTwoMaterials();
    this.cityRoot = new THREE.Group(); this.cityRoot.name = this.manifest.region_id; this.scene.add(this.cityRoot);
    const hemisphere = new THREE.HemisphereLight('#b7d4ef', '#3a3034', 1.8); this.scene.add(hemisphere);
    const sun = new THREE.DirectionalLight('#ffd4aa', 2.8);
    sun.position.set(-180, 300, -150); sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    Object.assign(sun.shadow.camera, { left: -260, right: 260, top: 260, bottom: -260, near: 20, far: 750 });
    sun.shadow.bias = -.0003; sun.shadow.normalBias = .04;
    this.scene.add(sun);
    const ground = new THREE.Mesh(
      new THREE.BoxGeometry(this.manifest.region_size_m, 1, this.manifest.region_size_m),
      new THREE.MeshStandardMaterial({ color: '#686c73', roughness: .95 }),
    );
    ground.position.y = -.5; ground.receiveShadow = true; ground.name = 'FlatStreetDatum_UntilDEM'; this.scene.add(ground);

    const grid = new THREE.GridHelper(this.manifest.region_size_m, Math.round(this.manifest.region_size_m / this.manifest.tile_size_m), '#65d99a', '#466052');
    grid.position.y = .055; grid.material.transparent = true; grid.material.opacity = .18; this.scene.add(grid);
    this.raycaster = new THREE.Raycaster();
    for (const descriptor of this.manifest.tiles) {
      const min = new THREE.Vector3(...descriptor.bounds_min);
      const max = new THREE.Vector3(...descriptor.bounds_max);
      const bounds = new THREE.Box3(min, max).expandByScalar(1);
      this.tiles.set(descriptor.id, { descriptor, bounds, loaded: false, loading: false, failed: false, lod: -1, lod0: null, lod1: null, surface: null });
    }
    this.setOverview();
  }

  async loadInitialTiles() {
    const spawn = new THREE.Vector3(...this.manifest.spawn.position);
    const initialRadius = Math.min(this.manifest.streaming.load_radius_m, this.manifest.tile_size_m * 1.65);
    const initial = [...this.tiles.values()]
      .filter(tile => this.horizontalDistance(tile, spawn) <= initialRadius)
      .sort((a, b) => this.horizontalDistance(a, spawn) - this.horizontalDistance(b, spawn));
    let completed = 0;
    await Promise.all(initial.map(async tile => {
      await this.loadTile(tile);
      completed++;
      $('load-detail').textContent = `verified tile ${completed} / ${initial.length} · ${tile.descriptor.id}`;
    }));
    this.updateLods();
    this.createLabels();
    this.ready = true;
    $('loading').classList.add('done');
    this.renderer.setAnimationLoop(() => this.frame());
  }

  async loadTile(tile) {
    if (tile.loaded || tile.loading || tile.failed) return;
    tile.loading = true;
    try {
      const files = tile.descriptor.files;
      const lod0Record = files.hero || files.lod0;
      const load = record => record ? fetchVerifiedMesh(`${this.baseUrl}/${record.path}`, record) : Promise.resolve(null);
      const [lod0, lod1, surface] = await Promise.all([load(lod0Record), load(files.lod1), load(files.surface)]);
      if (lod0) tile.lod0 = this.makeMesh(lod0, tile.descriptor.id, `${tile.descriptor.id}_LOD0${files.hero ? '_HERO' : ''}`, true);
      if (lod1) tile.lod1 = this.makeMesh(lod1, tile.descriptor.id, `${tile.descriptor.id}_LOD1`, true);
      if (surface) tile.surface = this.makeMesh(surface, tile.descriptor.id, `${tile.descriptor.id}_RoadSurface`, false);
      tile.loaded = true; tile.lod = -1;
    } catch (error) {
      tile.failed = true;
      console.error(error);
      this.showError(error);
    } finally { tile.loading = false; }
  }

  makeMesh(decoded, tileId, name, shadows) {
    const mesh = new THREE.Mesh(toThreeGeometry(decoded), this.materials);
    mesh.name = name; mesh.castShadow = shadows; mesh.receiveShadow = true; mesh.userData.surface = !shadows;
    mesh.visible = false; mesh.userData.tileId = tileId;
    this.cityRoot.add(mesh);
    return mesh;
  }

  unloadTile(tile) {
    for (const mesh of [tile.lod0, tile.lod1, tile.surface]) {
      if (!mesh) continue;
      this.cityRoot.remove(mesh); mesh.geometry.dispose();
    }
    tile.lod0 = tile.lod1 = tile.surface = null; tile.loaded = false; tile.lod = -1;
  }

  updateStreaming(dt) {
    this.streamTimer -= dt;
    if (this.streamTimer > 0) return;
    this.streamTimer = .25;
    let active = [...this.tiles.values()].filter(tile => tile.loading).length;
    const candidates = [];
    for (const tile of this.tiles.values()) {
      const distance = this.horizontalDistance(tile, this.camera.position);
      if (tile.loaded && distance > this.manifest.streaming.load_radius_m * 1.3) this.unloadTile(tile);
      else if (!tile.loaded && !tile.loading && !tile.failed && distance <= this.manifest.streaming.load_radius_m) {
        candidates.push([distance, tile]);
      }
    }
    candidates.sort((a, b) => a[0] - b[0]);
    for (const [, tile] of candidates) {
      if (active >= 2) break;
      active++; this.loadTile(tile).then(() => this.updateLods());
    }
    this.updateLods();
  }

  updateLods() {
    let visibleTriangles = 0, loaded = 0, lod0 = 0;
    const threshold = this.manifest.streaming.lod0_distance_m;
    for (const tile of this.tiles.values()) {
      if (!tile.loaded) continue;
      loaded++;
      const distance = tile.bounds.distanceToPoint(this.camera.position);
      const inRange = distance <= this.manifest.streaming.far_distance_m;
      const hasBuildings = Boolean(tile.lod0 || tile.lod1);
      let desired = tile.lod;
      if (!hasBuildings) desired = -1;
      else if (this.lodMode !== 'auto') desired = Number(this.lodMode);
      else if (!tile.lod0) desired = 1;
      else if (!tile.lod1) desired = 0;
      else if (tile.lod < 0) desired = distance <= threshold ? 0 : 1;
      else if (tile.lod === 0 && distance > threshold * 1.12) desired = 1;
      else if (tile.lod === 1 && distance < threshold * .9) desired = 0;
      if (desired === 1 && !tile.lod1) desired = 0;
      tile.lod = desired;
      if (tile.surface) tile.surface.visible = inRange;
      if (tile.lod0) tile.lod0.visible = inRange && desired === 0;
      if (tile.lod1) tile.lod1.visible = inRange && desired === 1;
      if (inRange) {
        const record = desired === 0 ? (tile.descriptor.files.hero || tile.descriptor.files.lod0) : desired === 1 ? tile.descriptor.files.lod1 : null;
        if (record) visibleTriangles += record.triangles;
        if (tile.descriptor.files.surface) visibleTriangles += tile.descriptor.files.surface.triangles;
        if (desired === 0) lod0++;
      }
    }
    this.visibleTriangles = visibleTriangles;
    $('tile-count').textContent = `${loaded} / ${this.tiles.size}`;
    $('triangle-count').textContent = fa.format(visibleTriangles);
    $('fps').textContent = `${this.fps.toFixed(0)} FPS · ${this.lodMode === 'auto' ? `LOD0:${lod0}` : this.lodMode}`;
  }

  horizontalDistance(tile, position) {
    const center = tile.bounds.getCenter(new THREE.Vector3());
    return Math.hypot(position.x - center.x, position.z - center.z);
  }

  populateMetadata() {
    $('region-name').textContent = this.manifest.region_id;
    $('region-description').textContent = this.manifest.description;
    $('building-count').textContent = fa.format(this.manifest.statistics.compiled_buildings);
    $('street-count').textContent = fa.format(this.manifest.statistics.compiled_street_segments);
    if (this.manifest.complete_official_extract) {
      document.querySelector('.warning').textContent = 'این extract کاملِ bbox رسمی است، اما هنوز blockout آزمایشی LOD1 است؛ بام‌های پیچیده، DEM، آب و بافت‌های واقعی در این مرحله نیستند.';
    }
    const list = $('register-list');
    for (const building of this.buildings) {
      const button = document.createElement('button'); button.type = 'button'; button.className = 'building-row';
      const title = document.createElement('div');
      const id = document.createElement('b'); id.textContent = `DOITT ${building.doitt_id} · BIN ${building.bin || '—'}`;
      const name = document.createElement('small'); name.textContent = `${building.name || 'Unnamed official footprint'} · ${building.tile}`;
      title.append(id, name);
      const height = document.createElement('strong'); height.textContent = `${building.roof_height_above_ground_m.toFixed(1)} m${building.height_estimated ? ' EST' : ''}`;
      button.append(title, height);
      button.addEventListener('click', () => this.focusBuilding(building));
      list.appendChild(button);
    }
  }

  createLabels() {
    for (const building of this.buildings) {
      if (!building.roof_anchor) continue;
      const element = document.createElement('div'); element.className = 'building-label';
      element.textContent = `${building.name || `DOITT ${building.doitt_id}`} · ${building.roof_height_above_ground_m.toFixed(0)}m`;
      $('labels').appendChild(element);
      this.labelItems.push({ building, element, position: new THREE.Vector3(...building.roof_anchor).add(new THREE.Vector3(0, 3, 0)) });
    }
  }

  updateLabels() {
    const ranked = this.labelItems.map(item => [item.position.distanceTo(this.camera.position), item]).sort((a, b) => a[0] - b[0]);
    for (let i = 0; i < ranked.length; i++) {
      const [distance, item] = ranked[i];
      if (!this.showLabels || distance > 650 || i >= 12 || (i >= 4 && !item.building.name)) {
        item.element.style.display = 'none'; continue;
      }
      const projected = item.position.clone().project(this.camera);
      if (projected.z < -1 || projected.z > 1 || Math.abs(projected.x) > 1.05 || Math.abs(projected.y) > 1.05) {
        item.element.style.display = 'none'; continue;
      }
      const pixelX = (projected.x * .5 + .5) * innerWidth;
      const pixelY = (-projected.y * .5 + .5) * innerHeight;
      const underInspector = innerWidth > 900 && pixelX > innerWidth - 360 && pixelY > 90;
      if (pixelY < 100 || pixelY > innerHeight - 75 || pixelX < 15 || underInspector) {
        item.element.style.display = 'none'; continue;
      }
      item.element.style.display = 'block';
      item.element.style.left = `${pixelX}px`;
      item.element.style.top = `${pixelY}px`;
    }
  }

  lookAt(target) {
    const direction = target.clone().sub(this.camera.position).normalize();
    this.yaw = Math.atan2(direction.x, direction.z);
    this.pitch = Math.asin(clamp(direction.y, -1, 1));
    this.camera.lookAt(target);
  }

  setOverview() {
    const span = this.manifest.region_size_m;
    const roof = this.manifest.bounds_max[1];
    const scale = Math.max(span, roof * 2.3);
    this.camera.position.set(-scale * .7, Math.max(270, scale * .66), -scale * .76);
    this.lookAt(new THREE.Vector3(15, Math.max(24, roof * .18), 0));
    this.updateLods();
  }

  setStreetView() {
    const spawn = this.manifest.spawn;
    this.camera.position.set(spawn.position[0], 2.4, spawn.position[2]);
    if (this.buildings.length) {
      const center = this.buildings.reduce((sum, building) => sum.add(new THREE.Vector3(...building.roof_anchor)), new THREE.Vector3()).divideScalar(this.buildings.length);
      this.lookAt(new THREE.Vector3(center.x, 20, center.z));
    } else {
      this.yaw = spawn.yaw_degrees * Math.PI / 180; this.pitch = .16; this.applyLook();
    }
  }

  focusBuilding(building) {
    if (!building.roof_anchor) return;
    const anchor = new THREE.Vector3(...building.roof_anchor);
    this.camera.position.copy(anchor).add(new THREE.Vector3(72, Math.max(30, anchor.y * .25), -86));
    this.camera.position.y = Math.max(34, this.camera.position.y);
    this.lookAt(new THREE.Vector3(anchor.x, Math.max(8, anchor.y * .48), anchor.z));
    $('register-panel').classList.add('hidden');
  }

  applyLook() {
    const cp = Math.cos(this.pitch);
    const direction = new THREE.Vector3(Math.sin(this.yaw) * cp, Math.sin(this.pitch), Math.cos(this.yaw) * cp);
    this.camera.lookAt(this.camera.position.clone().add(direction));
  }

  bindControls() {
    const canvas = this.renderer.domElement;
    window.addEventListener('resize', () => {
      this.camera.aspect = innerWidth / innerHeight; this.camera.updateProjectionMatrix();
      this.renderer.setSize(innerWidth, innerHeight, false);
    });
    window.addEventListener('keydown', event => {
      if (['Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(event.code)) event.preventDefault();
      this.keys.add(event.code);
    });
    window.addEventListener('keyup', event => this.keys.delete(event.code));
    window.addEventListener('blur', () => { this.keys.clear(); this.dragging = false; });
    canvas.addEventListener('mousedown', event => { this.dragging = true; this.dragDistance = 0; this.lastMouse = [event.clientX, event.clientY]; });
    window.addEventListener('mouseup', event => {
      if (!this.dragging) return;
      this.dragging = false;
      if (this.dragDistance < 5 && event.target === canvas) this.pick(event.clientX, event.clientY);
    });
    window.addEventListener('mousemove', event => {
      if (!this.dragging) return;
      const dx = event.clientX - this.lastMouse[0], dy = event.clientY - this.lastMouse[1];
      this.lastMouse = [event.clientX, event.clientY]; this.dragDistance += Math.abs(dx) + Math.abs(dy);
      this.yaw -= dx * .004; this.pitch = clamp(this.pitch - dy * .0035, -1.45, 1.35);
    });
    canvas.addEventListener('wheel', event => {
      event.preventDefault();
      const forward = new THREE.Vector3(); this.camera.getWorldDirection(forward);
      this.camera.position.addScaledVector(forward, -event.deltaY * .08);
    }, { passive: false });
    $('overview').addEventListener('click', () => this.setOverview());
    $('street-view').addEventListener('click', () => this.setStreetView());
    $('lod-mode').addEventListener('change', event => { this.lodMode = event.target.value; for (const tile of this.tiles.values()) tile.lod = -1; this.updateLods(); });
    $('wireframe').addEventListener('change', event => { for (const material of this.materials) material.wireframe = event.target.checked; });
    $('show-labels').addEventListener('change', event => { this.showLabels = event.target.checked; });
    $('building-register').addEventListener('click', () => $('register-panel').classList.toggle('hidden'));
    $('close-register').addEventListener('click', () => $('register-panel').classList.add('hidden'));
  }

  pick(x, y) {
    const pointer = new THREE.Vector2(x / innerWidth * 2 - 1, -(y / innerHeight) * 2 + 1);
    this.raycaster.setFromCamera(pointer, this.camera);
    const meshes = [];
    for (const tile of this.tiles.values()) if (tile.loaded) meshes.push(...[tile.lod0, tile.lod1, tile.surface].filter(mesh => mesh?.visible));
    const hit = this.raycaster.intersectObjects(meshes, false)[0];
    if (!hit) return;
    const id = hit.object.userData.tileId;
    const tile = this.tiles.get(id);
    if (this.selectionHelper) { this.scene.remove(this.selectionHelper); this.selectionHelper.geometry.dispose(); this.selectionHelper.material.dispose(); }
    this.selectionHelper = new THREE.Box3Helper(tile.bounds, '#75ffac'); this.scene.add(this.selectionHelper);
    const names = this.buildings.filter(building => building.tile === id).map(building => `DOITT ${building.doitt_id}`).join(' · ') || 'Road-only tile';
    $('selection').innerHTML = `Tile <b>${id}</b><br>${names}<br>LOD active: <b>${tile.lod}</b> · source hashes verified`;
  }

  move(dt) {
    const forwardAmount = Number(this.keys.has('KeyW') || this.keys.has('ArrowUp')) - Number(this.keys.has('KeyS') || this.keys.has('ArrowDown'));
    const rightAmount = Number(this.keys.has('KeyD') || this.keys.has('ArrowRight')) - Number(this.keys.has('KeyA') || this.keys.has('ArrowLeft'));
    const upAmount = Number(this.keys.has('Space') || this.keys.has('KeyE')) - Number(this.keys.has('KeyC') || this.keys.has('ControlLeft') || this.keys.has('KeyQ'));
    if (!forwardAmount && !rightAmount && !upAmount) return;
    const speed = (this.keys.has('ShiftLeft') || this.keys.has('ShiftRight') ? 105 : 32) * dt;
    const forward = new THREE.Vector3(Math.sin(this.yaw), 0, Math.cos(this.yaw));
    const right = new THREE.Vector3(-Math.cos(this.yaw), 0, Math.sin(this.yaw));
    this.camera.position.addScaledVector(forward, forwardAmount * speed).addScaledVector(right, rightAmount * speed);
    this.camera.position.y += upAmount * speed;
    const half = this.manifest.region_size_m * .5 - 2;
    this.camera.position.x = clamp(this.camera.position.x, -half, half);
    this.camera.position.z = clamp(this.camera.position.z, -half, half);
    this.camera.position.y = clamp(this.camera.position.y, 1.8, Math.max(450, this.manifest.bounds_max[1] + 100));
  }

  frame() {
    const dt = Math.min(this.clock.getDelta(), .05);
    this.move(dt); this.applyLook(); this.updateStreaming(dt); this.updateLabels();
    this.fpsFrames++; this.fpsTime += dt;
    if (this.fpsTime >= .5) { this.fps = this.fpsFrames / this.fpsTime; this.fpsFrames = 0; this.fpsTime = 0; this.updateLods(); }
    this.renderer.render(this.scene, this.camera);
  }

  showError(error) {
    $('loading').classList.remove('done');
    $('load-detail').className = 'error';
    $('load-detail').textContent = error.message;
  }

  snapshot() {
    return {
      ready: this.ready, region: this.manifest.region_id, buildings: this.buildings.length,
      tiles: this.tiles.size, loaded: [...this.tiles.values()].filter(tile => tile.loaded).length,
      triangles: this.visibleTriangles, lodMode: this.lodMode,
      camera: this.camera.position.toArray().map(value => Number(value.toFixed(2))),
      failed: [...this.tiles.values()].filter(tile => tile.failed).map(tile => tile.descriptor.id),
    };
  }
}

async function boot() {
  try {
    const params = new URLSearchParams(location.search);
    const region = params.get('region') || 'times-square-sample';
    if (!/^[a-z0-9-]+$/.test(region)) throw new Error('Invalid region identifier');
    const baseUrl = `./phase2/${region}`;
    const [manifestResponse, buildingsResponse] = await Promise.all([
      fetch(`${baseUrl}/manifest.json`), fetch(`${baseUrl}/buildings.json`),
    ]);
    if (!manifestResponse.ok || !buildingsResponse.ok) throw new Error(`NYC data HTTP ${manifestResponse.status}/${buildingsResponse.status}`);
    const [manifest, buildings] = await Promise.all([manifestResponse.json(), buildingsResponse.json()]);
    if (manifest.schema !== 2 || !Array.isArray(manifest.tiles)) throw new Error('Unsupported NYC manifest schema');
    const explorer = new NycDataExplorer(manifest, buildings, baseUrl);
    window.__NYC_EXPLORER__ = explorer;
    await explorer.loadInitialTiles();
  } catch (error) {
    console.error(error);
    $('load-detail').className = 'error';
    $('load-detail').textContent = `${error.message}\nPhase Zero remains available from the link above.`;
  }
}

boot();
