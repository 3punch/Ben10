using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    /// <summary>
    /// Time-sliced NYC tile loader with hysteretic LOD, frustum culling and nearby collision.
    /// Buildings remain assigned to one tile so footprints are never split at tile seams.
    /// </summary>
    public sealed class PhaseTwoCityStreamer : MonoBehaviour, IPlayableCity
    {
        private sealed class TileRuntime
        {
            public PhaseTwoTileData data;
            public Bounds bounds;
            public GameObject root;
            public MeshRenderer lod0;
            public MeshRenderer lod1;
            public MeshRenderer surface;
            public MeshCollider collider;
            public MeshCollider surfaceCollider;
            public Mesh lod0Mesh;
            public Mesh lod1Mesh;
            public Mesh surfaceMesh;
            public Mesh collisionMesh;
            public PhaseTwoFileData activeLod0;
            public int requestVersion;
            public int lod = -1;
            public bool renderVisible;
            public bool colliderEnabled;
            public bool Loaded => root != null;
        }

        private readonly Dictionary<string, TileRuntime> tiles = new Dictionary<string, TileRuntime>();
        private readonly HashSet<string> loading = new HashSet<string>();
        private readonly HashSet<string> failed = new HashSet<string>();
        private PhaseTwoCityManifest manifest;
        private PhaseZeroAssets assets;
        private string regionRoot;
        private Material[] palette;
        private Transform focus;
        private Camera viewCamera;
        private CharacterController focusController;
        private BoxCollider groundCollider;
        private float refreshTimer;
        private Plane[] frustum = new Plane[6];
        private bool frustumValid;
        private bool destroyed;

        public int BuildingCount => manifest?.statistics != null ? manifest.statistics.compiled_buildings : 0;
        public int TriangleCount { get; private set; }
        public int ColliderCount { get; private set; }
        public int DistantCount => 0;
        public int LoadedTileCount { get; private set; }
        public string RegionId => manifest != null ? manifest.region_id : "unloaded";
        public PhaseTwoCityManifest Manifest => manifest;

        public void Build(PhaseTwoCityManifest cityManifest, PhaseZeroAssets runtimeAssets, string regionFolder)
        {
            manifest = cityManifest;
            assets = runtimeAssets;
            regionRoot = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, regionFolder));
            name = "PhaseTwo_NYC_" + manifest.region_id;
            palette = new[]
            {
                assets.Facades[0], assets.Facades[1], assets.Facades[2], assets.Facades[3],
                assets.Plaza, assets.Asphalt, assets.LanePaint, assets.Sidewalk, assets.Storefront,
            };
            foreach (PhaseTwoTileData tile in manifest.tiles)
                tiles.Add(tile.id, new TileRuntime { data = tile, bounds = tile.WorldBounds });
            CreateGround();

            Vector3 spawn = manifest.SpawnPosition;
            // Only the spawn neighbourhood blocks startup; farther tiles use the async 3-request budget.
            float initialRadius = Mathf.Min(manifest.streaming.load_radius_m, manifest.tile_size_m * 1.1f);
            foreach (TileRuntime tile in tiles.Values)
            {
                if (HorizontalDistance(tile, spawn) <= initialRadius)
                    LoadImmediate(tile);
            }
            RefreshVisibility();
        }

        public void InitializeFocus(Transform player, Camera camera)
        {
            focus = player;
            viewCamera = camera;
            focusController = player.GetComponent<CharacterController>();
            RefreshVisibility();
        }

        private void CreateGround()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "NYC_StreetDatum_GroundCollision";
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(manifest.region_size_m, 1f, manifest.region_size_m);
            ground.GetComponent<MeshRenderer>().sharedMaterial = assets.Sidewalk;
            ground.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            groundCollider = ground.GetComponent<BoxCollider>();
        }

        private void Update()
        {
            if (manifest == null || focus == null || destroyed) return;
            refreshTimer -= Time.unscaledDeltaTime;
            if (refreshTimer <= 0f)
            {
                refreshTimer = 0.2f;
                Vector3 predicted = focus.position;
                if (focusController != null) predicted += focusController.velocity * 1.5f;

                int activeLoads = loading.Count;
                foreach (TileRuntime tile in tiles.Values)
                {
                    float distance = HorizontalDistance(tile, predicted);
                    if (!tile.Loaded && !loading.Contains(tile.data.id) && !failed.Contains(tile.data.id) &&
                        distance <= manifest.streaming.load_radius_m && activeLoads < 3)
                    {
                        loading.Add(tile.data.id);
                        activeLoads++;
                        StartCoroutine(LoadAsync(tile));
                    }
                    else if ((tile.Loaded || loading.Contains(tile.data.id)) &&
                             distance > manifest.streaming.load_radius_m * 1.28f &&
                             HorizontalDistance(tile, focus.position) > manifest.streaming.load_radius_m * 1.2f)
                    {
                        Unload(tile);
                    }
                }
            }
            // Camera rotation and LOD stay responsive; only IO scheduling is throttled to 5 Hz.
            RefreshVisibility();
        }

        private IEnumerator LoadAsync(TileRuntime tile)
        {
            int version = ++tile.requestVersion;
            PhaseTwoFileData[] records = { tile.data.files.lod0, tile.data.files.lod1, tile.data.files.collision, tile.data.files.hero, tile.data.files.surface };
            byte[][] buffers = new byte[5][];
            // Requests run sequentially (maximum three tiles in flight) to bound memory and IO spikes.
            for (int i = 0; i < records.Length; i++)
            {
                if (records[i] == null) continue;
                string path = PhaseTwoCityManifest.ResolvePayloadPath(regionRoot, records[i].path);
                using (UnityWebRequest request = UnityWebRequest.Get(PhaseTwoCityManifest.FileUri(path)))
                {
                    yield return request.SendWebRequest();
                    if (version != tile.requestVersion || destroyed) yield break;
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        FailTile(tile, request.error);
                        yield break;
                    }
                    buffers[i] = request.downloadHandler.data;
                }
            }
            if (destroyed || version != tile.requestVersion || !tiles.ContainsKey(tile.data.id))
            {
                loading.Remove(tile.data.id);
                yield break;
            }
            try
            {
                CreateFromBuffers(tile, buffers);
                loading.Remove(tile.data.id);
            }
            catch (System.Exception exception)
            {
                FailTile(tile, exception.Message);
            }
        }

        private void LoadImmediate(TileRuntime tile)
        {
            if (tile.Loaded) return;
            byte[][] buffers = new byte[5][];
            PhaseTwoFileData[] records = { tile.data.files.lod0, tile.data.files.lod1, tile.data.files.collision, tile.data.files.hero, tile.data.files.surface };
            for (int i = 0; i < records.Length; i++)
            {
                if (records[i] == null) continue;
                string path = PhaseTwoCityManifest.ResolvePayloadPath(regionRoot, records[i].path);
                buffers[i] = File.ReadAllBytes(path);
            }
            CreateFromBuffers(tile, buffers);
        }

        private void CreateFromBuffers(TileRuntime tile, byte[][] buffers)
        {
            Unload(tile);
            CreateTileShell(tile);
            tile.activeLod0 = tile.data.files.hero != null && buffers[3] != null ? tile.data.files.hero : tile.data.files.lod0;
            if (tile.activeLod0 != null)
                AttachMesh(tile, 0, tile.activeLod0, tile.activeLod0 == tile.data.files.hero ? buffers[3] : buffers[0]);
            if (tile.data.files.lod1 != null && buffers[1] != null)
                AttachMesh(tile, 1, tile.data.files.lod1, buffers[1]);
            if (tile.data.files.surface != null && buffers[4] != null)
                AttachSurface(tile, buffers[4]);
            if (tile.data.files.collision != null && buffers[2] != null)
            {
                tile.collisionMesh = PhaseTwoMeshIO.Read(buffers[2], tile.data.files.collision.sha256,
                    tile.data.id + "_Collision", out _);
                tile.collider.sharedMesh = tile.collisionMesh;
            }
            tile.lod = -1;
        }

        private void CreateTileShell(TileRuntime tile)
        {
            tile.root = new GameObject(tile.data.id);
            tile.root.transform.SetParent(transform, false);
            GameObject colliderObject = new GameObject(tile.data.id + "_Collision");
            colliderObject.transform.SetParent(tile.root.transform, false);
            tile.collider = colliderObject.AddComponent<MeshCollider>();
        }

        private void AttachMesh(TileRuntime tile, int level, PhaseTwoFileData record, byte[] bytes)
        {
            Mesh mesh = PhaseTwoMeshIO.Read(bytes, record.sha256, tile.data.id + "_LOD" + level, out PhaseTwoSubmesh[] submeshes);
            GameObject item = new GameObject(tile.data.id + "_LOD" + level);
            item.transform.SetParent(tile.root.transform, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = item.AddComponent<MeshRenderer>();
            var materials = new Material[submeshes.Length];
            bool buildingGeometry = false;
            for (int i = 0; i < submeshes.Length; i++)
            {
                materials[i] = palette[submeshes[i].material];
                buildingGeometry |= (submeshes[i].flags & 1) != 0;
            }
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = buildingGeometry ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            if (level == 0) { tile.lod0 = renderer; tile.lod0Mesh = mesh; }
            else { tile.lod1 = renderer; tile.lod1Mesh = mesh; }
        }

        private void AttachSurface(TileRuntime tile, byte[] bytes)
        {
            PhaseTwoFileData record = tile.data.files.surface;
            Mesh mesh = PhaseTwoMeshIO.Read(bytes, record.sha256, tile.data.id + "_Surface", out PhaseTwoSubmesh[] submeshes);
            GameObject item = new GameObject(tile.data.id + "_RoadSurface");
            item.transform.SetParent(tile.root.transform, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = item.AddComponent<MeshRenderer>();
            var materials = new Material[submeshes.Length];
            for (int i = 0; i < submeshes.Length; i++) materials[i] = palette[submeshes[i].material];
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            tile.surface = renderer;
            tile.surfaceMesh = mesh;
            // Static road/plaza collision matches the visual pavement height exactly.
            tile.surfaceCollider = item.AddComponent<MeshCollider>();
            tile.surfaceCollider.sharedMesh = mesh;
        }

        private void RefreshVisibility()
        {
            if (focus == null) return;
            if (viewCamera != null)
            {
                GeometryUtility.CalculateFrustumPlanes(viewCamera, frustum);
                frustumValid = true;
            }
            TriangleCount = 0;
            ColliderCount = groundCollider != null && groundCollider.enabled ? 1 : 0;
            LoadedTileCount = 0;
            float threshold = manifest.streaming.lod0_distance_m;
            foreach (TileRuntime tile in tiles.Values)
            {
                if (!tile.Loaded) continue;
                LoadedTileCount++;
                Vector3 cameraPosition = viewCamera != null ? viewCamera.transform.position : focus.position;
                float distance = Mathf.Sqrt(tile.bounds.SqrDistance(cameraPosition));
                bool visible = distance <= manifest.streaming.far_distance_m &&
                               (!frustumValid || GeometryUtility.TestPlanesAABB(frustum, tile.bounds));
                bool hasBuildings = tile.lod0 != null || tile.lod1 != null;
                int desiredLod = tile.lod;
                if (!hasBuildings) desiredLod = -1;
                else if (tile.lod0 == null) desiredLod = 1;
                else if (tile.lod1 == null) desiredLod = 0;
                else if (tile.lod < 0) desiredLod = distance <= threshold ? 0 : 1;
                else if (tile.lod == 0 && distance > threshold * 1.12f) desiredLod = 1;
                else if (tile.lod == 1 && distance < threshold * 0.9f) desiredLod = 0;
                tile.lod = desiredLod;
                if (tile.surface != null) tile.surface.enabled = visible;
                if (tile.lod0 != null) tile.lod0.enabled = visible && tile.lod == 0;
                if (tile.lod1 != null) tile.lod1.enabled = visible && tile.lod == 1;
                tile.renderVisible = visible;
                if (visible)
                {
                    PhaseTwoFileData file = tile.lod == 0 ? tile.activeLod0 : tile.lod == 1 ? tile.data.files.lod1 : null;
                    if (file != null) TriangleCount += file.triangles;
                    if (tile.data.files.surface != null) TriangleCount += tile.data.files.surface.triangles;
                }
                bool colliderNear = HorizontalDistance(tile, focus.position) <= manifest.streaming.collider_radius_m;
                bool hasBuildingCollision = tile.collider.sharedMesh != null;
                tile.collider.enabled = colliderNear && hasBuildingCollision;
                tile.colliderEnabled = colliderNear && (hasBuildingCollision || tile.surfaceCollider != null);
                if (tile.collider.enabled) ColliderCount++;
                if (tile.surfaceCollider != null)
                {
                    tile.surfaceCollider.enabled = colliderNear;
                    if (colliderNear) ColliderCount++;
                }
            }
        }

        private float HorizontalDistance(TileRuntime tile, Vector3 position)
        {
            // Stream/collide against the fixed spatial cell, not a tall or off-centre content bounds centroid.
            Vector3 center = new Vector3(tile.data.center[0], 0f, tile.data.center[2]);
            float half = manifest.tile_size_m * 0.5f;
            float dx = Mathf.Max(0f, Mathf.Abs(position.x - center.x) - half);
            float dz = Mathf.Max(0f, Mathf.Abs(position.z - center.z) - half);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void FailTile(TileRuntime tile, string error)
        {
            // A bad later payload must not leave a partially decoded tile or live collider active.
            Unload(tile);
            failed.Add(tile.data.id);
            Debug.LogError($"[PhaseTwo] Tile {tile.data.id} failed validation/load: {error}", this);
        }

        private void Unload(TileRuntime tile)
        {
            tile.requestVersion++;
            loading.Remove(tile.data.id);
            if (tile.root != null) tile.root.SetActive(false);
            if (tile.collider != null) tile.collider.sharedMesh = null;
            if (tile.surfaceCollider != null) tile.surfaceCollider.sharedMesh = null;
            if (tile.lod0Mesh != null) Destroy(tile.lod0Mesh);
            if (tile.lod1Mesh != null) Destroy(tile.lod1Mesh);
            if (tile.surfaceMesh != null) Destroy(tile.surfaceMesh);
            if (tile.collisionMesh != null) Destroy(tile.collisionMesh);
            if (tile.root != null) Destroy(tile.root);
            tile.lod0Mesh = tile.lod1Mesh = tile.surfaceMesh = tile.collisionMesh = null;
            tile.lod0 = tile.lod1 = tile.surface = null;
            tile.collider = null;
            tile.surfaceCollider = null;
            tile.root = null;
            tile.activeLod0 = null;
            tile.lod = -1;
        }

        public Vector3 ClampGameplayPosition(Vector3 worldPosition, float requestedHalfSize, float maxHeight)
        {
            float half = manifest.region_size_m * 0.5f - 2f;
            worldPosition.x = Mathf.Clamp(worldPosition.x, -half, half);
            worldPosition.z = Mathf.Clamp(worldPosition.z, -half, half);
            worldPosition.y = Mathf.Min(worldPosition.y, maxHeight);
            return worldPosition;
        }

        public Vector3 LocalToWorld(Vector3 local) => local;

        private void OnDestroy()
        {
            destroyed = true;
            foreach (TileRuntime tile in tiles.Values) Unload(tile);
            tiles.Clear();
        }
    }
}
