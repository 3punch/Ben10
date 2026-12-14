using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>Per-character opt-in replacement with an always-playable procedural fallback.</summary>
    public static class CharacterVisualFactory
    {
        public static ICharacterVisual CreateBen(Transform parent, PhaseZeroAssets assets)
        {
            return Create("ben", parent, assets, true,
                () => ProceduralCharacter.CreateBen(parent, assets));
        }

        public static ICharacterVisual CreateChromastone(Transform parent, PhaseZeroAssets assets)
        {
            return Create("chromastone", parent, assets, true,
                () => ProceduralCharacter.CreateChromastone(parent, assets));
        }

        public static ICharacterVisual CreateDnaAlien(Transform parent, PhaseZeroAssets assets, string name)
        {
            // Only three enemies exist; off-screen attackers still need evaluated sockets for accurate spit LOS/origin.
            return Create("dnalien", parent, assets, true,
                () => ProceduralCharacter.CreateDnaAlien(parent, assets, name), name);
        }

        private static ICharacterVisual Create(
            string id, Transform parent, PhaseZeroAssets assets, bool alwaysAnimate,
            Func<ICharacterVisual> fallback, string overrideName = null)
        {
            CharacterCatalog catalog = CharacterCatalog.Load();
            string selectionError = null;
            CharacterCatalogEntry entry = catalog != null && catalog.schema == 1
                ? catalog.FindForRuntime(id, out selectionError) : null;
            if (!string.IsNullOrEmpty(selectionError))
                Debug.LogWarning($"[Characters] Only {id} uses its procedural fallback: {selectionError}");
            if (entry != null)
            {
                GameObject instance = null;
                try
                {
                    instance = UnityEngine.Object.Instantiate(entry.prefab.gameObject, parent, false);
                    instance.name = overrideName ?? $"{id}_ApprovedHumanoid";
                    instance.SetActive(true);
                    RetargetedCharacterVisual visual = instance.GetComponent<RetargetedCharacterVisual>();
                    if (visual == null) throw new InvalidOperationException("Catalog prefab lacks RetargetedCharacterVisual");
                    if (visual.CharacterId != id) throw new InvalidOperationException($"Catalog entry {id} points to {visual.CharacterId}");
                    visual.Initialize(alwaysAnimate);
                    ConfigureRenderers(instance);
                    if (visual.AddProceduralOmnitrix && id != "dnalien")
                        AttachProceduralOmnitrix(visual.OmnitrixSocket, id, assets);
                    return visual;
                }
                catch (Exception exception)
                {
                    if (instance != null)
                    {
                        instance.SetActive(false); // Destroy is deferred; never render a rejected rig beside its fallback.
                        UnityEngine.Object.Destroy(instance);
                    }
                    Debug.LogWarning($"[Characters] {id} imported rig rejected at runtime; using procedural fallback. {exception.Message}");
                }
            }
            ICharacterVisual fallbackVisual = fallback();
            if (!string.IsNullOrEmpty(overrideName)) fallbackVisual.gameObject.name = overrideName;
            ConfigureRenderers(fallbackVisual.gameObject);
            return fallbackVisual;
        }

        private static void ConfigureRenderers(GameObject root)
        {
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // Only five gameplay characters exist; robust retarget bounds are cheaper than disappearing rigs.
                renderer.updateWhenOffscreen = true;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }
        }

        private static void AttachProceduralOmnitrix(Transform socket, string id, PhaseZeroAssets assets)
        {
            if (socket == null) return;
            Material dark = assets.Lit("imported-omnitrix-dark", new Color(0.018f, 0.025f, 0.032f), 0.15f, 0.5f);
            Material glow = assets.Lit("imported-omnitrix-glow", new Color(0.15f, 0.9f, 0.35f), 0.1f, 0.65f,
                new Color(0.25f, 2.2f, 0.65f));
            float size = id == "chromastone" ? 0.22f : 0.16f;
            GameObject dial = Primitive(socket, PrimitiveType.Cylinder, "FallbackUltimatrixDial", dark);
            dial.transform.localScale = new Vector3(size, 0.025f, size);
            GameObject face = Primitive(dial.transform, PrimitiveType.Cylinder, "FallbackUltimatrixGlow", glow);
            face.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            face.transform.localScale = new Vector3(0.72f, 0.3f, 0.72f);
        }

        private static GameObject Primitive(Transform parent, PrimitiveType type, string name, Material material)
        {
            GameObject item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(parent, false);
            Collider collider = item.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item;
        }
    }
}
