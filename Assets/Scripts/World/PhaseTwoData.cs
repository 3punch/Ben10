using System;
using System.IO;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [Serializable]
    public sealed class PhaseTwoWorldOptions
    {
        public string regionFolder = "PhaseTwo/times-square-sample";
    }

    [Serializable] public sealed class PhaseTwoFileData
    {
        public string path;
        public int bytes;
        public string sha256;
        public int vertices;
        public int triangles;
    }

    [Serializable] public sealed class PhaseTwoTileFiles
    {
        public PhaseTwoFileData lod0;
        public PhaseTwoFileData lod1;
        public PhaseTwoFileData collision;
        public PhaseTwoFileData hero;
        public PhaseTwoFileData surface;
    }

    [Serializable] public sealed class PhaseTwoTileData
    {
        public string id;
        public int[] grid;
        public float[] center;
        public float[] bounds_min;
        public float[] bounds_max;
        public long[] building_ids;
        public PhaseTwoTileFiles files;

        public Bounds WorldBounds
        {
            get
            {
                Bounds bounds = new Bounds(DataVector(bounds_min), Vector3.zero);
                bounds.Encapsulate(DataVector(bounds_max));
                bounds.Expand(2f);
                return bounds;
            }
        }
    }

    [Serializable] public sealed class PhaseTwoStreamingData
    {
        public float load_radius_m = 850f;
        public float collider_radius_m = 550f;
        public float lod0_distance_m = 380f;
        public float far_distance_m = 1550f;
    }

    [Serializable] public sealed class PhaseTwoSpawnData
    {
        public float[] position = { 0f, 1.1f, 0f };
        public float yaw_degrees;
        public string basis;
    }

    [Serializable] public sealed class PhaseTwoEnemySpawn
    {
        public float[] position;
        public float patrol_radius = 2.5f;
    }

    [Serializable] public sealed class PhaseTwoMissionData
    {
        public float[] beacon_position = { 0f, 0f, 40f };
        public PhaseTwoEnemySpawn[] enemy_spawns = Array.Empty<PhaseTwoEnemySpawn>();
    }

    [Serializable] public sealed class PhaseTwoStatistics
    {
        public int compiled_buildings;
        public int compiled_street_segments;
        public int tile_count;
        public long mesh_payload_bytes;
    }

    [Serializable]
    public sealed class PhaseTwoCityManifest
    {
        public int schema;
        public string generator_version;
        public string region_id;
        public bool experimental;
        public bool complete_official_extract;
        public string description;
        public string units;
        public string vertical_accuracy;
        public float region_size_m;
        public float tile_size_m;
        public float[] bounds_min;
        public float[] bounds_max;
        public PhaseTwoStreamingData streaming;
        public PhaseTwoSpawnData spawn;
        public PhaseTwoMissionData mission;
        public string attribution;
        public string payload_set_sha256;
        public PhaseTwoStatistics statistics;
        public PhaseTwoTileData[] tiles;

        public Vector3 SpawnPosition => DataVector(spawn.position);
        public Vector3 BeaconPosition => DataVector(mission.beacon_position);
        public float FarClip => Mathf.Clamp(streaming.far_distance_m + 180f, 700f, 2500f);

        public static PhaseTwoCityManifest Load(string regionFolder)
        {
            if (string.IsNullOrWhiteSpace(regionFolder) || regionFolder.Contains(".."))
                throw new InvalidOperationException("Invalid Phase Two region folder.");
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, regionFolder));
            string streamingRoot = Path.GetFullPath(Application.streamingAssetsPath);
            if (!root.StartsWith(streamingRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Phase Two region must be inside StreamingAssets.");
            string manifestPath = Path.Combine(root, "manifest.json");
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException(
                    "Phase Two city manifest is missing. Compile a region or use Ben10 > Phase Two > Open NYC Sample Scene.",
                    manifestPath);
            if (new FileInfo(manifestPath).Length > 64 * 1024 * 1024)
                throw new InvalidOperationException("Phase Two manifest exceeds 64 MiB safety limit.");
            string json = File.ReadAllText(manifestPath);
            PhaseTwoCityManifest manifest = JsonUtility.FromJson<PhaseTwoCityManifest>(json);
            manifest.Validate(root);
            return manifest;
        }

        public void Validate(string root)
        {
            if (schema != 2 || tiles == null || tiles.Length == 0 || tiles.Length > 16384)
                throw new InvalidOperationException("Unsupported or empty Phase Two city manifest.");
            if (streaming == null || spawn == null || mission == null ||
                region_size_m < 100f || region_size_m > 25000f || tile_size_m < 50f || tile_size_m > 1000f)
                throw new InvalidOperationException("Invalid Phase Two dimensions or streaming settings.");
            if (bounds_min == null || bounds_min.Length != 3 || bounds_max == null || bounds_max.Length != 3)
                throw new InvalidOperationException("Phase Two region bounds are missing.");
            string fullRoot = Path.GetFullPath(root);
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (PhaseTwoTileData tile in tiles)
            {
                if (tile == null || string.IsNullOrEmpty(tile.id) || !ids.Add(tile.id) || tile.files == null ||
                    tile.bounds_min == null || tile.bounds_min.Length != 3 ||
                    tile.bounds_max == null || tile.bounds_max.Length != 3)
                    throw new InvalidOperationException("Malformed Phase Two tile descriptor.");
                if (tile.files.lod0 == null && tile.files.surface == null)
                    throw new InvalidOperationException("A Phase Two tile has neither buildings nor road surface.");
                ValidateFile(fullRoot, tile.files.lod0, true);
                ValidateFile(fullRoot, tile.files.lod1, true);
                ValidateFile(fullRoot, tile.files.collision, true);
                ValidateFile(fullRoot, tile.files.hero, true);
                ValidateFile(fullRoot, tile.files.surface, true);
            }
        }

        public static string ResolvePayloadPath(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("..") ||
                !(relative.StartsWith("tiles/", StringComparison.Ordinal) || relative.StartsWith("heroes/", StringComparison.Ordinal)) ||
                relative.Contains("\\") ||
                !relative.EndsWith(".b10mesh", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unsafe Phase Two payload path.");
            string full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Phase Two payload escapes its region directory.");
            return full;
        }

        public static string FileUri(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

        public string ComputePayloadSetSha256()
        {
            var records = new System.Collections.Generic.List<PhaseTwoFileData>();
            foreach (PhaseTwoTileData tile in tiles)
            {
                foreach (PhaseTwoFileData file in new[] { tile.files.lod0, tile.files.lod1, tile.files.collision, tile.files.hero, tile.files.surface })
                    if (file != null) records.Add(file);
            }
            records.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            using var sha = System.Security.Cryptography.SHA256.Create();
            foreach (PhaseTwoFileData file in records)
            {
                byte[] pathBytes = System.Text.Encoding.UTF8.GetBytes(file.path + "\0");
                byte[] hashBytes = new byte[32];
                for (int i = 0; i < 32; i++) hashBytes[i] = Convert.ToByte(file.sha256.Substring(i * 2, 2), 16);
                sha.TransformBlock(pathBytes, 0, pathBytes.Length, pathBytes, 0);
                sha.TransformBlock(hashBytes, 0, hashBytes.Length, hashBytes, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void ValidateFile(string root, PhaseTwoFileData file, bool optional)
        {
            if (file == null)
            {
                if (!optional) throw new InvalidOperationException("A required Phase Two payload is missing.");
                return;
            }
            ResolvePayloadPath(root, file.path);
            if (file.bytes <= 0 || file.bytes > 64 * 1024 * 1024 || file.vertices <= 0 || file.vertices > 500000 ||
                file.triangles <= 0 || file.triangles > 1000000 ||
                string.IsNullOrEmpty(file.sha256) || file.sha256.Length != 64)
                throw new InvalidOperationException($"Unsafe Phase Two file limits: {file.path}");
        }

        public static Vector3 DataVector(float[] values)
        {
            if (values == null || values.Length != 3)
                throw new InvalidOperationException("Expected a three-component Phase Two vector.");
            return new Vector3(values[0], values[1], values[2]);
        }
    }
}
