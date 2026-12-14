using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [Serializable]
    public sealed class CharacterClipEntry
    {
        public string role;
        public AnimationClip clip;
        public bool loop;
        public float releaseTime;
    }

    public sealed class CharacterAnimationSet : ScriptableObject
    {
        public string setId;
        public CharacterClipEntry[] clips = Array.Empty<CharacterClipEntry>();
        public float walkReferenceSpeed = 2f;
        public float runReferenceSpeed = 6.5f;
        public float locomotionFadeSeconds = 0.14f;
        public float actionFadeSeconds = 0.08f;

        public CharacterClipEntry Find(string role)
        {
            if (clips == null) return null;
            foreach (CharacterClipEntry entry in clips)
                if (entry != null && entry.role == role && entry.clip != null) return entry;
            return null;
        }

        public string ValidateFor(string characterId, bool requireHumanoidClips)
        {
            if (!IsFinitePositive(walkReferenceSpeed) || !IsFinitePositive(runReferenceSpeed) ||
                !IsFinitePositive(locomotionFadeSeconds) || !IsFinitePositive(actionFadeSeconds) ||
                runReferenceSpeed <= walkReferenceSpeed || walkReferenceSpeed > 30f || runReferenceSpeed > 40f ||
                locomotionFadeSeconds < .01f || locomotionFadeSeconds > 2f || actionFadeSeconds < .01f || actionFadeSeconds > 2f)
                return $"{setId}: invalid locomotion reference speeds or fade durations";
            var roles = new HashSet<string>();
            if (clips != null)
            {
                foreach (CharacterClipEntry entry in clips)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.role) || entry.clip == null)
                        return $"{setId}: malformed clip entry";
                    if (!CharacterAnimationLogic.IsKnownRole(entry.role)) return $"{setId}: unsupported clip role {entry.role}";
                    if (!roles.Add(entry.role)) return $"{setId}: duplicate clip role {entry.role}";
                    if (entry.clip.legacy || entry.clip.length < 0.04f || entry.clip.length > 15f)
                        return $"{setId}/{entry.role}: invalid clip length or legacy mode";
                    if (requireHumanoidClips && !entry.clip.isHumanMotion)
                        return $"{setId}/{entry.role}: clip is not a Unity Humanoid muscle clip";
                    if (entry.clip.isLooping != entry.loop)
                        return $"{setId}/{entry.role}: loop flag differs from the imported AnimationClip";
                    if (requireHumanoidClips && entry.loop != CharacterAnimationLogic.IsLoopingRole(entry.role))
                        return $"{setId}/{entry.role}: gameplay loop contract is incorrect";
                    if ((entry.role == CharacterAnimationLogic.Spit || entry.role == CharacterAnimationLogic.Melee) && entry.releaseTime < 0.02f)
                        return $"{setId}/{entry.role}: releaseTime is required for impact synchronization";
                    if (float.IsNaN(entry.releaseTime) || float.IsInfinity(entry.releaseTime) ||
                        entry.releaseTime < 0f || entry.releaseTime > entry.clip.length + 0.001f)
                        return $"{setId}/{entry.role}: release time lies outside the clip";
                }
            }
            return CharacterAnimationLogic.ValidateRoleSet(characterId, role => roles.Contains(role));
        }

        private static bool IsFinitePositive(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f;
    }
}
