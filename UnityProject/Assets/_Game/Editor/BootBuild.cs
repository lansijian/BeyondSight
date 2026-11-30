// Production build entry. Builds the PC Player from the empty boot scene.
//
// Contract:
//   1. Boot.unity must contain zero root GameObjects. The build fails otherwise.
//   2. Content is created at runtime. Scenes do not hold lights, canvases, or prefabs.
//   3. Output goes under <repo>/Builds/PC/<name>. Nothing is written to other projects.
//   4. Shaders are not pinned here. Runtime shader lookups must be justified, and
//      URP Lit/Unlit are never added to Always Included Shaders.
//
// Batch usage:
//   Unity.exe -batchmode -nographics -quit -projectPath <proj> -logFile <log>
//     -executeMethod BeyondSight.EditorTools.BootBuild.BuildPlayer -bsBuildName <name>
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.EditorTools
{
    public static class BootBuild
    {
        public const string BootScene = "Assets/_Game/Scenes/Boot.unity";

        [MenuItem("BeyondSight/Create Empty Boot Scene")]
        public static void CreateEmptyBootScene()
        {
            Directory.CreateDirectory("Assets/_Game/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(go);
            EditorSceneManager.SaveScene(scene, BootScene);
            Debug.Log($"[BOOTBUILD] empty boot scene saved: {BootScene}");
        }

        public static void VerifyBootScene()
        {
            var scene = EditorSceneManager.OpenScene(BootScene, OpenSceneMode.Single);
            int n = scene.GetRootGameObjects().Length;
            Debug.Log($"[BOOTBUILD] verify: root objects in Boot.unity = {n}");
            if (n != 0)
                throw new Exception($"Boot.unity must be empty, found {n} root objects.");
        }

        // Shader stripping keeps the fog shader variants only if a scene of the build has fog switched on. The look
        // pass turns fog on at run time (BootEntry.Host.ApplyLook), so the object-free Boot scene carries the switch.
        static void KeepFogVariants(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            if (RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.006f;
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BOOTBUILD] fog switch stored in the Boot scene (keeps the fog shader variants in the build)");
        }

        public static void BuildPlayer()
        {
            // The Android entry (BuildAndroid, below) switches the editor's platform; a Windows Player is made from
            // the Windows platform. This does nothing when it already is.
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
            string name = ArgValue("-bsBuildName", "PC_Golden");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repo, "Builds", "PC", name);

            // -bsScene lets a probe build a content scene. The default stays the empty Boot scene.
            string scene = ArgValue("-bsScene", BootScene);
            if (scene == BootScene)
            {
                if (!File.Exists(BootScene)) CreateEmptyBootScene();
                KeepFogVariants(BootScene);
                VerifyBootScene();
            }
            else
            {
                Debug.LogWarning($"[BOOTBUILD] content-scene build (probe): {scene}");
            }
            // A new material role in the table gets its asset; the look pass depends on renderer assets
            // (post-processing, ambient occlusion, HDR grading).
            MaterialBuilder.EnsureAll();
            LookSetup.Apply();

            Directory.CreateDirectory(outDir);
            string exe = Path.Combine(outDir, "BeyondSight.exe");
            // -bsDevBuild 1 (Tools\unity_build.ps1 -Dev): a development Player, for measurement only. It links the
            // profiler, so the allocation counter moves in it; its frame times are not comparable with a release
            // build's, and it is never the build to hand to a playtester (2026-11-26). The Player knows itself
            // (Debug.isDebugBuild) and says so in every capture's metadata.
            bool development = ArgValue("-bsDevBuild", "0") == "1";
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = exe,
                target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            if (development) File.WriteAllText(Path.Combine(outDir, "DEVELOPMENT_BUILD.txt"),
                "This is a development Player: built with -Dev for measurement (the profiler's allocation counter).\n" +
                "Its frame times are not comparable with release builds. Do not hand it to a playtester.\n");
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            if (s.result != BuildResult.Succeeded)
                throw new Exception($"Player build failed: {s.result}, errors={s.totalErrors}");

            // BUILD_INFO.txt keeps its original five lines. build_info.txt is the same text; the Player's ShotRunner
            // reads it so every capture can name the commit it was built from (older probes all said build_info=missing).
            string sha = Git(repo, "rev-parse HEAD");
            string dirty = Git(repo, "status --porcelain");
            int dirtyCount = 0;
            if (dirty != null) foreach (var l in dirty.Split('\n')) if (l.Trim().Length > 0) dirtyCount++;
            string info = $"utc={DateTime.UtcNow:O}\nunity={Application.unityVersion}\nscene={scene}\n" +
                          $"exe={exe}\nsize={s.totalSize}\n" +
                          $"git_sha={sha ?? "unknown"}\ngit_dirty={(dirty != null ? dirtyCount.ToString() : "unknown")}\n";
            File.WriteAllText(Path.Combine(outDir, "BUILD_INFO.txt"), info);
            File.WriteAllText(Path.Combine(outDir, "build_info.txt"), info);
            Debug.Log($"[BOOTBUILD] ok size={s.totalSize} out={exe} git_sha={sha ?? "unknown"} git_dirty={dirtyCount}");
        }

        /// <summary>
        /// Android build (AR01, 2026-11-30): the same empty Boot scene, and the settings Rokid's UXR SDK 3.0.3 asks
        /// of a project (com.rokid.openxr/Editor/UXREnvFix.cs: Android API 28 or later, ARM64 only; its own fixer
        /// also sets IL2CPP and OpenGL ES 3). The XR runtime is not in the game yet, so this is the PC battle as an
        /// Android app, made to prove the build chain; the XR adapter (XRSdk/) and a device launch come with AR02.
        /// Batch: Unity.exe -batchmode -nographics -quit -projectPath &lt;proj&gt; -logFile &lt;log&gt;
        ///          -executeMethod BeyondSight.EditorTools.BootBuild.BuildAndroid -bsBuildName &lt;name&gt; [-bsDevBuild 1]
        /// </summary>
        public static void BuildAndroid()
        {
            string name = ArgValue("-bsBuildName", "Android");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.Combine(repo, "Builds", "Android", name);

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.beyondsight.game");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel28;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.Android.forceInternetPermission = true;   // asked for by Rokid's environment fix
            PlayerSettings.Android.optimizedFramePacing = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            if (!File.Exists(BootScene)) CreateEmptyBootScene();
            KeepFogVariants(BootScene);
            VerifyBootScene();
            MaterialBuilder.EnsureAll();
            LookSetup.Apply();

            Directory.CreateDirectory(outDir);
            string apk = Path.Combine(outDir, "BeyondSight.apk");
            bool development = ArgValue("-bsDevBuild", "0") == "1";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { BootScene },
                locationPathName = apk,
                target = BuildTarget.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
            });
            var s = report.summary;
            if (s.result != BuildResult.Succeeded)
                throw new Exception($"Android build failed: {s.result}, errors={s.totalErrors}");
            string sha = Git(repo, "rev-parse HEAD");
            string info = "utc=" + DateTime.UtcNow.ToString("O") + "\nunity=" + Application.unityVersion + "\nscene=" + BootScene +
                          "\napk=" + apk + "\nsize=" + s.totalSize +
                          "\npackage=com.beyondsight.game version=" + PlayerSettings.bundleVersion + " (" + PlayerSettings.Android.bundleVersionCode + ")" +
                          "\nminSdk=" + PlayerSettings.Android.minSdkVersion + " arch=" + PlayerSettings.Android.targetArchitectures +
                          " backend=" + PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) + " development=" + (development ? 1 : 0) +
                          "\ngit_sha=" + (sha ?? "unknown") + "\n";
            File.WriteAllText(Path.Combine(outDir, "BUILD_INFO.txt"), info);
            Debug.Log($"[BOOTBUILD] android ok size={s.totalSize} out={apk} git_sha={sha ?? "unknown"}");
        }

        // Git is optional here: without it the build still succeeds and only reports git_sha=unknown.
        static string Git(string repo, string args)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = "-c safe.directory=* -C \"" + repo + "\" " + args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(15000)) return null;
                    return p.ExitCode == 0 ? output.Trim() : null;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BOOTBUILD] git {args} failed: {e.Message}");
                return null;
            }
        }

        static string ArgValue(string key, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == key) return args[i + 1];
            return fallback;
        }
    }
}
