using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    public enum CharacterBaseMotion { Ground, Jump, Fall, Flight, Death }
    public enum CharacterAction { None, Melee, Beam, Shield, Spit, Hit }

    /// <summary>Serializable importer-to-runtime socket contract; resolved against the final prefab hierarchy.</summary>
    [Serializable]
    public struct CharacterSocketDefinition
    {
        public HumanBodyBones bone;
        public string explicitName;
        public string sourceBoneName;
        public Vector3 localPosition;
        public Vector3 localEuler;

        /// <summary>
        /// Resolves a persistent binding whose child-local unit is one metre at visual-root scale 1.
        /// FBX armatures often retain 0.01/100 bone scales; compensating once avoids tiny badges/muzzles.
        /// </summary>
        public Transform Resolve(Transform root, Animator animator, string purpose)
        {
            if (root == null) return null;
            string bindingName = "PHASE3_SOCKET_" + purpose;
            Transform[] hierarchy = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform candidate in hierarchy)
                if (candidate.name == bindingName) return candidate;

            Transform source = null;
            bool explicitSocket = false;
            if (!string.IsNullOrEmpty(explicitName))
            {
                foreach (Transform candidate in hierarchy)
                {
                    if (candidate.name != explicitName) continue;
                    source = candidate;
                    explicitSocket = true;
                    break;
                }
            }
            if (source == null && animator != null && bone != HumanBodyBones.LastBone)
                source = animator.GetBoneTransform(bone);
            if (source == null)
            {
                string expected = !string.IsNullOrEmpty(sourceBoneName) ? sourceBoneName : bone.ToString();
                foreach (Transform candidate in hierarchy)
                    if (candidate.name == expected) { source = candidate; break; }
            }
            if (source == null) return null;

            var binding = new GameObject(bindingName).transform;
            binding.SetParent(source, false);
            binding.localPosition = explicitSocket ? Vector3.zero : Scale(localPosition, Reciprocal(source.lossyScale));
            binding.localRotation = explicitSocket ? Quaternion.identity : Quaternion.Euler(localEuler);
            Vector3 rootScale = root.lossyScale;
            binding.localScale = Scale(rootScale, Reciprocal(source.lossyScale));
            return binding;
        }

        private static Vector3 Reciprocal(Vector3 value) => new Vector3(
            Mathf.Abs(value.x) > 1e-6f ? 1f / value.x : 1f,
            Mathf.Abs(value.y) > 1e-6f ? 1f / value.y : 1f,
            Mathf.Abs(value.z) > 1e-6f ? 1f / value.z : 1f);
        private static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
    }

    public struct CharacterAnimationInput
    {
        public float deltaTime;
        public float speed01;
        public float planarSpeed;
        public float verticalSpeed;
        public bool grounded;
        public bool flying;
        public bool beam;
        public bool shield;
        public bool dead;
    }

    /// <summary>Gameplay-facing visual contract shared by procedural and approved FBX rigs.</summary>
    public interface ICharacterVisual
    {
        GameObject gameObject { get; }
        Transform transform { get; }
        Transform Muzzle { get; }
        Transform Chest { get; }
        Transform OmnitrixSocket { get; }
        bool IsImported { get; }
        string BackendLabel { get; }
        void Tick(CharacterAnimationInput input);
        void TriggerAttack();
        void TriggerAction(CharacterAction action, float releaseDelay = -1f);
        void TriggerHit();
    }

    public static class CharacterAnimationLogic
    {
        public const string Idle = "idle";
        public const string Walk = "walk";
        public const string Run = "run";
        public const string Jump = "jump";
        public const string Fall = "fall";
        public const string Flight = "flight";
        public const string Melee = "melee";
        public const string Beam = "beam";
        public const string Shield = "shield";
        public const string Spit = "spit";
        public const string Hit = "hit";
        public const string Death = "death";

        private static readonly string[] CoreRoles = { Idle, Walk, Run, Jump, Fall, Hit, Death };
        private static readonly string[] BenRoles = { Melee };
        private static readonly string[] ChromastoneRoles = { Flight, Beam, Shield };
        private static readonly string[] DnaRoles = { Melee, Spit };

        public static CharacterBaseMotion SelectBaseMotion(in CharacterAnimationInput input)
        {
            if (input.dead) return CharacterBaseMotion.Death;
            if (input.flying) return CharacterBaseMotion.Flight;
            if (!input.grounded) return input.verticalSpeed > 0.75f ? CharacterBaseMotion.Jump : CharacterBaseMotion.Fall;
            return CharacterBaseMotion.Ground;
        }

        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static float SafeDeltaTime(float deltaTime) =>
            deltaTime > 0f && IsFinite(deltaTime) ? Mathf.Min(deltaTime, 0.05f) : 0f;

        /// <summary>Idle/walk/run normalized weights from real metres/second, not input magnitude.</summary>
        public static Vector3 GroundWeights(float planarSpeed, float walkReference = 2f, float runReference = 6.5f)
        {
            if (!IsFinite(planarSpeed)) return Vector3.right;
            walkReference = IsFinite(walkReference) ? Mathf.Max(0.2f, walkReference) : 2f;
            runReference = IsFinite(runReference) ? runReference : 6.5f;
            runReference = Mathf.Max(walkReference + 0.2f, runReference);
            float speed = Mathf.Max(0f, planarSpeed);
            if (speed <= 0.05f) return Vector3.right;
            if (speed < walkReference)
            {
                float blend = speed / walkReference;
                return new Vector3(1f - blend, blend, 0f);
            }
            float runBlend = Mathf.Clamp01((speed - walkReference) / (runReference - walkReference));
            return new Vector3(0f, 1f - runBlend, runBlend);
        }

        public static float LocomotionPlaybackSpeed(float planarSpeed, float referenceSpeed)
        {
            if (!IsFinite(planarSpeed) || !IsFinite(referenceSpeed) || referenceSpeed <= 0f) return 1f;
            return Mathf.Clamp(Mathf.Max(0f, planarSpeed) / referenceSpeed, 0.1f, 3f);
        }

        public static bool SupportsRole(string characterId, string role)
        {
            if (characterId != "ben" && characterId != "chromastone" && characterId != "dnalien") return false;
            foreach (string required in RequiredRoles(characterId))
                if (required == role) return true;
            return false;
        }

        /// <summary>Procedural attack envelope: Sin(envelope*pi) peaks exactly at releaseTime.</summary>
        public static float ActionEnvelope(float age, float releaseTime, float duration)
        {
            if (!IsFinite(age) || !IsFinite(releaseTime) || !IsFinite(duration) ||
                age < 0f || age >= duration || duration <= 0f) return 0f;
            if (age < releaseTime) return 1f - 0.5f * Mathf.Clamp01(age / Mathf.Max(0.01f, releaseTime));
            return 0.5f * (1f - Mathf.Clamp01((age - releaseTime) / Mathf.Max(0.01f, duration - releaseTime)));
        }

        public static float ReleasePlaybackSpeed(float clipReleaseTime, float gameplayReleaseDelay)
        {
            if (!IsFinite(clipReleaseTime) || !IsFinite(gameplayReleaseDelay) ||
                gameplayReleaseDelay <= 0.01f || clipReleaseTime <= 0.01f) return 1f;
            return Mathf.Clamp(clipReleaseTime / gameplayReleaseDelay, 0.25f, 4f);
        }

        public static CharacterAction ContinuousAction(bool shield, bool beam)
        {
            if (shield) return CharacterAction.Shield;
            return beam ? CharacterAction.Beam : CharacterAction.None;
        }

        public static bool IsLoopingRole(string role) =>
            role == Idle || role == Walk || role == Run || role == Fall || role == Flight || role == Beam || role == Shield;

        public static bool IsKnownRole(string role) => IsLoopingRole(role) ||
            role == Jump || role == Melee || role == Spit || role == Hit || role == Death;

        public static string RoleForAction(CharacterAction action)
        {
            switch (action)
            {
                case CharacterAction.Melee: return Melee;
                case CharacterAction.Beam: return Beam;
                case CharacterAction.Shield: return Shield;
                case CharacterAction.Spit: return Spit;
                case CharacterAction.Hit: return Hit;
                default: return null;
            }
        }

        public static IEnumerable<string> RequiredRoles(string characterId)
        {
            foreach (string role in CoreRoles) yield return role;
            IEnumerable<string> specific = characterId == "ben" ? BenRoles :
                characterId == "chromastone" ? ChromastoneRoles : DnaRoles;
            foreach (string role in specific) yield return role;
        }

        public static string ValidateRoleSet(string characterId, Func<string, bool> exists)
        {
            if (characterId != "ben" && characterId != "chromastone" && characterId != "dnalien")
                return "Unknown character id: " + characterId;
            var missing = new List<string>();
            foreach (string role in RequiredRoles(characterId))
                if (!exists(role)) missing.Add(role);
            return missing.Count == 0 ? null : $"{characterId} is missing required clips: {string.Join(", ", missing)}";
        }
    }
}
