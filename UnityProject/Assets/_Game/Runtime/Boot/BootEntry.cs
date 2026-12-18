// Runtime entry. The Boot scene is empty; everything is created here.
using BeyondSight.Core.Rules;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeyondSight.Boot
{
    public static class BootEntry
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (Object.FindObjectOfType<ShotRunner>() != null) return; // probe scene already carries one
            StartGame();
        }

        /// <summary>
        /// Makes the game: the host object that owns the camera and, with it, the battle (AR01, 2026-11-30).
        /// The Player calls it from Start, once, after the first scene. A test calls it in play mode after
        /// ending the game that entering play mode made, with the launch mode it wants set from inside play
        /// mode. Never two games at once.
        /// </summary>
        public static void StartGame()
        {
            if (Object.FindObjectOfType<Host>() != null) return;
            var go = new GameObject("BeyondSight.Host");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Host>();
        }
    }

    public sealed class Host : MonoBehaviour
    {
        Camera _cam;
        Light _sun;
        string _sunDir = "-38,42";
        bool _classic;                    // -bsLook classic: every value of the look before the lighting study of 2026-11-26

        /// <summary>A default of the look: the study's value, or the one before it under -bsLook classic.</summary>
        float Dflt(float studied, float before) => _classic ? before : studied;
        Color Dflt(Color studied, Color before) => _classic ? before : studied;
        string _renderSwitches = "";       // what ApplyRenderSwitches did, for the capture metadata
        float _skyExposure, _ambient, _probeIntensity, _fogDensity, _postExposure, _contrast, _saturation, _temperature;
        Color _fogColor, _sunColor;
        string _ambientMode, _aoText, _tintText, _stoneDetailText;    // lighting study (2026-11-26): what -bsTrilight, -bsAO and -bsTint set, for the metadata
        Vector4 _smhShadows, _smhHighlights;   // as sent to ShadowsMidtonesHighlights: rgb = tint, w = push (always 0)
        bool _postOn = true, _aoOn = true;   // -bsPost 0 / -bsAO 0 switch them off for a look comparison
        bool _bloomOn;                       // the bloom of the look (2026-11-29): off under -bsLook classic and with -bsBloom 0
        bool _vignetteOn;                    // the vignette of the look (2026-11-30): off under -bsLook classic and with -bsVignette 0

        // The scene is assembled at runtime, so there is no baked reflection data. One realtime probe renders the
        // sky (and nearby geometry) once; metals (bronze, gold) take their look from it. Re-render after the world changes.
        // -bsReflScene 1 (2026-11-26) lets the probe render the scene around it as well as the sky: the stone of the
        // plaza below, the clouds and rocks around, so that bronze reflects the island it stands on. It is asked for
        // in the first frame (Q149) and rendered with the frames after it, so a still reflection costs one cubemap.
        ReflectionProbe _probe;
        bool _sceneRefl;

        IEnumerator Start()
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.position = new Vector3(0f, 12f, 4f);
            _probe = go.AddComponent<ReflectionProbe>();
            _probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            _probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            _probe.resolution = LaunchContext.HasSpatialInput ? 128 : 256;
            _probe.size = new Vector3(260f, 120f, 260f);
            _probe.boxProjection = false;
            _probeIntensity = Num("-bsRefl", 1.0f);
            _probe.intensity = _probeIntensity;
            _probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox;
            _sceneRefl = !LaunchContext.HasSpatialInput && ShotRunner.Arg("-bsReflScene") != "0" && ShotRunner.Arg("-bsLook") != "classic";   // on by default; "-bsReflScene 0": sky only
            _probe.cullingMask = _sceneRefl ? ~0 : 0;   // default: sky only, keep self-reflection and flicker out
            _probe.farClipPlane = _sceneRefl ? 170f : 10f;
            // Asked for before the first frame is drawn (Q149, 2026-11-28). Until then it was asked for on the second
            // frame, and the frames before the probe had anything to show drew every metal near-black: the towers and
            // the gate frames came out black for the first two frames after the black of loading, then snapped to
            // bronze (Evidence/Q148_hash1x/first_frame.png against Q147_thr_defb/idle.png). The world was built in
            // Awake, so the probe can be asked for here; the opening frames are covered until it is there
            // (OpeningCovered, BattleController.DrawOpeningCover).
            _probe.RenderProbe();
            Debug.Log("[HOST] reflection probe asked for: " + (_sceneRefl ? "sky and scene" : "sky only") + " at " + Time.frameCount);
            yield return null;
            yield return null;
            yield return null;
            Debug.Log("[HOST] reflection probe: texture " + (_probe.realtimeTexture != null ? "there" : "missing") + " at " + Time.frameCount);
        }

        /// <summary>
        /// True while the opening frames are covered (the first three): the interface is drawn under the cover, so what
        /// it costs the first time is paid as before, but nothing of the scene is shown before its metals have their
        /// reflections. See BattleController.DrawOpeningCover.
        /// </summary>
        public static bool OpeningCovered => Time.frameCount <= 3;

        /// <summary>
        /// -bsAO "intensity,radius" (2026-11-26): the strength and reach (metres) of the screen-space ambient
        /// occlusion for this launch. The values live in the renderer feature's settings object, which URP 14 keeps
        /// internal, so they are read and written by reflection; the feature is then created again so that its
        /// pass takes them. Returns what the values were and are, as text for the log. Nothing is changed when the
        /// argument is absent or "-bsAO 0".
        /// </summary>
        static string SetAmbientOcclusion(string spec)
        {
            string[] p = spec.Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length < 2 || !float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out var intensity) ||
                !float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out var radius)) return "-bsAO expects \"intensity,radius\"; kept";
            var report = new System.Text.StringBuilder();
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            foreach (var feature in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
            {
                bool ao = feature.GetType().Name == "ScreenSpaceAmbientOcclusion" || feature.name.Contains("AmbientOcclusion");
                if (!ao) continue;
                var field = feature.GetType().GetField("m_Settings", any);
                var settings = field != null ? field.GetValue(feature) : null;
                if (settings == null) { report.Append(feature.name + ": settings not found "); continue; }
                var fi = settings.GetType().GetField("Intensity", any);
                var fr = settings.GetType().GetField("Radius", any);
                if (fi == null || fr == null) { report.Append(feature.name + ": Intensity/Radius not found "); continue; }
                report.Append(feature.name).Append(" intensity ").Append(fi.GetValue(settings)).Append(" -> ").Append(intensity)
                      .Append(" radius ").Append(fr.GetValue(settings)).Append(" -> ").Append(radius).Append(' ');
                fi.SetValue(settings, Mathf.Max(0f, intensity));
                fr.SetValue(settings, Mathf.Max(0.01f, radius));
                feature.Create();
                feature.SetActive(true);
            }
            return report.Length > 0 ? report.ToString() : "no ambient occlusion feature found; kept";
        }

            // -bsAO 0 switches the ambient occlusion renderer feature off for this launch (look comparisons). An
            // "-bsAO intensity,radius" sets its strength; without the argument the study's 1.0,0.5 is applied
            // (-bsLook classic leaves the pipeline asset's 0.6,0.45). URP 14
        // keeps the pipeline's renderer data and the live renderer's feature list internal, but the feature
        // assets are loaded objects with a public SetActive, so they are found directly. Returns what was found,
        // as text for the log.
        //
        // Earlier this looked for an internal property "rendererDataList" with NonPublic binding only and found
        // nothing, so every "-bsAO 0" capture of 2026-11-25 still had the feature on (PostQ_D, PostQ_E).
        static string SwitchOffAmbientOcclusion()
        {
            var report = new System.Text.StringBuilder();
            int switched = 0;
            foreach (var feature in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
            {
                bool ao = feature.GetType().Name == "ScreenSpaceAmbientOcclusion" || feature.name.Contains("AmbientOcclusion");
                report.Append(feature.name).Append('(').Append(feature.GetType().Name).Append(" active=").Append(feature.isActive).Append(") ");
                if (!ao) continue;
                feature.SetActive(false);
                report.Append("-> off ");
                switched++;
            }
            string text = "features[" + report + "] switched off=" + switched;
            Debug.Log("[HOST] " + text);
            return text;
        }

        // -bsVol names the grade components to switch on, comma separated: tm (tone mapping), grade (exposure,
        // contrast, saturation), wb (white balance), split (cool shade over warm light), none. Default: all.
        static bool WantVol(string key)
        {
            string v = ShotRunner.Arg("-bsVol");
            if (v == null) return true;
            foreach (var t in v.Split(',')) if (t.Trim() == key) return true;
            return false;
        }

        /// <summary>What renderer features are loaded and which are on: evidence, changes nothing.</summary>
        static string DescribeFeatures()
        {
            var report = new System.Text.StringBuilder();
            foreach (var feature in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
                report.Append(feature.name).Append('(').Append(feature.GetType().Name).Append(" active=").Append(feature.isActive).Append(") ");
            return "renderer features[" + report + "]";
        }

        // -bsMSAA N sets the pipeline's MSAA sample count (1, 2, 4 or 8), -bsHdr 0 switches the pipeline to LDR
        // rendering, -bsGrade ldr to LDR colour grading, -bsCamHdr 0 to a camera without HDR: all four are part
        // of the post-processing investigation and none is the game's default.
        static string ApplyRenderSwitches()
        {
            var urp = GraphicsSettings.renderPipelineAsset as UniversalRenderPipelineAsset;
            if (urp == null) return "no pipeline";
            if (int.TryParse(ShotRunner.Arg("-bsMSAA"), out var samples)) urp.msaaSampleCount = samples;
            // -bsShadowDist <metres> (2026-11-26): how far the sun's shadows reach. A shorter distance gives the same
            // shadow map to less ground, so contact shadows on the field get sharper. Look comparisons only; the
            // default stays the pipeline asset's.
            string shadows = "";
            string shadowDist = ShotRunner.Arg("-bsShadowDist");
            // 85 m since 2026-11-27 (70 before): the camera moved 10 m further back, and with 70 the main hall stood
            // at the far end of the shadows' reach (66-73 m from the camera), where the last cascade fades out.
            if (shadowDist == null && ShotRunner.Arg("-bsLook") != "classic") shadowDist = "85";   // the study's distance; the asset's is 120
            if (float.TryParse(shadowDist, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dist))
            { urp.shadowDistance = Mathf.Max(20f, dist); shadows += " (set by -bsShadowDist or the study's default)"; }
            bool hdr = ShotRunner.Arg("-bsHdr") != "0";
            urp.supportsHDR = hdr;
            string grade = "hdr";
            if (ShotRunner.Arg("-bsGrade") == "ldr")
            {
                // "m_ColorGradingMode" is a private field of the pipeline asset (0 = LDR, 1 = HDR); the renderer
                // hands the mode to its post-processing pass on every setup, so a change here takes effect.
                var field = urp.GetType().GetField("m_ColorGradingMode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (field != null) { field.SetValue(urp, 0); grade = "ldr"; }
                else grade = "ldr? (field not found)";
            }
            return "pipelineHdr=" + hdr + " grading=" + grade + " msaa=" + urp.msaaSampleCount + " shadowDistance=" + urp.shadowDistance.ToString("0") + shadows;
        }

        /// <summary>The level the Player started with, when -bsQuality replaced it for this launch; -1: nothing to put back.</summary>
        int _qualityAtLaunch = -1;

        void OnApplicationQuit()
        {
            // See Awake: the level -bsQuality asked for is for one launch, and the Player must not remember it.
            if (_qualityAtLaunch >= 0 && _qualityAtLaunch < QualitySettings.names.Length)
            {
                QualitySettings.SetQualityLevel(_qualityAtLaunch, false);
                Debug.Log("[HOST] quality level put back to " + _qualityAtLaunch + " (" + QualitySettings.names[_qualityAtLaunch] +
                          ") for the next start: -bsQuality was for this launch only");
            }
        }

        /// <summary>
        /// The quality level the project names for the platform (ProjectSettings, Quality: the per-platform default):
        /// Standalone Ultra (5), Android Medium (2), WebGL High (3). The levels of this project are, from 0, Very Low,
        /// Low, Medium, High, Very High, Ultra. By number, with the last level if there are fewer.
        /// </summary>
        internal static int DefaultQualityLevel()
        {
            int level =
#if UNITY_ANDROID
                2;
#elif UNITY_WEBGL
                3;
#else
                5;
#endif
            return level < QualitySettings.names.Length ? level : QualitySettings.names.Length - 1;
        }

        void Awake()
        {
            // What a player chose is kept and applied (2026-11-29, DisplaySetup): a player's launch reads the choices
            // from the settings file. An evidence launch is managed only with -bsDisplay.
            DisplaySetup.Start();
            // The Player remembers the last quality level it was set to (QualitySettings.SetQualityLevel is kept with
            // the player's other settings), so without more a start opens at whatever an earlier start left. On
            // 2026-11-28/29 one run of an evidence switch made every later start of every build a Medium one
            // (Docs/VERIFICATION_LOG.md 9.54). Since Q164 every start without -bsQuality began at the level the project
            // names for its platform, which also threw away what a player had chosen. From 2026-11-29 a player's launch
            // opens at the level the player chose (DisplaySetup.Start, above), else at that platform level; an evidence
            // launch without -bsQuality begins at the platform level as before; -bsKeepQuality keeps what the Player
            // remembers. Must come before anything that reads the level.
            string quality = ShotRunner.Arg("-bsQuality");
            int before = QualitySettings.GetQualityLevel();
            if (string.IsNullOrEmpty(quality) && !ShotRunner.Has("-bsKeepQuality") && !DisplaySetup.Loaded)
            {
                int wanted = DefaultQualityLevel();
                if (wanted != before)
                {
                    QualitySettings.SetQualityLevel(wanted, false);
                    Debug.Log("[HOST] quality level " + before + " (" + QualitySettings.names[before] + ") was remembered from an earlier start; set to " +
                              wanted + " (" + QualitySettings.names[wanted] + "), the level the project names for this platform");
                }
            }
            // -bsQuality <name or number> (evidence only, Q157): the quality level the game runs at, for the check of the
            // metals and the opening at every level the project has (Very Low to Ultra).
            // A level set this way is for one launch only: the level the Player started with is put back in
            // OnApplicationQuit.
            if (!string.IsNullOrEmpty(quality))
            {
                string[] levels = QualitySettings.names;
                int level = -1;
                for (int i = 0; i < levels.Length; i++) if (levels[i].Equals(quality, System.StringComparison.OrdinalIgnoreCase)) level = i;
                if (level < 0) int.TryParse(quality, out level);
                if (level >= 0 && level < levels.Length)
                {
                    if (level != before) _qualityAtLaunch = before;
                    QualitySettings.SetQualityLevel(level, false);
                    Debug.Log("[HOST] quality level " + level + " (" + levels[level] + ") by -bsQuality");
                }
                else Debug.LogWarning("[HOST] -bsQuality: no level named '" + quality + "'; kept " + QualitySettings.names[QualitySettings.GetQualityLevel()]);
            }
            // The probe that gives the metals their light is a realtime one. The project's three lower quality levels (Very
            // Low, Low, Medium) have realtime reflection probes switched off, and on those levels its texture never
            // came: every metal stayed near-black for the whole game (Evidence/Q157_q0, q1, q2 against q3, q4, q5: the
            // towers 97 and 108 against 124 and 137). They are switched on at every level here (Q158). This changes the
            // running game only, not ProjectSettings. Android's default level is Medium (2): without this, the Rokid
            // device would have shown black metals.
            if (!QualitySettings.realtimeReflectionProbes)
            {
                QualitySettings.realtimeReflectionProbes = true;
                Debug.Log("[HOST] realtime reflection probes switched on at quality level " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " (the level has them off)");
            }
            if (DisplaySetup.Managing)
                Debug.Log("[DISPLAY] " + (DisplaySetup.Loaded ? "a player's launch: the saved choices are applied" : "forced for this launch by -bsDisplay") +
                          " | " + DisplaySetup.Data.Describe() + " | " + DisplaySetup.Describe() + " file=" + (DisplaySetup.Loaded ? GameSettings.Path : "not read"));
            // -bsLook classic (2026-11-26): every value of the look as it was before that day's lighting study:
            // camera A, light from behind the camera, sun 1.15 against a skybox ambient of 0.45, no tone mapping,
            // the sky-only reflection probe and the pipeline's own occlusion and shadow distance. Without it the
            // game opens with the look that came out of the study (OPEN_DECISIONS items 20, 24, 25 and 29): camera
            // B, light from the front left, the stronger sun against a cooler and lower ambient, ACES tone mapping.
            // Any single -bs* argument still overrides its one value on top of either.
            _classic = ShotRunner.Arg("-bsLook") == "classic";
            // A launch that brings its own camera (the XR rig of a device build, the simulator's head: AR02) hands it
            // over through LaunchContext: the game is seen through it and makes no camera of its own.
            AppLaunchMode launch = LaunchConfiguration.Resolve();
            _cam = LaunchContext.HasRig ? LaunchContext.Camera : new GameObject("Camera").AddComponent<Camera>();
            // Post-processing is a per-camera switch in URP: tone mapping and the grade (ApplyLook) need it on.
            var camData = _cam.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = _cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            // It is ON by default since 2026-11-26 (ACES tone mapping with the study's lighting). Until then it was
            // off: with the old lighting it washed the frame out (darkest 1% of pixels lifted from 44 to 84,
            // shadows gone, stone speckled) even with every grade value neutral - Evidence/Look02_*, Look03_post1_*.
            // -bsPost 0 switches it off for a comparison. Under -bsLook classic it is off unless -bsPost 1 asks for
            // it, as it was before (a first version of the switch left it on: Evidence/Look04_Q41_classic).
            _postOn = _classic ? ShotRunner.Arg("-bsPost") == "1" : ShotRunner.Arg("-bsPost") != "0";
            // AR performance (AR03-H2, 2026-12-01): a spatial launch has its own economy — see the sun below.
            if (LaunchContext.HasSpatialInput) _postOn = false;
            camData.renderPostProcessing = _postOn;
            // -bsCamHdr 0: a camera without HDR (the default keeps whatever the renderer allows).
            if (ShotRunner.Arg("-bsCamHdr") == "0") _cam.allowHDR = false;   // URP 14 reads the camera's own flag
            _cam.tag = "MainCamera";
            // Both the bare desktop camera and an SDK rig without its own listener need this.
            var ear = _cam.GetComponent<AudioListener>();
            if (ear == null) ear = _cam.gameObject.AddComponent<AudioListener>();
            foreach (var other in FindObjectsOfType<AudioListener>())
                if (other != ear) other.enabled = false;
            ear.enabled = true;
            Debug.Log("[Audio] camera=" + _cam.name + " active=" + ear.isActiveAndEnabled +
                      " output=" + AudioSettings.outputSampleRate + " mode=" + AudioSettings.speakerMode);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (ShotRunner.Requested && ShotRunner.Has("-bsMixCapture"))
                _cam.gameObject.AddComponent<Battle.MixCapture>();
#endif
            _cam.clearFlags = CameraClearFlags.Skybox;
            _cam.backgroundColor = new Color(0.62f, 0.72f, 0.85f);
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 600f;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            // -bsSunDir "yaw,pitch" says where the light comes from. Default since 2026-11-26: pitch 27, yaw 38, the
            // light comes from the front left, low (OPEN_DECISIONS item 24); -bsLook classic returns to pitch 42,
            // yaw -38, from behind the camera, which stands at -z (Unity yaw: 0 = light travels toward +z).
            float sunYaw = _classic ? -38f : 38f, sunPitch = _classic ? 42f : 27f;
            string sunDir = ShotRunner.Arg("-bsSunDir");
            if (sunDir != null)
            {
                string[] sd = sunDir.Split(',');
                float yaw, pitch;
                if (sd.Length == 2 && float.TryParse(sd[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out yaw) &&
                    float.TryParse(sd[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pitch))
                { sunYaw = yaw; sunPitch = pitch; }
                else Debug.LogWarning("[HOST] -bsSunDir expects \"yaw,pitch\"; keeping the default sun direction");
            }
            _sunDir = sunYaw + "," + sunPitch;
            sun.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0f);
            sun.color = Rgb("-bsSunColor", Dflt(new Color(1.0f, 0.88f, 0.70f), new Color(1.0f, 0.92f, 0.80f)));
            _sunColor = sun.color;
            // The values are those of the lighting study of 2026-11-26 (Evidence/Light01_*, Light02_*, Light03_*;
            // OPEN_DECISIONS item 29): a stronger, warmer sun against a lower, cooler ambient gives the stone its lit
            // and shaded faces. Before that day the defaults were sun 1.15 / ambient 0.45, set on 2026-11-25 after
            // sun 1.9 / ambient 1.0 / sky exposure 1.0 had left 58-67% of the frame clipped white. Every value here
            // keeps the frame under clipping (Tools/py/measure_exposure.py). -bs* arguments override each value.
            sun.intensity = Num("-bsSun", Dflt(1.6f, 1.15f));
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = Num("-bsShadow", Dflt(1.0f, 0.85f));
            // AR performance (AR03-H2, 2026-12-01): on the Station Pro the battle drew 15-17 frames a second with the PC's
            // look (the device's log of versions 4 and 5, gpu 98-99 %). The two per-frame costs that are the PC's and not
            // the game's are left out of a spatial launch only: the sun's shadows and the post-processing of the look (tone
            // mapping, the grade, vignette, occlusion). The probe that lights the metals is rendered once and stays. The
            // PC keeps everything it had. What this gives on a device is to be read there, not said here.
            if (LaunchContext.HasSpatialInput)
            {
                sun.shadows = LightShadows.None;
                Debug.Log("[HOST] AR performance: no shadows from the sun, no post-processing, the realtime probe rendered once");
            }
            _sun = sun;
            var sky = Resources.Load<Material>("Sky/BS_Sky");
            if (sky != null) sky.SetFloat("_Exposure", Num("-bsSkyExp", 0.75f));
            _skyExposure = sky != null ? sky.GetFloat("_Exposure") : 0f;
            RenderSettings.skybox = sky;
            // -bsTrilight "sky;equator;ground" (three "r,g,b" groups, 2026-11-26): the ambient light as three
            // colours of its own instead of what the skybox gives: a cool sky, a neutral horizon, a warm ground.
            // It is the default since the lighting study; -bsLook classic keeps the skybox's ambient.
            string tri = ShotRunner.Arg("-bsTrilight") ?? (_classic ? null : "0.5,0.62,0.85;0.45,0.5,0.58;0.4,0.33,0.26");
            if (tri != null)
            {
                var groups = tri.Split(';');
                Color top = Color.black, mid = Color.black, low = Color.black;
                bool ok = groups.Length == 3 && Rgb3(groups[0], out top) && Rgb3(groups[1], out mid) && Rgb3(groups[2], out low);
                if (ok)
                {
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                    RenderSettings.ambientSkyColor = top;
                    RenderSettings.ambientEquatorColor = mid;
                    RenderSettings.ambientGroundColor = low;
                    _ambientMode = "trilight " + tri;
                }
                else Debug.LogWarning("[HOST] -bsTrilight expects three \"r,g,b\" groups; keeping the skybox ambient");
            }
            if (_ambientMode == null) _ambientMode = "skybox";
            RenderSettings.ambientIntensity = Num("-bsAmb", Dflt(0.25f, 0.45f));
            _ambient = RenderSettings.ambientIntensity;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1.0f;
            DynamicGI.UpdateEnvironment();
            Debug.Log("[HOST] sky=" + (sky != null ? sky.shader.name : "MISSING"));

            // Every capture's metadata records the light values in effect, not just the switches that were passed.
            ShotRunner.DescribeLighting = () =>
                "sun=" + _sun.intensity.ToString("0.###") + " sunColor=" + _sunColor.ToString("0.###") + " sunDir(yaw,pitch)=" + _sunDir +
                " shadowStrength=" + _sun.shadowStrength.ToString("0.###") + " ambient=" + _ambient.ToString("0.###") + " ambientMode=" + _ambientMode +
                " skyExposure=" + _skyExposure.ToString("0.###") + " reflectionProbe=" + _probeIntensity.ToString("0.###") + (_sceneRefl ? " (sky and scene)" : " (sky only)") +
                " tonemap=" + (ShotRunner.Arg("-bsTonemap") ?? (_classic ? "neutral" : "aces")) + " postExposure=" + _postExposure.ToString("0.###") +
                " contrast=" + _contrast.ToString("0.###") + " saturation=" + _saturation.ToString("0.###") + " whiteBalance=" + _temperature.ToString("0.###") +
                " postProcessing=" + _postOn + " bloom=" + _bloomOn + " vignette=" + _vignetteOn + " volume=" + (ShotRunner.Arg("-bsVol") ?? "all") +
                " ambientOcclusion=" + _aoOn + (_aoText != null ? " ao[" + _aoText + "]" : "") + " cameraHdr=" + _cam.allowHDR + " " + _renderSwitches +
                " smhShadows=" + _smhShadows.ToString("0.###") + " smhHighlights=" + _smhHighlights.ToString("0.###") +
                " fogDensity=" + _fogDensity.ToString("0.####") + " fogColor=" + _fogColor.ToString("0.###") +
                (_tintText != null ? " tints[" + _tintText + "]" : "") +
                (_stoneDetailText != null ? " stoneDetail[" + _stoneDetailText + "]" : "") +
                (CloudLook.Text != null ? " clouds[" + CloudLook.Text + "]" : " clouds[none]");

            ApplyLook();
            if (launch == AppLaunchMode.RokidDevice || LaunchContext.HasSpatialInput) SetArBackground();   // the simulator stands for AR too
            _renderSwitches = ApplyRenderSwitches();
            string aoArg = ShotRunner.Arg("-bsAO") ?? (_classic ? null : "1.0,0.5");
            if (aoArg == "0") _aoOn = SwitchOffAmbientOcclusion().EndsWith("switched off=0");
            else if (aoArg != null) { _aoText = SetAmbientOcclusion(aoArg); Debug.Log("[HOST] ambient occlusion " + _aoText); }
            else Debug.Log("[HOST] " + DescribeFeatures());

            WorldBuilder.Build();
            // The cloud sea is drawn by the project's own shader; this gives it the noise and -bsCloud for this launch.
            CloudLook.Setup();
            _tintText = ApplyTints(ShotRunner.Arg("-bsTint"));
            // -bsLook classic also puts back the stone colours of build Q60 (the pale cool set). They were replaced by
            // a warm sandstone on 2026-11-26 (Tools/blender/material_table.json); without this the comparison launcher
            // would show the old lighting on the new stone.
            if (_classic && ShotRunner.Arg("-bsTint") == null)
                _tintText = "classic: " + ApplyTints("BS_Stone=0.84,0.93,1.06;BS_StoneField=0.76,0.76,0.82;BS_StoneBand=0.56,0.58,0.68;BS_StoneTrim=1,1,1;BS_StoneBase=0.97,0.94,0.9");
            if (_tintText != null) Debug.Log("[HOST] material tints " + _tintText);
            // -bsStoneDetail <strength>: how far the stone's large-scale stains move it, for this launch (1 = as built).
            if (ShotRunner.Arg("-bsStoneDetail") is string strengthText && float.TryParse(strengthText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var strength))
            {
                int changed = 0;
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.HasProperty("_DetailAlbedoMapScale") && m.GetTexture("_DetailAlbedoMap") != null)
                    { m.SetFloat("_DetailAlbedoMapScale", strength); changed++; }
                _stoneDetailText = strength.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " x" + changed;
                Debug.Log("[HOST] stone detail strength " + _stoneDetailText);
            }
            // Battle is the default. A shot run without -bsBattle keeps the art-test towers and no battle loop.
            // -bsRigDemo keeps those towers too and runs the enemy visual demo on one of them (not a battle).
            bool demo = ShotRunner.Has("-bsRigDemo");
            bool battle = !demo && (!ShotRunner.Requested || ShotRunner.Has("-bsBattle"));
            // How this launch is played (2026-11-30, AR01): Desktop, XRSimulation or RokidDevice. It is decided
            // before the battle and the camera rig are made, because it says which camera exists. A device launch
            // has no PC camera: the battle then has nothing to draw through and stands still until the XR rig is
            // there (AR02). The simulation launch reads the simulated XR source instead of the mouse and keyboard.
            _cameraMode = CameraModeController.Create(_cam, launch);
            if (launch == AppLaunchMode.XRSimulation && !LaunchContext.HasSpatialInput) gameObject.AddComponent<SimulatedInputDriver>();
            // The spatial game (AR02): the battlefield placed in the room and moved with two hands.
            if (LaunchContext.HasSpatialInput) gameObject.AddComponent<BeyondSight.Spatial.SpatialBattlefieldView>();
            if (battle)
            {
                var controller = gameObject.AddComponent<BeyondSight.Battle.BattleController>();
                if (_cameraMode.Camera != null) controller.Bind(_cameraMode.Camera, null);   // its rig is bound below, once it exists
            }
            else PlaceTowers();
            if (!LaunchContext.HasRig) Pose("overview");   // a launch with its own camera looks where the head looks
            // The tactical camera the player holds (2026-11-29, TacticalCamera): the wheel, the middle and the right
            // button and the keys move it inside bounds, and F brings it back here. Its home is this pose. An evidence
            // launch has no rig unless -bsCamRig gives it one for the launch - a rig held at that state, never knocked.
            // (The controller is added before the rig is made: it takes the rig in its Start, BattleController.)
            // -bsCamRig live (evidence only, 2026-11-30): a rig of the player's kind in an evidence launch - at home,
            // for nothing moves it there, and it is knocked as it is in play. The shot runner then gives no pose of its
            // own, so the close-up poses of the fx gates do not apply to such a run.
            string rigArg = ShotRunner.Arg("-bsCamRig");
            bool liveRig = ShotRunner.Requested && rigArg == "live";
            _camRig = launch == AppLaunchMode.RokidDevice || LaunchContext.HasRig ? null : BeyondSight.Battle.TacticalCamera.Create(_cam, ShotRunner.Requested && !liveRig,
                rigArg == "0" || liveRig ? null : rigArg, rigArg == "0");
            // The battle is given its rig here: after the rig was made and before the battle's first frame (it
            // used to look for the rig in its own Start).
            if (battle && _cameraMode.Camera != null) GetComponent<BeyondSight.Battle.BattleController>().Bind(_cameraMode.Camera, _camRig);
            if (demo) gameObject.AddComponent<BeyondSight.Battle.RigDemo>();

            if (ShotRunner.Requested)
            {
                // The rig demo and a forced camera rig own the camera (one pose per shot name / the rig's state); a
                // fixed pose would override it.
                if (!demo && _camRig == null && !LaunchContext.HasRig) ShotRunner.ApplyShotPose = Pose;
                gameObject.AddComponent<ShotRunner>();
                // -bsPerf 1: frame-time measurement inside this Player (perf_summary.txt next to the screenshots).
                if (ShotRunner.Arg("-bsPerf") == "1") gameObject.AddComponent<PerfProbe>();
            }
        }

        BeyondSight.Battle.TacticalCamera _camRig;
        CameraModeController _cameraMode;   // which camera exists in this launch (AR01)

        // The display is watched every frame (2026-11-29): Alt+Enter is the Player's own switch, and a window can be
        // resized by hand; what either changes is kept. F11 is the game's own switch.
        void Update()
        {
            DisplaySetup.Tick();
        }

        static float Num(string key, float fallback)
        {
            var v = ShotRunner.Arg(key);
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        /// <summary>
        /// -bsTint "role=r,g,b;role=r,g,b" (2026-11-26): replaces the base colour of the named BS_* materials for
        /// this launch. It is the lighting study's way to try a stone colour without a rebuild; the table
        /// (Tools/blender/material_table.json) stays the source of the defaults. Returns what it changed.
        /// </summary>
        static string ApplyTints(string spec)
        {
            if (spec == null) return null;
            var report = new System.Text.StringBuilder();
            foreach (var part in spec.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string role = part.Substring(0, eq).Trim();
                if (!Rgb3(part.Substring(eq + 1).Trim(), out var c)) continue;
                int n = 0;
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.name == role && m.HasProperty("_BaseColor")) { m.SetColor("_BaseColor", c); n++; }
                report.Append(role).Append(" -> ").Append(c.ToString("0.###")).Append(" x").Append(n).Append(' ');
            }
            return report.ToString();
        }

        static bool Rgb3(string s, out Color c)
        {
            c = Color.black;
            string[] p = s.Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length != 3 || !float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out var r) ||
                !float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out var g) ||
                !float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out var b)) return false;
            c = new Color(r, g, b);
            return true;
        }

        static Color Rgb(string key, Color fallback)
        {
            var v = ShotRunner.Arg(key);
            if (v == null) return fallback;
            var p = v.Split(',');
            float r, g, b;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return p.Length == 3 && float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out r) &&
                   float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out g) &&
                   float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out b) ? new Color(r, g, b) : fallback;
        }

        // Atmosphere and grade (2026-11-25). Until then the renderer had no tone mapping and no fog: highlights
        // clipped flat and the far rock walls sat as dark as the near stone. The arguments let a capture iterate
        // the values without a rebuild; the defaults are the ones kept from those captures.
        /// <summary>
        /// In AR the room is the background (AR02): no sky and no cloud sea, no far mountains, no fog of the PC
        /// sky; the camera clears to transparent for the device's see-through; the floating battlefield stays.
        /// </summary>
        void SetArBackground()
        {
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            // Transparent on a device (the passthrough shows through); the simulator's plain room colour stays.
            if (LaunchContext.SpatialInput == null || !LaunchContext.SpatialInput.IsSimulated)
            {
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
            WorldBuilder.SetArBackground();
            Debug.Log("[HOST] AR background: skybox off, fog off, camera clears to transparent, far mountains and cloud sea hidden");
        }

        void ApplyLook()
        {
            // Tone mapping and grade: a little exposure headroom, warm highlights over cool shade. Neutral keeps
            // the stone hues; ACES is available for comparison.
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "BS_Look";
            var volume = new GameObject("LookVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;
            string tm = ShotRunner.Arg("-bsTonemap") ?? (_classic ? "neutral" : "aces");
            // -bsVol switches the components on one by one, to tell a pass from a value in the investigation.
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = tm == "aces" ? TonemappingMode.ACES : tm == "none" ? TonemappingMode.None : TonemappingMode.Neutral;
            tone.active = WantVol("tm");
            // Tone mapping and grade. ACES is the default since the lighting study of 2026-11-26, at +0.6 exposure
            // with that study's lighting (Evidence/Light03_ptm_aces: brighter stone than without it, and a deeper
            // shade). Before, with the old lighting, Neutral at +0.35 was the measured setting (Evidence/PostT_V*,
            // build Q24): it lowered everything above mid grey and paled the sunlit stone, which is why it stayed
            // off. Contrast 8 in both; saturation and white balance neutral: the saturation parameter runs
            // -100..100 where 0 is neutral and 100 doubles the colour, and doubled saturation turned the copper gold.
            _postExposure = Num("-bsExp", Dflt(0.6f, 0.35f));
            _contrast = Num("-bsContrast", 8f);
            _saturation = Num("-bsSat", 0f);
            _temperature = Num("-bsTemp", 0f);
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.value = _postExposure;
            grade.contrast.value = _contrast;
            grade.saturation.value = _saturation;
            grade.active = WantVol("grade");
            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.value = _temperature;
            wb.active = WantVol("wb");
            // These three are trackballs, not colours: rgb is the tint (1 = neutral, read as sRGB), and alpha is
            // a brightness push that URP multiplies by 4 and adds in linear light (ColorUtils.PrepareShadows
            // MidtonesHighlights). new Color(r, g, b) leaves alpha at 1, so until 2026-11-25 this multiplied the
            // shadows by about 5 and greyed the whole frame whenever post-processing was on. Alpha stays 0.
            var split = profile.Add<ShadowsMidtonesHighlights>(true);
            _smhShadows = new Vector4(0.96f, 0.99f, 1.04f, 0f);      // cool shade
            _smhHighlights = new Vector4(1.04f, 1.01f, 0.96f, 0f);   // warm light
            // -bsSmh "rs,gs,bs,rh,gh,bh" overrides the tints without a rebuild.
            var smh = ShotRunner.Arg("-bsSmh");
            if (smh != null)
            {
                var p = smh.Split(',');
                if (p.Length != 6) Debug.LogWarning("[HOST] -bsSmh expects six numbers \"rs,gs,bs,rh,gh,bh\"; keeping the defaults");
                else
                {
                    _smhShadows = new Vector4(float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), 0f);
                    _smhHighlights = new Vector4(float.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[4], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[5], System.Globalization.CultureInfo.InvariantCulture), 0f);
                }
            }
            split.shadows.value = _smhShadows;
            split.highlights.value = _smhHighlights;
            split.highlightsEnd.value = 0.8f;
            split.active = WantVol("split");

            // Bloom (2026-11-29, the Polish Phase). The art direction asks for light that is brighter than white to
            // bloom (HDR emission with a threshold). Tried on 2026-11-29: the threshold's most is one, which the sky's
            // bright clouds and the lit stone's highlights also reach, so the whole frame went soft and grey
            // (Evidence/Q168_wbolt against Q168_wbolt_nobloom). So it is OFF by default and the light of the weapons
            // carries its own softness (saturated bodies, small highlights). -bsBloom <strength 0..1> turns it on for
            // a comparison.
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.0f;
            bloom.intensity.value = Num("-bsBloom", 0.7f);
            bloom.scatter.value = 0.6f;
            bloom.tint.value = Color.white;
            bloom.active = !_classic && !string.IsNullOrEmpty(ShotRunner.Arg("-bsBloom")) && ShotRunner.Arg("-bsBloom") != "0";
            _bloomOn = bloom.active;

            // A vignette (2026-11-30, the check of the post-processing in the Polish Phase). The exposure was measured
            // first on the captures of the tactical camera (Tools\py\measure_exposure.py, Q175_ui_idle and Q175_ui_gamec):
            // nothing clipped (0.00-0.01 per cent at or above 250) and nothing crushed (0 per cent under 16), the
            // median luminance at 157 of 255: a bright, soft picture in which the corners weigh as much as the middle.
            // So only this: the corners of the frame are darkened a little, in a wide, soft falloff, so that the eye
            // stays on the field. The strength was measured, not guessed (Q183_vig*: the median luminance of the
            // corners against no vignette): 0.06 took 2 per cent, 0.12 took 10, 0.24 took 37 and dimmed the whole
            // frame by 15. 0.13 it is. Not with the classic look. -bsVignette 0: none.
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = Num("-bsVignette", 0.13f);
            vignette.smoothness.value = 0.5f;
            vignette.rounded.value = true;
            vignette.color.value = new Color(0.20f, 0.26f, 0.30f, 1f);       // a shade of the ink teal, not black
            vignette.active = !_classic && vignette.intensity.value > 0f;
            _vignetteOn = vignette.active;

            // Aerial perspective: exponential-squared fog in a pale sky tone, so the distance reads.
            _fogDensity = Num("-bsFog", 0.006f);
            _fogColor = Rgb("-bsFogColor", new Color(0.62f, 0.70f, 0.86f));
            RenderSettings.fog = _fogDensity > 0f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.fogColor = _fogColor;
            Debug.Log("[HOST] look: tonemap=" + tm + " postExposure=" + _postExposure + " fog=" + _fogDensity + " color=" + _fogColor + " vignette=" + _vignetteOn);
        }

        // Real tower model on every guard slot (art test; rules decide which slots are really occupied).
        static void PlaceTowers()
        {
            var prefab = Resources.Load<GameObject>("Models/Towers/TWR_Bolt");
            if (prefab == null) { Debug.LogWarning("[HOST] TWR_Bolt missing"); return; }
            var parent = new GameObject("Towers").transform;
            foreach (var slot in Battlefield.Slots)
            {
                float h = WorldMap.SlotHeight(slot.index) + 0.12f;   // pad height
                var go = Object.Instantiate(prefab, WorldMap.ToWorld(slot.pos, h), Quaternion.identity, parent);
                go.name = "Tower_" + slot.index;
            }
            Debug.Log("[HOST] towers placed: " + parent.childCount);
        }

        // Named camera poses. These ARE the game cameras being locked, not debug views.
        void Pose(string name)
        {
            // -bsCam "px,py,pz,lx,ly,lz,fov" overrides every pose (camera framing iteration without a rebuild).
            var cc = ShotRunner.Arg("-bsCam");
            if (!string.IsNullOrEmpty(cc))
            {
                // "-bsCam" = one pose, or several separated by ';' picked by the digits in the shot name (c0, c1, ...).
                var poses = cc.Split(';');
                int idx = 0;
                var digits = new string(System.Array.FindAll(name.ToCharArray(), char.IsDigit));
                if (poses.Length > 1 && digits.Length > 0) idx = Mathf.Clamp(int.Parse(digits), 0, poses.Length - 1);
                var v = poses[idx].Split(',');
                var f = System.Globalization.CultureInfo.InvariantCulture;
                Set(new Vector3(float.Parse(v[0], f), float.Parse(v[1], f), float.Parse(v[2], f)),
                    new Vector3(float.Parse(v[3], f), float.Parse(v[4], f), float.Parse(v[5], f)),
                    float.Parse(v[6], f));
                return;
            }
            switch (name)
            {
                case "top":      Set(new Vector3(0, 90, 6), new Vector3(0, 0, 6), 35f); break;
                case "side":     Set(new Vector3(70, 14, 6), new Vector3(0, 3, 6), 35f); break;
                case "overview":
                default:
                    // Camera B of the camera study (Evidence/art/CamStudy01_Q8; OPEN_DECISIONS item 20) was the
                    // default from 2026-11-26: all six gates and the core are in frame and the three stairs read
                    // as a fan. B as first taken, (0,27,-31) -> (0,2,12), put the core under the HUD's bottom bar
                    // (Evidence/Q41_main/battle.png); the pose B3 stood 9 m further back and aimed lower, so that
                    // the whole core was above that bar (Evidence/Cam07_B3).
                    // Since 2026-11-27 the pose is lower and further back and looks 24 degrees down (B3: 32): with
                    // the inner gates moved out to the landings the field grew, and the main hall stood cut by the
                    // top bar while the core's plinth met the bottom edge (Evidence/Q103_main/overview.png). The
                    // pose fits the whole temple, the gate ring included, between the top edge and the core's
                    // plinth at the bottom; the interface leaves the middle of the top and of the bottom free for
                    // it (BattleController.DrawTopBar, DrawHintBar). Five poses were compared in one run
                    // (Evidence/Cam10_Q103) and the numbers come from a projection of the scene's landmarks
                    // (%TEMP%\bs_research\cam_proj.py): ring top y = 21, finial 107, core base 813, plinth front
                    // 872, plinth's left corner x = 701 at 1600x900. Units are 18 px/m at the outer gates and 24
                    // near the core (B3: 21 and 26.5): a runner is about 23 px tall at a gate, REF01's 20-30 at 720p.
                    // The look-at point is on the camera's axis, 91 m ahead and 41 m below.
                    // -bsLook classic returns to camera A. -bsProposed is kept as a no-op for old launchers.
                    if (!_classic) Set(new Vector3(0, 30, -50), new Vector3(0, -10.9f, 41.9f), 41.4f);
                    else Set(new Vector3(0, 19, -33), new Vector3(0, 3.5f, 5), 46f);
                    break;
            }
        }

        void Set(Vector3 pos, Vector3 look, float fov)
        {
            _cam.transform.position = pos;
            _cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
            _cam.fieldOfView = fov;
        }
    }
}
