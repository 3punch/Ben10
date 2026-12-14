using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [Serializable] public sealed class RoadGridData { public float[] positions; public float width; }
    [Serializable] public sealed class BroadwayData { public float ax, az, bx, bz, width; }
    [Serializable] public sealed class PlayerSpawnData { public float x, y, z, yaw; }
    [Serializable] public sealed class BeaconData { public float x, y, z; }
    [Serializable] public sealed class EnemySpawnData { public float x, y, z, patrolRadius; }

    [Serializable]
    public sealed class BuildingData
    {
        public string id;
        public float x, z, width, depth, height;
        public int style;
        public bool hero;
        public bool parapet;
    }

    [Serializable]
    public sealed class SignData
    {
        public string buildingId;
        public float x, y, z, width, height, yaw;
        public string text;
        public int palette;
    }

    [Serializable] public sealed class LampData { public float x, z, yaw; }

    [Serializable]
    public sealed class PropData
    {
        public string type;
        public float x, y, z, yaw, width, depth, height;
        public bool solid;
    }

    [Serializable]
    public sealed class RoofPropData
    {
        public string type, buildingId;
        public float x, y, z, yaw, scale;
    }

    [Serializable]
    public sealed class SkylineData
    {
        public float x, z, width, depth, height;
        public int style;
    }

    [Serializable]
    public sealed class CityLayoutData
    {
        public int schemaVersion;
        public string id;
        public string title;
        public string notice;
        public int seed;
        public float playableSize;
        public float rotationDegrees;
        public float plazaRadius;
        public RoadGridData avenues;
        public RoadGridData streets;
        public BroadwayData broadway;
        public PlayerSpawnData playerSpawn;
        public BeaconData beacon;
        public EnemySpawnData[] enemySpawns;
        public BuildingData[] buildings;
        public SignData[] signs;
        public LampData[] lamps;
        public PropData[] props;
        public RoofPropData[] roofProps;
        public SkylineData[] skyline;

        public Quaternion Rotation => Quaternion.Euler(0f, rotationDegrees, 0f);

        public static CityLayoutData Load()
        {
            TextAsset asset = Resources.Load<TextAsset>("PhaseZero/city_layout");
            if (asset == null)
                throw new InvalidOperationException("Missing Resources/PhaseZero/city_layout.json");
            CityLayoutData data = JsonUtility.FromJson<CityLayoutData>(asset.text);
            data.Validate();
            return data;
        }

        public void Validate()
        {
            if (schemaVersion != 1)
                throw new InvalidOperationException($"Unsupported city layout schema {schemaVersion}.");
            if (playableSize < 100f || buildings == null || buildings.Length == 0)
                throw new InvalidOperationException("City layout has no playable buildings.");
            if (enemySpawns == null || enemySpawns.Length == 0 || playerSpawn == null || beacon == null)
                throw new InvalidOperationException("City layout is missing gameplay spawns.");
            if (signs == null || lamps == null || props == null || roofProps == null || skyline == null)
                throw new InvalidOperationException("City layout contains a null collection.");
        }

        public Vector3 LocalToWorld(Vector3 local)
        {
            return Rotation * local;
        }

        public Vector3 WorldToLocal(Vector3 world)
        {
            return Quaternion.Inverse(Rotation) * world;
        }

        public Vector3 PlayerSpawnWorld => LocalToWorld(new Vector3(playerSpawn.x, playerSpawn.y, playerSpawn.z));
        public Vector3 BeaconWorld => LocalToWorld(new Vector3(beacon.x, beacon.y, beacon.z));
    }
}
