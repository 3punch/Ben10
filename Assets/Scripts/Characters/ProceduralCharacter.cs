using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>
    /// Original segmented placeholder characters. Intentionally action-figure-like: no ripped
    /// meshes, no external rig dependency, and simple procedural locomotion/ability poses.
    /// </summary>
    public sealed class ProceduralCharacter : MonoBehaviour, ICharacterVisual
    {
        private PhaseZeroAssets assets;
        private Transform pivot;
        private Transform body;
        private Transform torso;
        private Transform head;
        private Transform leftArm, rightArm, leftElbow, rightElbow, leftLeg, rightLeg, leftKnee, rightKnee;
        private Transform[] tentacles = new Transform[0];
        private float phase;
        private float attackPulse;
        private float actionAge;
        private float actionRelease;
        private float actionDuration;
        private bool actionActive;
        private float hitPulse;
        private float deathBlend;
        private float landPulse;
        private bool wasGrounded = true;
        private CharacterAction lastAction;
        private bool isDnaAlien;

        public Transform Muzzle { get; private set; }
        public Transform Chest { get; private set; }
        public Transform OmnitrixSocket { get; private set; }
        public bool IsImported => false;
        public string BackendLabel => "Original procedural rig";

        public static ProceduralCharacter CreateBen(Transform parent, PhaseZeroAssets assets)
        {
            ProceduralCharacter rig = CreateRoot("Ben_16_Placeholder", parent, assets);
            Material green = assets.Lit("ben-jacket", new Color(0.08f, 0.34f, 0.15f), 0f, 0.42f);
            Material black = assets.Lit("ben-black", new Color(0.018f, 0.025f, 0.032f), 0f, 0.35f);
            Material white = assets.Lit("ben-white", new Color(0.84f, 0.88f, 0.86f), 0f, 0.4f);
            Material skin = assets.Lit("ben-skin", new Color(0.72f, 0.46f, 0.31f), 0f, 0.38f);
            Material hair = assets.Lit("ben-hair", new Color(0.12f, 0.055f, 0.025f), 0f, 0.3f);
            Material denim = assets.Lit("ben-denim", new Color(0.055f, 0.14f, 0.25f), 0f, 0.35f);
            Material eye = assets.Lit("ben-eye", new Color(0.08f, 0.55f, 0.24f), 0f, 0.5f);
            Material glow = assets.Lit("omnitrix-green", new Color(0.15f, 0.9f, 0.35f), 0.1f, 0.65f,
                new Color(0.25f, 2.2f, 0.65f));

            rig.torso = rig.Part(PrimitiveType.Cube, rig.body, "GreenJacket", new Vector3(0f,1.2f,0f), new Vector3(0.52f,0.64f,0.3f), green).transform;
            rig.Part(PrimitiveType.Cube, rig.torso, "WhiteCentreStripe", new Vector3(0f,0f,0.515f), new Vector3(0.22f,0.96f,0.035f), white);
            rig.Part(PrimitiveType.Cube, rig.torso, "BlackLeftPanel", new Vector3(-0.37f,0f,0.51f), new Vector3(0.2f,0.96f,0.04f), black);
            rig.Part(PrimitiveType.Cube, rig.torso, "BlackRightPanel", new Vector3(0.37f,0f,0.51f), new Vector3(0.2f,0.96f,0.04f), black);
            rig.Part(PrimitiveType.Cube, rig.body, "Collar", new Vector3(0f,1.49f,0.08f), new Vector3(0.25f,0.12f,0.22f), black);
            rig.Part(PrimitiveType.Cylinder, rig.body, "Neck", new Vector3(0f,1.54f,0f), new Vector3(0.15f,0.09f,0.15f), skin);

            rig.BuildHumanoidLimbs(green, skin, denim, black, white);
            rig.BuildBenHead(skin, hair, white, eye, black);

            GameObject cuff = rig.Part(PrimitiveType.Cylinder, rig.leftElbow, "UltimatrixCuff", new Vector3(0f,-0.27f,0f), new Vector3(0.18f,0.055f,0.18f), black);
            rig.Part(PrimitiveType.Cylinder, cuff.transform, "UltimatrixDial", new Vector3(-0.56f,0f,0f), new Vector3(0.72f,0.35f,0.72f), glow, new Vector3(0f,0f,90f));
            rig.OmnitrixSocket = cuff.transform;
            rig.Chest = rig.Part(PrimitiveType.Cube, rig.body, "BenChestSocket", new Vector3(0f,1.3f,0.18f), Vector3.one * 0.02f, black).transform;
            rig.Chest.GetComponent<Renderer>().enabled = false;
            return rig;
        }

        public static ProceduralCharacter CreateChromastone(Transform parent, PhaseZeroAssets assets)
        {
            ProceduralCharacter rig = CreateRoot("Chromastone_Placeholder", parent, assets);
            Material purple = assets.Lit("chromastone-purple", new Color(0.24f, 0.055f, 0.38f), 0.38f, 0.86f,
                new Color(0.08f, 0.005f, 0.12f));
            Material dark = assets.Lit("chromastone-dark", new Color(0.075f, 0.02f, 0.13f), 0.3f, 0.75f);
            Material magenta = assets.Lit("chromastone-crystal", new Color(0.8f, 0.08f, 0.48f), 0.3f, 0.92f,
                new Color(0.8f, 0.035f, 0.34f));
            Material eye = assets.Lit("chromastone-eye", new Color(0.2f, 1f, 0.45f), 0.1f, 0.8f,
                new Color(0.3f, 2.8f, 0.7f));
            Material glow = assets.Lit("omnitrix-green", new Color(0.15f, 0.9f, 0.35f), 0.1f, 0.65f,
                new Color(0.25f, 2.2f, 0.65f));

            rig.torso = rig.Crystal(rig.body, "CrystalTorso", new Vector3(0f,1.2f,0f), new Vector3(0.98f,0.58f,0.65f), purple);
            rig.Part(PrimitiveType.Cube, rig.body, "CrystalPelvis", new Vector3(0f,0.86f,0f), new Vector3(0.4f,0.25f,0.3f), dark);
            rig.BuildHumanoidLimbs(purple, magenta, purple, dark, magenta, true);

            rig.Crystal(rig.body, "LeftShoulderShard", new Vector3(-0.42f,1.5f,-0.02f), new Vector3(0.46f,0.46f,0.46f), magenta, new Vector3(0f,0f,24f));
            rig.Crystal(rig.body, "RightShoulderShard", new Vector3(0.42f,1.5f,-0.02f), new Vector3(0.46f,0.46f,0.46f), magenta, new Vector3(0f,0f,-24f));
            for (int i = -1; i <= 1; i++)
                rig.Crystal(rig.body, "BackShard_" + i, new Vector3(i * 0.19f,1.35f,-0.24f),
                    new Vector3(0.25f,0.48f - Mathf.Abs(i)*0.08f,0.25f), magenta, new Vector3(-32f,0f,-i*15f));

            rig.head = rig.Crystal(rig.body, "CrystalHead", new Vector3(0f,1.77f,0.02f), new Vector3(0.55f,0.43f,0.5f), purple);
            rig.Part(PrimitiveType.Cube, rig.body, "SingleEye", new Vector3(0f,1.78f,0.265f), new Vector3(0.2f,0.055f,0.035f), eye);
            for (int i = -1; i <= 1; i++)
                rig.Crystal(rig.body, "Crown_" + i, new Vector3(i*0.11f,2.02f,-0.02f),
                    new Vector3(0.17f,0.25f - Mathf.Abs(i)*0.05f,0.17f), magenta, new Vector3(0f,0f,-i*18f));

            GameObject badge = rig.Part(PrimitiveType.Cylinder, rig.body, "ChestUltimatrix", new Vector3(0f,1.32f,0.32f),
                new Vector3(0.21f,0.035f,0.21f), dark, new Vector3(90f,0f,0f));
            rig.Part(PrimitiveType.Cylinder, badge.transform, "ChestDialGlow", new Vector3(0f,1.15f,0f),
                new Vector3(0.68f,0.2f,0.68f), glow);
            rig.Chest = badge.transform;
            rig.OmnitrixSocket = badge.transform;
            return rig;
        }

        public static ProceduralCharacter CreateDnaAlien(Transform parent, PhaseZeroAssets assets, string name)
        {
            ProceduralCharacter rig = CreateRoot(name, parent, assets);
            rig.isDnaAlien = true;
            Material suit = assets.Lit("dna-suit", new Color(0.035f, 0.055f, 0.07f), 0.15f, 0.48f);
            Material armour = assets.Lit("dna-armour", new Color(0.1f, 0.14f, 0.13f), 0.35f, 0.55f);
            Material skin = assets.Lit("dna-skin", new Color(0.48f, 0.56f, 0.18f), 0f, 0.32f);
            Material mouth = assets.Lit("dna-mouth", new Color(0.3f, 0.12f, 0.16f), 0f, 0.35f);
            Material acid = assets.Lit("dna-acid", new Color(0.55f, 0.95f, 0.12f), 0f, 0.5f,
                new Color(0.65f, 1.8f, 0.12f));

            rig.torso = rig.Part(PrimitiveType.Capsule, rig.body, "HunchedSuit", new Vector3(0f,1.13f,0.04f),
                new Vector3(0.5f,0.39f,0.34f), suit, new Vector3(18f,0f,0f)).transform;
            rig.Part(PrimitiveType.Cube, rig.body, "BackArmour", new Vector3(0f,1.22f,-0.22f), new Vector3(0.48f,0.5f,0.18f), armour, new Vector3(18f,0f,0f));
            rig.BuildHumanoidLimbs(suit, skin, suit, armour, skin);
            rig.leftArm.localPosition = new Vector3(-0.43f,1.42f,0.1f);
            rig.rightArm.localPosition = new Vector3(0.43f,1.42f,0.1f);

            rig.head = rig.Part(PrimitiveType.Sphere, rig.body, "DNAlienHead", new Vector3(0f,1.61f,0.2f),
                new Vector3(0.5f,0.4f,0.52f), skin, new Vector3(12f,0f,0f)).transform;
            for (int side = -1; side <= 1; side += 2)
            {
                rig.Part(PrimitiveType.Sphere, rig.body, "BlackEye_" + side, new Vector3(side*0.14f,1.68f,0.425f),
                    new Vector3(0.12f,0.075f,0.045f), suit);
                rig.Part(PrimitiveType.Sphere, rig.body, "AcidEye_" + side, new Vector3(side*0.14f,1.68f,0.45f),
                    new Vector3(0.04f,0.032f,0.02f), acid);
            }
            rig.tentacles = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * 0.5f;
                rig.tentacles[i] = rig.Crystal(rig.body, "MouthTendril_" + i,
                    new Vector3(Mathf.Cos(angle)*0.11f,1.43f + Mathf.Sin(angle)*0.05f,0.44f),
                    new Vector3(0.14f,0.3f,0.14f), i % 2 == 0 ? skin : mouth,
                    new Vector3(72f + i*9f, i*38f, i*22f));
            }
            rig.Muzzle = rig.Joint("SpitMuzzle", rig.body, new Vector3(0f,1.45f,0.58f));
            rig.Chest = rig.torso;
            return rig;
        }

        private static ProceduralCharacter CreateRoot(string name, Transform parent, PhaseZeroAssets assets)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            ProceduralCharacter rig = root.AddComponent<ProceduralCharacter>();
            rig.assets = assets;
            rig.pivot = rig.Joint("AnimationPivot", root.transform, new Vector3(0f,0.95f,0f));
            rig.body = rig.Joint("Body", rig.pivot, new Vector3(0f,-0.95f,0f));
            return rig;
        }

        private void BuildHumanoidLimbs(Material upperArm, Material forearm, Material legs, Material boots, Material hands, bool crystal = false)
        {
            leftArm = Joint("LeftShoulder", body, new Vector3(-0.36f,1.43f,0f));
            rightArm = Joint("RightShoulder", body, new Vector3(0.36f,1.43f,0f));
            BuildArm(leftArm, true, upperArm, forearm, hands, crystal);
            BuildArm(rightArm, false, upperArm, forearm, hands, crystal);

            leftLeg = Joint("LeftHip", body, new Vector3(-0.16f,0.87f,0f));
            rightLeg = Joint("RightHip", body, new Vector3(0.16f,0.87f,0f));
            leftKnee = BuildLeg(leftLeg, legs, boots);
            rightKnee = BuildLeg(rightLeg, legs, boots);
        }

        private void BuildArm(Transform shoulder, bool left, Material upper, Material lower, Material hand, bool crystal)
        {
            if (crystal)
                Crystal(shoulder, "UpperArmCrystal", new Vector3(0f,-0.22f,0f), new Vector3(0.27f,0.36f,0.27f), upper);
            else
                Part(PrimitiveType.Capsule, shoulder, "UpperArm", new Vector3(0f,-0.22f,0f), new Vector3(0.16f,0.23f,0.16f), upper);
            Transform elbow = Joint(left ? "LeftElbow" : "RightElbow", shoulder, new Vector3(0f,-0.43f,0f));
            if (crystal)
                Crystal(elbow, "ForearmCrystal", new Vector3(0f,-0.2f,0f), new Vector3(0.25f,0.33f,0.25f), lower);
            else
                Part(PrimitiveType.Capsule, elbow, "Forearm", new Vector3(0f,-0.2f,0f), new Vector3(0.14f,0.21f,0.14f), lower);
            Part(PrimitiveType.Cube, elbow, "Hand", new Vector3(0f,-0.41f,0.03f), new Vector3(0.16f,0.16f,0.17f), hand);
            if (left) leftElbow = elbow;
            else
            {
                rightElbow = elbow;
                Muzzle = Joint("RightHandMuzzle", elbow, new Vector3(0f,-0.44f,0.13f));
            }
        }

        private Transform BuildLeg(Transform hip, Material leg, Material boot)
        {
            Part(PrimitiveType.Capsule, hip, "Thigh", new Vector3(0f,-0.2f,0f), new Vector3(0.18f,0.22f,0.18f), leg);
            Transform knee = Joint("Knee", hip, new Vector3(0f,-0.4f,0f));
            Part(PrimitiveType.Capsule, knee, "Shin", new Vector3(0f,-0.2f,0f), new Vector3(0.16f,0.21f,0.16f), leg);
            Part(PrimitiveType.Cube, knee, "Shoe", new Vector3(0f,-0.43f,0.07f), new Vector3(0.2f,0.14f,0.34f), boot);
            return knee;
        }

        private void BuildBenHead(Material skin, Material hair, Material white, Material iris, Material black)
        {
            head = Part(PrimitiveType.Cube, body, "Head", new Vector3(0f,1.75f,0.01f), new Vector3(0.35f,0.4f,0.33f), skin).transform;
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cube, body, "EyeWhite_" + side, new Vector3(side*0.078f,1.78f,0.179f), new Vector3(0.075f,0.05f,0.018f), white);
                Part(PrimitiveType.Cube, body, "GreenIris_" + side, new Vector3(side*0.078f,1.78f,0.19f), new Vector3(0.028f,0.036f,0.012f), iris);
                Part(PrimitiveType.Cube, body, "Brow_" + side, new Vector3(side*0.078f,1.835f,0.184f), new Vector3(0.085f,0.022f,0.018f), hair, new Vector3(0f,0f,-side*7f));
            }
            Part(PrimitiveType.Cube, body, "Nose", new Vector3(0f,1.72f,0.19f), new Vector3(0.055f,0.075f,0.055f), skin);
            Part(PrimitiveType.Cube, body, "Mouth", new Vector3(0f,1.64f,0.18f), new Vector3(0.11f,0.018f,0.016f), black);
            Part(PrimitiveType.Cube, body, "HairCap", new Vector3(0f,1.96f,-0.015f), new Vector3(0.38f,0.13f,0.35f), hair, new Vector3(0f,0f,-4f));
            for (int i = 0; i < 5; i++)
                Crystal(body, "HairSpike_" + i, new Vector3(-0.15f + i*0.075f,2.03f - Mathf.Abs(i-2)*0.015f,0.07f),
                    new Vector3(0.16f,0.18f,0.14f), hair, new Vector3(24f,0f,18f-i*9f));
        }

        public void TriggerAttack()
        {
            // Player melee damage is immediate for responsiveness: begin at the impact pose and play recovery.
            lastAction = CharacterAction.Melee;
            actionRelease = 0.18f;
            actionAge = actionRelease;
            actionDuration = 0.48f;
            attackPulse = CharacterAnimationLogic.ActionEnvelope(actionAge, actionRelease, actionDuration);
            actionActive = true;
        }
        public void TriggerHit() => TriggerAction(CharacterAction.Hit);

        public void TriggerAction(CharacterAction action, float releaseDelay = -1f)
        {
            lastAction = action;
            if (action == CharacterAction.Hit)
            {
                hitPulse = 1f;
                return;
            }
            if (action == CharacterAction.None) return;
            actionAge = 0f;
            actionRelease = releaseDelay > 0.01f ? releaseDelay : action == CharacterAction.Spit ? 0.35f : 0.18f;
            actionDuration = releaseDelay > 0.01f ? releaseDelay + 0.30f : action == CharacterAction.Spit ? 0.75f : 0.48f;
            actionActive = true;
            attackPulse = 1f;
        }

        public void Tick(CharacterAnimationInput input)
        {
            float dt = CharacterAnimationLogic.SafeDeltaTime(input.deltaTime);
            float metricSpeed = CharacterAnimationLogic.IsFinite(input.planarSpeed) && input.planarSpeed > 0.01f
                ? input.planarSpeed
                : CharacterAnimationLogic.IsFinite(input.speed01) ? Mathf.Clamp01(input.speed01) * 6.5f : 0f;
            phase += dt * (metricSpeed > 0.08f ? 2.4f + metricSpeed * 1.2f : 1.8f);
            if (actionActive)
            {
                actionAge += dt;
                if (actionAge >= actionDuration)
                {
                    actionActive = false;
                    attackPulse = 0f;
                }
                else
                {
                    attackPulse = CharacterAnimationLogic.ActionEnvelope(actionAge, actionRelease, actionDuration);
                }
            }
            hitPulse = Mathf.Max(0f, hitPulse - dt * 5f);
            if (input.grounded && !wasGrounded) landPulse = 1f;
            wasGrounded = input.grounded;
            landPulse = Mathf.Max(0f, landPulse - dt * 5.5f);

            if (input.dead)
            {
                deathBlend = Mathf.Min(1f, deathBlend + dt * 2.3f);
                pivot.localRotation = Quaternion.Slerp(pivot.localRotation, Quaternion.Euler(0f,0f,88f), dt * 7f);
                pivot.localPosition = Vector3.Lerp(pivot.localPosition, new Vector3(0f,0.35f,0f), dt * 6f);
                return;
            }

            CharacterBaseMotion motion = CharacterAnimationLogic.SelectBaseMotion(input);
            float swing = Mathf.Sin(phase) * 42f * input.speed01;
            float armLeft = -swing * 0.7f;
            float armRight = swing * 0.7f;
            float elbowLeft = -8f;
            float elbowRight = -8f;

            if (input.shield)
            {
                armLeft = -62f; armRight = -62f;
                elbowLeft = -48f; elbowRight = -48f;
            }
            else if (input.beam)
            {
                armRight = -88f;
                elbowRight = -12f;
            }
            else if (attackPulse > 0f)
            {
                armRight = -110f * Mathf.Sin(attackPulse * Mathf.PI);
                elbowRight = -30f * attackPulse;
            }
            if (motion == CharacterBaseMotion.Jump)
            {
                armLeft = -28f; armRight = -32f;
            }
            else if (motion == CharacterBaseMotion.Fall && !input.shield && !input.beam)
            {
                armLeft = -48f; armRight = -48f;
                elbowLeft = -22f; elbowRight = -22f;
            }

            bool exactStrike = attackPulse > 0f && !input.shield && !input.beam &&
                motion != CharacterBaseMotion.Jump && motion != CharacterBaseMotion.Fall;
            SetX(leftArm, armLeft, dt);
            if (exactStrike)
            {
                // Envelope starts/ends at zero arm swing, so direct evaluation has no pop and no release lag.
                rightArm.localRotation = Quaternion.Euler(armRight, 0f, 0f);
                rightElbow.localRotation = Quaternion.Euler(elbowRight, 0f, 0f);
            }
            else
            {
                SetX(rightArm, armRight, dt);
                SetX(rightElbow, elbowRight, dt);
            }
            SetX(leftElbow, elbowLeft, dt);
            bool airborne = motion == CharacterBaseMotion.Jump || motion == CharacterBaseMotion.Fall;
            SetX(leftLeg, input.flying ? 8f : airborne ? -14f : swing, dt);
            SetX(rightLeg, input.flying ? -4f : airborne ? 18f : -swing, dt);
            SetX(leftKnee, input.grounded ? Mathf.Max(0f, -swing) * 0.55f : airborne ? 36f : 18f, dt);
            SetX(rightKnee, input.grounded ? Mathf.Max(0f, swing) * 0.55f : airborne ? 28f : 18f, dt);

            float targetTilt = input.flying ? Mathf.Lerp(18f, 58f, input.speed01) : (isDnaAlien ? 5f : 0f);
            pivot.localRotation = Quaternion.Slerp(pivot.localRotation, Quaternion.Euler(targetTilt,0f,0f), dt * 8f);
            float bob = input.flying ? Mathf.Sin(phase * 0.7f) * 0.07f : Mathf.Abs(Mathf.Sin(phase)) * 0.035f * input.speed01;
            pivot.localPosition = new Vector3(0f,0.95f + bob - landPulse * 0.07f,0f);
            float pulseScale = 1f + hitPulse * 0.035f;
            body.localScale = new Vector3(pulseScale + landPulse * 0.04f, pulseScale - landPulse * 0.08f, pulseScale + landPulse * 0.04f);
            if (head != null)
            {
                float recoil = isDnaAlien && lastAction == CharacterAction.Spit
                    ? Mathf.Sin(attackPulse * Mathf.PI) * 20f : 0f;
                head.localRotation = Quaternion.Euler(Mathf.Sin(phase*0.43f)*2f - recoil,
                    isDnaAlien ? 0f : Mathf.Sin(phase*0.31f)*3f, 0f);
            }
            for (int i = 0; i < tentacles.Length; i++)
                tentacles[i].localRotation = Quaternion.Euler(72f + i*9f + Mathf.Sin(phase*1.7f+i)*10f,
                    i*38f, i*22f + Mathf.Cos(phase*1.3f+i)*8f);
        }

        private static void SetX(Transform joint, float degrees, float dt)
        {
            if (joint == null) return;
            float x = Mathf.LerpAngle(joint.localEulerAngles.x, degrees, Mathf.Clamp01(dt * 13f));
            joint.localRotation = Quaternion.Euler(x, 0f, 0f);
        }

        private Transform Joint(string name, Transform parent, Vector3 localPosition)
        {
            GameObject joint = new GameObject(name);
            joint.transform.SetParent(parent, false);
            joint.transform.localPosition = localPosition;
            return joint.transform;
        }

        private GameObject Part(PrimitiveType type, Transform parent, string name, Vector3 position, Vector3 scale,
            Material material, Vector3? euler = null)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            if (euler.HasValue) part.transform.localEulerAngles = euler.Value;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }

        private Transform Crystal(Transform parent, string name, Vector3 position, Vector3 scale, Material material, Vector3? euler = null)
        {
            GameObject shard = new GameObject(name);
            shard.transform.SetParent(parent, false);
            shard.transform.localPosition = position;
            shard.transform.localScale = scale;
            if (euler.HasValue) shard.transform.localEulerAngles = euler.Value;
            shard.AddComponent<MeshFilter>().sharedMesh = assets.CrystalMesh;
            shard.AddComponent<MeshRenderer>().sharedMaterial = material;
            return shard.transform;
        }
    }
}
