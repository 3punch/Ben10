#!/usr/bin/env python3
"""Compile official NYC GeoJSON into deterministic Unity/web streaming tiles."""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
import math
from pathlib import Path
import re
import shutil
import statistics
import sys

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.phase2 import GENERATOR_VERSION  # noqa: E402
from tools.phase2.download_nyc import canonical_json, download_source  # noqa: E402
from tools.phase2.geo import FEET_TO_METRES, LocalProjection, Origin  # noqa: E402
from tools.phase2.mesh import (  # noqa: E402
    ASPHALT, LANE, SIDEWALK, MeshAccumulator, add_flat_geometry,
    extrude_geometry, extrude_polygon, read_mesh_bytes,
)

ACTIVE_BUILDING_CODES = {1000, 1002, 1004, 1006, 2100, 2110, 5100, 5110}
EXCLUDED_STATUSES = {"demolition", "marked for demolition"}
AT_GRADE = {None, "", "13", 13}
PATH_ROAD_TYPES = {5, 6, 7}
EXCLUDED_ROAD_TYPES = {4, 12, 14}  # tunnel, non-physical, ferry


def _modules():
    try:
        from shapely.geometry import box, shape
        from shapely.geometry.polygon import orient
        from shapely.ops import transform, unary_union
        from shapely.validation import make_valid
    except ImportError as exc:
        raise RuntimeError("Run python -m pip install -r tools/requirements-phase2.txt") from exc
    return box, shape, orient, transform, unary_union, make_valid


def _number(value, default=None):
    try:
        result = float(value)
        return result if math.isfinite(result) else default
    except (TypeError, ValueError):
        return default


def _polygonal(geometry, make_valid):
    if geometry.is_empty:
        return geometry
    if not geometry.is_valid:
        geometry = make_valid(geometry)
    if geometry.geom_type == "GeometryCollection":
        parts = [g for g in geometry.geoms if g.geom_type in ("Polygon", "MultiPolygon")]
        if not parts:
            return None
        from shapely.ops import unary_union
        geometry = unary_union(parts)
    return geometry if geometry.geom_type in ("Polygon", "MultiPolygon") else None


def _load_geojson(path: Path) -> tuple[dict, str]:
    payload = path.read_bytes()
    if len(payload) > 512 * 1024 * 1024:
        raise ValueError(f"GeoJSON exceeds 512 MiB safety limit: {path}")
    collection = json.loads(payload)
    if collection.get("type") != "FeatureCollection" or not isinstance(collection.get("features"), list):
        raise ValueError(f"Not a GeoJSON FeatureCollection: {path}")
    return collection, hashlib.sha256(payload).hexdigest()


def _source_record(kind: str, path: Path, digest: str, count: int) -> dict:
    return {
        "kind": kind,
        "dataset_id": "5zhs-2jue" if kind == "buildings" else "inkn-q76z",
        "provider": "NYC Office of Technology and Innovation (OTI), NYC Open Data",
        "input_file": path.name,
        "feature_count": count,
        "sha256": digest,
    }


def _projector(projection: LocalProjection):
    def project(x, y, z=None):
        px, pz = projection.project(x, y)
        px, pz = round(px, 5), round(pz, 5)
        return (px, pz) if z is None else (px, pz, z)
    return project


def _style_for(doitt_id: int, properties: dict) -> int:
    year = int(_number(properties.get("construction_year"), 1930) or 1930)
    if year >= 1980:
        base = 2
    elif year >= 1945:
        base = 1
    else:
        base = 0
    # Stable variation without a process-randomized hash().
    return (base + (doitt_id % 3 == 0)) % 4


def _street_width_m(properties: dict) -> tuple[float, bool]:
    width = _number(properties.get("streetwidth"))
    if width is None and properties.get("streetwidth_irr"):
        match = re.search(r"\d+(?:\.\d+)?", str(properties["streetwidth_irr"]))
        width = float(match.group(0)) if match else None
    if width is not None and 4.0 <= width <= 250.0:
        return width * FEET_TO_METRES, False
    road_type = int(_number(properties.get("rw_type"), 1) or 1)
    # Explicitly reported fallback; CSCL path rows often have null paved width.
    return (18.0 if road_type in PATH_ROAD_TYPES else 10.0), True


def _file_record(path: Path, root: Path, mesh: MeshAccumulator) -> dict:
    mesh.write(path)
    payload = path.read_bytes()
    parsed = read_mesh_bytes(payload)
    return {
        "path": path.relative_to(root).as_posix(),
        "bytes": len(payload),
        "sha256": hashlib.sha256(payload).hexdigest(),
        "vertices": parsed["vertex_count"],
        "triangles": parsed["index_count"] // 3,
    }


def _safe_spawn(road_segments, projection: LocalProjection):
    from shapely.geometry import Point
    # Prefer the nearest point on an at-grade vehicular centerline to the origin.
    origin = Point(0, 0)
    best = None
    for segment in road_segments:
        if segment["direction"] == "NV":
            continue
        line = segment["geometry"]
        distance = line.distance(origin)
        point = line.interpolate(line.project(origin))
        if best is None or distance < best[0]:
            best = (distance, point, segment)
    if best is None or best[1].is_empty:
        return {"position": [0.0, 1.1, 0.0], "yaw_degrees": 0.0, "basis": "origin fallback (no roads)"}
    point = best[1]
    line = best[2]["geometry"]
    fraction = line.project(point, normalized=True)
    p0 = line.interpolate(max(0.0, fraction - 0.02), normalized=True)
    p1 = line.interpolate(min(1.0, fraction + 0.02), normalized=True)
    yaw = math.degrees(math.atan2(p1.x - p0.x, p1.y - p0.y))
    return {
        "position": [round(point.x, 3), 1.1, round(point.y, 3)],
        "yaw_degrees": round(yaw, 3),
        "basis": f"CSCL physicalid={best[2]['physicalid']} centerline; flat street datum",
    }


def _mission_layout(road_segments, spawn: dict, half_size: float) -> dict:
    from shapely.geometry import Point
    start = Point(spawn["position"][0], spawn["position"][2])
    candidates = []
    for segment in road_segments:
        if segment["direction"] == "NV":
            continue
        line = segment["geometry"]
        samples = max(2, int(line.length / 8.0) + 1)
        for index in range(samples):
            point = line.interpolate(index / (samples - 1), normalized=True)
            if abs(point.x) > half_size - 18 or abs(point.y) > half_size - 18:
                continue
            distance = point.distance(start)
            if 65.0 <= distance <= min(210.0, half_size * 1.25):
                candidates.append((abs(distance - 115.0), segment["physicalid"], index, point, segment))
    if candidates:
        _, _, _, beacon, segment = min(candidates, key=lambda item: item[:3])
    elif road_segments:
        segment = max(road_segments, key=lambda item: item["geometry"].interpolate(0.5, normalized=True).distance(start))
        beacon = segment["geometry"].interpolate(0.5, normalized=True)
    else:
        return {"beacon_position": [0.0, 0.0, min(40.0, half_size - 10.0)], "enemy_spawns": []}
    line = segment["geometry"]
    along = line.project(beacon)
    enemies = []
    for offset, lateral in ((-11.0, -2.2), (9.0, 2.2), (18.0, -1.8)):
        distance = max(1.0, min(line.length - 1.0, along + offset))
        point = line.interpolate(distance)
        p0 = line.interpolate(max(0.0, distance - 0.5))
        p1 = line.interpolate(min(line.length, distance + 0.5))
        dx, dz = p1.x - p0.x, p1.y - p0.y
        length = max(1e-6, math.hypot(dx, dz))
        x = point.x - dz / length * lateral
        z = point.y + dx / length * lateral
        if abs(x) < half_size - 6 and abs(z) < half_size - 6:
            enemies.append({"position": [round(x, 3), 0.12, round(z, 3)], "patrol_radius": 2.5})
    return {
        "beacon_position": [round(beacon.x, 3), 0.1, round(beacon.y, 3)],
        "enemy_spawns": enemies,
        "basis": f"CSCL physicalid={segment['physicalid']} centerline",
    }


def compile_city(config: dict, buildings_path: Path, streets_path: Path | None, output: Path) -> dict:
    box, shape, orient, transform, unary_union, make_valid = _modules()
    origin_data = config["origin"]
    origin = Origin(
        float(origin_data["latitude"]), float(origin_data["longitude"]),
        float(origin_data.get("rotation_degrees", 29.0)),
    )
    projection = LocalProjection(origin)
    size = float(config.get("region_size_m", 900.0))
    tile_size = float(config.get("tile_size_m", 250.0))
    if not (100 <= size <= 25000 and 50 <= tile_size <= 1000 and size / tile_size <= 128):
        raise ValueError("Unsafe region/tile dimensions")
    half = size * 0.5
    clip_bounds = box(-half, -half, half, half)
    project = _projector(projection)
    buildings_geojson, buildings_digest = _load_geojson(buildings_path)
    counters = Counter()
    candidates = []
    seen_ids = set()

    for feature in buildings_geojson["features"]:
        counters["input_buildings"] += 1
        properties = feature.get("properties") or {}
        doitt_id = int(_number(properties.get("doitt_id"), -1))
        if doitt_id < 0 or doitt_id in seen_ids:
            counters["skipped_invalid_or_duplicate_id"] += 1
            continue
        seen_ids.add(doitt_id)
        borough = config.get("borough_code")
        if borough is not None:
            bin_text = str(properties.get("bin") or "")
            bbl_text = str(properties.get("base_bbl") or "")
            if not bin_text.startswith(str(borough)) and not bbl_text.startswith(str(borough)):
                counters["skipped_other_borough"] += 1
                continue
        code = int(_number(properties.get("feature_code"), 2100) or 2100)
        status = str(properties.get("last_status_type") or "Constructed").strip().lower()
        if code not in ACTIVE_BUILDING_CODES or status in EXCLUDED_STATUSES:
            counters["skipped_inactive_building"] += 1
            continue
        geometry = _polygonal(transform(project, shape(feature["geometry"])), make_valid)
        if geometry is None or geometry.is_empty:
            counters["skipped_invalid_geometry"] += 1
            continue
        geometry = geometry.intersection(clip_bounds)
        geometry = _polygonal(geometry, make_valid)
        if geometry is None or geometry.is_empty or geometry.area < 1.0:
            counters["skipped_outside_or_tiny"] += 1
            continue
        roof_ft = _number(properties.get("height_roof"))
        ground_ft = _number(properties.get("ground_elevation"), 0.0) or 0.0
        estimated = roof_ft is None or roof_ft <= 0.0
        if estimated:
            roof_ft = float(config.get("missing_height_fallback_feet", 20.0))
            counters["estimated_heights"] += 1
        if roof_ft > 2500 or abs(ground_ft) > 3000:
            counters["skipped_implausible_height"] += 1
            continue
        candidates.append({
            "doitt_id": doitt_id,
            "properties": properties,
            "geometry": geometry,
            "ground_ft": ground_ft,
            "roof_ft": roof_ft,
            "estimated": estimated,
            "representative": geometry.representative_point(),
        })

    if not candidates:
        raise ValueError("No valid buildings remain inside the region")
    base_ground_m = statistics.median(item["ground_ft"] for item in candidates) * FEET_TO_METRES
    grid_n = math.ceil(size / tile_size)
    tile_records = {}
    building_records = []
    for item in sorted(candidates, key=lambda value: value["doitt_id"]):
        geometry_lod0 = item["geometry"].simplify(0.04, preserve_topology=True)
        geometry_lod1 = item["geometry"].simplify(1.25, preserve_topology=True)
        collision_geometry = item["geometry"].simplify(1.6, preserve_topology=True)
        center = item["representative"]
        min_grid = -(grid_n // 2)
        max_grid = min_grid + grid_n - 1
        tx = max(min_grid, min(max_grid, math.floor(center.x / tile_size)))
        tz = max(min_grid, min(max_grid, math.floor(center.y / tile_size)))
        key = (tx, tz)
        tile = tile_records.setdefault(key, {"buildings": [], "min": [math.inf, math.inf, math.inf], "max": [-math.inf] * 3})
        roof_y = (item["ground_ft"] + item["roof_ft"]) * FEET_TO_METRES - base_ground_m
        ground_y = item["ground_ft"] * FEET_TO_METRES - base_ground_m
        record = {
            "geometry_lod0": geometry_lod0,
            "geometry_lod1": geometry_lod1,
            "collision": collision_geometry,
            "roof_y": roof_y,
            "ground_y": ground_y,
            "style": _style_for(item["doitt_id"], item["properties"]),
        }
        tile["buildings"].append((item, record))
        minx, minz, maxx, maxz = item["geometry"].bounds
        for axis, low, high in ((0, minx, maxx), (1, -0.6, roof_y), (2, minz, maxz)):
            tile["min"][axis] = min(tile["min"][axis], low)
            tile["max"][axis] = max(tile["max"][axis], high)
        props = item["properties"]
        building_records.append({
            "doitt_id": item["doitt_id"],
            "bin": str(props.get("bin") or ""),
            "name": props.get("name"),
            "feature_code": int(_number(props.get("feature_code"), 2100) or 2100),
            "construction_year": int(_number(props.get("construction_year"), 0) or 0),
            "tile": f"t_{tx}_{tz}",
            "footprint_area_m2": round(item["geometry"].area, 2),
            "ground_navd88_m": round(item["ground_ft"] * FEET_TO_METRES, 3),
            "ground_relative_m": round(ground_y, 3),
            "roof_height_above_ground_m": round(item["roof_ft"] * FEET_TO_METRES, 3),
            "roof_y_m": round(roof_y, 3),
            "roof_anchor": [round(center.x, 3), round(roof_y, 3), round(center.y, 3)],
            "height_estimated": item["estimated"],
        })
        counters["compiled_buildings"] += 1

    road_union_parts = []
    path_union_parts = []
    lane_parts = []
    road_segments = []
    graph_edges = []
    if streets_path:
        streets_geojson, streets_digest = _load_geojson(streets_path)
        for feature in streets_geojson["features"]:
            counters["input_streets"] += 1
            props = feature.get("properties") or {}
            physical_id = str(props.get("physicalid") or "")
            status = str(props.get("status") or "2")
            road_type = int(_number(props.get("rw_type"), 1) or 1)
            if status != "2" or road_type in EXCLUDED_ROAD_TYPES:
                counters["skipped_inactive_or_below_grade_street"] += 1
                continue
            if props.get("from_level_code") not in AT_GRADE or props.get("to_level_code") not in AT_GRADE:
                counters["skipped_grade_separated_street"] += 1
                continue
            raw_geometry = transform(project, shape(feature["geometry"]))
            lines = list(raw_geometry.geoms) if hasattr(raw_geometry, "geoms") else [raw_geometry]
            width_m, width_fallback = _street_width_m(props)
            if width_fallback:
                counters["street_width_fallbacks"] += 1
            direction = str(props.get("trafdir") or "NV")
            for line in lines:
                clipped = line.intersection(clip_bounds)
                if clipped.is_empty or clipped.length < 0.2:
                    continue
                clipped_lines = list(clipped.geoms) if hasattr(clipped, "geoms") else [clipped]
                for part in clipped_lines:
                    if part.geom_type != "LineString" or part.length < 0.2:
                        continue
                    buffered = part.buffer(width_m * 0.5, cap_style=2, join_style=2)
                    if road_type in PATH_ROAD_TYPES or direction == "NV":
                        path_union_parts.append(buffered)
                    else:
                        road_union_parts.append(buffered)
                        if direction == "TW" and width_m >= 12.0:
                            lane_parts.append(part.buffer(0.09, cap_style=2))
                    road_segments.append({"geometry": part, "direction": direction, "physicalid": physical_id})
                    coords = list(part.coords)
                    graph_edges.append({
                        "physicalid": physical_id,
                        "name": props.get("full_street_name") or props.get("stname_label") or "",
                        "from": [round(coords[0][0], 2), round(coords[0][1], 2)],
                        "to": [round(coords[-1][0], 2), round(coords[-1][1], 2)],
                        "width_m": round(width_m, 3),
                        "width_estimated": width_fallback,
                        "direction": direction,
                        "road_type": road_type,
                        "length_m": round(part.length, 2),
                    })
                    counters["compiled_street_segments"] += 1
    else:
        streets_geojson, streets_digest = {"features": []}, None

    roads = unary_union(road_union_parts) if road_union_parts else None
    paths = unary_union(path_union_parts) if path_union_parts else None
    lanes = unary_union(lane_parts) if lane_parts else None
    # Pedestrian plazas replace asphalt where CSCL marks the former road non-vehicular.
    if roads is not None and paths is not None:
        roads = roads.difference(paths)
    for geometry in (roads, paths, lanes):
        if geometry is None or geometry.is_empty:
            continue
        min_grid = -(grid_n // 2)
        max_grid = min_grid + grid_n - 1
        for tile_x in range(min_grid, max_grid + 1):
            for tile_z in range(min_grid, max_grid + 1):
                x0, z0 = tile_x * tile_size, tile_z * tile_size
                cell = box(x0, z0, x0 + tile_size, z0 + tile_size)
                piece = geometry.intersection(cell)
                if piece.is_empty or piece.area < 0.05:
                    continue
                key = (tile_x, tile_z)
                tile = tile_records.setdefault(key, {"buildings": [], "road_parts": [], "min": [math.inf, -0.6, math.inf], "max": [-math.inf, 0.1, -math.inf]})
                tile.setdefault("road_parts", []).append((piece, 0.09 if geometry is paths else 0.08 if geometry is roads else 0.105,
                                                          SIDEWALK if geometry is paths else ASPHALT if geometry is roads else LANE))
                minx, minz, maxx, maxz = piece.bounds
                for axis, low, high in ((0, minx, maxx), (2, minz, maxz)):
                    tile["min"][axis] = min(tile["min"][axis], low)
                    tile["max"][axis] = max(tile["max"][axis], high)

    output.mkdir(parents=True, exist_ok=True)
    tiles_dir = output / "tiles"
    tiles_dir.mkdir(exist_ok=True)
    for stale in tiles_dir.glob("t_*.b10mesh"):
        stale.unlink()
    manifest_tiles = []
    total_bytes = 0
    for (tx, tz), tile in sorted(tile_records.items()):
        tile_id = f"t_{tx}_{tz}"
        accumulators = {"lod0": MeshAccumulator(), "lod1": MeshAccumulator(), "collision": MeshAccumulator(), "surface": MeshAccumulator()}
        for item, record in tile["buildings"]:
            for lod in ("lod0", "lod1"):
                extrude_geometry(
                    accumulators[lod], record[f"geometry_{lod}"], record["roof_y"], record["ground_y"],
                    record["style"], storefront=(lod == "lod0"),
                )
            from tools.phase2.mesh import _polygon_parts
            for polygon in _polygon_parts(record["collision"]):
                extrude_polygon(accumulators["collision"], polygon, record["roof_y"], record["ground_y"], record["style"], False)
        for piece, y, material in tile.get("road_parts", []):
            # Road surfaces never cast shadows and do not switch with building LOD.
            add_flat_geometry(accumulators["surface"], piece, y, material)
        files = {}
        for kind, accumulator in accumulators.items():
            if not accumulator.positions:
                continue
            path = tiles_dir / f"{tile_id}.{kind}.b10mesh"
            files[kind] = _file_record(path, output, accumulator)
            total_bytes += files[kind]["bytes"]
            counters[f"{kind}_triangles"] += files[kind]["triangles"]
        if not files:
            continue
        minimum = [round(v if math.isfinite(v) else -tile_size, 3) for v in tile["min"]]
        maximum = [round(v if math.isfinite(v) else tile_size, 3) for v in tile["max"]]
        minimum[1] = min(minimum[1], -0.6)
        manifest_tiles.append({
            "id": tile_id,
            "grid": [tx, tz],
            "center": [(tx + 0.5) * tile_size, 0.0, (tz + 0.5) * tile_size],
            "bounds_min": minimum,
            "bounds_max": maximum,
            "building_ids": [item["doitt_id"] for item, _ in tile["buildings"]],
            "files": files,
        })

    source_records = [_source_record("buildings", buildings_path, buildings_digest, len(buildings_geojson["features"]))]
    if streets_digest:
        source_records.append(_source_record("streets", streets_path, streets_digest, len(streets_geojson["features"])))
    provenance_dir = output / "sources"
    provenance_dir.mkdir(exist_ok=True)
    for source_record, source_path in zip(source_records, (buildings_path, streets_path)):
        sidecar = source_path.with_suffix(".manifest.json")
        fixture_sidecar = source_path.parent / "PROVENANCE.json"
        selected = sidecar if sidecar.is_file() else fixture_sidecar if fixture_sidecar.is_file() else None
        if selected:
            target_name = f"{source_record['kind']}.manifest.json" if selected == sidecar else "fixture-provenance.json"
            target = provenance_dir / target_name
            shutil.copyfile(selected, target)
            source_record["provenance_path"] = target.relative_to(output).as_posix()
            source_record["provenance_sha256"] = hashlib.sha256(target.read_bytes()).hexdigest()
    (output / "ATTRIBUTION.txt").write_text(
        "NYC Office of Technology and Innovation (OTI), NYC Open Data\n"
        "Building Footprints: https://data.cityofnewyork.us/d/5zhs-2jue\n"
        "Centerline (CSCL): https://data.cityofnewyork.us/d/inkn-q76z\n"
        "Terms: https://opendata.cityofnewyork.us/overview/#termsofuse\n"
        "Heights/widths converted from US feet using 0.3048; geometry uses a local metric tangent frame.\n",
        encoding="utf-8",
    )
    metadata = {
        "schema": 1,
        "coordinate_frame": config.get("coordinate_frame", "Unity metres: X cross-street east, Y up, Z avenue north"),
        "vertical_datum": "NAVD88 via official ground_elevation, flattened street plane at regional median",
        "base_ground_navd88_m": round(base_ground_m, 4),
        "buildings": building_records,
    }
    (output / "buildings.json").write_bytes(canonical_json(metadata))
    graph = {"schema": 1, "units": "metres in region local frame", "edges": sorted(graph_edges, key=lambda e: (e["physicalid"], e["from"], e["to"]))}
    (output / "road_graph.json").write_bytes(canonical_json(graph))
    spawn = _safe_spawn(road_segments, projection)
    manifest = {
        "schema": 2,
        "generator_version": GENERATOR_VERSION,
        "region_id": config["region_id"],
        "experimental": True,
        "complete_official_extract": bool(config.get("complete_official_extract", False)),
        "description": config.get("description", "Experimental real-NYC tile build"),
        "origin": {
            "latitude": origin.latitude,
            "longitude": origin.longitude,
            "rotation_degrees": origin.rotation_degrees,
            "base_ground_navd88_m": round(base_ground_m, 5),
            "projection": "WGS84 -> ECEF -> local ENU tangent -> Manhattan grid rotation",
        },
        "units": "metres (exact international foot = 0.3048 m)",
        "vertical_accuracy": "Roof Y preserves NAVD88 ground + roof relative to regional median; streets use a flat datum until DEM integration.",
        "region_size_m": size,
        "tile_size_m": tile_size,
        "bounds_min": [-half, -1.0, -half],
        "bounds_max": [half, max(t["bounds_max"][1] for t in manifest_tiles), half],
        "streaming": {
            "load_radius_m": float(config.get("load_radius_m", 850.0)),
            "collider_radius_m": float(config.get("collider_radius_m", 550.0)),
            "lod0_distance_m": float(config.get("lod0_distance_m", 380.0)),
            "far_distance_m": float(config.get("far_distance_m", 1550.0)),
        },
        "spawn": spawn,
        "mission": _mission_layout(road_segments, spawn, half),
        "sources": source_records,
        "attribution": "NYC Office of Technology and Innovation (OTI), NYC Open Data: Building Footprints 5zhs-2jue and Centerline inkn-q76z.",
        "payload_set_sha256": payload_set_sha256(manifest_tiles),
        "statistics": dict(sorted(counters.items())) | {"mesh_payload_bytes": total_bytes, "tile_count": len(manifest_tiles)},
        "buildings_metadata": {"path": "buildings.json", "sha256": hashlib.sha256((output / "buildings.json").read_bytes()).hexdigest()},
        "road_graph": {"path": "road_graph.json", "sha256": hashlib.sha256((output / "road_graph.json").read_bytes()).hexdigest()},
        "tiles": manifest_tiles,
    }
    (output / "manifest.json").write_bytes(canonical_json(manifest))
    return manifest


def payload_set_sha256(tiles: list[dict]) -> str:
    digest = hashlib.sha256()
    records = sorted((record["path"], record["sha256"]) for tile in tiles for record in tile["files"].values())
    for relative_path, file_hash in records:
        digest.update(relative_path.encode("utf-8") + b"\0" + bytes.fromhex(file_hash))
    return digest.hexdigest()


def _safe_region_file(output: Path, relative_path: str) -> Path:
    if Path(relative_path).is_absolute():
        raise ValueError(f"Absolute region payload path: {relative_path}")
    candidate = (output / relative_path).resolve()
    if output.resolve() not in candidate.parents:
        raise ValueError(f"Region payload escapes output: {relative_path}")
    return candidate


def verify_output(output: Path) -> dict:
    manifest = json.loads((output / "manifest.json").read_text(encoding="utf-8"))
    if manifest.get("schema") != 2:
        raise ValueError("Unsupported city manifest schema")
    tile_ids = set()
    for tile in manifest["tiles"]:
        if tile["id"] in tile_ids:
            raise ValueError(f"Duplicate tile {tile['id']}")
        tile_ids.add(tile["id"])
        for record in tile["files"].values():
            if not record["path"].startswith(("tiles/", "heroes/")) or not record["path"].endswith(".b10mesh"):
                raise ValueError(f"Unexpected mesh payload path: {record['path']}")
            path = _safe_region_file(output, record["path"])
            payload = path.read_bytes()
            if len(payload) != record["bytes"] or hashlib.sha256(payload).hexdigest() != record["sha256"]:
                raise ValueError(f"Hash/size mismatch: {path}")
            read_mesh_bytes(payload)
    if manifest.get("payload_set_sha256") != payload_set_sha256(manifest["tiles"]):
        raise ValueError("Region payload-set SHA-256 mismatch")
    for key in ("buildings_metadata", "road_graph"):
        record = manifest[key]
        metadata_path = _safe_region_file(output, record["path"])
        if metadata_path.name != record["path"] or hashlib.sha256(metadata_path.read_bytes()).hexdigest() != record["sha256"]:
            raise ValueError(f"Metadata hash mismatch: {record['path']}")
    for source in manifest.get("sources", []):
        if source.get("provenance_path"):
            relative = source["provenance_path"]
            if not relative.startswith("sources/") or hashlib.sha256(_safe_region_file(output, relative).read_bytes()).hexdigest() != source["provenance_sha256"]:
                raise ValueError(f"Source provenance hash mismatch: {relative}")
    return manifest


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, required=True)
    parser.add_argument("--buildings", type=Path)
    parser.add_argument("--streets", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--check", action="store_true", help="Verify existing hashes and binary meshes only")
    args = parser.parse_args(argv)
    if args.check:
        manifest = verify_output(args.output)
        print(f"verified {manifest['region_id']}: {len(manifest['tiles'])} tiles, {manifest['statistics']['compiled_buildings']} buildings")
        return 0
    config = json.loads(args.config.read_text(encoding="utf-8"))
    if args.buildings:
        buildings = args.buildings
        streets = args.streets
    else:
        origin = Origin(float(config["origin"]["latitude"]), float(config["origin"]["longitude"]), float(config["origin"].get("rotation_degrees", 29.0)))
        bbox = LocalProjection(origin).bbox_for_square(float(config.get("region_size_m", 900)))
        cache = Path(config.get("cache_dir", "data/nyc/cache"))
        buildings, _ = download_source("buildings", bbox, cache)
        streets, _ = download_source("streets", bbox, cache)
    manifest = compile_city(config, buildings, streets, args.output)
    verify_output(args.output)
    print(json.dumps({"region": manifest["region_id"], "statistics": manifest["statistics"], "spawn": manifest["spawn"]}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
