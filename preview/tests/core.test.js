import { describe, expect, it } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import {
  AlienForm, MissionPhase, MissionState, OmnitrixState,
  filterIncomingDamage, rayAABB, raySphere, resolveCircleAABB, validateGameData,
} from '../src/core.js';

const dataRoot = path.resolve(import.meta.dirname, '../../Assets/Resources/PhaseZero');
const tuning = JSON.parse(fs.readFileSync(path.join(dataRoot, 'tuning.json'), 'utf8'));
const layout = JSON.parse(fs.readFileSync(path.join(dataRoot, 'city_layout.json'), 'utf8'));
const makeOmnitrix = () => new OmnitrixState(tuning.omnitrix, tuning.chromastone.flightDrainPerSecond);

describe('shared Unity artifacts', () => {
  it('loads the exact city and tuning consumed by Unity', () => {
    expect(validateGameData(layout, tuning)).toBe(true);
    expect(layout.buildings.length).toBeGreaterThanOrEqual(45);
    expect(fs.statSync(path.join(dataRoot, 'city_layout.json')).size).toBeLessThan(300_000);
  });
});

describe('Omnitrix parity', () => {
  it('pays transformation cost and locks abilities briefly', () => {
    const state = makeOmnitrix();
    expect(state.tryTransform(AlienForm.Chromastone).ok).toBe(true);
    expect(state.charge).toBeCloseTo(92);
    expect(state.abilitiesUnlocked).toBe(false);
    state.tick(0.4);
    expect(state.abilitiesUnlocked).toBe(true);
  });
  it('enforces cooldown', () => {
    const state = makeOmnitrix();
    state.tryTransform(AlienForm.Chromastone);
    state.tick(0.4);
    state.tryTransform(AlienForm.Ben);
    state.tick(0.4);
    expect(state.tryTransform(AlienForm.Chromastone).ok).toBe(false);
  });
  it('drains faster in flight and recharges as Ben', () => {
    const ground = makeOmnitrix(), air = makeOmnitrix();
    ground.tryTransform(AlienForm.Chromastone);
    air.tryTransform(AlienForm.Chromastone);
    ground.tick(5, false); air.tick(5, true);
    expect(air.charge).toBeLessThan(ground.charge);
    ground.tryTransform(AlienForm.Ben);
    const before = ground.charge;
    ground.tick(2);
    expect(ground.charge).toBeGreaterThan(before);
  });
  it('auto-reverts on depletion without negative charge', () => {
    const state = makeOmnitrix();
    state.tryTransform(AlienForm.Chromastone);
    state.tick(200);
    expect(state.form).toBe(AlienForm.Ben);
    expect(state.charge).toBe(0);
    expect(state.cooldown).toBeCloseTo(3);
  });
});

describe('combat and mission parity', () => {
  it('shield absorbs energy but physical hits create no charge', () => {
    expect(filterIncomingDamage(10, true, true, tuning.chromastone).damage).toBeCloseTo(1.5);
    expect(filterIncomingDamage(10, true, true, tuning.chromastone).restored).toBeCloseTo(5.525);
    expect(filterIncomingDamage(10, true, false, tuning.chromastone).restored).toBe(0);
  });
  it('requires the whole squad before beacon absorption', () => {
    const mission = new MissionState();
    mission.start(3, 1.6);
    mission.enemyDefeated(); mission.enemyDefeated();
    expect(mission.phase).toBe(MissionPhase.EliminateSquad);
    mission.enemyDefeated();
    expect(mission.phase).toBe(MissionPhase.AbsorbBeacon);
  });
  it('requires Chromastone, range and held input', () => {
    const mission = new MissionState();
    mission.start(1, 1); mission.enemyDefeated();
    mission.tick(0.5, true, AlienForm.Ben, 1, 6);
    mission.tick(0.5, true, AlienForm.Chromastone, 8, 6);
    mission.tick(0.5, false, AlienForm.Chromastone, 1, 6);
    expect(mission.absorption).toBe(0);
    mission.tick(0.5, true, AlienForm.Chromastone, 1, 6);
    mission.tick(0.5, true, AlienForm.Chromastone, 1, 6);
    expect(mission.phase).toBe(MissionPhase.Completed);
  });
});

describe('collision math', () => {
  it('raycast hits the nearest wall of an AABB', () => {
    const box = { minX: -1, maxX: 1, minY: 0, maxY: 4, minZ: -1, maxZ: 1 };
    expect(rayAABB({ x: 0, y: 1, z: 5 }, { x: 0, y: 0, z: -1 }, box, 20)).toBeCloseTo(4);
    expect(rayAABB({ x: 4, y: 1, z: 5 }, { x: 0, y: 0, z: -1 }, box, 20)).toBeNull();
  });
  it('ray sphere finds an enemy hit sphere', () => {
    expect(raySphere({ x: 0, y: 0, z: 8 }, { x: 0, y: 0, z: -1 }, { x: 0, y: 0, z: 0 }, 1, 20)).toBeCloseTo(7);
  });
  it('resolves capsule footprint out of buildings', () => {
    const box = { minX: -2, maxX: 2, minZ: -2, maxZ: 2 };
    const result = resolveCircleAABB(2.1, 0, 0.35, box);
    expect(result.hit).toBe(true);
    expect(result.x).toBeCloseTo(2.35);
  });
});
