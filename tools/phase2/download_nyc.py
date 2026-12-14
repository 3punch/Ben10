#!/usr/bin/env python3
"""Reproducible NYC Open Data -> content-addressed GeoJSON cache downloader.

No credentials are required for small public requests. Set NYC_APP_TOKEN (or
SOCRATA_APP_TOKEN) only for higher SODA rate limits; tokens are never cached.
"""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import sys
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode
from urllib.request import Request, urlopen

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.phase2.geo import BBox, PRESETS  # noqa: E402

SOURCES = {
    "buildings": {
        "dataset": "5zhs-2jue",
        "id": "doitt_id",
        "select": (
            "doitt_id,bin,base_bbl,ground_elevation,height_roof,feature_code,last_status_type,"
            "construction_year,geom_source,last_edited_date,name,the_geom"
        ),
    },
    "streets": {
        "dataset": "inkn-q76z",
        "id": "physicalid",
        "select": (
            "physicalid,objectid,full_street_name,stname_label,streetwidth,streetwidth_irr,"
            "trafdir,rw_type,status,posted_speed,segmentlength,number_travel_lanes,"
            "from_level_code,to_level_code,the_geom,modified_date"
        ),
    },
}
BASE_URL = "https://data.cityofnewyork.us/resource/{dataset}.geojson"
USER_AGENT = "Ben10-FanGame-PhaseTwo/2.0 (offline geospatial compiler)"
MAX_PAGE = 5000


def canonical_json(value) -> bytes:
    return (json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")) + "\n").encode("utf-8")


def query_key(source: str, bbox: BBox) -> str:
    query = {"source": source, "dataset": SOURCES[source]["dataset"], "select": SOURCES[source]["select"], "bbox": bbox.as_dict()}
    return hashlib.sha256(canonical_json(query)).hexdigest()[:20]


def cache_paths(cache_dir: Path, source: str, bbox: BBox) -> tuple[Path, Path]:
    key = query_key(source, bbox)
    folder = cache_dir / source
    return folder / f"{key}.geojson", folder / f"{key}.manifest.json"


def request_page(dataset: str, params: dict, app_token: str | None, retries: int = 4, timeout: int = 90):
    url = BASE_URL.format(dataset=dataset) + "?" + urlencode(params)
    headers = {"Accept": "application/geo+json, application/json", "User-Agent": USER_AGENT}
    if app_token:
        headers["X-App-Token"] = app_token
    last_error = None
    for attempt in range(retries):
        try:
            with urlopen(Request(url, headers=headers), timeout=timeout) as response:
                payload = response.read()
                if len(payload) > 256 * 1024 * 1024:
                    raise RuntimeError("Unexpectedly large SODA page")
                return json.loads(payload), url, response.headers.get("Last-Modified")
        except (HTTPError, URLError, TimeoutError, json.JSONDecodeError) as exc:
            last_error = exc
            if isinstance(exc, HTTPError) and 400 <= exc.code < 500 and exc.code not in (429,):
                body = exc.read(2000).decode("utf-8", errors="replace")
                raise RuntimeError(f"NYC Open Data rejected query ({exc.code}): {body}") from exc
            if attempt + 1 < retries:
                time.sleep(1.5 * (2 ** attempt))
    raise RuntimeError(f"NYC Open Data download failed after {retries} attempts: {last_error}")


def validate_collection(collection: dict, bbox: BBox, source: str) -> None:
    if collection.get("type") != "FeatureCollection" or not isinstance(collection.get("features"), list):
        raise ValueError("Response is not a GeoJSON FeatureCollection")
    id_name = SOURCES[source]["id"]
    ids = set()
    for feature in collection["features"]:
        properties = feature.get("properties") or {}
        feature_id = properties.get(id_name)
        if feature_id is None or str(feature_id) in ids:
            raise ValueError(f"Missing/duplicate {id_name}: {feature_id}")
        ids.add(str(feature_id))
        geometry = feature.get("geometry") or {}
        if geometry.get("type") not in ({"Polygon", "MultiPolygon"} if source == "buildings" else {"LineString", "MultiLineString"}):
            raise ValueError(f"Unexpected geometry type for {feature_id}: {geometry.get('type')}")
        _validate_coordinates(geometry.get("coordinates"), bbox, feature_id)


def _validate_coordinates(value, bbox: BBox, feature_id) -> None:
    if isinstance(value, list) and len(value) >= 2 and all(isinstance(v, (int, float)) for v in value[:2]):
        lon, lat = value[:2]
        if not (-74.2 <= lon <= -73.7 and 40.45 <= lat <= 40.95):
            raise ValueError(f"Non-NYC coordinate in feature {feature_id}: {lon}, {lat}")
        # Intersects() may return a geometry extending outside the requested box.
        if not (bbox.west - 0.025 <= lon <= bbox.east + 0.025 and bbox.south - 0.025 <= lat <= bbox.north + 0.025):
            raise ValueError(f"Feature {feature_id} is implausibly far outside query bbox")
        return
    if not isinstance(value, list) or not value:
        raise ValueError(f"Empty coordinates in feature {feature_id}")
    for child in value:
        _validate_coordinates(child, bbox, feature_id)


def download_source(source: str, bbox: BBox, cache_dir: Path, refresh: bool = False,
                    app_token: str | None = None) -> tuple[Path, Path]:
    app_token = app_token or os.environ.get("NYC_APP_TOKEN") or os.environ.get("SOCRATA_APP_TOKEN")
    data_path, manifest_path = cache_paths(cache_dir, source, bbox)
    if not refresh and data_path.is_file() and manifest_path.is_file():
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        if hashlib.sha256(data_path.read_bytes()).hexdigest() == manifest.get("sha256"):
            collection = json.loads(data_path.read_text(encoding="utf-8"))
            validate_collection(collection, bbox, source)
            print(f"cache hit: {source} {len(collection['features'])} features -> {data_path}")
            return data_path, manifest_path

    config = SOURCES[source]
    features = []
    seen = set()
    offset = 0
    urls = []
    server_modified = None
    while True:
        params = {
            "$select": config["select"],
            "$where": f"intersects(the_geom, '{bbox.wkt()}')",
            "$order": config["id"],
            "$limit": MAX_PAGE,
            "$offset": offset,
        }
        page, url, last_modified = request_page(config["dataset"], params, app_token)
        if page.get("type") != "FeatureCollection" or not isinstance(page.get("features"), list):
            raise RuntimeError(f"Malformed page from {url}")
        page_features = page["features"]
        if len(page_features) > MAX_PAGE:
            raise RuntimeError("SODA returned more rows than requested")
        for feature in page_features:
            identity = str((feature.get("properties") or {}).get(config["id"]))
            if identity == "None" or identity in seen:
                raise RuntimeError(f"Pagination produced missing/duplicate {config['id']}={identity}")
            seen.add(identity)
            features.append(feature)
        urls.append(url)
        server_modified = last_modified or server_modified
        print(f"{source}: fetched {len(features)} features (page offset {offset})")
        if len(page_features) < MAX_PAGE:
            break
        offset += MAX_PAGE
        if offset > 2_000_000:
            raise RuntimeError("Pagination safety limit reached")

    collection = {
        "type": "FeatureCollection",
        "name": f"NYC {source} {query_key(source, bbox)}",
        "crs": {"type": "name", "properties": {"name": "urn:ogc:def:crs:OGC:1.3:CRS84"}},
        "features": features,
    }
    validate_collection(collection, bbox, source)
    payload = canonical_json(collection)
    digest = hashlib.sha256(payload).hexdigest()
    manifest = {
        "schema": 1,
        "source": source,
        "provider": "NYC Office of Technology and Innovation (OTI) / NYC Open Data",
        "dataset_id": config["dataset"],
        "dataset_url": f"https://data.cityofnewyork.us/d/{config['dataset']}",
        "license_notice": "NYC Open Data Terms of Use; retain NYC OTI attribution and source links.",
        "crs": "OGC:CRS84 (longitude, latitude in degrees); heights/elevations/street widths in US feet",
        "bbox_wgs84": bbox.as_dict(),
        "downloaded_utc": datetime.now(timezone.utc).replace(microsecond=0).isoformat(),
        "http_last_modified": server_modified,
        "feature_count": len(features),
        "sha256": digest,
        "query_urls": urls,
    }
    data_path.parent.mkdir(parents=True, exist_ok=True)
    temp_data = data_path.with_suffix(".tmp")
    temp_manifest = manifest_path.with_suffix(".tmp")
    temp_data.write_bytes(payload)
    temp_manifest.write_bytes(canonical_json(manifest))
    temp_data.replace(data_path)
    temp_manifest.replace(manifest_path)
    return data_path, manifest_path


def parse_bbox(value: str) -> BBox:
    try:
        south, west, north, east = (float(v.strip()) for v in value.split(","))
    except ValueError as exc:
        raise argparse.ArgumentTypeError("Expected south,west,north,east") from exc
    if not (-90 < south < north < 90 and -180 < west < east < 180):
        raise argparse.ArgumentTypeError("Invalid WGS84 bbox ordering/range")
    return BBox(south, west, north, east)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    area = parser.add_mutually_exclusive_group()
    area.add_argument("--bbox", type=parse_bbox, help="WGS84 south,west,north,east")
    area.add_argument("--preset", choices=sorted(PRESETS), default="times-square")
    parser.add_argument("--size", type=float, default=600.0, help="Local square side in metres (preset mode)")
    parser.add_argument("--source", choices=["all", *SOURCES], default="all")
    parser.add_argument("--cache", type=Path, default=Path("data/nyc/cache"))
    parser.add_argument("--refresh", action="store_true", help="Bypass a valid matching cache entry")
    args = parser.parse_args(argv)
    if args.size < 100 or args.size > 25_000:
        parser.error("--size must be between 100 and 25000 metres")
    if args.bbox:
        bbox = args.bbox
    else:
        from tools.phase2.geo import LocalProjection
        bbox = LocalProjection(PRESETS[args.preset]).bbox_for_square(args.size)
    selected = list(SOURCES) if args.source == "all" else [args.source]
    for source in selected:
        path, _ = download_source(source, bbox, args.cache, args.refresh)
        print(f"ready: {path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
