import * as THREE from 'three';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';
import {
  AlienForm, MissionPhase, MissionState, OmnitrixState, clamp, damp,
  filterIncomingDamage, formatTime, rayAABB, raySphere, resolveCircleAABB, validateGameData,
} from './core.js';
import {
  Effects, animateCharacter, createBeacon, createDNAlien, createPlayerModels,
  createShieldMesh, createWorld,
} from './visuals.js';
import { SynthAudio } from './audio.js';

const DEG = Math.PI / 180;
const $ = id => document.getElementById(id);
const fa = new Intl.NumberFormat('fa-IR', { maximumFractionDigits: 0 });
const v3 = (x = 0, y = 0, z = 0) => new THREE.Vector3(x, y, z);
const storageGet = (key, fallback = null) => { try { return localStorage.getItem(key) ?? fallback; } catch { return fallback; } };
const storageSet = (key, value) => { try { localStorage.setItem(key, value); } catch { /* Embedded/private contexts may deny storage. */ } };

class PhaseZeroPreview {
  constructor(layout, tuning) {
    this.layout = layout;
    this.tuning = tuning;
    this.flow = 'Ready';
    this.keys = new Set();
    this.pressed = new Set();
    this.mouseLeft = false;
    this.mouseRight = false;
    this.primaryPressed = false;
    this.yaw = layout.playerSpawn.yaw;
    this.pitch = 17;
    this.cameraDistance = 6.4;
    this.cameraShake = 0;
    this.fovBoost = 0;
    this.smoothedPivot = v3();
    this.enemies = [];
    this.projectiles = [];
    this.projectileGeometry = new THREE.SphereGeometry(.19, 10, 8);
    this.projectileMaterial = new THREE.MeshBasicMaterial({ color: new THREE.Color('#a8ff4d').multiplyScalar(3) });
    this.projectileHaloMaterial = new THREE.MeshBasicMaterial({ color: '#91ff45', transparent: true, opacity: .22, blending: THREE.AdditiveBlending, depthWrite: false });
    this.audio = new SynthAudio();
    this.clock = new THREE.Clock();
    this.elapsedVisual = 0;
    this.fpsFrames = 0;
    this.fpsTime = 0;
    this.fps = 0;
    this.toastTimer = 0;
    this.hitMarkerTimer = 0;
    this.hitMarkerThrottle = 0;
    this.damageFlash = 0;
    this.hudTimer = 0;
    this.lastPauseTime = -1000;
    this.ignoreMouseUntil = 0;
    this.pointerLockFallback = false;
    this.draggingLook = false;
    this.helpVisible = true;
    this.statsVisible = false;
    this.initRenderer();
    this.world = createWorld(this.scene, layout);
    this.root = this.world.root;
    this.root.add(this.camera);
    this.effects = new Effects(this.root);
    this.player = new THREE.Group();
    this.player.name = 'Player_SharedSpawn'; this.root.add(this.player);
    this.models = createPlayerModels(this.player);
    this.activeModel = this.models.ben;
    this.shield = createShieldMesh();
    this.shield.position.set(0, 1.2, .12); this.player.add(this.shield);
    this.beacon = createBeacon(this.root, layout.beacon);
    this.enemyBarRoot = $('enemy-bars');
    this.bindUI();
    this.bindInput();
    this.resetMissionState();
    this.applyQuality(storageGet('ben10.preview.quality', 'high'));
    this.updateCamera(1, true);
    this.onResize();
    window.addEventListener('resize', () => this.onResize());
    $('start-button').disabled = false;
    $('start-button').textContent = 'شروع مأموریت';
    this.renderer.setAnimationLoop(() => this.frame());
    window.__PHASE_ZERO__ = this;
  }

  initRenderer() {
    this.scene = new THREE.Scene();
    this.camera = new THREE.PerspectiveCamera(60, innerWidth / innerHeight, .08, 1200);
    this.renderer = new THREE.WebGLRenderer({ canvas: $('game-canvas'), antialias: true, powerPreference: 'high-performance' });
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.05;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.info.autoReset = false;
    this.composer = new EffectComposer(this.renderer);
    this.composer.addPass(new RenderPass(this.scene, this.camera));
    this.bloom = new UnrealBloomPass(new THREE.Vector2(innerWidth, innerHeight), .48, .55, .92);
    this.composer.addPass(this.bloom);
    this.composer.addPass(new OutputPass());
    const gl = this.renderer.getContext();
    const extension = gl.getExtension('WEBGL_debug_renderer_info');
    this.gpuName = extension ? gl.getParameter(extension.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
  }

  resetMissionState() {
    this.omnitrix = new OmnitrixState(this.tuning.omnitrix, this.tuning.chromastone.flightDrainPerSecond);
    this.omnitrix.onFormChanged = (form, depleted) => this.onFormChanged(form, depleted);
    this.mission = new MissionState();
    this.mission.onPhaseChanged = phase => this.onMissionPhase(phase);
    this.health = this.tuning.player.maxHealth;
    this.verticalVelocity = 0;
    this.grounded = true;
    this.flying = false;
    this.sprinting = false;
    this.speed = 0;
    this.coyote = .12;
    this.jumpBuffer = 0;
    this.strideDistance = 1.6;
    this.meleeCooldown = 0;
    this.attackTimer = 0;
    this.invulnerability = 0;
    this.beamActive = false;
    this.shieldActive = false;
    this.shieldImpact = 0;
    this.beamFxTimer = 0;
    this.absorbToastCooldown = 0;
    this.formScale = 1;
    this.hurtTimer = 0;
    this.player.position.set(this.layout.playerSpawn.x, this.layout.playerSpawn.y, this.layout.playerSpawn.z);
    this.player.rotation.set(0, this.layout.playerSpawn.yaw * DEG, 0);
    this.models.ben.group.visible = true;
    this.models.chromastone.group.visible = false;
    this.models.ben.group.scale.setScalar(1);
    this.models.chromastone.group.scale.setScalar(1);
    this.activeModel = this.models.ben;
    this.yaw = this.layout.playerSpawn.yaw;
    this.pitch = 17;
    this.smoothedPivot.copy(this.player.position).add(v3(0, 1.5, 0));
    this.beacon.reset();
    this.clearProjectiles();
    this.effects.clear();
    this.spawnEnemies();
    this.flow = 'Ready';
    this.updateHud(true);
  }

  spawnEnemies() {
    for (const enemy of this.enemies) {
      this.root.remove(enemy.group);
      enemy.bar.remove();
    }
    this.enemies.length = 0;
    this.layout.enemySpawns.forEach((spawn, index) => {
      const group = new THREE.Group();
      group.position.set(spawn.x, spawn.y, spawn.z);
      group.rotation.y = Math.atan2(-spawn.x, -spawn.z);
      this.root.add(group);
      const model = createDNAlien(index); group.add(model.group);
      const chargeOrb = new THREE.Mesh(new THREE.SphereGeometry(.16, 10, 8), this.projectileMaterial);
      chargeOrb.position.set(0, 1.56, .58); chargeOrb.visible = false; group.add(chargeOrb);
      const bar = document.createElement('div'); bar.className = 'enemy-bar hidden';
      const fill = document.createElement('div'); bar.appendChild(fill); this.enemyBarRoot.appendChild(bar);
      this.enemies.push({
        index, group, model, chargeOrb, bar, fill,
        spawn: v3(spawn.x, spawn.y, spawn.z), patrolRadius: spawn.patrolRadius,
        patrolPhase: index * 2.17, avoidanceSide: index % 2 === 0 ? 1 : -1,
        health: this.tuning.dnaAlien.maxHealth, alive: true, aggro: false,
        meleeCooldown: .5 + index * .3, spitCooldown: 1.2 + index * .65,
        windup: 0, pendingAttack: null, hurt: 0, deathAge: 0, verticalVelocity: 0,
      });
    });
  }

  bindUI() {
    $('start-button').addEventListener('click', () => this.startMission());
    $('resume-button').addEventListener('click', () => this.resumeMission());
    $('restart-pause-button').addEventListener('click', () => this.restartMission());
    $('retry-button').addEventListener('click', () => this.restartMission());
    $('volume').addEventListener('input', event => this.audio.setVolume(event.target.value));
    $('quality').addEventListener('change', event => {
      storageSet('ben10.preview.quality', event.target.value);
      this.applyQuality(event.target.value);
    });
  }

  bindInput() {
    const canvas = this.renderer.domElement;
    window.addEventListener('keydown', event => {
      if (['Tab', 'Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'F11'].includes(event.code)) event.preventDefault();
      if (!event.repeat) this.pressed.add(event.code);
      this.keys.add(event.code);
      if (event.code === 'F1' && !event.repeat) {
        this.helpVisible = !this.helpVisible; $('help-panel').classList.toggle('hidden', !this.helpVisible);
      }
      if (event.code === 'F3' && !event.repeat) {
        this.statsVisible = !this.statsVisible; $('stats-panel').classList.toggle('hidden', !this.statsVisible);
      }
      if (event.code === 'F11' && !event.repeat) this.toggleFullscreen();
      if (event.code === 'Escape' && !event.repeat) {
        if (this.flow === 'Playing') this.pauseMission();
        else if (this.flow === 'Paused' && performance.now() - this.lastPauseTime > 350) this.resumeMission();
      }
      if (event.code === 'KeyR' && !event.repeat && ['Paused', 'Completed', 'Failed'].includes(this.flow)) this.restartMission();
    });
    window.addEventListener('keyup', event => this.keys.delete(event.code));
    window.addEventListener('blur', () => {
      this.clearInput();
      if (this.flow === 'Playing') this.pauseMission();
    });
    canvas.addEventListener('mousedown', event => {
      if (this.flow !== 'Playing') return;
      if (document.pointerLockElement !== canvas && !this.pointerLockFallback) { this.requestPointerLock(); return; }
      if (document.pointerLockElement !== canvas) this.draggingLook = true;
      if (event.button === 0) { this.mouseLeft = true; this.primaryPressed = true; }
      if (event.button === 2) this.mouseRight = true;
    });
    window.addEventListener('mouseup', event => {
      if (event.button === 0) this.mouseLeft = false;
      if (event.button === 2) this.mouseRight = false;
      if (!this.mouseLeft && !this.mouseRight) this.draggingLook = false;
    });
    canvas.addEventListener('contextmenu', event => event.preventDefault());
    window.addEventListener('mousemove', event => {
      const locked = document.pointerLockElement === canvas;
      if (this.flow !== 'Playing' || (!locked && !(this.pointerLockFallback && this.draggingLook))) return;
      if (performance.now() < this.ignoreMouseUntil || Math.abs(event.movementX) > 250 || Math.abs(event.movementY) > 250) return;
      // Three.js is right-handed while the shared layout uses Unity's +Z forward.
      // Decreasing yaw turns toward the on-screen right in this coordinate mirror.
      this.yaw = (this.yaw - event.movementX * .125) % 360;
      this.pitch = clamp(this.pitch + event.movementY * .105, -32, 66);
    });
    document.addEventListener('pointerlockchange', () => {
      if (document.pointerLockElement === canvas) {
        this.pointerLockFallback = false;
        this.ignoreMouseUntil = performance.now() + 140;
      } else if (this.flow === 'Playing') this.pauseMission(false);
    });
    document.addEventListener('pointerlockerror', () => this.enableDragLook());
  }

  clearInput() {
    this.keys.clear(); this.pressed.clear(); this.mouseLeft = this.mouseRight = this.primaryPressed = false;
    this.draggingLook = false;
  }
  enableDragLook() {
    if (this.flow !== 'Playing') return;
    this.pointerLockFallback = true;
    this.showToast('Pointer Lock در دسترس نیست — برای دوربین ماوس را روی تصویر بکشید', 3);
  }
  requestPointerLock() {
    try {
      const result = this.renderer.domElement.requestPointerLock();
      result?.catch?.(() => this.enableDragLook());
    } catch { this.enableDragLook(); }
  }
  toggleFullscreen() {
    if (document.fullscreenElement) document.exitFullscreen?.();
    else $('game-root').requestFullscreen?.().catch(() => {});
  }

  startMission() {
    if (this.flow !== 'Ready') return;
    this.audio.init();
    this.mission.start(this.tuning.mission.enemyCount, this.tuning.mission.beaconHoldSeconds);
    this.flow = 'Playing';
    $('ready-modal').classList.add('hidden');
    $('pause-modal').classList.add('hidden');
    $('end-modal').classList.add('hidden');
    this.audio.play('ui');
    this.showToast('سیگنال پیدا شد — دستهٔ DNAlienها را از بین ببر', 2.8);
    this.updateCamera(1, true);
    this.requestPointerLock();
  }

  pauseMission(exitLock = true) {
    if (this.flow !== 'Playing') return;
    this.flow = 'Paused'; this.lastPauseTime = performance.now();
    this.stopAbilities(); this.audio.stopActive(); this.clearInput();
    $('pause-modal').classList.remove('hidden');
    if (exitLock && document.pointerLockElement) document.exitPointerLock?.();
  }
  resumeMission() {
    if (this.flow !== 'Paused') return;
    this.audio.init(); this.flow = 'Playing';
    $('pause-modal').classList.add('hidden');
    this.audio.play('ui', .6); this.requestPointerLock();
  }
  restartMission() {
    this.stopAbilities(); this.audio.stopActive(); this.clearInput();
    $('pause-modal').classList.add('hidden'); $('end-modal').classList.add('hidden');
    this.resetMissionState();
    this.startMission();
  }

  onFormChanged(form, depleted) {
    this.stopAbilities();
    this.flying = false; this.verticalVelocity = 0; this.audio.setFlight(false);
    this.models.ben.group.visible = form === AlienForm.Ben;
    this.models.chromastone.group.visible = form === AlienForm.Chromastone;
    this.activeModel = form === AlienForm.Ben ? this.models.ben : this.models.chromastone;
    this.formScale = .08;
    this.invulnerability = .42;
    this.effects.ring(this.player.position, form === AlienForm.Ben ? '#6dff9e' : '#ed88ff', 4.2);
    this.effects.burst(this.player.position.clone().add(v3(0, 1.1, 0)), form === AlienForm.Ben ? '#6dff9e' : '#ed88ff', 24, 6);
    this.audio.play('transform', .8);
    this.showToast(depleted ? 'شارژ Omnitrix تمام شد — بازگشت به بن' : form === AlienForm.Chromastone ? 'CHROMASTONE' : 'BEN TENNYSON', depleted ? 2.2 : 1.3);
  }

  requestTransform(form) {
    const result = this.omnitrix.tryTransform(form);
    if (!result.ok && result.reason) {
      const faReason = result.reason.startsWith('Omnitrix cooldown')
        ? `کول‌داون Omnitrix: ${this.omnitrix.cooldown.toFixed(1)} ثانیه`
        : result.reason === 'Omnitrix is recharging' ? 'Omnitrix در حال شارژ است'
        : result.reason === 'Transformation in progress' ? 'تبدیل در حال انجام است' : result.reason;
      this.showToast(faReason, 1.25);
    }
  }

  onMissionPhase(phase) {
    if (phase === MissionPhase.AbsorbBeacon) {
      this.beacon.setUnlocked(); this.audio.play('absorb', .8);
      this.showToast('سپر Beacon خاموش شد — به Chromastone تبدیل شو و نزدیک آن E را نگه دار', 3.5);
    } else if (phase === MissionPhase.Completed) {
      if (this.flow !== 'Playing') return;
      this.flow = 'Completed'; this.stopAbilities(); this.flying = false; this.audio.stopActive();
      this.beacon.complete(); this.audio.play('complete', .85);
      if (document.pointerLockElement) document.exitPointerLock?.();
      let best = 0;
      try { best = Number(localStorage.getItem('ben10.preview.bestTime')) || 0; } catch {}
      if (!best || this.mission.elapsed < best) {
        best = this.mission.elapsed;
        try { localStorage.setItem('ben10.preview.bestTime', String(best)); } catch {}
      }
      $('end-title').textContent = 'مأموریت کامل شد';
      $('end-body').innerHTML = `Beacon میدان تایمز خاموش شد.<br>زمان: <strong>${formatTime(this.mission.elapsed)}</strong><br>بهترین زمان: ${formatTime(best)}`;
      $('end-modal').classList.remove('hidden');
    } else if (phase === MissionPhase.Failed) {
      if (this.flow !== 'Playing') return;
      this.flow = 'Failed'; this.stopAbilities(); this.flying = false; this.audio.stopActive();
      this.audio.play('fail', .75);
      if (document.pointerLockElement) document.exitPointerLock?.();
      $('end-title').textContent = 'مأموریت ناموفق بود';
      $('end-body').innerHTML = `DNAlienها بن را از پا درآوردند.<br>دشمنان باقی‌مانده: <strong>${fa.format(this.mission.remaining)}</strong><br>با سپر Chromastone پرتابهٔ انرژی را جذب کن.`;
      $('end-modal').classList.remove('hidden');
    }
  }

  frame() {
    const realDt = Math.min(this.clock.getDelta(), .5);
    const rawDt = Math.min(realDt, .05);
    this.elapsedVisual += rawDt;
    const playing = this.flow === 'Playing';
    if (playing) {
      this.updatePlayer(rawDt);
      this.updateEnemies(rawDt);
      this.updateProjectiles(rawDt);
      const distance = this.player.position.distanceTo(this.beacon.group.position);
      this.mission.tick(rawDt, this.keys.has('KeyE'), this.omnitrix.form, distance, this.tuning.mission.beaconRadius);
    } else if (this.flow === 'Ready') {
      animateCharacter(this.activeModel, this.elapsedVisual, 0);
      for (const enemy of this.enemies) animateCharacter(enemy.model, this.elapsedVisual + enemy.index, 0);
    } else if (this.flow === 'Failed') {
      this.player.rotation.z = damp(this.player.rotation.z, 1.35, 4, rawDt);
    }
    if (this.flow !== 'Paused') {
      this.effects.update(rawDt);
      this.beacon.update(this.elapsedVisual, this.mission.absorption);
      this.shield.material.uniforms.time.value = this.elapsedVisual;
    }
    this.updateCamera(rawDt);
    this.updateFeedback(rawDt);
    this.updateHud(false, rawDt);
    this.render(realDt);
    this.pressed.clear(); this.primaryPressed = false;
  }

  updatePlayer(dt) {
    this.meleeCooldown = Math.max(0, this.meleeCooldown - dt);
    this.attackTimer = Math.max(0, this.attackTimer - dt);
    this.invulnerability = Math.max(0, this.invulnerability - dt);
    this.hurtTimer = Math.max(0, this.hurtTimer - dt);
    this.shieldImpact = Math.max(0, this.shieldImpact - dt * 3.5);
    this.absorbToastCooldown -= dt;
    this.beamFxTimer -= dt;
    this.shield.material.uniforms.impact.value = this.shieldImpact;
    this.omnitrix.tick(dt, this.flying);

    if (this.pressed.has('KeyQ') || this.pressed.has('Tab')) this.requestTransform(this.omnitrix.form === AlienForm.Ben ? AlienForm.Chromastone : AlienForm.Ben);
    if (this.pressed.has('Digit1')) this.requestTransform(AlienForm.Ben);
    if (this.pressed.has('Digit2')) this.requestTransform(AlienForm.Chromastone);
    if (this.pressed.has('KeyF') && this.omnitrix.abilitiesUnlocked && this.omnitrix.form === AlienForm.Chromastone) {
      this.flying = !this.flying; this.verticalVelocity = 0; this.audio.play('ui', .6);
      this.showToast(this.flying ? 'پرواز فعال — Space صعود / C فرود / Shift شتاب' : 'پرواز خاموش', 1.4);
    }
    if (this.omnitrix.form !== AlienForm.Chromastone) this.flying = false;
    this.audio.setFlight(this.flying);

    const canAbilities = this.omnitrix.abilitiesUnlocked && this.omnitrix.form === AlienForm.Chromastone;
    const shieldWanted = canAbilities && this.mouseRight;
    this.setShield(shieldWanted && this.omnitrix.consume(this.tuning.chromastone.shieldDrainPerSecond * dt));
    const beamWanted = canAbilities && !this.shieldActive && this.mouseLeft;
    if (beamWanted && this.omnitrix.consume(this.tuning.chromastone.beamDrainPerSecond * dt)) this.fireBeam(dt);
    else this.stopBeam();
    if (this.omnitrix.form === AlienForm.Ben && this.omnitrix.lock <= 0 && this.primaryPressed && this.meleeCooldown <= 0) this.melee();

    let x = 0, z = 0;
    if (this.keys.has('KeyA') || this.keys.has('ArrowLeft')) x -= 1;
    if (this.keys.has('KeyD') || this.keys.has('ArrowRight')) x += 1;
    if (this.keys.has('KeyW') || this.keys.has('ArrowUp')) z += 1;
    if (this.keys.has('KeyS') || this.keys.has('ArrowDown')) z -= 1;
    const length = Math.hypot(x, z); if (length > 1) { x /= length; z /= length; }
    const yawRad = this.yaw * DEG;
    const direction = v3(-Math.cos(yawRad) * x + Math.sin(yawRad) * z, 0, Math.sin(yawRad) * x + Math.cos(yawRad) * z);
    const shift = this.keys.has('ShiftLeft') || this.keys.has('ShiftRight');
    this.sprinting = shift && direction.lengthSq() > .01;
    let moveSpeed = this.omnitrix.form === AlienForm.Chromastone ? this.tuning.player.alienMoveSpeed : this.tuning.player.benMoveSpeed;
    if (this.flying) moveSpeed = shift ? this.tuning.player.flightBoostSpeed : this.tuning.player.flightSpeed;
    else if (this.sprinting && this.omnitrix.form === AlienForm.Ben) moveSpeed = this.tuning.player.benSprintSpeed;
    if (this.shieldActive) moveSpeed *= .55; else if (this.beamActive) moveSpeed *= .7;

    if (this.grounded) this.coyote = .12; else this.coyote = Math.max(0, this.coyote - dt);
    if (this.pressed.has('Space')) this.jumpBuffer = .12; else this.jumpBuffer = Math.max(0, this.jumpBuffer - dt);
    if (this.flying) {
      let up = 0;
      if (this.keys.has('Space')) up += 1;
      if (this.keys.has('ControlLeft') || this.keys.has('ControlRight') || this.keys.has('KeyC')) up -= 1;
      this.verticalVelocity = up * this.tuning.player.flightVerticalSpeed;
    } else {
      if (this.grounded && this.verticalVelocity < 0) this.verticalVelocity = -2;
      if (this.jumpBuffer > 0 && this.coyote > 0 && !this.shieldActive) {
        this.verticalVelocity = this.tuning.player.jumpSpeed; this.jumpBuffer = this.coyote = 0; this.grounded = false;
      }
      this.verticalVelocity = Math.max(-45, this.verticalVelocity - this.tuning.player.gravity * dt);
    }

    if (this.beamActive || this.shieldActive) {
      this.player.rotation.y = this.dampAngle(this.player.rotation.y, yawRad, 16, dt);
    } else if (direction.lengthSq() > .01) {
      this.player.rotation.y = this.dampAngle(this.player.rotation.y, Math.atan2(direction.x, direction.z), 13, dt);
    }
    const previous = this.player.position.clone();
    const next = previous.clone().addScaledVector(direction, moveSpeed * dt);
    next.y += this.verticalVelocity * dt;
    const bound = this.tuning.mission.boundaryHalfSize;
    next.x = clamp(next.x, -bound, bound); next.z = clamp(next.z, -bound, bound);
    next.y = Math.min(next.y, this.tuning.player.maxFlightHeight);
    if (next.y === this.tuning.player.maxFlightHeight && this.verticalVelocity > 0) this.verticalVelocity = 0;

    const actorHeight = this.omnitrix.form === AlienForm.Chromastone ? 2.35 : 1.85;
    // Resolve a crossed roof/ground surface before side walls, otherwise a falling
    // capsule would be pushed sideways out of the roof it is about to land on.
    const landing = this.findLanding(previous, next);
    const landed = this.verticalVelocity <= 0 && landing !== null && next.y <= landing;
    if (landed) {
      next.y = landing; this.verticalVelocity = this.flying ? 0 : -2; this.grounded = !this.flying;
      if (this.flying && (this.keys.has('ControlLeft') || this.keys.has('KeyC'))) this.flying = false;
    } else this.grounded = false;
    this.resolveArchitecture(next, .36, actorHeight);
    this.player.position.copy(next);
    this.player.rotation.z = damp(this.player.rotation.z, 0, 10, dt);

    const actualSpeed = Math.hypot(next.x - previous.x, next.z - previous.z) / Math.max(dt, .0001);
    this.speed = actualSpeed;
    this.fovBoost = this.flying ? (this.sprinting ? 12 : 6) : this.sprinting ? 5 : 0;
    if (this.grounded && actualSpeed > 1) {
      this.strideDistance += actualSpeed * dt;
      if (this.strideDistance >= 2.25) { this.strideDistance = 0; this.audio.play('step', .16); }
    } else this.strideDistance = 1.6;
    this.formScale = damp(this.formScale, 1, 13, dt);
    this.activeModel.group.scale.setScalar(this.formScale);
    animateCharacter(this.activeModel, this.elapsedVisual, actualSpeed, {
      flying: this.flying, attacking: this.beamActive || this.attackTimer > 0,
      shield: this.shieldActive, hurt: this.hurtTimer > 0,
    });
  }

  dampAngle(current, target, speed, dt) {
    let delta = (target - current + Math.PI) % (Math.PI * 2) - Math.PI;
    if (delta < -Math.PI) delta += Math.PI * 2;
    return current + delta * (1 - Math.exp(-speed * dt));
  }

  resolveArchitecture(position, radius, height) {
    for (let pass = 0; pass < 2; pass++) for (const box of this.world.obstacles) {
      if (position.y >= box.maxY - .075 || position.y + height <= box.minY) continue;
      if (!box.yaw) {
        const result = resolveCircleAABB(position.x, position.z, radius, box);
        position.x = result.x; position.z = result.z;
      } else {
        const c = Math.cos(box.yaw), s = Math.sin(box.yaw);
        const dx = position.x - box.x, dz = position.z - box.z;
        const lx = c * dx - s * dz, lz = s * dx + c * dz;
        const localBox = { minX: -box.width / 2, maxX: box.width / 2, minZ: -box.depth / 2, maxZ: box.depth / 2 };
        const result = resolveCircleAABB(lx, lz, radius, localBox);
        position.x = box.x + c * result.x + s * result.z;
        position.z = box.z - s * result.x + c * result.z;
      }
    }
  }

  findLanding(previous, next) {
    let landing = this.world.groundHeight(next.x, next.z, 0);
    if (next.y > landing + .15 && this.verticalVelocity < 0) {
      // Do not snap down from a jump; only surfaces crossed this frame can catch the actor.
      if (previous.y > landing + .2 && next.y > landing) return null;
    }
    for (const box of this.world.obstacles) {
      let inside;
      if (!box.yaw) inside = next.x > box.minX && next.x < box.maxX && next.z > box.minZ && next.z < box.maxZ;
      else {
        const c = Math.cos(box.yaw), s = Math.sin(box.yaw), dx = next.x - box.x, dz = next.z - box.z;
        const lx = c * dx - s * dz, lz = s * dx + c * dz;
        inside = Math.abs(lx) < box.width / 2 && Math.abs(lz) < box.depth / 2;
      }
      if (inside && previous.y >= box.maxY - .12 && next.y <= box.maxY) landing = Math.max(landing, box.maxY);
    }
    return landing;
  }

  cameraBasis() {
    const yaw = this.yaw * DEG, pitch = this.pitch * DEG;
    const cp = Math.cos(pitch);
    return {
      forward: v3(Math.sin(yaw) * cp, -Math.sin(pitch), Math.cos(yaw) * cp),
      right: v3(-Math.cos(yaw), 0, Math.sin(yaw)),
    };
  }

  updateCamera(dt, snap = false) {
    if (this.flow === 'Ready') {
      const t = this.elapsedVisual * .045;
      this.camera.position.set(23 + Math.sin(t) * 7, 13.5 + Math.sin(t * 1.7) * 1.5, 29 + Math.cos(t) * 5);
      this.lookAtLocal(v3(1, 6.5, -5));
      this.camera.fov = damp(this.camera.fov, 58, 4, dt); this.camera.updateProjectionMatrix();
      return;
    }
    const pivot = this.player.position.clone().add(v3(0, this.omnitrix.form === AlienForm.Chromastone ? 1.72 : 1.5, 0));
    if (snap) this.smoothedPivot.copy(pivot); else this.smoothedPivot.lerp(pivot, 1 - Math.exp(-dt * 18));
    const { forward, right } = this.cameraBasis();
    const shoulder = this.smoothedPivot.clone().addScaledVector(right, .52);
    const back = forward.clone().negate();
    const obstruction = this.raycastStatic(shoulder, back, this.cameraDistance, .22);
    const distance = obstruction === null ? this.cameraDistance : Math.max(.35, obstruction - .12);
    this.cameraShake = Math.max(0, this.cameraShake - dt * 1.8);
    const clock = this.elapsedVisual * 43;
    const shakeOffset = v3(Math.sin(clock * 1.3), Math.cos(clock * 1.7), 0).multiplyScalar(this.cameraShake);
    shakeOffset.applyAxisAngle(v3(0, 1, 0), this.yaw * DEG);
    this.camera.position.copy(shoulder).addScaledVector(back, distance).add(shakeOffset);
    this.camera.position.y = Math.max(this.camera.position.y, this.world.groundHeight(this.camera.position.x, this.camera.position.z, 0) + .28);
    this.lookAtLocal(this.camera.position.clone().add(forward));
    this.camera.fov = damp(this.camera.fov, 60 + this.fovBoost, 7, dt);
    this.camera.updateProjectionMatrix();
  }

  lookAtLocal(target) {
    // Object3D.lookAt takes world-space coordinates; the gameplay camera lives
    // inside the rotated city root, so construct its local quaternion directly.
    const matrix = new THREE.Matrix4().lookAt(this.camera.position, target, v3(0, 1, 0));
    this.camera.quaternion.setFromRotationMatrix(matrix);
  }

  cameraRay(maxDistance) {
    const origin = this.camera.position.clone();
    const direction = this.cameraBasis().forward;
    const staticDistance = this.raycastStatic(origin, direction, maxDistance);
    const enemyHit = this.raycastEnemies(origin, direction, maxDistance);
    if (enemyHit && (staticDistance === null || enemyHit.distance < staticDistance)) return { point: enemyHit.point, enemy: enemyHit.enemy, distance: enemyHit.distance };
    return { point: origin.clone().addScaledVector(direction, staticDistance ?? maxDistance), enemy: null, distance: staticDistance ?? maxDistance };
  }

  fireBeam(dt) {
    if (!this.beamActive) { this.beamActive = true; this.audio.setBeam(true); }
    const range = this.tuning.chromastone.beamRange;
    const aim = this.cameraRay(range + this.cameraDistance + 2);
    const forward = v3(Math.sin(this.player.rotation.y), 0, Math.cos(this.player.rotation.y));
    const right = v3(-forward.z, 0, forward.x);
    const origin = this.player.position.clone().add(v3(0, 1.48, 0)).addScaledVector(right, .35).addScaledVector(forward, .42);
    const direction = aim.point.clone().sub(origin).normalize();
    const staticDistance = this.raycastStatic(origin, direction, range);
    const enemyHit = this.raycastEnemies(origin, direction, range);
    let end = origin.clone().addScaledVector(direction, staticDistance ?? range);
    if (enemyHit && (staticDistance === null || enemyHit.distance < staticDistance)) {
      end = enemyHit.point;
      this.damageEnemy(enemyHit.enemy, this.tuning.chromastone.beamDps * dt, end, true);
      if (this.hitMarkerThrottle <= 0) { this.hitMarkerTimer = .12; this.hitMarkerThrottle = .12; }
    }
    this.effects.setBeam(origin, end, true, .145 + Math.sin(this.elapsedVisual * 45) * .018);
    if (this.beamFxTimer <= 0) {
      this.effects.burst(end, enemyHit ? '#adff91' : '#f19aff', 3, 2.2);
      this.beamFxTimer = .075;
    }
  }

  stopBeam() {
    if (this.beamActive) { this.beamActive = false; this.audio.setBeam(false); }
    this.effects.setBeam(v3(), v3(), false);
  }
  setShield(active) {
    this.shieldActive = Boolean(active && this.omnitrix.form === AlienForm.Chromastone);
    this.shield.visible = this.shieldActive;
  }
  stopAbilities() { this.stopBeam(); this.setShield(false); }

  melee() {
    this.meleeCooldown = this.tuning.player.meleeCooldown;
    this.attackTimer = .32;
    this.audio.play('melee', .65);
    const forward = v3(Math.sin(this.player.rotation.y), 0, Math.cos(this.player.rotation.y));
    let connected = false;
    for (const enemy of this.enemies) {
      if (!enemy.alive) continue;
      const offset = enemy.group.position.clone().sub(this.player.position); offset.y = 0;
      if (offset.length() > this.tuning.player.meleeRange || forward.dot(offset.normalize()) < .05) continue;
      const from = this.player.position.clone().add(v3(0, 1.1, 0));
      const to = enemy.group.position.clone().add(v3(0, 1.1, 0));
      if (!this.hasLineOfSight(from, to)) continue;
      this.damageEnemy(enemy, this.tuning.player.meleeDamage, to, false);
      this.effects.burst(to, '#67ffab', 10, 4);
      connected = true;
    }
    if (connected) { this.audio.play('hit', .55); this.cameraShake = Math.min(.35, this.cameraShake + .1); this.hitMarkerTimer = .15; }
  }

  damageEnemy(enemy, amount, point) {
    if (!enemy.alive || amount <= 0) return;
    enemy.health = Math.max(0, enemy.health - amount); enemy.aggro = true; enemy.hurt = .14;
    if (enemy.health > 0) return;
    enemy.alive = false; enemy.pendingAttack = null; enemy.chargeOrb.visible = false; enemy.bar.classList.add('hidden');
    this.effects.burst(point || enemy.group.position.clone().add(v3(0, 1.3, 0)), '#b2ff54', 26, 6);
    this.effects.ring(enemy.group.position, '#aaff55', 2.5);
    this.audio.play('hit', .7);
    this.mission.enemyDefeated();
  }

  damagePlayer(rawAmount, energy, point) {
    if (this.flow !== 'Playing' || this.health <= 0 || this.invulnerability > 0) return;
    const filtered = filterIncomingDamage(rawAmount, this.shieldActive, energy, this.tuning.chromastone);
    if (filtered.restored > 0) {
      this.omnitrix.restore(filtered.restored); this.shieldImpact = 1;
      this.effects.burst(point || this.player.position.clone().add(v3(0, 1.1, 0)), '#62ffad', 12, 4);
      this.audio.play('absorb', .5);
      if (this.absorbToastCooldown <= 0) {
        this.showToast(`جذب انرژی  +${fa.format(filtered.restored)} شارژ`, 1.1);
        this.absorbToastCooldown = .65;
      }
    }
    if (filtered.damage > 0) {
      this.health = Math.max(0, this.health - filtered.damage);
      this.hurtTimer = .18; this.damageFlash = .7;
      this.cameraShake = Math.min(.35, this.cameraShake + clamp(filtered.damage * .012, .04, .16));
      this.audio.play('hit', .4);
    }
    if (this.health <= 0) this.mission.fail();
  }

  updateEnemies(dt) {
    const tuning = this.tuning.dnaAlien;
    for (const enemy of this.enemies) {
      if (!enemy.alive) {
        enemy.deathAge += dt;
        enemy.group.rotation.z = damp(enemy.group.rotation.z, 1.45, 5, dt);
        if (enemy.deathAge > 1.3) enemy.group.position.y -= dt * .45;
        if (enemy.deathAge > 2.8) enemy.group.visible = false;
        continue;
      }
      enemy.meleeCooldown = Math.max(0, enemy.meleeCooldown - dt);
      enemy.spitCooldown = Math.max(0, enemy.spitCooldown - dt);
      enemy.hurt = Math.max(0, enemy.hurt - dt);
      const offset = this.player.position.clone().sub(enemy.group.position);
      const verticalDistance = Math.abs(offset.y); offset.y = 0;
      const planarDistance = offset.length();
      const fullDistance = this.player.position.clone().add(v3(0, 1, 0)).distanceTo(enemy.group.position.clone().add(v3(0, 1.45, 0)));
      if (!enemy.aggro && planarDistance <= tuning.aggroRange && verticalDistance < 24) enemy.aggro = true;
      let move = v3();
      if (enemy.pendingAttack) {
        enemy.windup -= dt;
        if (enemy.pendingAttack === 'Spit') {
          const t = 1 - clamp(enemy.windup / tuning.attackWindup, 0, 1);
          enemy.chargeOrb.scale.setScalar(.5 + t * 1.4);
        }
        if (enemy.windup <= 0) this.executeEnemyAttack(enemy);
      } else if (enemy.aggro) {
        if (planarDistance <= tuning.meleeRange && verticalDistance < 2.1 && enemy.meleeCooldown <= 0) this.beginEnemyAttack(enemy, 'Melee');
        else if (fullDistance <= tuning.spitRange && planarDistance > 4.5 && enemy.spitCooldown <= 0 && this.enemyHasLOS(enemy)) this.beginEnemyAttack(enemy, 'Spit');
        else if (planarDistance > tuning.meleeRange * .8 && planarDistance > .01) move.copy(offset).divideScalar(planarDistance);
      } else {
        enemy.patrolPhase += dt * .45;
        const target = enemy.spawn.clone().add(v3(Math.sin(enemy.patrolPhase), 0, Math.cos(enemy.patrolPhase)).multiplyScalar(enemy.patrolRadius));
        const patrolOffset = target.sub(enemy.group.position); patrolOffset.y = 0;
        if (patrolOffset.length() > .35) move.copy(patrolOffset.normalize()).multiplyScalar(.35);
      }
      for (const other of this.enemies) {
        if (other === enemy || !other.alive) continue;
        const away = enemy.group.position.clone().sub(other.group.position); away.y = 0;
        const distance = away.length();
        if (distance > .01 && distance < 1.6) move.addScaledVector(away.divideScalar(distance), (1 - distance / 1.6) * .9);
      }
      if (move.lengthSq() > 1) move.normalize();
      if (move.lengthSq() > .01) {
        move.normalize();
        const probe = enemy.group.position.clone().addScaledVector(move, 1.25);
        const blocked = this.world.obstacles.some(box => !box.yaw && box.maxY > 1 && probe.x > box.minX - .4 && probe.x < box.maxX + .4 && probe.z > box.minZ - .4 && probe.z < box.maxZ + .4);
        if (blocked) move.applyAxisAngle(v3(0, 1, 0), enemy.avoidanceSide * 1.18);
      }
      if (enemy.aggro && planarDistance > .05) enemy.group.rotation.y = this.dampAngle(enemy.group.rotation.y, Math.atan2(offset.x, offset.z), 10, dt);
      else if (move.lengthSq() > .02) enemy.group.rotation.y = this.dampAngle(enemy.group.rotation.y, Math.atan2(move.x, move.z), 6, dt);
      const next = enemy.group.position.clone().addScaledVector(move, tuning.moveSpeed * (enemy.aggro ? 1 : .45) * dt);
      this.resolveArchitecture(next, .38, 1.9);
      next.y = this.world.groundHeight(next.x, next.z, 0);
      enemy.group.position.copy(next);
      animateCharacter(enemy.model, this.elapsedVisual + enemy.index * .7, move.length() * tuning.moveSpeed * (enemy.aggro ? 1 : .45), {
        attacking: Boolean(enemy.pendingAttack), hurt: enemy.hurt > 0,
      });
    }
  }

  beginEnemyAttack(enemy, kind) {
    enemy.pendingAttack = kind; enemy.windup = this.tuning.dnaAlien.attackWindup;
    enemy.chargeOrb.visible = kind === 'Spit'; enemy.chargeOrb.scale.setScalar(.5);
  }
  executeEnemyAttack(enemy) {
    const kind = enemy.pendingAttack; enemy.pendingAttack = null; enemy.chargeOrb.visible = false;
    if (!enemy.alive || this.health <= 0) return;
    const tuning = this.tuning.dnaAlien;
    if (kind === 'Melee') {
      enemy.meleeCooldown = tuning.meleeCooldown;
      const planar = this.player.position.clone().sub(enemy.group.position); planar.y = 0;
      if (planar.length() <= tuning.meleeRange + .45 && Math.abs(this.player.position.y - enemy.group.position.y) < 2.2) {
        this.damagePlayer(tuning.meleeDamage, false, this.player.position.clone().add(v3(0, 1, 0)));
      }
    } else {
      enemy.spitCooldown = tuning.spitCooldown;
      if (!this.enemyHasLOS(enemy)) return;
      const origin = enemy.group.position.clone().add(v3(0, 1.56, 0)).add(v3(Math.sin(enemy.group.rotation.y), 0, Math.cos(enemy.group.rotation.y)).multiplyScalar(.55));
      const target = this.player.position.clone().add(v3(0, 1.05, 0));
      this.spawnProjectile(origin, target.sub(origin).normalize(), tuning.spitSpeed, tuning.spitDamage);
      this.audio.play('spit', .45);
    }
  }
  enemyHasLOS(enemy) {
    const origin = enemy.group.position.clone().add(v3(0, 1.5, 0));
    return this.hasLineOfSight(origin, this.player.position.clone().add(v3(0, 1.05, 0)));
  }

  spawnProjectile(origin, direction, speed, damage) {
    const group = new THREE.Group(); group.position.copy(origin);
    const core = new THREE.Mesh(this.projectileGeometry, this.projectileMaterial);
    const halo = new THREE.Mesh(this.projectileGeometry, this.projectileHaloMaterial); halo.scale.setScalar(2.4);
    group.add(core, halo); this.root.add(group);
    this.projectiles.push({ group, velocity: direction.clone().multiplyScalar(speed), damage, life: 3.5 });
  }
  updateProjectiles(dt) {
    for (let i = this.projectiles.length - 1; i >= 0; i--) {
      const projectile = this.projectiles[i]; projectile.life -= dt;
      const start = projectile.group.position.clone();
      const delta = projectile.velocity.clone().multiplyScalar(dt), distance = delta.length();
      const direction = delta.clone().divideScalar(Math.max(distance, .0001));
      const wall = this.raycastStatic(start, direction, distance + .12);
      const playerCentre = this.player.position.clone().add(v3(0, this.omnitrix.form === AlienForm.Chromastone ? 1.2 : 1.05, 0));
      const playerHit = raySphere(start, direction, playerCentre, this.omnitrix.form === AlienForm.Chromastone ? .85 : .62, distance + .12);
      if (playerHit !== null && (wall === null || playerHit <= wall)) {
        const point = start.clone().addScaledVector(direction, playerHit);
        this.damagePlayer(projectile.damage, true, point);
        this.effects.burst(point, this.shieldActive ? '#64ffae' : '#b4ff55', 10, 4);
        projectile.life = 0;
      } else if (wall !== null) {
        const point = start.clone().addScaledVector(direction, wall);
        this.effects.burst(point, '#aaff55', 7, 2.8); projectile.life = 0;
      } else {
        projectile.group.position.add(delta);
        projectile.group.rotation.x += dt * 8;
      }
      if (projectile.life <= 0) { this.root.remove(projectile.group); this.projectiles.splice(i, 1); }
    }
  }
  clearProjectiles() {
    for (const projectile of this.projectiles) this.root.remove(projectile.group);
    this.projectiles.length = 0;
  }

  raycastStatic(origin, direction, maxDistance, padding = 0) {
    let nearest = null;
    for (const box of this.world.obstacles) {
      if (box.maxY + padding < origin.y && direction.y <= 0) {
        // A downward ray can still hit the roof; only skip when the whole ray stays above it.
        if (origin.y + direction.y * maxDistance > box.maxY + padding) continue;
      }
      let localOrigin = origin, localDirection = direction, bounds;
      if (!box.yaw) {
        bounds = { minX: box.minX - padding, maxX: box.maxX + padding, minY: box.minY - padding, maxY: box.maxY + padding, minZ: box.minZ - padding, maxZ: box.maxZ + padding };
      } else {
        const c = Math.cos(box.yaw), s = Math.sin(box.yaw);
        const dx = origin.x - box.x, dz = origin.z - box.z;
        localOrigin = { x: c * dx - s * dz, y: origin.y, z: s * dx + c * dz };
        localDirection = { x: c * direction.x - s * direction.z, y: direction.y, z: s * direction.x + c * direction.z };
        bounds = { minX: -box.width / 2 - padding, maxX: box.width / 2 + padding, minY: box.minY - padding, maxY: box.maxY + padding, minZ: -box.depth / 2 - padding, maxZ: box.depth / 2 + padding };
      }
      const hit = rayAABB(localOrigin, localDirection, bounds, maxDistance);
      if (hit !== null && (nearest === null || hit < nearest)) nearest = hit;
    }
    if (direction.y < -1e-6) {
      const ground = (0 - origin.y) / direction.y;
      if (ground >= 0 && ground <= maxDistance && (nearest === null || ground < nearest)) nearest = ground;
    }
    return nearest;
  }
  raycastEnemies(origin, direction, maxDistance) {
    let best = null;
    for (const enemy of this.enemies) {
      if (!enemy.alive) continue;
      const body = enemy.group.position.clone().add(v3(0, 1.05, 0));
      const head = enemy.group.position.clone().add(v3(0, 1.63, .08));
      const bodyHit = raySphere(origin, direction, body, .68, maxDistance);
      const headHit = raySphere(origin, direction, head, .4, maxDistance);
      const distance = bodyHit === null ? headHit : headHit === null ? bodyHit : Math.min(bodyHit, headHit);
      if (distance !== null && (!best || distance < best.distance)) best = { enemy, distance, point: origin.clone().addScaledVector(direction, distance) };
    }
    return best;
  }
  hasLineOfSight(from, to) {
    const delta = to.clone().sub(from), distance = delta.length();
    if (distance < .1) return true;
    return this.raycastStatic(from, delta.divideScalar(distance), Math.max(0, distance - .15)) === null;
  }

  showToast(text, duration = 1.5) {
    $('toast').textContent = text; $('toast').style.opacity = '1'; this.toastTimer = duration;
  }
  updateFeedback(dt) {
    if (this.flow !== 'Paused') {
      this.toastTimer = Math.max(0, this.toastTimer - dt);
      this.hitMarkerTimer = Math.max(0, this.hitMarkerTimer - dt);
      this.hitMarkerThrottle = Math.max(0, this.hitMarkerThrottle - dt);
      this.damageFlash = Math.max(0, this.damageFlash - dt * 2.2);
    }
    $('toast').style.opacity = this.toastTimer > 0 ? '1' : '0';
    $('hit-marker').style.opacity = String(clamp(this.hitMarkerTimer * 9, 0, 1));
    $('damage-flash').style.opacity = String(this.damageFlash);
  }

  updateHud(force = false, dt = 0) {
    const health01 = clamp(this.health / this.tuning.player.maxHealth, 0, 1);
    $('health-fill').style.width = `${health01 * 100}%`;
    $('health-fill').style.background = health01 < .3 ? 'linear-gradient(90deg,#d42e3e,#ff7d6e)' : '';
    $('charge-fill').style.width = `${this.omnitrix.charge01 * 100}%`;
    this.hudTimer -= dt;
    if (!force && this.hudTimer > 0) { this.updateWorldMarkers(); return; }
    this.hudTimer = .08;
    $('health-value').textContent = `${fa.format(Math.ceil(this.health))} / ${fa.format(this.tuning.player.maxHealth)}`;
    $('charge-value').textContent = `${fa.format(this.omnitrix.charge01 * 100)}٪`;
    const alien = this.omnitrix.form === AlienForm.Chromastone;
    $('form-name').textContent = alien ? 'CHROMASTONE' : 'BEN TENNYSON';
    $('form-name').style.color = alien ? 'var(--pink)' : 'var(--green)';
    $('transform-status').textContent = this.omnitrix.cooldown > 0
      ? `COOLDOWN ${this.omnitrix.cooldown.toFixed(1)}s  •  [1] BEN  [2] CHROMASTONE`
      : alien ? `Q / TAB REVERT  •  ${this.flying ? 'FLIGHT ACTIVE' : 'F TO FLY'}` : '[1] BEN   [2 / Q] CHROMASTONE';
    $('ability-panel').innerHTML = alien
      ? `<b>CHROMASTONE // CRYSTAL CONDUIT</b><br>LMB &nbsp; Energy beam — ${this.tuning.chromastone.beamDps} DPS<br>RMB &nbsp; Absorption shield &nbsp; F &nbsp; ${this.flying ? 'Land / stop flight' : 'Flight'}<br><span style="color:#89a9b8">${this.omnitrix.lock > 0 ? 'TRANSFORMING…' : this.beamActive ? 'BEAM ACTIVE' : this.shieldActive ? 'ABSORBING INCOMING ENERGY' : 'CRYSTAL MATRIX STABLE'}</span>`
      : `<b>BEN TENNYSON // ULTIMATRIX</b><br>LMB &nbsp; Melee combo — ${this.tuning.player.meleeDamage} damage<br>Q / TAB / 2 &nbsp; Transform into Chromastone<br><span style="color:#89a9b8">RECHARGING ${Math.round(this.tuning.omnitrix.benRechargePerSecond)} CHARGE / SEC</span>`;
    const objective = {
      [MissionPhase.NotStarted]: 'سیگنال میدان تایمز — آماده',
      [MissionPhase.EliminateSquad]: `خنثی‌سازی DNAlienها — ${fa.format(this.mission.remaining)} باقی‌مانده`,
      [MissionPhase.AbsorbBeacon]: 'به Chromastone تبدیل شو و انرژی Beacon را جذب کن',
      [MissionPhase.Completed]: `مأموریت کامل — ${formatTime(this.mission.elapsed)}`,
      [MissionPhase.Failed]: 'مأموریت ناموفق — برای تلاش دوباره R را بزن',
    }[this.mission.phase];
    $('objective-text').textContent = objective;
    this.updatePrompt();
    this.updateWorldMarkers();
    if (this.statsVisible) this.updateStats();
  }

  updatePrompt() {
    const prompt = $('prompt'), meter = $('absorb-meter');
    let text = '';
    if (this.flow === 'Playing' && this.mission.phase === MissionPhase.AbsorbBeacon) {
      const distance = Math.hypot(this.player.position.x - this.beacon.group.position.x, this.player.position.z - this.beacon.group.position.z);
      if (distance > this.tuning.mission.beaconRadius) text = `به Beacon نزدیک شو — ${fa.format(distance)} متر`;
      else if (this.omnitrix.form !== AlienForm.Chromastone) text = '[Q] به Chromastone تبدیل شو';
      else text = '[E] نگه دار — جذب انرژی Beacon';
    } else if (this.flow === 'Playing' && this.omnitrix.form === AlienForm.Ben && this.mission.phase === MissionPhase.EliminateSquad) {
      const close = this.enemies.some(enemy => enemy.alive && enemy.group.position.distanceTo(this.player.position) < this.tuning.player.meleeRange + .5);
      if (close) text = '[LMB] مشت — یا [Q] برای تبدیل به Chromastone';
    }
    prompt.textContent = text; prompt.classList.toggle('hidden', !text);
    meter.classList.toggle('hidden', this.mission.phase !== MissionPhase.AbsorbBeacon || this.mission.absorption <= 0);
    $('absorb-fill').style.width = `${this.mission.absorption * 100}%`;
  }

  projectLocal(local, height = 0) {
    const world = local.clone(); world.y += height; this.root.localToWorld(world);
    const cameraSpace = world.clone().applyMatrix4(this.camera.matrixWorldInverse);
    const projected = world.project(this.camera);
    return { x: (projected.x * .5 + .5) * innerWidth, y: (-projected.y * .5 + .5) * innerHeight, visible: cameraSpace.z < 0 && projected.z <= 1 && Math.abs(projected.x) < 1.05 && Math.abs(projected.y) < 1.05, behind: cameraSpace.z >= 0 };
  }

  updateWorldMarkers() {
    if (!this.camera) return;
    this.camera.updateMatrixWorld();
    const width = innerWidth, height = innerHeight;
    for (const enemy of this.enemies) {
      if (!enemy.alive || this.flow === 'Ready') { enemy.bar.classList.add('hidden'); continue; }
      const point = this.projectLocal(enemy.group.position, 2.25);
      const distance = enemy.group.position.distanceTo(this.player.position);
      if (!point.visible || distance > 65) { enemy.bar.classList.add('hidden'); continue; }
      enemy.bar.classList.remove('hidden');
      enemy.bar.style.left = `${point.x}px`; enemy.bar.style.top = `${point.y}px`;
      enemy.fill.style.width = `${enemy.health / this.tuning.dnaAlien.maxHealth * 100}%`;
    }
    const marker = $('beacon-marker');
    if (this.flow === 'Ready' || this.mission.phase === MissionPhase.Completed || this.mission.phase === MissionPhase.Failed) { marker.classList.add('hidden'); return; }
    marker.classList.remove('hidden');
    const point = this.projectLocal(this.beacon.group.position, 3.8);
    let x = point.x, y = point.y;
    if (point.behind) { x = width - x; y = height - 90; }
    x = clamp(x, 65, width - 65); y = clamp(y, 110, height - 150);
    marker.style.left = `${x}px`; marker.style.top = `${y}px`;
    const distance = this.player.position.distanceTo(this.beacon.group.position);
    marker.querySelector('b').textContent = `${this.mission.phase === MissionPhase.AbsorbBeacon ? 'ABSORB' : 'BEACON'}  ${Math.round(distance)}m`;
    marker.querySelector('span').style.background = this.mission.phase === MissionPhase.AbsorbBeacon ? 'var(--green)' : 'var(--pink)';
  }

  updateStats() {
    const info = this.renderer.info.render;
    const p = this.player.position;
    $('stats-panel').textContent = [
      'PHASE ZERO // SHARED-DATA PREVIEW',
      `FPS              ${this.fps.toFixed(0)}`,
      `Frame budget     ${this.fps ? (1000 / this.fps).toFixed(1) : '--'} ms`,
      `Draw calls       ${info.calls}`,
      `Triangles        ${info.triangles.toLocaleString()}`,
      `Quality / DPR    ${this.quality} / ${this.renderer.getPixelRatio().toFixed(2)}`,
      `City / signs     ${this.world.stats.buildings} / ${this.world.stats.signs}`,
      `Seed / rotation  ${this.layout.seed} / ${this.layout.rotationDegrees} deg`,
      `Local XYZ        ${p.x.toFixed(1)}, ${p.y.toFixed(1)}, ${p.z.toFixed(1)}`,
      `Projectiles/VFX  ${this.projectiles.length} / ${this.effects.items.length}`,
      `GPU              ${String(this.gpuName).slice(0, 42)}`,
      '',
      'Secondary WebGL aid — validate shipping build in Unity.',
    ].join('\n');
  }

  applyQuality(quality) {
    this.quality = ['low', 'medium', 'high'].includes(quality) ? quality : 'high';
    $('quality').value = this.quality;
    const dpr = this.quality === 'low' ? .75 : this.quality === 'medium' ? 1 : Math.min(devicePixelRatio || 1, 1.5);
    this.renderer.setPixelRatio(dpr); this.composer.setPixelRatio(dpr);
    this.renderer.shadowMap.enabled = this.quality !== 'low';
    this.bloom.strength = this.quality === 'high' ? .48 : .28;
    this.onResize();
  }
  onResize() {
    if (!this.renderer) return;
    const width = innerWidth, height = innerHeight;
    this.camera.aspect = width / height; this.camera.updateProjectionMatrix();
    this.renderer.setSize(width, height, false); this.composer.setSize(width, height);
  }
  render(dt) {
    this.fpsFrames++; this.fpsTime += dt;
    if (this.fpsTime >= .5) { this.fps = this.fpsFrames / this.fpsTime; this.fpsFrames = 0; this.fpsTime = 0; if (this.statsVisible) this.updateStats(); }
    this.renderer.info.reset();
    if (this.quality === 'low') this.renderer.render(this.scene, this.camera);
    else this.composer.render();
  }
}

async function boot() {
  try {
    const [layoutResponse, tuningResponse] = await Promise.all([fetch('./data/city_layout.json'), fetch('./data/tuning.json')]);
    if (!layoutResponse.ok || !tuningResponse.ok) throw new Error(`Shared data HTTP ${layoutResponse.status}/${tuningResponse.status}`);
    const [layout, tuning] = await Promise.all([layoutResponse.json(), tuningResponse.json()]);
    validateGameData(layout, tuning);
    new PhaseZeroPreview(layout, tuning);
  } catch (error) {
    console.error(error);
    $('start-button').textContent = 'خطا در اجرای پیش‌نمایش';
    $('load-error').classList.remove('hidden');
    $('load-error').textContent = `${error.message}\nبرای بازی اصلی از پروژهٔ Unity استفاده کنید.`;
  }
}

boot();
