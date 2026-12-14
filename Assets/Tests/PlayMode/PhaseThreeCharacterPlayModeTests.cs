using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ben10.PhaseZero.Tests
{
    public sealed class PhaseThreeCharacterPlayModeTests
    {
        private readonly List<GameObject> roots = new List<GameObject>();

        private sealed class AssetScope : IDisposable
        {
            public PhaseZeroAssets assets;
            private readonly List<UnityEngine.Object> templates = new List<UnityEngine.Object>();

            public AssetScope()
            {
                PhaseZeroShaderRegistry registry = ScriptableObject.CreateInstance<PhaseZeroShaderRegistry>();
                templates.Add(registry);
                registry.litOpaque = Template("Universal Render Pipeline/Lit");
                registry.litEmissive = Template("Universal Render Pipeline/Lit");
                registry.litEmissive.EnableKeyword("_EMISSION");
                registry.energyAdditive = Template("Ben10/PhaseZero/EnergyAdditive");
                registry.shield = Template("Ben10/PhaseZero/CrystalShield");
                registry.skybox = Template("Skybox/Procedural");
                assets = new PhaseZeroAssets(registry, 410);
            }

            private Material Template(string shaderName)
            {
                Shader shader = Shader.Find(shaderName);
                Assert.IsNotNull(shader, "Required test shader missing: " + shaderName);
                Material material = new Material(shader);
                templates.Add(material);
                return material;
            }

            public void Dispose()
            {
                assets?.Dispose();
                foreach (UnityEngine.Object item in templates)
                    if (item != null) UnityEngine.Object.DestroyImmediate(item);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject root in roots)
                if (root != null) UnityEngine.Object.Destroy(root);
            roots.Clear();
            yield return null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private GameObject Track(string name)
        {
            var root = new GameObject(name);
            roots.Add(root);
            return root;
        }

        [UnityTest]
        public IEnumerator ProceduralFallbacksTickEveryGameplayStateWithStableSockets()
        {
            using (var scope = new AssetScope())
            {
                GameObject host = Track("ProceduralVisualTests");
                ICharacterVisual[] visuals =
                {
                    ProceduralCharacter.CreateBen(host.transform, scope.assets),
                    ProceduralCharacter.CreateChromastone(host.transform, scope.assets),
                    ProceduralCharacter.CreateDnaAlien(host.transform, scope.assets, "DNA_Test"),
                };
                visuals[0].TriggerAttack();
                visuals[1].TriggerAction(CharacterAction.Beam);
                visuals[2].TriggerAction(CharacterAction.Spit, .45f);
                for (int frame = 0; frame < 90; frame++)
                {
                    for (int index = 0; index < visuals.Length; index++)
                    {
                        ICharacterVisual visual = visuals[index];
                        visual.Tick(new CharacterAnimationInput
                        {
                            deltaTime = 1f / 60f,
                            speed01 = frame / 90f,
                            planarSpeed = frame / 90f * 8f,
                            verticalSpeed = frame < 45 ? 4f : -4f,
                            grounded = frame % 60 < 30,
                            flying = index == 1 && frame > 55,
                            shield = index == 1 && frame > 70,
                            beam = index == 1 && frame > 65,
                        });
                        AssertFiniteSocket(visual.Muzzle, visual.transform);
                        AssertFiniteSocket(visual.Chest, visual.transform);
                        if (index < 2) AssertFiniteSocket(visual.OmnitrixSocket, visual.transform);
                        Assert.False(visual.IsImported);
                    }
                    if (frame % 15 == 0) yield return null;
                }
                foreach (ICharacterVisual visual in visuals)
                {
                    visual.Tick(new CharacterAnimationInput
                    {
                        deltaTime = float.PositiveInfinity, planarSpeed = float.PositiveInfinity,
                        speed01 = float.NaN, verticalSpeed = float.NaN, grounded = true,
                    });
                    AssertFiniteSocket(visual.Muzzle, visual.transform);
                }
                visuals[2].Tick(new CharacterAnimationInput { deltaTime = 1f / 60f, dead = true, grounded = true });
            }
        }

        [UnityTest]
        public IEnumerator ApprovedCatalogBuildsHumanoidGraphsWithoutMovingControllerRoots()
        {
            CharacterCatalog catalog = CharacterCatalog.Load();
            if (catalog == null || catalog.entries == null || catalog.entries.Length == 0)
                Assert.Ignore("No local approved CharacterCatalog. Run the Phase Three importer to exercise FBX Playables.");

            using (var scope = new AssetScope())
            {
                GameObject host = Track("ImportedVisualTests");
                foreach (CharacterCatalogEntry entry in catalog.entries)
                {
                    ICharacterVisual visual = entry.id == "ben"
                        ? CharacterVisualFactory.CreateBen(host.transform, scope.assets)
                        : entry.id == "chromastone"
                            ? CharacterVisualFactory.CreateChromastone(host.transform, scope.assets)
                            : CharacterVisualFactory.CreateDnaAlien(host.transform, scope.assets, "DNA_ImportedTest");
                    Assert.IsTrue(visual.IsImported, $"{entry.id} catalog entry silently fell back to procedural");
                    RetargetedCharacterVisual imported = (RetargetedCharacterVisual)visual;
                    Assert.IsTrue(imported.HasValidGraph);
                    Assert.IsFalse(imported.RigAnimator.applyRootMotion);
                    Vector3 authoredRigOffset = imported.RigAnimator.transform.localPosition;
                    Vector3 controllerRootPosition = imported.transform.position;
                    yield return new WaitForEndOfFrame();
                    imported.Tick(new CharacterAnimationInput { deltaTime = 1f / 60f, grounded = true });
                    yield return new WaitForEndOfFrame();
                    Bounds bounds = SkinnedBounds(imported.gameObject);
                    float expectedHeight = entry.id == "chromastone" ? 2.25f : 1.9f;
                    Assert.That(bounds.size.y, Is.EqualTo(expectedHeight).Within(.30f), entry.id + " metric height");
                    Assert.That(bounds.min.y, Is.EqualTo(0f).Within(.25f), entry.id + " foot offset");
                    AssertFiniteSocket(visual.Muzzle, visual.transform);
                    AssertFiniteSocket(visual.Chest, visual.transform);
                    AssertFiniteSocket(visual.OmnitrixSocket, visual.transform);
                    Assert.That(visual.Muzzle.lossyScale.x, Is.EqualTo(1f).Within(.03f));
                    Transform hips = imported.RigAnimator.GetBoneTransform(HumanBodyBones.Hips);
                    Assert.IsNotNull(hips, entry.id + " Humanoid Hips");
                    Transform secondary = entry.id == "dnalien"
                        ? imported.GetComponentsInChildren<Transform>(true).FirstOrDefault(item =>
                            item.name.IndexOf("tentacle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.name.IndexOf("tendril", StringComparison.OrdinalIgnoreCase) >= 0)
                        : null;
                    Quaternion secondaryInitial = secondary != null ? secondary.localRotation : Quaternion.identity;

                    CharacterAction action = entry.id == "dnalien" ? CharacterAction.Spit :
                        entry.id == "chromastone" ? CharacterAction.Beam : CharacterAction.Melee;
                    imported.TriggerAction(action, action == CharacterAction.Spit ? .45f : -1f);
                    for (int frame = 0; frame < 100; frame++)
                    {
                        CharacterAnimationInput input = new CharacterAnimationInput
                        {
                            deltaTime = Time.deltaTime,
                            planarSpeed = frame < 30 ? 6.5f : 0f,
                            speed01 = frame < 30 ? 1f : 0f,
                            verticalSpeed = frame >= 30 && frame < 45 ? 5f : -3f,
                            grounded = frame < 30 || frame >= 60,
                            flying = entry.id == "chromastone" && frame >= 65 && frame < 80,
                            shield = entry.id == "chromastone" && frame >= 80 && frame < 90,
                            dead = frame >= 92,
                        };
                        imported.Tick(input);
                        yield return new WaitForEndOfFrame();
                        if (frame < 90 && frame % 15 == 0)
                        {
                            Vector3 localHips = imported.transform.InverseTransformPoint(hips.position);
                            Assert.That(new Vector2(localHips.x, localHips.z).magnitude, Is.LessThan(.65f),
                                entry.id + " in-place Hips drifted away from its controller root at frame " + frame);
                            Bounds frameBounds = SkinnedBounds(imported.gameObject);
                            Assert.IsTrue(IsFinite(frameBounds.center.x) && IsFinite(frameBounds.center.y) && IsFinite(frameBounds.center.z));
                            if (secondary != null)
                                Assert.That(Quaternion.Angle(secondaryInitial, secondary.localRotation), Is.LessThan(30f),
                                    "Secondary bone accumulated procedural rotation instead of composing with its evaluated pose");
                        }
                    }
                    Assert.AreEqual(CharacterBaseMotion.Death, imported.CurrentBaseMotion);
                    float deathLength = imported.AnimationSet.Find(CharacterAnimationLogic.Death).clip.length;
                    for (float elapsed = 0f; elapsed < deathLength + .2f; elapsed += Time.deltaTime)
                    {
                        imported.Tick(new CharacterAnimationInput { deltaTime = Time.deltaTime, dead = true, grounded = true });
                        yield return new WaitForEndOfFrame();
                    }
                    Bounds clampedDeath = SkinnedBounds(imported.gameObject);
                    for (int frame = 0; frame < 6; frame++)
                    {
                        imported.Tick(new CharacterAnimationInput { deltaTime = Time.deltaTime, dead = true, grounded = true });
                        yield return new WaitForEndOfFrame();
                    }
                    Bounds heldDeath = SkinnedBounds(imported.gameObject);
                    Assert.That(Vector3.Distance(clampedDeath.center, heldDeath.center), Is.LessThan(.01f), entry.id + " death pose did not clamp");
                    Assert.That(Vector3.Distance(clampedDeath.size, heldDeath.size), Is.LessThan(.01f), entry.id + " death bounds did not stabilize");
                    Assert.That(Vector3.Distance(controllerRootPosition, imported.transform.position), Is.LessThan(.001f));
                    Assert.That(Vector3.Distance(authoredRigOffset, imported.RigAnimator.transform.localPosition),
                        Is.LessThan(.005f), entry.id + " root motion escaped into the Animator transform");
                    visual.gameObject.SetActive(false);
                }
            }
        }

        [UnityTest]
        public IEnumerator BeamTracesDamageAndEffectsFromPostAnimationMuzzle()
        {
            using (var scope = new AssetScope())
            {
                GameplayHarness harness = CreateGameplayHarness(scope.assets);
                OmnitrixState omnitrix = new OmnitrixState(harness.Tuning.omnitrix);
                PlayerAbilities abilities = harness.Player.AddComponent<PlayerAbilities>();
                abilities.Initialize(harness.Game, harness.Tuning, omnitrix, harness.Motor, harness.CameraRig,
                    harness.PlayerHealth, scope.assets, harness.Vfx, harness.Audio);
                Assert.IsTrue(omnitrix.TryTransform(AlienForm.Chromastone, out string reason), reason);
                omnitrix.Tick(.4f);
                abilities.enabled = false;

                // The camera ray passes just above the target. Only the post-Tick hand ray intersects it;
                // the stale pre-Tick socket eight metres to the right would miss completely.
                harness.ViewCamera.transform.SetPositionAndRotation(new Vector3(0f, 63f, -5f), Quaternion.identity);
                GameObject targetObject = Child(harness.Root.transform, "BeamTarget", new Vector3(0f, 60f, 10f));
                CharacterController targetCollider = targetObject.AddComponent<CharacterController>();
                targetCollider.height = 1.9f;
                targetCollider.radius = .5f;
                targetCollider.center = new Vector3(0f, .95f, 0f);
                Health targetHealth = targetObject.AddComponent<Health>();
                targetHealth.Initialize(85f, HealthTeam.Enemy);

                ProbeVisual probe = ProbeVisual.Create(harness.Player.transform,
                    new Vector3(8f, 61.4f, 0f), new Vector3(0f, 61.4f, 0f));
                ICharacterVisual oldVisual = (ICharacterVisual)GetField(abilities, "chromastoneVisual");
                oldVisual.gameObject.SetActive(false);
                SetField(abilities, "chromastoneVisual", probe);
                SetProperty(abilities, "ActiveVisual", probe);
                Cursor.lockState = CursorLockMode.Locked;
                yield return null;
                Physics.SyncTransforms();

                InvokePrivate(abilities, "BeginBeam");
                SetField(abilities, "beamFrameRequested", true);
                SetField(abilities, "beamFrameDeltaTime", 1f / 60f);
                InvokePrivate(abilities, "LateUpdate");

                Assert.AreEqual(1, probe.TickCount);
                Assert.IsTrue(probe.LastInput.beam);
                Assert.Less(targetHealth.Current, 85f, "Beam damage did not use the post-animation muzzle ray");
                var line = (LineRenderer)GetField(abilities, "beamLine");
                var light = (Light)GetField(abilities, "beamLight");
                Vector3 start = line.GetPosition(0);
                Vector3 end = line.GetPosition(1);
                Assert.That(Vector3.Distance(start, probe.MuzzleOnTick), Is.LessThan(.0001f));
                Assert.That(end.z, Is.GreaterThan(9f).And.LessThan(10f));
                Assert.That(Vector3.Distance(light.transform.position, end), Is.EqualTo(.25f).Within(.001f));
                abilities.StopActiveAbilities();
            }
        }

        [UnityTest]
        public IEnumerator DnaAlienReleasesAfterVisualTickFromCurrentMuzzleAndCancelsOnDeath()
        {
            using (var scope = new AssetScope())
            {
                GameplayHarness harness = CreateGameplayHarness(scope.assets);
                GameObject enemyObject = Child(harness.Root.transform, "DNA_ReleaseProbe", new Vector3(0f, 60f, 8f));
                enemyObject.AddComponent<CharacterController>();
                enemyObject.AddComponent<Health>();
                DnaAlienController enemy = enemyObject.AddComponent<DnaAlienController>();
                var tuning = new PhaseZeroTuning();
                enemy.Initialize(harness.Game, new EnemySpawnData(), enemyObject.transform.position, 0,
                    tuning, scope.assets, harness.Vfx, harness.Audio);
                enemy.enabled = false;
                harness.Game.Enemies.Add(enemy);

                ProbeVisual probe = ProbeVisual.Create(enemyObject.transform,
                    new Vector3(0f, 61.5f, 7.8f), new Vector3(.35f, 61.55f, 7.4f));
                ICharacterVisual oldVisual = (ICharacterVisual)GetField(enemy, "visual");
                oldVisual.gameObject.SetActive(false);
                SetField(enemy, "visual", probe);
                object spit = Enum.Parse(GetField(enemy, "pendingAttack").GetType(), "Spit");
                InvokePrivate(enemy, "BeginAttack", spit, .016f);
                Assert.That((float)GetField(enemy, "windupRemaining"),
                    Is.EqualTo(tuning.dnaAlien.attackWindup - .016f).Within(.0001f));
                Assert.AreEqual(tuning.dnaAlien.attackWindup, probe.LastReleaseDelay, .0001f);

                SetField(enemy, "windupRemaining", 0f);
                EnergyProjectile[] existingProjectiles = UnityEngine.Object.FindObjectsOfType<EnergyProjectile>();
                InvokePrivate(enemy, "Update");
                Assert.IsTrue((bool)GetField(enemy, "releaseAfterAnimation"));
                Assert.AreEqual(existingProjectiles.Length, UnityEngine.Object.FindObjectsOfType<EnergyProjectile>().Length,
                    "Update released the projectile before the animation tick");
                Physics.SyncTransforms();
                InvokePrivate(enemy, "LateUpdate");

                EnergyProjectile[] projectiles = UnityEngine.Object.FindObjectsOfType<EnergyProjectile>();
                Assert.AreEqual(existingProjectiles.Length + 1, projectiles.Length);
                EnergyProjectile projectile = projectiles.Except(existingProjectiles).Single();
                roots.Add(projectile.gameObject);
                Assert.AreEqual(1, probe.TickCount);
                Assert.That(Vector3.Distance(projectile.transform.position, probe.MuzzleOnTick), Is.LessThan(.0001f));
                Assert.AreEqual(CharacterAction.Spit, probe.LastAction);

                // A ray with no collider at all is still clear; an intervening wall is not.
                harness.PlayerController.enabled = false;
                Physics.SyncTransforms();
                Assert.IsTrue((bool)InvokePrivate(enemy, "HasLineOfSight"));
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "SpitLineOfSightBlocker";
                wall.transform.SetParent(harness.Root.transform, false);
                wall.transform.position = new Vector3(.175f, 61.3f, 3.7f);
                wall.transform.localScale = new Vector3(.6f, 2f, .5f);
                Physics.SyncTransforms();
                Assert.IsFalse((bool)InvokePrivate(enemy, "HasLineOfSight"));
                wall.GetComponent<Collider>().enabled = false;

                SetField(enemy, "pendingAttack", spit);
                SetField(enemy, "releaseAfterAnimation", true);
                enemy.Health.TakeDamage(new DamageInfo(999f, false, enemy.AimPosition, harness.PlayerHealth));
                Assert.IsFalse((bool)GetField(enemy, "releaseAfterAnimation"));
                int afterDeathCount = UnityEngine.Object.FindObjectsOfType<EnergyProjectile>().Length;
                InvokePrivate(enemy, "Update");
                InvokePrivate(enemy, "LateUpdate");
                Assert.IsTrue(probe.LastInput.dead);
                Assert.AreEqual(afterDeathCount, UnityEngine.Object.FindObjectsOfType<EnergyProjectile>().Length,
                    "A queued attack escaped after death");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PhaseZeroAndNycBothBootWithSharedCharacterAndHudContracts()
        {
            if (Resources.Load<PhaseZeroShaderRegistry>("PhaseZero/PhaseZeroShaderRegistry") == null)
                Assert.Ignore("Run PhaseZeroProjectSetup.CreateOrRepairBatch before the full scene PlayMode smoke test.");
            foreach (bool nyc in new[] { false, true })
            {
                GameObject root = Track(nyc ? "NycPlayModeSmoke" : "PhaseZeroPlayModeSmoke");
                PhaseZeroGame game = root.AddComponent<PhaseZeroGame>();
                game.Build(nyc ? new PhaseTwoWorldOptions() : null);
                Assert.IsNotNull(game.Hud);
                Assert.IsNotNull(game.Abilities.ActiveVisual);
                Assert.AreEqual(3, game.Enemies.Count);
                foreach (DnaAlienController enemy in game.Enemies)
                {
                    ICharacterVisual visual = enemy.GetComponentsInChildren<MonoBehaviour>(true).OfType<ICharacterVisual>().Single();
                    AssertFiniteSocket(visual.Muzzle, enemy.transform);
                }
                game.StartMission();
                yield return null;
                Assert.IsTrue(game.Omnitrix.TryTransform(AlienForm.Chromastone, out string reason), reason);
                yield return new WaitForSeconds(.45f);
                Assert.AreEqual(AlienForm.Chromastone, game.Omnitrix.Form);
                Assert.IsTrue(game.Abilities.ActiveVisual.gameObject.activeSelf);
                Assert.That(game.Abilities.ActiveVisual.transform.localScale.x, Is.EqualTo(1f).Within(.001f));
                AssertFiniteSocket(game.Abilities.ActiveVisual.Muzzle, game.PlayerTransform);
                UnityEngine.Object.Destroy(root);
                roots.Remove(root);
                yield return null;
            }
        }

        private sealed class ProbeVisual : MonoBehaviour, ICharacterVisual
        {
            public Transform Muzzle { get; private set; }
            public Transform Chest { get; private set; }
            public Transform OmnitrixSocket { get; private set; }
            public bool IsImported => false;
            public string BackendLabel => "Post-animation socket probe";
            public Vector3 MuzzleOnTick;
            public int TickCount;
            public CharacterAnimationInput LastInput;
            public CharacterAction LastAction;
            public float LastReleaseDelay;

            public static ProbeVisual Create(Transform parent, Vector3 initialMuzzle, Vector3 tickMuzzle)
            {
                var host = new GameObject("PostAnimationProbeVisual");
                host.transform.SetParent(parent, false);
                ProbeVisual probe = host.AddComponent<ProbeVisual>();
                probe.Muzzle = Socket(host.transform, "ProbeMuzzle");
                probe.Chest = Socket(host.transform, "ProbeChest");
                probe.OmnitrixSocket = Socket(host.transform, "ProbeOmnitrix");
                probe.Muzzle.position = initialMuzzle;
                probe.MuzzleOnTick = tickMuzzle;
                return probe;
            }

            private static Transform Socket(Transform parent, string name)
            {
                var socket = new GameObject(name).transform;
                socket.SetParent(parent, false);
                return socket;
            }

            public void Tick(CharacterAnimationInput input)
            {
                TickCount++;
                LastInput = input;
                Muzzle.position = MuzzleOnTick;
            }
            public void TriggerAttack() => LastAction = CharacterAction.Melee;
            public void TriggerAction(CharacterAction action, float releaseDelay = -1f)
            {
                LastAction = action;
                LastReleaseDelay = releaseDelay;
            }
            public void TriggerHit() => LastAction = CharacterAction.Hit;
        }

        private sealed class GameplayHarness
        {
            public GameObject Root;
            public PhaseZeroGame Game;
            public PhaseZeroTuning Tuning;
            public GameObject Player;
            public CharacterController PlayerController;
            public Health PlayerHealth;
            public PlayerMotor Motor;
            public Camera ViewCamera;
            public ThirdPersonCamera CameraRig;
            public PhaseZeroVfx Vfx;
            public ProceduralAudio Audio;
        }

        private GameplayHarness CreateGameplayHarness(PhaseZeroAssets assets)
        {
            GameObject root = Track("PhaseThreeGameplaySynchronization");
            PhaseZeroGame game = root.AddComponent<PhaseZeroGame>();
            game.enabled = false; // Flow/properties are driven directly without building a city.
            PhaseZeroTuning tuning = new PhaseZeroTuning();
            GameObject player = Child(root.transform, "ProbePlayer", new Vector3(0f, 60f, 0f));
            player.layer = 2;
            CharacterController controller = player.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.radius = .34f;
            controller.center = new Vector3(0f, 1f, 0f);
            Health playerHealth = player.AddComponent<Health>();
            playerHealth.Initialize(tuning.player.maxHealth, HealthTeam.Player);
            PlayerMotor motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;

            GameObject cameraObject = Child(root.transform, "ProbeCamera", new Vector3(0f, 62f, -5f));
            Camera viewCamera = cameraObject.AddComponent<Camera>();
            ThirdPersonCamera cameraRig = cameraObject.AddComponent<ThirdPersonCamera>();
            cameraRig.Initialize(viewCamera, player.transform, 0f);
            cameraRig.enabled = false;
            viewCamera.enabled = false;

            ProceduralAudio audio = Child(root.transform, "ProbeAudio", Vector3.zero).AddComponent<ProceduralAudio>();
            audio.Initialize(assets);
            PhaseZeroVfx vfx = Child(root.transform, "ProbeVfx", Vector3.zero).AddComponent<PhaseZeroVfx>();
            vfx.Initialize(assets);
            var mission = new MissionState();
            mission.Start(3, tuning.mission.beaconHoldSeconds);
            SetProperty(game, "Flow", GameFlow.Playing);
            SetProperty(game, "Tuning", tuning);
            SetProperty(game, "PlayerTransform", player.transform);
            SetProperty(game, "PlayerController", controller);
            SetProperty(game, "PlayerHealth", playerHealth);
            SetProperty(game, "Motor", motor);
            SetProperty(game, "CameraRig", cameraRig);
            SetProperty(game, "Audio", audio);
            SetProperty(game, "Vfx", vfx);
            SetProperty(game, "Mission", mission);
            SetProperty(game, "MissionFocusWorld", player.transform.position);
            return new GameplayHarness
            {
                Root = root, Game = game, Tuning = tuning, Player = player, PlayerController = controller,
                PlayerHealth = playerHealth, Motor = motor, ViewCamera = viewCamera, CameraRig = cameraRig,
                Vfx = vfx, Audio = audio,
            };
        }

        private static GameObject Child(Transform parent, string name, Vector3 worldPosition)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.transform.position = worldPosition;
            return child;
        }

        private static object GetField(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{name}");
            return field.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {target.GetType().Name}.{name}");
            field.SetValue(target, value);
        }

        private static void SetProperty(object target, string name, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(property, $"Missing property {target.GetType().Name}.{name}");
            MethodInfo setter = property.GetSetMethod(true);
            Assert.IsNotNull(setter, $"Missing setter {target.GetType().Name}.{name}");
            setter.Invoke(target, new[] { value });
        }

        private static object InvokePrivate(object target, string name, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Missing private method {target.GetType().Name}.{name}");
            return method.Invoke(target, arguments);
        }

        private static Bounds SkinnedBounds(GameObject root)
        {
            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.IsNotEmpty(renderers);
            Bounds bounds = renderers[0].bounds;
            foreach (SkinnedMeshRenderer renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static void AssertFiniteSocket(Transform socket, Transform owner)
        {
            Assert.IsNotNull(socket, "Character socket missing under " + owner.name);
            Vector3 local = owner.InverseTransformPoint(socket.position);
            Assert.IsTrue(IsFinite(local.x) && IsFinite(local.y) && IsFinite(local.z));
            Assert.That(local.magnitude, Is.LessThan(4f), "Socket escaped metric character bounds: " + socket.name);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
