using System;
using UnityEngine;

namespace Ben10.PhaseZero
{
    [DefaultExecutionOrder(-1000)]
    public sealed class PhaseZeroBootstrap : MonoBehaviour
    {
        private string fatalError;

        private void Awake()
        {
            if (FindFirstObjectByType<PhaseZeroGame>() != null)
                return;
            try
            {
                GameObject runtime = new GameObject("PhaseZeroRuntime");
                runtime.AddComponent<PhaseZeroGame>().Build();
            }
            catch (Exception exception)
            {
                fatalError = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(fatalError))
                return;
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
                "PHASE ZERO STARTUP ERROR\n\n" + fatalError +
                "\n\nRun Ben10 > Phase Zero > Create or Repair Project, then reopen the scene.", style);
        }
    }
}
