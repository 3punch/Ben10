using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    public sealed class PlayerAbilities : MonoBehaviour
    {
        private PhaseZeroGame game;
        private PhaseZeroTuning tuning;
        private PlayerMotor motor;
        private ThirdPersonCamera cameraRig;
        private Health health;
        private PhaseZeroAssets assets;
        private PhaseZeroVfx vfx;
        private ProceduralAudio audio;
        private ICharacterVisual benVisual;
        private ICharacterVisual chromastoneVisual;
        private GameObject shieldObject;
        private LineRenderer beamLine;
        private Light beamLight;
        private AudioSource beamAudio;
        private Coroutine scaleRoutine;
        private float meleeCooldown;
        private float invulnerabilityRemaining;
        private float impactFlash;
        private float beamFxTimer;
        private float hitMarkerTimer;
        private float absorbToastCooldown;
        private float beamFrameDeltaTime;
        private bool beamFrameRequested;

        public OmnitrixState Omnitrix { get; private set; }
        public ICharacterVisual ActiveVisual { get; private set; }
        public bool IsBeamActive { get; private set; }
        public bool IsShieldActive { get; private set; }
        public bool IsAiming => IsBeamActive || IsShieldActive;
        public bool CanUseAlienAbilities => Omnitrix != null && Omnitrix.Form == AlienForm.Chromastone && Omnitrix.AbilitiesUnlocked;

        public void Initialize(
            PhaseZeroGame owner,
            PhaseZeroTuning settings,
            OmnitrixState omnitrix,
            PlayerMotor playerMotor,
            ThirdPersonCamera camera,
            Health playerHealth,
            PhaseZeroAssets runtimeAssets,
            PhaseZeroVfx effects,
            ProceduralAudio proceduralAudio)
        {
            game = owner;
            tuning = settings;
            Omnitrix = omnitrix;
            motor = playerMotor;
            cameraRig = camera;
            health = playerHealth;
            assets = runtimeAssets;
            vfx = effects;
            audio = proceduralAudio;

            Transform forms = new GameObject("CharacterForms_PhaseThree").transform;
            forms.SetParent(transform, false);
            benVisual = CharacterVisualFactory.CreateBen(forms, assets);
            chromastoneVisual = CharacterVisualFactory.CreateChromastone(forms, assets);
            benVisual.gameObject.SetActive(true);
            chromastoneVisual.gameObject.SetActive(false);
            ActiveVisual = benVisual;

            CreateShield();
            CreateBeam();

            Omnitrix.FormChanged += HandleFormChanged;
            health.Filter = FilterDamage;
            health.Damaged += HandleDamaged;
        }

        private void CreateShield()
        {
            shieldObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shieldObject.name = "ChromastoneEnergyShield";
            shieldObject.transform.SetParent(transform, false);
            shieldObject.transform.localPosition = new Vector3(0f, 1.05f, 0.05f);
            shieldObject.transform.localScale = new Vector3(2.45f, 2.55f, 2.45f);
            Collider collider = shieldObject.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            MeshRenderer renderer = shieldObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = assets.Shield;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            shieldObject.SetActive(false);
        }

        private void CreateBeam()
        {
            GameObject beamObject = new GameObject("ChromastoneBeam");
            beamObject.transform.SetParent(transform, false);
            beamLine = beamObject.AddComponent<LineRenderer>();
            beamLine.useWorldSpace = true;
            beamLine.positionCount = 2;
            beamLine.startWidth = 0.18f;
            beamLine.endWidth = 0.075f;
            beamLine.numCapVertices = 5;
            beamLine.sharedMaterial = assets.Beam;
            beamLine.startColor = new Color(1f, 0.24f, 0.72f, 1f);
            beamLine.endColor = new Color(0.28f, 1f, 0.68f, 1f);
            beamLine.shadowCastingMode = ShadowCastingMode.Off;
            beamLine.receiveShadows = false;
            beamLine.enabled = false;

            GameObject lightObject = new GameObject("BeamImpactLight");
            lightObject.transform.SetParent(transform, false);
            beamLight = lightObject.AddComponent<Light>();
            beamLight.type = LightType.Point;
            beamLight.color = new Color(0.35f, 1f, 0.7f);
            beamLight.range = 6f;
            beamLight.intensity = 2.2f;
            beamLight.shadows = LightShadows.None;
            beamLight.enabled = false;

            beamAudio = gameObject.AddComponent<AudioSource>();
            beamAudio.clip = audio.BeamLoop;
            beamAudio.loop = true;
            beamAudio.playOnAwake = false;
            beamAudio.spatialBlend = 0f;
            beamAudio.volume = 0.3f;
        }

        private void Update()
        {
            beamFrameRequested = false;
            beamFrameDeltaTime = 0f;
            if (game == null || Omnitrix == null)
                return;
            if (!game.IsPlaying)
            {
                StopActiveAbilities();
                return;
            }

            float dt = CharacterAnimationLogic.SafeDeltaTime(Time.deltaTime);
            meleeCooldown = Mathf.Max(0f, meleeCooldown - dt);
            invulnerabilityRemaining = Mathf.Max(0f, invulnerabilityRemaining - dt);
            impactFlash = Mathf.Max(0f, impactFlash - dt * 3.5f);
            beamFxTimer -= dt;
            hitMarkerTimer -= dt;
            absorbToastCooldown -= dt;
            assets.Shield.SetFloat("_Impact", impactFlash);

            Omnitrix.Tick(dt, motor.IsFlying);
            if (!game.CanControl)
            {
                StopActiveAbilities();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Tab))
                RequestTransform(Omnitrix.Form == AlienForm.Ben ? AlienForm.Chromastone : AlienForm.Ben);
            if (Input.GetKeyDown(KeyCode.Alpha1)) RequestTransform(AlienForm.Ben);
            if (Input.GetKeyDown(KeyCode.Alpha2)) RequestTransform(AlienForm.Chromastone);

            bool shieldWanted = CanUseAlienAbilities && Input.GetMouseButton(1);
            if (shieldWanted && Omnitrix.TryConsume(tuning.chromastone.shieldDrainPerSecond * dt))
                SetShield(true);
            else
                SetShield(false);

            bool beamWanted = CanUseAlienAbilities && !IsShieldActive && Input.GetMouseButton(0);
            if (beamWanted && Omnitrix.TryConsume(tuning.chromastone.beamDrainPerSecond * dt))
            {
                // Trace damage/VFX after ActiveVisual.Tick so the hand socket and gameplay ray share one pose.
                beamFrameRequested = true;
                beamFrameDeltaTime = dt;
                BeginBeam();
            }
            else
            {
                StopBeam();
            }

            if (Omnitrix.Form == AlienForm.Ben && Omnitrix.LockRemaining <= 0f &&
                Input.GetMouseButtonDown(0) && meleeCooldown <= 0f)
            {
                Melee();
            }
        }

        private void LateUpdate()
        {
            if (ActiveVisual == null || motor == null || game == null)
                return;
            bool traceBeam = beamFrameRequested && IsBeamActive && ActiveVisual == chromastoneVisual &&
                game.IsPlaying && game.CanControl;
            float beamDt = beamFrameDeltaTime;
            beamFrameRequested = false;
            beamFrameDeltaTime = 0f;
            ActiveVisual.Tick(new CharacterAnimationInput
            {
                deltaTime = CharacterAnimationLogic.SafeDeltaTime(Time.deltaTime),
                speed01 = motor.Speed01,
                planarSpeed = motor.PlanarSpeed,
                verticalSpeed = motor.VerticalSpeed,
                grounded = motor.IsGrounded,
                flying = motor.IsFlying,
                beam = IsBeamActive,
                shield = IsShieldActive,
                dead = game.Flow == GameFlow.Failed,
            });
            if (traceBeam) FireBeam(beamDt);
            else if (IsBeamActive) StopBeam();
        }

        private void RequestTransform(AlienForm form)
        {
            if (!Omnitrix.TryTransform(form, out string reason) && !string.IsNullOrEmpty(reason))
                game.Hud?.ShowToast(reason, 1.25f);
        }

        private void HandleFormChanged(AlienForm form, bool depleted)
        {
            StopActiveAbilities();
            motor.StopFlight();
            benVisual.gameObject.SetActive(form == AlienForm.Ben);
            chromastoneVisual.gameObject.SetActive(form == AlienForm.Chromastone);
            ActiveVisual = form == AlienForm.Ben ? benVisual : chromastoneVisual;
            ActiveVisual.gameObject.SetActive(true);
            invulnerabilityRemaining = 0.42f;
            vfx.Transformation(transform.position);
            audio.Play("transform", 0.8f);

            if (scaleRoutine != null) StopCoroutine(scaleRoutine);
            scaleRoutine = StartCoroutine(ScaleIn(ActiveVisual.transform));
            if (depleted)
                game.Hud?.ShowToast("Omnitrix depleted — returned to Ben", 2.2f);
            else
                game.Hud?.ShowToast(form == AlienForm.Chromastone ? "CHROMASTONE" : "BEN TENNYSON", 1.3f);
        }

        private static IEnumerator ScaleIn(Transform target)
        {
            const float duration = 0.32f;
            float age = 0f;
            while (age < duration && target != null)
            {
                age += Time.deltaTime;
                float t = Mathf.Clamp01(age / duration);
                float scale = Mathf.SmoothStep(0.08f, 1f, t);
                target.localScale = Vector3.one * scale;
                yield return null;
            }
            if (target != null) target.localScale = Vector3.one;
        }

        private void BeginBeam()
        {
            if (IsBeamActive) return;
            IsBeamActive = true;
            beamLine.enabled = true;
            beamLight.enabled = true;
            beamAudio.Play();
        }

        private void FireBeam(float dt)
        {
            Vector3 origin = chromastoneVisual.Muzzle != null
                ? chromastoneVisual.Muzzle.position
                : transform.position + Vector3.up * 1.4f;
            Vector3 aimPoint = cameraRig.GetAimPoint(tuning.chromastone.beamRange);
            Vector3 direction = (aimPoint - origin).normalized;
            Vector3 end = origin + direction * tuning.chromastone.beamRange;
            Vector3 impactNormal = -direction;

            bool beamHit = Physics.Raycast(origin, direction, out RaycastHit hit, tuning.chromastone.beamRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (beamHit)
            {
                end = hit.point;
                impactNormal = hit.normal;
                Health target = hit.collider.GetComponentInParent<Health>();
                if (target != null && target.Team == HealthTeam.Enemy && target.IsAlive)
                {
                    target.TakeDamage(new DamageInfo(tuning.chromastone.beamDps * dt, true, hit.point, health));
                    if (hitMarkerTimer <= 0f)
                    {
                        game.Hud?.RegisterHit();
                        hitMarkerTimer = 0.12f;
                    }
                }
            }

            beamLine.SetPosition(0, origin);
            beamLine.SetPosition(1, end);
            beamLight.transform.position = end + impactNormal * 0.25f;
            if (beamFxTimer <= 0f)
            {
                vfx.BeamImpact(end, impactNormal);
                beamFxTimer = 0.075f;
            }
        }

        private void Melee()
        {
            meleeCooldown = tuning.player.meleeCooldown;
            benVisual.TriggerAttack();
            audio.Play("melee", 0.65f);
            Vector3 centre = transform.position + Vector3.up * 1.05f + transform.forward * 1.25f;
            Collider[] hits = Physics.OverlapSphere(centre, 1.45f, ~0, QueryTriggerInteraction.Ignore);
            HashSet<Health> damaged = new HashSet<Health>();
            bool connected = false;

            foreach (Collider hit in hits)
            {
                Health target = hit.GetComponentInParent<Health>();
                if (target == null || target.Team != HealthTeam.Enemy || !target.IsAlive || !damaged.Add(target))
                    continue;
                Vector3 offset = target.transform.position - transform.position;
                offset.y = 0f;
                if (offset.magnitude > tuning.player.meleeRange || Vector3.Dot(transform.forward, offset.normalized) < 0.05f)
                    continue;

                Vector3 from = transform.position + Vector3.up * 1.1f;
                Vector3 to = target.transform.position + Vector3.up * 1.1f;
                if (Physics.Raycast(from, (to - from).normalized, out RaycastHit obstruction, Vector3.Distance(from, to),
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    obstruction.collider.GetComponentInParent<Health>() != target)
                    continue;

                Vector3 impact = target.transform.position + Vector3.up * 1.1f;
                target.TakeDamage(new DamageInfo(tuning.player.meleeDamage, false, impact, health));
                vfx.Burst(impact, new Color(0.3f, 1.8f, 0.7f, 1f), 10, 4f, 0.26f);
                connected = true;
            }

            if (connected)
            {
                audio.Play("hit", 0.55f);
                cameraRig.AddShake(0.1f);
                game.Hud?.RegisterHit();
            }
        }

        private float FilterDamage(DamageInfo info, out float restoredCharge, out bool wasShielded)
        {
            wasShielded = IsShieldActive;
            restoredCharge = 0f;
            if (invulnerabilityRemaining > 0f)
                return 0f;

            float finalDamage = CombatRules.FilterIncomingDamage(info.Amount, IsShieldActive, info.IsEnergy,
                tuning.chromastone, out restoredCharge);
            if (restoredCharge > 0f)
            {
                Omnitrix.RestoreCharge(restoredCharge);
                impactFlash = 1f;
                vfx.Burst(info.Point, new Color(0.25f, 2.2f, 0.8f, 1f), 9, 3.5f, 0.28f);
                audio.Play("absorb", 0.5f);
                if (absorbToastCooldown <= 0f)
                {
                    game.Hud?.ShowToast($"Energy absorbed  +{restoredCharge:0} charge", 1.1f);
                    absorbToastCooldown = 0.65f;
                }
            }
            return finalDamage;
        }

        private void HandleDamaged(Health _, DamageResult result)
        {
            if (result.AppliedAmount > 0f)
            {
                cameraRig.AddShake(Mathf.Clamp(result.AppliedAmount * 0.012f, 0.04f, 0.16f));
                ActiveVisual?.TriggerHit();
                audio.Play("hit", 0.4f);
                game.Hud?.NotifyPlayerDamaged();
            }
        }

        private void SetShield(bool active)
        {
            IsShieldActive = active && Omnitrix.Form == AlienForm.Chromastone;
            if (shieldObject.activeSelf != IsShieldActive)
                shieldObject.SetActive(IsShieldActive);
        }

        private void StopBeam()
        {
            beamFrameRequested = false;
            beamFrameDeltaTime = 0f;
            if (!IsBeamActive)
                return;
            IsBeamActive = false;
            beamLine.enabled = false;
            beamLight.enabled = false;
            beamAudio.Stop();
        }

        public void StopActiveAbilities()
        {
            StopBeam();
            SetShield(false);
        }

        private void OnDestroy()
        {
            if (Omnitrix != null) Omnitrix.FormChanged -= HandleFormChanged;
            if (health != null)
            {
                health.Filter = null;
                health.Damaged -= HandleDamaged;
            }
        }
    }
}
