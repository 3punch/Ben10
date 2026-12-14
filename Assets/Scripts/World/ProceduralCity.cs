using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    /// <summary>Builds the deterministic 500 m blockout from the shared JSON artifact.</summary>
    public sealed class ProceduralCity : MonoBehaviour, IPlayableCity
    {
        private const float SidewalkHeight = 0.05f;
        private const float FacadeTileWidth = 14f;
        private const float FacadeTileHeight = 28f;

        private CityLayoutData data;
        private PhaseZeroAssets assets;
        private int colliderCount;

        public int BuildingCount { get; private set; }
        public int TriangleCount { get; private set; }
        public int ColliderCount => colliderCount;
        public int SignCount { get; private set; }
        public int DistantCount => data != null && data.skyline != null ? data.skyline.Length : 0;

        public void Build(CityLayoutData layout, PhaseZeroAssets runtimeAssets)
        {
            data = layout;
            assets = runtimeAssets;
            name = "City_TimesSquare_500x500m";
            transform.SetPositionAndRotation(Vector3.zero, data.Rotation);

            MeshBuilder asphalt = new MeshBuilder();
            MeshBuilder sidewalks = new MeshBuilder();
            MeshBuilder paint = new MeshBuilder();
            MeshBuilder roofs = new MeshBuilder();
            MeshBuilder storefronts = new MeshBuilder();
            MeshBuilder metal = new MeshBuilder();
            MeshBuilder lampGlow = new MeshBuilder();
            MeshBuilder wood = new MeshBuilder();
            MeshBuilder redSteps = new MeshBuilder();
            MeshBuilder kiosks = new MeshBuilder();
            MeshBuilder skyline = new MeshBuilder();
            MeshBuilder[] facades = { new MeshBuilder(), new MeshBuilder(), new MeshBuilder(), new MeshBuilder() };

            BoxCollider ground = gameObject.AddComponent<BoxCollider>();
            ground.center = new Vector3(0f, -0.25f, 0f);
            ground.size = new Vector3(data.playableSize, 0.5f, data.playableSize);
            colliderCount++;
            // A non-collidable apron grounds the distant skyline during high flight;
            // the playable ground and gameplay boundary remain the authored 500 m square.
            asphalt.AddBox(new Vector3(0f, -0.14f, 0f), new Vector3(1800f, 0.12f, 1800f));
            asphalt.AddBox(new Vector3(0f, -0.025f, 0f), new Vector3(data.playableSize, 0.05f, data.playableSize));

            BuildRoadsAndSidewalks(asphalt, sidewalks, paint);
            BuildPlaza(roofs);

            foreach (BuildingData building in data.buildings)
            {
                AddBuilding(facades[Mathf.Clamp(building.style, 0, 3)], storefronts, roofs, building);
                BoxCollider collider = gameObject.AddComponent<BoxCollider>();
                collider.center = new Vector3(building.x, building.height * 0.5f, building.z);
                collider.size = new Vector3(building.width, building.height, building.depth);
                colliderCount++;
            }
            BuildingCount = data.buildings.Length;

            foreach (RoofPropData prop in data.roofProps)
                AddRoofProp(prop, metal, wood);
            foreach (LampData lamp in data.lamps)
                AddLamp(lamp, metal, lampGlow);
            foreach (PropData prop in data.props)
                AddProp(prop, redSteps, kiosks, metal, lampGlow);
            foreach (SignData sign in data.signs)
                AddSign(sign, metal);
            SignCount = data.signs.Length;

            foreach (SkylineData distant in data.skyline)
            {
                skyline.AddBox(new Vector3(distant.x, distant.height * 0.5f - 1f, distant.z),
                    new Vector3(distant.width, distant.height, distant.depth), 0f, 20f);
            }

            CreateBatch("Asphalt", asphalt, assets.Asphalt, ShadowCastingMode.Off, false);
            CreateBatch("Sidewalks", sidewalks, assets.Sidewalk, ShadowCastingMode.Off, true);
            CreateBatch("LaneMarkings", paint, assets.LanePaint, ShadowCastingMode.Off, false);
            for (int i = 0; i < facades.Length; i++)
                CreateBatch("Facades_Style_" + i, facades[i], assets.Facades[i], ShadowCastingMode.On, true);
            CreateBatch("Storefronts", storefronts, assets.Storefront, ShadowCastingMode.Off, true);
            CreateBatch("RoofsAndPlaza", roofs, assets.Plaza, ShadowCastingMode.On, true);
            CreateBatch("StreetMetal", metal, assets.Metal, ShadowCastingMode.On, true);
            CreateBatch("PracticalGlow", lampGlow, assets.LampGlow, ShadowCastingMode.Off, false);
            CreateBatch("WaterTowers", wood, assets.Wood, ShadowCastingMode.On, true);
            CreateBatch("RedSteps", redSteps, assets.RedSteps, ShadowCastingMode.On, true);
            CreateBatch("Kiosks", kiosks, assets.Kiosk, ShadowCastingMode.On, true);
            CreateBatch("DistantSkyline_NoCollision", skyline,
                assets.Lit("distant-skyline", new Color(0.055f, 0.075f, 0.12f), 0.2f, 0.45f),
                ShadowCastingMode.Off, false);
        }

        private void BuildRoadsAndSidewalks(MeshBuilder asphalt, MeshBuilder sidewalks, MeshBuilder paint)
        {
            float size = data.playableSize;
            for (int xIndex = 0; xIndex < data.avenues.positions.Length - 1; xIndex++)
            {
                float left = data.avenues.positions[xIndex] + data.avenues.width * 0.5f;
                float right = data.avenues.positions[xIndex + 1] - data.avenues.width * 0.5f;
                for (int zIndex = 0; zIndex < data.streets.positions.Length - 1; zIndex++)
                {
                    float top = data.streets.positions[zIndex] + data.streets.width * 0.5f;
                    float bottom = data.streets.positions[zIndex + 1] - data.streets.width * 0.5f;
                    Vector3 blockSize = new Vector3(right - left, SidewalkHeight, bottom - top);
                    Vector3 center = new Vector3((left + right) * 0.5f, SidewalkHeight * 0.5f, (top + bottom) * 0.5f);
                    sidewalks.AddBox(center, blockSize, 0f, 4f);
                    BoxCollider collider = gameObject.AddComponent<BoxCollider>();
                    collider.center = center;
                    collider.size = blockSize;
                    colliderCount++;
                }
            }

            foreach (float avenue in data.avenues.positions)
            {
                for (float z = -size * 0.5f + 8f; z < size * 0.5f - 8f; z += 13f)
                    paint.AddBox(new Vector3(avenue, 0.012f, z), new Vector3(0.18f, 0.018f, 4.5f));
            }
            foreach (float street in data.streets.positions)
            {
                for (float x = -size * 0.5f + 8f; x < size * 0.5f - 8f; x += 13f)
                    paint.AddBox(new Vector3(x, 0.013f, street), new Vector3(4.5f, 0.018f, 0.18f));
            }

            // Manhattan-style crosswalks around the central playable blocks.
            foreach (float avenue in new[] { -80f, 80f })
            {
                foreach (float street in new[] { -80f, 80f })
                {
                    for (int stripe = -3; stripe <= 3; stripe++)
                    {
                        paint.AddBox(new Vector3(avenue + stripe * 1.4f, 0.018f, street + 8f),
                            new Vector3(0.75f, 0.02f, 3.2f));
                        paint.AddBox(new Vector3(avenue + 9f, 0.018f, street + stripe * 1.25f),
                            new Vector3(3.2f, 0.02f, 0.7f));
                    }
                }
            }

            BroadwayData broadway = data.broadway;
            float dx = broadway.bx - broadway.ax;
            float dz = broadway.bz - broadway.az;
            float length = Mathf.Sqrt(dx * dx + dz * dz);
            float yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            Vector3 centre = new Vector3((broadway.ax + broadway.bx) * 0.5f, 0.012f,
                (broadway.az + broadway.bz) * 0.5f);
            asphalt.AddBox(centre, new Vector3(broadway.width, 0.024f, length), yaw);
            Vector3 direction = new Vector3(dx, 0f, dz).normalized;
            Vector3 normal = new Vector3(direction.z, 0f, -direction.x);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 edge = centre + normal * (side * (broadway.width * 0.5f - 0.45f));
                paint.AddBox(edge + Vector3.up * 0.014f, new Vector3(0.22f, 0.012f, length), yaw);
            }
        }

        private void BuildPlaza(MeshBuilder plaza)
        {
            plaza.AddCylinder(new Vector3(0f, 0.023f, 0f), data.plazaRadius + 0.7f, 0.046f, 48);
            plaza.AddCylinder(new Vector3(0f, 0.031f, 0f), data.plazaRadius, 0.062f, 48);

            MeshBuilder collisionBuilder = new MeshBuilder();
            collisionBuilder.AddCylinder(new Vector3(0f, 0.031f, 0f), data.plazaRadius, 0.062f, 48);
            Mesh collisionMesh = assets.Track(collisionBuilder.ToMesh("PlazaCollision"));
            GameObject plazaCollision = new GameObject("PlazaCollider");
            plazaCollision.transform.SetParent(transform, false);
            MeshCollider collider = plazaCollision.AddComponent<MeshCollider>();
            collider.sharedMesh = collisionMesh;
            colliderCount++;
        }

        private static void AddBuilding(MeshBuilder facade, MeshBuilder storefront, MeshBuilder roofs, BuildingData b)
        {
            float x0 = b.x - b.width * 0.5f;
            float x1 = b.x + b.width * 0.5f;
            float z0 = b.z - b.depth * 0.5f;
            float z1 = b.z + b.depth * 0.5f;
            float y0 = 0f;
            float y1 = b.height;
            float uX = b.width / FacadeTileWidth;
            float uZ = b.depth / FacadeTileWidth;
            float v = b.height / FacadeTileHeight;

            facade.AddQuad(new Vector3(x0,y0,z1), new Vector3(x1,y0,z1), new Vector3(x1,y1,z1), new Vector3(x0,y1,z1),
                Vector2.zero, new Vector2(uX,0), new Vector2(uX,v), new Vector2(0,v));
            facade.AddQuad(new Vector3(x1,y0,z0), new Vector3(x0,y0,z0), new Vector3(x0,y1,z0), new Vector3(x1,y1,z0),
                Vector2.zero, new Vector2(uX,0), new Vector2(uX,v), new Vector2(0,v));
            facade.AddQuad(new Vector3(x1,y0,z1), new Vector3(x1,y0,z0), new Vector3(x1,y1,z0), new Vector3(x1,y1,z1),
                Vector2.zero, new Vector2(uZ,0), new Vector2(uZ,v), new Vector2(0,v));
            facade.AddQuad(new Vector3(x0,y0,z0), new Vector3(x0,y0,z1), new Vector3(x0,y1,z1), new Vector3(x0,y1,z0),
                Vector2.zero, new Vector2(uZ,0), new Vector2(uZ,v), new Vector2(0,v));

            roofs.AddQuad(new Vector3(x0,y1,z0), new Vector3(x0,y1,z1), new Vector3(x1,y1,z1), new Vector3(x1,y1,z0),
                Vector2.zero, new Vector2(0,b.depth/4f), new Vector2(b.width/4f,b.depth/4f), new Vector2(b.width/4f,0));

            if (b.height > 8f)
            {
                const float bandBottom = 0.2f;
                const float bandTop = 4.1f;
                const float offset = 0.025f;
                float shopUX = b.width / 12f;
                float shopUZ = b.depth / 12f;
                storefront.AddQuad(new Vector3(x0,bandBottom,z1+offset), new Vector3(x1,bandBottom,z1+offset),
                    new Vector3(x1,bandTop,z1+offset), new Vector3(x0,bandTop,z1+offset),
                    Vector2.zero, new Vector2(shopUX,0), new Vector2(shopUX,1), Vector2.up);
                storefront.AddQuad(new Vector3(x1,bandBottom,z0-offset), new Vector3(x0,bandBottom,z0-offset),
                    new Vector3(x0,bandTop,z0-offset), new Vector3(x1,bandTop,z0-offset),
                    Vector2.zero, new Vector2(shopUX,0), new Vector2(shopUX,1), Vector2.up);
                storefront.AddQuad(new Vector3(x1+offset,bandBottom,z1), new Vector3(x1+offset,bandBottom,z0),
                    new Vector3(x1+offset,bandTop,z0), new Vector3(x1+offset,bandTop,z1),
                    Vector2.zero, new Vector2(shopUZ,0), new Vector2(shopUZ,1), Vector2.up);
                storefront.AddQuad(new Vector3(x0-offset,bandBottom,z0), new Vector3(x0-offset,bandBottom,z1),
                    new Vector3(x0-offset,bandTop,z1), new Vector3(x0-offset,bandTop,z0),
                    Vector2.zero, new Vector2(shopUZ,0), new Vector2(shopUZ,1), Vector2.up);
            }

            if (b.parapet)
            {
                roofs.AddBox(new Vector3(b.x, y1 + 0.4f, z0 + 0.18f), new Vector3(b.width, 0.8f, 0.36f));
                roofs.AddBox(new Vector3(b.x, y1 + 0.4f, z1 - 0.18f), new Vector3(b.width, 0.8f, 0.36f));
                roofs.AddBox(new Vector3(x0 + 0.18f, y1 + 0.4f, b.z), new Vector3(0.36f, 0.8f, b.depth));
                roofs.AddBox(new Vector3(x1 - 0.18f, y1 + 0.4f, b.z), new Vector3(0.36f, 0.8f, b.depth));
            }
        }

        private static void AddRoofProp(RoofPropData prop, MeshBuilder metal, MeshBuilder wood)
        {
            float scale = Mathf.Max(0.4f, prop.scale);
            Vector3 origin = new Vector3(prop.x, prop.y, prop.z);
            if (prop.type == "waterTower")
            {
                for (int x = -1; x <= 1; x += 2)
                    for (int z = -1; z <= 1; z += 2)
                        metal.AddBox(origin + new Vector3(x * 0.9f, 1.4f, z * 0.9f) * scale,
                            new Vector3(0.16f, 2.8f, 0.16f) * scale, prop.yaw);
                wood.AddCylinder(origin + Vector3.up * 4.0f * scale, 1.65f * scale, 2.8f * scale, 10);
                metal.AddCylinder(origin + Vector3.up * 5.5f * scale, 1.72f * scale, 0.18f * scale, 10);
            }
            else
            {
                metal.AddBox(origin + Vector3.up * 0.65f * scale, new Vector3(3f, 1.3f, 2.1f) * scale, prop.yaw);
                metal.AddBox(origin + Vector3.up * 1.36f * scale, new Vector3(2.4f, 0.12f, 1.5f) * scale, prop.yaw);
            }
        }

        private static void AddLamp(LampData lamp, MeshBuilder metal, MeshBuilder glow)
        {
            Vector3 origin = new Vector3(lamp.x, SidewalkHeight, lamp.z);
            Vector3 forward = Quaternion.Euler(0f, lamp.yaw, 0f) * Vector3.forward;
            metal.AddCylinder(origin + Vector3.up * 0.3f, 0.22f, 0.6f, 8);
            metal.AddCylinder(origin + Vector3.up * 2.9f, 0.085f, 5.5f, 8);
            metal.AddBox(origin + Vector3.up * 5.55f + forward * 0.42f, new Vector3(0.11f, 0.11f, 0.95f), lamp.yaw);
            glow.AddBox(origin + Vector3.up * 5.43f + forward * 0.78f, new Vector3(0.34f, 0.15f, 0.58f), lamp.yaw);
        }

        private void AddProp(PropData prop, MeshBuilder redSteps, MeshBuilder kiosks, MeshBuilder metal, MeshBuilder glow)
        {
            Vector3 origin = new Vector3(prop.x, prop.y + SidewalkHeight, prop.z);
            if (prop.type == "redSteps")
            {
                for (int step = 0; step < 5; step++)
                {
                    float stepHeight = (step + 1) * prop.height / 5f;
                    Vector3 local = new Vector3(0f, stepHeight * 0.5f, (step - 2) * prop.depth / 5f);
                    redSteps.AddBox(origin + Quaternion.Euler(0f, prop.yaw, 0f) * local,
                        new Vector3(prop.width, stepHeight, prop.depth / 5f + 0.02f), prop.yaw);
                }
            }
            else if (prop.type == "kiosk")
            {
                kiosks.AddBox(origin + Vector3.up * prop.height * 0.5f,
                    new Vector3(prop.width, prop.height, prop.depth), prop.yaw);
                metal.AddBox(origin + Vector3.up * (prop.height + 0.12f),
                    new Vector3(prop.width + 0.45f, 0.24f, prop.depth + 0.45f), prop.yaw);
                glow.AddBox(origin + Vector3.up * (prop.height - 0.45f) + Quaternion.Euler(0f, prop.yaw, 0f) * new Vector3(0f,0f,prop.depth*0.5f+0.03f),
                    new Vector3(prop.width * 0.82f, 0.35f, 0.06f), prop.yaw);
            }
            else
            {
                AddBench(origin, prop, metal);
            }

            if (prop.solid)
            {
                GameObject collision = new GameObject("PropCollider_" + prop.type);
                collision.transform.SetParent(transform, false);
                collision.transform.localPosition = origin;
                collision.transform.localRotation = Quaternion.Euler(0f, prop.yaw, 0f);
                BoxCollider box = collision.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, prop.height * 0.5f, 0f);
                box.size = new Vector3(prop.width, prop.height, prop.depth);
                colliderCount++;
            }
        }

        private void AddBench(Vector3 origin, PropData prop, MeshBuilder metal)
        {
            MeshBuilder seatBuilder = new MeshBuilder();
            Quaternion rotation = Quaternion.Euler(0f, prop.yaw, 0f);
            seatBuilder.AddBox(origin + Vector3.up * 0.48f, new Vector3(prop.width, 0.16f, prop.depth), prop.yaw);
            seatBuilder.AddBox(origin + rotation * new Vector3(0f, 0.82f, -prop.depth * 0.4f),
                new Vector3(prop.width, 0.65f, 0.12f), prop.yaw);
            CreateBatch("BenchSeat", seatBuilder, assets.Wood, ShadowCastingMode.On, true);
            for (int side = -1; side <= 1; side += 2)
                metal.AddBox(origin + rotation * new Vector3(side * prop.width * 0.36f, 0.23f, 0f),
                    new Vector3(0.12f, 0.46f, prop.depth * 0.8f), prop.yaw);
        }

        private void AddSign(SignData sign, MeshBuilder metal)
        {
            Quaternion rotation = Quaternion.Euler(0f, sign.yaw, 0f);
            Vector3 normal = rotation * Vector3.forward;
            Vector3 position = new Vector3(sign.x, sign.y, sign.z);
            metal.AddBox(position - normal * 0.16f, new Vector3(sign.width + 0.35f, sign.height + 0.35f, 0.25f), sign.yaw);

            GameObject quad = new GameObject("Neon_" + sign.text);
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = position + normal * 0.015f;
            quad.transform.localRotation = rotation;
            quad.transform.localScale = new Vector3(sign.width, sign.height, 1f);
            MeshFilter filter = quad.AddComponent<MeshFilter>();
            filter.sharedMesh = assets.QuadMesh;
            MeshRenderer renderer = quad.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = assets.CreateSignMaterial(sign);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            TriangleCount += 2;
        }

        private void CreateBatch(string name, MeshBuilder builder, Material material, ShadowCastingMode shadows, bool receiveShadows)
        {
            if (builder.IsEmpty)
                return;
            Mesh mesh = assets.Track(builder.ToMesh(name + "_Mesh"));
            GameObject batch = new GameObject(name);
            batch.transform.SetParent(transform, false);
            batch.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = batch.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = receiveShadows;
            TriangleCount += builder.TriangleCount;
        }

        public Vector3 ClampGameplayPosition(Vector3 worldPosition, float halfSize, float maxHeight)
        {
            Vector3 local = data.WorldToLocal(worldPosition);
            local.x = Mathf.Clamp(local.x, -halfSize, halfSize);
            local.z = Mathf.Clamp(local.z, -halfSize, halfSize);
            local.y = Mathf.Min(local.y, maxHeight);
            return data.LocalToWorld(local);
        }

        public Vector3 LocalToWorld(Vector3 local) => data.LocalToWorld(local);
        public float RotationYaw => data.rotationDegrees;
    }
}
