// How the game is shown and what is kept of it between starts (2026-11-29, the Polish Phase): full screen or a
// window, how large, on which display, at which quality level, and how loud.
//
// What a player sees now (Docs/VERIFICATION_LOG.md 10.0): the game used to open as a 1920x1080 window that could
// not be resized; nothing was kept; the only way to set anything was a launch argument. From here:
//   - A player's launch (no evidence arguments) reads the choices in GameSettings and applies them: the display
//     mode, the window's size, the quality level and the volumes. A first launch finds no file and opens borderless
//     full screen at the desktop's resolution, which is what the player asked for.
//   - The settings panel changes them at once and saves them. Alt+Enter is the Player's own switch
//     (ProjectSettings: allowFullscreenSwitch) and is left to it: what it changes is noticed below and kept, so that
//     the next start opens the way the player last had it. A window resized by hand is kept too. F11 is the game's
//     own switch between borderless full screen and the window.
//   - A launch that asks for evidence (-bsShotDir) is not managed at all: nothing is read, nothing is saved, F11 is
//     dead, and -bsDisplay "<key=value,...>" applies a display state for that launch only (for capturing the game
//     at a mode or a size). The quality of an evidence launch stays with -bsQuality as before.
//   - The quality level is the one the player chose, else the one the project names for the platform. An evidence
//     switch can no longer leave the player at another level: -bsQuality is for its launch only, and the player's
//     choice (or the platform default) is applied at every start of a player's launch.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class DisplaySetup
    {
        /// <summary>
        /// How the game is shown. There are two: the borderless full screen (the window covers the display and the
        /// game is drawn at the desktop's size) and a window. "Maximized" and "exclusive" were asked for on
        /// 2026-11-29 for the check of the modes; on this Player both came out as the borderless full screen (the
        /// project's swap chain is the flip model), so they are not modes of this game (Evidence/Q166_full_maximized,
        /// Q166_full_exclusive).
        /// </summary>
        public enum Mode { Borderless = 0, Window = 1 }

        /// <summary>A player's launch: the choices are read (or the defaults stand), applied and saved on change.</summary>
        public static bool Loaded { get; private set; }
        /// <summary>An evidence launch with -bsDisplay: a state is applied for this launch and nothing is saved.</summary>
        public static bool Forced { get; private set; }
        public static bool Managing => Data != null;
        public static SettingsData Data { get; private set; }

        /// <summary>Raised after the data changed, by the panel, by Alt+Enter, by a resized window or by a reset.</summary>
        public static event Action Changed;

        static bool _started;
        static bool _pending;           // a mode or a size was asked for and the screen has not shown it yet
        static float _pendingUntil;     // ... after this long it is taken as shown (a switch of mode takes frames)
        static float _resizeSince = -1f;  // when a window being resized by hand was last seen at its present size

        /// <summary>
        /// Whether the window is ours to place: the Player of a desktop. Elsewhere — Android (the Rokid device
        /// build), iOS, WebGL — Screen.mainWindowDisplayInfo throws NotSupportedException. It did so on the device on
        /// 2026-12-01: Host.Awake stopped at its first line, the DisplaySetup.Start below, and nothing of the game was
        /// made after the Unity logo (Evidence/ar03/device_h1). There nothing is managed and the defaults stand, as in
        /// an evidence launch.
        /// </summary>
        public static bool WindowIsOurs(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.LinuxEditor:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Called once from Host.Awake, before the first frame.</summary>
        public static void Start()
        {
            if (_started) return;
            _started = true;
            if (!WindowIsOurs(Application.platform)) return;
            string spec = ShotRunner.Arg("-bsDisplay");
            bool evidence = ShotRunner.Requested;
            if (evidence && spec == null) return;      // an evidence launch shows what its launch arguments say, as before
            SettingsData d = evidence ? Parse(spec) : GameSettings.Parse(GameSettings.ReadText());
            if (d == null) d = new SettingsData();
            d.Clamp();
            Data = d;
            if (evidence) Forced = true; else Loaded = true;
            ApplyDisplay();
            if (d.quality >= 0 && d.quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != d.quality)
                QualitySettings.SetQualityLevel(d.quality, true);
            Battle.BattleSound.ApplyVolumes(d);
        }

        /// <summary>-bsDisplay "mode=borderless|window,w=1600,h=900". Anything left out stays at its default.</summary>
        static SettingsData Parse(string spec)
        {
            var d = new SettingsData();
            foreach (string part in spec.Split(','))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq).Trim(), value = part.Substring(eq + 1).Trim();
                if (key == "mode")
                {
                    if (value.Equals("borderless", StringComparison.OrdinalIgnoreCase)) d.mode = (int)Mode.Borderless;
                    else if (value.Equals("window", StringComparison.OrdinalIgnoreCase)) d.mode = (int)Mode.Window;
                    else Debug.LogWarning("[DISPLAY] -bsDisplay: no mode named '" + value + "'; borderless");
                }
                else if (key == "w") { if (int.TryParse(value, out int w)) d.width = w; }
                else if (key == "h") { if (int.TryParse(value, out int h)) d.height = h; }
                else if (key == "q") { if (int.TryParse(value, out int q)) d.quality = q; }
            }
            return d;
        }

        /// <summary>Asks the Player for the mode and size in the data. A first window without a chosen size is four fifths of the display.</summary>
        static void ApplyDisplay()
        {
            var d = Data;
            var info = Screen.mainWindowDisplayInfo;
            int dw = info.width > 0 ? info.width : Screen.currentResolution.width;
            int dh = info.height > 0 ? info.height : Screen.currentResolution.height;
            switch ((Mode)d.mode)
            {
                case Mode.Window:
                    {
                        int w = d.width, h = d.height;
                        if (w <= 0 || h <= 0 || w > dw || h > dh) { w = Fit(dw * 4 / 5, 16); h = Fit(dh * 4 / 5, 16); }
                        Screen.SetResolution(Mathf.Clamp(w, 640, dw), Mathf.Clamp(h, 400, dh), FullScreenMode.Windowed);
                        break;
                    }
                default:
                    Screen.SetResolution(dw, dh, FullScreenMode.FullScreenWindow);
                    break;
            }
            _pending = true;
            _pendingUntil = Time.realtimeSinceStartup + 8f;
            _resizeSince = -1f;
        }

        static int Fit(int v, int step) => Mathf.Max(step, v / step * step);

        /// <summary>
        /// What the Player is showing right now, read from the screen rather than from the data. Every full screen
        /// the Player reports is the borderless one (see Mode).
        /// </summary>
        public static Mode Seen() => Screen.fullScreenMode == FullScreenMode.Windowed ? Mode.Window : Mode.Borderless;

        /// <summary>Called every frame from Host.Update: notices what was changed without this class, and reads F11.</summary>
        public static void Tick()
        {
            if (!Managing) return;
            float now = Time.realtimeSinceStartup;
            Mode seen = Seen();
            // A change asked for here is left alone until the screen shows it (or until it is clear that it will not).
            if (_pending && (seen == (Mode)Data.mode || now > _pendingUntil)) _pending = false;
            if (!_pending && _step != Step.None)
            {
                // The way to another display: the window is up (ToWindow), it is moved (Move), then the mode comes back.
                if (_step == Step.ToWindow) MoveWindow(Monitors()[Mathf.Clamp(_stepIndex, 0, Monitors().Count - 1)]);
                else { _step = Step.None; if (_stepMode != (int)Mode.Window) SetMode((Mode)_stepMode); }
            }
            if (!_pending)
            {
                if ((int)seen != Data.mode)
                {
                    // Not this class: Alt+Enter (the Player's own) or a system request. It is what the player wanted, so it is kept.
                    Data.mode = (int)seen;
                    if (seen == Mode.Window) { Data.width = Screen.width; Data.height = Screen.height; }
                    Commit();
                    Debug.Log("[DISPLAY] the Player changed to " + seen + " " + Screen.width + "x" + Screen.height + " (Alt+Enter or the system); kept");
                    Changed?.Invoke();
                }
                else if (seen == Mode.Window && Screen.width > 0 && (Screen.width != Data.width || Screen.height != Data.height))
                {
                    // The window is being resized by hand: its size is kept once it has stood still for a moment.
                    if (_resizeSince < 0f) _resizeSince = now;
                    else if (now - _resizeSince > 0.6f)
                    {
                        Data.width = Screen.width; Data.height = Screen.height; _resizeSince = -1f;
                        Commit();
                        Changed?.Invoke();
                    }
                }
                else _resizeSince = -1f;
            }
            if (Loaded && BattleInput.GetKeyDown(KeyCode.F11)) SetMode(Data.mode == (int)Mode.Window ? Mode.Borderless : Mode.Window);
        }

        static void Commit()
        {
            if (Loaded) GameSettings.Save(Data);
        }

        public static void SetMode(Mode m)
        {
            if (!Managing) return;
            Data.mode = (int)m;
            ApplyDisplay();
            Commit();
            Changed?.Invoke();
        }

        /// <summary>The window at this size (and in the window mode).</summary>
        public static void SetWindow(int width, int height)
        {
            if (!Managing) return;
            Data.width = width; Data.height = height; Data.mode = (int)Mode.Window;
            ApplyDisplay();
            Commit();
            Changed?.Invoke();
        }

        public static int Quality => QualitySettings.GetQualityLevel();
        public static string[] QualityNames => QualitySettings.names;

        public static void SetQuality(int level)
        {
            if (!Managing) return;
            level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
            Data.quality = level;
            if (QualitySettings.GetQualityLevel() != level)
            {
                QualitySettings.SetQualityLevel(level, true);
                // The project's three lower levels have the realtime reflection probes off; without them every metal is
                // near-black for the whole game (Q158, VERIFICATION_LOG 9.52). Host.Awake switches them on for the level
                // the game starts with; a level chosen here gets the same.
                if (!QualitySettings.realtimeReflectionProbes) QualitySettings.realtimeReflectionProbes = true;
            }
            Commit();
            Changed?.Invoke();
        }

        /// <summary>The quality level a player's launch opens with: the one chosen, else the one the project names for the platform.</summary>
        public static int QualityAtStart(int platformDefault) =>
            Data != null && Data.quality >= 0 && Data.quality < QualitySettings.names.Length ? Data.quality : platformDefault;

        /// <summary>Everything back to what a first launch has, and saved: the quality to "not chosen", which is the project's level for the platform.</summary>
        public static void ResetDefaults()
        {
            if (!Managing) return;
            Data = new SettingsData();
            ApplyDisplay();
            int level = Host.DefaultQualityLevel();
            if (QualitySettings.GetQualityLevel() != level)
            {
                QualitySettings.SetQualityLevel(level, true);
                if (!QualitySettings.realtimeReflectionProbes) QualitySettings.realtimeReflectionProbes = true;
            }
            Battle.BattleSound.ApplyVolumes(Data);
            Commit();
            Changed?.Invoke();
        }

        public static void SetVolume(float master, float music, float battle, float ui, float ambient)
        {
            if (!Managing) return;
            Data.master = master; Data.music = music; Data.battle = battle; Data.ui = ui; Data.ambient = ambient;
            Battle.BattleSound.ApplyVolumes(Data);
            Commit();
            Changed?.Invoke();
        }

        // ---------------------------------------------------------------- sizes and displays

        public struct Size { public int width, height, hz; public override string ToString() => width + "×" + height; }

        /// <summary>
        /// The sizes the display reports it can show, largest first, each once with its highest refresh rate
        /// (Screen.resolutions repeats a size for every refresh rate). In the Editor, where the list holds the one
        /// size of the Game view, that size alone is given.
        /// </summary>
        public static List<Size> Sizes()
        {
            var all = new List<Size>();
            foreach (var r in Screen.resolutions) all.Add(new Size { width = r.width, height = r.height, hz = (int)Math.Round(r.refreshRateRatio.value) });
            var list = Distinct(all);
            if (list.Count == 0)
            {
                var c = Screen.currentResolution;
                list.Add(new Size { width = c.width, height = c.height, hz = (int)Math.Round(c.refreshRateRatio.value) });
            }
            return list;
        }

        /// <summary>
        /// The sizes of a list with each size once, at its highest refresh rate, largest first (and the taller before
        /// the lower of one width). Sizes too small to be a window (under 640x400) are left out.
        /// </summary>
        public static List<Size> Distinct(IEnumerable<Size> all)
        {
            var best = new Dictionary<long, Size>();
            foreach (var r in all)
            {
                if (r.width < 640 || r.height < 400) continue;
                long key = (long)r.width << 32 | (uint)r.height;
                if (!best.TryGetValue(key, out var s) || r.hz > s.hz) { s.width = r.width; s.height = r.height; s.hz = r.hz; best[key] = s; }
            }
            var list = new List<Size>(best.Values);
            list.Sort((a, b) => a.width != b.width ? b.width.CompareTo(a.width) : b.height.CompareTo(a.height));
            return list;
        }

        /// <summary>The display the window is on now.</summary>
        public static DisplayInfo Display => Screen.mainWindowDisplayInfo;

        public struct Monitor { public int index, width, height; public DisplayInfo info; }

        /// <summary>
        /// The displays of the desktop, as the Player lists them (Screen.GetDisplayLayout). To show the game on
        /// another display the window is moved there first (MoveToDisplay); full screen then is that display's.
        /// </summary>
        public static List<Monitor> Monitors()
        {
            var infos = new List<DisplayInfo>();
            Screen.GetDisplayLayout(infos);
            var list = new List<Monitor>(infos.Count);
            for (int i = 0; i < infos.Count; i++) list.Add(new Monitor { index = i, width = infos[i].width, height = infos[i].height, info = infos[i] });
            return list;
        }

        /// <summary>
        /// Shows the game on display `index` (as Monitors numbers them). In the window mode the window is moved to the
        /// middle of that display at once. In a full screen mode the game goes to a window first, the window is moved,
        /// and the mode is asked for again once it stands there: a full screen window is the display's it stands on.
        /// </summary>
        public static void MoveToDisplay(int index)
        {
            if (!Managing) return;
            var list = Monitors();
            if (index < 0 || index >= list.Count || list[index].width <= 0) return;
            _stepIndex = index;
            if ((Mode)Data.mode != Mode.Window)
            {
                _stepMode = Data.mode;
                _step = Step.ToWindow;
                SetMode(Mode.Window);
                Debug.Log("[DISPLAY] to display " + index + ": window first, then the move, then " + (Mode)_stepMode);
            }
            else MoveWindow(list[index]);
        }

        // The way to another display in a full screen mode, followed through in Tick.
        enum Step { None, ToWindow, Move }
        static Step _step;
        static int _stepMode, _stepIndex;

        static void MoveWindow(Monitor m)
        {
            // The place is given in the display's own coordinates (the Player takes the display and the place on it).
            int x = Mathf.Max(0, (m.width - Screen.width) / 2), y = Mathf.Max(0, (m.height - Screen.height) / 2);
            Screen.MoveMainWindowTo(m.info, new Vector2Int(x, y));
            _pending = true;
            _pendingUntil = Time.realtimeSinceStartup + 2f;
            _step = Step.Move;
            Debug.Log("[DISPLAY] window moved to display " + m.index + " at " + x + "," + y + " of " + m.width + "x" + m.height);
        }

        public static void SetReduceMotion(bool on)
        {
            if (!Managing) return;
            Data.reduceMotion = on;
            Commit();
            Changed?.Invoke();
        }

        public static string Describe()
        {
            var d = Display;
            var c = Screen.currentResolution;
            return "screen=" + Screen.width + "x" + Screen.height + " mode=" + Seen() + " desktop=" + c.width + "x" + c.height + "@" + c.refreshRateRatio.value.ToString("0.##") +
                   " display=" + d.width + "x" + d.height + "@" + d.refreshRate.value.ToString("0.##") + " windowAt=" + Screen.mainWindowPosition +
                   " quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] + " managed=" + (Loaded ? "player" : Forced ? "forced" : "no");
        }
    }
}
