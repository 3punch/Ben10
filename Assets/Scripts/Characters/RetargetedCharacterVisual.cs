using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Ben10.PhaseZero
{
    /// <summary>
    /// Shared Humanoid muscle clips retargeted through Unity Playables. CharacterController
    /// remains authoritative; root motion is always disabled.
    /// </summary>
    public sealed class RetargetedCharacterVisual : MonoBehaviour, ICharacterVisual
    {
        private sealed class ClipSlot
        {
            public string role;
            public AnimationClip clip;
            public AnimationClipPlayable playable;
            public int port;
            public bool loop;
            public float releaseTime;
            public float weight;
            public bool clamped;
            public CharacterBaseMotion baseMotion;
            public CharacterAction action;

            public void Restart(double speed = 1.0)
            {
                playable.SetTime(0.0);
                playable.SetSpeed(speed);
                playable.Play();
                clamped = false;
            }

            public void ClampAtEnd()
            {
                if (loop || clamped || weight <= 0.0001f || playable.GetTime() < clip.length - 0.001) return;
                playable.SetTime(Mathf.Max(0f, clip.length - 0.001f));
                playable.Pause();
                clamped = true;
            }
        }

        [SerializeField] private string characterId;
        [SerializeField] private Animator rigAnimator;
        [SerializeField] private CharacterAnimationSet animationSet;
        [SerializeField] private CharacterSocketDefinition muzzleDefinition;
        [SerializeField] private CharacterSocketDefinition chestDefinition;
        [SerializeField] private CharacterSocketDefinition omnitrixDefinition;
        [SerializeField] private bool addProceduralOmnitrix;
        [SerializeField] private string sourceSha256;

        private PlayableGraph graph;
        private AnimationMixerPlayable groundMixer;
        private AnimationMixerPlayable baseMixer;
        private AnimationMixerPlayable actionMixer;
        private AnimationLayerMixerPlayable layerMixer;
        private AvatarMask upperBodyMask;
        private ClipSlot idleSlot, walkSlot, runSlot;
        private readonly List<ClipSlot> specialBaseSlots = new List<ClipSlot>();
        private readonly Dictionary<CharacterBaseMotion, ClipSlot> baseByMotion = new Dictionary<CharacterBaseMotion, ClipSlot>();
        private readonly List<ClipSlot> actionSlots = new List<ClipSlot>();
        private readonly Dictionary<CharacterAction, ClipSlot> actionByKind = new Dictionary<CharacterAction, ClipSlot>();
        private readonly List<Transform> secondaryBones = new List<Transform>();
        private readonly List<Quaternion> secondaryAnimated = new List<Quaternion>();
        private CharacterBaseMotion currentBase = CharacterBaseMotion.Ground;
        private CharacterAction activeOneShot;
        private CharacterAction lastContinuous;
        private float oneShotRemaining;
        private float groundWeight = 1f;
        private float secondaryPhase;
        private bool initialized;

        public Transform Muzzle { get; private set; }
        public Transform Chest { get; private set; }
        public Transform OmnitrixSocket { get; private set; }
        public bool IsImported => true;
        public string BackendLabel => $"FBX Humanoid · {characterId} · {(string.IsNullOrEmpty(sourceSha256) ? "local" : sourceSha256.Substring(0, Math.Min(8, sourceSha256.Length)))}";
        public string CharacterId => characterId;
        public Animator RigAnimator => rigAnimator;
        public CharacterAnimationSet AnimationSet => animationSet;
        public string SourceSha256 => sourceSha256;
        public bool AddProceduralOmnitrix => addProceduralOmnitrix;
        public bool HasValidGraph => graph.IsValid();
        public CharacterBaseMotion CurrentBaseMotion => currentBase;
        public CharacterAction ActiveAction => lastContinuous != CharacterAction.None ? lastContinuous : activeOneShot;

        public void ConfigureForEditor(
            string id, Animator animator, CharacterAnimationSet clips,
            CharacterSocketDefinition muzzle, CharacterSocketDefinition chest, CharacterSocketDefinition omnitrix,
            bool proceduralBadge, string sha256)
        {
            characterId = id;
            rigAnimator = animator;
            animationSet = clips;
            muzzleDefinition = muzzle;
            chestDefinition = chest;
            omnitrixDefinition = omnitrix;
            addProceduralOmnitrix = proceduralBadge;
            sourceSha256 = sha256;
        }

        public string ValidatePrefabContract()
        {
            if (rigAnimator == null || rigAnimator.avatar == null || !rigAnimator.avatar.isValid || !rigAnimator.avatar.isHuman)
                return $"{characterId}: Animator requires a valid Unity Humanoid Avatar";
            if (animationSet == null) return $"{characterId}: CharacterAnimationSet is missing";
            return animationSet.ValidateFor(characterId, true);
        }

        public void Initialize(bool alwaysAnimate)
        {
            if (initialized) return;
            string error = ValidatePrefabContract();
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            initialized = true;
            rigAnimator.applyRootMotion = false;
            rigAnimator.updateMode = AnimatorUpdateMode.Normal;
            Muzzle = ResolveSocket(muzzleDefinition, "Muzzle");
            Chest = ResolveSocket(chestDefinition, "Chest");
            OmnitrixSocket = ResolveSocket(omnitrixDefinition, "Omnitrix");
            CaptureSecondaryBones();
            rigAnimator.cullingMode = alwaysAnimate || secondaryBones.Count > 0
                ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;
            if (Application.isPlaying) BuildGraph();
        }

        private Transform ResolveSocket(CharacterSocketDefinition definition, string purpose)
        {
            Transform socket = definition.Resolve(transform, rigAnimator, purpose);
            if (socket == null)
                throw new InvalidOperationException($"{characterId}: cannot resolve socket bone {definition.bone}/{definition.sourceBoneName}; add {definition.explicitName} or map the bone");
            return socket;
        }

        private void CaptureSecondaryBones()
        {
            foreach (Transform item in rigAnimator.GetComponentsInChildren<Transform>(true))
            {
                string lower = item.name.ToLowerInvariant();
                if (!lower.Contains("tentacle") && !lower.Contains("tendril")) continue;
                secondaryBones.Add(item);
                secondaryAnimated.Add(item.localRotation);
            }
        }

        private void BuildGraph()
        {
            graph = PlayableGraph.Create($"PhaseThree_{characterId}_{GetInstanceID()}");
            // Tick is the single evaluation point: gameplay LateUpdate reads sockets from this exact pose.
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "RetargetedHumanoid", rigAnimator);

            idleSlot = CreateSlot(CharacterAnimationLogic.Idle, CharacterBaseMotion.Ground, CharacterAction.None, true);
            walkSlot = CreateSlot(CharacterAnimationLogic.Walk, CharacterBaseMotion.Ground, CharacterAction.None, true);
            runSlot = CreateSlot(CharacterAnimationLogic.Run, CharacterBaseMotion.Ground, CharacterAction.None, true);
            groundMixer = AnimationMixerPlayable.Create(graph, 3, true);
            ConnectGround(idleSlot, 0);
            ConnectGround(walkSlot, 1);
            ConnectGround(runSlot, 2);
            groundMixer.SetInputWeight(0, 1f);

            AddSpecialBase(CharacterBaseMotion.Jump, CharacterAnimationLogic.Jump);
            AddSpecialBase(CharacterBaseMotion.Fall, CharacterAnimationLogic.Fall);
            if (CharacterAnimationLogic.SupportsRole(characterId, CharacterAnimationLogic.Flight) &&
                animationSet.Find(CharacterAnimationLogic.Flight) != null)
                AddSpecialBase(CharacterBaseMotion.Flight, CharacterAnimationLogic.Flight);
            AddSpecialBase(CharacterBaseMotion.Death, CharacterAnimationLogic.Death);
            baseMixer = AnimationMixerPlayable.Create(graph, specialBaseSlots.Count + 1, true);
            graph.Connect(groundMixer, 0, baseMixer, 0);
            baseMixer.SetInputWeight(0, 1f);
            foreach (ClipSlot slot in specialBaseSlots)
            {
                graph.Connect(slot.playable, 0, baseMixer, slot.port);
                baseMixer.SetInputWeight(slot.port, 0f);
            }

            AddAction(CharacterAction.Melee, CharacterAnimationLogic.Melee);
            AddAction(CharacterAction.Beam, CharacterAnimationLogic.Beam);
            AddAction(CharacterAction.Shield, CharacterAnimationLogic.Shield);
            AddAction(CharacterAction.Spit, CharacterAnimationLogic.Spit);
            AddAction(CharacterAction.Hit, CharacterAnimationLogic.Hit);
            actionMixer = AnimationMixerPlayable.Create(graph, Math.Max(1, actionSlots.Count), true);
            foreach (ClipSlot slot in actionSlots)
            {
                graph.Connect(slot.playable, 0, actionMixer, slot.port);
                actionMixer.SetInputWeight(slot.port, 0f);
            }

            upperBodyMask = CreateUpperBodyMask();
            layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(baseMixer, 0, layerMixer, 0);
            graph.Connect(actionMixer, 0, layerMixer, 1);
            layerMixer.SetInputWeight(0, 1f);
            layerMixer.SetInputWeight(1, 0f);
            layerMixer.SetLayerAdditive(1, false);
            layerMixer.SetLayerMaskFromAvatarMask(1, upperBodyMask);
            output.SetSourcePlayable(layerMixer);
            graph.Play();
        }

        private ClipSlot CreateSlot(string role, CharacterBaseMotion baseMotion, CharacterAction action, bool footIk)
        {
            CharacterClipEntry entry = animationSet.Find(role);
            if (entry == null) throw new InvalidOperationException($"{characterId}: required clip {role} is unavailable");
            AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, entry.clip);
            playable.SetApplyFootIK(footIk);
            playable.SetApplyPlayableIK(false);
            return new ClipSlot
            {
                role = role, clip = entry.clip, playable = playable, loop = entry.loop,
                releaseTime = entry.releaseTime, baseMotion = baseMotion, action = action,
            };
        }

        private void ConnectGround(ClipSlot slot, int port)
        {
            slot.port = port;
            graph.Connect(slot.playable, 0, groundMixer, port);
        }

        private void AddSpecialBase(CharacterBaseMotion motion, string role)
        {
            ClipSlot slot = CreateSlot(role, motion, CharacterAction.None, false);
            slot.port = specialBaseSlots.Count + 1;
            specialBaseSlots.Add(slot);
            baseByMotion.Add(motion, slot);
        }

        private void AddAction(CharacterAction action, string role)
        {
            if (!CharacterAnimationLogic.SupportsRole(characterId, role) || animationSet.Find(role) == null) return;
            ClipSlot slot = CreateSlot(role, CharacterBaseMotion.Ground, action, false);
            slot.port = actionSlots.Count;
            actionSlots.Add(slot);
            actionByKind.Add(action, slot);
        }

        private static AvatarMask CreateUpperBodyMask()
        {
            var mask = new AvatarMask { name = "PhaseThree_UpperBodyMask" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            return mask;
        }

        public void TriggerAttack()
        {
            // Player melee is immediate; DNAlien uses TriggerAction(Melee, windup) to play from frame zero.
            if (!actionByKind.TryGetValue(CharacterAction.Melee, out ClipSlot slot)) return;
            slot.Restart();
            float impactTime = Mathf.Clamp(slot.releaseTime, 0f, Mathf.Max(0f, slot.clip.length - 0.02f));
            slot.playable.SetTime(impactTime);
            foreach (ClipSlot other in actionSlots) other.weight = other == slot ? 1f : 0f;
            activeOneShot = CharacterAction.Melee;
            oneShotRemaining = Mathf.Max(0.02f, slot.clip.length - impactTime);
        }
        public void TriggerHit() => TriggerAction(CharacterAction.Hit);

        public void TriggerAction(CharacterAction action, float releaseDelay = -1f)
        {
            if (action == CharacterAction.None || !actionByKind.TryGetValue(action, out ClipSlot slot)) return;
            double speed = CharacterAnimationLogic.ReleasePlaybackSpeed(slot.releaseTime, releaseDelay);
            slot.Restart(speed);
            activeOneShot = action;
            oneShotRemaining = slot.clip.length / (float)speed;
        }

        public void Tick(CharacterAnimationInput input)
        {
            float dt = CharacterAnimationLogic.SafeDeltaTime(input.deltaTime);
            secondaryPhase += dt * 5.2f;
            RestoreSecondaryBones();
            if (graph.IsValid())
            {
                if (oneShotRemaining > 0f)
                {
                    oneShotRemaining -= dt;
                    if (oneShotRemaining <= 0f) activeOneShot = CharacterAction.None;
                }
                UpdateBaseLayer(input, dt);
                UpdateActionLayer(input, dt);
                graph.Evaluate(dt);
                idleSlot.ClampAtEnd(); walkSlot.ClampAtEnd(); runSlot.ClampAtEnd();
                foreach (ClipSlot slot in specialBaseSlots) slot.ClampAtEnd();
                foreach (ClipSlot slot in actionSlots) slot.ClampAtEnd();
            }
            ApplySecondaryWave();
        }

        private void UpdateBaseLayer(in CharacterAnimationInput input, float dt)
        {
            CharacterBaseMotion desired = CharacterAnimationLogic.SelectBaseMotion(input);
            if (desired != CharacterBaseMotion.Ground && !baseByMotion.ContainsKey(desired))
                desired = CharacterBaseMotion.Ground;
            if (desired != currentBase)
            {
                if (desired != CharacterBaseMotion.Ground && baseByMotion.TryGetValue(desired, out ClipSlot entered))
                    entered.Restart();
                currentBase = desired;
            }
            float fade = Mathf.Max(0.01f, animationSet.locomotionFadeSeconds);
            float step = dt <= 0f ? 0f : Mathf.Min(1f, dt / fade);
            groundWeight = Mathf.MoveTowards(groundWeight, desired == CharacterBaseMotion.Ground ? 1f : 0f, step);
            float sum = groundWeight;
            foreach (ClipSlot slot in specialBaseSlots)
            {
                slot.weight = Mathf.MoveTowards(slot.weight, desired == slot.baseMotion ? 1f : 0f, step);
                sum += slot.weight;
            }
            if (sum < 0.0001f)
            {
                groundWeight = desired == CharacterBaseMotion.Ground ? 1f : 0f;
                if (desired != CharacterBaseMotion.Ground) baseByMotion[desired].weight = 1f;
                sum = 1f;
            }
            baseMixer.SetInputWeight(0, groundWeight / sum);
            foreach (ClipSlot slot in specialBaseSlots)
                baseMixer.SetInputWeight(slot.port, slot.weight / sum);

            float metricSpeed = CharacterAnimationLogic.IsFinite(input.planarSpeed) ? Mathf.Max(0f, input.planarSpeed) : 0f;
            Vector3 weights = CharacterAnimationLogic.GroundWeights(metricSpeed,
                animationSet.walkReferenceSpeed, animationSet.runReferenceSpeed);
            groundMixer.SetInputWeight(0, weights.x);
            groundMixer.SetInputWeight(1, weights.y);
            groundMixer.SetInputWeight(2, weights.z);
            walkSlot.playable.SetSpeed(CharacterAnimationLogic.LocomotionPlaybackSpeed(metricSpeed, animationSet.walkReferenceSpeed));
            runSlot.playable.SetSpeed(CharacterAnimationLogic.LocomotionPlaybackSpeed(metricSpeed, animationSet.runReferenceSpeed));
        }

        private void UpdateActionLayer(in CharacterAnimationInput input, float dt)
        {
            CharacterAction continuous = input.dead ? CharacterAction.None : CharacterAnimationLogic.ContinuousAction(input.shield, input.beam);
            if (continuous != CharacterAction.None && !actionByKind.ContainsKey(continuous)) continuous = CharacterAction.None;
            if (continuous != lastContinuous && continuous != CharacterAction.None && actionByKind.TryGetValue(continuous, out ClipSlot loopSlot))
                loopSlot.Restart();
            lastContinuous = continuous;
            CharacterAction desired = input.dead ? CharacterAction.None : continuous != CharacterAction.None ? continuous : activeOneShot;
            float step = dt <= 0f ? 0f : Mathf.Min(1f, dt / Mathf.Max(0.01f, animationSet.actionFadeSeconds));
            float sum = 0f;
            foreach (ClipSlot slot in actionSlots)
            {
                slot.weight = Mathf.MoveTowards(slot.weight, desired == slot.action ? 1f : 0f, step);
                sum += slot.weight;
            }
            // Normalize inside the action mixer, then fade the masked layer once (not quadratically).
            foreach (ClipSlot slot in actionSlots)
                actionMixer.SetInputWeight(slot.port, sum > 0.0001f ? slot.weight / sum : 0f);
            layerMixer.SetInputWeight(1, Mathf.Clamp01(sum));
        }

        private void RestoreSecondaryBones()
        {
            // Humanoid muscle clips do not necessarily write extra tentacle curves. Restore the last evaluated
            // pose before Evaluate so a non-animated bone never multiplies the previous frame's wave again.
            for (int i = 0; i < secondaryBones.Count; i++)
                if (secondaryBones[i] != null) secondaryBones[i].localRotation = secondaryAnimated[i];
        }

        private void ApplySecondaryWave()
        {
            for (int i = 0; i < secondaryBones.Count; i++)
            {
                if (secondaryBones[i] == null) continue;
                secondaryAnimated[i] = secondaryBones[i].localRotation;
                Quaternion wave = Quaternion.Euler(Mathf.Sin(secondaryPhase + i * 0.8f) * 9f,
                    Mathf.Cos(secondaryPhase * 0.7f + i) * 6f, 0f);
                secondaryBones[i].localRotation = secondaryAnimated[i] * wave;
            }
        }

        private void OnEnable()
        {
            if (graph.IsValid()) graph.Play();
        }

        private void OnDisable()
        {
            if (graph.IsValid()) graph.Stop();
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (upperBodyMask != null) Destroy(upperBodyMask);
        }
    }
}
