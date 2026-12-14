using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Ben10.PhaseZero.Editor
{
    /// <summary>Transactional Unity importer for plans approved by tools/phase3/prepare_characters.py.</summary>
    public static class PhaseThreeCharacterImporter
    {
        private const string GeneratedRoot = "Assets/Generated/Characters";
        private const string FinalRoot = GeneratedRoot + "/RuntimePack";
        private const string CatalogAssetPath = FinalRoot + "/Resources/PhaseThree/CharacterCatalog.asset";
        private const string DefaultPlanPath = "RawAssets/Characters/import_plan.json";
        private const string PreferencesPath = GeneratedRoot + "/character_import_preferences.json";
        private static readonly string[] AllCharacterIds = { "ben", "chromastone", "dnalien" };

        [Serializable] private sealed class PlanBone { public string human; public string bone; }
        [Serializable] private sealed class PlanTexture { public string path; public string sha256; public int bytes; }
        [Serializable]
        private sealed class PlanRig
        {
            public string id, file, sha256, skeleton_hash;
            public float target_height_m;
            public int triangles, bones, max_triangles, max_bones, max_materials, max_skinned_meshes;
            public int texture_bytes, packed_texture_count;
            public PlanBone[] bone_map;
            public PlanTexture[] textures;
        }
        [Serializable]
        private sealed class PlanClip
        {
            public string role, file, sha256, avatar_rig, take, asset_name;
            public float first_frame, last_frame, fps, release_time;
            public bool loop;
        }
        [Serializable] private sealed class PlanAnimationSet { public string id, avatar_rig; public PlanClip[] clips; }
        [Serializable]
        private sealed class PlanSocket
        {
            public string bone, explicit_name;
            public float[] position, euler;
        }
        [Serializable]
        private sealed class PlanMaterial
        {
            public string match, alpha_mode;
            public float cutoff, metallic, smoothness, emission_strength;
            public bool double_sided;
        }
        [Serializable]
        private sealed class PlanCharacter
        {
            public string id, rig_id, animation_set_id, source_sha256;
            public float target_height_m;
            public bool procedural_omnitrix;
            public int max_texture_dimension;
            public PlanSocket muzzle, chest, omnitrix;
            public PlanMaterial[] materials;
            public string[] explicit_sockets;
        }
        [Serializable]
        private sealed class PlanPolicy
        {
            public float walk_reference_speed = 2f, run_reference_speed = 6.5f;
            public float locomotion_fade_seconds = 0.14f, action_fade_seconds = 0.08f;
        }
        [Serializable]
        private sealed class CharacterPlan
        {
            public int schema;
            public string pack_id, manifest_sha256, plan_sha256;
            public long source_bytes;
            public PlanRig[] rigs;
            public PlanAnimationSet[] animation_sets;
            public PlanCharacter[] characters;
            public PlanPolicy clip_policy;
        }

        private sealed class RigImport
        {
            public PlanRig plan;
            public string assetPath;
            public GameObject model;
            public Avatar avatar;
        }
        private sealed class ClipImport { public PlanClip plan; public AnimationClip clip; }
        private sealed class AnimationGroup
        {
            public string file, avatarRig, sha256;
            public readonly List<PlanClip> clips = new List<PlanClip>();
        }
        [Flags] private enum TextureUsage { None = 0, Color = 1, Linear = 2, Normal = 4 }
        private sealed class PythonLauncher
        {
            public string executable;
            public string prefix;
        }
        [Serializable] private sealed class ImportPreferences
        {
            public int schema = 1;
            public string[] disabledIds = Array.Empty<string>();
        }

        [MenuItem("Ben10/Characters (Phase Three)/Import Approved Character Pack...", priority = 160)]
        public static void ImportMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode before importing character assets.", "OK");
                return;
            }
            string directory = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "RawAssets/Characters"));
            Directory.CreateDirectory(directory);
            string path = EditorUtility.OpenFilePanel("Select validated import_plan.json", directory, "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                PhaseZeroProjectSetup.CreateOrRepair(false);
                CharacterCatalog catalog = ImportPack(path, true);
                EditorUtility.DisplayDialog("Phase Three Characters",
                    catalog == null || catalog.entries.Length == 0
                        ? "No external character is active. Procedural fallback remains enabled."
                        : $"Imported {catalog.entries.Length} Humanoid character(s) from {catalog.packId}.\nOpen the Character Animation Lab for visual/socket validation.", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Character Pack Rejected", exception.Message, "OK");
            }
        }

        [MenuItem("Ben10/Characters (Phase Three)/Validate Current Character Catalog", priority = 161)]
        public static void ValidateCatalogMenu()
        {
            try
            {
                EnsureCleanImportState();
                CharacterCatalog catalog = ValidateCatalog();
                EditorUtility.DisplayDialog("Phase Three Validation", catalog == null
                    ? "No imported catalog is present; all three procedural fallbacks are valid."
                    : $"PASS: {catalog.entries.Length} approved Humanoid prefabs, muscle clips, avatars and credits.\nPack: {catalog.packId}", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Catalog Validation Failed", exception.Message, "OK");
            }
        }

        [MenuItem("Ben10/Characters (Phase Three)/Remove Imported Pack (Use Procedural)", priority = 163)]
        public static void RemoveImportedPack()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode before removing generated character assets.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Remove Imported Characters",
                "Delete only generated Unity character assets? RawAssets and your approved manifest are preserved. Automatic builds will keep procedural fallbacks until a manual import.", "Remove", "Cancel")) return;
            SaveDisabledPreferences(AllCharacterIds);
            if (AssetDatabase.IsValidFolder(FinalRoot)) DeleteAssetOrThrow(FinalRoot);
            string generatedSystem = ToSystemPath(GeneratedRoot);
            if (Directory.Exists(generatedSystem))
                foreach (string directory in Directory.GetDirectories(generatedSystem))
                {
                    string name = Path.GetFileName(directory);
                    if (name.StartsWith("_staging_", StringComparison.Ordinal) || name.StartsWith("_backup_", StringComparison.Ordinal))
                        DeleteAssetOrThrow(GeneratedRoot + "/" + name);
                }
            AssetDatabase.SaveAssets();
            TryCleanupRetainedPacks();
        }

        [MenuItem("Ben10/Characters (Phase Three)/Use Procedural for Ben Only", priority = 164)]
        public static void DisableBenMenu() => DisableCharacterWithConfirmation("ben");
        [MenuItem("Ben10/Characters (Phase Three)/Use Procedural for Chromastone Only", priority = 165)]
        public static void DisableChromastoneMenu() => DisableCharacterWithConfirmation("chromastone");
        [MenuItem("Ben10/Characters (Phase Three)/Use Procedural for DNAlien Only", priority = 166)]
        public static void DisableDnaAlienMenu() => DisableCharacterWithConfirmation("dnalien");

        private static void DisableCharacterWithConfirmation(string id)
        {
            CharacterCatalog catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogAssetPath);
            if (catalog == null || catalog.Find(id) == null)
            {
                EditorUtility.DisplayDialog("Phase Three Characters", $"{id} is already using the procedural fallback.", "OK");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode before changing the generated CharacterCatalog.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Use Procedural Fallback",
                $"Remove only {id} from the active catalog? Other imported characters and RawAssets stay untouched.\n" +
                "A future manual import containing this ID re-enables it; automatic build preparation preserves this choice.", "Use Procedural", "Cancel")) return;
            ValidateCatalog();
            string[] disabled = (catalog.disabledIds ?? Array.Empty<string>()).Concat(new[] { id })
                .Distinct().OrderBy(value => value, StringComparer.Ordinal).ToArray();
            SaveDisabledPreferences(disabled);
            if (catalog.entries.Length == 1)
            {
                DeleteAssetOrThrow(FinalRoot);
            }
            else
            {
                Undo.RecordObject(catalog, "Use Procedural " + id);
                catalog.entries = catalog.entries.Where(entry => entry.id != id).ToArray();
                catalog.disabledIds = disabled;
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
                ValidateCatalog();
            }
            TryCleanupRetainedPacks();
        }

        public static void ImportFromCommandLine()
        {
            int exitCode = 0;
            try
            {
                PhaseZeroProjectSetup.CreateOrRepair(false);
                string plan = GetArgument("-ben10CharacterPlan") ?? DefaultPlanPath;
                ImportPack(Path.GetFullPath(plan), true);
            }
            catch (Exception exception)
            {
                exitCode = 1;
                Debug.LogException(exception);
            }
            if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        /// <summary>Called by the Windows build; no local plan means intentional procedural fallback.</summary>
        public static void PrepareForBuild()
        {
            EnsureCleanImportState();
            string fullPlan = Path.GetFullPath(DefaultPlanPath);
            if (File.Exists(fullPlan))
            {
                CharacterPlan plan = ReadPlan(fullPlan);
                CharacterCatalog existing = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogAssetPath);
                if (existing == null && AssetDatabase.IsValidFolder(FinalRoot))
                    throw new InvalidDataException("Generated RuntimePack exists without a catalog; inspect/remove it before building");
                var disabled = new HashSet<string>(existing != null && existing.disabledIds != null
                    ? existing.disabledIds : ReadDisabledPreferences(), StringComparer.Ordinal);
                bool anyEnabled = plan.characters.Any(character => !disabled.Contains(character.id));
                bool missingApprovedEntry = existing != null && plan.characters.Any(character =>
                    !disabled.Contains(character.id) && existing.Find(character.id) == null);
                bool hasDisabledEntry = existing != null && existing.entries != null && existing.entries.Any(entry =>
                    entry != null && disabled.Contains(entry.id));
                bool needsImport = plan.characters.Length > 0 && (existing == null
                    ? anyEnabled
                    : existing.planSha256 != plan.plan_sha256 || missingApprovedEntry || hasDisabledEntry);
                if (needsImport) ImportPack(fullPlan, true, false);
                else ValidateCatalog();
                return;
            }
            ValidateCatalog();
        }

        public static void CopyCreditsToBuild(string buildDirectory)
        {
            string destination = Path.Combine(buildDirectory, "CHARACTER_ATTRIBUTION.txt");
            CharacterCatalog catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogAssetPath);
            if (catalog == null || catalog.entries == null || catalog.entries.Length == 0 || catalog.credits == null)
            {
                if (File.Exists(destination)) File.Delete(destination);
                return;
            }
            File.WriteAllText(destination, catalog.credits.text, new UTF8Encoding(false));
        }

        private static CharacterCatalog ImportPack(string planPath, bool rebuildCatalog, bool manual = true)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play Mode before modifying generated character assets");
            CharacterPlan plan = ReadPlan(planPath);
            if (!rebuildCatalog) return ValidateCatalog();
            EnsureFolder(GeneratedRoot);
            EnsureCleanImportState();
            CharacterCatalog previousCatalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogAssetPath);
            if (previousCatalog != null) ValidateCatalog();
            else if (AssetDatabase.IsValidFolder(FinalRoot))
                throw new InvalidDataException("Generated RuntimePack exists without a valid catalog; use Remove Imported Pack after inspecting it.");
            int authoredCharacterCount = plan.characters.Length;
            var disabled = new HashSet<string>(previousCatalog != null && previousCatalog.disabledIds != null
                ? previousCatalog.disabledIds : ReadDisabledPreferences(), StringComparer.Ordinal);
            if (manual) disabled.ExceptWith(plan.characters.Select(character => character.id));
            else FilterPlanToEnabledCharacters(plan, disabled);
            if (authoredCharacterCount == 0)
            {
                Debug.Log("[PhaseThree] Empty approved plan: no entries changed; existing/procedural characters remain active.");
                return ValidateCatalog();
            }
            if (plan.characters.Length == 0 && previousCatalog == null)
                return ValidateCatalog(); // Every approved ID was explicitly opted out locally.
            if (plan.characters.Length == 0 && previousCatalog.entries.All(entry => entry == null || disabled.Contains(entry.id)))
            {
                SaveDisabledPreferences(disabled);
                DeleteAssetOrThrow(FinalRoot);
                AssetDatabase.SaveAssets();
                TryCleanupRetainedPacks();
                return null;
            }

            string sourceRoot = Path.GetFullPath(Path.GetDirectoryName(planPath) ?? throw new InvalidOperationException("Plan folder is missing"));
            string staging = GeneratedRoot + "/_staging_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            string backup = GeneratedRoot + "/_backup_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            EnsureFolder(staging);
            var report = new List<string>();
            var textureUsages = new Dictionary<Texture, TextureUsage>();
            var configuredTextures = new HashSet<Texture>();
            try
            {
                var rigs = new Dictionary<string, RigImport>();
                var rigByFile = new Dictionary<string, RigImport>(StringComparer.Ordinal);
                foreach (PlanRig rig in plan.rigs.OrderBy(r => r.id, StringComparer.Ordinal))
                {
                    if (rigByFile.TryGetValue(rig.file, out RigImport shared))
                    {
                        if (!SameSharedRigContract(shared.plan, rig))
                            throw new InvalidDataException($"Shared rig file has conflicting hash, skeleton, bone-map or texture contracts: {rig.file}");
                        rigs.Add(rig.id, new RigImport
                        {
                            plan = rig, assetPath = shared.assetPath, model = shared.model, avatar = shared.avatar,
                        });
                        continue;
                    }
                    RigImport imported = ImportRig(rig, sourceRoot, staging);
                    rigs.Add(rig.id, imported);
                    rigByFile.Add(rig.file, imported);
                }

                Dictionary<string, ClipImport> clips = ImportAnimations(plan, rigs, sourceRoot, staging);
                var sets = new Dictionary<string, CharacterAnimationSet>();
                foreach (PlanAnimationSet set in plan.animation_sets.OrderBy(s => s.id, StringComparer.Ordinal))
                {
                    var asset = ScriptableObject.CreateInstance<CharacterAnimationSet>();
                    asset.name = set.id;
                    asset.setId = set.id;
                    asset.walkReferenceSpeed = plan.clip_policy.walk_reference_speed;
                    asset.runReferenceSpeed = plan.clip_policy.run_reference_speed;
                    asset.locomotionFadeSeconds = plan.clip_policy.locomotion_fade_seconds;
                    asset.actionFadeSeconds = plan.clip_policy.action_fade_seconds;
                    asset.clips = set.clips.OrderBy(c => c.role, StringComparer.Ordinal).Select(clip =>
                    {
                        string key = set.id + "/" + clip.asset_name;
                        if (!clips.TryGetValue(key, out ClipImport imported))
                            throw new InvalidDataException($"Internal clip import missing: {key}");
                        return new CharacterClipEntry
                        {
                            role = clip.role, clip = imported.clip, loop = clip.loop, releaseTime = clip.release_time,
                        };
                    }).ToArray();
                    string path = staging + "/AnimationSets/" + SafeName(set.id) + ".asset";
                    EnsureParentAssetFolder(path);
                    AssetDatabase.CreateAsset(asset, path);
                    sets.Add(set.id, asset);
                }

                string creditsSource = Path.Combine(sourceRoot, "ATTRIBUTION.txt");
                if (!File.Exists(creditsSource)) throw new FileNotFoundException("ATTRIBUTION.txt beside import_plan.json is required", creditsSource);
                var includedPlans = new HashSet<string>(previousCatalog?.includedPlanHashes ?? Array.Empty<string>(), StringComparer.Ordinal);
                string newCredits = File.ReadAllText(creditsSource);
                string combinedCredits = previousCatalog != null && previousCatalog.credits != null ? previousCatalog.credits.text.TrimEnd() : string.Empty;
                if (includedPlans.Add(plan.plan_sha256))
                    combinedCredits = string.IsNullOrEmpty(combinedCredits) ? newCredits :
                        combinedCredits + "\n\n--- Retained notices for approved pack " + plan.pack_id + " (" + plan.plan_sha256.Substring(0, 12) + ") ---\n" + newCredits;
                if (combinedCredits.Length > 1024 * 1024) throw new InvalidDataException("Combined character attribution exceeds 1 MiB");
                string creditsPath = staging + "/Catalog/PhaseThree/CharacterCredits.txt";
                EnsureParentAssetFolder(creditsPath);
                File.WriteAllText(ToSystemPath(creditsPath), combinedCredits.TrimEnd() + "\n", new UTF8Encoding(false));
                AssetDatabase.ImportAsset(creditsPath, ImportAssetOptions.ForceSynchronousImport);
                TextAsset credits = AssetDatabase.LoadAssetAtPath<TextAsset>(creditsPath);

                var catalog = ScriptableObject.CreateInstance<CharacterCatalog>();
                catalog.name = "CharacterCatalog";
                catalog.schema = 1;
                catalog.packId = plan.pack_id;
                catalog.planSha256 = plan.plan_sha256;
                catalog.credits = credits;
                catalog.includedPlanHashes = includedPlans.OrderBy(hash => hash, StringComparer.Ordinal).ToArray();
                catalog.disabledIds = disabled.OrderBy(id => id, StringComparer.Ordinal).ToArray();
                var replacedIds = new HashSet<string>(plan.characters.Select(character => character.id), StringComparer.Ordinal);
                var mergedEntries = previousCatalog != null && previousCatalog.entries != null
                    ? previousCatalog.entries.Where(entry => entry != null && !replacedIds.Contains(entry.id) && !disabled.Contains(entry.id)).ToList()
                    : new List<CharacterCatalogEntry>();
                mergedEntries.AddRange(plan.characters.OrderBy(c => c.id, StringComparer.Ordinal).Select(character =>
                {
                    if (!rigs.TryGetValue(character.rig_id, out RigImport rig))
                        throw new InvalidDataException($"{character.id}: missing rig {character.rig_id}");
                    if (!sets.TryGetValue(character.animation_set_id, out CharacterAnimationSet animationSet))
                        throw new InvalidDataException($"{character.id}: missing animation set {character.animation_set_id}");
                    RetargetedCharacterVisual prefab = BuildCharacterPrefab(character, rig, animationSet, staging, report,
                        plan.characters.Min(item => item.max_texture_dimension), textureUsages, configuredTextures);
                    return new CharacterCatalogEntry { id = character.id, prefab = prefab, sourceSha256 = character.source_sha256 };
                }));
                catalog.entries = mergedEntries.OrderBy(entry => entry.id, StringComparer.Ordinal).ToArray();
                string stagingCatalog = staging + "/Catalog/PhaseThree/CharacterCatalog.asset";
                EnsureParentAssetFolder(stagingCatalog);
                AssetDatabase.CreateAsset(catalog, stagingCatalog);
                AssetDatabase.SaveAssets();
                ValidateCatalogAt(stagingCatalog);

                // Write the report before commit; post-commit I/O must not turn a valid promotion into a false failure.
                string reportPath = staging + "/import_report.json";
                string disabledJson = string.Join(", ", catalog.disabledIds.Select(QuoteJson));
                File.WriteAllLines(ToSystemPath(reportPath), new[]
                {
                    "{",
                    $"  \"status\": \"PASS\",",
                    $"  \"pack_id\": {QuoteJson(plan.pack_id)},",
                    $"  \"plan_sha256\": {QuoteJson(plan.plan_sha256)},",
                    $"  \"source_bytes\": {plan.source_bytes},",
                    $"  \"catalog_entries_at_import\": {catalog.entries.Length},",
                    "  \"disabled_ids\": [" + disabledJson + "],",
                    $"  \"unity_version\": {QuoteJson(Application.unityVersion)},",
                    $"  \"imported_utc\": {QuoteJson(DateTime.UtcNow.ToString("O"))},",
                    "  \"upgraded_characters\": [",
                    "    " + string.Join(",\n    ", report.Select(line => QuoteJson(line))),
                    "  ]",
                    "}",
                });
                AssetDatabase.ImportAsset(reportPath, ImportAssetOptions.ForceSynchronousImport);

                bool hadPrevious = AssetDatabase.IsValidFolder(FinalRoot);
                bool movedPrevious = false, archivedResources = false, promoted = false, exposedResources = false;
                CharacterCatalog result;
                try
                {
                    if (hadPrevious)
                    {
                        MoveAssetOrThrow(FinalRoot, backup);
                        movedPrevious = true;
                        if (AssetDatabase.IsValidFolder(backup + "/Resources"))
                        {
                            MoveAssetOrThrow(backup + "/Resources", backup + "/ArchivedResources");
                            archivedResources = true;
                        }
                    }
                    MoveAssetOrThrow(staging, FinalRoot);
                    promoted = true;
                    // Staging deliberately uses Catalog/, so two Resources catalogs never coexist.
                    MoveAssetOrThrow(FinalRoot + "/Catalog", FinalRoot + "/Resources");
                    exposedResources = true;
                    AssetDatabase.SaveAssets();
                    result = ValidateCatalog();
                }
                catch
                {
                    if (exposedResources && AssetDatabase.IsValidFolder(FinalRoot + "/Resources"))
                        MoveAssetOrThrow(FinalRoot + "/Resources", FinalRoot + "/Catalog");
                    if (promoted && AssetDatabase.IsValidFolder(FinalRoot) && !AssetDatabase.IsValidFolder(staging))
                        MoveAssetOrThrow(FinalRoot, staging);
                    if (movedPrevious && AssetDatabase.IsValidFolder(backup))
                    {
                        if (archivedResources && AssetDatabase.IsValidFolder(backup + "/ArchivedResources"))
                            MoveAssetOrThrow(backup + "/ArchivedResources", backup + "/Resources");
                        MoveAssetOrThrow(backup, FinalRoot);
                    }
                    AssetDatabase.SaveAssets();
                    throw;
                }
                try
                {
                    if (hadPrevious)
                    {
                        if (archivedResources) AssetDatabase.DeleteAsset(backup + "/ArchivedResources");
                        EnsureFolder(GeneratedRoot + "/Retained");
                        MoveAssetOrThrow(backup, GeneratedRoot + "/Retained/" + SafeName(previousCatalog.packId) + "_" +
                            Guid.NewGuid().ToString("N").Substring(0, 8));
                    }
                    CleanupRetainedPacks();
                }
                catch (Exception cleanupException)
                {
                    Debug.LogWarning("[PhaseThree] Catalog committed; unused retained assets need manual cleanup. " + cleanupException.Message);
                }
                try { SaveDisabledPreferences(result.disabledIds); }
                catch (Exception preferenceException) { Debug.LogWarning("[PhaseThree] Catalog saved; could not update local opt-out preferences. " + preferenceException.Message); }
                Debug.Log($"[PhaseThree] Upgraded {plan.characters.Length} character(s); active Humanoid catalog has {result.entries.Length} entrie(s).");
                return result;
            }
            catch
            {
                if (AssetDatabase.IsValidFolder(staging)) AssetDatabase.DeleteAsset(staging);
                throw;
            }
        }

        private static bool SameSharedRigContract(PlanRig a, PlanRig b)
        {
            if (a.sha256 != b.sha256 || a.skeleton_hash != b.skeleton_hash || a.packed_texture_count != b.packed_texture_count)
                return false;
            string Bones(PlanRig rig) => string.Join(";", (rig.bone_map ?? Array.Empty<PlanBone>())
                .OrderBy(item => item.human, StringComparer.Ordinal).Select(item => item.human + "=" + item.bone));
            string Textures(PlanRig rig) => string.Join(";", (rig.textures ?? Array.Empty<PlanTexture>())
                .OrderBy(item => item.path, StringComparer.Ordinal).Select(item => item.path + "=" + item.sha256));
            return Bones(a) == Bones(b) && Textures(a) == Textures(b);
        }

        private static void EnsureCleanImportState()
        {
            string generatedSystem = ToSystemPath(GeneratedRoot);
            if (Directory.Exists(generatedSystem))
                foreach (string directory in Directory.GetDirectories(generatedSystem))
                {
                    string name = Path.GetFileName(directory);
                    if (name.StartsWith("_staging_", StringComparison.Ordinal) || name.StartsWith("_backup_", StringComparison.Ordinal))
                        throw new InvalidDataException($"Unfinished character import/cleanup found at {name}; inspect it, then use Remove Imported Pack to recover");
                }
            string duplicate = AssetDatabase.FindAssets("t:CharacterCatalog")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(path => path != CatalogAssetPath);
            if (!string.IsNullOrEmpty(duplicate))
                throw new InvalidDataException("Unexpected second CharacterCatalog can make Resources.Load ambiguous: " + duplicate);
        }

        private static void FilterPlanToEnabledCharacters(CharacterPlan plan, HashSet<string> disabled)
        {
            plan.characters = plan.characters.Where(character => !disabled.Contains(character.id)).ToArray();
            var setIds = new HashSet<string>(plan.characters.Select(character => character.animation_set_id), StringComparer.Ordinal);
            plan.animation_sets = plan.animation_sets.Where(set => setIds.Contains(set.id)).ToArray();
            var rigIds = new HashSet<string>(plan.characters.Select(character => character.rig_id), StringComparer.Ordinal);
            foreach (PlanAnimationSet set in plan.animation_sets)
            {
                rigIds.Add(set.avatar_rig);
                foreach (PlanClip clip in set.clips) rigIds.Add(clip.avatar_rig);
            }
            plan.rigs = plan.rigs.Where(rig => rigIds.Contains(rig.id)).ToArray();
        }

        private static string[] ReadDisabledPreferences()
        {
            string path = ToSystemPath(PreferencesPath);
            if (!File.Exists(path)) return Array.Empty<string>();
            if (new FileInfo(path).Length > 16384) throw new InvalidDataException("Character import preferences are too large");
            ImportPreferences preferences;
            try { preferences = JsonUtility.FromJson<ImportPreferences>(File.ReadAllText(path)); }
            catch (Exception exception) { throw new InvalidDataException("Character import preferences are malformed", exception); }
            if (preferences == null || preferences.schema != 1 || preferences.disabledIds == null)
                throw new InvalidDataException("Character import preferences have an unsupported schema");
            return NormalizeDisabledIds(preferences.disabledIds);
        }

        private static void SaveDisabledPreferences(IEnumerable<string> ids)
        {
            var preferences = new ImportPreferences { disabledIds = NormalizeDisabledIds(ids) };
            EnsureFolder(GeneratedRoot);
            string path = ToSystemPath(PreferencesPath);
            string temporary = path + ".tmp";
            string backup = path + ".bak";
            try
            {
                byte[] payload = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(preferences, true) + "\n");
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush(true); // Persist the complete replacement before the atomic same-volume rename.
                }
                if (File.Exists(path))
                {
                    TryDeletePreferenceFile(backup);
                    File.Replace(temporary, path, backup);
                }
                else File.Move(temporary, path);
            }
            finally
            {
                // Once Replace/Move succeeds, stale cleanup must not report the committed preference write as failed.
                TryDeletePreferenceFile(temporary);
                TryDeletePreferenceFile(backup);
            }
            AssetDatabase.ImportAsset(PreferencesPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static void TryDeletePreferenceFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception exception) { Debug.LogWarning("[PhaseThree] Could not remove temporary preference file: " + exception.Message); }
        }

        private static string[] NormalizeDisabledIds(IEnumerable<string> ids)
        {
            if (ids == null) throw new InvalidDataException("Disabled character list is null");
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
                if (!AllCharacterIds.Contains(id, StringComparer.Ordinal) || !result.Add(id))
                    throw new InvalidDataException("Invalid/duplicate locally disabled character ID: " + id);
            return result.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        private static void TryCleanupRetainedPacks()
        {
            try { CleanupRetainedPacks(); }
            catch (Exception exception) { Debug.LogWarning("[PhaseThree] Unused generated character assets need manual cleanup. " + exception.Message); }
        }

        private static CharacterPlan ReadPlan(string planPath)
        {
            if (!File.Exists(planPath)) throw new FileNotFoundException("Run prepare_characters.py first; import_plan.json was not found", planPath);
            if (new FileInfo(planPath).Length > 8 * 1024 * 1024) throw new InvalidDataException("Character plan exceeds 8 MiB");
            VerifyApprovedPack(planPath);
            CharacterPlan plan = JsonUtility.FromJson<CharacterPlan>(File.ReadAllText(planPath));
            if (plan == null || plan.schema != 1 || string.IsNullOrEmpty(plan.pack_id) || SafeName(plan.pack_id) != plan.pack_id ||
                !IsSha256(plan.plan_sha256) || plan.rigs == null || plan.animation_sets == null || plan.characters == null || plan.clip_policy == null)
                throw new InvalidDataException("Malformed or unsupported Phase Three import plan");
            if (plan.characters.Length > 3 || plan.characters.Select(c => c.id).Distinct().Count() != plan.characters.Length)
                throw new InvalidDataException("Character plan has invalid/duplicate entries");
            return plan;
        }

        /// <summary>
        /// A JSON file is not proof of licence review. Re-run the checked-in fail-closed validator against
        /// the sibling manifest, sources and audits, then require byte-identical canonical plan/credits.
        /// </summary>
        private static void VerifyApprovedPack(string planPath)
        {
            string repository = Directory.GetCurrentDirectory();
            string script = Path.Combine(repository, "tools/phase3/prepare_characters.py");
            string folder = Path.GetDirectoryName(planPath) ?? throw new InvalidDataException("Plan folder is missing");
            string manifest = Path.Combine(folder, "character_pack.json");
            string credits = Path.Combine(folder, "ATTRIBUTION.txt");
            if (!File.Exists(script) || !File.Exists(manifest) || !File.Exists(credits))
                throw new InvalidDataException("Pack must keep character_pack.json and ATTRIBUTION.txt beside import_plan.json inside the repository tooling layout");
            string temporary = Path.Combine(Path.GetTempPath(), "Ben10Phase3_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                string verifiedPlan = Path.Combine(temporary, "import_plan.json");
                string verifiedCredits = Path.Combine(temporary, "ATTRIBUTION.txt");
                string arguments = string.Join(" ", new[]
                {
                    "{PREFIX}", QuoteProcessArgument(script), "--manifest", QuoteProcessArgument(manifest),
                    "--output", QuoteProcessArgument(verifiedPlan), "--credits", QuoteProcessArgument(verifiedCredits),
                });
                var launchers = new List<PythonLauncher>();
                string configured = Environment.GetEnvironmentVariable("BEN10_PYTHON");
                if (!string.IsNullOrWhiteSpace(configured)) launchers.Add(new PythonLauncher { executable = configured.Trim(), prefix = string.Empty });
                if (Application.platform == RuntimePlatform.WindowsEditor)
                {
                    launchers.Add(new PythonLauncher { executable = "py", prefix = "-3" });
                    launchers.Add(new PythonLauncher { executable = "python", prefix = string.Empty });
                    launchers.Add(new PythonLauncher { executable = "python3", prefix = string.Empty });
                }
                else
                {
                    launchers.Add(new PythonLauncher { executable = "python3", prefix = string.Empty });
                    launchers.Add(new PythonLauncher { executable = "python", prefix = string.Empty });
                }
                string lastFailure = "No Python 3 launcher was found";
                foreach (PythonLauncher launcher in launchers)
                {
                    var stdout = new StringBuilder();
                    var stderr = new StringBuilder();
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = launcher.executable,
                        Arguments = arguments.Replace("{PREFIX}", launcher.prefix).TrimStart(),
                        WorkingDirectory = repository,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    startInfo.EnvironmentVariables["PYTHONUTF8"] = "1";
                    try
                    {
                        using (var process = new Process { StartInfo = startInfo })
                        {
                            process.OutputDataReceived += (_, eventArgs) => { if (eventArgs.Data != null) lock (stdout) stdout.AppendLine(eventArgs.Data); };
                            process.ErrorDataReceived += (_, eventArgs) => { if (eventArgs.Data != null) lock (stderr) stderr.AppendLine(eventArgs.Data); };
                            if (!process.Start()) throw new InvalidDataException("Could not start Python 3");
                            process.BeginOutputReadLine();
                            process.BeginErrorReadLine();
                            if (!process.WaitForExit(180000))
                            {
                                try { process.Kill(); } catch { /* best effort */ }
                                process.WaitForExit(5000);
                                throw new TimeoutException("Phase Three Python validation exceeded 180 seconds");
                            }
                            process.WaitForExit(); // Flush asynchronous output handlers.
                            string output;
                            lock (stdout) output = stdout.ToString();
                            lock (stderr) output += stderr.ToString();
                            if (process.ExitCode == 2)
                                throw new InvalidDataException("Character pack rejected by the rights/asset/audit validator: " + output.Trim());
                            if (process.ExitCode != 0)
                            {
                                lastFailure = $"{launcher.executable} exited {process.ExitCode}: {output}";
                                continue;
                            }
                        }
                    }
                    catch (System.ComponentModel.Win32Exception exception)
                    {
                        lastFailure = launcher.executable + ": " + exception.Message;
                        continue;
                    }
                    if (!File.Exists(verifiedPlan) || !File.ReadAllBytes(planPath).SequenceEqual(File.ReadAllBytes(verifiedPlan)))
                        throw new InvalidDataException("Selected import_plan.json is stale or edited. Regenerate it with tools/phase3/prepare_characters.py");
                    if (!File.Exists(verifiedCredits) || !File.ReadAllBytes(credits).SequenceEqual(File.ReadAllBytes(verifiedCredits)))
                        throw new InvalidDataException("ATTRIBUTION.txt is stale or edited. Regenerate it together with import_plan.json");
                    return;
                }
                throw new InvalidDataException("Phase Three validation failed. Install Python 3 or set BEN10_PYTHON to its executable. " + lastFailure.Trim());
            }
            finally
            {
                try { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); } catch { /* temp cleanup only */ }
            }
        }

        private static string QuoteProcessArgument(string value)
        {
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') result.Append('\\', slashes * 2 + 1).Append('"');
                else result.Append('\\', slashes).Append(c);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        private static RigImport ImportRig(PlanRig rig, string sourceRoot, string staging)
        {
            string assetPath = staging + "/Raw/" + rig.file;
            CopyVerifiedSource(sourceRoot, rig.file, rig.sha256, assetPath);
            foreach (PlanTexture texture in rig.textures ?? Array.Empty<PlanTexture>())
                CopyVerifiedSource(sourceRoot, texture.path, texture.sha256, staging + "/Raw/" + texture.path);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null) throw new InvalidDataException($"Not a Unity model: {rig.file}");
            ConfigureModelCommon(importer);
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.SaveAndReimport();

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            GameObject temporary = PrefabUtility.InstantiatePrefab(model) as GameObject;
            if (temporary == null) throw new InvalidDataException($"Cannot instantiate rig {rig.id}");
            HumanDescription description;
            try
            {
                temporary.name = model.name;
                description = BuildHumanDescription(temporary, rig);
                Avatar testAvatar = AvatarBuilder.BuildHumanAvatar(temporary, description);
                if (testAvatar == null || !testAvatar.isValid || !testAvatar.isHuman)
                {
                    if (testAvatar != null) UnityEngine.Object.DestroyImmediate(testAvatar);
                    throw new InvalidDataException($"{rig.id}: Unity rejected the Blender Humanoid bone map/T-pose");
                }
                UnityEngine.Object.DestroyImmediate(testAvatar);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temporary);
            }
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.autoGenerateAvatarMappingIfUnspecified = false;
            importer.humanDescription = description;
            importer.SaveAndReimport();
            if (rig.packed_texture_count > 0)
            {
                string textureFolder = Path.GetDirectoryName(assetPath)?.Replace('\\', '/') + "/EmbeddedTextures";
                EnsureFolder(textureFolder);
                if (!importer.ExtractTextures(textureFolder))
                    Debug.LogWarning($"[PhaseThree] {rig.id}: Blender reported packed textures but Unity extracted none; inspect materials.");
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Avatar>().FirstOrDefault(a => a.isValid && a.isHuman);
            model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (avatar == null || model == null) throw new InvalidDataException($"{rig.id}: imported Avatar/model is not a valid Humanoid");
            return new RigImport { plan = rig, assetPath = assetPath, model = model, avatar = avatar };
        }

        private static void ConfigureModelCommon(ModelImporter importer)
        {
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.isReadable = false;
            importer.optimizeGameObjects = false; // Preserve explicit sockets and mapped bones.
            importer.optimizeMeshPolygons = true;
            importer.optimizeMeshVertices = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.skinWeights = ModelImporterSkinWeights.Custom;
            importer.maxBonesPerVertex = 4;
            importer.minBoneWeight = 0.001f;
            importer.importBlendShapes = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        }

        private static HumanDescription BuildHumanDescription(GameObject root, PlanRig rig)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (Transform item in transforms)
                if (!byName.TryAdd(item.name, item))
                    throw new InvalidDataException($"{rig.id}: duplicate transform name {item.name}; rename bones/objects uniquely in Blender");
            var human = new List<HumanBone>();
            foreach (PlanBone mapping in rig.bone_map.OrderBy(m => m.human, StringComparer.Ordinal))
            {
                if (!Enum.TryParse(mapping.human, false, out HumanBodyBones bodyBone) ||
                    (int)bodyBone < 0 || (int)bodyBone >= HumanTrait.BoneName.Length || !byName.ContainsKey(mapping.bone))
                    throw new InvalidDataException($"{rig.id}: invalid Humanoid mapping {mapping.human} -> {mapping.bone}");
                human.Add(new HumanBone
                {
                    humanName = HumanTrait.BoneName[(int)bodyBone], boneName = mapping.bone,
                    limit = new HumanLimit { useDefaultValues = true },
                });
            }
            SkeletonBone[] skeleton = transforms.Select(item => new SkeletonBone
            {
                name = item.name, position = item.localPosition, rotation = item.localRotation, scale = item.localScale,
            }).ToArray();
            return new HumanDescription
            {
                human = human.ToArray(), skeleton = skeleton,
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
        }

        private static Dictionary<string, ClipImport> ImportAnimations(
            CharacterPlan plan, Dictionary<string, RigImport> rigs, string sourceRoot, string staging)
        {
            var groups = new Dictionary<string, AnimationGroup>(StringComparer.Ordinal);
            foreach (PlanAnimationSet set in plan.animation_sets)
            foreach (PlanClip clip in set.clips)
            {
                string groupKey = clip.avatar_rig + "|" + clip.file;
                if (!groups.TryGetValue(groupKey, out AnimationGroup group))
                {
                    group = new AnimationGroup { file = clip.file, avatarRig = clip.avatar_rig, sha256 = clip.sha256 };
                    groups.Add(groupKey, group);
                }
                if (group.sha256 != clip.sha256) throw new InvalidDataException($"Conflicting animation hash: {clip.file}");
                group.clips.Add(clip);
            }
            var result = new Dictionary<string, ClipImport>(StringComparer.Ordinal);
            foreach (AnimationGroup group in groups.Values.OrderBy(g => g.avatarRig + "|" + g.file, StringComparer.Ordinal))
            {
                if (!rigs.TryGetValue(group.avatarRig, out RigImport rig))
                    throw new InvalidDataException($"Missing avatar rig {group.avatarRig}");
                string assetPath = staging + "/Animations/" + SafeName(group.avatarRig) + "/" + group.file;
                CopyVerifiedSource(sourceRoot, group.file, group.sha256, assetPath);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer == null) throw new InvalidDataException($"Not a model/animation file: {group.file}");
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importCameras = false;
                importer.importLights = false;
                importer.isReadable = false;
                importer.optimizeGameObjects = false;
                importer.importAnimation = true;
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.SaveAndReimport();
                ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
                var slices = new List<ModelImporterClipAnimation>();
                foreach (PlanClip clip in group.clips.OrderBy(c => c.asset_name, StringComparer.Ordinal))
                {
                    ModelImporterClipAnimation source = defaults.FirstOrDefault(c => c.takeName == clip.take || c.name == clip.take) ??
                        defaults.FirstOrDefault(c => c.takeName.EndsWith("|" + clip.take, StringComparison.Ordinal));
                    if (source == null)
                        throw new InvalidDataException($"{clip.asset_name}: Unity take {clip.take} was not found in {clip.file}");
                    ModelImporterClipAnimation slice = CloneClip(source);
                    slice.name = clip.asset_name;
                    slice.firstFrame = clip.first_frame;
                    slice.lastFrame = clip.last_frame;
                    slice.loop = clip.loop;
                    slice.loopTime = clip.loop;
                    slice.loopPose = clip.loop;
                    slice.wrapMode = clip.loop ? WrapMode.Loop : WrapMode.ClampForever;
                    // Blender already enforced in-place clips. Keep small crouches/death poses in the bones,
                    // but extract yaw/XZ and jump/fall vertical motion as root curves discarded by applyRootMotion=false.
                    slice.lockRootRotation = false;
                    slice.lockRootPositionXZ = false;
                    slice.lockRootHeightY = clip.role != CharacterAnimationLogic.Jump && clip.role != CharacterAnimationLogic.Fall;
                    slice.keepOriginalOrientation = true;
                    slice.keepOriginalPositionY = true;
                    slice.keepOriginalPositionXZ = true;
                    slice.heightFromFeet = false;
                    slices.Add(slice);
                }
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = rig.avatar;
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                importer.clipAnimations = slices.ToArray();
                importer.SaveAndReimport();
                AnimationClip[] imported = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
                foreach (PlanClip clip in group.clips)
                {
                    string setId = clip.asset_name.Substring(0, clip.asset_name.Length - clip.role.Length - 1);
                    AnimationClip asset = imported.FirstOrDefault(c => c.name == clip.asset_name);
                    float expected = (clip.last_frame - clip.first_frame) / clip.fps;
                    if (asset == null || !asset.isHumanMotion || Mathf.Abs(asset.length - expected) > 2f / clip.fps + 0.03f)
                        throw new InvalidDataException($"{clip.asset_name}: Unity did not produce the expected Humanoid muscle clip ({expected:0.000}s)");
                    result.Add(setId + "/" + clip.asset_name, new ClipImport { plan = clip, clip = asset });
                }
            }
            return result;
        }

        private static ModelImporterClipAnimation CloneClip(ModelImporterClipAnimation source)
        {
            return new ModelImporterClipAnimation
            {
                takeName = source.takeName, name = source.name, firstFrame = source.firstFrame, lastFrame = source.lastFrame,
                wrapMode = source.wrapMode, loop = source.loop, rotationOffset = source.rotationOffset,
                heightOffset = source.heightOffset, cycleOffset = source.cycleOffset, loopTime = source.loopTime,
                loopPose = source.loopPose, lockRootRotation = source.lockRootRotation,
                lockRootHeightY = source.lockRootHeightY, lockRootPositionXZ = source.lockRootPositionXZ,
                keepOriginalOrientation = source.keepOriginalOrientation, keepOriginalPositionY = source.keepOriginalPositionY,
                keepOriginalPositionXZ = source.keepOriginalPositionXZ, heightFromFeet = source.heightFromFeet,
                mirror = source.mirror, maskType = source.maskType, maskSource = source.maskSource,
                events = source.events ?? Array.Empty<AnimationEvent>(),
                curves = source.curves ?? Array.Empty<ClipAnimationInfoCurve>(),
                additiveReferencePoseFrame = source.additiveReferencePoseFrame,
                hasAdditiveReferencePose = source.hasAdditiveReferencePose,
            };
        }

        private static RetargetedCharacterVisual BuildCharacterPrefab(
            PlanCharacter character, RigImport rig, CharacterAnimationSet set, string staging, List<string> report, int textureCap,
            Dictionary<Texture, TextureUsage> textureUsages, HashSet<Texture> configuredTextures)
        {
            var root = new GameObject(character.id + "_ApprovedHumanoid");
            GameObject model = null;
            try
            {
                Transform normalization = new GameObject("MetricNormalization").transform;
                normalization.SetParent(root.transform, false);
                model = PrefabUtility.InstantiatePrefab(rig.model) as GameObject;
                if (model == null) throw new InvalidDataException($"Cannot instantiate {character.rig_id}");
                model.name = "Rig";
                model.transform.SetParent(normalization, false);
                Animator[] animators = model.GetComponentsInChildren<Animator>(true);
                if (animators.Length != 1) throw new InvalidDataException($"{character.id}: expected exactly one Animator");
                Animator animator = animators[0];
                animator.avatar = rig.avatar;
                animator.applyRootMotion = false;
                foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);

                ConvertMaterials(character, model, staging, textureCap, textureUsages, configuredTextures);
                SkinnedMeshRenderer[] skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Bounds bounds = ComputeBounds(model);
                float height = bounds.size.y;
                if (height < 0.5f || height > 6f || !IsFinite(bounds))
                    throw new InvalidDataException($"{character.id}: invalid Unity rig bounds {bounds}");
                float scale = character.target_height_m / height;
                model.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                normalization.localScale = Vector3.one * scale;

                int triangles = skinned.Sum(r => r.sharedMesh != null ? r.sharedMesh.triangles.Length / 3 : 0);
                int bones = skinned.SelectMany(r => r.bones ?? Array.Empty<Transform>()).Where(b => b != null).Distinct().Count();
                int materialSlots = model.GetComponentsInChildren<Renderer>(true).Sum(r => r.sharedMaterials.Length);
                if (skinned.Length < 1 || skinned.Length > rig.plan.max_skinned_meshes ||
                    triangles > rig.plan.max_triangles || bones > rig.plan.max_bones || materialSlots > rig.plan.max_materials)
                    throw new InvalidDataException($"{character.id}: Unity mesh budgets failed (tris={triangles}, bones={bones}, materials={materialSlots})");

                RetargetedCharacterVisual visual = root.AddComponent<RetargetedCharacterVisual>();
                CharacterSocketDefinition muzzle = Socket(character.muzzle, rig.plan);
                CharacterSocketDefinition chest = Socket(character.chest, rig.plan);
                CharacterSocketDefinition omnitrix = Socket(character.omnitrix, rig.plan);
                visual.ConfigureForEditor(character.id, animator, set, muzzle, chest, omnitrix,
                    character.procedural_omnitrix, character.source_sha256);
                string contractError = visual.ValidatePrefabContract();
                if (!string.IsNullOrEmpty(contractError)) throw new InvalidDataException(contractError);
                // Persist compensated socket bindings in the prefab; runtime instantiation allocates none.
                visual.Initialize(false);

                string prefabPath = staging + "/Prefabs/" + SafeName(character.id) + ".prefab";
                EnsureParentAssetFolder(prefabPath);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                report.Add($"{character.id}: {triangles} tris, {bones} bones, {materialSlots} materials, height={character.target_height_m:0.00}m, clips={set.clips.Length}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            string savedPath = staging + "/Prefabs/" + SafeName(character.id) + ".prefab";
            GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(savedPath);
            GameObject verification = PrefabUtility.InstantiatePrefab(saved) as GameObject;
            try
            {
                if (verification == null) throw new InvalidDataException($"Saved prefab failed to instantiate: {character.id}");
                RetargetedCharacterVisual savedVisual = verification.GetComponent<RetargetedCharacterVisual>();
                string error = savedVisual.ValidatePrefabContract();
                if (!string.IsNullOrEmpty(error)) throw new InvalidDataException("Saved prefab: " + error);
                foreach (string purpose in new[] { "Muzzle", "Chest", "Omnitrix" })
                    if (!verification.GetComponentsInChildren<Transform>(true).Any(item => item.name == "PHASE3_SOCKET_" + purpose))
                        throw new InvalidDataException($"Saved prefab lost {purpose} socket: {character.id}");
                Bounds savedBounds = ComputeBounds(verification);
                if (Mathf.Abs(savedBounds.size.y - character.target_height_m) > 0.12f || Mathf.Abs(savedBounds.min.y) > 0.12f)
                    throw new InvalidDataException($"{character.id}: saved metric bounds changed unexpectedly: {savedBounds}");
            }
            finally
            {
                if (verification != null) UnityEngine.Object.DestroyImmediate(verification);
            }
            return saved.GetComponent<RetargetedCharacterVisual>();
        }

        private static void ConvertMaterials(PlanCharacter character, GameObject model, string staging, int textureCap,
            Dictionary<Texture, TextureUsage> textureUsages, HashSet<Texture> configuredTextures)
        {
            PhaseZeroShaderRegistry registry = PhaseZeroShaderRegistry.Load();
            var cache = new Dictionary<Material, Material>();
            var normalTextures = new HashSet<Texture>();
            var colorTextures = new HashSet<Texture>();
            var linearTextures = new HashSet<Texture>();
            int index = 0;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] input = renderer.sharedMaterials;
                var output = new Material[input.Length];
                for (int i = 0; i < input.Length; i++)
                {
                    Material source = input[i];
                    if (source != null && cache.TryGetValue(source, out Material cached)) { output[i] = cached; continue; }
                    Material converted = source != null ? new Material(registry.litOpaque) : new Material(registry.litOpaque);
                    string baseName = source != null ? source.name : "Unassigned";
                    converted.name = character.id + "_" + baseName + "_URP";
                    if (source != null)
                    {
                        Color color = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
                            source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
                        Texture albedo = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") :
                            source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
                        converted.SetColor("_BaseColor", color);
                        converted.SetTexture("_BaseMap", albedo);
                        if (albedo != null) colorTextures.Add(albedo);
                        converted.mainTextureScale = source.mainTextureScale;
                        converted.mainTextureOffset = source.mainTextureOffset;
                        Texture normal = source.HasProperty("_BumpMap") ? source.GetTexture("_BumpMap") : null;
                        if (normal != null)
                        {
                            converted.SetTexture("_BumpMap", normal);
                            converted.SetFloat("_BumpScale", source.HasProperty("_BumpScale") ? source.GetFloat("_BumpScale") : 1f);
                            converted.EnableKeyword("_NORMALMAP");
                            normalTextures.Add(normal);
                        }
                        float metallic = source.HasProperty("_Metallic") ? source.GetFloat("_Metallic") : 0f;
                        float smoothness = source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") :
                            source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.45f;
                        converted.SetFloat("_Metallic", metallic);
                        converted.SetFloat("_Smoothness", smoothness);
                        Texture metallicMap = source.HasProperty("_MetallicGlossMap") ? source.GetTexture("_MetallicGlossMap") : null;
                        if (metallicMap != null)
                        {
                            converted.SetTexture("_MetallicGlossMap", metallicMap);
                            converted.EnableKeyword("_METALLICSPECGLOSSMAP");
                            linearTextures.Add(metallicMap);
                        }
                        Texture occlusion = source.HasProperty("_OcclusionMap") ? source.GetTexture("_OcclusionMap") : null;
                        if (occlusion != null) { converted.SetTexture("_OcclusionMap", occlusion); linearTextures.Add(occlusion); }
                        Texture emissionMap = source.HasProperty("_EmissionMap") ? source.GetTexture("_EmissionMap") : null;
                        Color emission = source.HasProperty("_EmissionColor") ? source.GetColor("_EmissionColor") : Color.black;
                        PlanMaterial rule = character.materials?.FirstOrDefault(m =>
                            baseName.IndexOf(m.match, StringComparison.OrdinalIgnoreCase) >= 0);
                        float emissionStrength = rule?.emission_strength ?? 1f;
                        if (emissionMap != null || emission.maxColorComponent > 0.001f)
                        {
                            converted.EnableKeyword("_EMISSION");
                            converted.SetTexture("_EmissionMap", emissionMap);
                            if (emissionMap != null && emission.maxColorComponent <= 0.001f) emission = Color.white;
                            converted.SetColor("_EmissionColor", emission * emissionStrength);
                            if (emissionMap != null) colorTextures.Add(emissionMap);
                        }
                        if (rule != null)
                        {
                            if (rule.metallic >= 0f) converted.SetFloat("_Metallic", rule.metallic);
                            if (rule.smoothness >= 0f) converted.SetFloat("_Smoothness", rule.smoothness);
                            ApplySurfaceRule(converted, rule);
                        }
                    }
                    string path = staging + "/Materials/" + SafeName(character.id) + "_" + index++.ToString("00") + "_" + SafeName(baseName) + ".mat";
                    EnsureParentAssetFolder(path);
                    AssetDatabase.CreateAsset(converted, path);
                    if (source != null) cache.Add(source, converted);
                    output[i] = converted;
                }
                renderer.sharedMaterials = output;
            }
            var requested = new Dictionary<Texture, TextureUsage>();
            foreach (Texture texture in colorTextures) requested[texture] = TextureUsage.Color;
            foreach (Texture texture in linearTextures) requested[texture] = requested.TryGetValue(texture, out TextureUsage linearUsage)
                ? linearUsage | TextureUsage.Linear : TextureUsage.Linear;
            foreach (Texture texture in normalTextures) requested[texture] = requested.TryGetValue(texture, out TextureUsage normalUsage)
                ? normalUsage | TextureUsage.Normal : TextureUsage.Normal;
            foreach (KeyValuePair<Texture, TextureUsage> pair in requested)
            {
                TextureUsage combined = (textureUsages.TryGetValue(pair.Key, out TextureUsage previous) ? previous : TextureUsage.None) | pair.Value;
                if ((combined & TextureUsage.Normal) != 0 && combined != TextureUsage.Normal ||
                    (combined & TextureUsage.Color) != 0 && (combined & TextureUsage.Linear) != 0)
                    throw new InvalidDataException($"Texture {pair.Key.name} has conflicting color-space roles across materials/characters; provide separate assets");
                textureUsages[pair.Key] = combined;
                if (!configuredTextures.Add(pair.Key)) continue;
                ConfigureTexture(pair.Key, combined == TextureUsage.Normal, combined == TextureUsage.Color, textureCap);
            }
        }

        private static void ApplySurfaceRule(Material material, PlanMaterial rule)
        {
            material.SetFloat("_Cull", rule.double_sided ? (float)CullMode.Off : (float)CullMode.Back);
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (rule.alpha_mode == "clip")
            {
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", rule.cutoff);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (rule.alpha_mode == "blend")
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_AlphaClip", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_AlphaClip", 0f);
                material.SetFloat("_ZWrite", 1f);
                material.renderQueue = (int)RenderQueue.Geometry;
            }
        }

        private static void ConfigureTexture(Texture texture, bool normalMap, bool sRGB, int maxDimension)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = sRGB;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = maxDimension;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.crunchedCompression = false;
            TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
            platform.overridden = true;
            platform.maxTextureSize = maxDimension;
            platform.format = normalMap ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7;
            platform.textureCompression = TextureImporterCompression.CompressedHQ;
            platform.compressionQuality = 100;
            platform.crunchedCompression = false;
            platform.allowsAlphaSplitting = false;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
        }

        private static CharacterSocketDefinition Socket(PlanSocket socket, PlanRig rig)
        {
            if (socket == null || !Enum.TryParse(socket.bone, false, out HumanBodyBones bone) ||
                socket.position == null || socket.position.Length != 3 || socket.euler == null || socket.euler.Length != 3)
                throw new InvalidDataException("Malformed character socket");
            PlanBone mapped = rig.bone_map.FirstOrDefault(item => item.human == socket.bone);
            return new CharacterSocketDefinition
            {
                bone = bone, explicitName = socket.explicit_name, sourceBoneName = mapped?.bone,
                localPosition = new Vector3(socket.position[0], socket.position[1], socket.position[2]),
                localEuler = new Vector3(socket.euler[0], socket.euler[1], socket.euler[2]),
            };
        }

        private static CharacterCatalog ValidateCatalog() => ValidateCatalogAt(CatalogAssetPath, true);

        private static CharacterCatalog ValidateCatalogAt(string path, bool optional = false)
        {
            CharacterCatalog catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(path);
            if (catalog == null)
            {
                if (optional) { Debug.Log("[PhaseThree] No imported catalog; procedural rigs active."); return null; }
                throw new InvalidDataException("Staged CharacterCatalog failed to load");
            }
            if (catalog.entries == null || catalog.entries.Length == 0)
                throw new InvalidDataException("CharacterCatalog has no active entries");
            string validationError = catalog.ValidateForRuntime();
            if (!string.IsNullOrEmpty(validationError)) throw new InvalidDataException(validationError);
            return catalog;
        }

        private static Bounds ComputeBounds(GameObject root)
        {
            Renderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Renderer[] renderers = skinned.Length > 0 ? skinned : root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidDataException("Character has no renderers");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static bool IsFinite(Bounds bounds) =>
            IsFinite(bounds.center.x) && IsFinite(bounds.center.y) && IsFinite(bounds.center.z) &&
            IsFinite(bounds.size.x) && IsFinite(bounds.size.y) && IsFinite(bounds.size.z);
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void CopyVerifiedSource(string root, string relative, string expectedHash, string destinationAssetPath)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("..") || relative.Contains("\\"))
                throw new InvalidDataException($"Unsafe source path {relative}");
            string source = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(source))
                throw new FileNotFoundException("Character source is missing/outside pack", source);
            string actualHash;
            using (FileStream stream = File.OpenRead(source))
            using (SHA256 sha = SHA256.Create())
                actualHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
            if (actualHash != expectedHash) throw new InvalidDataException($"Unity SHA-256 check failed: {relative}");
            EnsureParentAssetFolder(destinationAssetPath);
            File.Copy(source, ToSystemPath(destinationAssetPath), true);
        }

        private static void CleanupRetainedPacks()
        {
            bool hasCatalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(CatalogAssetPath) != null;
            var liveDependencies = new HashSet<string>(hasCatalog
                ? AssetDatabase.GetDependencies(CatalogAssetPath, true)
                : Array.Empty<string>(), StringComparer.Ordinal);
            // CopyFromOther Avatar lives in ModelImporter settings rather than a runtime clip reference.
            foreach (string path in liveDependencies.ToArray())
            {
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null || importer.sourceAvatar == null) continue;
                string avatarPath = AssetDatabase.GetAssetPath(importer.sourceAvatar);
                liveDependencies.Add(avatarPath);
                foreach (string dependency in AssetDatabase.GetDependencies(avatarPath, true)) liveDependencies.Add(dependency);
            }
            if (hasCatalog && AssetDatabase.IsValidFolder(FinalRoot)) PruneGeneratedTree(FinalRoot, liveDependencies, true);
            string retainedRoot = GeneratedRoot + "/Retained";
            if (AssetDatabase.IsValidFolder(retainedRoot))
            {
                foreach (string directory in Directory.GetDirectories(ToSystemPath(retainedRoot)))
                    PruneGeneratedTree(retainedRoot + "/" + Path.GetFileName(directory), liveDependencies, false);
                if (Directory.Exists(ToSystemPath(retainedRoot)) && !Directory.EnumerateFileSystemEntries(ToSystemPath(retainedRoot)).Any())
                    AssetDatabase.DeleteAsset(retainedRoot);
            }
            AssetDatabase.SaveAssets();
        }

        private static void PruneGeneratedTree(string assetRoot, HashSet<string> liveDependencies, bool keepReport)
        {
            string systemRoot = ToSystemPath(assetRoot);
            if (!Directory.Exists(systemRoot)) return;
            foreach (string file in Directory.EnumerateFiles(systemRoot, "*", SearchOption.AllDirectories).ToArray())
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string assetPath = assetRoot + file.Substring(systemRoot.Length).Replace('\\', '/');
                if (keepReport && assetPath == FinalRoot + "/import_report.json") continue;
                if (!liveDependencies.Contains(assetPath)) AssetDatabase.DeleteAsset(assetPath);
            }
            foreach (string directory in Directory.GetDirectories(systemRoot, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length))
            {
                if (!Directory.Exists(directory) || Directory.EnumerateFileSystemEntries(directory).Any()) continue;
                string assetPath = assetRoot + directory.Substring(systemRoot.Length).Replace('\\', '/');
                AssetDatabase.DeleteAsset(assetPath);
            }
            if (assetRoot != FinalRoot && !Directory.EnumerateFileSystemEntries(systemRoot).Any()) AssetDatabase.DeleteAsset(assetRoot);
        }

        private static string QuoteJson(string value)
        {
            var builder = new StringBuilder(value.Length + 2).Append('\"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4"));
                        else builder.Append(c);
                        break;
                }
            }
            return builder.Append('\"').ToString();
        }

        private static bool IsSha256(string value) => !string.IsNullOrEmpty(value) && value.Length == 64 &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        private static string SafeName(string value)
        {
            var chars = value.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray();
            return new string(chars);
        }
        private static string ToSystemPath(string assetPath) => Path.GetFullPath(assetPath.Replace('/', Path.DirectorySeparatorChar));
        private static void EnsureParentAssetFolder(string assetPath) => EnsureFolder(Path.GetDirectoryName(assetPath)?.Replace('\\', '/'));
        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
        private static void DeleteAssetOrThrow(string path)
        {
            if (AssetDatabase.IsValidFolder(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
                if (!AssetDatabase.DeleteAsset(path)) throw new IOException("AssetDatabase.DeleteAsset failed: " + path);
        }

        private static void MoveAssetOrThrow(string from, string to)
        {
            string error = AssetDatabase.MoveAsset(from, to);
            if (!string.IsNullOrEmpty(error)) throw new IOException($"AssetDatabase.MoveAsset failed: {error}");
        }
        private static string GetArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
