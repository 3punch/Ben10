using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    public sealed class EnergyProjectile : MonoBehaviour
    {
        private PhaseZeroGame game;
        private Health source;
        private Health target;
        private PhaseZeroVfx vfx;
        private Vector3 velocity;
        private float damage;
        private float lifetime = 4f;

        public void Initialize(
            PhaseZeroGame owner,
            Health projectileSource,
            Health intendedTarget,
            Vector3 direction,
            float speed,
            float hitDamage,
            PhaseZeroAssets assets,
            PhaseZeroVfx effects)
        {
            game = owner;
            source = projectileSource;
            target = intendedTarget;
            vfx = effects;
            velocity = direction.normalized * speed;
            damage = hitDamage;
            transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "AcidOrbVisual";
            orb.transform.SetParent(transform, false);
            orb.transform.localScale = Vector3.one * 0.28f;
            Collider orbCollider = orb.GetComponent<Collider>();
            orbCollider.enabled = false;
            Destroy(orbCollider);
            MeshRenderer renderer = orb.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = assets.AcidBolt;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.18f;
            trail.startWidth = 0.2f;
            trail.endWidth = 0f;
            trail.minVertexDistance = 0.05f;
            trail.sharedMaterial = assets.AcidBolt;
            trail.startColor = new Color(0.65f, 1f, 0.12f, 0.85f);
            trail.endColor = new Color(0.4f, 0.8f, 0.05f, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        private void Update()
        {
            if (game == null || !game.IsPlaying)
                return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            lifetime -= dt;
            if (lifetime <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 previous = transform.position;
            Vector3 step = velocity * dt;
            float distance = step.magnitude;
            if (distance > 0.0001f)
            {
                RaycastHit[] hits = Physics.RaycastAll(previous, step / distance, distance + 0.14f, ~0,
                    QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                {
                    if (source != null && (hit.collider.transform == source.transform || hit.collider.transform.IsChildOf(source.transform)))
                        continue;
                    Health hitHealth = hit.collider.GetComponentInParent<Health>();
                    if (hitHealth != null && hitHealth.Team == HealthTeam.Enemy)
                        continue;

                    transform.position = hit.point;
                    if (hitHealth == target && target != null && target.IsAlive)
                        target.TakeDamage(new DamageInfo(damage, true, hit.point, source));
                    vfx.Burst(hit.point, new Color(0.65f, 1.8f, 0.12f, 1f), 12, 4f, 0.3f);
                    Destroy(gameObject);
                    return;
                }
            }
            transform.position = previous + step;
        }
    }
}
