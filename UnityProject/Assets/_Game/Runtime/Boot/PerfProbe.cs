// Frame-time measurement inside a real Player (-bsPerf 1), 2026-11-26.
//
// A release Player has no profiler, so this measures what can be measured without one: the unscaled interval of
// every frame while the battle runs, and once a second the load on the renderer (renderers, an estimate of draw
// calls from the materials on them, triangles) and on the simulation (enemies, shots). Vsync and the frame-rate
// cap are switched off for the measurement, so that the numbers show what a frame costs rather than what the
// display allows. When the run ends it writes perf_frames.csv and perf_summary.txt next to the screenshots and
// prints the summary to the log. Numbers, not a judgement: [AUTO] machine launch, not a human play session.
//
// The managed allocation per frame is the exception: it can only be read where the profiler is linked, which is
// a development Player (Tools\unity_build.ps1 -Dev). Its frame times are not comparable with a release build's;
// only the allocation figures are taken from it, and the summary says which kind of build it came from.
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeyondSight.Boot
{
    public sealed class PerfProbe : MonoBehaviour
    {
        readonly List<float> _ms = new List<float>(120000);
        readonly List<float> _t = new List<float>(120000);
        readonly List<byte> _phase = new List<byte>(120000);       // 0 other, 1 wave (enemies on the field)
        readonly List<byte> _enemies = new List<byte>(120000);
        readonly List<long> _gcFrame = new List<long>(120000);     // bytes allocated per frame, when the recorder works
        // Collections since launch are read once a frame and compared with the reading of the frame before, so that
        // a slow frame can be told for a collection from one that is something else (the first redirect of the
        // scripted battle stalled in the same frame of every run of one build: Evidence/Trace05_Q76dev_both_quiet).
        readonly List<int> _gcRuns = new List<int>(120000);
        int _collectionsAt = -1, _gcRunFrames;
        float _gcRunMs, _gcRunMax;
        bool _noGc, _noLog, _noStack, _keepSync;
        // Development build only. The engine's own timers for a frame, read through the profiler's Recorder, the way
        // the allocation counter is. Only names that exist in this Player are kept, and which ones did is in the
        // log (a name is looked for again in every frame of the first three seconds, because a timer that has not
        // run yet does not answer). A frame whose interval is not inside the battle's own script
        // (perf_phases.csv) is looked for here: waiting for the graphics thread, rendering, the interface's
        // repaint, physics, audio.
        static readonly string[] MarkerNames = {
            "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PostLateUpdate", "PostLateUpdate.FinishFrameRendering",
            "PostLateUpdate.PlayerSendFrameCompleted", "GUIRepaint", "Gfx.WaitForPresentOnGfxThread", "Gfx.ProcessCommands",
            "WaitForTargetFPS", "Camera.Render", "PreUpdate.PhysicsUpdate", "AudioManager.Update", "Event.ProcessEvents" };
        const int MarkerLookUntil = 900, MarkerRows = 170000;
        UnityEngine.Profiling.Recorder[] _marker;
        long[][] _markerUs;

        void ReadMarkers()
        {
            int row = _ms.Count - 1;
            if (row < 0 || row >= MarkerRows) return;
            int frame = Time.frameCount;
            for (int k = 0; k < MarkerNames.Length; k++)
            {
                if (_markerUs[k] == null)
                {
                    if (frame > MarkerLookUntil) continue;
                    _marker[k] = UnityEngine.Profiling.Recorder.Get(MarkerNames[k]);
                    if (!_marker[k].isValid) continue;
                    _marker[k].enabled = true;
                    _markerUs[k] = new long[MarkerRows];
                    Debug.Log("[PERF] engine timer found: " + MarkerNames[k]);   // one line each, in the first seconds
                }
                _markerUs[k][row] = _marker[k].elapsedNanoseconds / 1000;
            }
        }
        readonly List<string> _samples = new List<string>();
        float _nextSample;
        int _maxEnemies, _maxRenderers, _maxDraws, _busySecond = -1;
        long _maxTriangles, _gcSecond, _gcTotal, _gcMaxSecond;
        int _framesAtPeak;
        string _dir;
        // Managed allocation per frame on the main thread. Three sources, because none works everywhere:
        //  - the profiler counter "GC Allocated In Frame" through ProfilerRecorder, read once a frame: the figure
        //    for the frame that has just ended, the same interval as the frame time recorded in the same line.
        //    Silent in a release Player (Perf02_Q51 to Perf04_Q55 all read n/a); reporting in a development one
        //    (Tools\unity_build.ps1 -Dev).
        //  - the same counter through the older Recorder struct, in case the first is not there.
        //  - GC.GetAllocatedBytesForCurrentThread(): it does not move in any Player (Perf05_Q61 in a release one,
        //    Perf06_Q62dev in a development one). Last resort, and it can only ever show that nothing can be read.
        // One frame allocates a known amount by hand (Calibrate), so that the summary shows what the counter reads
        // for it, instead of trusting that the unit is bytes because a page says so.
        // The stretches of 8-12 ms frames in the Q30 measurement were the kind of thing a collection causes
        // (performance-optimization: "steady state should be 0 B").
        const int CalibFrame = 90, CalibBlocks = 10, CalibBlock = 8192;
        long _allocatedAt = -1, _gcMaxFrame;
        int _gcMode;                       // 0 none, 1 ProfilerRecorder, 2 Recorder, 3 thread counter
        bool _gcBroken, _countersAsked, _profilerThere;
        byte[][] _keepAlive;
        readonly long[] _calibRead = new long[5];   // what the counter read in frames CalibFrame-2 .. CalibFrame+2
        UnityEngine.Profiling.Recorder _recorder;
        Unity.Profiling.ProfilerRecorder _pr;
        static readonly string[] ModeName = {
            "none", "profiler counter 'GC Allocated In Frame' (ProfilerRecorder)", "profiler counter 'GC Allocated In Frame' (Recorder)",
            "GC.GetAllocatedBytesForCurrentThread" };

        long Allocated()
        {
            if (_gcBroken) return -1;
            try { return System.GC.GetAllocatedBytesForCurrentThread(); }
            catch (System.Exception e) { Debug.Log("[PERF] no allocation counter: " + e.Message); _gcBroken = true; return -1; }
        }

        // One reading per frame: the profiler's figure where there is one, else the change of the thread counter.
        long Recorded()
        {
            if (!_countersAsked)
            {
                _countersAsked = true;
                // Nothing of the profiler is touched outside a development build. In a release Player it is not
                // there at all, and its calls do not answer "invalid": they throw (Perf11_Q64: one
                // NullReferenceException in every frame of the run, which made that run's frame times worthless).
                if (Debug.isDebugBuild)
                {
                    try
                    {
                        _pr = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
                        _recorder = UnityEngine.Profiling.Recorder.Get("GC Allocated In Frame");
                        if (_recorder.isValid) _recorder.enabled = true;
                        _profilerThere = true;
                        _marker = new UnityEngine.Profiling.Recorder[MarkerNames.Length];
                        _markerUs = new long[MarkerNames.Length][];
                    }
                    catch (System.Exception e) { Debug.Log("[PERF] no profiler counter: " + e.GetType().Name + ": " + e.Message); }
                    if (_profilerThere)
                        Debug.Log("[PERF] development build=True profiler enabled=" + UnityEngine.Profiling.Profiler.enabled +
                                  " ProfilerRecorder valid=" + _pr.Valid + (_pr.Valid ? " unit=" + _pr.UnitType : "") + " Recorder valid=" + _recorder.isValid);
                }
            }
            long gc = 0;
            if (_profilerThere)
            {
                if (_gcMode == 1 || (_gcMode == 0 && _pr.Valid)) { _gcMode = 1; gc = _pr.LastValue; }
                else if (_gcMode == 2 || (_gcMode == 0 && _recorder.isValid)) { _gcMode = 2; gc = _recorder.elapsedNanoseconds; }
            }
            if (_gcMode == 1 || _gcMode == 2) return gc;
            long allocated = Allocated();
            if (allocated >= 0) _gcMode = 3;
            gc = allocated >= 0 && _allocatedAt >= 0 ? allocated - _allocatedAt : 0;
            _allocatedAt = allocated;
            return gc;
        }

        void Start()
        {
            _dir = ShotRunner.Arg("-bsShotDir");
            // Show what a frame costs, not what the display allows. The values in force are written to the summary.
            int vsync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            // -bsKeepSync: evidence only. The synchronisation with the display is left as the player has it, so
            // that the run shows the frames a screen would miss (an interval of two refreshes or more) instead of
            // what a frame costs on its own. Without it, an uncapped window waits for the compositor now and then
            // (Gfx.WaitForPresentOnGfxThread), which is not a frame a player loses.
            _keepSync = ShotRunner.Has("-bsKeepSync");
            if (!_keepSync) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            // In a development Player the profiler can be switched on from script, and only then does the allocation
            // counter move (in a release Player it reads a constant: Evidence/Perf05_Q61).
            if (Debug.isDebugBuild) UnityEngine.Profiling.Profiler.enabled = true;
            if (ShotRunner.Has("-bsNoGC"))
            {
                // Evidence only: nothing is freed for the rest of the launch. It exists to tell a stall that is a
                // collection from one that is not, and it is not a setting of the game.
                try
                {
                    UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                    _noGc = UnityEngine.Scripting.GarbageCollector.GCMode == UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                }
                catch (System.Exception e) { Debug.Log("[PERF] -bsNoGC could not be applied: " + e.GetType().Name + ": " + e.Message); }
                Debug.Log("[PERF] -bsNoGC: collector " + (_noGc ? "disabled for this launch" : "NOT disabled"));
            }
            if (ShotRunner.Has("-bsNoStack"))
            {
                // Evidence only: ordinary lines keep their text but lose the stack trace that a Player puts under
                // every line, so that the two halves of what a logged line costs can be told apart.
                Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
                _noStack = true;
                Debug.Log("[PERF] -bsNoStack: ordinary lines are written without a stack trace from here on");
            }
            if (ShotRunner.Has("-bsNoLog"))
            {
                // Evidence only: nothing is logged for the rest of this launch, errors included. The files of the
                // probe are still written. It exists to tell a slow frame that comes from logged lines from one
                // that does not.
                Debug.Log("[PERF] -bsNoLog: nothing is logged from here on");
                Debug.unityLogger.logEnabled = false;
                _noLog = true;
            }
            ShotRunner.BeforeQuit += () => Write(vsync, cap);
            Debug.Log(_keepSync
                ? "[PERF] recording; synchronisation left as it is (-bsKeepSync): vsync " + vsync + ", frame-rate cap " + cap + ", display " + Screen.currentResolution.refreshRate + " Hz"
                : "[PERF] recording; vsync " + vsync + " -> 0, frame-rate cap " + cap + " -> none");
        }

        void Update()
        {
            if (Time.frameCount > 1)
            {
                bool wave = false;
                int enemies = 0;
                // The counts come through a hook that builds no string: DescribeState makes one of about 400
                // characters for every call, and asking for it here once a frame put that into the game's bill.
                if (ShotRunner.WaveEnemies != null)
                {
                    int n = ShotRunner.WaveEnemies();
                    wave = n >= 0;
                    enemies = wave ? n : 0;     // -1 means "no wave on"; as a byte it would have read as 255
                }
                _ms.Add(Time.unscaledDeltaTime * 1000f);
                _t.Add(Time.time);
                _phase.Add(wave ? (byte)1 : (byte)0);
                _enemies.Add((byte)Mathf.Min(255, enemies));
                // Ten blocks are allocated by hand in frame CalibFrame, and what the counter read around that
                // frame is kept: a counter that reports has to show them.
                int frame = Time.frameCount;
                if (frame == CalibFrame)
                {
                    _keepAlive = new byte[CalibBlocks][];
                    for (int i = 0; i < CalibBlocks; i++) _keepAlive[i] = new byte[CalibBlock];
                }
                else if (frame == CalibFrame + 1) _keepAlive = null;
                long gc = Recorded();
                if (_marker != null) ReadMarkers();
                if (frame >= CalibFrame - 2 && frame <= CalibFrame + 2) _calibRead[frame - CalibFrame + 2] = gc;
                _gcFrame.Add(gc);
                _gcSecond += gc;
                _gcTotal += gc;
                if (gc > _gcMaxFrame) _gcMaxFrame = gc;
                int collections = _noGc ? 0 : System.GC.CollectionCount(0);
                int runs = _collectionsAt < 0 ? 0 : collections - _collectionsAt;
                _collectionsAt = collections;
                _gcRuns.Add(runs);
                if (runs > 0)
                {
                    _gcRunFrames++; _gcRunMs += _ms[_ms.Count - 1];
                    if (_ms[_ms.Count - 1] > _gcRunMax) _gcRunMax = _ms[_ms.Count - 1];
                }
            }
            if (Time.time < _nextSample || string.IsNullOrEmpty(_dir)) return;
            _nextSample = Time.time + 1f;
            Sample();
        }

        // All zeros is not a game that allocates nothing (the HUD builds strings every frame, and this probe puts
        // 80 kB into frame CalibFrame): it is a Player whose counter does not report, and the summary must say so
        // rather than claim 0 B.
        bool GcOn => _gcMaxFrame > 0;

        // What the calibration frame says about the counter's unit.
        string Calibration()
        {
            // Ten arrays with a header and a length word each, and the array that holds them; the exact header
            // size is the runtime's business, so this is an amount "about", not "exactly".
            const long expected = CalibBlocks * (CalibBlock + 32) + 24 + 8L * CalibBlocks;
            var text = new StringBuilder();
            int at = 0;
            for (int k = 0; k < _calibRead.Length; k++)
            {
                if (k > 0) text.Append(", ");
                text.Append(_calibRead[k]);
                if (_calibRead[k] > _calibRead[at]) at = k;
            }
            string verdict;
            if (_calibRead[at] >= expected / 2 && _calibRead[at] <= expected * 2)
                verdict = "the counter reads bytes (largest reading is " + (100 * _calibRead[at] / expected) + "% of the amount), reported " + (at < 2 ? "before" : at == 2 ? "in" : at == 3 ? "one frame after" : "two frames after") + " the frame that allocated";
            else if (_calibRead[at] == 0) verdict = "the counter did not move: it does not report in this Player";
            else verdict = "the readings do not match the amount: the counter's unit is not established from this run";
            return text + "  ->  " + verdict;
        }

        // What is on the renderer this second. FindObjectsOfType allocates; once a second that is acceptable.
        void Sample()
        {
            var renderers = FindObjectsOfType<Renderer>();
            int visible = 0, draws = 0;
            long triangles = 0;
            foreach (var r in renderers)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                visible++;
                draws += r.sharedMaterials != null ? r.sharedMaterials.Length : 1;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh : (r is SkinnedMeshRenderer smr ? smr.sharedMesh : null);
                if (mesh == null) continue;
                for (int s = 0; s < mesh.subMeshCount && s < 8; s++) triangles += (long)(mesh.GetIndexCount(s) / 3);
            }
            int enemies = _enemies.Count > 0 ? _enemies[_enemies.Count - 1] : 0;
            string state = ShotRunner.DescribeState != null ? ShotRunner.DescribeState() : "no battle";
            _samples.Add(Time.time.ToString("0.0") + "," + enemies + "," + visible + "," + draws + "," + triangles + ",\"" + state.Replace("\"", "'") + "\"," + _gcSecond);
            _gcMaxSecond = System.Math.Max(_gcMaxSecond, _gcSecond);
            _gcSecond = 0;
            if (enemies > _maxEnemies || (enemies == _maxEnemies && draws > _maxDraws))
            {
                _maxEnemies = enemies; _maxDraws = draws; _maxRenderers = visible; _maxTriangles = triangles;
                _busySecond = _samples.Count - 1; _framesAtPeak = Time.frameCount;
            }
        }

        void Write(int vsyncBefore, int capBefore)
        {
            if (_ms.Count < 10) return;
            var sb = new StringBuilder();
            var waveMs = new List<float>();
            for (int i = 0; i < _ms.Count; i++) if (_phase[i] == 1) waveMs.Add(_ms[i]);
            var all = _ms.ToArray();
            var wave = waveMs.ToArray();
            System.Comparison<float> asc = (a, b) => a.CompareTo(b);
            System.Array.Sort(all, asc);
            System.Array.Sort(wave, asc);

            sb.AppendLine("perf label: [AUTO] machine launch with the scripted player; not a human play session, not a benchmark suite" +
                          (Debug.isDebugBuild ? "   DEVELOPMENT PLAYER: its frame times are not comparable with release builds; only the allocation figures are taken from it" : "") +
                          (ShotRunner.HudOff ? "   NO INTERFACE (-bsHud 0): measurement only, not a way to play" : "") +
                          (_noLog ? "   NOTHING LOGGED (-bsNoLog): the game's own log lines were switched off for this launch, measurement only" : "") +
                          (_noStack ? "   ordinary lines without stack traces (-bsNoStack)" : "") +
                          (_keepSync ? "   SYNCHRONISED WITH THE DISPLAY (-bsKeepSync): an interval is a whole number of refreshes; a frame a player's screen loses shows as two or more" : ""));
            sb.AppendLine("utc: " + System.DateTime.UtcNow.ToString("O") + "   build: " + Application.buildGUID + " " + Application.version);
            sb.AppendLine("device: gpu=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ", " + SystemInfo.graphicsMemorySize + " MB)");
            sb.AppendLine("         cpu=" + SystemInfo.processorType + " cores=" + SystemInfo.processorCount + "  ram=" + SystemInfo.systemMemorySize + " MB");
            sb.AppendLine("frame: " + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen + "  quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] +
                          "  vsync " + vsyncBefore + " -> 0 for the measurement, frame-rate cap " + capBefore + " -> none");
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            sb.AppendLine("pipeline: " + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "builtin") +
                          (urp != null ? "  renderScale=" + urp.renderScale + "  msaa=" + urp.msaaSampleCount + "  hdr=" + urp.supportsHDR : "") +
                          "  shadowQuality=" + QualitySettings.shadows + "  shadowDistance=" + QualitySettings.shadowDistance.ToString("0") +
                          "  timeScale=" + Time.timeScale.ToString("0.##") + "  particleShader=" + (ShotRunner.ParticleShader ?? "n/a"));
            sb.AppendLine();
            sb.AppendLine("frames recorded: " + all.Length + " (" + all.Length + " total, " + wave.Length + " while enemies were on the field)");
            Line(sb, "all frames", all);
            if (wave.Length > 0) Line(sb, "wave frames", wave);
            sb.AppendLine();
            sb.AppendLine("busiest second: enemies=" + _maxEnemies + "  renderers=" + _maxRenderers + "  draw calls (estimate: one per material on a renderer)=" + _maxDraws +
                          "  triangles=" + _maxTriangles + "  at game time " + (_busySecond >= 0 ? _samples[_busySecond].Split(',')[0] : "?") + " s");
            sb.AppendLine("frames per second (real time) around the busiest second: " + Rate(_t, _framesAtPeak));
            var battle = FindObjectOfType<Battle.BattleController>();
            sb.AppendLine("weapon fire: " + (battle != null ? battle.FxReport() : "no battle controller"));
            sb.AppendLine();
            if (GcOn && _gcFrame.Count > 0)
            {
                long waveBytes = 0, waveFrames = 0, zero = 0;
                for (int i = 0; i < _gcFrame.Count; i++)
                {
                    if (_phase[i] != 1) continue;
                    waveBytes += _gcFrame[i]; waveFrames++;
                    if (_gcFrame[i] == 0) zero++;
                }
                sb.AppendLine("managed allocation (" + ModeName[_gcMode] + ", main thread, bytes): mean " + (_gcTotal / _gcFrame.Count) + " B/frame over all frames, largest single frame " + _gcMaxFrame +
                              " B; while enemies were on the field " + (waveFrames > 0 ? waveBytes / waveFrames : 0) + " B/frame, " + (waveFrames > 0 ? 100 * zero / waveFrames : 0) +
                              "% of those frames allocated nothing; busiest second " + _gcMaxSecond + " B");
                sb.AppendLine("calibration: ten " + CalibBlock + "-byte blocks allocated by hand in frame " + CalibFrame + " (about " + (CalibBlocks * (CalibBlock + 32) + 24 + 8L * CalibBlocks) +
                              " bytes); what the counter read in frames " + (CalibFrame - 2) + " to " + (CalibFrame + 2) + ": " + Calibration());
                // The slowest frames after the first second, each with what was allocated in it and in the three frames
                // before it: a collection shows as a slow frame that follows allocation.
                sb.AppendLine("slowest frames after t = 1 s (time s, interval ms, bytes allocated in that frame / in the three frames before it, collections begun in that frame / in the one before it):");
                var order = new List<int>();
                for (int i = 0; i < _ms.Count; i++) if (_t[i] > 1f) order.Add(i);
                order.Sort((a, b) => _ms[b].CompareTo(_ms[a]));
                for (int k = 0; k < 12 && k < order.Count; k++)
                {
                    int i = order[k];
                    long before = 0;
                    for (int j = System.Math.Max(0, i - 3); j < i; j++) before += _gcFrame[j];
                    sb.AppendLine("  t " + _t[i].ToString("0.000", Inv) + "  " + _ms[i].ToString("0.00", Inv) + " ms  " + _gcFrame[i] + " / " + before + " B  " + _gcRuns[i] + " / " + (i > 0 ? _gcRuns[i - 1] : 0));
                }
            }
            else
            {
                sb.AppendLine("managed allocation: n/a (no allocation counter reports in this Player; source tried: " + ModeName[_gcMode] + ")");
            }
            // A frame counts when a collection began between two readings, and the reading is taken in the frame
            // after the work, so the pause can be the frame before the one counted.
            if (_noGc)
                sb.AppendLine("collections: none possible, the collector was switched off for this launch (-bsNoGC, evidence only)");
            else if (_gcRuns.Count > 0)
            {
                int runs = 0;
                foreach (var r in _gcRuns) runs += r;
                sb.AppendLine("collections: " + runs + " in " + _gcRunFrames + " frames of the run (count since launch " + System.GC.CollectionCount(0) + "); those frames: mean " +
                              (_gcRunFrames > 0 ? _gcRunMs / _gcRunFrames : 0).ToString("0.00", Inv) + " ms, longest " + _gcRunMax.ToString("0.00", Inv) + " ms");
                var noRun = new List<float>();
                for (int i = 0; i < _ms.Count; i++) if (_t[i] > 1f && _gcRuns[i] == 0 && _gcRuns[i > 0 ? i - 1 : 0] == 0) noRun.Add(_ms[i]);
                if (noRun.Count > 0)
                {
                    noRun.Sort();
                    sb.AppendLine("  frames after t = 1 s with none in them or in the frame before: " + noRun.Count + ", median " + P(noRun.ToArray(), 0.50).ToString("0.00", Inv) +
                                  " ms, p99 " + P(noRun.ToArray(), 0.99).ToString("0.00", Inv) + " ms, over 16.7 ms " + Over(noRun, 16.7f) + ", over 30 ms " + Over(noRun, 30f));
                }
                var runOrder = new List<int>();
                for (int i = 0; i < _ms.Count; i++) if (_gcRuns[i] > 0 && _t[i] > 1f) runOrder.Add(i);
                runOrder.Sort((a, b) => _ms[b].CompareTo(_ms[a]));
                sb.AppendLine("  the frames with one, longest first (time s, interval ms, bytes allocated in that frame):");
                for (int k = 0; k < 12 && k < runOrder.Count; k++)
                {
                    int i = runOrder[k];
                    sb.AppendLine("  t " + _t[i].ToString("0.000", Inv) + "  " + _ms[i].ToString("0.00", Inv) + " ms  " + _gcFrame[i] + " B");
                }
            }
            sb.AppendLine("second, enemies, renderers, drawCallsEstimate, triangles, state, gcBytes");
            foreach (var s in _samples) sb.AppendLine(s);

            try
            {
                var frames = new StringBuilder("frame,gameTimeS,intervalMs,phase,enemies,gcBytes,collections\n");
                for (int i = 0; i < _ms.Count; i++)
                    frames.Append(i).Append(',').Append(_t[i].ToString("0.000", Inv)).Append(',').Append(_ms[i].ToString("0.000", Inv)).Append(',').Append(_phase[i] == 1 ? "wave" : "other").Append(',').Append(_enemies[i]).Append(',').Append(i < _gcFrame.Count ? _gcFrame[i] : 0).Append(',').Append(i < _gcRuns.Count ? _gcRuns[i] : 0).Append('\n');
                System.IO.File.WriteAllText(System.IO.Path.Combine(_dir, "perf_frames.csv"), frames.ToString());
                if (_markerUs != null)
                {
                    var found = new List<int>();
                    var foundNames = new List<string>();
                    for (int k = 0; k < MarkerNames.Length; k++) if (_markerUs[k] != null) { found.Add(k); foundNames.Add(MarkerNames[k]); }
                    sb.AppendLine("engine timers read in this development Player (perf_markers.csv, microseconds): " +
                                  (found.Count > 0 ? string.Join(", ", foundNames) : "none of the names asked for exists here"));
                    if (found.Count > 0)
                    {
                        var mk = new StringBuilder("row");
                        foreach (var k in found) mk.Append(',').Append(MarkerNames[k]);
                        mk.Append('\n');
                        for (int i = 0; i < _ms.Count; i++)
                        {
                            mk.Append(i);
                            foreach (var k in found) mk.Append(',').Append(_markerUs[k][i]);
                            mk.Append('\n');
                        }
                        System.IO.File.WriteAllText(System.IO.Path.Combine(_dir, "perf_markers.csv"), mk.ToString());
                    }
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(_dir, "perf_summary.txt"), sb.ToString());
            }
            catch (System.Exception e)
            {
                Debug.Log("[PERF] could not write: " + e.Message);
            }
            Debug.Log("[PERF] summary written\n" + sb);
        }

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        static void Line(StringBuilder sb, string name, float[] sorted)
        {
            double sum = 0;
            foreach (var v in sorted) sum += v;
            int over167 = 0, over333 = 0, over50 = 0;
            foreach (var v in sorted) { if (v > 16.7f) over167++; if (v > 33.3f) over333++; if (v > 50f) over50++; }
            sb.AppendLine(name + ": mean " + (sum / sorted.Length).ToString("0.00", Inv) + " ms  median " + P(sorted, 0.50).ToString("0.00", Inv) +
                          " ms  p95 " + P(sorted, 0.95).ToString("0.00", Inv) + " ms  p99 " + P(sorted, 0.99).ToString("0.00", Inv) + " ms  worst " + sorted[sorted.Length - 1].ToString("0.00", Inv) + " ms" +
                          "  |  median " + (1000f / P(sorted, 0.50)).ToString("0", Inv) + " fps" +
                          "  |  frames over 16.7 ms: " + (100.0 * over167 / sorted.Length).ToString("0.0", Inv) + "%" +
                          ", over 33.3 ms: " + (100.0 * over333 / sorted.Length).ToString("0.0", Inv) + "%" +
                          ", over 50 ms: " + (100.0 * over50 / sorted.Length).ToString("0.0", Inv) + "%");
        }

        static int Over(List<float> sorted, float limit)
        {
            int n = 0;
            foreach (var v in sorted) if (v > limit) n++;
            return n;
        }

        static float P(float[] sorted, double q)
        {
            double pos = (sorted.Length - 1) * q;
            int lo = (int)System.Math.Floor(pos), hi = (int)System.Math.Ceiling(pos);
            return (float)(sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo));
        }

        // Real frames per second in the second before and the second after a given frame index.
        static string Rate(List<float> t, int frame)
        {
            if (t.Count == 0) return "n/a";
            int i0 = Mathf.Clamp(frame - 300, 0, t.Count - 1), i1 = Mathf.Clamp(frame - 1, 0, t.Count - 1);
            if (i1 - i0 < 10 || t[i1] <= t[i0]) return "n/a";
            return ((i1 - i0) / (t[i1] - t[i0])).ToString("0", Inv) + " fps";
        }
    }
}
