using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Ben10.PhaseZero.Tests
{
    public sealed class PhaseTwoPipelineTests
    {
        private const string RegionFolder = "PhaseTwo/times-square-sample";

        [Test]
        public void Crc32MatchesStandardCheckVector()
        {
            Assert.AreEqual(0xCBF43926u, PhaseTwoMeshIO.Crc32(Encoding.ASCII.GetBytes("123456789"), 9));
        }

        [Test]
        public void EveryCommittedNycPayloadPassesStrictUnityReader()
        {
            PhaseTwoCityManifest manifest = PhaseTwoCityManifest.Load(RegionFolder);
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, RegionFolder));
            int count = 0;
            foreach (PhaseTwoTileData tile in manifest.tiles)
            {
                foreach (PhaseTwoFileData record in new[] { tile.files.lod0, tile.files.lod1, tile.files.collision, tile.files.hero, tile.files.surface })
                {
                    if (record == null) continue;
                    byte[] bytes = File.ReadAllBytes(PhaseTwoCityManifest.ResolvePayloadPath(root, record.path));
                    Mesh mesh = null;
                    try
                    {
                        mesh = PhaseTwoMeshIO.Read(bytes, record.sha256, tile.id + "_Test", out PhaseTwoSubmesh[] submeshes);
                        Assert.AreEqual(record.vertices, mesh.vertexCount);
                        int triangles = 0;
                        foreach (PhaseTwoSubmesh submesh in submeshes) triangles += submesh.indexCount / 3;
                        Assert.AreEqual(record.triangles, triangles);
                        count++;
                    }
                    finally
                    {
                        if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
                    }
                }
            }
            Assert.AreEqual(16, count);
            Assert.AreEqual(manifest.payload_set_sha256, manifest.ComputePayloadSetSha256());
            Assert.AreEqual(10, manifest.statistics.compiled_buildings);
            Assert.AreEqual(19, manifest.statistics.compiled_street_segments);
        }

        [Test]
        public void CrcAndShaTamperingAreRejected()
        {
            PhaseTwoCityManifest manifest = PhaseTwoCityManifest.Load(RegionFolder);
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, RegionFolder));
            PhaseTwoFileData record = manifest.tiles[0].files.lod0;
            byte[] bytes = File.ReadAllBytes(PhaseTwoCityManifest.ResolvePayloadPath(root, record.path));
            bytes[40] ^= 0x20;
            Assert.Throws<InvalidDataException>(() => PhaseTwoMeshIO.Read(bytes, null, "CrcTamper", out _));
            byte[] valid = File.ReadAllBytes(PhaseTwoCityManifest.ResolvePayloadPath(root, record.path));
            Assert.Throws<InvalidDataException>(() => PhaseTwoMeshIO.Read(valid, new string('0', 64), "ShaTamper", out _));
        }

        [Test]
        public void PayloadPathTraversalIsRejected()
        {
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, RegionFolder));
            Assert.Throws<InvalidOperationException>(() => PhaseTwoCityManifest.ResolvePayloadPath(root, "../secret.b10mesh"));
            Assert.Throws<InvalidOperationException>(() => PhaseTwoCityManifest.ResolvePayloadPath(root, "/absolute/file.b10mesh"));
            Assert.Throws<InvalidOperationException>(() => PhaseTwoCityManifest.ResolvePayloadPath(root, "tiles/not-mesh.txt"));
        }

        [Test]
        public void RoadSurfacesAreSeparateFromShadowedBuildingsAndMissionHasThreeSpawns()
        {
            PhaseTwoCityManifest manifest = PhaseTwoCityManifest.Load(RegionFolder);
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, RegionFolder));
            Assert.AreEqual(3, manifest.mission.enemy_spawns.Length);
            Assert.IsFalse(manifest.complete_official_extract);
            foreach (PhaseTwoTileData tile in manifest.tiles)
            {
                Assert.IsNotNull(tile.files.surface);
                Mesh surface = null;
                try
                {
                    surface = PhaseTwoMeshIO.Read(File.ReadAllBytes(PhaseTwoCityManifest.ResolvePayloadPath(root, tile.files.surface.path)),
                        tile.files.surface.sha256, tile.id + "_SurfaceTest", out PhaseTwoSubmesh[] submeshes);
                    foreach (PhaseTwoSubmesh submesh in submeshes) Assert.AreEqual(0, submesh.flags & 1);
                }
                finally
                {
                    if (surface != null) UnityEngine.Object.DestroyImmediate(surface);
                }
            }
        }
    }
}
