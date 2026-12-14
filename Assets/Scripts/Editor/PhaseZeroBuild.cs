using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ben10.PhaseZero.Editor
{
    public static class PhaseZeroBuild
    {
        [MenuItem("Ben10/Phase Zero/Build Windows x64 (Mono + LZ4HC)", priority = 20)]
        public static void BuildWindowsInteractive()
        {
            string defaultDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Windows");
            Directory.CreateDirectory(defaultDirectory);
            string path = EditorUtility.SaveFilePanel("Build Phase Zero", defaultDirectory, "Ben10-PhaseZero", "exe");
            if (string.IsNullOrEmpty(path)) return;
            BuildReport report = BuildWindows(path);
            if (report.summary.result == BuildResult.Succeeded)
            {
                WriteSizeReport(report, path);
                EditorUtility.DisplayDialog("Phase Zero Build",
                    $"Build succeeded.\nInstalled size: {report.summary.totalSize / (1024.0 * 1024.0):0.0} MiB", "OK");
                EditorUtility.RevealInFinder(path);
            }
            else
            {
                EditorUtility.DisplayDialog("Phase Zero Build", $"Build failed: {report.summary.result}. See the Console.", "OK");
            }
        }

        /// <summary>Called by tools/build_windows.ps1 through -executeMethod.</summary>
        public static void BuildWindowsFromCommandLine()
        {
            string output = GetArgument("-ben10BuildPath");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Windows", "Ben10-PhaseZero.exe");
            output = Path.GetFullPath(output);

            BuildReport report = BuildWindows(output);
            bool succeeded = report.summary.result == BuildResult.Succeeded;
            if (succeeded) WriteSizeReport(report, output);
            Debug.Log($"[PhaseZeroBuild] result={report.summary.result} bytes={report.summary.totalSize} output={output}");
            if (Application.isBatchMode)
                EditorApplication.Exit(succeeded ? 0 : 1);
        }

        private static BuildReport BuildWindows(string outputPath)
        {
            PhaseZeroProjectSetup.CreateOrRepair(false);
            PhaseThreeCharacterImporter.PrepareForBuild();
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? "Builds/Windows");
            string[] scenes = new[] { PhaseZeroProjectSetup.ScenePath }.Concat(EditorBuildSettings.scenes
                    .Where(scene => scene.enabled && scene.path != PhaseZeroProjectSetup.ScenePath && File.Exists(scene.path))
                    .Select(scene => scene.path)).ToArray();
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4HC,
            };
            return BuildPipeline.BuildPlayer(options);
        }

        private static void WriteSizeReport(BuildReport report, string exePath)
        {
            PhaseZeroSizeReport data = new PhaseZeroSizeReport
            {
                product = PlayerSettings.productName,
                unityVersion = Application.unityVersion,
                scriptingBackend = "Mono2x",
                compression = "LZ4HC",
                result = report.summary.result.ToString(),
                totalBytes = report.summary.totalSize,
                totalMiB = Math.Round(report.summary.totalSize / (1024.0 * 1024.0), 2),
                underFiveGiB = report.summary.totalSize < 5UL * 1024UL * 1024UL * 1024UL,
                errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings,
                buildSeconds = Math.Round(report.summary.totalTime.TotalSeconds, 2),
                executable = exePath,
                builtUtc = DateTime.UtcNow.ToString("O"),
            };
            string directory = Path.GetDirectoryName(exePath) ?? "Builds/Windows";
            PhaseThreeCharacterImporter.CopyCreditsToBuild(directory);
            string reportPath = Path.Combine(directory, "phase-zero-build-report.json");
            File.WriteAllText(reportPath, JsonUtility.ToJson(data, true) + Environment.NewLine);
        }

        private static string GetArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        [Serializable]
        private sealed class PhaseZeroSizeReport
        {
            public string product;
            public string unityVersion;
            public string scriptingBackend;
            public string compression;
            public string result;
            public ulong totalBytes;
            public double totalMiB;
            public bool underFiveGiB;
            public int errors;
            public int warnings;
            public double buildSeconds;
            public string executable;
            public string builtUtc;
        }
    }
}
