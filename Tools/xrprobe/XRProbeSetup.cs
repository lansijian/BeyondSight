// Probe-only build entry: configures this project the way Rokid's own "Project Environment Fix" requires,
// enables the Rokid OpenXR features for Android, makes one minimal XR scene and builds an APK from it.
// Batch: Unity.exe -batchmode -nographics -quit -projectPath <probe> -executeMethod XRProbeSetup.Configure -logFile <log>
//        Unity.exe -batchmode -nographics -quit -projectPath <probe> -executeMethod XRProbeSetup.BuildApk -logFile <log>
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

public static class XRProbeSetup
{
    public const string ScenePath = "Assets/XRProbe/XRMin.unity";
    public const string RigPrefab = "Packages/com.rokid.xr.unity/Runtime/Resources/Prefabs/BaseSetting/RKCameraRig.prefab";
    const string Report = "Builds/Android/xr-probe-report.txt";

    [MenuItem("XRProbe/1 Configure")]
    public static void Configure()
    {
        // --- the Android settings Rokid's UXREnvFix enforces (com.rokid.openxr/Editor/UXREnvFix.cs, 3.0.3) ---
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel28;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.Android.optimizedFramePacing = false;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.beyondsight.xrprobe");
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.Android.bundleVersionCode = 1;
        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        // --- URP 14.0.12 asset, as the game uses ---
        const string dir = "Assets/XRProbe";
        Directory.CreateDirectory(dir);
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(dir + "/URP_Renderer.asset");
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, dir + "/URP_Renderer.asset");
        }
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(dir + "/URP_Asset.asset");
        if (urp == null)
        {
            urp = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(urp, dir + "/URP_Asset.asset");
        }
        GraphicsSettings.defaultRenderPipeline = urp;
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urp;
        }
        Debug.Log("[XRPROBE] URP asset assigned: " + urp.name + " colorSpace=" + PlayerSettings.colorSpace);

        // --- XR plug-in management for Android only: OpenXR loader ---
        // The per-platform settings object has to be an asset on disk and registered in EditorBuildSettings before
        // anything is made in it (the way XRGeneralSettingsPerBuildTarget.CreateAssetSynchronized does it): an
        // object that is only in memory makes CreateDefaultSettingsForBuildTarget fail an assertion and the editor die.
        XRGeneralSettingsPerBuildTarget perTarget;
        if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(XRGeneralSettings.k_SettingsKey, out perTarget) || perTarget == null)
        {
            string existing = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            perTarget = existing != null ? AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(existing) : null;
            if (perTarget == null)
            {
                Directory.CreateDirectory("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                AssetDatabase.SaveAssets();
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
        }
        perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        var manager = perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        if (manager == null) { Debug.LogError("[XRPROBE] no XRManagerSettings for Android"); return; }
        // The loader asset is made here, and the loader's own assignment hook (what XR Plug-in Management calls when
        // a loader is ticked for a platform) is called on it for Android: that makes the OpenXR settings of that
        // target. XRPackageMetadataStore.AssignLoader does the same but answered false in batch mode here.
        Directory.CreateDirectory("Assets/XR/Settings");
        // The OpenXR assemblies do not reference themselves into script assemblies (autoReferenced is off): the
        // loader's type is found in the loaded assemblies instead of being named in code.
        System.Type loaderType = null;
        System.Reflection.Assembly openxrAssembly = null;
        try { openxrAssembly = System.Reflection.Assembly.Load("Unity.XR.OpenXR"); } catch (System.Exception e) { Debug.Log("[XRPROBE] Assembly.Load(Unity.XR.OpenXR): " + e.Message); }
        if (openxrAssembly != null) loaderType = openxrAssembly.GetType("UnityEngine.XR.OpenXR.OpenXRLoader");
        var loader = loaderType == null ? null : ScriptableObject.CreateInstance(loaderType) as XRLoader;
        if (loader == null) { Debug.LogError("[XRPROBE] could not make the OpenXR loader"); return; }
        AssetDatabase.CreateAsset(loader, "Assets/XR/Settings/Open XR Loader.asset");
        var hook = loader.GetType().GetMethod("WasAssignedToBuildTarget", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (hook == null) { Debug.LogError("[XRPROBE] the loader has no assignment hook"); return; }
        hook.Invoke(loader, new object[] { BuildTargetGroup.Android });
        if (!manager.TrySetLoaders(new List<XRLoader> { loader }))
        {
            Debug.LogError("[XRPROBE] TrySetLoaders(OpenXR) failed");
            return;
        }
        manager.automaticLoading = true;   // "Initialize XR on Startup"
        manager.automaticRunning = true;
        EditorUtility.SetDirty(manager);
        Debug.Log("[XRPROBE] loaders assigned: " + string.Join(", ", manager.activeLoaders.Select(l => l == null ? "null" : l.GetType().FullName)));
        var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);

        // --- OpenXR features for Android: Rokid's four, and Unity's hand tracking subsystem the aim feature reads ---
        // The OpenXR package keeps its settings in an asset of its own (OpenXRPackageSettings, an editor type that
        // is not public): it is asked to make itself, as the Plug-in Management window does.
        System.Reflection.Assembly openxrEditor = null;
        try { openxrEditor = System.Reflection.Assembly.Load("Unity.XR.OpenXR.Editor"); } catch (System.Exception e) { Debug.Log("[XRPROBE] Assembly.Load(Unity.XR.OpenXR.Editor): " + e.Message); }
        var packageType = openxrEditor == null ? null : openxrEditor.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings");
        var getOrCreate = packageType == null ? null : packageType.GetMethod("GetOrCreateInstance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (getOrCreate != null) getOrCreate.Invoke(null, null);
        Debug.Log("[XRPROBE] OpenXR package settings: " + (getOrCreate != null ? "made or found" : "creator not found"));
        var openxrSettings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (openxrSettings == null) { Debug.LogError("[XRPROBE] no OpenXRSettings for Android"); return; }
        // The features of a target are put into its settings by the package's own RefreshFeatureSets (an explicit
        // interface member, so by name): a freshly made settings object holds none until it has run.
        var refresh = packageType == null ? null : packageType.GetMethod("UnityEngine.XR.OpenXR.IPackageSettings.RefreshFeatureSets",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        object package = getOrCreate != null ? getOrCreate.Invoke(null, null) : null;
        if (refresh != null && package != null) refresh.Invoke(package, null);
        Debug.Log("[XRPROBE] feature sets refreshed: " + (refresh != null));
        var lines = new List<string>();
        foreach (var f in openxrSettings.GetFeatures<OpenXRFeature>())
        {
            // OpenXRFeature has no id member of its own: the id is the FeatureId attribute of the subclass, the
            // shown name is the asset's name (Rokid's four are the features whose class is Rokid's).
            bool rokid = f.GetType().Name.IndexOf("Rokid", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool want = rokid || f.GetType().Name == "HandTracking";   // "Hand Tracking Subsystem": XRHandSubsystem, which the aim feature reads
            f.enabled = want;
            lines.Add((want ? "ON  " : "off ") + f.GetType().Name + " (" + f.name + ")");
        }
        EditorUtility.SetDirty(openxrSettings);
        Debug.Log("[XRPROBE] OpenXR features:\n  " + string.Join("\n  ", lines));

        // Standalone (the PC editor) must not start any XR runtime.
        var standalone = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (standalone != null && standalone.Manager != null && standalone.Manager.activeLoaders.Count > 0)
        {
            standalone.Manager.TrySetLoaders(new List<XRLoader>());
            EditorUtility.SetDirty(standalone.Manager);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[XRPROBE] configure done");
    }

    public static void Prepare()
    {
        Configure();
        MakeScene();
    }

    [MenuItem("XRProbe/2 Make scene")]
    public static void MakeScene()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (var go in scene.GetRootGameObjects()) Object.DestroyImmediate(go);   // no default camera, light or audio listener
        var rig = PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefab)) as GameObject;
        if (rig == null) { Debug.LogError("[XRPROBE] rig prefab missing: " + RigPrefab); return; }
        rig.name = "RKCameraRig";
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.name = "Ground"; ground.transform.localScale = Vector3.one * 0.4f;
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.name = "Cube"; cube.transform.position = new Vector3(0f, 0.15f, 1.2f);
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); mat.color = new Color(0.85f, 0.55f, 0.2f);
        cube.GetComponent<MeshRenderer>().sharedMaterial = mat; ground.GetComponent<MeshRenderer>().sharedMaterial = null;
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Debug.Log("[XRPROBE] scene saved: " + ScenePath + " root objects=" + scene.GetRootGameObjects().Length);
    }

    [MenuItem("XRProbe/3 Build APK")]
    public static void BuildApk()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        if (!File.Exists(ScenePath)) MakeScene();
        Directory.CreateDirectory("Builds/Android/xr-probe");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/Android/xr-probe/beyondsight-xr-probe.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        var s = report.summary;
        File.WriteAllText(Report, $"result={s.result}\nerrors={s.totalErrors}\nwarnings={s.totalWarnings}\nsize={s.totalSize}\nunity={Application.unityVersion}\n" +
            $"sdk={PlayerSettings.Android.minSdkVersion} arch={PlayerSettings.Android.targetArchitectures} backend={PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android)}\n");
        Debug.Log($"[XRPROBE] build result={s.result} errors={s.totalErrors} size={s.totalSize}");
        if (s.result != BuildResult.Succeeded) throw new System.Exception("APK build failed: " + s.result);
    }
}
