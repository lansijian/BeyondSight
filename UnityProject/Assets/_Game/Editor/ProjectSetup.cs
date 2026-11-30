// One-shot project configuration. Run in batch mode:
//   Unity.exe -batchmode -quit -projectPath <proj> -logFile <log>
//     -executeMethod BeyondSight.EditorTools.ProjectSetup.Run
// Idempotent. Creates the URP pipeline asset + renderer data under Assets/_Game/Settings,
// assigns them to GraphicsSettings and every quality level, and sets Player defaults.
// No shaders are added to Always Included Shaders.
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeyondSight.EditorTools
{
    public static class ProjectSetup
    {
        const string SettingsDir = "Assets/_Game/Settings";
        const string RendererPath = SettingsDir + "/BS_Renderer.asset";
        const string PipelinePath = SettingsDir + "/BS_URP.asset";

        [MenuItem("BeyondSight/Setup Project (URP, Linear, Player)")]
        public static void Run()
        {
            Directory.CreateDirectory(SettingsDir);

            // --- Player ---
            PlayerSettings.companyName = "BeyondSight";
            PlayerSettings.productName = "BeyondSight";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });

            // --- URP renderer + pipeline asset ---
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rd == null)
            {
                rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, RendererPath);
            }
            var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipe == null)
            {
                pipe = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(pipe, PipelinePath);
            }

            var so = new SerializedObject(pipe);
            SetBool(so, "m_SupportsHDR", true);
            SetInt(so, "m_MSAA", 4);
            SetFloat(so, "m_RenderScale", 1f);
            SetBool(so, "m_RequireDepthTexture", true);
            SetBool(so, "m_RequireOpaqueTexture", false);
            SetFloat(so, "m_ShadowDistance", 120f);
            SetInt(so, "m_ShadowCascadeCount", 4);
            SetFloat(so, "m_Cascade2Split", 0.25f);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetInt(so, "m_MainLightShadowmapResolution", 4096);
            SetInt(so, "m_AdditionalLightsRenderingMode", 1); // per pixel
            SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
            SetBool(so, "m_AdditionalLightShadowsSupported", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipe);

            GraphicsSettings.renderPipelineAsset = pipe;
            int levels = QualitySettings.names.Length;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < levels; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipe;
            }
            QualitySettings.SetQualityLevel(current, false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[SETUP] URP={PipelinePath} renderer={RendererPath} colorSpace={PlayerSettings.colorSpace} qualityLevels={levels}");
        }

        static void SetBool(SerializedObject so, string name, bool v)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning($"[SETUP] missing property {name}"); return; }
            p.boolValue = v;
        }

        static void SetInt(SerializedObject so, string name, int v)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning($"[SETUP] missing property {name}"); return; }
            p.intValue = v;
        }

        static void SetFloat(SerializedObject so, string name, float v)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning($"[SETUP] missing property {name}"); return; }
            p.floatValue = v;
        }
    }
}
