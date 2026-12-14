using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ben10.PhaseZero.Editor
{
    /// <summary>Experimental Phase Two scene/import tools. Never replaces the Phase Zero startup scene.</summary>
    public static class PhaseTwoProjectSetup
    {
        public const string SampleScenePath = "Assets/Scenes/PhaseTwoNYC.unity";
        public const string SampleRegion = "PhaseTwo/times-square-sample";

        [MenuItem("Ben10/Phase Two (Experimental)/Open NYC Sample Scene", priority = 100)]
        public static void OpenSampleScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PhaseZeroProjectSetup.CreateOrRepair(false);
            ValidateRegion(SampleRegion);
            EnsureScene(SampleScenePath, SampleRegion);
            AddBuildScenes(SampleScenePath);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Ben10/Phase Two (Experimental)/Create Scene For Compiled Region...", priority = 101)]
        public static void CreateRegionSceneMenu()
        {
            string phaseTwoRoot = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, "PhaseTwo"));
            Directory.CreateDirectory(phaseTwoRoot);
            string selected = EditorUtility.OpenFolderPanel("Select compiled NYC region (contains manifest.json)", phaseTwoRoot, string.Empty);
            if (string.IsNullOrEmpty(selected)) return;
            string full = Path.GetFullPath(selected);
            if (!full.StartsWith(phaseTwoRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Phase Two", "Select a region inside Assets/StreamingAssets/PhaseTwo.", "OK");
                return;
            }
            string relative = Path.GetRelativePath(Path.GetFullPath(Application.streamingAssetsPath), full).Replace('\\', '/');
            ValidateRegion(relative);
            string regionName = Path.GetFileName(full);
            foreach (char invalid in Path.GetInvalidFileNameChars()) regionName = regionName.Replace(invalid, '_');
            string scenePath = $"Assets/Scenes/PhaseTwo_{regionName}.unity";
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PhaseZeroProjectSetup.CreateOrRepair(false);
            EnsureScene(scenePath, relative);
            AddBuildScenes(scenePath);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        [MenuItem("Ben10/Phase Two (Experimental)/Validate NYC Sample Payloads", priority = 120)]
        public static void ValidateSampleMenu()
        {
            PhaseTwoCityManifest manifest = ValidateRegion(SampleRegion);
            EditorUtility.DisplayDialog("Phase Two Validation",
                $"SHA-256, CRC32 and mesh limits passed.\nRegion: {manifest.region_id}\n" +
                $"Tiles: {manifest.tiles.Length}\nOfficial buildings: {manifest.statistics.compiled_buildings}\n" +
                $"Street segments: {manifest.statistics.compiled_street_segments}", "OK");
        }

        /// <summary>Batch-mode smoke gate; Unity is still required to execute this method.</summary>
        public static void ValidateSampleFromCommandLine()
        {
            try
            {
                PhaseTwoCityManifest manifest = ValidateRegion(SampleRegion);
                EnsureScene(SampleScenePath, SampleRegion);
                AddBuildScenes(SampleScenePath);
                AssetDatabase.SaveAssets();
                Debug.Log($"[PhaseTwoValidation] PASS region={manifest.region_id} tiles={manifest.tiles.Length}");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        private static PhaseTwoCityManifest ValidateRegion(string regionFolder)
        {
            PhaseTwoCityManifest manifest = PhaseTwoCityManifest.Load(regionFolder);
            string root = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, regionFolder));
            int meshes = 0;
            foreach (PhaseTwoTileData tile in manifest.tiles)
            {
                foreach (PhaseTwoFileData file in new[] { tile.files.lod0, tile.files.lod1, tile.files.collision, tile.files.hero, tile.files.surface })
                {
                    if (file == null) continue;
                    byte[] payload = File.ReadAllBytes(PhaseTwoCityManifest.ResolvePayloadPath(root, file.path));
                    if (payload.Length != file.bytes) throw new InvalidDataException($"Length mismatch: {file.path}");
                    Mesh mesh = PhaseTwoMeshIO.Read(payload, file.sha256, tile.id + "_Validation", out _);
                    UnityEngine.Object.DestroyImmediate(mesh);
                    meshes++;
                }
            }
            Debug.Log($"[PhaseTwoValidation] {manifest.region_id}: {meshes} binary meshes verified.");
            return manifest;
        }

        private static void EnsureScene(string scenePath, string regionFolder)
        {
            EnsureFolder("Assets/Scenes");
            if (!File.Exists(scenePath))
            {
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameObject bootstrap = new GameObject("PhaseTwoNYCBootstrap_EXPERIMENTAL");
                PhaseTwoBootstrap component = bootstrap.AddComponent<PhaseTwoBootstrap>();
                component.world = new PhaseTwoWorldOptions { regionFolder = regionFolder };
                EditorSceneManager.SaveScene(scene, scenePath);
            }
            else
            {
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                PhaseTwoBootstrap bootstrap = UnityEngine.Object.FindFirstObjectByType<PhaseTwoBootstrap>();
                if (bootstrap == null) throw new InvalidOperationException($"Missing PhaseTwoBootstrap in {scenePath}");
                bootstrap.world.regionFolder = regionFolder;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static void AddBuildScenes(string phaseTwoScene)
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(PhaseZeroProjectSetup.ScenePath, true),
            };
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            {
                if (!string.Equals(existing.path, PhaseZeroProjectSetup.ScenePath, StringComparison.Ordinal) &&
                    !string.Equals(existing.path, phaseTwoScene, StringComparison.Ordinal) && File.Exists(existing.path))
                    scenes.Add(existing);
            }
            if (!string.Equals(phaseTwoScene, PhaseZeroProjectSetup.ScenePath, StringComparison.Ordinal))
                scenes.Add(new EditorBuildSettingsScene(phaseTwoScene, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
