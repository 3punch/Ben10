using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ben10.PhaseZero.Editor
{
    public static class PhaseThreeCharacterLabMenu
    {
        private const string LabScenePath = "Assets/Generated/Characters/CharacterAnimationLab.unity";

        [MenuItem("Ben10/Characters (Phase Three)/Open Character Animation Lab", priority = 162)]
        public static void OpenLab()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Stop Play Mode before opening the Character Animation Lab.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PhaseZeroProjectSetup.CreateOrRepair(false);
            if (!File.Exists(LabScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LabScenePath));
                AssetDatabase.Refresh();
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("CharacterAnimationLab").AddComponent<CharacterAnimationLab>();
                EditorSceneManager.SaveScene(scene, LabScenePath);
            }
            EditorSceneManager.OpenScene(LabScenePath, OpenSceneMode.Single);
            EditorUtility.DisplayDialog("Character Animation Lab",
                "Press Play to inspect metric locomotion, upper-body actions, death/flight and socket markers.\n\n" +
                "Use 'Catalog + Fallback' versus 'Force Procedural' to compare each character independently.\n" +
                "This generated QA scene is intentionally excluded from player builds.", "OK");
        }
    }
}
