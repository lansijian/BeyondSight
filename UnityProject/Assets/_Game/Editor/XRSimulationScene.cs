// Makes the simulation scene (2026-11-30, AR01): XRSimulation.unity, with one object that carries XRSimulationBoot.
// Batch: Unity.exe -batchmode -nographics -quit -projectPath <proj> -executeMethod BeyondSight.EditorTools.XRSimulationScene.Create -logFile <log>
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeyondSight.EditorTools
{
    public static class XRSimulationScene
    {
        public const string ScenePath = "Assets/_Game/Scenes/XRSimulation.unity";

        [MenuItem("BeyondSight/Create XRSimulation Scene")]
        public static void Create()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var boot = new GameObject("XRSimulationBoot");
            boot.AddComponent<BeyondSight.Boot.XRSimulationBoot>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            int roots = scene.GetRootGameObjects().Length;
            Debug.Log($"[XRSIM] scene saved: {ScenePath} root objects={roots} (XRSimulationBoot only)");
            if (roots != 1) throw new System.Exception("XRSimulation.unity must hold exactly one object, the boot.");
        }
    }
}
