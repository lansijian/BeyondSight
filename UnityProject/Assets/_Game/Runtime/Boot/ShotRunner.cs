// Player-side screenshot + probe runner. Works only when the Player is launched with
//   -bsShotDir <dir> [-bsShots name1[@gate][+delay],name2...] [-bsFrames N] [-bsGateTimeout S]
// It captures with ScreenCapture on the real swap chain (a true Player frame, not an
// Editor render), writes a <name>.json with the capture's metadata next to every image,
// writes probe.txt and quits.
//
// A shot name may carry a battle-state gate: "battle@wave2+8" waits until the battle reports gate
// "wave2", then another 8 seconds, then captures. Without a gate the capture follows the warm-up frames.
// An evidence folder that already holds a PNG is refused: evidence is write-once, use a new folder.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeyondSight.Boot
{
    public sealed class ShotRunner : MonoBehaviour
    {
        // Arguments a test sets in place of a command line (a batch run without an audio device cannot make
        // the game's sounds; a test of the whole battle asks for silence). Null when none are set.
        static Dictionary<string, string> _testArgs;
        public static void SetTestArg(string key, string value)
        {
            if (_testArgs == null) _testArgs = new Dictionary<string, string>();
            _testArgs[key] = value;
        }
        public static void ClearTestArgs() => _testArgs = null;

        public static string Arg(string key)
        {
            if (_testArgs != null && _testArgs.TryGetValue(key, out string set)) return set;
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == key) return a[i + 1];
            return null;
        }

        // Bare flags (no value) such as "-bsBattle". Arg() cannot detect these: it returns the next token.
        public static bool Has(string key) => Array.IndexOf(Environment.GetCommandLineArgs(), key) >= 0;

        public static bool Requested => Arg("-bsShotDir") != null;

        /// <summary>
        /// "AUTO" with -bsAuto (the scripted player; never a human run). "NO-AUTO" without it: still a machine
        /// launch for a capture, not a playtest. Human play sessions are recorded separately, by the player.
        /// </summary>
        public static string Label => Has("-bsAuto") ? "AUTO" : "NO-AUTO";

        /// <summary>Optional hook: apply a named camera pose before each capture.</summary>
        public static Action<string> ApplyShotPose;

        /// <summary>Optional hook: true once the named battle-state gate is on screen. Null outside a battle.</summary>
        public static Func<string, bool> Gate;

        /// <summary>Optional hooks: battle state and the light values in effect, written into each capture's metadata.</summary>
        public static Func<string> DescribeState;
        public static Func<string> DescribeLighting;
        /// <summary>Optional hook for the performance probe: enemies on the field while a wave is on, else -1. No
        /// string is built for it (DescribeState makes one each call, and the probe asks every frame).</summary>
        public static Func<int> WaveEnemies;
        /// <summary>-bsHud 0: no interface is drawn. For measuring what the interface costs; nothing can be clicked.</summary>
        public static readonly bool HudOff = Arg("-bsHud") == "0";

        /// <summary>True once a capture with this name exists. A scripted player can hold a state until then.</summary>
        public static bool WasCaptured(string name) => _captured.Contains(name);
        static readonly HashSet<string> _captured = new HashSet<string>();

        /// <summary>
        /// True if this launch's shot list contains an entry with this name ("battle@wave2+9" is named "battle").
        /// A scripted player must only wait for a capture that is really scheduled, or it waits forever.
        /// </summary>
        public static bool IsScheduled(string name)
        {
            foreach (var raw in (Arg("-bsShots") ?? "default").Split(','))
                if (NameOf(raw.Trim()) == name) return true;
            return false;
        }

        // "name", "name@gate" or "name@gate+delay"
        static string NameOf(string spec)
        {
            int at = spec.IndexOf('@');
            return at >= 0 ? spec.Substring(0, at) : spec;
        }

        /// <summary>
        /// True if this launch's shot list has an entry waiting on this battle-state gate ("carry@fxredir"). A
        /// scripted player may change its timing for such a capture, never for a gate that is not scheduled.
        /// </summary>
        public static bool HasGate(string gate)
        {
            foreach (var raw in (Arg("-bsShots") ?? "default").Split(','))
            {
                string spec = raw.Trim();
                int at = spec.IndexOf('@');
                if (at < 0) continue;
                string g = spec.Substring(at + 1);
                int plus = g.IndexOf('+');
                if ((plus >= 0 ? g.Substring(0, plus) : g) == gate) return true;
            }
            return false;
        }

        static readonly Dictionary<string, string> BuildInfo = ReadBuildInfo();

        IEnumerator Start()
        {
            string dir = Arg("-bsShotDir");
            Directory.CreateDirectory(dir);
            if (Directory.GetFiles(dir, "*.png").Length > 0)
            {
                Debug.Log("[SHOT] REFUSE: " + dir + " already holds PNG files. Evidence folders are write-once; use a new folder.");
                Application.Quit(3);
                yield break;
            }

            string[] entries = (Arg("-bsShots") ?? "default").Split(',');
            int warm = int.TryParse(Arg("-bsFrames"), out var f) ? f : 20;
            float gateTimeout = Num("-bsGateTimeout", 180f);
            int burst = int.TryParse(Arg("-bsBurst"), out var bn) ? Mathf.Max(1, bn) : 1;
            int gap = int.TryParse(Arg("-bsBurstGap"), out var gn) ? Mathf.Max(0, gn) : 6;
            float slow = Num("-bsSlow", 0f);          // time scale of a gated burst (slow motion); 0: none
            float scaleBefore = 1f;                   // the game's own scale when the burst began (a Boss slow motion may have set it)
            _fxCam = Has("-bsFxCam");

            var probe = new StringBuilder();
            probe.AppendLine("utc=" + DateTime.UtcNow.ToString("O"));
            probe.AppendLine("unity=" + Application.unityVersion);
            probe.AppendLine("gfx=" + SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType);
            probe.AppendLine("resolution=" + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen);
            probe.AppendLine("quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()]);
            probe.AppendLine("display=" + DisplaySetup.Describe());
            probe.AppendLine("pipeline=" + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "builtin"));
            probe.AppendLine("colorSpace=" + QualitySettings.activeColorSpace);
            probe.AppendLine("build=" + Build("name", "unknown") + " git_sha=" + Build("git_sha", "unknown") +
                             " git_dirty=" + Build("git_dirty", "unknown") + " utc=" + Build("utc", "unknown") +
                             " development=" + (Debug.isDebugBuild ? "1 (a development Player: its timings are not comparable with release builds)" : "0"));
            probe.AppendLine("label=" + Label + " args=" + string.Join(" ", BsArgs()));

            foreach (var raw in entries)
            {
                // "name", "name@gate" or "name@gate+delay"
                string spec = raw.Trim();
                _fxCamUsed = false;                 // a new entry: the camera is the shot's own again until an fx gate sets it
                string name = NameOf(spec), gate = null;
                float delay = 0f;
                int at = spec.IndexOf('@');
                if (at >= 0)
                {
                    string g = spec.Substring(at + 1);
                    int plus = g.IndexOf('+');
                    gate = plus >= 0 ? g.Substring(0, plus) : g;
                    if (plus >= 0) float.TryParse(g.Substring(plus + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out delay);
                }

                string how = "after warm-up";
                if (!string.IsNullOrEmpty(gate))
                {
                    float t0 = Time.realtimeSinceStartup;
                    // A gate the run can no longer open is not waited for to the last second of the timeout: when the
                    // battle is over (RunOver) and the gate is not about the ending itself, the shot is given up at
                    // once. (The first stills of the Boss fight lost their last four shots to a gate the run had
                    // passed for good: the runner stood on "the Boss at the forecourt" while the Boss fell.)
                    bool aboutTheEnd = gate.StartsWith("end", StringComparison.Ordinal) || gate.StartsWith("death", StringComparison.Ordinal) ||
                                      gate.StartsWith("bossdead", StringComparison.Ordinal);
                    bool givenUp = false;
                    float overSince = -1f;
                    while (Gate != null && !Gate(gate) && Time.realtimeSinceStartup - t0 < gateTimeout)
                    {
                        if (RunOver != null && RunOver())
                        {
                            // A gate about the ending that has not opened five seconds after the run ended will not open
                            // (the Boss did not fall: the run was lost). Then it is given up too, and the result is taken.
                            if (!aboutTheEnd) { givenUp = true; break; }
                            if (overSince < 0f) overSince = Time.realtimeSinceStartup;
                            else if (Time.realtimeSinceStartup - overSince > 5f) { givenUp = true; break; }
                        }
                        yield return null;
                    }
                    how = Gate != null && Gate(gate) ? "gate " + gate
                         : givenUp ? "gate " + gate + " GIVEN UP: the run is over" : "gate " + gate + " TIMED OUT";
                    if (!givenUp && delay > 0f) yield return new WaitForSecondsRealtime(delay);
                }

                // A burst (-bsBurst N, -bsBurstGap frames) films what follows a gate: N frames named name, name_b02,
                // name_b03..., taken as fast as each capture completes with `gap` frames between them, starting at
                // the next frame. Made for effects that last a fraction of a second; the game time of each frame is
                // in its metadata. Slow the game (-bsTimeScale) to spread an effect over more frames, or only the burst
                // (-bsSlow scale): the game runs at that scale from the gate to the end of the burst, then at its own again.
                for (int n = 0; n < burst; n++)
                {
                    if (n > 0) for (int g = 0; g < gap; g++) yield return null;
                    if (n == 0 && slow > 0f && gate != null) { scaleBefore = Time.timeScale; Time.timeScale = slow; }
                    // The evidence camera is set on the first frame of a burst and then holds: a second shot fired
                    // during the burst must not pull the camera away from the one being filmed.
                    if (!_fxCamUsed) ApplyShotPose?.Invoke(name);
                    if (n == 0 && _fxCam && gate != null && gate.StartsWith("fx", StringComparison.Ordinal) && Time.time - FxAt < 5f) PlaceFxCam(gate);
                    if (burst == 1) for (int i = 0; i < warm; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    string file = n == 0 ? name : name + "_b" + (n + 1).ToString("00");
                    string path = Path.Combine(dir, file + ".png");
                    ScreenCapture.CaptureScreenshot(path);
                    for (int i = 0; i < 60 && !File.Exists(path); i++) yield return null;
                    yield return null;
                    File.WriteAllText(Path.Combine(dir, file + ".json"), Metadata(file, how, gate, delay, warm, n, burst));
                    probe.AppendLine("shot " + file + " -> " + path + " exists=" + File.Exists(path) +
                                     " frame=" + Time.frameCount + " time=" + Time.time.ToString("0.0000") +
                                     " dt=" + Time.smoothDeltaTime.ToString("0.0000") +
                                     " how=" + how + " | " + (DescribeState != null ? DescribeState() : "no battle"));
                }
                if (slow > 0f && gate != null) Time.timeScale = scaleBefore;
                _captured.Add(name);
            }

            File.WriteAllText(Path.Combine(dir, "probe.txt"), probe.ToString());
            Debug.Log("[SHOT] done\n" + probe);
            if (BeforeQuit != null) BeforeQuit();   // e.g. the performance probe writes its files while the game still runs
            Application.Quit(0);
        }

        /// <summary>Called once, just before the runner quits the Player: a probe can write what it measured.</summary>
        public static System.Action BeforeQuit;

        /// <summary>True once the battle has ended: a gate that is not about the ending can no longer open (2026-11-28).</summary>
        public static System.Func<bool> RunOver;

        /// <summary>Which shader the battle particles got in this build (written into the performance summary).</summary>
        public static string ParticleShader;

        /// <summary>What the evidence camera (-bsFxCam) was last asked to look at.</summary>
        public enum FxShot { Weapon, Link, Throw, Swallow, Reform }

        /// <summary>Where the last weapon shot that opened a gate was fired from and where it was going.</summary>
        public static Vector3 FxMuzzle, FxTarget;
        public static float FxAt = -1f;
        static FxShot _fxKind;

        struct Fx { public FxShot kind; public Vector3 from, to; public float at; }
        static readonly Dictionary<string, Fx> FxByGate = new Dictionary<string, Fx>();

        /// <summary>
        /// An effect opened a gate: notes what to film, so that the evidence camera (-bsFxCam) can be placed on the
        /// first frame of the burst. For a weapon shot `from` is the muzzle and `to` the target; for a rift link the two
        /// mouths; for a unit being drawn into a gate or coming out of one (Swallow, Reform) the opening and a point
        /// a metre along the lane there. Kept by gate name as well: two gates that opened close together must not
        /// hand the camera the other one's frame.
        /// </summary>
        public static void FxFrame(string gate, FxShot kind, Vector3 from, Vector3 to)
        {
            _fxKind = kind;
            FxMuzzle = from;
            FxTarget = to;
            FxAt = Time.time;
            FxByGate[gate] = new Fx { kind = kind, from = from, to = to, at = FxAt };
        }

        // -bsFxCam: an evidence camera, never a game camera. For a weapon's fire it stands over the map, on the
        // centre side of the shot's path and high above it, looking down: it sees over the firing tower, and the
        // muzzle and the target are both in frame. (A first version stood outside the platform and looked in
        // through the stair railings.) For a rift link it stands beside the line between the two mouths, far
        // enough to see both gates and low enough that the arc keeps its height. For a thrown spear (Throw) it stands
        // beside the throw, on the centre side and a little above: the thrower, the guard and the lob between them. For a
        // unit going into a gate (Swallow) or coming out of one (Reform) it stands beside the opening, three metres off
        // the lane on the centre side and a little in front of it.
        // It is set when the gate opens and stays for the burst.
        static bool _fxCam;
        static bool _fxCamUsed;

        static void PlaceFxCam(string gate = null)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Fx f;
            if (gate != null && FxByGate.TryGetValue(gate, out f)) { _fxKind = f.kind; FxMuzzle = f.from; FxTarget = f.to; FxAt = f.at; }
            Vector3 mid = (FxMuzzle + FxTarget) * 0.5f, dir = FxTarget - FxMuzzle;
            if (_fxKind == FxShot.Swallow || _fxKind == FxShot.Reform)
            {
                Vector3 mouth = FxMuzzle, along = dir;
                along.y = 0f;
                if (along.sqrMagnitude < 1e-6f) along = Vector3.forward;
                along.Normalize();
                bool outward = _fxKind == FxShot.Reform;
                Vector3 side = Vector3.Cross(Vector3.up, along);
                if (Vector3.Dot(side, mouth) > 0f) side = -side;            // toward the middle of the map
                // Going in: level with the opening and 1.6 m in front of its plane, 3.6 m off the lane, so the unit is seen
                // from the side as it stands in it. Coming out: a little higher and 3.6 m in front, where the unit lands.
                cam.transform.position = mouth + side * 3.6f + Vector3.up * (outward ? 0.3f : 0.0f) + along * (outward ? 3.6f : 1.6f);
                cam.transform.LookAt(mouth - Vector3.up * (outward ? 0.6f : 0.7f) + along * (outward ? 1.2f : 0f));
                cam.fieldOfView = 50f;
                _fxCamUsed = true;
                return;
            }
            if (_fxKind == FxShot.Throw)
            {
                dir.y = 0f;
                float d = Mathf.Max(1f, dir.magnitude);
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                side.y = 0f;
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();
                if (Vector3.Dot(side, mid) > 0f) side = -side;            // toward the middle of the map
                cam.transform.position = mid + side * (0.8f * d) + Vector3.up * (1.4f + 0.24f * d);
                cam.transform.LookAt(mid + Vector3.up * 1.0f);
                cam.fieldOfView = 50f;
                _fxCamUsed = true;
                return;
            }
            if (_fxKind == FxShot.Link)
            {
                dir.y = 0f;
                float d = Mathf.Max(1f, dir.magnitude);
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                side.y = 0f;
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();
                if (Vector3.Dot(side, mid) > 0f) side = -side;            // toward the middle of the map
                cam.transform.position = mid + side * (0.95f * d) + Vector3.up * (1.5f + 0.30f * d);
                cam.transform.LookAt(mid + Vector3.up * (1.5f + 0.12f * d));
                cam.fieldOfView = 50f;
                _fxCamUsed = true;
                return;
            }
            float len = Mathf.Max(1f, dir.magnitude);
            Vector3 flank = Vector3.Cross(Vector3.up, dir);
            flank.y = 0f;
            if (flank.sqrMagnitude < 1e-4f) flank = Vector3.right;
            flank.Normalize();
            if (Vector3.Dot(flank, mid) > 0f) flank = -flank;            // toward the middle of the map
            cam.transform.position = mid + flank * (2f + 0.3f * len) + Vector3.up * (6f + 0.55f * len);
            cam.transform.LookAt(mid + Vector3.up * 0.5f);
            cam.fieldOfView = 50f;
            _fxCamUsed = true;
        }

        // ---------------- metadata ----------------

        // build_info.txt is written next to the exe by BootBuild: utc, unity, scene, exe, size, git_sha, git_dirty.
        static Dictionary<string, string> ReadBuildInfo()
        {
            var d = new Dictionary<string, string>();
            try
            {
                string exeDir = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                d["name"] = new DirectoryInfo(exeDir).Name;
                foreach (var line in File.ReadAllLines(Path.Combine(exeDir, "build_info.txt")))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
            }
            catch (Exception e) { Debug.Log("[SHOT] build_info.txt not read: " + e.Message); }
            return d;
        }

        static string Build(string key, string fallback) =>
            BuildInfo.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : fallback;

        // Every -bs* argument of this launch: light values, battle flags and the scripted-player switches.
        static List<string> BsArgs()
        {
            var list = new List<string>();
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                if (!a[i].StartsWith("-bs", StringComparison.Ordinal)) continue;
            // Bare flags (no value). A new flag must be listed here, or the next argument would be taken as its value.
            bool bare = a[i] == "-bsBattle" || a[i] == "-bsAuto" || a[i] == "-bsAutoQuit" || a[i] == "-bsAutoNoDeploy" ||
                        a[i] == "-bsUpgradeProto" || a[i] == "-bsRigDemo" || a[i] == "-bsProposed" || a[i] == "-bsAutoMixed" ||
                        a[i] == "-bsFxCam" || a[i] == "-bsPerf";
            bool hasValue = i + 1 < a.Length && !a[i + 1].StartsWith("-", StringComparison.Ordinal) && !bare;
            list.Add(hasValue ? a[i] + " " + a[i + 1] : a[i]);
            }
            return list;
        }

        static string NumText(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
        static string Vec(Vector3 v) => "[" + NumText(v.x) + "," + NumText(v.y) + "," + NumText(v.z) + "]";
        static string Q(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ") + "\"";

        static float Num(string key, float fallback)
        {
            var v = Arg(key);
            return v != null && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        // URP is not referenced by this assembly, so renderScale is read off the pipeline asset instead of adding a reference.
        static string RenderScale()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            var p = rp != null ? rp.GetType().GetProperty("renderScale") : null;
            var v = p != null ? p.GetValue(rp) : null;
            return v != null ? NumText((float)v) : "unknown";
        }

        string Metadata(string name, string how, string gate, float delay, int warm, int index = 0, int burst = 1)
        {
            var cam = Camera.main;
            var sb = new StringBuilder();
            sb.Append("{\n");
            Str(sb, "shot", name);
            Str(sb, "utc", DateTime.UtcNow.ToString("O"));
            Str(sb, "label", Label);
            Str(sb, "label_meaning", Has("-bsAuto") ? "scripted player (-bsAuto); not a human run"
                : "launched by the development agent without -bsAuto; a capture, not a human play session");
            Str(sb, "build", Build("name", "unknown"));
            Str(sb, "git_sha", Build("git_sha", "unknown"));
            Raw(sb, "git_dirty_files", Build("git_dirty", "\"unknown\""));
            Str(sb, "built_utc", Build("utc", "unknown"));
            Str(sb, "development_build", Debug.isDebugBuild ? "1" : "0");
            Str(sb, "unity", Application.unityVersion);
            Str(sb, "resolution", Screen.width + "x" + Screen.height);
            Raw(sb, "fullscreen", Screen.fullScreen ? "true" : "false");
            // How the game is shown (2026-11-29): the mode, the desktop, where the window stands, and whether a player's
            // saved choices or -bsDisplay decided it. The camera rig's state when one is running (-bsCamRig).
            Str(sb, "display_mode", Screen.fullScreenMode.ToString());
            Str(sb, "display", DisplaySetup.Describe());
            if (DisplaySetup.Managing) Str(sb, "display_source", DisplaySetup.Loaded ? "the player's saved settings" : "-bsDisplay, for this launch");
            if (BeyondSight.Battle.TacticalCamera.Live != null) Str(sb, "camera_rig", BeyondSight.Battle.TacticalCamera.Live.Describe());
            Str(sb, "quality", QualitySettings.names[QualitySettings.GetQualityLevel()]);
            Str(sb, "pipeline", GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "builtin");
            Str(sb, "color_space", QualitySettings.activeColorSpace.ToString());
            Raw(sb, "render_scale", RenderScale());
            Str(sb, "camera_pose", name);
            if (_fxCamUsed) Str(sb, "evidence_camera", "beside the weapon shot's path (-bsFxCam); not a game camera");
            if (cam != null)
            {
                Str(sb, "camera_position", Vec(cam.transform.position));
                Str(sb, "camera_rotation_euler", Vec(cam.transform.eulerAngles));
                Raw(sb, "camera_fov_deg", NumText(cam.fieldOfView));
            }
            Str(sb, "capture_how", how);
            if (gate != null) { Str(sb, "capture_gate", gate); Raw(sb, "capture_delay_s", NumText(delay)); }
            Raw(sb, "warmup_frames", warm.ToString());
            Raw(sb, "frame", Time.frameCount.ToString());
            Raw(sb, "game_time_s", NumText(Time.time));
            if (burst > 1) { Raw(sb, "capture_index", index.ToString()); Raw(sb, "capture_burst", burst.ToString()); }
            Raw(sb, "time_scale", NumText(Time.timeScale));
            Str(sb, "scene_state", DescribeState != null ? DescribeState() : "no battle controller");
            Str(sb, "lighting", DescribeLighting != null ? DescribeLighting() : "unknown");
            var args = BsArgs().ConvertAll(Q);
            Raw(sb, "bs_args", "[" + string.Join(", ", args) + "]");
            sb.Length -= 2;   // drop the comma after the last property
            sb.Append("\n}\n");
            return sb.ToString();
        }

        static void Str(StringBuilder sb, string key, string value)
        {
            sb.Append("  \"").Append(key).Append("\": ").Append(Q(value)).Append(",\n");
        }

        static void Raw(StringBuilder sb, string key, string jsonValue)
        {
            sb.Append("  \"").Append(key).Append("\": ").Append(jsonValue).Append(",\n");
        }
    }
}
