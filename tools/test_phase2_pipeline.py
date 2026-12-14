from __future__ import annotations

import copy
import hashlib
import json
import math
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import patch

from shapely.geometry import Polygon, box

from tools.phase2.build_city import compile_city, verify_output
from tools.phase2.download_nyc import BBox, cache_paths, download_source, validate_collection
from tools.phase2.geo import FEET_TO_METRES, LocalProjection, Origin, geodetic_to_ecef, ecef_to_geodetic
from tools.phase2.mesh import MeshAccumulator, extrude_polygon, read_mesh_bytes

ROOT = Path(__file__).resolve().parents[1]
FIXTURES = ROOT / "tools/phase2/fixtures"
CONFIG = json.loads((ROOT / "tools/phase2/config/times-square-sample.json").read_text())


class ProjectionTests(unittest.TestCase):
    def test_ecef_equator_and_round_trip(self):
        self.assertEqual((6378137.0, 0.0, 0.0), geodetic_to_ecef(0, 0))
        x, y, z = geodetic_to_ecef(40.758, -73.9855, 52.3)
        lat, lon, height = ecef_to_geodetic(x, y, z)
        self.assertAlmostEqual(40.758, lat, places=9)
        self.assertAlmostEqual(-73.9855, lon, places=9)
        self.assertAlmostEqual(52.3, height, places=4)

    def test_origin_and_metric_round_trip(self):
        projection = LocalProjection(Origin())
        self.assertAlmostEqual(0.0, projection.project(-73.9855, 40.758)[0], places=6)
        for x, z in ((100.0, 250.0), (-500.0, 1400.0), (12.3, -44.5)):
            lon, lat = projection.unproject(x, z)
            actual = projection.project(lon, lat)
            self.assertAlmostEqual(x, actual[0], places=4)
            self.assertAlmostEqual(z, actual[1], places=4)
        bbox = projection.bbox_for_square(900)
        for x, z in ((-450, -450), (-450, 450), (450, -450), (450, 450)):
            lon, lat = projection.unproject(x, z)
            self.assertTrue(bbox.west <= lon <= bbox.east and bbox.south <= lat <= bbox.north)
        self.assertLess(bbox.east - bbox.west, 0.025)
        self.assertLess(bbox.north - bbox.south, 0.02)
        avenue_lon, avenue_lat = projection.unproject(0, 100)
        east, north, _ = projection.enu(avenue_lon, avenue_lat)
        heading = math.degrees(math.atan2(east, north))
        self.assertAlmostEqual(29.0, heading, places=5)

    def test_real_fixture_uses_metric_area_not_web_mercator_area(self):
        collection = json.loads((FIXTURES / "times_square_buildings.geojson").read_text())
        lyceum = collection["features"][0]
        projection = LocalProjection(Origin(40.758, -73.985, 29.0))
        ring = [projection.project(*point) for point in lyceum["geometry"]["coordinates"][0][0]]
        area = abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(ring, ring[1:]))) * 0.5
        # SODA's non-area-preserving value is ~1588.66; local metric area must be far smaller.
        self.assertGreater(area, 800)
        self.assertLess(area, 1200)


class BlenderCoordinateContractTests(unittest.TestCase):
    def test_unity_blender_unity_transform_is_a_proper_lossless_rotation(self):
        import importlib.util
        import sys
        from types import ModuleType
        path = ROOT / "tools/phase2/blender_tile_bridge.py"
        spec = importlib.util.spec_from_file_location("phase2_blender_contract", path)
        module = importlib.util.module_from_spec(spec)
        with patch.dict(sys.modules, {"bpy": ModuleType("bpy")}):
            spec.loader.exec_module(module)
        origin = (125.0, 0.0, -250.0)
        for point in ((0, 0, 0), (150, 42.5, -180), (-20.25, 3.1, 900.75)):
            blender = module.unity_to_blender(point, origin)
            restored = module.blender_to_unity(blender, origin)
            for actual, expected in zip(restored, point):
                self.assertAlmostEqual(expected, actual, places=9)


class MeshTests(unittest.TestCase):
    def test_total_index_cap_applies_across_material_batches(self):
        from tools.phase2.mesh import MeshAccumulator, ASPHALT, LANE
        mesh = MeshAccumulator()
        points = ((0, 0, 0), (1, 0, 0), (0, 0, 1), (3, 0, 0), (4, 0, 0), (3, 0, 1))
        ids = [mesh.vertex(point, (0, 1, 0), (0, 0)) for point in points]
        with patch("tools.phase2.mesh.MAX_INDICES", 6):
            mesh.triangle(ASPHALT, ids[0], ids[1], ids[2], (0, 1, 0))
            mesh.triangle(LANE, ids[3], ids[4], ids[5], (0, 1, 0))
            with self.assertRaisesRegex(ValueError, "total index"):
                mesh.triangle(ASPHALT, ids[0], ids[1], ids[2], (0, 1, 0))

    def test_earcut_hole_winding_normals_and_crc(self):
        polygon = Polygon([(0, 0), (10, 0), (10, 10), (0, 10)], [[(3, 3), (3, 7), (7, 7), (7, 3)]])
        mesh = MeshAccumulator()
        extrude_polygon(mesh, polygon, 20.0, 0.0, 0, storefront=False)
        payload = mesh.to_bytes()
        parsed = read_mesh_bytes(payload)
        self.assertGreater(parsed["vertex_count"], 20)
        positions, normals, indices = parsed["positions"], parsed["normals"], parsed["indices"]
        for offset in range(0, len(indices), 3):
            ia, ib, ic = (indices[offset + k] * 3 for k in range(3))
            u = [positions[ib + k] - positions[ia + k] for k in range(3)]
            v = [positions[ic + k] - positions[ia + k] for k in range(3)]
            cross = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
            self.assertGreater(sum(cross[k] * normals[ia + k] for k in range(3)), 0)
        corrupted = bytearray(payload)
        corrupted[-6] ^= 0x40
        with self.assertRaisesRegex(ValueError, "CRC32"):
            read_mesh_bytes(bytes(corrupted))

    def test_mesh_rejects_truncation_and_out_of_range_index(self):
        mesh = MeshAccumulator()
        extrude_polygon(mesh, box(0, 0, 2, 2), 8, 0, 0, False)
        payload = mesh.to_bytes()
        with self.assertRaises(ValueError):
            read_mesh_bytes(payload[:-3])
        # First index follows header + positions/normals/uv + one submesh descriptor.
        parsed = read_mesh_bytes(payload)
        offset = 24 + parsed["vertex_count"] * 32 + len(parsed["submeshes"]) * 16
        invalid = bytearray(payload)
        struct.pack_into("<I", invalid, offset, parsed["vertex_count"] + 10)
        struct.pack_into("<I", invalid, len(invalid) - 4, __import__("zlib").crc32(invalid[:-4]) & 0xFFFFFFFF)
        with self.assertRaisesRegex(ValueError, "outside"):
            read_mesh_bytes(bytes(invalid))


class CompilerTests(unittest.TestCase):
    def compile(self, directory):
        output = Path(directory) / "region"
        manifest = compile_city(CONFIG, FIXTURES / "times_square_buildings.geojson", FIXTURES / "times_square_streets.geojson", output)
        verify_output(output)
        return output, manifest

    def test_real_fixture_compile_is_deterministic_and_preserves_official_heights(self):
        with tempfile.TemporaryDirectory() as a, tempfile.TemporaryDirectory() as b:
            out_a, manifest_a = self.compile(a)
            out_b, manifest_b = self.compile(b)
            self.assertEqual((out_a / "manifest.json").read_bytes(), (out_b / "manifest.json").read_bytes())
            for tile in manifest_a["tiles"]:
                for record in tile["files"].values():
                    self.assertEqual((out_a / record["path"]).read_bytes(), (out_b / record["path"]).read_bytes())
            self.assertEqual(10, manifest_a["statistics"]["compiled_buildings"])
            self.assertEqual(19, manifest_a["statistics"]["compiled_street_segments"])
            self.assertEqual(4, len(manifest_a["tiles"]))
            self.assertEqual(3, len(manifest_a["mission"]["enemy_spawns"]))
            self.assertFalse(manifest_a["complete_official_extract"])
            buildings = json.loads((out_a / "buildings.json").read_text())["buildings"]
            lyceum = next(item for item in buildings if item["doitt_id"] == 3925)
            americas = next(item for item in buildings if item["doitt_id"] == 47073)
            self.assertAlmostEqual(99.56 * FEET_TO_METRES, lyceum["roof_height_above_ground_m"], places=3)
            self.assertAlmostEqual(664.21 * FEET_TO_METRES, americas["roof_height_above_ground_m"], places=3)
            self.assertLess(manifest_a["statistics"]["collision_triangles"], manifest_a["statistics"]["lod0_triangles"])

    def test_filters_demolished_placeholder_tunnel_and_duplicate_ids(self):
        with tempfile.TemporaryDirectory() as directory:
            source = json.loads((FIXTURES / "times_square_buildings.geojson").read_text())
            placeholder = copy.deepcopy(source["features"][0])
            placeholder["properties"].update(doitt_id="900001", feature_code="1003")
            demolished = copy.deepcopy(source["features"][0])
            demolished["properties"].update(doitt_id="900002", last_status_type="Marked For Demolition")
            duplicate = copy.deepcopy(source["features"][0])
            source["features"].extend([placeholder, demolished, duplicate])
            buildings = Path(directory) / "b.geojson"
            buildings.write_text(json.dumps(source))
            streets = json.loads((FIXTURES / "times_square_streets.geojson").read_text())
            tunnel = copy.deepcopy(streets["features"][0])
            tunnel["properties"].update(physicalid="tunnel", rw_type="4")
            grade_separated = copy.deepcopy(streets["features"][0])
            grade_separated["properties"].update(physicalid="bridge", from_level_code="15", to_level_code="15")
            streets["features"].extend([tunnel, grade_separated])
            street_path = Path(directory) / "s.geojson"
            street_path.write_text(json.dumps(streets))
            manifest = compile_city(CONFIG, buildings, street_path, Path(directory) / "out")
            self.assertEqual(10, manifest["statistics"]["compiled_buildings"])
            self.assertEqual(1, manifest["statistics"]["skipped_invalid_or_duplicate_id"])
            self.assertEqual(2, manifest["statistics"]["skipped_inactive_building"])
            self.assertEqual(19, manifest["statistics"]["compiled_street_segments"])
            self.assertEqual(1, manifest["statistics"]["skipped_grade_separated_street"])

    def test_road_only_tile_missing_height_flag_and_hero_override_roundtrip(self):
        from tools.phase2.register_hero import main as register_hero
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            buildings = json.loads((FIXTURES / "times_square_buildings.geojson").read_text())
            buildings["features"][0]["properties"]["height_roof"] = None
            building_path = folder / "buildings.geojson"
            building_path.write_text(json.dumps(buildings))
            streets = json.loads((FIXTURES / "times_square_streets.geojson").read_text())
            projection = LocalProjection(Origin(40.758, -73.985, 29.0))
            streets["features"].append({
                "type": "Feature",
                "geometry": {"type": "MultiLineString", "coordinates": [[
                    list(projection.unproject(-295, 250)), list(projection.unproject(-205, 290)),
                ]]},
                "properties": {"physicalid": "road-only-test", "rw_type": "1", "status": "2", "streetwidth": "30", "trafdir": "TW"},
            })
            street_path = folder / "streets.geojson"
            street_path.write_text(json.dumps(streets))
            config = dict(CONFIG, region_size_m=660)
            output = folder / "region"
            manifest = compile_city(config, building_path, street_path, output)
            road_only = next(tile for tile in manifest["tiles"] if tile["grid"] == [-1, 1])
            self.assertNotIn("lod0", road_only["files"])
            self.assertIn("surface", road_only["files"])
            self.assertEqual(1, manifest["statistics"]["estimated_heights"])
            metadata = json.loads((output / "buildings.json").read_text())["buildings"]
            self.assertTrue(next(item for item in metadata if item["doitt_id"] == 3925)["height_estimated"])

            self.assertLessEqual(len(manifest["tiles"]), 9)
            self.assertTrue(all(-1 <= tile["grid"][0] <= 1 and -1 <= tile["grid"][1] <= 1 for tile in manifest["tiles"]))
            # Use a building-bearing tile for the Blender override registration gate.
            building_tile = next(tile for tile in manifest["tiles"] if "lod0" in tile["files"])
            tile_id = building_tile["id"]
            original_manifest = (output / "manifest.json").read_bytes()
            source_mesh = output / building_tile["files"]["lod0"]["path"]
            self.assertEqual(0, register_hero(["--region", str(output), "--tile", tile_id, "--mesh", str(source_mesh)]))
            overridden = verify_output(output)
            self.assertIn("hero", next(tile for tile in overridden["tiles"] if tile["id"] == tile_id)["files"])
            self.assertGreater(overridden["statistics"]["mesh_payload_bytes"], manifest["statistics"]["mesh_payload_bytes"])
            self.assertEqual(0, register_hero(["--region", str(output), "--tile", tile_id, "--mesh", str(source_mesh), "--remove"]))
            self.assertEqual(original_manifest, (output / "manifest.json").read_bytes())

    def test_atomic_streaming_assets_sync_stays_out_of_source_tree(self):
        from tools.phase2.sync_region import sync_region
        with tempfile.TemporaryDirectory() as directory:
            output, _ = self.compile(directory)
            fake_root = Path(directory) / "repo"
            with patch("tools.phase2.sync_region.ROOT", fake_root):
                destination, size = sync_region(output, "times-square")
                self.assertGreater(size, 50000)
                self.assertEqual((output / "manifest.json").read_bytes(), (destination / "manifest.json").read_bytes())
                sync_region(output, "times-square")
                verify_output(destination)
                self.assertEqual([], list(destination.parent.glob(".*.staging")))
                self.assertEqual([], list(destination.parent.glob(".*.backup")))
                with self.assertRaisesRegex(ValueError, "non-nested"):
                    sync_region(destination.parent, "times-square")


class DownloaderTests(unittest.TestCase):
    def test_query_cache_validates_hash_and_reuses_official_geojson(self):
        bbox = BBox(40.757, -73.987, 40.759, -73.983)
        payload = (FIXTURES / "times_square_buildings.geojson").read_bytes()
        with tempfile.TemporaryDirectory() as directory:
            cache = Path(directory)
            data_path, manifest_path = cache_paths(cache, "buildings", bbox)
            data_path.parent.mkdir(parents=True)
            data_path.write_bytes(payload)
            manifest_path.write_text(json.dumps({"sha256": hashlib.sha256(payload).hexdigest()}))
            with patch("tools.phase2.download_nyc.urlopen", side_effect=AssertionError("network should not be used")):
                actual, _ = download_source("buildings", bbox, cache)
            self.assertEqual(data_path, actual)
            validate_collection(json.loads(payload), bbox, "buildings")

    def test_mocked_soda_pagination_and_reproducible_manifest(self):
        from urllib.parse import parse_qs, urlparse
        bbox = BBox(40.757, -73.987, 40.759, -73.983)
        source = json.loads((FIXTURES / "times_square_buildings.geojson").read_text())
        requested = []

        class Response:
            def __init__(self, value):
                self.value = value
                self.headers = {"Last-Modified": "Tue, 01 Dec 2026 00:00:00 GMT"}
            def __enter__(self): return self
            def __exit__(self, *args): return False
            def read(self): return json.dumps(self.value).encode()

        def fake_urlopen(request, timeout):
            params = parse_qs(urlparse(request.full_url).query)
            self.assertEqual("secret-test-token", request.headers.get("X-app-token"))
            requested.append(request.full_url)
            offset = int(params["$offset"][0])
            page = source["features"][offset:offset + 2]
            return Response({"type": "FeatureCollection", "features": page})

        with tempfile.TemporaryDirectory() as directory:
            with patch("tools.phase2.download_nyc.MAX_PAGE", 2), patch("tools.phase2.download_nyc.urlopen", fake_urlopen), patch.dict("os.environ", {"NYC_APP_TOKEN": "secret-test-token"}):
                data_path, manifest_path = download_source("buildings", bbox, Path(directory), refresh=True)
            manifest = json.loads(manifest_path.read_text())
            self.assertEqual(10, manifest["feature_count"])
            self.assertEqual(6, len(manifest["query_urls"]))  # Five full pages plus the terminal empty page.
            self.assertEqual(hashlib.sha256(data_path.read_bytes()).hexdigest(), manifest["sha256"])
            self.assertIn("base_bbl", requested[0])
            self.assertIn("intersects", requested[0])


if __name__ == "__main__":
    unittest.main()
