using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    public sealed class PhaseZeroVfx : MonoBehaviour
    {
        private PhaseZeroAssets assets;
        private ParticleSystem beamImpact;

        public void Initialize(PhaseZeroAssets runtimeAssets)
        {
            assets = runtimeAssets;
            beamImpact = CreateBurstSystem("PooledBeamImpact", assets.Particle, 48);
            ParticleSystem.MainModule main = beamImpact.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
            main.startColor = new Color(0.35f, 1.8f, 0.75f, 1f);
            beamImpact.Play();
        }

        public void BeamImpact(Vector3 position, Vector3 normal)
        {
            if (beamImpact == null) return;
            beamImpact.transform.position = position + normal * 0.05f;
            if (normal.sqrMagnitude > 0.01f)
                beamImpact.transform.rotation = Quaternion.LookRotation(normal);
            beamImpact.Emit(3);
        }

        public void Burst(Vector3 position, Color color, int count = 18, float speed = 5f, float size = 0.35f)
        {
            ParticleSystem system = CreateBurstSystem("OneShotEnergyBurst", assets.Particle, Mathf.Max(16, count));
            ParticleSystem.MainModule main = system.main;
            main.startColor = color;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.35f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            main.stopAction = ParticleSystemStopAction.Destroy;
            system.transform.position = position;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 120)) });
            system.Play();
            Destroy(system.gameObject, 1.5f);
        }

        public void Transformation(Vector3 feetPosition)
        {
            Color green = new Color(0.2f, 2.4f, 0.7f, 1f);
            Burst(feetPosition + Vector3.up, green, 42, 8f, 0.52f);
            SpawnRing(feetPosition + Vector3.up * 0.09f, green, 9f, 0.55f);

            GameObject flashObject = new GameObject("TransformationLight");
            flashObject.transform.SetParent(transform, false);
            flashObject.transform.position = feetPosition + Vector3.up * 1.2f;
            Light flash = flashObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(0.2f, 1f, 0.45f);
            flash.range = 14f;
            flash.intensity = 5f;
            flash.shadows = LightShadows.None;
            TimedLight timed = flashObject.AddComponent<TimedLight>();
            timed.Initialize(0.4f, 5f);
        }

        public void SpawnRing(Vector3 position, Color color, float diameter, float duration)
        {
            GameObject ring = new GameObject("EnergyRing");
            ring.transform.SetParent(transform, false);
            ring.transform.position = position;
            ring.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            ring.AddComponent<MeshFilter>().sharedMesh = assets.QuadMesh;
            MeshRenderer renderer = ring.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = assets.RingParticle;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            ExpandingRing expanding = ring.AddComponent<ExpandingRing>();
            expanding.Initialize(color, diameter, duration);
        }

        private static ParticleSystem CreateBurstSystem(string name, Material material, int maxParticles)
        {
            GameObject host = new GameObject(name);
            ParticleSystem system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.duration = 0.7f;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.14f;
            ParticleSystemRenderer renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }
    }

    public sealed class ExpandingRing : MonoBehaviour
    {
        private Color color;
        private float diameter;
        private float duration;
        private float age;
        private Renderer targetRenderer;
        private MaterialPropertyBlock properties;

        public void Initialize(Color tint, float targetDiameter, float lifetime)
        {
            color = tint;
            diameter = targetDiameter;
            duration = Mathf.Max(0.05f, lifetime);
            targetRenderer = GetComponent<Renderer>();
            properties = new MaterialPropertyBlock();
            transform.localScale = Vector3.one * 0.2f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / duration);
            transform.localScale = Vector3.one * Mathf.Lerp(0.2f, diameter, 1f - (1f-t)*(1f-t));
            Color faded = color;
            faded.a = (1f - t) * 0.85f;
            properties.SetColor("_BaseColor", faded);
            targetRenderer.SetPropertyBlock(properties);
            if (t >= 1f) Destroy(gameObject);
        }
    }

    public sealed class TimedLight : MonoBehaviour
    {
        private float duration;
        private float intensity;
        private float age;
        private Light targetLight;

        public void Initialize(float lifetime, float initialIntensity)
        {
            duration = lifetime;
            intensity = initialIntensity;
            targetLight = GetComponent<Light>();
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / duration);
            targetLight.intensity = intensity * (1f - t) * (1f - t);
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
