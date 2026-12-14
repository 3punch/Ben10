using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    public sealed class MissionBeacon : MonoBehaviour
    {
        private PhaseZeroAssets assets;
        private PhaseZeroVfx vfx;
        private Transform core;
        private Transform ringA;
        private Transform ringB;
        private Renderer coreRenderer;
        private GameObject shield;
        private Material lockedCore;
        private Material unlockedCore;
        private Material depletedCore;
        private float clock;
        private float progress;
        private bool completed;

        public bool Unlocked { get; private set; }
        public Vector3 MarkerPosition => transform.position + Vector3.up * 2.4f;

        public void Initialize(Vector3 worldPosition, Quaternion worldRotation, PhaseZeroAssets runtimeAssets, PhaseZeroVfx effects)
        {
            assets = runtimeAssets;
            vfx = effects;
            transform.SetPositionAndRotation(worldPosition, worldRotation);
            lockedCore = assets.Lit("beacon-locked", new Color(0.65f, 0.06f, 0.32f), 0.35f, 0.9f,
                new Color(1.2f, 0.03f, 0.38f));
            unlockedCore = assets.Lit("beacon-unlocked", new Color(0.12f, 0.85f, 0.4f), 0.3f, 0.9f,
                new Color(0.2f, 2.3f, 0.7f));
            depletedCore = assets.Lit("beacon-depleted", new Color(0.08f, 0.1f, 0.12f), 0.2f, 0.5f);

            Primitive(PrimitiveType.Cylinder, "BeaconBase", new Vector3(0f,0.18f,0f), new Vector3(2.5f,0.18f,2.5f), assets.Metal);
            Primitive(PrimitiveType.Cylinder, "BeaconLightBand", new Vector3(0f,0.35f,0f), new Vector3(2.1f,0.035f,2.1f), lockedCore);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f;
                Crystal("Pylon_" + i, new Vector3(Mathf.Cos(angle)*1.05f,0.85f,Mathf.Sin(angle)*1.05f),
                    new Vector3(0.48f,0.9f,0.48f), assets.Metal, new Vector3(Mathf.Sin(angle)*18f,0f,-Mathf.Cos(angle)*18f));
            }

            core = Crystal("HighbreedEnergyCore", new Vector3(0f,1.85f,0f), new Vector3(1f,1.2f,1f), lockedCore);
            coreRenderer = core.GetComponent<Renderer>();
            ringA = CreateRing("OuterBeaconRing", 5.4f, new Color(1.3f, 0.08f, 0.45f, 0.75f), 0.08f);
            ringB = CreateRing("InnerBeaconRing", 3.5f, new Color(0.8f, 0.15f, 1.2f, 0.6f), 1.2f);

            shield = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shield.name = "BeaconShield";
            shield.transform.SetParent(transform, false);
            shield.transform.localPosition = new Vector3(0f,1.35f,0f);
            shield.transform.localScale = Vector3.one * 3.8f;
            Collider shieldCollider = shield.GetComponent<Collider>();
            shieldCollider.enabled = false;
            Destroy(shieldCollider);
            Material shieldMaterial = assets.Track(new Material(assets.Shield));
            shieldMaterial.SetColor("_BaseColor", new Color(1.3f,0.08f,0.5f,1f));
            shieldMaterial.SetFloat("_Impact", 0.15f);
            MeshRenderer shieldRenderer = shield.GetComponent<MeshRenderer>();
            shieldRenderer.sharedMaterial = shieldMaterial;
            shieldRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void SetUnlocked()
        {
            if (Unlocked || completed) return;
            Unlocked = true;
            coreRenderer.sharedMaterial = unlockedCore;
            shield.SetActive(false);
            SetRingColor(ringA, new Color(0.2f, 2f, 0.65f, 0.8f));
            SetRingColor(ringB, new Color(0.3f, 1.4f, 1.5f, 0.65f));
            vfx.Burst(transform.position + Vector3.up * 1.5f, new Color(0.2f, 2f, 0.7f, 1f), 24, 5f, 0.35f);
        }

        public void SetAbsorptionProgress(float value)
        {
            progress = Mathf.Clamp01(value);
        }

        public void Complete()
        {
            if (completed) return;
            completed = true;
            shield.SetActive(false);
            vfx.Burst(transform.position + Vector3.up * 1.8f, new Color(0.25f, 2.4f, 0.8f, 1f), 48, 8f, 0.5f);
            vfx.SpawnRing(transform.position + Vector3.up * 0.1f, new Color(0.25f, 2.4f, 0.8f, 1f), 14f, 0.8f);
            StartCoroutine(AbsorbCore());
        }

        private IEnumerator AbsorbCore()
        {
            float age = 0f;
            Vector3 initialScale = core.localScale;
            while (age < 0.65f)
            {
                age += Time.deltaTime;
                float t = Mathf.Clamp01(age / 0.65f);
                core.localScale = Vector3.Lerp(initialScale, Vector3.one * 0.02f, t);
                core.localPosition = Vector3.Lerp(core.localPosition, new Vector3(0f,0.6f,0f), t * 0.12f);
                yield return null;
            }
            coreRenderer.sharedMaterial = depletedCore;
            core.gameObject.SetActive(false);
            ringA.gameObject.SetActive(false);
            ringB.gameObject.SetActive(false);
        }

        private void Update()
        {
            clock += Time.deltaTime;
            if (core != null && core.gameObject.activeSelf)
            {
                core.Rotate(0f, 48f * Time.deltaTime, 0f, Space.Self);
                core.localPosition = new Vector3(0f, 1.85f + Mathf.Sin(clock * 2.2f) * 0.14f, 0f);
            }
            if (ringA != null)
            {
                ringA.Rotate(0f, 24f * Time.deltaTime, 0f, Space.World);
                ringA.localScale = Vector3.one * (1f + progress * 0.18f + Mathf.Sin(clock*3f)*0.015f);
            }
            if (ringB != null) ringB.Rotate(0f, -36f * Time.deltaTime, 0f, Space.World);
            if (shield != null && shield.activeSelf) shield.transform.Rotate(0f, 18f * Time.deltaTime, 0f);
        }

        private Transform CreateRing(string name, float diameter, Color color, float height)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = new Vector3(0f,height,0f);
            GameObject quad = new GameObject("RingQuad");
            quad.transform.SetParent(pivot, false);
            quad.transform.localRotation = Quaternion.Euler(-90f,0f,0f);
            quad.transform.localScale = new Vector3(diameter,diameter,1f);
            quad.AddComponent<MeshFilter>().sharedMesh = assets.QuadMesh;
            MeshRenderer renderer = quad.AddComponent<MeshRenderer>();
            Material material = assets.Track(new Material(assets.RingParticle));
            material.SetColor("_BaseColor", color);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return pivot;
        }

        private static void SetRingColor(Transform ring, Color color)
        {
            Renderer renderer = ring.GetComponentInChildren<Renderer>();
            Material material = new Material(renderer.sharedMaterial);
            material.SetColor("_BaseColor", color);
            // Replace through the owning registry on scene teardown by attaching a small cleanup handle.
            renderer.sharedMaterial = material;
            MaterialCleanup cleanup = ring.gameObject.AddComponent<MaterialCleanup>();
            cleanup.Target = material;
        }

        private GameObject Primitive(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(transform, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            Collider collider = item.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item;
        }

        private Transform Crystal(string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null)
        {
            GameObject item = new GameObject(name);
            item.transform.SetParent(transform, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            if (euler.HasValue) item.transform.localEulerAngles = euler.Value;
            item.AddComponent<MeshFilter>().sharedMesh = assets.CrystalMesh;
            item.AddComponent<MeshRenderer>().sharedMaterial = material;
            return item.transform;
        }
    }

    public sealed class MaterialCleanup : MonoBehaviour
    {
        public Material Target;
        private void OnDestroy()
        {
            if (Target != null) Destroy(Target);
        }
    }
}
