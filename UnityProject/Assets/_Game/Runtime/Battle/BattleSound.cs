// Battle sound, second version (2026-11-29, the Polish Phase). Every sound is SYNTHESISED when the battle starts, by
// SoundKit (the recipes, pure C#); this file makes the AudioClips, decides where a sound comes from in the picture,
// and runs the beds. There is no audio asset, nothing downloaded, nothing paid for; it is the project's own work.
// NOBODY HAS HEARD IT BY EAR: the clips are checked for levels, for their spectra (Tools\sim\soundkit) and for the
// events that trigger them.
//
// Layout without an AudioMixer asset (the scene is assembled at runtime, and mixer groups are editor assets): six
// "buses", each with its own gain and its own pool of voices. A sound's loudness is its bus gain times the sound's
// gain (the gains were set from each clip's measured loudness, so that sounds of one kind come out at one level);
// nobody sets a voice's volume by hand.
//
//   Sfx       the three weapons (shot and wind-up), impacts, units falling, guards hit or lost, spears, the core, 断界将's blows
//   Ui        clicks, placing a guard, a rejected command, a card taken
//   Stinger   the gong at the start of a wave, the two motifs at the end, 断界将's coming and its horn
//   Rift      a link opening, a unit carried and let out, a link closing; the bed while a link is open
//   Ambience  the wind, the core's hum, the wind chimes
//   Music     the bed of plucked strings over a drone (calm in a preparation, with a drum in a wave, minor and faster
//             in the fight with 断界将)
//
// What is new against the first version (2026-11-26):
//   - each sound that repeats has three variants (SoundKit.Variants), taken in turn;
//   - a sound comes from where it happens: panned by its place in the picture (BattleController.SndAt), and a little
//     quieter when it is far up the field;
//   - beds: the wind, the core's hum (it swells while the core charges), a shimmer while a link is open, wind chimes
//     every few seconds, and music that follows the phase of the run;
//   - the clips are made on another thread while the opening is on screen (in a launch with a shot folder they are
//     made before anything else, so that the first gong is counted).
// -bsSound 0 starts without sound (no clips are made). -bsSound dump runs the sounds with the listener at zero and
// writes the clips: a launch for the files and the count of what was triggered. -bsSound log (2026-11-30) is dump
// with the listener where a player has it: the sounds are heard (or reach the sound card when the desktop is muted)
// and the list of what was played is still written, for a recording of the sound card's output. M mutes and unmutes.
// With -bsShotDir every clip is written to Sound/<name>.wav next to the screenshots.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using BeyondSight.Boot;

namespace BeyondSight.Battle
{
    public sealed class BattleSound : MonoBehaviour
    {
        public enum Bus { Sfx, Ui, Stinger, Rift, Ambience, Music, Count }

        /// <summary>
        /// Levels of the buses (linear amplitude) and how many voices each may use at once. BusGain is BusGainBase times
        /// the player's volumes (ApplyVolumes); it is read when a sound starts, and loops take it at once.
        /// </summary>
        public static readonly float[] BusGainBase = { 0.90f, 0.80f, 0.90f, 0.90f, 1.00f, 1.00f };
        public static readonly float[] BusGain = { 0.90f, 0.80f, 0.90f, 0.90f, 1.00f, 1.00f };
        // Sixteen voices for the weapons and what they hit: the clips carry a tail of room now, and in a wave several
        // of them are heard at once (with ten, 18 falls and 10 spears found no voice free in Q177_sound1xb).
        public static readonly int[] BusVoices = { 16, 5, 3, 5, 2, 1 };
        // What everything is multiplied by at the end. 0.9 let the busiest seconds of the standard game reach +2.3 dBFS
        // (the run's track mixed again offline: Tools\py\sound_mix.py, Q177_sound1xb); at 0.6 the peak of Q178_sound1x's
        // track is about -1.5 dBFS.
        const float Listener = 0.6f;
        static BattleSound _live;       // the one running, for a volume changed while a loop is playing

        /// <summary>
        /// How loud each sound is on its bus (set from the loudness of each clip as measured by Tools\sim\soundkit, so
        /// that a shot, a hit, a fall each come out at the level chosen for them), and the shortest time between two
        /// of the same sound (seconds, real time). Fire and impact sounds are quiet on purpose: they repeat a few times
        /// a second for a whole run.
        /// </summary>
        static readonly (string name, Bus bus, float gain, float minGap)[] Book =
        {
            ("bolt_fire",    Bus.Sfx, 0.74f, 0.06f),
            ("pierce_fire",  Bus.Sfx, 0.83f, 0.06f),
            ("frost_fire",   Bus.Sfx, 1.24f, 0.08f),
            ("bolt_wind",    Bus.Sfx, 0.21f, 0.25f),
            ("pierce_wind",  Bus.Sfx, 0.68f, 0.30f),
            ("frost_wind",   Bus.Sfx, 0.20f, 0.30f),
            ("hit_stone",    Bus.Sfx, 0.95f, 0.05f),
            ("hit_metal",    Bus.Sfx, 1.28f, 0.05f),
            ("hit_ice",      Bus.Sfx, 1.32f, 0.06f),
            ("enemy_down",   Bus.Sfx, 0.51f, 0.07f),
            ("guard_hurt",   Bus.Sfx, 0.65f, 0.12f),
            ("guard_lost",   Bus.Sfx, 0.82f, 0.30f),
            ("core_hit",     Bus.Sfx, 1.48f, 0.25f),
            ("core_charge",  Bus.Sfx, 0.36f, 0.90f),
            ("core_shot",    Bus.Sfx, 1.19f, 0.50f),
            ("core_alarm",   Bus.Stinger, 1.10f, 1.00f),     // 2026-11-30: the core has lost half or three quarters of its life
            ("spear_throw",  Bus.Sfx, 0.74f, 0.10f),
            ("spear_land",   Bus.Sfx, 0.69f, 0.08f),
            ("ui_click",     Bus.Ui,  0.72f, 0.04f),
            ("ui_hover",     Bus.Ui,  0.25f, 0.06f),         // 2026-11-30: the pointer coming onto a card: 6-11 dB under ui_click (the three takes differ by 5 dB)
            ("ui_place",     Bus.Ui,  0.85f, 0.10f),
            ("ui_reject",    Bus.Ui,  0.33f, 0.12f),
            ("upgrade_take", Bus.Ui,  1.23f, 0.50f),
            ("wave_start",   Bus.Stinger, 1.57f, 1.00f),
            ("wave_held",    Bus.Stinger, 0.70f, 1.00f),     // 2026-11-30: a wave held, nothing lost in it (three bells; the clip alone is -16.9 dBFS rms, 0.70 puts it with the others); heard as the choice of cards opens
            ("wave_cost",    Bus.Stinger, 0.70f, 1.00f),     // 2026-11-30: a wave held at a cost (two bells)
            ("victory",      Bus.Stinger, 1.35f, 2.00f),
            ("defeat",       Bus.Stinger, 1.15f, 2.00f),
            ("boss_come",    Bus.Stinger, 1.33f, 2.00f),
            ("boss_horn",    Bus.Stinger, 0.95f, 3.00f),
            ("rift_open",    Bus.Rift, 1.02f, 0.30f),
            ("rift_carry",   Bus.Rift, 0.83f, 0.20f),
            ("rift_arrive",  Bus.Rift, 0.88f, 0.15f),
            ("rift_close",   Bus.Rift, 0.81f, 0.20f),
            ("boss_break",   Bus.Rift, 0.84f, 1.00f),
            ("boss_slam",    Bus.Sfx, 1.14f, 0.30f),
            ("boss_step",    Bus.Sfx, 0.19f, 0.30f),         // 2026-11-30: each footfall of 断界将 while it walks: a tenth of the slam's energy (the clip's own rms is high: a dense low thud)
            ("shield_up",    Bus.Rift, 0.59f, 1.00f),
            ("shield_down",  Bus.Rift, 1.50f, 1.00f),
            ("boss_rage",    Bus.Stinger, 0.78f, 2.00f),
            // The beds (loops).
            ("wind_loop",    Bus.Ambience, 0.17f, 0f),
            ("core_hum",     Bus.Ambience, 0.07f, 0f),
            ("chime_0",      Bus.Ambience, 0.28f, 0f), ("chime_1", Bus.Ambience, 0.24f, 0f), ("chime_2", Bus.Ambience, 0.25f, 0f),
            ("chime_3",      Bus.Ambience, 0.21f, 0f), ("chime_4", Bus.Ambience, 0.18f, 0f), ("chime_5", Bus.Ambience, 0.18f, 0f),
            ("rift_loop",    Bus.Rift, 0.20f, 0f),
            ("music_calm",   Bus.Music, 0.29f, 0f),
            ("music_wave",   Bus.Music, 0.32f, 0f),
            ("music_boss",   Bus.Music, 0.36f, 0f),
        };

        /// <summary>The loops, and the level each is wanted at right now (0: not playing).</summary>
        static readonly string[] Loops = { "wind_loop", "core_hum", "rift_loop", "music_calm", "music_wave", "music_boss" };

        sealed class Voice
        {
            public AudioSource source;
            public float until;       // unscaled time when the clip it plays ends
            // What its volume was made of, so that it can be made again when the player moves a volume while it plays.
            public Bus bus;
            public float gain, volume, db;
            public float Level => Mathf.Clamp01(BusGain[(int)bus] * gain * volume * dB(db));
        }

        readonly Dictionary<string, AudioClip[]> _clips = new Dictionary<string, AudioClip[]>();
        readonly Dictionary<string, int> _index = new Dictionary<string, int>();
        readonly List<Voice>[] _voices = new List<Voice>[(int)Bus.Count];
        readonly float[] _lastAt = new float[Book.Length];
        readonly int[] _played = new int[Book.Length], _nextVariant = new int[Book.Length];
        // Why a sound was not played: too soon after the last one of its kind, no voice free on its bus, or the clips
        // were not made yet (a player's launch makes them on another thread).
        readonly int[] _skippedGap = new int[Book.Length], _skippedBusy = new int[Book.Length], _skippedEarly = new int[Book.Length];
        readonly Dictionary<string, AudioSource> _loopSource = new Dictionary<string, AudioSource>();
        readonly Dictionary<string, float> _loopWant = new Dictionary<string, float>(), _loopHave = new Dictionary<string, float>();
        public bool Muted { get; private set; }
        bool _silent;                                   // -bsSound dump: the listener is at zero for the whole run
        /// <summary>While the battle is paused nothing is played except the wind (the pause button itself still is).</summary>
        public bool Paused;
        int _rate = 48000;
        volatile Dictionary<string, SoundKit.Clip[]> _built;
        bool _installed;
        float _hum = 0.35f;                             // how loud the core's hum is wanted (0 .. 1)
        string _bed = "calm";                           // the music the run is in: calm, wave, boss, end (nothing)
        float _duckUntil;                               // a stinger: the music and the wind step back until then
        float _chimeAt = 6f;

        public bool Installed => _installed;
        public string Status
        {
            get
            {
                int clips = 0;
                foreach (var c in _clips.Values) clips += c.Length;
                return "clips=" + clips + " in " + _clips.Count + " kinds" + (_installed ? "" : " (still being made)") + " muted=" + Muted + " silent=" + _silent + " played=" + Report();
            }
        }

        /// <summary>
        /// The player's volumes onto the buses (2026-11-29, the settings panel): the master volume times the group's.
        /// battle: the weapons, impacts, the core, the gongs and horns and the rift; ui: the interface; ambient: the
        /// wind, the hum and the chimes; music: the bed. Every slider is squared, so that its middle is about half as
        /// loud. All at 1 is the mix as designed (BusGainBase). A loop that is playing is brought to the new level at
        /// once; other sounds take it when they next start. The evidence launches do not come here.
        /// </summary>
        public static void ApplyVolumes(BeyondSight.Boot.SettingsData d)
        {
            float master = Sq(d.master);
            float[] group = { Sq(d.battle), Sq(d.ui), Sq(d.battle), Sq(d.battle), Sq(d.ambient), Sq(d.music) };
            for (int b = 0; b < (int)Bus.Count && b < BusGainBase.Length; b++) BusGain[b] = Mathf.Clamp01(BusGainBase[b] * group[b] * master);
            if (_live != null) _live.ReloadLoops();
        }

        static float Sq(float f) => Mathf.Clamp01(f) * Mathf.Clamp01(f);

        public static SettingsData SpatialLevels { get; private set; }
        static SettingsData LoadLevels()
        {
            var data = GameSettings.Parse(GameSettings.ReadText()) ?? new SettingsData();
            data.Clamp();
            return data;
        }

        public static void StepLevel(int group)
        {
            var d = SpatialLevels;
            float Cycle(float v) => v < .24f ? .25f : v < .49f ? .5f : v < .74f ? .75f : v < .99f ? 1f : 0f;
            if (group == 0) d.master = Cycle(d.master);
            if (group == 1) d.music = Cycle(d.music);
            if (group == 2) d.ambient = d.ui = d.battle = Cycle(d.battle);
            ApplyVolumes(d);
            if (!GameSettings.Save(d)) Debug.LogWarning("[Audio] volume changed for this session only");
        }

        void OnDestroy()
        {
            if (_live == this) _live = null;
            foreach (var variants in _clips.Values)
                foreach (var clip in variants) if (clip != null) Destroy(clip);
        }

        void ReloadLoops()
        {
            foreach (var kv in _loopSource) if (kv.Value != null && _loopHave.TryGetValue(kv.Key, out float have)) kv.Value.volume = LoopLevel(kv.Key, have);
        }

        void Awake()
        {
            _silent = ShotRunner.Arg("-bsSound") == "dump";
            _live = this;
            if (LaunchContext.HasSpatialInput) ApplyVolumes(SpatialLevels = LoadLevels());
            int sr = AudioSettings.outputSampleRate;
            if (sr < 22050 || sr > 96000) sr = 48000;
            _rate = sr;
            for (int k = 0; k < Book.Length; k++) _index[Book[k].name] = k;
            for (int b = 0; b < (int)Bus.Count; b++)
            {
                _voices[b] = new List<Voice>();
                for (int i = 0; i < BusVoices[b]; i++)
                {
                    var src = new GameObject("Voice_" + (Bus)b + "_" + i).AddComponent<AudioSource>();
                    src.transform.SetParent(transform, false);
                    src.playOnAwake = false;
                    src.spatialBlend = 0f;               // 2D: where a sound comes from is set as a pan (panStereo)
                    src.rolloffMode = AudioRolloffMode.Linear;
                    _voices[b].Add(new Voice { source = src });
                }
            }
            AudioListener.volume = _silent ? 0f : Listener;
            // A gap is measured from the last play; "never played" must not count as "just played", or the first
            // sounds of a run, a second after launch, are held back (the first wave's gong was: 4 waves, 3 gongs).
            for (int k = 0; k < _lastAt.Length; k++) _lastAt[k] = -1000f;
            if (ShotRunner.Requested)
            {
                // A launch for evidence: everything is there before the first frame, and the first gong is counted.
                Install(SoundKit.Build(sr, SoundKit.MusicRate));
            }
            else
            {
                // A player's launch: the clips are made on another thread while the opening is on screen (about two
                // seconds) and put in a few at a time, so that no one frame pays for them. Nothing asks for a sound
                // in the first second of a preparation but the interface, which then goes without a tick.
                var thread = new Thread(() => _built = SoundKit.Build(sr, SoundKit.MusicRate)) { IsBackground = true, Name = "SoundKit" };
                thread.Start();
                StartCoroutine(InstallWhenBuilt());
            }
        }

        IEnumerator InstallWhenBuilt()
        {
            while (_built == null) yield return null;
            var clips = _built;
            _built = null;
            int n = 0;
            foreach (var entry in clips)
            {
                // The wind first: it is the one thing that should be there from the first second.
                MakeClips(entry.Key, entry.Value);
                if (++n % 8 == 0) yield return null;
            }
            FinishInstall();
        }

        void Install(Dictionary<string, SoundKit.Clip[]> clips)
        {
            foreach (var entry in clips) MakeClips(entry.Key, entry.Value);
            FinishInstall();
        }

        void MakeClips(string name, SoundKit.Clip[] variants)
        {
            var made = new AudioClip[variants.Length];
            for (int v = 0; v < variants.Length; v++)
            {
                var c = variants[v];
                int rate = name.StartsWith("music_", StringComparison.Ordinal) ? SoundKit.MusicRate : _rate;
                var clip = AudioClip.Create(name + (variants.Length > 1 ? "_" + (v + 1) : ""), c.Length, c.Stereo ? 2 : 1, rate, false);
                if (c.Stereo)
                {
                    var both = new float[c.Length * 2];
                    for (int i = 0; i < c.Length; i++) { both[2 * i] = c.l[i]; both[2 * i + 1] = c.r[i]; }
                    clip.SetData(both, 0);
                }
                else clip.SetData(c.m, 0);
                made[v] = clip;
            }
            _clips[name] = made;
        }

        void FinishInstall()
        {
            _installed = true;
            Debug.Log("[Audio] installed=" + _clips.Count + " muted=" + Muted + " silent=" + _silent +
                      " listener=" + AudioListener.volume + " music=" + BusGain[(int)Bus.Music] + " sfx=" + BusGain[0]);
            foreach (string loop in Loops)
            {
                int k = _index[loop];
                var src = new GameObject("Loop_" + loop).AddComponent<AudioSource>();
                src.transform.SetParent(transform, false);
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.priority = 64;
                src.loop = true;
                src.clip = _clips[loop][0];
                src.volume = 0f;
                _loopSource[loop] = src;
                _loopWant[loop] = 0f; _loopHave[loop] = 0f;
            }
            DumpClips();
            _loopWant["wind_loop"] = 1f;
            _loopWant["core_hum"] = 1f;             // its level is the core's state (_hum), not an on and off
            LogBed("wind", 1f);
            WantBed();
            if (_linkOpen) _loopWant["rift_loop"] = 1f;
        }

        /// <summary>
        /// Plays a named sound. Returns false, and plays nothing, when the sound is unknown, muted or paused, when the
        /// same sound came too soon, when every voice of its bus is busy, or when the clips are not made yet. `pan` is
        /// where it comes from in the picture (-1 the left edge, 1 the right).
        /// </summary>
        public bool Play(string name, float volume = 1f, float pitch = 1f, bool loop = false, float pan = 0f, Vector3? point = null)
        {
            if (!_index.TryGetValue(name, out int k)) return false;
            if (Muted) return false;
            var (sound, bus, gain, minGap) = Book[k];
            if (Paused && bus != Bus.Ambience && name != "ui_click") return false;
            if (!_installed || !_clips.TryGetValue(name, out var clips)) { _skippedEarly[k]++; return false; }
            float now = Time.unscaledTime;
            if (!loop && now - _lastAt[k] < minGap) { _skippedGap[k]++; return false; }
            Voice free = null;
            // A voice is busy until the clip it started has run out, by our own clock. AudioSource.isPlaying was
            // used first and was not reliable on the frame a voice is created (Evidence/Q47_main: wind_loop=0).
            foreach (var v in _voices[(int)bus])
                if (now >= v.until) { free = v; break; }
            if (free == null) { _skippedBusy[k]++; return false; }
            _lastAt[k] = now;
            _played[k]++;
            FirstUse.Mark("snd:" + name);
            var jitter = UnityEngine.Random.Range(0f, 1f);
            float db = 2f * (UnityEngine.Random.Range(0f, 1f) - 0.5f) * 2f;               // plus or minus 2 dB
            // The variants go round: a volley is never the same take twice running.
            AudioClip clip = clips[clips.Length > 1 ? _nextVariant[k]++ % clips.Length : 0];
            free.bus = bus; free.gain = gain; free.volume = volume; free.db = db;
            free.source.volume = free.Level;
            free.source.spatialBlend = point.HasValue ? .72f : 0f;
            free.source.priority = bus == Bus.Stinger || bus == Bus.Rift ? 40 : bus == Bus.Ui ? 80 : 130;
            if (point.HasValue)
            {
                free.source.transform.position = point.Value;
                free.source.minDistance = 10f;
                free.source.maxDistance = 85f;
                free.source.dopplerLevel = 0f;
            }
            free.source.panStereo = Mathf.Clamp(pan, -1f, 1f);
            free.source.pitch = pitch * (1f + 0.03f * (jitter - 0.5f) * 2f);             // a third of a semitone either way
            free.source.clip = clip;
            free.source.loop = loop;
            free.until = now + (loop ? 1e9f : clip.samples / (float)clip.frequency / free.source.pitch) + 0.02f;
            free.source.Play();
            // -bsSound dump, or log, with a shot folder: every sound that was played, with when, which take, how loud
            // and from where - so that the run's sound track can be mixed again outside the Player (Tools\py\sound_mix.py).
            if (_logEvents) _events.Add((Time.time, name, clip.name, free.Level, free.source.pitch, Mathf.Clamp(pan, -1f, 1f)));
            if (name == "victory" || name == "defeat" || name == "boss_come" || name == "boss_break") _duckUntil = now + 3.5f;
            return true;
        }

        // ---------------------------------------------------------------- evidence: the sounds of a run, as a list

        readonly bool _logEvents = (ShotRunner.Arg("-bsSound") == "dump" || ShotRunner.Arg("-bsSound") == "log") && ShotRunner.Requested;
        readonly List<(float t, string name, string clip, float level, float pitch, float pan)> _events = new List<(float, string, string, float, float, float)>();
        readonly List<(float t, string what, float level)> _beds = new List<(float, string, float)>();
        float _humLogged = -1f;

        /// <summary>Sound/events.txt next to the screenshots: one line a sound (time, name, clip, level 0..1, pitch, pan -1..1), and the beds.</summary>
        public void WriteEvents()
        {
            string shotDir = ShotRunner.Arg("-bsShotDir");
            if (!_logEvents || shotDir == null) return;
            try
            {
                string dir = Path.Combine(shotDir, "Sound");
                Directory.CreateDirectory(dir);
                var sb = new StringBuilder("label: [AUTO] the sounds a scripted launch played (listener at zero): for mixing the run's track again outside the Player. Own work.\n");
                // What a bed is worth at full (its bus gain times its gain, before any ducking), for the mixer outside.
                foreach (string loop in Loops) { int k = _index[loop]; sb.Append("# loop ").Append(loop).Append(' ').AppendLine(Mathf.Clamp01(BusGain[(int)Book[k].bus] * Book[k].gain).ToString("0.0000")); }
                sb.AppendLine("# duck 0.45 3.5");
                sb.Append("# listener ").AppendLine(Listener.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("# beds: time what level");
                foreach (var e in _beds) sb.Append(e.t.ToString("0.000")).Append(' ').Append(e.what).Append(' ').Append(e.level.ToString("0.000")).AppendLine();
                sb.AppendLine("# sounds: time name clip level pitch pan");
                foreach (var e in _events) sb.Append(e.t.ToString("0.000")).Append(' ').Append(e.name).Append(' ').Append(e.clip).Append(' ')
                    .Append(e.level.ToString("0.0000")).Append(' ').Append(e.pitch.ToString("0.000")).Append(' ').Append(e.pan.ToString("0.00")).AppendLine();
                string file = Path.Combine(dir, "events.txt");
                if (!File.Exists(file)) File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e) { Debug.LogWarning("[SOUND] events not written: " + e.Message); }
        }

        void LogBed(string what, float level)
        {
            if (!_logEvents) return;
            float now = Time.time;
            if (_beds.Count > 0 && _beds[_beds.Count - 1].what == what && Mathf.Abs(_beds[_beds.Count - 1].level - level) < 0.02f) return;
            _beds.Add((now, what, level));
        }

        // ---------------------------------------------------------------- the beds

        bool _linkOpen;

        /// <summary>The bed of music the run is in: "calm" (a preparation), "wave", "boss" (the fight with 断界将), "end" (none).</summary>
        public void Bed(string phase)
        {
            if (_bed == phase) return;
            _bed = phase;
            WantBed();
            LogBed("bed", phase == "calm" ? 0f : phase == "wave" ? 1f : phase == "boss" ? 2f : 3f);
        }

        void WantBed()
        {
            _loopWant["music_calm"] = _bed == "calm" ? 1f : 0f;
            _loopWant["music_wave"] = _bed == "wave" ? 1f : 0f;
            _loopWant["music_boss"] = _bed == "boss" ? 1f : 0f;
        }

        /// <summary>The core's hum: 0.35 when it waits, up to 1 while it charges and when it is hurt.</summary>
        public void Hum(float level)
        {
            _hum = Mathf.Clamp01(level);
            if (_logEvents && Mathf.Abs(_hum - _humLogged) >= 0.04f) { _humLogged = _hum; LogBed("hum", _hum); }
        }

        /// <summary>A link is open: a bed of shimmer for as long as it is.</summary>
        public void Link(bool open)
        {
            _linkOpen = open;
            _loopWant["rift_loop"] = open ? 1f : 0f;
            LogBed("link", open ? 1f : 0f);
        }

        float LoopLevel(string name, float have)
        {
            int k = _index[name];
            float duck = (name.StartsWith("music_", StringComparison.Ordinal) || name == "wind_loop") && Time.unscaledTime < _duckUntil ? 0.45f : 1f;
            return Mathf.Clamp01(BusGain[(int)Book[k].bus] * Book[k].gain * have * duck);
        }

        void Update()
        {
            if (!_installed) return;
            float dt = Time.unscaledDeltaTime;
            foreach (var kv in _loopSource)
            {
                string name = kv.Key;
                var src = kv.Value;
                float want = _loopWant[name] * (name == "core_hum" ? _hum : 1f);
                if (Muted) want = 0f;
                float have = _loopHave[name];
                // A bed comes in over about a second and goes out over two: nobody hears it start or stop.
                float speed = want > have ? 1.2f : 0.6f;
                have += Mathf.Clamp(want - have, -speed * dt, speed * dt);
                _loopHave[name] = have;
                if (want > 0f && !src.isPlaying) { src.volume = 0f; src.Play(); }
                src.volume = LoopLevel(name, have);
                if (want <= 0f && have <= 0f && src.isPlaying) src.Stop();
            }
            // A tube of the wind chimes under the eaves, every few seconds.
            if (!Paused && !Muted && Time.unscaledTime >= _chimeAt)
            {
                _chimeAt = Time.unscaledTime + UnityEngine.Random.Range(4f, 11f);
                Play("chime_" + UnityEngine.Random.Range(0, 6), UnityEngine.Random.Range(0.5f, 0.9f), 1f, false, UnityEngine.Random.Range(-0.8f, 0.8f));
            }
        }

        /// <summary>
        /// Starts every clip once, at zero volume, and stops it again a moment later (called by
        /// BattleController.Prewarm, before the first wave). Whatever the audio system sets up the first time a clip
        /// is played is set up then and not at the first rift redirect. Nothing is heard and nothing is counted.
        /// </summary>
        public void Prewarm()
        {
            if (Muted || !_installed) return;
            float now = Time.unscaledTime;
            foreach (var entry in _clips)
            {
                if (entry.Key == "wind_loop" || entry.Key.StartsWith("music_", StringComparison.Ordinal)) continue;
                int bus = (int)Book[_index[entry.Key]].bus;
                AudioSource voice = null;
                foreach (var v in _voices[bus]) if (v.until < now + 3600f) { voice = v.source; break; }
                if (voice == null) continue;
                voice.volume = 0f;
                voice.pitch = 1f;
                voice.loop = false;
                voice.clip = entry.Value[0];
                voice.Play();
            }
            StartCoroutine(StopVoicesSoon());
        }

        System.Collections.IEnumerator StopVoicesSoon()
        {
            yield return new WaitForSeconds(0.3f);
            float now = Time.unscaledTime;
            for (int b = 0; b < (int)Bus.Count; b++)
                foreach (var v in _voices[b]) if (v.until < now + 3600f) v.source.Stop();
        }

        static float dB(float db) => Mathf.Pow(10f, db / 20f);

        public void ToggleMute()
        {
            Muted = !Muted;
            foreach (var pool in _voices)
                foreach (var v in pool)
                    if (Muted) v.source.volume = 0f;      // a muted run: everything is silenced, nothing new is played
            ReloadLoops();                               // the loops read the mute in Update (want = 0) and come back with it
            // A mute outlasts the pause: every voice is silent until it is unmuted, and nothing new is played meanwhile.
        }

        /// <summary>How often each sound was played since the battle started, for the end-of-run log line.</summary>
        public string Report()
        {
            var sb = new StringBuilder();
            for (int k = 0; k < Book.Length; k++)
                if (_played[k] > 0 || _skippedGap[k] > 0 || _skippedBusy[k] > 0 || _skippedEarly[k] > 0)
                    sb.Append(Book[k].name).Append('=').Append(_played[k])
                      .Append(_skippedGap[k] > 0 ? "(too-soon " + _skippedGap[k] + ")" : "")
                      .Append(_skippedBusy[k] > 0 ? "(no-voice " + _skippedBusy[k] + ")" : "")
                      .Append(_skippedEarly[k] > 0 ? "(not-made-yet " + _skippedEarly[k] + ")" : "").Append(' ');
            foreach (string loop in Loops)
                if (_loopHave.TryGetValue(loop, out float have) && have > 0f) sb.Append(loop).Append("=on(").Append((LoopLevel(loop, have) * 100f).ToString("0")).Append("%) ");
            if (SoundKit.BuildMs > 0f) sb.Append("| clips made in ").Append(SoundKit.BuildMs.ToString("0")).Append(" ms");
            return sb.ToString().TrimEnd();
        }

        // ---- evidence: the clips as files, so that a person can listen to them without playing

        void DumpClips()
        {
            string shotDir = ShotRunner.Arg("-bsShotDir");
            if (shotDir == null) return;
            try
            {
                string dir = Path.Combine(shotDir, "Sound");
                Directory.CreateDirectory(dir);
                var report = new StringBuilder("label: [AUTO] synthesised clips (SoundKit), written by a scripted launch; own work, no asset. Peak and RMS in dBFS. NOBODY HAS LISTENED TO THESE.\n");
                foreach (var entry in _clips)
                {
                    for (int v = 0; v < entry.Value.Length; v++)
                    {
                        AudioClip clip = entry.Value[v];
                        string name = clip.name;
                        var data = new float[clip.samples * clip.channels];
                        clip.GetData(data, 0);
                        string file = Path.Combine(dir, name + ".wav");
                        if (!File.Exists(file)) WriteWav(file, data, clip.channels, clip.frequency);     // an evidence folder is written once
                        float top = 0f, energy = 0f;
                        foreach (var s in data) { top = Mathf.Max(top, Mathf.Abs(s)); energy += s * s; }
                        report.Append(name).Append(": ").Append(clip.samples / (float)clip.frequency).Append(" s  peak ")
                              .Append((20f * Mathf.Log10(Mathf.Max(top, 1e-6f))).ToString("0.0")).Append(" dBFS  rms ")
                              .Append((20f * Mathf.Log10(Mathf.Max(Mathf.Sqrt(energy / data.Length), 1e-6f))).ToString("0.0")).AppendLine(" dBFS");
                    }
                }
                foreach (string c in SoundKit.Costs) report.Append("made: ").AppendLine(c);
                string text = Path.Combine(dir, "clips.txt");
                if (!File.Exists(text)) File.WriteAllText(text, report.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SOUND] clips not written: " + e.Message);
            }
        }

        /// <summary>16-bit PCM WAV, one or two channels, the channels interleaved.</summary>
        static void WriteWav(string file, float[] samples, int channels, int sr)
        {
            int bytes = samples.Length * 2;
            var wav = new byte[44 + bytes];
            Action<int, int> i32 = (at, v) => { wav[at] = (byte)v; wav[at + 1] = (byte)(v >> 8); wav[at + 2] = (byte)(v >> 16); wav[at + 3] = (byte)(v >> 24); };
            Action<int, short> i16 = (at, v) => { wav[at] = (byte)v; wav[at + 1] = (byte)((ushort)v >> 8); };
            Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0); i32(4, 36 + bytes); Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(wav, 8);
            i32(16, 16); i16(20, 1); i16(22, (short)channels); i32(24, sr); i32(28, sr * channels * 2); i16(32, (short)(channels * 2)); i16(34, 16);
            Encoding.ASCII.GetBytes("data").CopyTo(wav, 36); i32(40, bytes);
            for (int i = 0; i < samples.Length; i++) i16(44 + i * 2, (short)Mathf.Round(Mathf.Clamp(samples[i], -1f, 1f) * 32767f));
            File.WriteAllBytes(file, wav);
        }
    }
}
