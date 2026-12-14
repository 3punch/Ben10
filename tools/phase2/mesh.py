"""Deterministic extrusion, earcut roof/road triangulation and B10P2MSH v1 I/O."""
from __future__ import annotations

from array import array
from dataclasses import dataclass
import math
from pathlib import Path
import struct
import sys
import zlib

from .geo import signed_area_xz

MAGIC = b"B10P2MSH"
VERSION = 1
HEADER = struct.Struct("<8sIIII")
SUBMESH = struct.Struct("<IIII")
# Material IDs map to PhaseZeroAssets in Unity.
FACADE_0, FACADE_1, FACADE_2, FACADE_3 = 0, 1, 2, 3
ROOF, ASPHALT, LANE, SIDEWALK, STOREFRONT = 4, 5, 6, 7, 8
MAX_VERTICES = 500_000
MAX_INDICES = 3_000_000


def _geo_modules():
    try:
        import numpy as np
        import mapbox_earcut
        from shapely.geometry.polygon import orient
    except ImportError as exc:
        raise RuntimeError(
            "Phase Two geometry dependencies are missing. Run "
            "python -m pip install -r tools/requirements-phase2.txt"
        ) from exc
    return np, mapbox_earcut, orient


def clean_ring(ring, epsilon: float = 0.02) -> list[tuple[float, float]]:
    result: list[tuple[float, float]] = []
    for point in ring:
        p = (float(point[0]), float(point[1]))
        if not math.isfinite(p[0]) or not math.isfinite(p[1]):
            continue
        if not result or math.hypot(p[0] - result[-1][0], p[1] - result[-1][1]) >= epsilon:
            result.append(p)
    if len(result) > 1 and math.hypot(result[0][0] - result[-1][0], result[0][1] - result[-1][1]) < epsilon:
        result.pop()
    return result


@dataclass
class SubmeshInfo:
    first_index: int
    index_count: int
    material: int
    flags: int


class MeshAccumulator:
    def __init__(self):
        self.positions: list[tuple[float, float, float]] = []
        self.normals: list[tuple[float, float, float]] = []
        self.uvs: list[tuple[float, float]] = []
        self.by_material: dict[int, list[int]] = {}

    @property
    def index_count(self) -> int:
        return sum(len(v) for v in self.by_material.values())

    @property
    def triangle_count(self) -> int:
        return self.index_count // 3

    def vertex(self, position, normal, uv) -> int:
        index = len(self.positions)
        if index >= MAX_VERTICES:
            raise ValueError(f"Tile exceeds vertex safety budget ({MAX_VERTICES})")
        self.positions.append(tuple(float(v) for v in position))
        self.normals.append(tuple(float(v) for v in normal))
        self.uvs.append((float(uv[0]), float(uv[1])))
        return index

    def triangle(self, material: int, a: int, b: int, c: int, expected_normal) -> None:
        pa, pb, pc = self.positions[a], self.positions[b], self.positions[c]
        u = (pb[0] - pa[0], pb[1] - pa[1], pb[2] - pa[2])
        v = (pc[0] - pa[0], pc[1] - pa[1], pc[2] - pa[2])
        cross = (
            u[1] * v[2] - u[2] * v[1],
            u[2] * v[0] - u[0] * v[2],
            u[0] * v[1] - u[1] * v[0],
        )
        if sum(x * x for x in cross) < 1e-14:
            return
        if sum(cross[i] * expected_normal[i] for i in range(3)) < 0.0:
            b, c = c, b
        target = self.by_material.setdefault(material, [])
        if self.index_count + 3 > MAX_INDICES:
            raise ValueError(f"Tile exceeds total index safety budget ({MAX_INDICES})")
        target.extend((a, b, c))

    def quad(self, material: int, points, normal, uvs) -> None:
        ids = [self.vertex(p, normal, uv) for p, uv in zip(points, uvs)]
        self.triangle(material, ids[0], ids[1], ids[2], normal)
        self.triangle(material, ids[0], ids[2], ids[3], normal)

    def roof(self, rings, y: float, material: int = ROOF) -> None:
        np, earcut, _ = _geo_modules()
        cleaned = [clean_ring(ring) for ring in rings]
        cleaned = [ring for ring in cleaned if len(ring) >= 3 and abs(signed_area_xz(ring)) > 0.05]
        if not cleaned:
            return
        flat = [point for ring in cleaned for point in ring]
        ends = []
        total = 0
        for ring in cleaned:
            total += len(ring)
            ends.append(total)
        vertices = np.asarray(flat, dtype=np.float64)
        triangles = earcut.triangulate_float64(vertices, np.asarray(ends, dtype=np.uint32))
        ids = [self.vertex((x, y, z), (0.0, 1.0, 0.0), (x / 4.0, z / 4.0)) for x, z in flat]
        for offset in range(0, len(triangles), 3):
            self.triangle(
                material,
                ids[int(triangles[offset])],
                ids[int(triangles[offset + 1])],
                ids[int(triangles[offset + 2])],
                (0.0, 1.0, 0.0),
            )

    def submeshes(self) -> list[SubmeshInfo]:
        result = []
        first = 0
        for material in sorted(self.by_material):
            count = len(self.by_material[material])
            if count:
                result.append(SubmeshInfo(first, count, material, 1 if material <= ROOF else 0))
                first += count
        return result

    def to_bytes(self) -> bytes:
        if not self.positions or not self.submeshes():
            raise ValueError("Cannot write an empty mesh")
        submeshes = self.submeshes()
        index_count = sum(s.index_count for s in submeshes)
        header = HEADER.pack(MAGIC, VERSION, len(self.positions), index_count, len(submeshes))
        chunks = [header]
        for values, width in ((self.positions, 3), (self.normals, 3), (self.uvs, 2)):
            data = array("f", (component for value in values for component in value[:width]))
            if sys.byteorder != "little":
                data.byteswap()
            chunks.append(data.tobytes())
        chunks.extend(SUBMESH.pack(s.first_index, s.index_count, s.material, s.flags) for s in submeshes)
        indices = array("I", (index for material in sorted(self.by_material) for index in self.by_material[material]))
        if sys.byteorder != "little":
            indices.byteswap()
        chunks.append(indices.tobytes())
        body = b"".join(chunks)
        return body + struct.pack("<I", zlib.crc32(body) & 0xFFFFFFFF)

    def write(self, path: Path) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(self.to_bytes())


def read_mesh_bytes(payload: bytes, validate_crc: bool = True) -> dict:
    if len(payload) < HEADER.size + 4:
        raise ValueError("Truncated B10P2MSH header")
    magic, version, vertex_count, index_count, submesh_count = HEADER.unpack_from(payload)
    if magic != MAGIC or version != VERSION:
        raise ValueError("Unsupported B10P2MSH magic/version")
    if not (0 < vertex_count <= MAX_VERTICES and 0 < index_count <= MAX_INDICES and index_count % 3 == 0):
        raise ValueError("Mesh counts violate safety limits")
    if not (0 < submesh_count <= 12):
        raise ValueError("Invalid submesh count")
    expected = HEADER.size + vertex_count * 32 + submesh_count * SUBMESH.size + index_count * 4 + 4
    if len(payload) != expected:
        raise ValueError(f"Mesh byte length mismatch: expected {expected}, got {len(payload)}")
    if validate_crc:
        expected_crc = struct.unpack_from("<I", payload, len(payload) - 4)[0]
        if (zlib.crc32(payload[:-4]) & 0xFFFFFFFF) != expected_crc:
            raise ValueError("Mesh CRC32 mismatch")
    offset = HEADER.size

    def read_floats(count):
        nonlocal offset
        values = array("f")
        values.frombytes(payload[offset:offset + count * 4])
        if sys.byteorder != "little":
            values.byteswap()
        offset += count * 4
        return values

    positions = read_floats(vertex_count * 3)
    normals = read_floats(vertex_count * 3)
    uvs = read_floats(vertex_count * 2)
    submeshes = []
    cursor = 0
    for _ in range(submesh_count):
        first, count, material, flags = SUBMESH.unpack_from(payload, offset)
        offset += SUBMESH.size
        if first != cursor or count % 3 or first + count > index_count or material > STOREFRONT:
            raise ValueError("Malformed submesh descriptor")
        cursor += count
        submeshes.append(SubmeshInfo(first, count, material, flags))
    if cursor != index_count:
        raise ValueError("Submeshes do not cover index buffer")
    indices = array("I")
    indices.frombytes(payload[offset:offset + index_count * 4])
    if sys.byteorder != "little":
        indices.byteswap()
    if any(index >= vertex_count for index in indices):
        raise ValueError("Index outside vertex buffer")
    return {
        "vertex_count": vertex_count,
        "index_count": index_count,
        "positions": positions,
        "normals": normals,
        "uvs": uvs,
        "submeshes": submeshes,
        "indices": indices,
    }


def _polygon_parts(geometry):
    if geometry.is_empty:
        return
    if geometry.geom_type == "Polygon":
        yield geometry
    elif hasattr(geometry, "geoms"):
        for child in geometry.geoms:
            yield from _polygon_parts(child)


def extrude_polygon(accumulator: MeshAccumulator, polygon, roof_y: float, ground_y: float,
                    style: int, storefront: bool = True) -> None:
    _, _, orient = _geo_modules()
    bottom = min(-0.5, ground_y - 0.5)
    if polygon.is_empty or polygon.area < 1.0 or roof_y - bottom < 3.0:
        return
    polygon = orient(polygon, sign=1.0)
    rings = [list(polygon.exterior.coords)] + [list(ring.coords) for ring in polygon.interiors]
    material = max(FACADE_0, min(FACADE_3, style))
    for ring_index, raw_ring in enumerate(rings):
        ring = clean_ring(raw_ring)
        if len(ring) < 3:
            continue
        orientation = 1.0 if signed_area_xz(ring) > 0.0 else -1.0
        distance = 0.0
        shop_bottom = max(0.2, ground_y + 0.2)
        shop_top = min(roof_y - 0.2, ground_y + 4.1)
        for i, p0 in enumerate(ring):
            p1 = ring[(i + 1) % len(ring)]
            dx, dz = p1[0] - p0[0], p1[1] - p0[1]
            length = math.hypot(dx, dz)
            if length < 0.02:
                continue
            outward = (orientation * dz / length, 0.0, -orientation * dx / length)
            u0, u1 = distance / 14.0, (distance + length) / 14.0
            distance += length
            a = (p0[0], bottom, p0[1])
            b = (p1[0], bottom, p1[1])
            c = (p1[0], roof_y, p1[1])
            d = (p0[0], roof_y, p0[1])
            accumulator.quad(
                material, (a, b, c, d), outward,
                ((u0, bottom / 28.0), (u1, bottom / 28.0), (u1, roof_y / 28.0), (u0, roof_y / 28.0)),
            )
            if storefront and ring_index == 0 and roof_y > 8.0 and shop_top > shop_bottom:
                offset = 0.03
                q0 = (p0[0] + outward[0] * offset, p0[1] + outward[2] * offset)
                q1 = (p1[0] + outward[0] * offset, p1[1] + outward[2] * offset)
                su0, su1 = (distance - length) / 12.0, distance / 12.0
                accumulator.quad(
                    STOREFRONT,
                    ((q0[0], shop_bottom, q0[1]), (q1[0], shop_bottom, q1[1]),
                     (q1[0], shop_top, q1[1]), (q0[0], shop_top, q0[1])),
                    outward, ((su0, 0.0), (su1, 0.0), (su1, 1.0), (su0, 1.0)),
                )
    accumulator.roof(rings, roof_y)


def extrude_geometry(accumulator: MeshAccumulator, geometry, roof_y: float, ground_y: float,
                     style: int, storefront: bool = True) -> int:
    count = 0
    for polygon in _polygon_parts(geometry):
        extrude_polygon(accumulator, polygon, roof_y, ground_y, style, storefront)
        count += 1
    return count


def add_flat_geometry(accumulator: MeshAccumulator, geometry, y: float, material: int) -> None:
    for polygon in _polygon_parts(geometry):
        if polygon.area < 0.05:
            continue
        rings = [list(polygon.exterior.coords)] + [list(ring.coords) for ring in polygon.interiors]
        accumulator.roof(rings, y, material)
