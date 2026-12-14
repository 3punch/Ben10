using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ben10.PhaseZero.Editor
{
    /// <summary>Zero-plugin Unity destination for a hero tile edited in Blender.</summary>
    public static class PhaseTwoHeroTileImporter
    {
        private static readonly string[] MaterialNames =
        {
            "Facade_0", "Facade_1", "Facade_2", "Facade_3", "Roof",
            "Asphalt", "LanePaint", "Sidewalk", "Storefront",
        };

        [MenuItem("Ben10/Phase Two (Experimental)/Import Blender Hero Tile (.b10mesh)...", priority = 121)]
        public static void ImportMenu()
        {
            string path = EditorUtility.OpenFilePanel("Blender-exported B10P2MSH hero tile", Directory.GetCurrentDirectory(), "b10mesh");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                GameObject prefab = Import(path);
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
                EditorUtility.DisplayDialog("Hero Tile Imported",
                    "Unity Mesh and Prefab created under Assets/Generated/PhaseTwo/Heroes.\n\n" +
                    "To replace a streamed tile LOD0, run tools/phase2/register_hero.py with the same .b10mesh file.", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Hero Import Failed", exception.Message, "OK");
            }
        }

        public static GameObject Import(string sourcePath)
        {
            byte[] payload = File.ReadAllBytes(sourcePath);
            string name = Path.GetFileNameWithoutExtension(sourcePath);
            Mesh mesh = PhaseTwoMeshIO.Read(payload, null, name + "_HeroMesh", out PhaseTwoSubmesh[] submeshes);
            EnsureFolder("Assets/Generated");
            EnsureFolder("Assets/Generated/PhaseTwo");
            EnsureFolder("Assets/Generated/PhaseTwo/Heroes");
            string meshPath = AssetDatabase.GenerateUniqueAssetPath($"Assets/Generated/PhaseTwo/Heroes/{name}.asset");
            AssetDatabase.CreateAsset(mesh, meshPath);

            PhaseZeroShaderRegistry registry = AssetDatabase.LoadAssetAtPath<PhaseZeroShaderRegistry>(
                "Assets/Resources/PhaseZero/PhaseZeroShaderRegistry.asset");
            if (registry == null) throw new InvalidOperationException("Run Phase Zero project setup before importing hero tiles.");
            var cache = new Dictionary<int, Material>();
            var materials = new Material[submeshes.Length];
            for (int i = 0; i < submeshes.Length; i++)
            {
                int id = submeshes[i].material;
                if (!cache.TryGetValue(id, out Material material))
                {
                    material = CreateHeroMaterial(registry, id);
                    cache.Add(id, material);
                }
                materials[i] = material;
            }
            var root = new GameObject(name + "_HeroPrefab");
            try
            {
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                root.AddComponent<MeshRenderer>().sharedMaterials = materials;
                string prefabPath = AssetDatabase.GenerateUniqueAssetPath($"Assets/Generated/PhaseTwo/Heroes/{name}.prefab");
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                string sidecar = Path.ChangeExtension(sourcePath, ".provenance.json");
                if (File.Exists(sidecar))
                    File.Copy(sidecar, Path.ChangeExtension(meshPath, ".provenance.json"), false);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static Material CreateHeroMaterial(PhaseZeroShaderRegistry registry, int id)
        {
            string path = $"Assets/Generated/PhaseTwo/Heroes/Shared_{MaterialNames[id]}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                bool emissive = id <= 3 || id == 8;
                material = new Material(emissive ? registry.litEmissive : registry.litOpaque) { name = MaterialNames[id] };
                material.SetColor("_BaseColor", id == 5 ? new Color(0.06f, 0.07f, 0.08f) :
                    id == 6 ? new Color(0.85f, 0.72f, 0.32f) : new Color(0.55f, 0.57f, 0.6f));
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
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
