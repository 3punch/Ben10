using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [RequireComponent(typeof(CharacterController), typeof(Health))]
    public sealed class DnaAlienController : MonoBehaviour
    {
        private enum AttackKind { None, Melee, Spit }

        private PhaseZeroGame game;
        private DnaAlienTuning tuning;
        private PhaseZeroAssets assets;
        private PhaseZeroVfx vfx;
        private ProceduralAudio audio;
        private CharacterController controller;
        private Health health;
        private ICharacterVisual visual;
        private CharacterAnimationInput visualInput;
        private Transform player;
        private Health playerHealth;
        private Vector3 spawnPosition;
        private float patrolRadius;
        private float patrolPhase;
        private float verticalVelocity;
        private float meleeCooldown;
        private float spitCooldown;
        private float windupRemaining;
        private AttackKind pendingAttack;
        private bool releaseAfterAnimation;
        private GameObject chargeOrb;
        private bool aggro;
        private bool dead;
        private float deathAge;
        private int avoidanceSide;

        public bool IsAlive => health != null && health.IsAlive;
        public Vector3 AimPosition => transform.position + Vector3.up * 1.45f;
        public Health Health => health;

        public void Initialize(
            PhaseZeroGame owner,
            EnemySpawnData spawn,
            Vector3 worldPosition,
            int index,
            PhaseZeroTuning settings,
            PhaseZeroAssets runtimeAssets,
            PhaseZeroVfx effects,
            ProceduralAudio proceduralAudio)
        {
            game = owner;
            tuning = settings.dnaAlien;
            assets = runtimeAssets;
            vfx = effects;
            audio = proceduralAudio;
            spawnPosition = worldPosition;
            patrolRadius = Mathf.Max(0f, spawn.patrolRadius);
            patrolPhase = index * 2.17f;
            avoidanceSide = index % 2 == 0 ? 1 : -1;
            transform.position = worldPosition;
            Vector3 towardPlaza = game.MissionFocusWorld - worldPosition;
            towardPlaza.y = 0f;
            if (towardPlaza.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(towardPlaza.normalized, Vector3.up);

            controller = GetComponent<CharacterController>();
            controller.height = 1.9f;
            controller.radius = 0.38f;
            controller.center = new Vector3(0f, 0.95f, 0f);
            controller.stepOffset = 0.3f;
            controller.slopeLimit = 45f;
            controller.skinWidth = 0.04f;
            controller.minMoveDistance = 0f;

            health = GetComponent<Health>();
            health.Initialize(tuning.maxHealth, HealthTeam.Enemy);
            health.Damaged += HandleDamaged;
            health.Died += HandleDied;

            visual = CharacterVisualFactory.CreateDnaAlien(transform, assets, $"DNAlien_{index + 1:00}_Visual");
            player = game.PlayerTransform;
            playerHealth = game.PlayerHealth;
            meleeCooldown = 0.5f + index * 0.3f;
            spitCooldown = 1.2f + index * 0.65f;

            chargeOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            chargeOrb.name = "TelegraphedSpitCharge";
            chargeOrb.transform.SetParent(visual.Muzzle, false);
            chargeOrb.transform.localScale = Vector3.one * 0.1f;
            Collider orbCollider = chargeOrb.GetComponent<Collider>();
            orbCollider.enabled = false;
            Destroy(orbCollider);
            chargeOrb.GetComponent<MeshRenderer>().sharedMaterial = assets.AcidBolt;
            chargeOrb.SetActive(false);
        }

        private void Update()
        {
            if (visual == null || game == null)
                return;
            float dt = CharacterAnimationLogic.SafeDeltaTime(Time.deltaTime);
            if (dead)
            {
                deathAge += dt;
                visualInput = new CharacterAnimationInput { deltaTime = dt, dead = true, grounded = true };
                if (deathAge > 2.8f) Destroy(gameObject);
                return;
            }
            if (!game.IsPlaying || player == null)
            {
                visualInput = new CharacterAnimationInput { deltaTime = dt, grounded = true };
                return;
            }

            meleeCooldown = Mathf.Max(0f, meleeCooldown - dt);
            spitCooldown = Mathf.Max(0f, spitCooldown - dt);
            Vector3 offset = player.position - transform.position;
            float verticalDistance = Mathf.Abs(offset.y);
            offset.y = 0f;
            float planarDistance = offset.magnitude;
            float fullDistance = Vector3.Distance(player.position + Vector3.up, AimPosition);
            if (!aggro && planarDistance <= tuning.aggroRange && verticalDistance < 24f)
                aggro = true;

            Vector3 moveDirection = Vector3.zero;
            bool windingUp = pendingAttack != AttackKind.None;
            if (windingUp)
            {
                windupRemaining -= dt;
                if (pendingAttack == AttackKind.Spit)
                {
                    float t = 1f - Mathf.Clamp01(windupRemaining / tuning.attackWindup);
                    chargeOrb.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 0.34f, t);
                }
                if (windupRemaining <= 0f)
                    releaseAfterAnimation = true;
            }
            else if (aggro)
            {
                if (planarDistance <= tuning.meleeRange && verticalDistance < 2.1f && meleeCooldown <= 0f)
                {
                    BeginAttack(AttackKind.Melee, dt);
                }
                else if (fullDistance <= tuning.spitRange && planarDistance > 4.5f && spitCooldown <= 0f && HasLineOfSight())
                {
                    BeginAttack(AttackKind.Spit, dt);
                }
                else if (planarDistance > tuning.meleeRange * 0.8f)
                {
                    moveDirection = planarDistance > 0.01f ? offset / planarDistance : Vector3.zero;
                }
            }
            else
            {
                patrolPhase += dt * 0.45f;
                Vector3 patrolTarget = spawnPosition + new Vector3(Mathf.Sin(patrolPhase), 0f, Mathf.Cos(patrolPhase)) * patrolRadius;
                Vector3 patrolOffset = patrolTarget - transform.position;
                patrolOffset.y = 0f;
                if (patrolOffset.magnitude > 0.35f)
                    moveDirection = patrolOffset.normalized * 0.35f;
            }

            moveDirection += Separation();
            if (moveDirection.sqrMagnitude > 1f) moveDirection.Normalize();
            moveDirection = AvoidArchitecture(moveDirection);

            if (aggro && planarDistance > 0.05f)
                FaceDirection(offset / planarDistance, dt, 10f);
            else if (moveDirection.sqrMagnitude > 0.02f)
                FaceDirection(moveDirection.normalized, dt, 6f);

            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            else verticalVelocity -= 24f * dt;
            float speedMultiplier = aggro ? 1f : 0.45f;
            controller.Move((moveDirection * tuning.moveSpeed * speedMultiplier + Vector3.up * verticalVelocity) * dt);

            visualInput = new CharacterAnimationInput
            {
                deltaTime = dt,
                speed01 = Mathf.Clamp01(moveDirection.magnitude * speedMultiplier),
                planarSpeed = new Vector2(controller.velocity.x, controller.velocity.z).magnitude,
                verticalSpeed = controller.velocity.y,
                grounded = controller.isGrounded,
            };
        }

        private void LateUpdate()
        {
            // Match Animator/Playables evaluation order so secondary bones and retarget poses compose cleanly.
            if (visual != null) visual.Tick(visualInput);
            if (releaseAfterAnimation)
            {
                releaseAfterAnimation = false;
                ExecuteAttack();
            }
        }

        private Vector3 Separation()
        {
            Vector3 separation = Vector3.zero;
            foreach (DnaAlienController other in game.Enemies)
            {
                if (other == null || other == this || !other.IsAlive) continue;
                Vector3 away = transform.position - other.transform.position;
                away.y = 0f;
                float distance = away.magnitude;
                if (distance > 0.01f && distance < 1.6f)
                    separation += away / distance * (1f - distance / 1.6f) * 0.9f;
            }
            return separation;
        }

        private Vector3 AvoidArchitecture(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.01f) return direction;
            direction.Normalize();
            RaycastHit[] hits = Physics.SphereCastAll(transform.position + Vector3.up * 0.9f, 0.4f, direction,
                1.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<Health>() != null) continue;
                Vector3 side = Vector3.Cross(Vector3.up, direction).normalized * avoidanceSide;
                return (direction * 0.25f + side).normalized;
            }
            return direction;
        }

        private void FaceDirection(Vector3 direction, float dt, float responsiveness)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction.normalized, Vector3.up),
                1f - Mathf.Exp(-dt * responsiveness));
        }

        private void BeginAttack(AttackKind kind, float dt)
        {
            pendingAttack = kind;
            windupRemaining = Mathf.Max(0f, tuning.attackWindup - dt); // This frame's Tick advances the clip too.
            releaseAfterAnimation = windupRemaining <= 0f;
            visual.TriggerAction(kind == AttackKind.Spit ? CharacterAction.Spit : CharacterAction.Melee, tuning.attackWindup);
            chargeOrb.SetActive(kind == AttackKind.Spit);
        }

        private void ExecuteAttack()
        {
            AttackKind executed = pendingAttack;
            pendingAttack = AttackKind.None;
            chargeOrb.SetActive(false);
            if (executed == AttackKind.None || !game.IsPlaying || !IsAlive || playerHealth == null || !playerHealth.IsAlive) return;

            if (executed == AttackKind.Melee)
            {
                meleeCooldown = tuning.meleeCooldown;
                Vector3 planar = player.position - transform.position;
                planar.y = 0f;
                if (planar.magnitude <= tuning.meleeRange + 0.45f && Mathf.Abs(player.position.y - transform.position.y) < 2.2f)
                    playerHealth.TakeDamage(new DamageInfo(tuning.meleeDamage, false, player.position + Vector3.up, health));
            }
            else if (executed == AttackKind.Spit)
            {
                spitCooldown = tuning.spitCooldown;
                if (!HasLineOfSight()) return;
                Vector3 origin = visual.Muzzle.position;
                Vector3 targetPoint = player.position + Vector3.up * 1.05f;
                GameObject projectileObject = new GameObject("DNAlienAcidProjectile");
                projectileObject.transform.position = origin;
                EnergyProjectile projectile = projectileObject.AddComponent<EnergyProjectile>();
                projectile.Initialize(game, health, playerHealth, targetPoint - origin, tuning.spitSpeed,
                    tuning.spitDamage, assets, vfx);
                audio.Play("spit", 0.45f);
            }
        }

        private bool HasLineOfSight()
        {
            Vector3 from = visual.Muzzle != null ? visual.Muzzle.position : AimPosition;
            Vector3 to = player.position + Vector3.up * 1.05f;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance < 0.1f) return true;
            RaycastHit[] hits = Physics.RaycastAll(from, delta / distance, distance + 0.3f, ~0,
                QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform)) continue;
                Health hitHealth = hit.collider.GetComponentInParent<Health>();
                if (hitHealth == playerHealth) return true;
                if (hitHealth != null && hitHealth.Team == HealthTeam.Enemy) continue;
                return false;
            }
            return true; // No obstruction before the target point is a clear line of sight.
        }

        private void HandleDamaged(Health _, DamageResult result)
        {
            if (result.AppliedAmount > 0f)
            {
                aggro = true;
                visual.TriggerHit();
            }
        }

        private void HandleDied(Health _)
        {
            if (dead) return;
            dead = true;
            pendingAttack = AttackKind.None;
            releaseAfterAnimation = false;
            chargeOrb.SetActive(false);
            controller.enabled = false;
            vfx.Burst(AimPosition, new Color(0.55f, 1.7f, 0.16f, 1f), 26, 6f, 0.42f);
            audio.Play("hit", 0.7f);
            game.NotifyEnemyDefeated(this);
        }

        private void OnDestroy()
        {
            if (health != null)
            {
                health.Damaged -= HandleDamaged;
                health.Died -= HandleDied;
            }
        }
    }
}
