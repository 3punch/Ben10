"""WGS84 <-> local Manhattan-grid coordinates with no native GIS dependency.

Coordinates are projected through an exact ECEF -> ENU tangent frame, then rotated
into Manhattan's grid (avenues aligned to local +Z, 29 degrees east of north).
"""
from __future__ import annotations

from dataclasses import dataclass
import math

WGS84_A = 6378137.0
WGS84_F = 1.0 / 298.257223563
WGS84_E2 = WGS84_F * (2.0 - WGS84_F)
FEET_TO_METRES = 0.3048


@dataclass(frozen=True)
class Origin:
    latitude: float = 40.7580
    longitude: float = -73.9855
    rotation_degrees: float = 29.0
    elevation_feet: float = 0.0


@dataclass(frozen=True)
class BBox:
    south: float
    west: float
    north: float
    east: float

    def overpass(self) -> str:
        return f"{self.south:.7f},{self.west:.7f},{self.north:.7f},{self.east:.7f}"

    def wkt(self) -> str:
        return (
            f"POLYGON(({self.west:.8f} {self.south:.8f},"
            f"{self.east:.8f} {self.south:.8f},"
            f"{self.east:.8f} {self.north:.8f},"
            f"{self.west:.8f} {self.north:.8f},"
            f"{self.west:.8f} {self.south:.8f}))"
        )

    def as_dict(self) -> dict:
        return {"south": self.south, "west": self.west, "north": self.north, "east": self.east}


PRESETS = {
    "times-square": Origin(40.7580, -73.9855, 29.0),
    "midtown": Origin(40.7549, -73.9840, 29.0),
}


def geodetic_to_ecef(latitude: float, longitude: float, height_m: float = 0.0) -> tuple[float, float, float]:
    lat = math.radians(latitude)
    lon = math.radians(longitude)
    sin_lat, cos_lat = math.sin(lat), math.cos(lat)
    sin_lon, cos_lon = math.sin(lon), math.cos(lon)
    n = WGS84_A / math.sqrt(1.0 - WGS84_E2 * sin_lat * sin_lat)
    x = (n + height_m) * cos_lat * cos_lon
    y = (n + height_m) * cos_lat * sin_lon
    z = (n * (1.0 - WGS84_E2) + height_m) * sin_lat
    return x, y, z


def ecef_to_geodetic(x: float, y: float, z: float) -> tuple[float, float, float]:
    longitude = math.atan2(y, x)
    p = math.hypot(x, y)
    latitude = math.atan2(z, p * (1.0 - WGS84_E2))
    height = 0.0
    for _ in range(8):
        sin_lat = math.sin(latitude)
        n = WGS84_A / math.sqrt(1.0 - WGS84_E2 * sin_lat * sin_lat)
        if abs(p) < 1e-9:
            height = abs(z) - n * (1.0 - WGS84_E2)
            latitude = math.copysign(math.pi / 2.0, z)
            break
        height = p / math.cos(latitude) - n
        next_lat = math.atan2(z, p * (1.0 - WGS84_E2 * n / (n + height)))
        if abs(next_lat - latitude) < 1e-13:
            latitude = next_lat
            break
        latitude = next_lat
    sin_lat = math.sin(latitude)
    n = WGS84_A / math.sqrt(1.0 - WGS84_E2 * sin_lat * sin_lat)
    height = p / math.cos(latitude) - n
    return math.degrees(latitude), math.degrees(longitude), height


class LocalProjection:
    def __init__(self, origin: Origin):
        self.origin = origin
        self._ecef_origin = geodetic_to_ecef(origin.latitude, origin.longitude, 0.0)
        self._lat = math.radians(origin.latitude)
        self._lon = math.radians(origin.longitude)
        self._grid = math.radians(origin.rotation_degrees)

    def enu(self, longitude: float, latitude: float, height_m: float = 0.0) -> tuple[float, float, float]:
        x, y, z = geodetic_to_ecef(latitude, longitude, height_m)
        dx, dy, dz = x - self._ecef_origin[0], y - self._ecef_origin[1], z - self._ecef_origin[2]
        sl, cl = math.sin(self._lon), math.cos(self._lon)
        sp, cp = math.sin(self._lat), math.cos(self._lat)
        east = -sl * dx + cl * dy
        north = -sp * cl * dx - sp * sl * dy + cp * dz
        up = cp * cl * dx + cp * sl * dy + sp * dz
        return east, north, up

    def from_enu(self, east: float, north: float, up: float = 0.0) -> tuple[float, float]:
        sl, cl = math.sin(self._lon), math.cos(self._lon)
        sp, cp = math.sin(self._lat), math.cos(self._lat)
        dx = -sl * east - sp * cl * north + cp * cl * up
        dy = cl * east - sp * sl * north + cp * sl * up
        dz = cp * north + sp * up
        x, y, z = self._ecef_origin[0] + dx, self._ecef_origin[1] + dy, self._ecef_origin[2] + dz
        lat, lon, _ = ecef_to_geodetic(x, y, z)
        return lon, lat

    def project(self, longitude: float, latitude: float) -> tuple[float, float]:
        east, north, _ = self.enu(longitude, latitude)
        c, s = math.cos(self._grid), math.sin(self._grid)
        # Inverse Unity RotY(+grid): local +Z follows the avenue heading.
        return east * c - north * s, east * s + north * c

    def unproject(self, x: float, z: float) -> tuple[float, float]:
        c, s = math.cos(self._grid), math.sin(self._grid)
        east = c * x + s * z
        north = -s * x + c * z
        return self.from_enu(east, north)

    def bbox_for_square(self, size_m: float, padding_m: float = 80.0) -> BBox:
        extent = size_m * 0.5 + padding_m
        coordinates = [self.unproject(x, z) for x in (-extent, extent) for z in (-extent, extent)]
        lons, lats = [p[0] for p in coordinates], [p[1] for p in coordinates]
        return BBox(min(lats), min(lons), max(lats), max(lons))


def signed_area_xz(ring) -> float:
    points = list(ring)
    if len(points) < 3:
        return 0.0
    area = 0.0
    for i, p0 in enumerate(points):
        p1 = points[(i + 1) % len(points)]
        area += p0[0] * p1[1] - p1[0] * p0[1]
    return area * 0.5
