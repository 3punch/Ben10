using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>Owns every runtime-generated native asset so scene restarts do not leak memory.</summary>
    public sealed class PhaseZeroAssets : IDisposable
    {
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private readonly Dictionary<string, Material> sharedMaterials = new Dictionary<string, Material>();
        private readonly PhaseZeroShaderRegistry registry;
        private Mesh crystalMesh;
        private Mesh quadMesh;

        public Material[] Facades { get; } = new Material[4];
        public Material Storefront { get; }
        public Material Asphalt { get; }
        public Material Sidewalk { get; }
        public Material Plaza { get; }
        public Material LanePaint { get; }
        public Material Metal { get; }
        public Material LampGlow { get; }
        public Material RedSteps { get; }
        public Material Wood { get; }
        public Material Kiosk { get; }
        public Material Energy { get; }
        public Material AcidEnergy { get; }
        public Material Beam { get; }
        public Material AcidBolt { get; }
        public Material Particle { get; }
        public Material RingParticle { get; }
        public Material Shield { get; }
        public Texture2D ParticleTexture { get; }
        public Texture2D RingTexture { get; }
        public Font UiFont => registry.uiFont;
        public Material SkyboxTemplate => registry.skybox;

        public PhaseZeroAssets(PhaseZeroShaderRegistry shaderRegistry, int citySeed)
        {
            registry = shaderRegistry != null ? shaderRegistry : PhaseZeroShaderRegistry.Load();
            for (int i = 0; i < Facades.Length; i++)
            {
                ProceduralTextureFactory.CreateFacade(i, citySeed, out Texture2D albedo, out Texture2D emission);
                Track(albedo);
                Track(emission);
                Facades[i] = CreateLitMaterial("Facade_" + i, Color.white, i >= 2 ? 0.5f : 0.05f,
                    i >= 2 ? 0.78f : 0.32f, albedo, emission, new Color(1.25f, 1.15f, 1.0f));
            }

            Texture2D storefrontTexture = Track(ProceduralTextureFactory.CreateStorefront());
            Storefront = CreateLitMaterial("Storefront", Color.white, 0.35f, 0.75f, storefrontTexture,
                storefrontTexture, new Color(0.45f, 0.8f, 0.7f));
            Asphalt = Lit("asphalt", new Color(0.055f, 0.065f, 0.08f), 0f, 0.28f);
            Sidewalk = Lit("sidewalk", new Color(0.29f, 0.31f, 0.34f), 0f, 0.25f);
            Plaza = Lit("plaza", new Color(0.22f, 0.24f, 0.28f), 0.05f, 0.35f);
            LanePaint = Lit("lane-paint", new Color(0.85f, 0.72f, 0.32f), 0f, 0.2f);
            Metal = Lit("dark-metal", new Color(0.055f, 0.07f, 0.085f), 0.72f, 0.55f);
            LampGlow = Lit("lamp-glow", new Color(0.8f, 0.95f, 1f), 0f, 0.4f,
                new Color(1.6f, 1.9f, 2.1f));
            RedSteps = Lit("red-steps", new Color(0.58f, 0.035f, 0.055f), 0.05f, 0.35f);
            Wood = Lit("water-tower-wood", new Color(0.25f, 0.12f, 0.065f), 0f, 0.2f);
            Kiosk = Lit("kiosk", new Color(0.1f, 0.28f, 0.23f), 0.25f, 0.5f);

            ParticleTexture = Track(ProceduralTextureFactory.CreateRadialParticle());
            RingTexture = Track(ProceduralTextureFactory.CreateRing());
            Energy = CreateEnergyMaterial("Energy_Green", new Color(0.18f, 1f, 0.52f, 1f), ParticleTexture);
            AcidEnergy = CreateEnergyMaterial("Energy_Acid", new Color(0.65f, 1f, 0.12f, 1f), ParticleTexture);
            Beam = CreateEnergyMaterial("Chromastone_Beam", new Color(1.35f, 1.35f, 1.35f, 1f), Texture2D.whiteTexture);
            AcidBolt = CreateEnergyMaterial("Acid_Bolt", new Color(0.8f, 2.2f, 0.18f, 1f), Texture2D.whiteTexture);
            Particle = CreateEnergyMaterial("Energy_Particle", Color.white, ParticleTexture);
            RingParticle = CreateEnergyMaterial("Energy_Ring", Color.white, RingTexture);
            Shield = Track(new Material(registry.shield) { name = "ChromastoneShield_Runtime" });
        }

        public T Track<T>(T asset) where T : UnityEngine.Object
        {
            if (asset != null)
                owned.Add(asset);
            return asset;
        }

        public Material Lit(string key, Color color, float metallic = 0f, float smoothness = 0.45f, Color? emission = null)
        {
            if (sharedMaterials.TryGetValue(key, out Material cached))
                return cached;

            Material material = CreateLitMaterial(key, color, metallic, smoothness, null, null, emission ?? Color.black);
            sharedMaterials.Add(key, material);
            return material;
        }

        public Material CreateSignMaterial(SignData sign)
        {
            Texture2D texture = Track(ProceduralTextureFactory.CreateSign(sign.text, sign.palette));
            Material material = CreateLitMaterial("Sign_" + sign.text, Color.white, 0.15f, 0.55f,
                texture, texture, new Color(2.2f, 2.2f, 2.2f));
            material.mainTextureScale = Vector2.one;
            return material;
        }

        public Material CreateColoredEnergy(string key, Color color)
        {
            if (sharedMaterials.TryGetValue(key, out Material cached))
                return cached;
            Material material = CreateEnergyMaterial(key, color, ParticleTexture);
            sharedMaterials.Add(key, material);
            return material;
        }

        public Mesh CrystalMesh => crystalMesh != null ? crystalMesh : crystalMesh = Track(BuildCrystalMesh());
        public Mesh QuadMesh => quadMesh != null ? quadMesh : quadMesh = Track(BuildQuadMesh());

        private Material CreateLitMaterial(
            string name, Color color, float metallic, float smoothness,
            Texture albedo, Texture emissionMap, Color emission)
        {
            bool hasEmission = emission.maxColorComponent > 0.0001f;
            Material template = hasEmission ? registry.litEmissive : registry.litOpaque;
            Material material = Track(new Material(template) { name = name + "_Runtime" });
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            if (albedo != null)
                material.SetTexture("_BaseMap", albedo);
            if (hasEmission)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                if (emissionMap != null)
                    material.SetTexture("_EmissionMap", emissionMap);
            }
            return material;
        }

        private Material CreateEnergyMaterial(string name, Color color, Texture texture)
        {
            Material material = Track(new Material(registry.energyAdditive) { name = name + "_Runtime" });
            material.SetColor("_BaseColor", color);
            material.SetTexture("_MainTex", texture);
            return material;
        }

        private static Mesh BuildQuadMesh()
        {
            Mesh mesh = new Mesh { name = "PhaseZeroQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            // The additive shader multiplies by vertex colour; explicit white keeps
            // non-particle rings consistent across graphics APIs.
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCrystalMesh()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            const int sides = 6;
            Vector3 top = new Vector3(0f, 0.65f, 0f);
            Vector3 bottom = new Vector3(0f, -0.65f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2f * i / sides;
                float a1 = Mathf.PI * 2f * (i + 1) / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                AddFlatFace(vertices, triangles, p0, top, p1);
                AddFlatFace(vertices, triangles, p1, bottom, p0);
            }
            Mesh mesh = new Mesh { name = "FacetedCrystal" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddFlatFace(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            int index = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
        }

        public void Dispose()
        {
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null)
                    UnityEngine.Object.Destroy(owned[i]);
            owned.Clear();
            sharedMaterials.Clear();
        }
    }
}
