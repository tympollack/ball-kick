#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BallKick.Editor
{
    /// <summary>
    /// Builds a phone/tablet-ready Unity WebGL bundle (single-threaded Wasm, no
    /// SharedArrayBuffer/COOP-COEP requirement, works on iOS Safari & Android Chrome)
    /// into ../Builds/WebGL (gitignored).
    /// </summary>
    public static class WebGLBuilder
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private static readonly string OutputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", "WebGL"));

        [MenuItem("Ball-Kick/Build/WebGL Staging Demo")]
        public static void BuildWebGLDemo()
        {
            BuildInternal(enableDemoDefine: true);
        }

        public static void BuildWebGLProd()
        {
            BuildInternal(enableDemoDefine: false);
        }

        private static void BuildInternal(bool enableDemoDefine)
        {
            Directory.CreateDirectory(OutputDir);

            // Safe browser defaults for mobile Safari & Android Chrome without requiring custom headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            PlayerSettings.WebGL.memorySize = 256;
            PlayerSettings.WebGL.dataCaching = true;

            var namedTarget = UnityEditor.Build.NamedBuildTarget.WebGL;
            string prevDefines = PlayerSettings.GetScriptingDefineSymbols(namedTarget);
            string nextDefines = prevDefines;
            if (enableDemoDefine && !prevDefines.Contains("BALLKICK_WEBGL_DEMO"))
            {
                nextDefines = string.IsNullOrWhiteSpace(prevDefines)
                    ? "BALLKICK_WEBGL_DEMO"
                    : prevDefines + ";BALLKICK_WEBGL_DEMO";
            }

            try
            {
                if (nextDefines != prevDefines)
                {
                    PlayerSettings.SetScriptingDefineSymbols(namedTarget, nextDefines);
                }

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = OutputDir,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                };

                Debug.Log($"[WebGLBuilder] Starting WebGL build -> {OutputDir} (demo={enableDemoDefine})");
                BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new Exception($"[WebGLBuilder] Build failed: {report.summary.result} ({report.summary.totalErrors} error(s))");
                }

                Debug.Log($"[WebGLBuilder] SUCCEEDED ({report.summary.totalSize / (1024 * 1024)} MB in {report.summary.totalTime.TotalSeconds:F1}s) -> {OutputDir}");
            }
            finally
            {
                if (nextDefines != prevDefines)
                {
                    PlayerSettings.SetScriptingDefineSymbols(namedTarget, prevDefines);
                }
            }
        }
    }
}
#endif
