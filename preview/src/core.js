export const AlienForm = Object.freeze({ Ben: 'Ben', Chromastone: 'Chromastone' });
export const MissionPhase = Object.freeze({
  NotStarted: 'NotStarted', EliminateSquad: 'EliminateSquad',
  AbsorbBeacon: 'AbsorbBeacon', Completed: 'Completed', Failed: 'Failed',
});

export const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
export const lerp = (a, b, t) => a + (b - a) * t;
export const damp = (a, b, speed, dt) => lerp(a, b, 1 - Math.exp(-speed * dt));

export class OmnitrixState {
  constructor(tuning, flightDrainPerSecond = 0) {
    this.tuning = tuning;
    this.flightDrainPerSecond = Math.max(0, flightDrainPerSecond);
    this.onFormChanged = null;
    this.reset();
  }
  reset() {
    this.form = AlienForm.Ben;
    this.charge = clamp(this.tuning.initialCharge, 0, this.tuning.maxCharge);
    this.cooldown = 0;
    this.lock = 0;
  }
  get charge01() { return clamp(this.charge / this.tuning.maxCharge, 0, 1); }
  get isAlien() { return this.form !== AlienForm.Ben; }
  get abilitiesUnlocked() { return this.isAlien && this.lock <= 0; }
  tick(dt, flying = false) {
    if (dt <= 0) return;
    this.cooldown = Math.max(0, this.cooldown - dt);
    this.lock = Math.max(0, this.lock - dt);
    if (this.form === AlienForm.Ben) {
      this.restore(this.tuning.benRechargePerSecond * dt);
      return;
    }
    const drain = this.tuning.alienDrainPerSecond + (flying ? this.flightDrainPerSecond : 0);
    this.charge = Math.max(0, this.charge - drain * dt);
    if (this.charge <= 0) this.forceRevert();
  }
  tryTransform(requested) {
    if (!Object.values(AlienForm).includes(requested)) return { ok: false, reason: 'Unknown form' };
    if (requested === this.form) return { ok: false, reason: '' };
    if (this.lock > 0) return { ok: false, reason: 'Transformation in progress' };
    if (this.cooldown > 0) return { ok: false, reason: `Omnitrix cooldown: ${this.cooldown.toFixed(1)}s` };
    if (requested !== AlienForm.Ben && this.charge < this.tuning.transformCost) {
      return { ok: false, reason: 'Omnitrix is recharging' };
    }
    if (requested !== AlienForm.Ben) this.charge = Math.max(0, this.charge - this.tuning.transformCost);
    this.form = requested;
    this.cooldown = requested === AlienForm.Ben ? this.tuning.revertCooldown : this.tuning.transformCooldown;
    this.lock = this.tuning.transformLockSeconds;
    this.onFormChanged?.(this.form, false);
    return { ok: true, reason: '' };
  }
  consume(amount) {
    if (amount <= 0) return true;
    if (!this.isAlien || this.charge < amount) return false;
    this.charge = Math.max(0, this.charge - amount);
    if (this.charge <= 0) {
      this.forceRevert();
      return false;
    }
    return true;
  }
  restore(amount) {
    if (amount > 0) this.charge = Math.min(this.tuning.maxCharge, this.charge + amount);
  }
  forceRevert() {
    this.form = AlienForm.Ben;
    this.charge = 0;
    this.cooldown = this.tuning.depletedCooldown;
    this.lock = this.tuning.transformLockSeconds;
    this.onFormChanged?.(this.form, true);
  }
}

export class MissionState {
  constructor() {
    this.phase = MissionPhase.NotStarted;
    this.remaining = 0;
    this.total = 0;
    this.absorption = 0;
    this.elapsed = 0;
    this.holdSeconds = 1.6;
    this.onPhaseChanged = null;
  }
  start(enemyCount, holdSeconds) {
    if (enemyCount < 1 || holdSeconds <= 0) throw new Error('Invalid mission parameters');
    this.total = this.remaining = enemyCount;
    this.holdSeconds = holdSeconds;
    this.absorption = this.elapsed = 0;
    this.setPhase(MissionPhase.EliminateSquad);
  }
  tick(dt, held, form, distance, radius) {
    if (dt <= 0 || [MissionPhase.NotStarted, MissionPhase.Completed, MissionPhase.Failed].includes(this.phase)) return;
    this.elapsed += dt;
    if (this.phase !== MissionPhase.AbsorbBeacon) return;
    const valid = held && form === AlienForm.Chromastone && distance <= radius;
    this.absorption = valid
      ? Math.min(1, this.absorption + dt / this.holdSeconds)
      : Math.max(0, this.absorption - dt * 0.8 / this.holdSeconds);
    if (this.absorption >= 1) this.setPhase(MissionPhase.Completed);
  }
  enemyDefeated() {
    if (this.phase !== MissionPhase.EliminateSquad || this.remaining <= 0) return;
    this.remaining -= 1;
    if (this.remaining === 0) this.setPhase(MissionPhase.AbsorbBeacon);
  }
  fail() {
    if (![MissionPhase.Completed, MissionPhase.Failed].includes(this.phase)) this.setPhase(MissionPhase.Failed);
  }
  setPhase(phase) {
    if (phase === this.phase) return;
    this.phase = phase;
    this.onPhaseChanged?.(phase);
  }
}

export function filterIncomingDamage(raw, shielded, energy, tuning) {
  const damage = Math.max(0, raw);
  if (!shielded || damage <= 0) return { damage, restored: 0 };
  const multiplier = clamp(energy ? tuning.energyDamageMultiplier : tuning.physicalShieldMultiplier, 0, 1);
  const finalDamage = damage * multiplier;
  return {
    damage: finalDamage,
    restored: energy ? (damage - finalDamage) * Math.max(0, tuning.absorbedChargeScale) : 0,
  };
}

export function rayAABB(origin, direction, box, maxDistance = Infinity) {
  let near = 0;
  let far = maxDistance;
  for (const axis of ['x', 'y', 'z']) {
    const min = box[`min${axis.toUpperCase()}`];
    const max = box[`max${axis.toUpperCase()}`];
    const o = origin[axis];
    const d = direction[axis];
    if (Math.abs(d) < 1e-8) {
      if (o < min || o > max) return null;
      continue;
    }
    let a = (min - o) / d;
    let b = (max - o) / d;
    if (a > b) [a, b] = [b, a];
    near = Math.max(near, a);
    far = Math.min(far, b);
    if (near > far) return null;
  }
  return near >= 0 && near <= maxDistance ? near : (far >= 0 && far <= maxDistance ? far : null);
}

export function raySphere(origin, direction, centre, radius, maxDistance = Infinity) {
  const ox = origin.x - centre.x, oy = origin.y - centre.y, oz = origin.z - centre.z;
  const b = ox * direction.x + oy * direction.y + oz * direction.z;
  const c = ox * ox + oy * oy + oz * oz - radius * radius;
  const discriminant = b * b - c;
  if (discriminant < 0) return null;
  const root = Math.sqrt(discriminant);
  const near = -b - root;
  const far = -b + root;
  if (near >= 0 && near <= maxDistance) return near;
  return far >= 0 && far <= maxDistance ? far : null;
}

export function resolveCircleAABB(x, z, radius, box) {
  const nearestX = clamp(x, box.minX, box.maxX);
  const nearestZ = clamp(z, box.minZ, box.maxZ);
  let dx = x - nearestX, dz = z - nearestZ;
  const distanceSq = dx * dx + dz * dz;
  if (distanceSq >= radius * radius) return { x, z, hit: false };
  if (distanceSq > 1e-10) {
    const distance = Math.sqrt(distanceSq);
    const push = radius - distance;
    return { x: x + dx / distance * push, z: z + dz / distance * push, hit: true };
  }
  const choices = [
    { amount: Math.abs(x - box.minX), x: box.minX - radius, z },
    { amount: Math.abs(box.maxX - x), x: box.maxX + radius, z },
    { amount: Math.abs(z - box.minZ), x, z: box.minZ - radius },
    { amount: Math.abs(box.maxZ - z), x, z: box.maxZ + radius },
  ].sort((a, b) => a.amount - b.amount);
  return { x: choices[0].x, z: choices[0].z, hit: true };
}

export function formatTime(seconds) {
  if (!seconds || seconds <= 0) return '--:--.-';
  const minutes = Math.floor(seconds / 60);
  const remainder = seconds - minutes * 60;
  return `${String(minutes).padStart(2, '0')}:${remainder.toFixed(1).padStart(4, '0')}`;
}

export function validateGameData(layout, tuning) {
  if (layout.schemaVersion !== 1 || tuning.schemaVersion !== 1) throw new Error('Unsupported shared data schema');
  if (layout.enemySpawns.length !== tuning.mission.enemyCount) throw new Error('Enemy count mismatch');
  if (layout.playableSize !== 500 || layout.buildings.length < 45) throw new Error('Invalid city blockout');
  for (const spawn of layout.enemySpawns) {
    for (const b of layout.buildings) {
      if (Math.abs(spawn.x - b.x) < b.width / 2 + 0.5 && Math.abs(spawn.z - b.z) < b.depth / 2 + 0.5) {
        throw new Error(`Spawn intersects ${b.id}`);
      }
    }
  }
  return true;
}
