#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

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
        private const string ResourcesDir = "Assets/Resources";
        private static readonly string OutputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", "WebGL"));

        [MenuItem("Ball-Kick/Assets/Ensure Runtime Shader Templates")]
        public static void EnsureRuntimeShaderTemplates()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesDir))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? litShader;
            if (litShader == null)
            {
                throw new Exception("[WebGLBuilder] Could not resolve 'Universal Render Pipeline/Lit' or 'Standard' shader.");
            }

            bool dirty = false;
            dirty |= EnsureMaterialTemplate($"{ResourcesDir}/BallKickLit.mat", litShader, transparent: false, emissive: false);
            dirty |= EnsureMaterialTemplate($"{ResourcesDir}/BallKickLitTransparent.mat", litShader, transparent: true, emissive: false);
            dirty |= EnsureMaterialTemplate($"{ResourcesDir}/BallKickLitEmissive.mat", litShader, transparent: false, emissive: true);
            dirty |= EnsureMaterialTemplate($"{ResourcesDir}/BallKickLitTransparentEmissive.mat", litShader, transparent: true, emissive: true);
            dirty |= EnsureMaterialTemplate($"{ResourcesDir}/BallKickUnlit.mat", unlitShader, transparent: false, emissive: false);

            if (dirty)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[WebGLBuilder] Generated/updated runtime shader template materials in Assets/Resources/.");
            }
        }

        private static bool EnsureMaterialTemplate(string assetPath, Shader shader, bool transparent, bool emissive)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null && existing.shader == shader)
            {
                return false;
            }

            var mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(assetPath) };
            Color baseColor = transparent ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);

            if (transparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
                mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.15f, 0.15f, 0.15f, 1f));
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            }

            if (existing != null)
            {
                EditorUtility.CopySerialized(mat, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mat);
            }
            else
            {
                AssetDatabase.CreateAsset(mat, assetPath);
            }

            return true;
        }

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
            EnsureRuntimeShaderTemplates();
            Directory.CreateDirectory(OutputDir);

            // Safe browser defaults for mobile Safari & Android Chrome without requiring custom headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            PlayerSettings.WebGL.memorySize = 256;
            PlayerSettings.WebGL.dataCaching = true;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
                extraScriptingDefines = enableDemoDefine
                    ? new[] { "BALLKICK_WEBGL_DEMO" }
                    : Array.Empty<string>()
            };

            Debug.Log($"[WebGLBuilder] Starting WebGL build -> {OutputDir} (demo={enableDemoDefine})");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"[WebGLBuilder] Build failed: {report.summary.result} ({report.summary.totalErrors} error(s))");
            }

            Debug.Log($"[WebGLBuilder] SUCCEEDED ({report.summary.totalSize / (1024 * 1024)} MB in {report.summary.totalTime.TotalSeconds:F1}s) -> {OutputDir}");
        }
    }
}
#endif
