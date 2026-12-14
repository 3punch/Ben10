#!/usr/bin/env python3
"""Generate the deterministic 500 x 500 m Phase Zero city layout.

The JSON produced here is the single layout consumed by both the Unity runtime and the
optional browser preview. It is a Times Square-inspired gameplay blockout, not survey data.
Later phases can replace this artifact with an OpenGeoWorld/NYC Open Data importer without
changing the gameplay layer.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import random
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "Assets" / "Resources" / "PhaseZero" / "city_layout.json"
SEED = 10010
PLAYABLE_SIZE = 500
ROTATION_DEGREES = 29.0
PLAZA_RADIUS = 38.0
AVENUES = [-240, -160, -80, 0, 80, 160, 240]
STREETS = [-240, -160, -80, 0, 80, 160, 240]
AVENUE_WIDTH = 12.0
STREET_WIDTH = 10.0
BROADWAY = {"ax": -250.0, "az": -145.0, "bx": 250.0, "bz": 145.0, "width": 15.0}
SIGN_WORDS = [
    "OMNI 10", "HERO TIME", "NYC", "PLUMBER", "ARCADE", "PIZZA",
    "ALIEN Tech", "MR SMOOTHY", "ROOFTOP", "10", "BELLWOOD", "LIVE",
    "SUMO", "CINEMA",
]


def round_floats(value):
    if isinstance(value, float):
        return round(value, 3)
    if isinstance(value, dict):
        return {key: round_floats(item) for key, item in value.items()}
    if isinstance(value, list):
        return [round_floats(item) for item in value]
    return value


def rect(record):
    return (
        record["x"] - record["width"] * 0.5,
        record["z"] - record["depth"] * 0.5,
        record["x"] + record["width"] * 0.5,
        record["z"] + record["depth"] * 0.5,
    )


def rects_overlap(a, b, margin=0.0):
    al, at, ar, ab = rect(a)
    bl, bt, br, bb = rect(b)
    return not (
        ar + margin <= bl or br + margin <= al or
        ab + margin <= bt or bb + margin <= at
    )


def point_in_rect(x, z, item, margin=0.0):
    left, top, right, bottom = rect(item)
    return left - margin <= x <= right + margin and top - margin <= z <= bottom + margin


def distance_to_broadway_corridor(item):
    """Return signed line distance minus AABB projection; <= clearance means intersection."""
    dx = BROADWAY["bx"] - BROADWAY["ax"]
    dz = BROADWAY["bz"] - BROADWAY["az"]
    length = math.hypot(dx, dz)
    # Unit normal to Broadway in X/Z.
    nx, nz = -dz / length, dx / length
    center_distance = abs(nx * (item["x"] - BROADWAY["ax"]) + nz * (item["z"] - BROADWAY["az"]))
    projected_radius = abs(nx) * item["width"] * 0.5 + abs(nz) * item["depth"] * 0.5
    return center_distance - projected_radius


def nearest_corner_distance_to_origin(item):
    left, top, right, bottom = rect(item)
    nearest_x = min(max(0.0, left), right)
    nearest_z = min(max(0.0, top), bottom)
    return math.hypot(nearest_x, nearest_z)


def generate_layout(seed=SEED):
    rng = random.Random(seed)
    buildings = []
    roof_props = []
    candidate_signs = []

    for avenue_index in range(len(AVENUES) - 1):
        left = AVENUES[avenue_index] + AVENUE_WIDTH * 0.5 + 3.0
        right = AVENUES[avenue_index + 1] - AVENUE_WIDTH * 0.5 - 3.0
        for street_index in range(len(STREETS) - 1):
            top = STREETS[street_index] + STREET_WIDTH * 0.5 + 3.0
            bottom = STREETS[street_index + 1] - STREET_WIDTH * 0.5 - 3.0
            if right - left < 20 or bottom - top < 20:
                continue

            columns = 2
            rows = 2 if rng.random() < 0.62 else 1
            lot_gap = 3.0
            lot_width = (right - left - lot_gap * (columns - 1)) / columns
            lot_depth = (bottom - top - lot_gap * (rows - 1)) / rows

            for column in range(columns):
                for row in range(rows):
                    lot_left = left + column * (lot_width + lot_gap)
                    lot_top = top + row * (lot_depth + lot_gap)
                    width = lot_width - rng.uniform(0.6, 3.0)
                    depth = lot_depth - rng.uniform(0.6, 3.0)
                    x = lot_left + lot_width * 0.5 + rng.uniform(-0.55, 0.55)
                    z = lot_top + lot_depth * 0.5 + rng.uniform(-0.55, 0.55)
                    building = {
                        "id": f"B{len(buildings) + 1:03d}",
                        "x": x,
                        "z": z,
                        "width": width,
                        "depth": depth,
                    }

                    if nearest_corner_distance_to_origin(building) < PLAZA_RADIUS + 4.0:
                        continue
                    if distance_to_broadway_corridor(building) < BROADWAY["width"] * 0.5 + 3.5:
                        continue

                    distance = math.hypot(x, z)
                    centre_weight = max(0.0, 1.0 - distance / 360.0)
                    height = rng.uniform(22.0, 54.0) + centre_weight * rng.uniform(35.0, 90.0)
                    if rng.random() < 0.13:
                        height += rng.uniform(22.0, 52.0)
                    height = min(138.0, max(18.0, height))

                    glass_bias = 0.25 + centre_weight * 0.35
                    style_roll = rng.random()
                    if style_roll < glass_bias:
                        style = 2 if rng.random() < 0.7 else 3
                    else:
                        style = 0 if rng.random() < 0.52 else 1

                    building.update({
                        "height": height,
                        "style": style,
                        "hero": height >= 92.0 or distance < 115.0,
                        "parapet": rng.random() < 0.78,
                    })
                    buildings.append(building)

                    if rng.random() < 0.62:
                        roof_props.append({
                            "type": "ac",
                            "buildingId": building["id"],
                            "x": x + rng.uniform(-width * 0.2, width * 0.2),
                            "y": height,
                            "z": z + rng.uniform(-depth * 0.2, depth * 0.2),
                            "yaw": rng.choice([0, 90]),
                            "scale": rng.uniform(0.8, 1.5),
                        })
                    if rng.random() < 0.24 and height > 35.0:
                        roof_props.append({
                            "type": "waterTower",
                            "buildingId": building["id"],
                            "x": x + rng.uniform(-width * 0.18, width * 0.18),
                            "y": height,
                            "z": z + rng.uniform(-depth * 0.18, depth * 0.18),
                            "yaw": 0,
                            "scale": rng.uniform(0.8, 1.2),
                        })

                    if building["hero"] and 42.0 < distance < 145.0:
                        candidate_signs.append(building)

    candidate_signs.sort(key=lambda item: (math.hypot(item["x"], item["z"]), item["id"]))
    signs = []
    for index, building in enumerate(candidate_signs[:15]):
        x, z = building["x"], building["z"]
        width, depth, height = building["width"], building["depth"], building["height"]
        if abs(x) > abs(z):
            face = -1 if x > 0 else 1
            sign_x = x + face * (width * 0.5 + 0.18)
            sign_z = z + rng.uniform(-depth * 0.12, depth * 0.12)
            yaw = 90 if face > 0 else -90
            face_span = depth
        else:
            face = -1 if z > 0 else 1
            sign_x = x + rng.uniform(-width * 0.12, width * 0.12)
            sign_z = z + face * (depth * 0.5 + 0.18)
            yaw = 0 if face > 0 else 180
            face_span = width

        sign_width = min(face_span * rng.uniform(0.55, 0.78), 23.0)
        sign_height = rng.uniform(6.0, min(12.0, height * 0.25))
        sign_y = min(height - sign_height * 0.5 - 2.0, rng.uniform(13.0, max(14.0, height * 0.68)))
        signs.append({
            "buildingId": building["id"],
            "x": sign_x,
            "y": max(8.0, sign_y),
            "z": sign_z,
            "width": sign_width,
            "height": sign_height,
            "yaw": yaw,
            "text": SIGN_WORDS[index % len(SIGN_WORDS)],
            "palette": index % 5,
        })

    lamps = []
    for index in range(12):
        angle = math.tau * index / 12.0
        x, z = math.cos(angle) * 36.0, math.sin(angle) * 36.0
        lamps.append({"x": x, "z": z, "yaw": math.degrees(math.atan2(-x, -z))})
    for x in AVENUES[1:-1]:
        for z in (-200, -120, -42, 42, 120, 200):
            if abs(x) < 1 and abs(z) < 50:
                continue
            side = -1 if (int(z) // 40) % 2 else 1
            lamps.append({"x": x + side * (AVENUE_WIDTH * 0.5 + 1.8), "z": z, "yaw": 90 * side})

    props = [
        {"type": "redSteps", "x": -28.0, "y": 0.0, "z": 17.0, "yaw": 28.0, "width": 8.0, "depth": 5.0, "height": 2.2, "solid": True},
        {"type": "kiosk", "x": 29.0, "y": 0.0, "z": -11.0, "yaw": -18.0, "width": 4.5, "depth": 3.5, "height": 3.4, "solid": True},
        {"type": "kiosk", "x": -29.0, "y": 0.0, "z": -9.0, "yaw": 16.0, "width": 4.5, "depth": 3.5, "height": 3.4, "solid": True},
        {"type": "bench", "x": 19.0, "y": 0.0, "z": 27.0, "yaw": -25.0, "width": 3.2, "depth": 1.1, "height": 0.9, "solid": True},
        {"type": "bench", "x": -6.0, "y": 0.0, "z": -32.0, "yaw": 5.0, "width": 3.2, "depth": 1.1, "height": 0.9, "solid": True},
    ]

    skyline = []
    for index in range(68):
        side = index % 4
        if side < 2:
            x = (1 if side == 0 else -1) * rng.uniform(300.0, 455.0)
            z = rng.uniform(-680.0, 680.0)
        else:
            x = rng.uniform(-360.0, 360.0)
            z = (1 if side == 2 else -1) * rng.uniform(310.0, 720.0)
        skyline.append({
            "x": x, "z": z,
            "width": rng.uniform(28.0, 64.0),
            "depth": rng.uniform(28.0, 64.0),
            "height": rng.uniform(48.0, 205.0),
            "style": 2 if rng.random() < 0.55 else 3,
        })

    layout = {
        "schemaVersion": 1,
        "id": "times-square-phase-zero",
        "title": "Times Square Signal - Gameplay Blockout",
        "notice": "Original deterministic blockout; not surveyed NYC geometry.",
        "seed": seed,
        "playableSize": PLAYABLE_SIZE,
        "rotationDegrees": ROTATION_DEGREES,
        "plazaRadius": PLAZA_RADIUS,
        "avenues": {"positions": AVENUES, "width": AVENUE_WIDTH},
        "streets": {"positions": STREETS, "width": STREET_WIDTH},
        "broadway": BROADWAY,
        "playerSpawn": {"x": -18.0, "y": 0.15, "z": 30.0, "yaw": 143.0},
        "beacon": {"x": 8.0, "y": 0.0, "z": -4.0},
        "enemySpawns": [
            {"x": 20.0, "y": 0.1, "z": 10.0, "patrolRadius": 3.0},
            {"x": -20.0, "y": 0.1, "z": -14.0, "patrolRadius": 3.0},
            {"x": 12.0, "y": 0.1, "z": -27.0, "patrolRadius": 2.5},
        ],
        "buildings": buildings,
        "signs": signs,
        "lamps": lamps,
        "props": props,
        "roofProps": roof_props,
        "skyline": skyline,
    }
    return round_floats(layout)


def serialize(layout):
    return json.dumps(layout, indent=2, ensure_ascii=False, sort_keys=False) + "\n"


def validate_layout(layout, tuning=None):
    errors = []
    half = layout["playableSize"] * 0.5
    buildings = layout["buildings"]
    ids = [item["id"] for item in buildings]
    if len(ids) != len(set(ids)):
        errors.append("Building IDs are not unique")
    if not 45 <= len(buildings) <= 130:
        errors.append(f"Unexpected building count: {len(buildings)}")

    for index, building in enumerate(buildings):
        left, top, right, bottom = rect(building)
        if left < -half or right > half or top < -half or bottom > half:
            errors.append(f"{building['id']} escapes playable bounds")
        if building["height"] < 10 or building["height"] > 140:
            errors.append(f"{building['id']} has invalid height")
        if nearest_corner_distance_to_origin(building) < layout["plazaRadius"] + 3.9:
            errors.append(f"{building['id']} intrudes into the plaza")
        if distance_to_broadway_corridor(building) < layout["broadway"]["width"] * 0.5 + 3.4:
            errors.append(f"{building['id']} intersects Broadway")
        for avenue in layout["avenues"]["positions"]:
            road = {"x": avenue, "z": 0, "width": layout["avenues"]["width"], "depth": layout["playableSize"]}
            if rects_overlap(building, road, margin=1.7):
                errors.append(f"{building['id']} intersects avenue {avenue}")
        for street in layout["streets"]["positions"]:
            road = {"x": 0, "z": street, "width": layout["playableSize"], "depth": layout["streets"]["width"]}
            if rects_overlap(building, road, margin=1.7):
                errors.append(f"{building['id']} intersects street {street}")
        for other in buildings[index + 1:]:
            if rects_overlap(building, other, margin=0.05):
                errors.append(f"{building['id']} overlaps {other['id']}")

    points = [("player", layout["playerSpawn"]), ("beacon", layout["beacon"])]
    points.extend((f"enemy-{i}", item) for i, item in enumerate(layout["enemySpawns"]))
    for name, point in points:
        if math.hypot(point["x"], point["z"]) > layout["plazaRadius"] - 2:
            errors.append(f"{name} is outside the combat plaza")
        for building in buildings:
            if point_in_rect(point["x"], point["z"], building, margin=1.0):
                errors.append(f"{name} overlaps {building['id']}")
        for prop in layout["props"]:
            if prop.get("solid") and point_in_rect(point["x"], point["z"], prop, margin=1.5):
                errors.append(f"{name} overlaps prop {prop['type']}")

    building_by_id = {item["id"]: item for item in buildings}
    for sign in layout["signs"]:
        if sign["buildingId"] not in building_by_id:
            errors.append(f"Sign references missing {sign['buildingId']}")
    for roof_prop in layout["roofProps"]:
        if roof_prop["buildingId"] not in building_by_id:
            errors.append(f"Roof prop references missing {roof_prop['buildingId']}")

    if tuning is not None:
        expected = tuning["mission"]["enemyCount"]
        if expected != len(layout["enemySpawns"]):
            errors.append(f"Tuning expects {expected} enemies, layout has {len(layout['enemySpawns'])}")
        if layout["playableSize"] * 0.5 <= tuning["mission"]["boundaryHalfSize"]:
            errors.append("Boundary must sit inside the generated city")
        if layout["enemySpawns"] and max(
            b["height"] for b in buildings
        ) > tuning["player"]["maxFlightHeight"] + 5:
            errors.append("Flight ceiling is lower than playable rooftops")

    if errors:
        raise ValueError("Invalid city layout:\n - " + "\n - ".join(errors[:30]))
    return True


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="Fail if the checked-in JSON is stale")
    args = parser.parse_args()
    layout = generate_layout()
    tuning = json.loads((ROOT / "Assets" / "Resources" / "PhaseZero" / "tuning.json").read_text())
    validate_layout(layout, tuning)
    payload = serialize(layout)
    digest = hashlib.sha256(payload.encode()).hexdigest()[:16]
    if args.check:
        if not OUTPUT.exists() or OUTPUT.read_text() != payload:
            raise SystemExit("city_layout.json is stale; run python3 tools/generate_city_layout.py")
    else:
        OUTPUT.parent.mkdir(parents=True, exist_ok=True)
        OUTPUT.write_text(payload)
    print(
        f"OK {OUTPUT.relative_to(ROOT)} | buildings={len(layout['buildings'])} "
        f"signs={len(layout['signs'])} skyline={len(layout['skyline'])} "
        f"bytes={len(payload.encode())} sha256={digest}"
    )


if __name__ == "__main__":
    main()
