using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    public enum HealthTeam { Player, Enemy }

    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly bool IsEnergy;
        public readonly Vector3 Point;
        public readonly Health Source;

        public DamageInfo(float amount, bool isEnergy, Vector3 point, Health source)
        {
            Amount = Mathf.Max(0f, amount);
            IsEnergy = isEnergy;
            Point = point;
            Source = source;
        }
    }

    public readonly struct DamageResult
    {
        public readonly float RawAmount;
        public readonly float AppliedAmount;
        public readonly float RestoredCharge;
        public readonly bool WasShielded;
        public readonly bool Lethal;

        public DamageResult(float raw, float applied, float restored, bool shielded, bool lethal)
        {
            RawAmount = raw;
            AppliedAmount = applied;
            RestoredCharge = restored;
            WasShielded = shielded;
            Lethal = lethal;
        }
    }

    public delegate float DamageFilter(DamageInfo info, out float restoredCharge, out bool wasShielded);

    public sealed class Health : MonoBehaviour
    {
        private float invulnerabilityRemaining;

        public event Action<Health, DamageResult> Damaged;
        public event Action<Health> Died;

        public HealthTeam Team { get; private set; }
        public float Maximum { get; private set; }
        public float Current { get; private set; }
        public float Normalized => Maximum > 0f ? Mathf.Clamp01(Current / Maximum) : 0f;
        public bool IsAlive => Current > 0f;
        public DamageFilter Filter { get; set; }

        public void Initialize(float maximum, HealthTeam team, float spawnInvulnerability = 0f)
        {
            Maximum = Mathf.Max(1f, maximum);
            Current = Maximum;
            Team = team;
            invulnerabilityRemaining = Mathf.Max(0f, spawnInvulnerability);
        }

        private void Update()
        {
            // Do not spend spawn protection while the player is still on the Ready screen.
            if (PhaseZeroGame.Instance != null && PhaseZeroGame.Instance.Flow == GameFlow.Ready) return;
            if (invulnerabilityRemaining > 0f)
                invulnerabilityRemaining -= Mathf.Min(Time.deltaTime, 0.05f);
        }

        public bool TakeDamage(DamageInfo info)
        {
            if (!IsAlive || info.Amount <= 0f || invulnerabilityRemaining > 0f)
                return false;

            float restored = 0f;
            bool shielded = false;
            float applied = Filter != null
                ? Mathf.Max(0f, Filter(info, out restored, out shielded))
                : info.Amount;

            if (applied > 0f)
            {
                Current = Mathf.Max(0f, Current - applied);
                if (Team == HealthTeam.Player)
                    invulnerabilityRemaining = 0.18f;
            }

            bool lethal = !IsAlive;
            DamageResult result = new DamageResult(info.Amount, applied, restored, shielded, lethal);
            Damaged?.Invoke(this, result);
            if (lethal)
                Died?.Invoke(this);
            return true;
        }

        public void RestoreToFull()
        {
            Current = Maximum;
            invulnerabilityRemaining = 0f;
        }
    }
}
