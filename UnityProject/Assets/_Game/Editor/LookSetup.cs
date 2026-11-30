// Renderer configuration for the look pass (2026-11-25). Until then the renderer carried no post-processing data
// and no renderer feature, and the pipeline graded in LDR: highlights clipped flat, contact areas had no shading,
// and the far rock walls sat as dark as the near stone.
//
// Apply() gives the renderer URP's post-processing data, a screen-space ambient occlusion feature, and switches
// the pipeline asset to HDR colour grading. It is idempotent and changes nothing once applied. BootBuild calls it
// before every build; it is also the menu item "BeyondSight/Look/Apply renderer setup". The grade itself (tone
// mapping, warm/cool split, fog) is made at run time by BootEntry.Host.ApplyLook, so a capture can iterate its
// values with launch arguments without a rebuild.
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BeyondSight.EditorTools
{
    public static class LookSetup
    {
        const string RendererPath = "Assets/_Game/Settings/BS_Renderer.asset";
        const string PipelinePath = "Assets/_Game/Settings/BS_URP.asset";
        const string PostDataPath = "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";

        [MenuItem("BeyondSight/Look/Apply renderer setup")]
        public static void Apply()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (renderer == null || pipeline == null)
            {
                Debug.LogError("[LOOK] renderer or pipeline asset not found: " + RendererPath + " / " + PipelinePath);
                return;
            }
            bool changed = false;

            if (renderer.postProcessData == null)
            {
                var post = AssetDatabase.LoadAssetAtPath<PostProcessData>(PostDataPath);
                if (post == null)
                    foreach (var guid in AssetDatabase.FindAssets("PostProcessData t:PostProcessData"))
                    {
                        post = AssetDatabase.LoadAssetAtPath<PostProcessData>(AssetDatabase.GUIDToAssetPath(guid));
                        if (post != null) break;
                    }
                renderer.postProcessData = post;
                changed = post != null;
            }

            // URP 14 keeps ScreenSpaceAmbientOcclusion internal: create it through reflection and set its
            // serialized settings. Soft, wide and moderate: contact shading under platforms and towers, not
            // black corners.
            ScriptableRendererFeature ao = null;
            foreach (var feature in renderer.rendererFeatures)
                if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion") ao = feature;
            if (ao == null)
            {
                var aoType = typeof(UniversalRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
                if (aoType == null)
                {
                    Debug.LogError("[LOOK] ScreenSpaceAmbientOcclusion type not found in this URP version");
                    return;
                }
                ao = (ScriptableRendererFeature)ScriptableObject.CreateInstance(aoType);
                ao.name = "BS_AmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ao, renderer);
                renderer.rendererFeatures.Add(ao);
                changed = true;
            }
            var aoSo = new SerializedObject(ao);
            changed |= SetFloat(aoSo, "m_Settings.Intensity", 0.6f);
            changed |= SetFloat(aoSo, "m_Settings.Radius", 0.45f);
            changed |= SetBool(aoSo, "m_Settings.Downsample", false);
            changed |= SetBool(aoSo, "m_Enabled", true);
            aoSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ao);

            var so = new SerializedObject(pipeline);
            var grading = so.FindProperty("m_ColorGradingMode");
            if (grading != null && grading.intValue != 1)
            {
                grading.intValue = 1;   // HDR: tone mapping and grading above 1.0
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
                changed = true;
            }

            if (changed)
            {
                renderer.SetDirty();
                EditorUtility.SetDirty(renderer);
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[LOOK] renderer setup: postProcess=" + (renderer.postProcessData != null) +
                      " ao=" + (ao != null) + " hdrGrading=" + (grading != null && grading.intValue == 1) +
                      " changed=" + changed);
        }

        // Returns true when the value changed (the property is left as it is when it does not exist).
        static bool SetFloat(SerializedObject so, string path, float value)
        {
            var p = so.FindProperty(path);
            if (p == null || Mathf.Approximately(p.floatValue, value)) return false;
            p.floatValue = value;
            return true;
        }

        static bool SetBool(SerializedObject so, string path, bool value)
        {
            var p = so.FindProperty(path);
            if (p == null || p.boolValue == value) return false;
            p.boolValue = value;
            return true;
        }
    }
}
