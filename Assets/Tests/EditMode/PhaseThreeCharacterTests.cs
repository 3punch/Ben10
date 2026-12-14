using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Ben10.PhaseZero.Tests
{
    public sealed class PhaseThreeCharacterTests
    {
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object item in owned)
                if (item != null) UnityEngine.Object.DestroyImmediate(item);
            owned.Clear();
        }

        private T Own<T>(T item) where T : UnityEngine.Object
        {
            owned.Add(item);
            return item;
        }

        [Test]
        public void GroundWeightsUseMeasuredMetricSpeed()
        {
            AssertVector(CharacterAnimationLogic.GroundWeights(0f), new Vector3(1f, 0f, 0f));
            AssertVector(CharacterAnimationLogic.GroundWeights(1f), new Vector3(.5f, .5f, 0f));
            AssertVector(CharacterAnimationLogic.GroundWeights(2f), new Vector3(0f, 1f, 0f));
            AssertVector(CharacterAnimationLogic.GroundWeights(4.25f), new Vector3(0f, .5f, .5f));
            AssertVector(CharacterAnimationLogic.GroundWeights(10f), new Vector3(0f, 0f, 1f));
            Assert.AreEqual(1f, CharacterAnimationLogic.LocomotionPlaybackSpeed(2f, 2f), .0001f);
            Assert.AreEqual(2.1f, CharacterAnimationLogic.LocomotionPlaybackSpeed(4.2f, 2f), .0001f);
            Assert.AreEqual(10f / 6.5f, CharacterAnimationLogic.LocomotionPlaybackSpeed(10f, 6.5f), .0001f);
            AssertVector(CharacterAnimationLogic.GroundWeights(4.25f, float.NaN, float.PositiveInfinity),
                new Vector3(0f, .5f, .5f));
            Assert.AreEqual(1f, CharacterAnimationLogic.LocomotionPlaybackSpeed(2f, float.NaN), .0001f);
            Assert.AreEqual(1f, CharacterAnimationLogic.LocomotionPlaybackSpeed(2f, float.PositiveInfinity), .0001f);
            Assert.AreEqual(0f, CharacterAnimationLogic.SafeDeltaTime(float.PositiveInfinity), .0001f);
            Assert.AreEqual(.05f, CharacterAnimationLogic.SafeDeltaTime(1f), .0001f);
            Assert.AreEqual(0f, CharacterAnimationLogic.ActionEnvelope(float.NaN, .4f, .8f), .0001f);
            Assert.AreEqual(1f, CharacterAnimationLogic.ReleasePlaybackSpeed(.4f, float.NaN), .0001f);
        }

        [Test]
        public void BaseMotionPriorityAndContinuousShieldAreDeterministic()
        {
            CharacterAnimationInput input = new CharacterAnimationInput { grounded = true };
            Assert.AreEqual(CharacterBaseMotion.Ground, CharacterAnimationLogic.SelectBaseMotion(input));
            input.grounded = false;
            input.verticalSpeed = 2f;
            Assert.AreEqual(CharacterBaseMotion.Jump, CharacterAnimationLogic.SelectBaseMotion(input));
            input.verticalSpeed = -2f;
            Assert.AreEqual(CharacterBaseMotion.Fall, CharacterAnimationLogic.SelectBaseMotion(input));
            input.flying = true;
            Assert.AreEqual(CharacterBaseMotion.Flight, CharacterAnimationLogic.SelectBaseMotion(input));
            input.dead = true;
            Assert.AreEqual(CharacterBaseMotion.Death, CharacterAnimationLogic.SelectBaseMotion(input));
            Assert.AreEqual(CharacterAction.Shield, CharacterAnimationLogic.ContinuousAction(true, true));
            Assert.AreEqual(CharacterAction.Beam, CharacterAnimationLogic.ContinuousAction(false, true));
        }

        [Test]
        public void ProceduralAndClipActionsPeakAtGameplayRelease()
        {
            Assert.AreEqual(1f, CharacterAnimationLogic.ActionEnvelope(0f, .45f, .75f), .0001f);
            Assert.AreEqual(.5f, CharacterAnimationLogic.ActionEnvelope(.45f, .45f, .75f), .0001f);
            Assert.AreEqual(0f, CharacterAnimationLogic.ActionEnvelope(.75f, .45f, .75f), .0001f);
            float releaseStrike = Mathf.Sin(CharacterAnimationLogic.ActionEnvelope(.45f, .45f, .75f) * Mathf.PI);
            float earlyStrike = Mathf.Sin(CharacterAnimationLogic.ActionEnvelope(.20f, .45f, .75f) * Mathf.PI);
            Assert.Greater(releaseStrike, earlyStrike);
            Assert.AreEqual(2f, CharacterAnimationLogic.ReleasePlaybackSpeed(.6f, .3f), .0001f);
            Assert.AreEqual(1f, CharacterAnimationLogic.ReleasePlaybackSpeed(0f, .45f), .0001f);
        }

        [Test]
        public void CharacterSpecificRolesFailClosed()
        {
            var expected = new Dictionary<string, string[]>
            {
                ["ben"] = new[] { "idle", "walk", "run", "jump", "fall", "hit", "death", "melee" },
                ["chromastone"] = new[] { "idle", "walk", "run", "jump", "fall", "hit", "death", "flight", "beam", "shield" },
                ["dnalien"] = new[] { "idle", "walk", "run", "jump", "fall", "hit", "death", "melee", "spit" },
            };
            foreach (KeyValuePair<string, string[]> pair in expected)
            {
                var roles = new HashSet<string>(pair.Value);
                Assert.IsNull(CharacterAnimationLogic.ValidateRoleSet(pair.Key, roles.Contains));
                roles.Remove(pair.Value.Last());
                StringAssert.Contains(pair.Value.Last(), CharacterAnimationLogic.ValidateRoleSet(pair.Key, roles.Contains));
            }
            StringAssert.Contains("Unknown", CharacterAnimationLogic.ValidateRoleSet("fasttrack", _ => true));
            Assert.IsFalse(CharacterAnimationLogic.SupportsRole("ben", CharacterAnimationLogic.Flight));
            Assert.IsFalse(CharacterAnimationLogic.SupportsRole("dnalien", CharacterAnimationLogic.Shield));
            Assert.IsTrue(CharacterAnimationLogic.SupportsRole("chromastone", CharacterAnimationLogic.Shield));
        }

        [Test]
        public void AnimationSetAcceptsCompleteMetadataContractWithoutFakingMuscleClips()
        {
            CharacterAnimationSet set = BuildSet("ben");
            Assert.IsNull(set.ValidateFor("ben", false));
            StringAssert.Contains("Humanoid", set.ValidateFor("ben", true));
        }

        [Test]
        public void AnimationSetRejectsDuplicateMissingAndUnsafeRelease()
        {
            CharacterAnimationSet duplicate = BuildSet("ben");
            duplicate.clips = duplicate.clips.Concat(new[] { duplicate.clips[0] }).ToArray();
            StringAssert.Contains("duplicate", duplicate.ValidateFor("ben", false));

            CharacterAnimationSet missing = BuildSet("chromastone");
            missing.clips = missing.clips.Where(entry => entry.role != CharacterAnimationLogic.Flight).ToArray();
            StringAssert.Contains("flight", missing.ValidateFor("chromastone", false));

            CharacterAnimationSet dna = BuildSet("dnalien");
            dna.Find(CharacterAnimationLogic.Spit).releaseTime = 0f;
            StringAssert.Contains("releaseTime", dna.ValidateFor("dnalien", false));

            CharacterAnimationSet melee = BuildSet("ben");
            melee.Find(CharacterAnimationLogic.Melee).releaseTime = 0f;
            StringAssert.Contains("impact", melee.ValidateFor("ben", false));

            CharacterAnimationSet unsupported = BuildSet("ben");
            unsupported.clips[0].role = "transform";
            StringAssert.Contains("unsupported", unsupported.ValidateFor("ben", false));

            CharacterAnimationSet speeds = BuildSet("ben");
            speeds.runReferenceSpeed = float.NaN;
            StringAssert.Contains("speeds", speeds.ValidateFor("ben", false));
        }

        [Test]
        public void AnimationSetRejectsLoopMetadataMismatch()
        {
            CharacterAnimationSet set = BuildSet("ben");
            set.Find(CharacterAnimationLogic.Idle).loop = true; // Programmatic test clip is non-looping.
            StringAssert.Contains("loop flag", set.ValidateFor("ben", false));
        }

        [Test]
        public void FallbackSocketCompensatesHundredthScaleAndIsPersistent()
        {
            GameObject root = Own(new GameObject("VisualRoot"));
            Transform armature = new GameObject("Armature").transform;
            armature.SetParent(root.transform, false);
            armature.localScale = Vector3.one * .01f;
            Transform hand = new GameObject("mixamorig:RightHand").transform;
            hand.SetParent(armature, false);
            hand.localPosition = new Vector3(-90f, 140f, 0f);
            hand.localRotation = Quaternion.Euler(0f, 30f, 0f);
            var definition = new CharacterSocketDefinition
            {
                bone = HumanBodyBones.LastBone, explicitName = "SOCKET_Absent", sourceBoneName = hand.name,
                localPosition = new Vector3(.2f, .05f, .1f), localEuler = new Vector3(0f, 15f, 0f),
            };
            Transform socket = definition.Resolve(root.transform, null, "Muzzle");
            Assert.IsNotNull(socket);
            Vector3 expected = hand.position + hand.rotation * definition.localPosition;
            Assert.That(Vector3.Distance(expected, socket.position), Is.LessThan(.0001f));
            Assert.That(socket.lossyScale.x, Is.EqualTo(1f).Within(.0001f));
            Assert.AreSame(socket, definition.Resolve(root.transform, null, "Muzzle"));
            root.transform.localScale = Vector3.one * .08f;
            Assert.That(socket.lossyScale.x, Is.EqualTo(.08f).Within(.0001f));
        }

        [Test]
        public void ExplicitSocketBindingPreservesSourcePoseAndMetricChildScale()
        {
            GameObject root = Own(new GameObject("VisualRoot"));
            Transform bone = new GameObject("Head").transform;
            bone.SetParent(root.transform, false);
            bone.localScale = Vector3.one * .01f;
            Transform source = new GameObject("SOCKET_Muzzle").transform;
            source.SetParent(bone, false);
            source.localPosition = new Vector3(0f, -10f, 45f);
            source.localRotation = Quaternion.Euler(10f, 0f, 0f);
            var definition = new CharacterSocketDefinition { bone = HumanBodyBones.Head, explicitName = source.name };
            Transform binding = definition.Resolve(root.transform, null, "Muzzle");
            Assert.AreNotSame(source, binding);
            Assert.AreSame(source, binding.parent);
            Assert.That(Vector3.Distance(source.position, binding.position), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(source.rotation, binding.rotation), Is.LessThan(.01f));
            Assert.That(binding.lossyScale.y, Is.EqualTo(1f).Within(.0001f));
        }

        [Test]
        public void CatalogLookupIsIndependentPerCharacter()
        {
            CharacterCatalog catalog = Own(ScriptableObject.CreateInstance<CharacterCatalog>());
            GameObject ben = Own(new GameObject("BenPrefab"));
            RetargetedCharacterVisual visual = ben.AddComponent<RetargetedCharacterVisual>();
            string hash = new string('a', 64);
            visual.ConfigureForEditor("ben", null, null, default(CharacterSocketDefinition), default(CharacterSocketDefinition),
                default(CharacterSocketDefinition), false, hash);
            CharacterCatalogEntry entry = new CharacterCatalogEntry { id = "ben", prefab = visual, sourceSha256 = hash };
            catalog.entries = new[] { entry };
            Assert.AreSame(visual, catalog.Find("ben").prefab);
            Assert.IsNull(catalog.Find("chromastone"));
            Assert.IsNull(catalog.Find("dnalien"));
            Assert.IsNull(catalog.FindForRuntime("ben", out string rigError));
            StringAssert.Contains("Animator", rigError); // Invalid Ben does not poison the catalog header/other IDs.
            catalog.entries = new[] { entry, entry };
            Assert.IsNull(catalog.FindForRuntime("ben", out string duplicateError));
            StringAssert.Contains("duplicate", duplicateError);
            catalog.entries = new[] { entry };
            catalog.disabledIds = new[] { "ben" };
            Assert.IsNull(catalog.Find("ben"));
            Assert.IsNull(catalog.FindForRuntime("ben", out string disabledError));
            Assert.IsNull(disabledError);
        }

        private CharacterAnimationSet BuildSet(string id)
        {
            CharacterAnimationSet set = Own(ScriptableObject.CreateInstance<CharacterAnimationSet>());
            set.setId = "test-" + id;
            set.clips = CharacterAnimationLogic.RequiredRoles(id).Select(role =>
            {
                AnimationClip clip = Own(new AnimationClip { name = role, frameRate = 30f });
                clip.SetCurve(string.Empty, typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, .8f, 1f));
                return new CharacterClipEntry
                {
                    role = role, clip = clip, loop = false,
                    releaseTime = role == CharacterAnimationLogic.Spit ? .45f : role == CharacterAnimationLogic.Melee ? .25f : 0f,
                };
            }).ToArray();
            return set;
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(.0001f));
            Assert.That(actual.x + actual.y + actual.z, Is.EqualTo(1f).Within(.0001f));
        }
    }
}
