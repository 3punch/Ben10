#!/usr/bin/env python3
import json
import math
import unittest

from generate_city_layout import (
    OUTPUT, ROOT, generate_layout, serialize, validate_layout,
    nearest_corner_distance_to_origin,
)


class CityLayoutTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.layout = generate_layout()
        cls.tuning = json.loads((ROOT / "Assets" / "Resources" / "PhaseZero" / "tuning.json").read_text())

    def test_generation_is_deterministic(self):
        self.assertEqual(serialize(self.layout), serialize(generate_layout()))

    def test_checked_in_artifact_matches_generator(self):
        self.assertTrue(OUTPUT.exists())
        self.assertEqual(OUTPUT.read_text(), serialize(self.layout))

    def test_full_layout_validation(self):
        self.assertTrue(validate_layout(self.layout, self.tuning))

    def test_playable_city_is_500_metres(self):
        self.assertEqual(self.layout["playableSize"], 500)
        for building in self.layout["buildings"]:
            self.assertLessEqual(abs(building["x"]) + building["width"] / 2, 250)
            self.assertLessEqual(abs(building["z"]) + building["depth"] / 2, 250)

    def test_combat_plaza_is_open(self):
        for building in self.layout["buildings"]:
            self.assertGreaterEqual(nearest_corner_distance_to_origin(building), 41.9)

    def test_enemy_count_matches_tuning(self):
        self.assertEqual(len(self.layout["enemySpawns"]), self.tuning["mission"]["enemyCount"])

    def test_skyline_has_no_gameplay_spawns(self):
        for building in self.layout["skyline"]:
            self.assertTrue(abs(building["x"]) > 250 or abs(building["z"]) > 250)

    def test_data_and_geometry_fit_phase_zero_budget(self):
        byte_count = len(serialize(self.layout).encode("utf-8"))
        self.assertLess(byte_count, 300_000)
        # Four facades + roof + optional four parapet boxes + storefront band.
        estimated_triangles = sum(26 + (48 if b["parapet"] else 0) for b in self.layout["buildings"])
        self.assertLess(estimated_triangles, 12_000)

    def test_corruption_is_rejected(self):
        broken = json.loads(serialize(self.layout))
        broken["buildings"][0]["x"] = 0
        broken["buildings"][0]["z"] = 0
        with self.assertRaises(ValueError):
            validate_layout(broken, self.tuning)

    def test_spawn_points_have_safe_separation(self):
        player = self.layout["playerSpawn"]
        for enemy in self.layout["enemySpawns"]:
            self.assertGreater(math.hypot(player["x"] - enemy["x"], player["z"] - enemy["z"]), 15)


if __name__ == "__main__":
    unittest.main()
