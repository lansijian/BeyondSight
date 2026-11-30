// Creates the pipeline-test assets: a URP/Lit material (Resources) and a content-bearing
// scene (Assets/_Game/Scenes/Test_Content.unity). Used only to probe whether a normal scene
// survives a Player build on this editor (legacy docs reported level0 corruption).
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BeyondSight.Boot;

namespace BeyondSight.EditorTools
{
    public static class PipelineProbeAssets
    {
        public const string TestScene = "Assets/_Game/Scenes/Test_Content.unity";

        public static void Create()
        {
            Directory.CreateDirectory("Assets/_Game/Resources/Materials");
            var matPath = "Assets/_Game/Resources/Materials/TestLit.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", new Color(0.72f, 0.68f, 0.6f));
                AssetDatabase.CreateAsset(mat, matPath);
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0, 9, -14);
            camGo.transform.rotation = Quaternion.Euler(30, 0, 0);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.45f, 0.58f, 0.72f);
            camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(4, 1, 4);
            ground.GetComponent<Renderer>().sharedMaterial = mat;
            for (int i = 0; i < 3; i++)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.transform.position = new Vector3(-4 + i * 4, 1f, 2 + i);
                c.transform.localScale = new Vector3(2, 2 + i, 2);
                c.GetComponent<Renderer>().sharedMaterial = mat;
            }
            new GameObject("ShotRunner").AddComponent<ShotRunner>();
            EditorSceneManager.SaveScene(scene, TestScene);
            AssetDatabase.SaveAssets();
            Debug.Log("[PROBE] created " + TestScene + " roots=" + scene.GetRootGameObjects().Length);
        }
    }
}
