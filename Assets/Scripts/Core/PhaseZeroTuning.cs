using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [Serializable]
    public sealed class PlayerTuning
    {
        public float maxHealth = 100f;
        public float benMoveSpeed = 6.5f;
        public float benSprintSpeed = 10f;
        public float alienMoveSpeed = 7.2f;
        public float flightSpeed = 11.5f;
        public float flightBoostSpeed = 18f;
        public float flightVerticalSpeed = 8f;
        public float jumpSpeed = 8.5f;
        public float gravity = 24f;
        public float meleeDamage = 34f;
        public float meleeRange = 2.6f;
        public float meleeCooldown = 0.48f;
        public float maxFlightHeight = 140f;
    }

    [Serializable]
    public sealed class OmnitrixTuning
    {
        public float maxCharge = 100f;
        public float initialCharge = 100f;
        public float transformCost = 8f;
        public float alienDrainPerSecond = 0.75f;
        public float benRechargePerSecond = 18f;
        public float transformCooldown = 1.25f;
        public float revertCooldown = 2f;
        public float depletedCooldown = 3f;
        public float transformLockSeconds = 0.35f;
    }

    [Serializable]
    public sealed class ChromastoneTuning
    {
        public float beamDps = 38f;
        public float beamRange = 55f;
        public float beamDrainPerSecond = 9f;
        public float shieldDrainPerSecond = 3f;
        public float flightDrainPerSecond = 1.5f;
        public float energyDamageMultiplier = 0.15f;
        public float physicalShieldMultiplier = 0.45f;
        public float absorbedChargeScale = 0.65f;
    }

    [Serializable]
    public sealed class DnaAlienTuning
    {
        public float maxHealth = 85f;
        public float moveSpeed = 4.2f;
        public float aggroRange = 30f;
        public float meleeRange = 2.25f;
        public float meleeDamage = 9f;
        public float meleeCooldown = 1.55f;
        public float spitRange = 22f;
        public float spitDamage = 8f;
        public float spitSpeed = 17f;
        public float spitCooldown = 2.8f;
        public float attackWindup = 0.45f;
    }

    [Serializable]
    public sealed class MissionTuning
    {
        public int enemyCount = 3;
        public float beaconRadius = 6f;
        public float beaconHoldSeconds = 1.6f;
        public float boundaryHalfSize = 244f;
    }

    [Serializable]
    public sealed class PhaseZeroTuning
    {
        public int schemaVersion = 1;
        public PlayerTuning player = new PlayerTuning();
        public OmnitrixTuning omnitrix = new OmnitrixTuning();
        public ChromastoneTuning chromastone = new ChromastoneTuning();
        public DnaAlienTuning dnaAlien = new DnaAlienTuning();
        public MissionTuning mission = new MissionTuning();

        public static PhaseZeroTuning Load()
        {
            TextAsset asset = Resources.Load<TextAsset>("PhaseZero/tuning");
            if (asset == null)
                throw new InvalidOperationException("Missing Resources/PhaseZero/tuning.json");

            PhaseZeroTuning tuning = JsonUtility.FromJson<PhaseZeroTuning>(asset.text);
            tuning.Validate();
            return tuning;
        }

        public void Validate()
        {
            if (schemaVersion != 1)
                throw new InvalidOperationException($"Unsupported tuning schema {schemaVersion}.");
            RequirePositive(player.maxHealth, nameof(player.maxHealth));
            RequirePositive(player.benMoveSpeed, nameof(player.benMoveSpeed));
            RequirePositive(player.gravity, nameof(player.gravity));
            RequirePositive(omnitrix.maxCharge, nameof(omnitrix.maxCharge));
            RequirePositive(chromastone.beamRange, nameof(chromastone.beamRange));
            RequirePositive(dnaAlien.maxHealth, nameof(dnaAlien.maxHealth));
            RequirePositive(mission.beaconHoldSeconds, nameof(mission.beaconHoldSeconds));
            if (mission.enemyCount < 1)
                throw new InvalidOperationException("Mission requires at least one enemy.");
            if (omnitrix.initialCharge < omnitrix.transformCost)
                throw new InvalidOperationException("Initial Omnitrix charge cannot pay for the first transformation.");
        }

        private static void RequirePositive(float value, string name)
        {
            if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidOperationException($"Tuning value {name} must be finite and positive.");
        }
    }

    public enum AlienForm
    {
        Ben = 0,
        Chromastone = 1,
    }

    /// <summary>Engine-independent Omnitrix rules, covered by EditMode tests.</summary>
    public sealed class OmnitrixState
    {
        private readonly OmnitrixTuning tuning;
        private readonly float flightDrainPerSecond;

        public event Action<AlienForm, bool> FormChanged;
        public AlienForm Form { get; private set; }
        public float Charge { get; private set; }
        public float Charge01 => Mathf.Clamp01(Charge / tuning.maxCharge);
        public float CooldownRemaining { get; private set; }
        public float LockRemaining { get; private set; }
        public bool IsAlien => Form != AlienForm.Ben;
        public bool AbilitiesUnlocked => IsAlien && LockRemaining <= 0f;

        public OmnitrixState(OmnitrixTuning tuning, float flightDrainPerSecond = 0f)
        {
            this.tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
            this.flightDrainPerSecond = Mathf.Max(0f, flightDrainPerSecond);
            Reset();
        }

        public void Reset()
        {
            Form = AlienForm.Ben;
            Charge = Mathf.Clamp(tuning.initialCharge, 0f, tuning.maxCharge);
            CooldownRemaining = 0f;
            LockRemaining = 0f;
        }

        public void Tick(float deltaTime, bool isFlying = false)
        {
            if (deltaTime <= 0f)
                return;

            CooldownRemaining = Mathf.Max(0f, CooldownRemaining - deltaTime);
            LockRemaining = Mathf.Max(0f, LockRemaining - deltaTime);

            if (Form == AlienForm.Ben)
            {
                RestoreCharge(tuning.benRechargePerSecond * deltaTime);
                return;
            }

            float drain = tuning.alienDrainPerSecond;
            if (isFlying)
                drain += flightDrainPerSecond;
            Charge = Mathf.Max(0f, Charge - drain * deltaTime);
            if (Charge <= 0f)
                ForceRevert(true);
        }

        public bool TryTransform(AlienForm requested, out string reason)
        {
            if (!Enum.IsDefined(typeof(AlienForm), requested))
            {
                reason = "Unknown form";
                return false;
            }
            if (requested == Form)
            {
                reason = string.Empty;
                return false;
            }
            if (LockRemaining > 0f)
            {
                reason = "Transformation in progress";
                return false;
            }
            if (CooldownRemaining > 0f)
            {
                reason = $"Omnitrix cooldown: {CooldownRemaining:0.0}s";
                return false;
            }
            if (requested != AlienForm.Ben && Charge < tuning.transformCost)
            {
                reason = "Omnitrix is recharging";
                return false;
            }

            if (requested != AlienForm.Ben)
                Charge = Mathf.Max(0f, Charge - tuning.transformCost);

            Form = requested;
            CooldownRemaining = requested == AlienForm.Ben
                ? tuning.revertCooldown
                : tuning.transformCooldown;
            LockRemaining = tuning.transformLockSeconds;
            FormChanged?.Invoke(Form, false);
            reason = string.Empty;
            return true;
        }

        public bool TryConsume(float amount)
        {
            if (amount <= 0f)
                return true;
            if (!IsAlien || Charge < amount)
                return false;

            Charge = Mathf.Max(0f, Charge - amount);
            if (Charge <= 0f)
            {
                ForceRevert(true);
                return false;
            }
            return true;
        }

        public void RestoreCharge(float amount)
        {
            if (amount > 0f)
                Charge = Mathf.Min(tuning.maxCharge, Charge + amount);
        }

        private void ForceRevert(bool depleted)
        {
            Form = AlienForm.Ben;
            Charge = 0f;
            CooldownRemaining = depleted ? tuning.depletedCooldown : tuning.revertCooldown;
            LockRemaining = tuning.transformLockSeconds;
            FormChanged?.Invoke(Form, depleted);
        }
    }

    public enum MissionPhase
    {
        NotStarted,
        EliminateSquad,
        AbsorbBeacon,
        Completed,
        Failed,
    }

    /// <summary>Mission rules with no scene or physics dependency.</summary>
    public sealed class MissionState
    {
        private float holdSeconds = 1.6f;

        public event Action<MissionPhase> PhaseChanged;
        public MissionPhase Phase { get; private set; } = MissionPhase.NotStarted;
        public int RemainingEnemies { get; private set; }
        public int TotalEnemies { get; private set; }
        public float Absorption01 { get; private set; }
        public float ElapsedSeconds { get; private set; }

        public void Start(int enemyCount, float requiredHoldSeconds)
        {
            if (enemyCount < 1)
                throw new ArgumentOutOfRangeException(nameof(enemyCount));
            if (requiredHoldSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(requiredHoldSeconds));

            TotalEnemies = enemyCount;
            RemainingEnemies = enemyCount;
            holdSeconds = requiredHoldSeconds;
            Absorption01 = 0f;
            ElapsedSeconds = 0f;
            SetPhase(MissionPhase.EliminateSquad);
        }

        public void Tick(float deltaTime, bool absorbHeld, AlienForm form, float distanceToBeacon, float beaconRadius)
        {
            if (deltaTime <= 0f || Phase == MissionPhase.Completed || Phase == MissionPhase.Failed ||
                Phase == MissionPhase.NotStarted)
                return;

            ElapsedSeconds += deltaTime;
            if (Phase != MissionPhase.AbsorbBeacon)
                return;

            bool valid = absorbHeld && form == AlienForm.Chromastone && distanceToBeacon <= beaconRadius;
            Absorption01 = valid
                ? Mathf.Min(1f, Absorption01 + deltaTime / holdSeconds)
                : Mathf.Max(0f, Absorption01 - deltaTime * 0.8f / holdSeconds);

            if (Absorption01 >= 1f)
                SetPhase(MissionPhase.Completed);
        }

        public void RegisterEnemyDefeated()
        {
            if (Phase != MissionPhase.EliminateSquad || RemainingEnemies <= 0)
                return;

            RemainingEnemies--;
            if (RemainingEnemies == 0)
                SetPhase(MissionPhase.AbsorbBeacon);
        }

        public void Fail()
        {
            if (Phase != MissionPhase.Completed && Phase != MissionPhase.Failed)
                SetPhase(MissionPhase.Failed);
        }

        private void SetPhase(MissionPhase phase)
        {
            if (Phase == phase)
                return;
            Phase = phase;
            PhaseChanged?.Invoke(phase);
        }
    }

    public static class CombatRules
    {
        public static float FilterIncomingDamage(
            float rawDamage,
            bool shieldActive,
            bool isEnergyDamage,
            ChromastoneTuning tuning,
            out float restoredCharge)
        {
            float damage = Mathf.Max(0f, rawDamage);
            restoredCharge = 0f;
            if (!shieldActive || damage <= 0f)
                return damage;

            float multiplier = isEnergyDamage
                ? Mathf.Clamp01(tuning.energyDamageMultiplier)
                : Mathf.Clamp01(tuning.physicalShieldMultiplier);
            float finalDamage = damage * multiplier;
            if (isEnergyDamage)
                restoredCharge = (damage - finalDamage) * Mathf.Max(0f, tuning.absorbedChargeScale);
            return finalDamage;
        }
    }
}
