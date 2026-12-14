using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Ben10.PhaseZero.Editor
{
    /// <summary>Idempotent, version-aware setup for a fresh clone or a low-disk CI machine.</summary>
    [InitializeOnLoad]
    public static class PhaseZeroProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/PhaseZero.unity";
        private const string GeneratedRoot = "Assets/Generated/PhaseZero";
        private const string TemplateRoot = GeneratedRoot + "/Templates";
        private const string PipelinePath = GeneratedRoot + "/PhaseZeroURP.asset";
        private const string RendererPath = GeneratedRoot + "/PhaseZeroUniversalRenderer.asset";
        private const string RegistryPath = "Assets/Resources/PhaseZero/PhaseZeroShaderRegistry.asset";

        static PhaseZeroProjectSetup()
        {
            EditorApplication.delayCall += AutoSetupFreshClone;
        }

        private static void AutoSetupFreshClone()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            CreateOrRepair(false);
            if (SessionState.GetBool("Ben10.PhaseZero.AutoOpened", false))
                return;
            Scene active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && File.Exists(ScenePath))
            {
                SessionState.SetBool("Ben10.PhaseZero.AutoOpened", true);
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        [MenuItem("Ben10/Phase Zero/Create or Repair Project", priority = 0)]
        public static void CreateOrRepairMenu()
        {
            CreateOrRepair(true);
        }

        /// <summary>Non-interactive -executeMethod entry point; pair with -quit or -runTests.</summary>
        public static void CreateOrRepairBatch()
        {
            CreateOrRepair(false);
        }

        [MenuItem("Ben10/Phase Zero/Open Playable Scene", priority = 1)]
        public static void OpenPlayableScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            CreateOrRepair(false);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        public static void CreateOrRepair(bool showDialog)
        {
            EnsureFolder("Assets/Generated");
            EnsureFolder(GeneratedRoot);
            EnsureFolder(TemplateRoot);
            EnsureFolder("Assets/Scenes");
            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Resources/PhaseZero");

            UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.name = "PhaseZeroUniversalRenderer";
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }
            // CreateInstance leaves UniversalRendererData.shaders null by design.
            // URP's own asset factory runs this same reloader after CreateInstance.
            ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);

            UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.name = "PhaseZeroURP";
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            pipeline.supportsHDR = true;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.msaaSampleCount = 2;
            pipeline.renderScale = 1f;
            pipeline.shadowDistance = 85f;
            pipeline.shadowCascadeCount = 2;
            pipeline.mainLightShadowmapResolution = 2048;
            SerializedObject serializedPipeline = new SerializedObject(pipeline);
            SetBool(serializedPipeline, "m_MainLightShadowsSupported", true);
            SetBool(serializedPipeline, "m_SoftShadowsSupported", true);
            SetBool(serializedPipeline, "m_AdditionalLightShadowsSupported", false);
            SerializedProperty cascadeSplit = serializedPipeline.FindProperty("m_Cascade2Split");
            if (cascadeSplit != null) cascadeSplit.floatValue = 0.35f;
            serializedPipeline.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            EditorUtility.SetDirty(renderer);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int previousQuality = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(previousQuality, false);

            ConfigurePlayerSettings();
            CreateShaderRegistry();
            EnsureScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (showDialog)
                EditorUtility.DisplayDialog("Phase Zero", "URP, shader registry, scene and Mono build settings are ready.", "OK");
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "Phase Zero Fan Project";
            PlayerSettings.productName = "Ben 10 - Times Square Signal";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Standalone, ManagedStrippingLevel.Low);
            PlayerSettings.SetApiCompatibilityLevel(UnityEditor.Build.NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);
        }

        private static void CreateShaderRegistry()
        {
            Material opaque = CreateMaterial(TemplateRoot + "/LitOpaque.mat", "Universal Render Pipeline/Lit", material =>
            {
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_Smoothness", 0.5f);
                material.DisableKeyword("_EMISSION");
            });
            Material emissive = CreateMaterial(TemplateRoot + "/LitEmissive.mat", "Universal Render Pipeline/Lit", material =>
            {
                material.SetColor("_BaseColor", Color.white);
                material.SetColor("_EmissionColor", Color.white);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            });
            Material energy = CreateMaterial(TemplateRoot + "/EnergyAdditive.mat", "Ben10/PhaseZero/EnergyAdditive", null);
            Material shield = CreateMaterial(TemplateRoot + "/CrystalShield.mat", "Ben10/PhaseZero/CrystalShield", null);
            Material skybox = CreateMaterial(TemplateRoot + "/SunsetSkybox.mat", "Skybox/Procedural", null);

            PhaseZeroShaderRegistry registry = AssetDatabase.LoadAssetAtPath<PhaseZeroShaderRegistry>(RegistryPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<PhaseZeroShaderRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryPath);
            }
            registry.litOpaque = opaque;
            registry.litEmissive = emissive;
            registry.energyAdditive = energy;
            registry.shield = shield;
            registry.skybox = skybox;
            registry.uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EditorUtility.SetDirty(registry);
        }

        private static Material CreateMaterial(string path, string shaderName, Action<Material> configure)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException($"Required shader not found: {shaderName}");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            configure?.Invoke(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                Scene current = SceneManager.GetActiveScene();
                if (current.isDirty && !Application.isBatchMode)
                    throw new InvalidOperationException("Save the open scene before generating PhaseZero.unity.");
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameObject bootstrap = new GameObject("PhaseZeroBootstrap");
                bootstrap.AddComponent<PhaseZeroBootstrap>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }

            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            // Repairing Phase Zero must not remove an experimental Phase Two or user scene.
            scenes.AddRange(EditorBuildSettings.scenes.Where(scene =>
                !string.Equals(scene.path, ScenePath, StringComparison.Ordinal) && File.Exists(scene.path)));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
                string leaf = Path.GetFileName(path);
                if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                    EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }

        private static void SetBool(SerializedObject target, string propertyName, bool value)
        {
            SerializedProperty property = target.FindProperty(propertyName);
            if (property != null) property.boolValue = value;
        }
    }
}
