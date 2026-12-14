using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Ben10.PhaseZero
{
    public enum GameFlow { Ready, Playing, Paused, Completed, Failed }

    public sealed class PhaseZeroGame : MonoBehaviour
    {
        public static PhaseZeroGame Instance { get; private set; }

        public GameFlow Flow { get; private set; } = GameFlow.Ready;
        public bool IsPlaying => Flow == GameFlow.Playing;
        public bool CanControl => IsPlaying && Cursor.lockState == CursorLockMode.Locked;
        public PhaseZeroTuning Tuning { get; private set; }
        public CityLayoutData Layout { get; private set; }
        public PhaseZeroAssets Assets { get; private set; }
        public IPlayableCity City { get; private set; }
        public PhaseTwoCityStreamer NycCity { get; private set; }
        public PhaseTwoWorldOptions WorldOptions { get; private set; }
        public bool IsPhaseTwo => WorldOptions != null;
        public Vector3 MissionFocusWorld { get; private set; }
        public Transform PlayerTransform { get; private set; }
        public CharacterController PlayerController { get; private set; }
        public Health PlayerHealth { get; private set; }
        public PlayerMotor Motor { get; private set; }
        public PlayerAbilities Abilities { get; private set; }
        public ThirdPersonCamera CameraRig { get; private set; }
        public PhaseZeroVfx Vfx { get; private set; }
        public ProceduralAudio Audio { get; private set; }
        public MissionBeacon Beacon { get; private set; }
        public PhaseZeroHud Hud { get; private set; }
        public MissionState Mission { get; private set; }
        public OmnitrixState Omnitrix => Abilities != null ? Abilities.Omnitrix : null;
        public List<DnaAlienController> Enemies { get; } = new List<DnaAlienController>();
        public float DistanceToBeacon { get; private set; }
        public float BestTime { get; private set; }

        public void Build(PhaseTwoWorldOptions phaseTwoWorld = null)
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            WorldOptions = phaseTwoWorld;
            name = IsPhaseTwo ? "PhaseTwoNYCRuntime" : "PhaseZeroRuntime";
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Time.timeScale = 1f;
            Physics.gravity = new Vector3(0f, -24f, 0f);

            Tuning = PhaseZeroTuning.Load();
            Layout = CityLayoutData.Load();
            Assets = new PhaseZeroAssets(PhaseZeroShaderRegistry.Load(), Layout.seed);
            Mission = new MissionState();
            Mission.PhaseChanged += HandleMissionPhase;
            BestTime = PlayerPrefs.GetFloat("PhaseZero.BestTime", 0f);

            GameObject audioObject = CreateRuntimeObject("ProceduralAudio");
            Audio = audioObject.AddComponent<ProceduralAudio>();
            Audio.Initialize(Assets);
            GameObject vfxObject = CreateRuntimeObject("ProceduralVFX");
            Vfx = vfxObject.AddComponent<PhaseZeroVfx>();
            Vfx.Initialize(Assets);

            ConfigureEnvironment();
            if (IsPhaseTwo)
            {
                PhaseTwoCityManifest nycManifest = PhaseTwoCityManifest.Load(WorldOptions.regionFolder);
                NycCity = CreateRuntimeObject("RealNYCityRoot").AddComponent<PhaseTwoCityStreamer>();
                NycCity.Build(nycManifest, Assets, WorldOptions.regionFolder);
                City = NycCity;
                MissionFocusWorld = nycManifest.BeaconPosition;
            }
            else
            {
                ProceduralCity proceduralCity = CreateRuntimeObject("CityRoot").AddComponent<ProceduralCity>();
                proceduralCity.Build(Layout, Assets);
                City = proceduralCity;
                MissionFocusWorld = Layout.BeaconWorld;
            }
            BuildPlayer();
            BuildEnemies();
            Beacon = CreateRuntimeObject("HighbreedBeacon").AddComponent<MissionBeacon>();
            if (IsPhaseTwo) Beacon.Initialize(MissionFocusWorld, Quaternion.identity, Assets, Vfx);
            else Beacon.Initialize(Layout.BeaconWorld, Layout.Rotation, Assets, Vfx);
            DistanceToBeacon = Vector3.Distance(PlayerTransform.position, Beacon.transform.position);

            Hud = CreateRuntimeObject("PhaseZeroHUD").AddComponent<PhaseZeroHud>();
            Hud.Initialize(this, Assets);
            UnlockCursor();
            Flow = GameFlow.Ready;
            string mode = IsPhaseTwo ? "PhaseTwo/" + NycCity.RegionId : "PhaseZero";
            Debug.Log($"[{mode}] Ready | {City.BuildingCount} buildings | {City.TriangleCount} city triangles | " +
                      $"{City.ColliderCount} static colliders | {Enemies.Count} DNAliens | Mono/URP");
        }

        private void BuildPlayer()
        {
            GameObject player = CreateRuntimeObject("Player_Ben10");
            player.layer = 2; // Built-in Ignore Raycast layer; projectiles explicitly include it.
            PlayerTransform = player.transform;
            Vector3 spawnPosition = IsPhaseTwo ? NycCity.Manifest.SpawnPosition : Layout.PlayerSpawnWorld;
            float spawnYaw = IsPhaseTwo ? NycCity.Manifest.spawn.yaw_degrees : Layout.playerSpawn.yaw + Layout.rotationDegrees;
            PlayerTransform.SetPositionAndRotation(spawnPosition, Quaternion.Euler(0f, spawnYaw, 0f));

            PlayerController = player.AddComponent<CharacterController>();
            PlayerController.height = 2f;
            PlayerController.radius = 0.34f;
            PlayerController.center = new Vector3(0f, 1f, 0f);
            PlayerController.stepOffset = 0.35f;
            PlayerController.slopeLimit = 46f;
            PlayerController.skinWidth = 0.04f;
            PlayerController.minMoveDistance = 0f;

            PlayerHealth = player.AddComponent<Health>();
            PlayerHealth.Initialize(Tuning.player.maxHealth, HealthTeam.Player, 0.5f);
            PlayerHealth.Died += HandlePlayerDied;
            OmnitrixState omnitrix = new OmnitrixState(Tuning.omnitrix, Tuning.chromastone.flightDrainPerSecond);
            Motor = player.AddComponent<PlayerMotor>();

            GameObject cameraObject = CreateRuntimeObject("ThirdPersonCamera");
            cameraObject.tag = "MainCamera";
            Camera viewCamera = cameraObject.AddComponent<Camera>();
            viewCamera.clearFlags = CameraClearFlags.Skybox;
            viewCamera.farClipPlane = IsPhaseTwo ? NycCity.Manifest.FarClip : 1000f;
            viewCamera.allowHDR = true;
            viewCamera.allowMSAA = true;
            UniversalAdditionalCameraData cameraData = cameraObject.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData == null) cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.renderShadows = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            cameraObject.AddComponent<AudioListener>();
            CameraRig = cameraObject.AddComponent<ThirdPersonCamera>();
            CameraRig.Initialize(viewCamera, PlayerTransform, spawnYaw);

            Abilities = player.AddComponent<PlayerAbilities>();
            Abilities.Initialize(this, Tuning, omnitrix, Motor, CameraRig, PlayerHealth, Assets, Vfx, Audio);
            Motor.Initialize(this, Tuning, City, CameraRig, Abilities, omnitrix, Audio);
            if (NycCity != null) NycCity.InitializeFocus(PlayerTransform, viewCamera);
        }

        private void BuildEnemies()
        {
            int count = IsPhaseTwo ? NycCity.Manifest.mission.enemy_spawns.Length : Layout.enemySpawns.Length;
            if (count < Tuning.mission.enemyCount)
                throw new InvalidOperationException("The selected world does not provide enough safe mission enemy spawns.");
            for (int i = 0; i < count; i++)
            {
                EnemySpawnData spawn;
                Vector3 position;
                if (IsPhaseTwo)
                {
                    PhaseTwoEnemySpawn nycSpawn = NycCity.Manifest.mission.enemy_spawns[i];
                    position = PhaseTwoCityManifest.DataVector(nycSpawn.position);
                    spawn = new EnemySpawnData { patrolRadius = nycSpawn.patrol_radius };
                }
                else
                {
                    spawn = Layout.enemySpawns[i];
                    position = Layout.LocalToWorld(new Vector3(spawn.x, spawn.y, spawn.z));
                }
                GameObject enemy = CreateRuntimeObject($"DNAlien_{i + 1:00}");
                enemy.transform.position = position;
                enemy.AddComponent<CharacterController>();
                enemy.AddComponent<Health>();
                DnaAlienController controller = enemy.AddComponent<DnaAlienController>();
                controller.Initialize(this, spawn, position, i, Tuning, Assets, Vfx, Audio);
                Enemies.Add(controller);
            }
        }

        private void ConfigureEnvironment()
        {
            GameObject environment = CreateRuntimeObject("SunsetEnvironment");
            Material sky = Assets.Track(new Material(Assets.SkyboxTemplate));
            sky.SetColor("_SkyTint", new Color(0.32f, 0.4f, 0.62f));
            sky.SetColor("_GroundColor", new Color(0.12f, 0.075f, 0.13f));
            sky.SetFloat("_AtmosphereThickness", 1.1f);
            sky.SetFloat("_Exposure", 1.15f);
            sky.SetFloat("_SunSize", 0.035f);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.3f, 0.45f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.23f, 0.28f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.075f, 0.1f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 0.7f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.15f, 0.18f, 0.27f);
            RenderSettings.fogDensity = IsPhaseTwo ? 0.00085f : 0.0017f;

            GameObject sunObject = CreateRuntimeObject("SunsetKeyLight");
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.74f, 0.55f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.78f;
            sunObject.transform.rotation = Quaternion.Euler(42f, -34f, 0f);
            RenderSettings.sun = sun;

            Volume volume = environment.AddComponent<Volume>();
            volume.isGlobal = true;
            VolumeProfile profile = Assets.Track(ScriptableObject.CreateInstance<VolumeProfile>());
            volume.profile = profile;
            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;
            Bloom bloom = profile.Add<Bloom>(true);
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.55f;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;
            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.postExposure.overrideState = true;
            color.postExposure.value = 0.1f;
            color.contrast.overrideState = true;
            color.contrast.value = 12f;
            color.saturation.overrideState = true;
            color.saturation.value = 8f;
            Vignette vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.18f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.35f;
            DynamicGI.UpdateEnvironment();
        }

        public GameObject CreateRuntimeObject(string objectName)
        {
            GameObject item = new GameObject(objectName);
            item.transform.SetParent(transform, false);
            return item;
        }

        private void Update()
        {
            if (!IsPlaying && Input.GetKeyDown(KeyCode.R) &&
                (Flow == GameFlow.Completed || Flow == GameFlow.Failed || Flow == GameFlow.Paused))
            {
                RestartMission();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F11))
                Screen.fullScreen = !Screen.fullScreen;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (Flow == GameFlow.Playing) PauseMission();
                else if (Flow == GameFlow.Paused) ResumeMission();
            }

            if (!IsPlaying)
                return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            DistanceToBeacon = Vector3.Distance(PlayerTransform.position, Beacon.transform.position);
            bool absorbHeld = CanControl && Input.GetKey(KeyCode.E);
            Mission.Tick(dt, absorbHeld, Omnitrix.Form, DistanceToBeacon, Tuning.mission.beaconRadius);
            Beacon.SetAbsorptionProgress(Mission.Absorption01);
        }

        public void StartMission()
        {
            if (Flow != GameFlow.Ready) return;
            Mission.Start(Tuning.mission.enemyCount, Tuning.mission.beaconHoldSeconds);
            Flow = GameFlow.Playing;
            LockCursor();
            Audio.Play("ui", 0.7f);
            Hud.ShowToast("Signal located — neutralize the DNAlien squad", 2.5f);
        }

        public void PauseMission()
        {
            if (!IsPlaying) return;
            Flow = GameFlow.Paused;
            Abilities.StopActiveAbilities();
            Time.timeScale = 0f;
            UnlockCursor();
            Audio.Play("ui", 0.5f);
        }

        public void ResumeMission()
        {
            if (Flow != GameFlow.Paused) return;
            Time.timeScale = 1f;
            Flow = GameFlow.Playing;
            LockCursor();
            Audio.Play("ui", 0.5f);
        }

        public void RestartMission()
        {
            Time.timeScale = 1f;
            Scene active = SceneManager.GetActiveScene();
            SceneManager.LoadScene(active.buildIndex);
        }

        public void NotifyEnemyDefeated(DnaAlienController enemy)
        {
            if (IsPlaying)
                Mission.RegisterEnemyDefeated();
        }

        private void HandleMissionPhase(MissionPhase phase)
        {
            switch (phase)
            {
                case MissionPhase.AbsorbBeacon:
                    Beacon.SetUnlocked();
                    Audio.Play("absorb", 0.8f);
                    Hud?.ShowToast("Beacon shield down — become Chromastone and hold E nearby", 3.2f);
                    break;
                case MissionPhase.Completed:
                    CompleteMission();
                    break;
                case MissionPhase.Failed:
                    FailMission();
                    break;
            }
        }

        private void CompleteMission()
        {
            if (!IsPlaying) return;
            Flow = GameFlow.Completed;
            Abilities.StopActiveAbilities();
            Motor.StopFlight();
            UnlockCursor();
            Beacon.Complete();
            Audio.Play("complete", 0.85f);
            if (BestTime <= 0f || Mission.ElapsedSeconds < BestTime)
            {
                BestTime = Mission.ElapsedSeconds;
                PlayerPrefs.SetFloat("PhaseZero.BestTime", BestTime);
                PlayerPrefs.Save();
            }
        }

        private void HandlePlayerDied(Health _)
        {
            Mission.Fail();
        }

        private void FailMission()
        {
            if (!IsPlaying) return;
            Flow = GameFlow.Failed;
            Abilities.StopActiveAbilities();
            Motor.StopFlight();
            UnlockCursor();
            Audio.Play("fail", 0.75f);
        }

        private void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            CameraRig.InputEnabled = true;
        }

        private void UnlockCursor()
        {
            CameraRig.InputEnabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && IsPlaying)
                PauseMission();
        }

        private void OnDestroy()
        {
            if (PlayerHealth != null) PlayerHealth.Died -= HandlePlayerDied;
            if (Mission != null) Mission.PhaseChanged -= HandleMissionPhase;
            Time.timeScale = 1f;
            RenderSettings.skybox = null;
            if (Instance == this) Instance = null;
            Assets?.Dispose();
        }
    }
}
