// The XR build's editor entry (AR02, 2026-11-30). Lives in the adapter package, so it exists only in a project
// that has the Rokid SDK: the staged Android XR workspace (Tools\xr\prepare_xr_stage.ps1), never the PC game.
//
//   Prepare   the Android settings the SDK asks for, the XR settings with the OpenXR loader and the Rokid
//             features (the steps that worked in the probe project of AR01), the XR launch scene
//   BuildApk  the APK from that scene
// Batch:
//   Unity.exe -batchmode -nographics -quit -projectPath <stage>\UnityProject -executeMethod BeyondSight.XR.Editor.XRStageSetup.Prepare  -logFile <log>
//   Unity.exe -batchmode -nographics -quit -projectPath <stage>\UnityProject -executeMethod BeyondSight.XR.Editor.XRStageSetup.BuildApk -logFile <log>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace BeyondSight.XR.Editor
{
    public static class XRStageSetup
    {
        public const string ScenePath = "Assets/_Game/Scenes/XRLaunch.unity";
        public const string PackageName = "com.beyondsight.game";
        public const string VersionName = "0.3.4-static-pointer-test";
        public const int VersionCode = 7;
        /// <summary>The SDK's own switch between its two native libraries (com.rokid.xr.unity Runtime/ApiConstants.cs).</summary>
        public const string RokidOpenXRDefine = "USE_ROKID_OPENXR";
        /// <summary>What the spatial markers are drawn with (SpatialBattlefieldView.MakeMaterials).</summary>
        public const string MarkerShaderName = "Universal Render Pipeline/Unlit";

        [MenuItem("BeyondSight/XR/Prepare the Android XR build")]
        public static void Prepare()
        {
            Configure();
            BuildScene();
            Debug.Log("[XRSTAGE] prepared: " + ScenePath + " package " + PackageName);
        }

        /// <summary>The settings Rokid's UXR 3.0.3 asks of a project, and the XR loader with the Rokid features.</summary>
        public static void Configure()
        {
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, PackageName);
            // The device builds of 2026-12-01. The code rises with every build: 1 was the first APK of AR02, 2 the first
            // candidate of AR03, 3 its candidate (the first on a device), 4 and 5 the bootstrap fixes after that device
            // test (4: the window setup and the SDK's define; 5: the markers' shader); 6 is the build with the Station Pro's controller
            // in place of the hands (AR03-H2).
            PlayerSettings.bundleVersion = VersionName;
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel28;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            // The SDK's touch module sets the screen to portrait on start (RKTouchInput); the app is declared the same way.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.Android.forceInternetPermission = true;   // asked for by Rokid's environment fix
            PlayerSettings.Android.optimizedFramePacing = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            SetActiveInputHandler(2);   // Both: the game reads the legacy Input, the SDK registers Input System layouts
            // The SDK's C# layer names its native library by this define: with it every call goes to rokid_openxr_api,
            // the library of com.rokid.openxr that is in the APK; without it to GfxPluginRokidXRLoader, which no build of
            // this project has. The SDK adds the define itself only when that package lies as a folder under Packages/
            // (com.rokid.openxr Editor/DefineMacroOnImport.cs); here it is a registry dependency, so it is set here. On
            // the device of 2026-12-01 every native call of the SDK threw DllNotFoundException — about four thousand
            // log lines a second.
            var androidTarget = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildTargetGroup.Android);
            string androidDefines = PlayerSettings.GetScriptingDefineSymbols(androidTarget);
            if (!androidDefines.Split(';').Any(d => d.Trim() == RokidOpenXRDefine))
                PlayerSettings.SetScriptingDefineSymbols(androidTarget, (androidDefines.Length == 0 ? "" : androidDefines + ";") + RokidOpenXRDefine);

            // The markers of the spatial battlefield are made at run time from the pipeline's Unlit
            // (SpatialBattlefieldView.MakeMaterials). No material of this project uses it, so a build leaves it out
            // unless it is among the always included shaders; on the device of 2026-12-01 Shader.Find gave null there.
            // The view now falls back to Sprites/Default; this keeps the shader it was drawn with on the PC.
            UnityEngine.Object[] graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            Shader unlitShader = Shader.Find(MarkerShaderName);
            if (graphics != null && graphics.Length > 0 && unlitShader != null)
            {
                var so = new SerializedObject(graphics[0]);
                var always = so.FindProperty("m_AlwaysIncludedShaders");
                if (always != null)
                {
                    bool listed = false;
                    for (int i = 0; i < always.arraySize; i++) if (always.GetArrayElementAtIndex(i).objectReferenceValue == unlitShader) listed = true;
                    if (!listed)
                    {
                        always.arraySize++;
                        always.GetArrayElementAtIndex(always.arraySize - 1).objectReferenceValue = unlitShader;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    Debug.Log("[XRSTAGE] always included shaders: " + always.arraySize + ", the pipeline's Unlit " + (listed ? "was" : "is now") + " among them");
                }
                else Debug.LogWarning("[XRSTAGE] no always included shaders list in the graphics settings; the markers will be drawn with Sprites/Default");
            }

            // ---- XR plug-in management for Android: the per-platform settings object, on disk and registered ----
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
            if (manager == null) throw new InvalidOperationException("[XRSTAGE] no XRManagerSettings for Android");
            Directory.CreateDirectory("Assets/XR/Settings");
            // The loader asset is made here and its assignment hook is called for Android: that makes the OpenXR
            // settings of the target. (XRPackageMetadataStore.AssignLoader answered false in batch mode in AR01.)
            const string loaderPath = "Assets/XR/Settings/Open XR Loader.asset";
            var loader = AssetDatabase.LoadAssetAtPath<XRLoader>(loaderPath);
            if (loader == null)
            {
                Assembly openxr = Assembly.Load("Unity.XR.OpenXR");
                Type loaderType = openxr.GetType("UnityEngine.XR.OpenXR.OpenXRLoader");
                loader = ScriptableObject.CreateInstance(loaderType) as XRLoader;
                if (loader == null) throw new InvalidOperationException("[XRSTAGE] the OpenXR loader could not be made");
                AssetDatabase.CreateAsset(loader, loaderPath);
            }
            MethodInfo hook = loader.GetType().GetMethod("WasAssignedToBuildTarget", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (hook != null) hook.Invoke(loader, new object[] { BuildTargetGroup.Android });
            if (!manager.TrySetLoaders(new List<XRLoader> { loader })) throw new InvalidOperationException("[XRSTAGE] the OpenXR loader could not be assigned to Android");
            // XR Plug-in Management starts the loader itself at startup (what the SDK's rig expects); the game's
            // XRSessionController then only watches and reports (XRSdk/.../XRSessionController.cs).
            manager.automaticLoading = true;
            manager.automaticRunning = true;
            EditorUtility.SetDirty(manager);

            // ---- OpenXR features: the OpenXR package settings are an editor type that is not public ----
            Assembly openxrEditor = Assembly.Load("Unity.XR.OpenXR.Editor");
            Type packageType = openxrEditor.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings");
            MethodInfo getOrCreate = packageType.GetMethod("GetOrCreateInstance", BindingFlags.Public | BindingFlags.Static);
            object package = getOrCreate.Invoke(null, null);
            OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null) throw new InvalidOperationException("[XRSTAGE] no OpenXR settings for Android");
            MethodInfo refresh = packageType.GetMethod("UnityEngine.XR.OpenXR.IPackageSettings.RefreshFeatureSets", BindingFlags.Instance | BindingFlags.NonPublic);
            if (refresh != null) refresh.Invoke(package, null);

            // What a Station Pro plays with: Rokid's features except the two of hand tracking, and not Unity's HandTracking
            // (the subsystem the hand features read). The game has no hands since AR03-H2 (2026-12-01): the Station's 3DoF
            // controller is its pointer, through RokidControllerProfile. OpenXRFeature has no id member: the id is the
            // FeatureId of the subclass.
            Func<OpenXRSettings, List<string>> decide = s =>
            {
                var l = new List<string>();
                foreach (OpenXRFeature f in s.GetFeatures<OpenXRFeature>())
                {
                    string featureName = f.GetType().Name;
                    bool rokid = featureName.IndexOf("Rokid", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hand = featureName.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool want = rokid && !hand;
                    f.enabled = want;
                    l.Add((want ? "ON  " : "off ") + f.GetType().Name);
                }
                return l;
            };
            var lines = decide(settings);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            // Decided again on what was saved: XR Hands adds its HandTracking to the settings on the first save.
            OpenXRSettings saved = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            lines = saved != null ? decide(saved) : lines;
            AssetDatabase.SaveAssets();
            Debug.Log("[XRSTAGE] loader: " + loader.GetType().FullName + "\n[XRSTAGE] features (" + lines.Count + "):\n  " + string.Join("\n  ", lines));
        }

        static void SetActiveInputHandler(int value)
        {
            // The player settings as a serialized object: PlayerSettings has no public getter for them.
            var settings = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
            if (settings == null) throw new InvalidOperationException("[XRSTAGE] the player settings could not be reached");
            var so = new SerializedObject(settings);
            SerializedProperty p = so.FindProperty("activeInputHandler");
            if (p == null) throw new InvalidOperationException("[XRSTAGE] activeInputHandler was not found in the player settings");
            p.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The launch scene: one object, the XR boot. Everything else is made at run time.</summary>
        public static void BuildScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var boot = new GameObject("BeyondSightXrBoot");
            boot.AddComponent<BeyondSight.XR.BeyondSightXrBoot>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            int roots = scene.GetRootGameObjects().Length;
            Debug.Log("[XRSTAGE] scene saved: " + ScenePath + " root objects=" + roots);
            if (roots != 1) throw new InvalidOperationException("[XRSTAGE] XRLaunch.unity must hold exactly one object, the boot");
        }

        [MenuItem("BeyondSight/XR/Build the Android XR APK")]
        public static void BuildApk()
        {
            string name = Environment.GetEnvironmentVariable("BS_XR_BUILD_NAME");
            if (string.IsNullOrEmpty(name)) name = "xr";
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repo, "Builds", "Android", name);
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            if (!File.Exists(ScenePath)) BuildScene();
            bool development = Environment.GetEnvironmentVariable("BS_XR_DEV") == "1";
            Directory.CreateDirectory(outDir);
            string apk = Path.Combine(outDir, "BeyondSight.apk");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apk,
                target = BuildTarget.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
            });
            var s = report.summary;
            if (s.result != BuildResult.Succeeded) throw new Exception("APK build failed: " + s.result + ", errors=" + s.totalErrors);
            string info = "utc=" + DateTime.UtcNow.ToString("O") + "\nunity=" + Application.unityVersion + "\nscene=" + ScenePath +
                          "\napk=" + apk + "\nsize=" + s.totalSize + "\nerrors=" + s.totalErrors + " warnings=" + s.totalWarnings +
                          "\npackage=" + PackageName + " version=" + PlayerSettings.bundleVersion + " (" + PlayerSettings.Android.bundleVersionCode + ")" +
                          "\nminSdk=" + PlayerSettings.Android.minSdkVersion + " arch=" + PlayerSettings.Android.targetArchitectures +
                          " backend=" + PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) + " development=" + (development ? 1 : 0) +
                          "\ngit_sha=" + (Environment.GetEnvironmentVariable("BS_XR_COMMIT") ?? "unknown") + "\n";
            File.WriteAllText(Path.Combine(outDir, "BUILD_INFO.txt"), info);
            Debug.Log("[XRSTAGE] apk ok size=" + s.totalSize + " errors=" + s.totalErrors + " out=" + apk);
        }
    }
}
