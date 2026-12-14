using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [Serializable]
    public sealed class CharacterCatalogEntry
    {
        public string id;
        public RetargetedCharacterVisual prefab;
        public string sourceSha256;
    }

    /// <summary>Generated locally only from an approved pack; absence means procedural fallback.</summary>
    public sealed class CharacterCatalog : ScriptableObject
    {
        public const string ResourcePath = "PhaseThree/CharacterCatalog";
        public int schema = 1;
        public string packId;
        public string planSha256;
        public TextAsset credits;
        public string[] includedPlanHashes = Array.Empty<string>();
        public string[] disabledIds = Array.Empty<string>();
        public CharacterCatalogEntry[] entries = Array.Empty<CharacterCatalogEntry>();

        private static readonly HashSet<string> AllowedIds = new HashSet<string> { "ben", "chromastone", "dnalien" };

        public static CharacterCatalog Load()
        {
            CharacterCatalog catalog = Resources.Load<CharacterCatalog>(ResourcePath);
            if (catalog == null) return null;
            // Rights/provenance are pack-wide; a broken rig is isolated by FindForRuntime below.
            string error = catalog.ValidateHeaderForRuntime();
            if (string.IsNullOrEmpty(error)) return catalog;
            Debug.LogError($"[PhaseThree] Ignoring invalid CharacterCatalog provenance; procedural fallback remains available: {error}");
            return null;
        }

        public CharacterCatalogEntry Find(string id)
        {
            if (entries == null || string.IsNullOrEmpty(id) ||
                (disabledIds != null && Array.IndexOf(disabledIds, id) >= 0)) return null;
            foreach (CharacterCatalogEntry entry in entries)
                if (entry != null && entry.id == id && entry.prefab != null) return entry;
            return null;
        }

        public CharacterCatalogEntry FindForRuntime(string id, out string error)
        {
            error = null;
            if (!AllowedIds.Contains(id)) { error = "Unknown character ID: " + id; return null; }
            if (disabledIds != null && Array.IndexOf(disabledIds, id) >= 0) return null;
            CharacterCatalogEntry match = null;
            if (entries != null)
                foreach (CharacterCatalogEntry entry in entries)
                {
                    if (entry == null || entry.id != id) continue;
                    if (match != null) { error = $"{id}: duplicate catalog entries are ambiguous"; return null; }
                    match = entry;
                }
            if (match == null) return null;
            error = ValidateEntryForRuntime(match);
            return string.IsNullOrEmpty(error) ? match : null;
        }

        public string ValidateEntryForRuntime(CharacterCatalogEntry entry)
        {
            if (entry == null || !AllowedIds.Contains(entry.id)) return "Invalid character entry ID";
            if (entry.prefab == null || !IsSha256(entry.sourceSha256) || entry.prefab.CharacterId != entry.id ||
                entry.prefab.SourceSha256 != entry.sourceSha256)
                return $"{entry.id}: prefab/source hash contract is incomplete";
            return entry.prefab.ValidatePrefabContract();
        }

        public string ValidateForRuntime()
        {
            string headerError = ValidateHeaderForRuntime();
            if (!string.IsNullOrEmpty(headerError)) return headerError;
            var disabled = new HashSet<string>(disabledIds ?? Array.Empty<string>(), StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (entries != null)
                foreach (CharacterCatalogEntry entry in entries)
                {
                    if (entry == null || !ids.Add(entry.id) || disabled.Contains(entry.id))
                        return $"Invalid, duplicate or disabled character entry: {entry?.id}";
                    string error = ValidateEntryForRuntime(entry);
                    if (!string.IsNullOrEmpty(error)) return error;
                }
            return string.Empty;
        }

        private string ValidateHeaderForRuntime()
        {
            if (entries == null || entries.Length == 0) return string.Empty;
            if (schema != 1 || string.IsNullOrEmpty(packId) || packId.Contains("PENDING") || !IsSha256(planSha256))
                return "Catalog schema/pack/plan hash is invalid";
            if (credits == null || string.IsNullOrWhiteSpace(credits.text)) return "Catalog attribution is missing";
            if (includedPlanHashes != null)
                foreach (string hash in includedPlanHashes)
                    if (!IsSha256(hash)) return "Catalog contains an invalid included plan hash";
            var disabled = new HashSet<string>(StringComparer.Ordinal);
            if (disabledIds != null)
                foreach (string id in disabledIds)
                    if (!AllowedIds.Contains(id) || !disabled.Add(id)) return $"Invalid/duplicate disabled character ID: {id}";
            return string.Empty;
        }

        private static bool IsSha256(string value) => !string.IsNullOrEmpty(value) && value.Length == 64 &&
            System.Linq.Enumerable.All(value, c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
    }
}
