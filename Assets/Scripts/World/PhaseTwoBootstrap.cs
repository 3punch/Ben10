using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>Separate experimental entry point; PhaseZero.unity remains untouched.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class PhaseTwoBootstrap : MonoBehaviour
    {
        public PhaseTwoWorldOptions world = new PhaseTwoWorldOptions();
        private string fatalError;

        private void Awake()
        {
            if (FindFirstObjectByType<PhaseZeroGame>() != null) return;
            GameObject runtime = null;
            try
            {
                runtime = new GameObject("PhaseTwoNYCRuntime");
                runtime.AddComponent<PhaseZeroGame>().Build(world ?? new PhaseTwoWorldOptions());
            }
            catch (Exception exception)
            {
                // Build is synchronous; never leave a half-initialized singleton or partial city behind.
                if (runtime != null) Destroy(runtime);
                fatalError = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(fatalError)) return;
            GUI.color = new Color(0.04f, 0.06f, 0.09f, 0.98f);
            GUI.Box(new Rect(0f, 0f, Screen.width, Screen.height), GUIContent.none);
            GUI.color = Color.white;
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                wordWrap = true,
                alignment = TextAnchor.MiddleCenter,
            };
            GUI.Label(new Rect(40f, 40f, Screen.width - 80f, Screen.height - 80f),
                "PHASE TWO NYC STARTUP ERROR\n\n" + fatalError +
                "\n\nThe Phase Zero scene is still available as the stable fallback.", style);
        }
    }
}
