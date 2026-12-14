using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Ben10.PhaseZero
{
    public sealed class PhaseZeroHud : MonoBehaviour
    {
        private sealed class EnemyBar
        {
            public GameObject root;
            public RectTransform rect;
            public RectTransform fill;
        }

        private static readonly Vector2 ReferenceResolution = new Vector2(1600f, 900f);
        private static readonly Color Green = new Color(0.25f, 1f, 0.55f, 1f);
        private static readonly Color Cyan = new Color(0.3f, 0.85f, 1f, 1f);
        private static readonly Color PanelColor = new Color(0.025f, 0.04f, 0.065f, 0.82f);

        private PhaseZeroGame game;
        private Font font;
        private Canvas canvas;
        private RectTransform canvasRect;
        private RectTransform worldLayer;
        private RectTransform healthFill;
        private RectTransform chargeFill;
        private RectTransform absorptionFill;
        private GameObject absorptionBar;
        private Text formText;
        private Text healthText;
        private Text chargeText;
        private Text transformText;
        private Text objectiveTitle;
        private Text objectiveDetail;
        private Text abilityText;
        private Text promptText;
        private GameObject promptPanel;
        private GameObject controlsPanel;
        private GameObject diagnosticsPanel;
        private Text diagnosticsText;
        private Text toastText;
        private CanvasGroup toastGroup;
        private CanvasGroup hitMarker;
        private Image damageOverlay;
        private RectTransform beaconMarker;
        private Image beaconDiamond;
        private Text beaconLabel;
        private GameObject readyModal;
        private GameObject pauseModal;
        private GameObject endModal;
        private Text endTitle;
        private Text endBody;
        private readonly List<EnemyBar> enemyBars = new List<EnemyBar>();
        private GameFlow lastFlow = (GameFlow)(-1);
        private float toastTimer;
        private float hitTimer;
        private float damageTimer;
        private float smoothedFrameTime = 1f / 60f;
        private float boundaryToastCooldown;

        public void Initialize(PhaseZeroGame owner, PhaseZeroAssets assets)
        {
            game = owner;
            font = assets.UiFont != null ? assets.UiFont : assets.Track(Font.CreateDynamicFontFromOSFont("Arial", 16));
            EnsureEventSystem();
            BuildCanvas();
            BuildStatusPanel();
            BuildObjective();
            BuildCrosshair();
            BuildPrompts();
            BuildControls();
            BuildWorldMarkers();
            BuildModals();
            BuildDamageOverlay();
            RefreshModal(true);
        }

        private void BuildCanvas()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
            canvasRect = GetComponent<RectTransform>();

            worldLayer = FullRect("WorldSpaceOverlay", transform);
        }

        private void BuildStatusPanel()
        {
            Image panel = Panel("PlayerStatus", transform, new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(22f,-22f), new Vector2(370f,154f), PanelColor);
            Panel("GreenAccent", panel.transform, new Vector2(0f,1f), new Vector2(0f,1f), Vector2.zero, new Vector2(4f,154f), Green);
            formText = Label("Form", panel.transform, "BEN TENNYSON", 22, Green, TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(18f,-10f), new Vector2(334f,30f), FontStyle.Bold);
            healthText = Label("HealthText", panel.transform, "HEALTH", 14, Color.white, TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(18f,-43f), new Vector2(334f,18f));
            healthFill = Bar(panel.transform, "HealthBar", new Vector2(18f,-65f), new Vector2(332f,14f),
                new Color(0.2f,0.9f,0.42f), new Color(0.12f,0.04f,0.055f,0.9f));
            chargeText = Label("ChargeText", panel.transform, "OMNITRIX", 14, Cyan, TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(18f,-85f), new Vector2(334f,18f));
            chargeFill = Bar(panel.transform, "ChargeBar", new Vector2(18f,-107f), new Vector2(332f,12f),
                Cyan, new Color(0.025f,0.09f,0.13f,0.9f));
            transformText = Label("TransformHint", panel.transform, "[1] BEN   [2 / Q] CHROMASTONE", 13, new Color(0.7f,0.76f,0.82f), TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(18f,-125f), new Vector2(334f,20f));
        }

        private void BuildObjective()
        {
            Image panel = Panel("Objective", transform, new Vector2(0.5f,1f), new Vector2(0.5f,1f), new Vector2(0f,-20f), new Vector2(620f,82f), PanelColor);
            objectiveTitle = Label("MissionTitle", panel.transform, "TIMES SQUARE SIGNAL", 14, Green, TextAnchor.MiddleCenter,
                new Vector2(0.5f,1f), new Vector2(0.5f,1f), new Vector2(0f,-10f), new Vector2(590f,22f), FontStyle.Bold);
            objectiveDetail = Label("MissionObjective", panel.transform, string.Empty, 20, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f,1f), new Vector2(0.5f,1f), new Vector2(0f,-36f), new Vector2(590f,36f), FontStyle.Bold);
        }

        private void BuildCrosshair()
        {
            Image crosshair = Panel("Crosshair", transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(32f,32f), Color.clear);
            Color lineColor = new Color(1f,1f,1f,0.82f);
            Panel("Top", crosshair.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,10f), new Vector2(2f,7f), lineColor);
            Panel("Bottom", crosshair.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,-10f), new Vector2(2f,7f), lineColor);
            Panel("Left", crosshair.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(-10f,0f), new Vector2(7f,2f), lineColor);
            Panel("Right", crosshair.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(10f,0f), new Vector2(7f,2f), lineColor);

            Image hit = Panel("HitMarker", crosshair.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(34f,34f), Color.clear);
            hitMarker = hit.gameObject.AddComponent<CanvasGroup>();
            hitMarker.alpha = 0f;
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -9f : 9f;
                float y = i < 2 ? 9f : -9f;
                Image slash = Panel("HitSlash", hit.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(x,y), new Vector2(10f,2f), Green);
                slash.rectTransform.localRotation = Quaternion.Euler(0f,0f,(i == 0 || i == 3) ? -45f : 45f);
            }
        }

        private void BuildPrompts()
        {
            promptPanel = Panel("InteractionPrompt", transform, new Vector2(0.5f,0f), new Vector2(0.5f,0f), new Vector2(0f,185f), new Vector2(690f,48f), PanelColor).gameObject;
            promptText = Label("PromptText", promptPanel.transform, string.Empty, 19, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(660f,42f), FontStyle.Bold);
            absorptionBar = Panel("AbsorptionProgress", transform, new Vector2(0.5f,0f), new Vector2(0.5f,0f), new Vector2(0f,164f), new Vector2(380f,12f), new Color(0.02f,0.08f,0.06f,0.9f)).gameObject;
            absorptionFill = Bar(absorptionBar.transform, "AbsorptionFill", Vector2.zero, new Vector2(380f,12f), Green, Color.clear);

            GameObject toast = Panel("Toast", transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,128f), new Vector2(820f,48f), new Color(0.01f,0.025f,0.04f,0.72f)).gameObject;
            toastGroup = toast.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0f;
            toastText = Label("ToastText", toast.transform, string.Empty, 20, Green, TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(790f,42f), FontStyle.Bold);

            Image abilityPanel = Panel("AbilityPanel", transform, new Vector2(1f,0f), new Vector2(1f,0f), new Vector2(-22f,22f), new Vector2(370f,112f), PanelColor);
            abilityText = Label("AbilityText", abilityPanel.transform, string.Empty, 16, Color.white, TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(16f,-12f), new Vector2(338f,90f));
        }

        private void BuildControls()
        {
            Image panel = Panel("ControlsHelp", transform, new Vector2(0f,0f), new Vector2(0f,0f), new Vector2(22f,22f), new Vector2(575f,142f), PanelColor);
            controlsPanel = panel.gameObject;
            Label("ControlsText", panel.transform,
                "WASD  Move    Mouse  Look    Space  Jump / Ascend    Ctrl / C  Descend\n" +
                "Shift  Sprint / Boost    F  Flight    LMB  Punch / UV Beam    RMB  Shield\n" +
                "Q / Tab / 1 / 2  Transform    E  Absorb Beacon    Esc  Pause\n" +
                "F1  Toggle help    F3  Performance    F11  Fullscreen    R  Retry after mission",
                15, new Color(0.8f,0.85f,0.9f), TextAnchor.MiddleLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(16f,-10f), new Vector2(545f,122f));

            Image diagnostics = Panel("Diagnostics", transform, new Vector2(1f,1f), new Vector2(1f,1f), new Vector2(-22f,-22f), new Vector2(330f,156f), PanelColor);
            diagnosticsPanel = diagnostics.gameObject;
            diagnosticsText = Label("DiagnosticsText", diagnostics.transform, string.Empty, 14, Green, TextAnchor.UpperLeft,
                new Vector2(0f,1f), new Vector2(0f,1f), new Vector2(14f,-10f), new Vector2(304f,138f), FontStyle.Normal, false);
            diagnosticsPanel.SetActive(false);
        }

        private void BuildWorldMarkers()
        {
            for (int i = 0; i < 4; i++)
            {
                GameObject root = Panel("EnemyHealth_" + i, worldLayer, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(118f,18f), new Color(0.02f,0.02f,0.03f,0.85f)).gameObject;
                Label("DNA", root.transform, "DNA", 10, new Color(0.75f,1f,0.45f), TextAnchor.MiddleLeft,
                    new Vector2(0f,0.5f), new Vector2(0f,0.5f), new Vector2(4f,0f), new Vector2(25f,14f), FontStyle.Bold, false);
                RectTransform fill = Bar(root.transform, "EnemyFill", new Vector2(28f,-5f), new Vector2(84f,10f),
                    new Color(0.65f,1f,0.18f), Color.clear);
                enemyBars.Add(new EnemyBar { root = root, rect = root.GetComponent<RectTransform>(), fill = fill });
                root.SetActive(false);
            }

            Image marker = Panel("BeaconMarker", worldLayer, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(132f,54f), Color.clear);
            beaconMarker = marker.rectTransform;
            beaconDiamond = Panel("Diamond", marker.transform, new Vector2(0.5f,1f), new Vector2(0.5f,1f), new Vector2(0f,0f), new Vector2(17f,17f), Green);
            beaconDiamond.rectTransform.localRotation = Quaternion.Euler(0f,0f,45f);
            beaconLabel = Label("BeaconDistance", marker.transform, "BEACON", 13, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f,0f), new Vector2(0.5f,0f), new Vector2(0f,-19f), new Vector2(130f,22f), FontStyle.Bold);
        }

        private void BuildModals()
        {
            readyModal = CreateModalWindow("ReadyModal", game.IsPhaseTwo ? "BEN 10 // PHASE TWO NYC (EXPERIMENTAL)" : "BEN 10 // PHASE ZERO", out Text readyBody, out Button readyButton);
            readyBody.text = game.IsPhaseTwo
                ? "REAL NYC DATA PIPELINE\n\nFight as Ben, transform into Chromastone and contain the Highbreed signal.\n\n" +
                  game.NycCity.Manifest.description + "\n\n" +
                  "NYC OTI Open Data  •  Flat street datum until DEM  •  Experimental LOD1 roofs"
                : "TIMES SQUARE SIGNAL\n\nA Highbreed beacon has deployed a DNAlien squad in Manhattan.\n" +
                  "Fight as Ben, transform into Chromastone, absorb energy with your shield,\nand contain the signal.\n\n" +
                  "Original procedural blockout  •  500 × 500 m  •  No downloaded assets";
            readyButton.GetComponentInChildren<Text>().text = "START MISSION";
            readyButton.onClick.AddListener(game.StartMission);

            pauseModal = CreateModalWindow("PauseModal", "PAUSED", out Text pauseBody, out Button resumeButton);
            pauseBody.text = "Chromastone's shield absorbs green DNAlien energy projectiles\nand converts them back into Omnitrix charge.";
            resumeButton.GetComponentInChildren<Text>().text = "RESUME";
            resumeButton.onClick.AddListener(game.ResumeMission);
            CreateVolumeSlider(pauseModal.transform, new Vector2(0f,-52f));
            CreateButton(pauseModal.transform, "RESTART MISSION", new Vector2(0f,-206f), new Vector2(300f,48f), game.RestartMission, false);

            endModal = CreateModalWindow("EndModal", "MISSION COMPLETE", out endBody, out Button retryButton);
            endTitle = FindChildText(endModal.transform, "WindowTitle");
            retryButton.GetComponentInChildren<Text>().text = "PLAY AGAIN  [R]";
            retryButton.onClick.AddListener(game.RestartMission);
            Label("BestHint", endModal.transform, "Tip: hold RMB when a DNAlien winds up a green spit attack.",
                15, new Color(0.7f,0.78f,0.84f), TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,-202f), new Vector2(600f,30f));
        }

        private GameObject CreateModalWindow(string name, string title, out Text body, out Button primary)
        {
            GameObject modal = Panel(name, transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero, new Color(0.01f,0.02f,0.04f,0.8f)).gameObject;
            Stretch(modal.GetComponent<RectTransform>());
            Image window = Panel("Window", modal.transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(760f,510f), new Color(0.025f,0.045f,0.075f,0.97f));
            Panel("TopAccent", window.transform, new Vector2(0.5f,1f), new Vector2(0.5f,1f), Vector2.zero, new Vector2(760f,5f), Green);
            Label("WindowTitle", window.transform, title, 38, Green, TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,164f), new Vector2(700f,60f), FontStyle.Bold);
            body = Label("WindowBody", window.transform, string.Empty, 19, new Color(0.88f,0.92f,0.96f), TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), new Vector2(0f,45f), new Vector2(650f,180f));
            primary = CreateButton(window.transform, "START", new Vector2(0f,-142f), new Vector2(320f,54f), null, true);
            return modal;
        }

        private void BuildDamageOverlay()
        {
            damageOverlay = Panel("DamageVignette", transform, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero, Color.clear);
            Stretch(damageOverlay.rectTransform);
            damageOverlay.transform.SetAsLastSibling();
        }

        private void CreateVolumeSlider(Transform parent, Vector2 position)
        {
            Text valueLabel = Label("VolumeLabel", parent, "MASTER VOLUME", 13, new Color(0.7f,0.8f,0.85f), TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), position + new Vector2(0f,24f), new Vector2(300f,20f), FontStyle.Bold, false);
            Image root = Panel("VolumeSlider", parent, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), position, new Vector2(300f,18f), new Color(0.06f,0.1f,0.14f,1f));
            Slider slider = root.gameObject.AddComponent<Slider>();

            RectTransform fillArea = FullRect("FillArea", root.transform);
            fillArea.offsetMin = new Vector2(8f,0f);
            fillArea.offsetMax = new Vector2(-8f,0f);
            Image fill = Panel("Fill", fillArea, Vector2.zero, new Vector2(0.5f,0.5f), Vector2.zero, Vector2.zero, Green);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(0f,1f);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            RectTransform handleArea = FullRect("HandleSlideArea", root.transform);
            handleArea.offsetMin = new Vector2(10f,0f);
            handleArea.offsetMax = new Vector2(-10f,0f);
            Image handle = Panel("Handle", handleArea, Vector2.zero, new Vector2(0.5f,0.5f), Vector2.zero, new Vector2(18f,0f), Color.white);
            handle.rectTransform.anchorMin = Vector2.zero;
            handle.rectTransform.anchorMax = new Vector2(0f,1f);
            handle.rectTransform.sizeDelta = new Vector2(18f,0f);

            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            float initial = Mathf.Clamp01(PlayerPrefs.GetFloat("PhaseZero.MasterVolume", 0.65f));
            slider.value = initial;
            valueLabel.text = $"MASTER VOLUME   {Mathf.RoundToInt(initial * 100f)}%";
            slider.onValueChanged.AddListener(value =>
            {
                game.Audio.SetVolume(value);
                valueLabel.text = $"MASTER VOLUME   {Mathf.RoundToInt(value * 100f)}%";
            });
        }

        private void Update()
        {
            if (game == null || game.Omnitrix == null)
                return;
            float unscaledDt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Input.GetKeyDown(KeyCode.F1)) controlsPanel.SetActive(!controlsPanel.activeSelf);
            if (Input.GetKeyDown(KeyCode.F3)) diagnosticsPanel.SetActive(!diagnosticsPanel.activeSelf);

            UpdateStatus();
            UpdateObjective();
            UpdatePrompt();
            UpdateWorldOverlay();
            UpdateFeedback(unscaledDt);
            RefreshModal(false);
            if (diagnosticsPanel.activeSelf) UpdateDiagnostics(unscaledDt);
        }

        private void UpdateStatus()
        {
            OmnitrixState omnitrix = game.Omnitrix;
            bool alien = omnitrix.Form == AlienForm.Chromastone;
            formText.text = alien ? "CHROMASTONE" : "BEN TENNYSON";
            formText.color = alien ? new Color(0.95f,0.45f,1f) : Green;
            healthText.text = $"HEALTH   {Mathf.CeilToInt(game.PlayerHealth.Current)} / {Mathf.CeilToInt(game.PlayerHealth.Maximum)}";
            healthFill.sizeDelta = new Vector2(332f * game.PlayerHealth.Normalized, 14f);
            healthFill.GetComponent<Image>().color = game.PlayerHealth.Normalized < 0.3f
                ? new Color(1f,0.2f,0.18f) : new Color(0.2f,0.9f,0.42f);
            chargeText.text = $"OMNITRIX CHARGE   {Mathf.FloorToInt(omnitrix.Charge)}%";
            chargeFill.sizeDelta = new Vector2(332f * omnitrix.Charge01, 12f);
            transformText.text = omnitrix.CooldownRemaining > 0f
                ? $"TRANSFORM COOLDOWN  {omnitrix.CooldownRemaining:0.0}s"
                : "[1] BEN   [2 / Q / TAB] CHROMASTONE";

            if (alien)
            {
                abilityText.text = "<color=#F58CFF>CHROMASTONE // ONLINE</color>\n" +
                                   $"LMB  UV Beam     RMB  {(game.Abilities.IsShieldActive ? "<color=#66FFAA>ABSORBING</color>" : "Energy Shield")}\n" +
                                   $"F  Flight: {(game.Motor.IsFlying ? "<color=#66FFAA>ON</color>" : "OFF")}    Space / Ctrl  Altitude";
            }
            else
            {
                abilityText.text = "<color=#66FFAA>BEN // HUMAN FORM</color>\nLMB  Strike     Shift  Sprint     Space  Jump\nQ / 2  Activate the Ultimatrix";
            }
        }

        private void UpdateObjective()
        {
            switch (game.Mission.Phase)
            {
                case MissionPhase.NotStarted:
                    objectiveTitle.text = "MANHATTAN // PHASE ZERO";
                    objectiveDetail.text = "Times Square Signal — ready";
                    break;
                case MissionPhase.EliminateSquad:
                    int defeated = game.Mission.TotalEnemies - game.Mission.RemainingEnemies;
                    objectiveTitle.text = "TIMES SQUARE SIGNAL";
                    objectiveDetail.text = $"Neutralize DNAliens   {defeated} / {game.Mission.TotalEnemies}";
                    break;
                case MissionPhase.AbsorbBeacon:
                    objectiveTitle.text = "BEACON SHIELD DISABLED";
                    objectiveDetail.text = "Become Chromastone and hold E near the beacon";
                    break;
                case MissionPhase.Completed:
                    objectiveTitle.text = "SIGNAL CONTAINED";
                    objectiveDetail.text = game.IsPhaseTwo ? "NYC signal contained — Phase Two test complete" : "Times Square is secure — Phase Zero complete";
                    break;
                case MissionPhase.Failed:
                    objectiveTitle.text = "SIGNAL LOST";
                    objectiveDetail.text = "Mission failed — press R to retry";
                    break;
            }
        }

        private void UpdatePrompt()
        {
            bool show = false;
            bool showProgress = false;
            string message = string.Empty;
            float distance = game.DistanceToBeacon;
            float radius = game.Tuning.mission.beaconRadius;

            if (game.IsPlaying && game.Mission.Phase == MissionPhase.EliminateSquad && distance < radius + 2f)
            {
                show = true;
                message = $"Beacon shielded — defeat {game.Mission.RemainingEnemies} remaining DNAlien(s)";
            }
            else if (game.IsPlaying && game.Mission.Phase == MissionPhase.AbsorbBeacon && distance < radius + 16f)
            {
                if (distance > radius)
                {
                    show = true;
                    message = $"Approach the beacon   •   {distance:0} m";
                }
                else if (game.Omnitrix.Form != AlienForm.Chromastone)
                {
                    show = true;
                    message = "Press Q / 2 to become Chromastone";
                }
                else
                {
                    show = true;
                    showProgress = true;
                    message = "Hold E to absorb the Highbreed signal";
                }
            }
            promptPanel.SetActive(show);
            promptText.text = message;
            absorptionBar.SetActive(showProgress);
            if (showProgress) absorptionFill.sizeDelta = new Vector2(380f * game.Mission.Absorption01, 12f);

            boundaryToastCooldown -= Time.deltaTime;
            if (game.IsPlaying && game.Motor.IsAtBoundary && boundaryToastCooldown <= 0f)
            {
                ShowToast(game.IsPhaseTwo ? "Compiled NYC region boundary — turn back" : "Phase Zero boundary — turn back toward Times Square", 1.8f);
                boundaryToastCooldown = 3f;
            }
        }

        private void UpdateWorldOverlay()
        {
            Camera camera = game.CameraRig.ViewCamera;
            int barIndex = 0;
            if (game.IsPlaying)
            {
                foreach (DnaAlienController enemy in game.Enemies)
                {
                    if (barIndex >= enemyBars.Count) break;
                    if (enemy == null || !enemy.IsAlive) continue;
                    float distance = Vector3.Distance(camera.transform.position, enemy.AimPosition);
                    if (distance > 48f) continue;
                    Vector3 screen = camera.WorldToScreenPoint(enemy.AimPosition + Vector3.up * 0.55f);
                    if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height)
                        continue;
                    EnemyBar bar = enemyBars[barIndex++];
                    bar.root.SetActive(true);
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local))
                        bar.rect.anchoredPosition = local + new Vector2(0f,8f);
                    bar.rect.localScale = Vector3.one * Mathf.Lerp(1f,0.72f,Mathf.Clamp01(distance/55f));
                    bar.fill.sizeDelta = new Vector2(84f * enemy.Health.Normalized, 10f);
                }
            }
            for (int i = barIndex; i < enemyBars.Count; i++) enemyBars[i].root.SetActive(false);

            bool markerVisible = game.Flow != GameFlow.Completed && game.Flow != GameFlow.Failed;
            beaconMarker.gameObject.SetActive(markerVisible);
            if (!markerVisible) return;
            Vector3 viewport = camera.WorldToViewportPoint(game.Beacon.MarkerPosition);
            bool behind = viewport.z < 0f;
            Vector2 localPoint = new Vector2((viewport.x - 0.5f) * ReferenceResolution.x, (viewport.y - 0.5f) * ReferenceResolution.y);
            bool outside = behind || viewport.x < 0.04f || viewport.x > 0.96f || viewport.y < 0.08f || viewport.y > 0.9f;
            if (outside)
            {
                if (behind) localPoint = -localPoint;
                if (localPoint.sqrMagnitude < 1f) localPoint = Vector2.down;
                float scale = Mathf.Min(690f / Mathf.Max(1f,Mathf.Abs(localPoint.x)), 340f / Mathf.Max(1f,Mathf.Abs(localPoint.y)));
                beaconMarker.anchoredPosition = localPoint * scale;
            }
            else
            {
                beaconMarker.anchoredPosition = localPoint;
            }
            Color markerColor = game.Beacon.Unlocked ? Green : new Color(1f,0.3f,0.7f);
            beaconDiamond.color = markerColor;
            beaconLabel.text = $"{(game.Beacon.Unlocked ? "ABSORB" : "BEACON")}  {game.DistanceToBeacon:0}m";
        }

        private void UpdateFeedback(float dt)
        {
            toastTimer = Mathf.Max(0f, toastTimer - dt);
            toastGroup.alpha = Mathf.Clamp01(toastTimer * 3f);
            hitTimer = Mathf.Max(0f, hitTimer - dt * 5f);
            hitMarker.alpha = hitTimer;
            damageTimer = Mathf.Max(0f, damageTimer - dt * 1.8f);
            float lowHealth = game.PlayerHealth.Normalized < 0.25f && game.IsPlaying
                ? (Mathf.Sin(Time.unscaledTime * 5f) * 0.5f + 0.5f) * 0.07f : 0f;
            damageOverlay.color = new Color(0.75f,0.015f,0.03f, damageTimer * 0.24f + lowHealth);
        }

        private void RefreshModal(bool force)
        {
            if (!force && lastFlow == game.Flow) return;
            lastFlow = game.Flow;
            readyModal.SetActive(game.Flow == GameFlow.Ready);
            pauseModal.SetActive(game.Flow == GameFlow.Paused);
            endModal.SetActive(game.Flow == GameFlow.Completed || game.Flow == GameFlow.Failed);
            if (game.Flow == GameFlow.Completed)
            {
                endTitle.text = "MISSION COMPLETE";
                endTitle.color = Green;
                endBody.text = $"HIGHBREED SIGNAL CONTAINED\n\nCompletion time   <color=#66FFAA>{FormatTime(game.Mission.ElapsedSeconds)}</color>\n" +
                               $"Best time   {FormatTime(game.BestTime)}\nDNAliens neutralized   {game.Mission.TotalEnemies} / {game.Mission.TotalEnemies}\n\n" +
                               (game.IsPhaseTwo
                                   ? "Experimental NYC data validated in play mode.\nNext gate: DEM terrain, detailed hero roofs and rooftop props."
                                   : "Next development gate: real NYC blockout, vetted character rigs,\nFasttrack and Swampfire.");
            }
            else if (game.Flow == GameFlow.Failed)
            {
                endTitle.text = "MISSION FAILED";
                endTitle.color = new Color(1f,0.3f,0.28f);
                endBody.text = "THE OMNITRIX IS TEMPORARILY OFFLINE\n\nUse Ben's mobility to create space, recharge as Ben,\nand raise Chromastone's shield before energy projectiles hit.\n\nPress R or use the button below to retry.";
            }
        }

        private void UpdateDiagnostics(float dt)
        {
            smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, Mathf.Max(0.0001f,dt), 0.06f);
            float fps = 1f / smoothedFrameTime;
            string pipeline = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "Built-in (setup required)";
            diagnosticsText.text =
                $"FPS  {fps:0}   ({smoothedFrameTime*1000f:0.0} ms)\n" +
                $"GPU  {SystemInfo.graphicsDeviceName}\n" +
                $"VRAM  {SystemInfo.graphicsMemorySize} MB\n" +
                $"Pipeline  {pipeline}\n" +
                $"{(game.IsPhaseTwo ? "NYC " + game.NycCity.RegionId : "Phase Zero blockout")}\n" +
                $"Buildings  {game.City.BuildingCount} + {game.City.DistantCount} distant\n" +
                $"City tris  {game.City.TriangleCount:N0}   Colliders  {game.City.ColliderCount}\n" +
                (game.IsPhaseTwo ? $"Tiles  {game.NycCity.LoadedTileCount} / {game.NycCity.Manifest.tiles.Length} streamed\n" : string.Empty) +
                $"Form  {game.Omnitrix.Form}   Flow  {game.Flow}";
        }

        public void ShowToast(string message, float duration = 1.8f)
        {
            toastText.text = message;
            toastTimer = Mathf.Max(0.2f, duration);
        }

        public void RegisterHit() => hitTimer = 1f;
        public void NotifyPlayerDamaged() => damageTimer = 1f;

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            GameObject eventSystem = CreateChild("EventSystem", transform);
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();
        }

        private Button CreateButton(Transform parent, string text, Vector2 position, Vector2 size, Action callback, bool primaryStyle)
        {
            Image image = Panel("Button_" + text, parent, new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), position, size,
                primaryStyle ? new Color(0.08f,0.42f,0.22f,1f) : new Color(0.09f,0.14f,0.2f,1f));
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.75f,1f,0.85f);
            colors.pressedColor = new Color(0.45f,0.8f,0.6f);
            colors.selectedColor = colors.highlightedColor;
            button.colors = colors;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            Label("Label", button.transform, text, 18, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f,0.5f), new Vector2(0.5f,0.5f), Vector2.zero, size - Vector2.one*12f, FontStyle.Bold);
            button.onClick.AddListener(() =>
            {
                game.Audio.Play("ui", 0.6f);
                callback?.Invoke();
            });
            return button;
        }

        private Text Label(
            string name, Transform parent, string content, int fontSize, Color color, TextAnchor alignment,
            Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, FontStyle style = FontStyle.Normal, bool shadow = true)
        {
            GameObject item = CreateChild(name, parent);
            SetRect(item.GetComponent<RectTransform>(), anchor, pivot, position, size);
            Text text = item.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            if (shadow)
            {
                Shadow effect = item.AddComponent<Shadow>();
                effect.effectColor = new Color(0f,0f,0f,0.8f);
                effect.effectDistance = new Vector2(1.5f,-1.5f);
            }
            return text;
        }

        private static Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            GameObject item = CreateChild(name, parent);
            SetRect(item.GetComponent<RectTransform>(), anchor, pivot, position, size);
            Image image = item.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = color.a > 0.5f;
            return image;
        }

        private static RectTransform Bar(Transform parent, string name, Vector2 topLeftPosition, Vector2 size, Color fillColor, Color backgroundColor)
        {
            if (backgroundColor.a > 0f)
                Panel(name + "_Background", parent, new Vector2(0f,1f), new Vector2(0f,1f), topLeftPosition, size, backgroundColor);
            Image fill = Panel(name + "_Fill", parent, new Vector2(0f,1f), new Vector2(0f,1f), topLeftPosition, size, fillColor);
            return fill.rectTransform;
        }

        private static RectTransform FullRect(string name, Transform parent)
        {
            GameObject item = CreateChild(name, parent);
            RectTransform rect = item.GetComponent<RectTransform>();
            Stretch(rect);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        private static void SetRect(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }

        private static GameObject CreateChild(string name, Transform parent)
        {
            GameObject item = new GameObject(name, typeof(RectTransform));
            item.transform.SetParent(parent, false);
            return item;
        }

        private static Text FindChildText(Transform root, string name)
        {
            foreach (Text text in root.GetComponentsInChildren<Text>(true))
                if (text.gameObject.name == name) return text;
            return null;
        }

        private static string FormatTime(float seconds)
        {
            if (seconds <= 0f) return "--:--.-";
            int minutes = Mathf.FloorToInt(seconds / 60f);
            float remainder = seconds - minutes * 60f;
            return $"{minutes:00}:{remainder:00.0}";
        }
    }
}
