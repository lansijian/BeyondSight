// Battle adapter. The rules core (BeyondSight.Core.Rules) is the single source of truth for economy, HP,
// enemy position, hits and rift routing. This script only sends GameCommands, advances Tick, and draws what the
// rules report. Visual-only effects (projectile travel, hit flash, knockback nudge, death fade) never write rule state.
//
// In three more parts since 2026-11-27 (partial class): BattleController.Rift.cs (the rift chart), .Core.cs (the
// core's own attack) and .Drag.cs (dragging a guard from its card onto a pad).
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;
using RuleEvent = BeyondSight.Core.Rules.EventType;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController : MonoBehaviour
    {
        sealed class Shot
        {
            public GameObject go;
            public int target = -1;       // guard shot: the enemy it follows (-1: flies straight, a thrown spear)
            public Vector3 from;
            public Vector3 last;
            public float t0;
            public float dur;             // seconds in flight (by distance for guard shots)
            public System.Action onLand;  // what the rules settled on the fire tick, shown when it arrives
            // Look of the flight (2026-11-26): arc > 0 lobbs the shot, a trail leaves fading dots along its path.
            public float arc;
            public float trailEvery, nextTrail, trailSize, trailLife;
            public Color trail;
            public bool splash;          // an area shot: enemies near where it lands fall when it lands, too
            public float splashR;
            public bool capsule;         // made as a capsule: goes back to that pool on landing
            // A thrown spear (2026-11-28): the figure's own spear, a copy of it, flies head first. `orient`: it turns to follow its
            // flight; `ownObject`: it is its own object, not from a pool; rot0 and axis0: how it lay in the hand and which way
            // its head pointed from there; len: from the hand's place on the shaft to the head; axisLocal: that way in the
            // copy's own frame. The path in `from`/`last` is the head's. `log`: the first throw of a run writes its flight
            // to the log.
            public bool orient, ownObject, log;
            public Quaternion rot0;
            public Vector3 axis0, axisLocal;
            public float len;
            // The fire of 2026-11-29 (BattleController.Weapons.cs): kind is the weapon's id ("bolt", "pierce", "frost");
            // dir the line of fire; slot the guard that fired; frame the frame it was fired in (the units the same shot
            // hit are found by it); prevPos where it was last frame (the tail of its light); nextPuff its next puff of
            // smoke; groundY the ground it will land on; also the units hit by the same shot after the first.
            public string kind;
            public Vector3 dir, prevPos;
            public int slot = -1, frame;
            public float nextPuff, groundY;
            public float dmg;                                        // what the rules settled on the unit it was fired at (for the number)
            public List<(int enemy, float dmg)> also;               // the other units the same shot hit, with what was settled on each
            public bool alsoPierce, alsoChill;
        }

        struct Pending { public float at; public System.Action run; public System.Func<bool> gone; }   // gone: true = do not run

        const float ToastS = 2.5f;
        const float FixedStep = 1f / 30f;     // seconds of simulation per rules tick, whatever the frame rate
        const int MaxStepsPerFrame = 8;       // a slow frame slows the game down for that frame; it never spirals
        // The HUD strips, in reference pixels of a 1600 x 900 frame (HudSkin.S scales them): nothing under them
        // takes a click.
        const float HudTopRef = 66f, HudBottomRef = 112f;
        static float HudTop => HudTopRef * HudSkin.S;
        static float HudBottom => HudBottomRef * HudSkin.S;
        const float PauseRef = 44f;         // pause button, a square at the right end of the top bar
        static float PauseW => PauseRef * HudSkin.S;
        const float GuardHurtS = 3f;   // a guard's life bar stays visible this long after it was hit
        const float TelegraphR = 0.9f; // metres: wind-up ring radius under an attacking enemy

        static readonly int ColorId = Shader.PropertyToID("_BaseColor");

        GameState _state;
        int _runNo;
        int _cursor;
        bool _paused;
        bool _autoPlay;
        bool _autoQuit;
        bool _autoDone;
        bool _noDeploy;          // -bsAutoNoDeploy: the scripted player places no guard, so the core falls
        bool _shotScript;        // -bsAuto with -bsShotDir: the script holds a state until its capture exists
        int _autoRiftSerial = -1;
        string _autoBuild;                // -bsAutoBuild "1p5p2b3b0f4f" (AutoBuild), or null
        const string DefaultAutoBuild = "1p5p2b3b0f4f6b";   // what the scripted player plays without -bsAutoBuild (Start)
        int _hits;               // guard shots that landed on enemies
        float _simDebt;          // simulated seconds owed to the fixed-step loop
        float _feetLogAt;        // battle time of the last [RIGFEET] line
        RiftGateView[] _gates;   // the six rift gates, found on the first frame they are needed
        int _windups, _guardHits, _spears;   // enemy attacks: started, landed on a guard, thrown as a spear
        string _toast = "";
        float _toastUntil;
        Color? _toastInk;                             // the toast's colour when it is not the usual amber (a success: jade-green)
        readonly UpgradePanel _upgrade = new UpgradePanel();   // the choice between waves (RulesConfig.upgradesEnabled)
        Rect _pauseRect;         // written by DrawTopBar every frame; a click on it
        Rect _gearRect;          // the settings button beside the pause button (2026-11-29)
        readonly SettingsPanel _settings = new SettingsPanel();   // 显示、声音、操作 (2026-11-29)
        TacticalCamera _camRig;  // the tactical camera the player holds, when there is one (2026-11-29)
        float _settingsAt = -1f; // -bsSettingsAt: battle time at which the settings panel opens by itself, for evidence
        bool _settingsEvidence;  // that panel is on; it closes once the capture exists
        int _settingsTab;        // -bsSettingsTab: the page it opens on, for evidence
        const float GearRef = 44f;         // the settings button, a square like the pause button
        static float GearW => GearRef * HudSkin.S;
        Rect _riftRect, _infoRect;   // the two side panels: drawn over the field, and they take no world clicksis not a world click
        float _enemyScale = 1f;  // -bsEnemyScale: size of the enemy models on screen; the rules are untouched

        Camera _cam;
        Transform _root;
        // One model a guard type: bolt, piercer, frost (until 2026-11-25 every guard stood on TWR_Bolt).
        readonly GameObject[] _towerPrefabs = new GameObject[3];
        readonly TowerView[] _views = new TowerView[Battlefield.Slots.Length];
        bool _mixedTowers;                    // -bsAutoMixed: the scripted player places the three types, for evidence
        float _pauseAt = -1f;                 // -bsPauseAt: battle time at which to pause once, for evidence
        bool _evidencePause;                  // that pause is on; it lifts once the capture exists
        Font _font;
        GUIStyle _text, _button, _title, _small;
        Material _standIn, _shotMat, _pierceMat, _frostMat, _spearMat;
        Material _padOk, _padBad, _ghostOk, _ghostBad;
        GameObject _pad, _body;  // deployment preview: opaque disc on the pad, translucent placeholder body
        readonly BattleFx _fx = new BattleFx();
        readonly List<Pending> _pending = new List<Pending>();
        readonly float[] _guardHurtUntil = new float[Battlefield.Slots.Length];
        readonly float[] _towerTop = new float[Battlefield.Slots.Length];
        readonly float[] _towerBornAt = new float[Battlefield.Slots.Length];   // Time.time a guard's model was made: its spring (GuardArrives)
        readonly float[] _towerDeathAt = new float[Battlefield.Slots.Length];   // Time.time a destroyed tower began its collapse
        // A spear on its way to a guard (2026-11-28). The rules settle the hit on the tick the spear leaves the hand; the
        // view shows it when the head arrives (0.24-0.5 s later). Until then the guard's life bar holds that hit back, and
        // a guard the rules have lost stands (guardKeptUntil) and falls when the spear that felled it arrives.
        sealed class SpearFlight { public int slot; public float dmg, landAt; }
        readonly List<SpearFlight> _spearFlights = new List<SpearFlight>(16);
        readonly float[] _guardKeptUntil = new float[Battlefield.Slots.Length];
        readonly float[] _barFrac = new float[Battlefield.Slots.Length];      // the life bar each guard showed last
        readonly Dictionary<int, EnemyRig> _rigs = new Dictionary<int, EnemyRig>();
        readonly Dictionary<int, GameObject> _towers = new Dictionary<int, GameObject>();
        readonly List<Shot> _shots = new List<Shot>();
        // Shots in waiting, by shape. Each one used to be made with GameObject.CreatePrimitive (a primitive
        // complete with a collider, whose collider was then destroyed) and destroyed where it landed: an object,
        // a collider and their garbage several times a second, for the whole battle (Perf07_Q63dev: 8.8 kB a frame
        // over all frames). One from a pool is switched back on and handed out again.
        readonly Stack<GameObject> _spherePool = new Stack<GameObject>(), _capsulePool = new Stack<GameObject>();
        int _shotsMade, _shotsReused;    // counted for the end-of-run line
        int _landed, _landFx;            // shots that landed, and of those how many ran their landing effect (2026-11-29; they
                                         // are equal unless a shot had no effect: the line that showed the pool had silenced them)
        int _firedWeapon;                // shots fired by the guards and the core in this run (not the prewarm's): must all land with their effect
        // Weapon fire (2026-11-26): muzzle flashes, trails and impact effects; gates that open for a moment after an
        // impact so the screenshot runner can film it. A kill is held back while the shot that caused it is still in
        // the air, so an enemy falls when the bolt lands, not before it.
        BattleParticles _particles;
        readonly Dictionary<string, float> _fxGate = new Dictionary<string, float>();
        readonly Dictionary<int, float> _heldDeath = new Dictionary<int, float>();
        const float HeldDeathS = 0.5f;
        int _heldEver, _heldOnLanding, _heldByTimeout, _heldAtEnd, _particlesMax;   // counted for the end-of-run line
        // -bsAutoMixed may carry the order of the three guard types for the first three slots ("102": piercer, bolt,
        // frost). Evidence only: it lets one guard be the first to meet the enemy, so that its fire can be filmed.
        readonly int[] _mixedOrder = { 0, 1, 2 };
        int _mixedPlaced;                   // guards the mixed script has placed so far in this run (the first three pick the types)
        // The rift link (2026-11-26): the ribbon between the two gates of a link, motes drawn into the entry and out
        // of the exit, and the carry of a unit. The rules have a carried unit on the exit lane from one step to the
        // next; the view keeps it out of sight for TransitS and sends a comet along the ribbon meanwhile, so the
        // player sees it go in and come out.
        RiftLinkView _link;
        readonly Transform[] _gateByNode = new Transform[Battlefield.Nodes.Length];
        readonly RiftGateView[] _gateViewByNode = new RiftGateView[Battlefield.Nodes.Length];
        readonly float[] _gateMoteDebt = new float[Battlefield.Nodes.Length];
        readonly Dictionary<int, Transit> _transit = new Dictionary<int, Transit>();
        const float TransitS = 0.30f;   // game seconds a carried unit spends in the link: the comet's time on the ribbon (RiftLinkView's cometS; 0.22 until Q143)
        const float SwallowS = 0.30f;   // game seconds it takes to be drawn into the entry's opening, piece by piece (Q141)
        int _transitLog;                // the first two transits of a run go to the log ([CARRY])
        float _suckMoteAt;              // motes while a unit is being drawn in: the next ones at this time
        const float ReformAheadM = 1.2f; // metres in front of the exit gate that a carried unit comes down at (EnemyRig.ReformOut)
        int _carriedOut;                // units shown again at the exit (carried that got there)

        // began, swallowEnd, until: Time.time. A carried unit is drawn into the entry's opening from where it stood
        // (from, fromDir) until swallowEnd (EnemyRig.Place), is out of sight until the comet has reached the exit,
        // and steps out of the exit's opening (mouth: the entry's, kept for the swallow).
        // exitPos, exitDir, exitTravel (2026-11-28): where the rules put it on the exit lane and which way that lane
        // runs there, for a unit that was killed on arrival and is no longer in the rules (SyncCarriedDead).
        // landed, landedAt: it has been brought out at the exit and now only waits for the hit that killed it.
        struct Transit
        {
            public float began, swallowEnd, until; public int exitNode; public Vector3 from, fromDir, mouth;
            public Vector3 exitPos, exitDir; public float exitTravel; public bool landed; public float landedAt;
        }
        // A hit the rules settled on a unit while it was inside a link (OnGuardHit), shown when it has come out.
        struct LateHit { public string payload; public float at; public int enemy; }
        readonly List<LateHit> _lateHits = new List<LateHit>();
        readonly List<int> _transitIds = new List<int>();   // the ids of the transits of this frame (SyncCarriedDead)
        const float HitAfterArrivalS = 0.12f;  // game seconds after a carried unit is due at the exit before the shot that was waiting for it is fired
        const float DeadArrivalWaitS = 1.5f;   // a unit killed on arrival that nobody shoots by then falls anyway
        BattleSound _sound;        // null with -bsSound 0
        bool _linkWasActive;       // to hear a link close
        void Snd(string name) { if (_sound != null) _sound.Play(name); }

        // A sound from where it happens (2026-11-29): panned to its place in the picture, and a third quieter at the far
        // gates than at the core (the camera looks up the field from behind the core). `pitch` tells one kind of thing
        // from another (a small runner from a heavy armoured unit). Presentation only.
        void SndAt(string name, Vector3 world, float pitch = 1f)
        {
            if (_sound == null) return;
            if (Boot.LaunchContext.HasSpatialInput) { _sound.Play(name, 1f, pitch, point: world); return; }
            if (_cam == null) { _sound.Play(name, 1f, pitch); return; }
            Vector3 sp = _cam.WorldToScreenPoint(world);
            if (sp.z < 0f) { _sound.Play(name, 1f, pitch); return; }
            float pan = Mathf.Clamp(sp.x / Mathf.Max(1f, Screen.width) * 2f - 1f, -1f, 1f) * 0.8f;
            float far = Mathf.Clamp01((sp.y / Mathf.Max(1f, Screen.height) - 0.35f) / 0.65f);
            _sound.Play(name, 1f - 0.35f * far, pitch, false, pan);
        }

        void Awake()
        {
            _cam = Camera.main;
            _root = new GameObject("Battle").transform;
            string[] models = { "Models/Towers/TWR_Bolt", "Models/Towers/TWR_Piercer", "Models/Towers/TWR_Frost" };
            for (int i = 0; i < models.Length; i++)
            {
                _towerPrefabs[i] = Resources.Load<GameObject>(models[i]);
                if (_towerPrefabs[i] == null) Debug.LogWarning("[BATTLE] tower model missing: " + models[i]);
            }
            // A type whose model is missing falls back to the first one that loaded, so the guard is still shown.
            GameObject any = null;
            foreach (var p in _towerPrefabs) if (p != null) { any = p; break; }
            for (int i = 0; i < _towerPrefabs.Length; i++) if (_towerPrefabs[i] == null) _towerPrefabs[i] = any;
            _mixedTowers = ShotRunner.Has("-bsAutoMixed");
            string order = ShotRunner.Arg("-bsAutoMixed");
            if (_mixedTowers && order != null && order.Length == 3)
            {
                bool ok = true;
                for (int i = 0; i < 3 && ok; i++) ok = order[i] >= '0' && order[i] <= '2' && order.IndexOf(order[i]) == i;
                if (ok) for (int i = 0; i < 3; i++) _mixedOrder[i] = order[i] - '0';
                else Debug.LogWarning("[BATTLE] -bsAutoMixed expects the three digits 0, 1, 2 in some order; keeping 0, 1, 2");
            }
            float pauseAt;
            if (float.TryParse(ShotRunner.Arg("-bsPauseAt"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out pauseAt)) _pauseAt = pauseAt;
            float settingsAt;
            if (float.TryParse(ShotRunner.Arg("-bsSettingsAt"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out settingsAt)) _settingsAt = settingsAt;
            // The tactical camera (2026-11-29): it waits while a guard is dragged from its card or the settings are open.
            // (Null here when the host has not made the rig yet - it is made right after this controller: Start takes it.)
            _camRig = TacticalCamera.Live;
            if (_camRig != null) _camRig.Blocked = () => DragActive || _settings.IsOpen;

            var lit = Resources.Load<Material>("Materials/TestLit");
            if (lit == null)
            {
                Debug.LogError("[BATTLE] Materials/TestLit missing; battle disabled");
                enabled = false;
                return;
            }
            _standIn = new Material(lit);
            _shotMat = new Material(lit) { color = new Color(0.55f, 0.95f, 0.85f) };
            _pierceMat = new Material(lit) { color = new Color(1f, 0.80f, 0.35f) };
            _frostMat = new Material(lit) { color = new Color(0.62f, 0.86f, 1f) };
            _spearMat = new Material(lit) { color = new Color(0.32f, 0.22f, 0.13f) };
            _particles = new BattleParticles(_root, _cam, Boot.LaunchContext.HasSpatialInput ? 384 : 600);
            ShotRunner.ParticleShader = _particles.ShaderName;
            // -bsLink "key=value,..." overrides the look of the rift link for one launch (RiftLinkView.Tuning);
            // -bsLink 0 leaves the ribbon out, and the interface draws its straight dashed line while a link is open.
            if (ShotRunner.Arg("-bsLink") != "0")
                _link = new RiftLinkView(_root, _cam, RiftLinkView.Tuning.Parse(ShotRunner.Arg("-bsLink")));
            // Sound (2026-11-26, first version): synthesised at start, nothing downloaded. On unless -bsSound 0; M mutes.
            if (ShotRunner.Arg("-bsSound") != "0")
            {
                var soundObject = new GameObject("BattleSound");
                soundObject.transform.SetParent(_root, false);
                _sound = soundObject.AddComponent<BattleSound>();
            }
            // Deployment preview: an opaque disc on the pad and a translucent placeholder body.
            _padOk = new Material(lit) { color = new Color(0.16f, 0.62f, 0.56f) };
            _padBad = new Material(lit) { color = new Color(0.78f, 0.22f, 0.18f) };
            _ghostOk = MakeGhost(lit, new Color(0.45f, 1f, 0.8f, 0.35f));
            _ghostBad = MakeGhost(lit, new Color(1f, 0.35f, 0.3f, 0.35f));
            _pad = PreviewPart("Pad", _padOk, new Vector3(3.2f, 0.05f, 3.2f));
            _body = PreviewPart("Placeholder", _ghostOk, new Vector3(1.3f, 2.4f, 1.3f));
            _enemyScale = ArgNum("-bsEnemyScale", 1f);
            // -bsHoverSlot <n> (evidence): a pad held as if hovered (the pad before the core, BattleController.Pad.cs).
            int hoverSlot;
            if (int.TryParse(ShotRunner.Arg("-bsHoverSlot"), out hoverSlot) && hoverSlot >= 0 && hoverSlot < Battlefield.Slots.Length) _hoverSlot = hoverSlot;
            if (int.TryParse(ShotRunner.Arg("-bsSettingsTab"), out int settingsTab) && settingsTab >= 0 && settingsTab < 3) _settingsTab = settingsTab;

            string ts = ShotRunner.Arg("-bsTimeScale");
            if (ts != null && float.TryParse(ts, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f)) Time.timeScale = f;
            // -bsFps caps the frame rate (for the same-seed, different-frame-rate reproducibility check).
            if (ShotRunner.Arg("-bsFps") != null && int.TryParse(ShotRunner.Arg("-bsFps"), out var fps))
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = Mathf.Max(5, fps);
            }
            _autoPlay = ShotRunner.Has("-bsAuto");
            _autoRift = ShotRunner.Arg("-bsAutoRift") ?? "";   // smart | best: how the scripted player picks its link
            // -bsAutoBuild "<slot><type>...": the scripted player places a build written out slot by slot, in the
            // simulator's notation ("1p5p2b3b0f4f"), instead of its usual bolts (AutoBuild). Evidence only.
            _autoBuild = ShotRunner.Arg("-bsAutoBuild");
            if (_autoBuild != null && (_autoBuild.Length < 2 || _autoBuild.Length % 2 != 0))
            {
                Debug.LogWarning("[BATTLE] -bsAutoBuild expects pairs of a slot digit and b, p or f; ignored");
                _autoBuild = null;
            }
            _autoQuit = ShotRunner.Has("-bsAutoQuit");
            // Without -bsAutoBuild and without -bsAutoMixed the scripted player used to fill the pads with bolts, as
            // it always had. Since the three roles (2026-11-27) a field of bolts loses four runs in five, so that run
            // said nothing about the game any more. It now plays a build with all three towers that the simulator
            // found to hold (piercers on the inner pads, bolts in the middle, frost on the outer pads, a bolt before
            // the core last: Evidence/TowerRoles07) and picks its link as the "smart" policy does. -bsAutoBuild and
            // -bsAutoRift still override both; -bsAutoMixed keeps its three towers first and the blind link.
            if (_autoPlay && _autoBuild == null && !_mixedTowers)
            {
                _autoBuild = DefaultAutoBuild;
                if (ShotRunner.Arg("-bsAutoRift") == null) _autoRift = "smart";
            }
            _noDeploy = ShotRunner.Has("-bsAutoNoDeploy");
            _shotScript = _autoPlay && ShotRunner.Requested;
            // The upgrade choice between waves (2026-11-27): the rules say whether they are on (RulesConfig
            // .upgradesEnabled); the panel shows the offers they rolled and a confirmed pick is their command.
            // (-bsUpgradeProto, the prototype's switch, is accepted and does nothing more: the choice is the game's.)
            _upgrade.Choose = id => Send(CommandType.ChooseUpgrade, id);   // Enabled is set per run in NewRun
            _upgrade.Taken = OnUpgradeTaken;                                 // the rules took the card: three glass notes (Q151) and the banner

            // The Player's screenshot runner waits for battle states and describes them in each capture's metadata.
            ShotRunner.Gate = ShotGate;
            ShotRunner.DescribeState = DescribeState;
            ShotRunner.RunOver = () => _state != null && _state.Result != RunResult.Running;   // gates the run can no longer open are given up (ShotRunner)
            // What each slow frame was doing when something was used for the first time (FirstUse), and the traces
            // of the frames after the first redirects: only with -bsTrace, because each line logged costs
            // milliseconds on the very frames in question.
            FirstUse.On = ShotRunner.Has("-bsTrace");
            // The interface asks its font for every character it can show the moment a text size first appears
            // (HudSkin.Prepare). -bsFontPre 0 is evidence only: the behaviour before, glyphs added mid-battle.
            HudSkin.FontPre = ShotRunner.Arg("-bsFontPre") != "0";
            HudSkin.Prepared = 0;
            FirstUse.Clock = () => _state != null ? _state.Time : 0f;
            FirstUse.Reset();
            // The same, without the string: the performance probe asks this once a frame, and a description built
            // for it would have been counted as the game's allocation (about a seventh of it, measured before).
            ShotRunner.WaveEnemies = () => _state.Phase == RunPhase.Wave ? _state.Enemies.Count : -1;
            // The frame phases go into memory for the performance probe (-bsPerf with a shot folder). Slow link
            // builds are noted in every run that has a shot folder.
            _shotDir = ShotRunner.Arg("-bsShotDir");
            // -bsRecord <fps> with a shot folder: a continuous recording of the run (RecordFrame).
            float recordFps;
            if (!string.IsNullOrEmpty(_shotDir) && float.TryParse(ShotRunner.Arg("-bsRecord"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out recordFps) && recordFps > 0f)
            {
                _recordEvery = 1f / recordFps;
                // -bsRecordScale <0.1..1> (2026-11-30): the share of the picture's width and height that is kept; a half
                // by default (1280x800 of a 2560x1600 window), the whole picture for a film at the screen's own size.
                // -bsRecordQuality <30..100>: the JPEG's quality, 70 by default.
                float recordScale;
                _recordScale = float.TryParse(ShotRunner.Arg("-bsRecordScale"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out recordScale) ? Mathf.Clamp(recordScale, 0.1f, 1f) : 0.5f;
                int recordQuality;
                _recordQuality = int.TryParse(ShotRunner.Arg("-bsRecordQuality"), out recordQuality) ? Mathf.Clamp(recordQuality, 30, 100) : 70;
                // -bsRecordTail <seconds>: how long after the result the recording goes on, 3 by default. The result panel is
                // drawn only when 断界将 has been on the ground for 2.2 s, so a film that is to end with it wants 9 or so
                // (and a last capture as late: the Player leaves when the capture list is done).
                float recordTail;
                _recordTail = float.TryParse(ShotRunner.Arg("-bsRecordTail"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out recordTail) ? Mathf.Clamp(recordTail, 0f, 30f) : 3f;
                _recordDir = System.IO.Path.Combine(_shotDir, "frames");
                _recordFromBoss = ShotRunner.Arg("-bsRecordFrom") == "boss";
                System.IO.Directory.CreateDirectory(_recordDir);
                ShotRunner.BeforeQuit += WriteRecordIndex;
            }
            if (!string.IsNullOrEmpty(_shotDir))
            {
                _noteSlow = true;
                ShotRunner.BeforeQuit += WriteStalls;
#if DEVELOPMENT_BUILD
                // Development Players only: the watcher (-bsWatch) samples the main thread from a second thread
                // (MainThreadWatch); -bsWatchWindow from-to is game time, in seconds, in which it samples
                // continuously (evidence only; Docs/VERIFICATION_LOG.md 9.36).
                if (ShotRunner.Has("-bsWatch")) MainThreadWatch.Start();
                // -bsCometHeld 0: the comet's exponential is left to underflow, as before the argument was held.
                if (ShotRunner.Arg("-bsCometHeld") == "0") RiftLinkView.CometHeld = false;
                // (Arg gives null for an argument that was not given: without the "" this threw in Awake, and the
                // battle controller never came up, in the one run that had -bsWatch without -bsWatchWindow.)
                string window = ShotRunner.Arg("-bsWatchWindow") ?? "";
                int dash = window.IndexOf('-');
                float windowFrom, windowTo;
                if (dash > 0 && float.TryParse(window.Substring(0, dash), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out windowFrom) &&
                    float.TryParse(window.Substring(dash + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out windowTo))
                    MainThreadWatch.WatchWindow(windowFrom, windowTo);
#endif
            }
            if (ShotRunner.Has("-bsPerf") && !string.IsNullOrEmpty(_shotDir))
            {
                _phaseFile = System.IO.Path.Combine(ShotRunner.Arg("-bsShotDir"), "perf_phases.csv");
                _phases = new float[PhaseRows, PhaseCols];
                Application.logMessageReceived += OnLogLine;   // every line, from any script: counted per frame
                ShotRunner.BeforeQuit += WritePhases;
            }

            NewRun();
            Prewarm();
            EnsureFont();     // and every text size the interface uses, before the first frame is drawn
        }

        // ---------------------------------------------------------------- first use
        // The cost of using a thing for the first time is paid here, before the first wave, instead of in the middle
        // of a battle. Measured with FirstUse against the slow frames (Evidence/Perf19_Q68dev): the first armoured
        // soldier to appear cost 33-37 ms at 52.5 s of every battle, the first spearman 35 ms at 102.0 s, the first
        // rift redirect 33 ms at 108.9 s, and the first shot, the first impact and the first damage number 6-12 ms
        // each in the first seconds. Something drawn for the first time uploads its meshes and compiles the shader
        // variants it needs. So every enemy model is drawn once and every effect is set off once, under the cloud
        // floor: inside the camera's frustum, so that it is drawn, and behind an opaque sheet, so that it is not
        // seen. Once per launch; a second run reuses all of it.
        const float PrewarmY = -60f;
        static bool _prewarmed;

        void Prewarm()
        {
            if (_prewarmed) return;
            _prewarmed = true;
            Vector3 at = new Vector3(0f, PrewarmY, 10f);
            Vector3 up = Vector3.up, fwd = Vector3.forward;
            int i = 0;
            foreach (var e in _state.Config.enemies)
            {
                var rig = EnemyRig.Spawn(-1000 - i, e.id, _root, _standIn, 1f);
                rig.go.transform.position = at + Vector3.right * (3f * (i - 1));
                // A unit carried through a rift is switched off and on again: the first time that happens to a rig
                // is paid here too.
                rig.SetVisible(false);
                rig.SetVisible(true);
                // Taken apart into a gate and put together out of one (2026-11-28): both halves of that are run once
                // here as well. Without this the first redirect of a game paid for them (Q141, Q142), and at four times
                // the speed that one slow frame shifted the steps a frame holds from then on, which the scripted player
                // follows (it learns of a cleared wave a frame late): three runs of one build then played out three ways.
                if (rig.HasPieces)
                {
                    Vector3 foot = at + Vector3.right * (3f * (i - 1)), mouth = foot + up * RiftLinkView.MouthHeight;
                    rig.swallowMouth = mouth;
                    rig.swallow = 0.5f;
                    rig.Place(foot, fwd, Time.time, 0.02f);
                    rig.swallow = 0f;
                    rig.ReformOut(mouth, 0.5f);
                    rig.Place(foot + fwd * 0.5f, fwd, Time.time, 0.02f);
                    rig.reform = 0f;
                    rig.Place(foot, fwd, Time.time, 0.02f);
                }
                Destroy(rig.go, 0.5f);          // drawn for thirty frames, then gone
                i++;
            }
            // One shot of each shape: the pooled objects exist and the built-in meshes are loaded before the first one.
            Vector3 to = at + up;
            SpawnShot(_shotMat, at, to, 0.05f, -1, null, 0.2f);
            SpawnShot(_pierceMat, at + Vector3.right, to + Vector3.right, 0.05f, -1, null, 0.2f, 1f);
            // Every sound once, at zero volume (BattleSound.Prewarm): the first redirect is also the first time the
            // carry sound is played.
            if (_sound != null) _sound.Prewarm();
            _particles.Muzzle(at, up, WeaponFx.Bolt);
            _particles.TrailDot(at, WeaponFx.Bolt, 0.2f, 0.3f);
            _particles.BoltImpact(at);
            _particles.PierceImpact(at, up);
            _particles.FrostImpact(at);
            _particles.GuardBlow(at);
            _particles.RiftDrawIn(at, fwd, 1f, 0.4f, BattleFx.Teal, 0.3f, 1f);
            _particles.RiftFlowOut(at, fwd);
            _particles.RiftSwallow(at, at + up);
            _particles.RiftDraw(at, at + up);
            _particles.RiftArrive(at, at - up);
            _fx.Burst(at, 1f, BattleFx.Teal);
            _fx.Note(at - up * 2f, "1", BattleFx.Good);
            // The fire of 2026-11-29 (BattleController.Weapons.cs): its light, its beams and discs, its projectiles.
            if (!WeaponsOld)
            {
                EnsureWeapons();
                _light.Emit(at, up, WeaponFx.Bolt, 0.5f, 0.4f);
                _fx.Beam(at, at + up * 2f, BattleFx.Teal, 4f, 0.4f);
                _fx.Hold(at, at + fwd, BattleFx.Teal, 3f);
                _fx.Disc(at, 1f, BattleFx.Teal, 0.4f);
                SpawnShot(_shellBody, at + Vector3.left, to + Vector3.left, 0.05f, -1, null, 0.4f);
                SpawnShot(_tracerBody, at + Vector3.left, to + Vector3.left * 2f, 0.05f, -1, null, 0.2f, 1f);
                SpawnShot(_shardBody, at + Vector3.left, to + Vector3.left * 3f, 0.05f, -1, null, 0.3f);
                CoreOf(_shots[_shots.Count - 1].go, false, _shardCore);
            }
            Debug.Log("[BATTLE] prewarm: " + i + " enemy models drawn once and every effect set off under the cloud floor");
        }

        // Battle-state gates for timed captures ("battle@wave2+8"): true once the named state is on screen.
        bool ShotGate(string gate)
        {
            var s = _state;
            if (s == null) return false;
            if (gate == "start") return true;
            if (gate == "deploy") return s.Phase == RunPhase.Prep && s.PendingSlot >= 0;
            if (gate == "riftsel") return s.RiftEntryPreview >= 0 && s.RiftExitPreview >= 0;
            if (gate == "link") return s.LinkActive;
            // After a link has closed and before the rift is ready again: the gates show their "cooling" look.
            if (gate == "cooling") return !s.LinkActive && s.Time >= s.LinkActiveUntil && s.Time < s.LinkReadyAt;
            // -bsPauseAt <seconds>: the battle pauses by itself once at that time, so the pause panel can be captured.
            if (gate == "paused") return _paused;
            if (gate == "settings") return _settings.IsOpen;      // the settings panel is on screen (2026-11-29)
            // The banner of a card just taken is on screen (2026-11-29): a burst from it films the banner coming in.
            if (gate == "taken") { var c = _upgrade.LastTaken; return c != null && Time.unscaledTime >= _upgrade.LastTakenAt && Time.unscaledTime - _upgrade.LastTakenAt < TakenShowS - 0.8f; }
            if (gate == "upgrade") return _upgrade.IsOpen;      // the upgrade choice is on screen (between waves)
            // "upgrade" + n (Q152): the choice after wave n is open. The scripted player holds that one until a capture
            // of the same name exists (AutoStep), so that every choice of a run can be filmed; "upgrade" alone only
            // held the first one, and four shots on that gate all fell on the first panel (Evidence/Q151_upga).
            if (gate.StartsWith("upgrade", System.StringComparison.Ordinal) && int.TryParse(gate.Substring(7), out int after))
                return _upgrade.IsOpen && s.WaveIndex == after;
            if (gate == "end") return s.Result != RunResult.Running;
            if (gate == "windup") return AnyRig(r => r.windup > 0.45f);            // an enemy is mid-wind-up
            if (gate == "death") return AnyRig(r => r.Killed && r.DeathAge > 0.12f && r.DeathAge < 0.35f);
            if (gate == "guardhit") return AnyGuardHurt();                         // a guard was hit in the last 0.3 s
            // A weapon impact has just happened (SpawnGuardShot opens the gate): the screenshot runner films what follows.
            if (gate.StartsWith("fx", System.StringComparison.Ordinal))
                return _fxGate.TryGetValue(gate, out var until) && Time.time < until;
                // A guard is winding up for its shot (2026-11-29): "wind" + the start of a tower's kind (bolt, pierce,
                // frost). Opens about a third of a second before the shot, so that a burst from it films the wind-up,
                // the release, the flight and the impact.
                if (gate.StartsWith("wind", System.StringComparison.Ordinal))
                {
                    string kind = gate.Substring(4);
                    for (int slot = 0; slot < _views.Length; slot++)
                        if (_views[slot] != null && _views[slot].Kind.StartsWith(kind, System.StringComparison.Ordinal) && _wind[slot] > 0.05f) return true;
                    return false;
                }
            int n;
            if (gate.StartsWith("prep", System.StringComparison.Ordinal))
                return int.TryParse(gate.Substring(4), out n) && s.Phase == RunPhase.Prep && s.WaveIndex == n;
            if (gate.StartsWith("wave", System.StringComparison.Ordinal))
                return int.TryParse(gate.Substring(4), out n) && s.Phase == RunPhase.Wave && s.WaveIndex == n && s.Enemies.Count >= 3;
            // The fight with 断界将 (2026-11-28): its preparation, its entrance, each of the things it does, its fall.
            if (gate == "bosscard") return _upgrade.IsOpen && s.BossPending;             // the fourth card
            if (gate == "bossprep") return s.Phase == RunPhase.Prep && s.BossPending && !_upgrade.IsOpen;
            if (gate == "boss") return s.BossActive && BossRig != null && !BossRig.Hidden && !BossRig.DeathStarted && s.BossUnit != null && s.BossUnit.traveled > 4.5f;
            if (gate == "bossslam") return s.BossSlamTelegraph && (s.BossSlamTelegraphUntil - s.Time) < 1.0f;
            if (gate == "bossshield") return s.BossShielded;
            // The shield has just been broken (2026-11-30): the bubble is still swelling out and its shards are flying.
            if (gate == "shieldgone") return BossRig != null && Time.time - _shieldBreakAt >= 0f && Time.time - _shieldBreakAt < 0.35f;
            // The core has just taken a hit (its flare lasts a quarter of a second), 断界将 has just been struck down (its
            // flash and the still moment), and its body is just down on the stone (2026-11-30).
            if (gate == "corestruck") return Time.time - _coreStruckAt >= 0f && Time.time - _coreStruckAt < 0.06f;
            // The core has just locked a unit (its charge is read from the rules each frame; the rings begin to turn
            // towards it), and it has just lost half or three quarters of its life (2026-11-30).
            if (gate == "corelock") return s.CoreCharging && s.CoreCharge01 < 0.1f;
            if (gate == "corehurt") return Time.time - _coreHurtAt >= 0f && Time.time - _coreHurtAt < 0.08f;
            // A command was refused in the last half second (evidence: -bsRejectAt): its word is by the cards.
            if (gate == "refused") return Time.time - _refusedAt >= 0f && Time.time - _refusedAt < 0.6f;
            // (Their names begin with "death" so that the screenshot runner, which gives up any other gate once the run
            // is over, waits for them: the run is over at the very moment the Boss dies.)
            if (gate == "deathfall") { var f = BossRig; return f != null && f.Killed && f.DeathAge >= 0f && f.DeathAge < 0.1f; }
            if (gate == "deathland") { var f = BossRig; return f != null && f.Killed && f.look != null && f.DeathAge >= f.look.landAt - 0.05f && f.DeathAge < f.look.landAt + 0.2f; }
            if (gate == "bossbreak") return s.BossBreakTelegraph && (s.BossBreakUntil - s.Time) < 1.0f;
            if (gate == "bosscore") return s.BossAtCore;
            if (gate == "bossrage") return s.BossPhase3;
            if (gate == "bossdead") { var b = BossRig; return b != null && b.Killed && b.DeathAge > 0.45f && b.DeathAge < 0.8f; }
            if (gate == "bossbuild") return s.Phase == RunPhase.Wave && s.BossActive && s.PendingSlot >= 0;   // a guard being placed while the fight is on
            // An enemy in the middle of one of the stairs (2026-11-28): "stair" + L, M or R + 0 or 1 (the upper or the
            // lower flight), as in stairM0: seven characters. True while one is between 40 and 60 per cent of the way
            // down. (Q131 and Q132 looked for six characters and never knew these gates: the runner took the pictures
            // at once as for an unknown gate.)
            if (gate.Length == 7 && gate.StartsWith("stair", System.StringComparison.Ordinal) && "LMR".IndexOf(gate[5]) >= 0 && (gate[6] == '0' || gate[6] == '1'))
            {
                int lane = "LMR".IndexOf(gate[5]);
                var st = WorldLayoutData.Stairs[lane][gate[6] - '0'];
                float from = st[0] + (st[1] - st[0]) * 0.4f, to = st[0] + (st[1] - st[0]) * 0.6f;
                foreach (var e in s.Enemies)
                    if (e.id != s.BossEnemyId && e.lane == lane && e.traveled >= from && e.traveled <= to) return true;
                return false;
            }
            Debug.Log("[SHOT] unknown gate '" + gate + "'; capturing now");
            return true;
        }

        string DescribeState()
        {
            var s = _state;
            int guards = 0;
            foreach (var g in s.Guards) if (g != null && g.alive) guards++;
            return "phase=" + s.Phase + " wave=" + s.WaveIndex + "/" + s.Config.waves.Length + " result=" + s.Result +
                   " core=" + s.CoreHp + "/" + s.Config.coreHp + " crystal=" + s.Crystals + " riftEnergy=" + s.RiftEnergy +
                   " linkActive=" + s.LinkActive + " entry=" + NodeName(s.RiftEntryPreview) + " exit=" + NodeName(s.RiftExitPreview) +
                   " pendingSlot=" + s.PendingSlot + " guards=" + guards + " enemies=" + s.Enemies.Count +
                   " windups=" + _windups + " guardHits=" + _guardHits + " spears=" + _spears + " enemyScale=" + _enemyScale.ToString("0.##") +
                   " paused=" + _paused + " sound=" + (_sound == null ? "off" : _sound.Muted ? "muted" : "on") + " upgradePanelOpen=" + _upgrade.IsOpen +
                   " settingsOpen=" + _settings.IsOpen + (_camRig != null ? " camera[" + _camRig.Describe() + "]" : "") +
                   " padBeforeCoreHidden=" + PadHidden + " coreGhost=" + _coreGhostK.ToString("0.##") + " previewSlot=" + _previewSlot +
                   " bossPending=" + s.BossPending + " bossActive=" + s.BossActive + " bossHp=" + s.BossHp.ToString("0.#") + "/" + s.BossMaxHp +
                   " bossPhase=" + _bossPhase + " bossShield=" + s.BossShielded + " bossLane=" + (s.BossUnit != null ? s.BossUnit.lane : -1) +
                   " runTime=" + s.Time.ToString("0.0");
        }

        static string NodeName(int node) => node >= 0 && node < Battlefield.Nodes.Length ? Battlefield.Nodes[node].name : "-";

        bool AnyRig(System.Func<EnemyRig, bool> test)
        {
            foreach (var kv in _rigs) if (kv.Value.go != null && test(kv.Value)) return true;
            return false;
        }

        bool AnyGuardHurt()
        {
            for (int s = 0; s < _guardHurtUntil.Length; s++)
                if (_guardHurtUntil[s] > Time.time + GuardHurtS - 0.3f) return true;
            return false;
        }

        void NewRun()
        {
            ClearViews();
            _runNo++;
            _candidate = ShotRunner.Arg("-bsCandidate");
            _candidateMark = _candidate != null ? "候选数值  " + _candidate : null;
            _state = new GameState(RunConfig(), 1000 + _runNo, "run" + _runNo);
            _crystalsAtStart = _state.Crystals;
            _crystalsSeen = _state.Crystals; _crystalDelta = 0; _mCrystalDelta.Text = null;   // nothing is said about the opening balance
            _cursor = 0;
            _paused = false;
            _settings.Close();
            _autoDone = false;
            _hits = 0;
            _windups = 0;
            _guardHits = 0;
            _spears = 0;
            _autoRiftSerial = -1;
            _mixedPlaced = 0;
            _debrief = null;
            _debriefChecked = false;
            ResetTally();
            _upgrade.Reset();
            _upgrade.Enabled = _state.Config.upgradesEnabled;   // the choice between waves, if this number set has it
            Debug.Log("[BATTLE] new run " + _state.RunId + " " + _state.StatusLine + (_candidate != null ? "  CANDIDATE=" + _candidate : ""));
        }

        // -bsCandidate "<set>[+key=value...]" plays a candidate number set for this launch only: the same sets and
        // overrides the balance simulator runs on (BeyondSight.Core.Rules.NumberSets), for example
        // "runtime+start=90+bounty=0". "runtime" alone is the official numbers. Nothing is written anywhere: the
        // next launch without the argument plays the baseline, and a run on a candidate is marked on the bar and in
        // the log so that it is never taken for the baseline (decision 22).
        string _candidate, _candidateMark;

        RulesConfig RunConfig()
        {
            if (string.IsNullOrEmpty(_candidate) || _candidate == "runtime") return RulesConfig.Default();
            try { return NumberSets.Build(_candidate); }
            catch (System.Exception e)
            {
                Debug.LogError("[BATTLE] -bsCandidate '" + _candidate + "' is not a number set (" + e.Message + "); this launch plays the official numbers");
                _candidate = null;
                _candidateMark = null;
                return RulesConfig.Default();
            }
        }

        void ClearViews()
        {
            CancelDrag();                 // a new run lets go of a guard that was being dragged
            foreach (var kv in _rigs) if (kv.Value.go != null) Destroy(kv.Value.go);
            _rigs.Clear();
            foreach (var kv in _towers) if (kv.Value != null) Destroy(kv.Value);
            _towers.Clear();
            foreach (var s in _shots) if (s.go != null) Destroy(s.go);
            _shots.Clear();
            foreach (var s in _stuck) if (s.go != null) Destroy(s.go);
            _stuck.Clear();
            _spearFlights.Clear();
            for (int s = 0; s < _guardKeptUntil.Length; s++) { _guardKeptUntil[s] = 0f; _barFrac[s] = 0f; _towerBornAt[s] = 0f; _towerDeathAt[s] = 0f; }
            _pending.Clear();
            _fx.Clear();
            _heldDeath.Clear();
            _fxGate.Clear();
            _transit.Clear();
            _lateHits.Clear();
            // A new run begins with the core machine solid (BattleController.Pad.cs), and the core whole again (BattleController.Core.cs).
            _coreGhostK = 0f;
            if (_coreSolid != null && _ghostDrawn > 0.02f) DrawCoreGhost(0f);
            ResetCoreRun();
            if (_particles != null) _particles.Clear();
            if (_light != null) _light.Clear();        // and the light of the weapons with them (2026-11-29)
            for (int s = 0; s < _stringPull.Length; s++) { _stringPull[s] = 0f; _firedAt[s] = 0f; _wind[s] = 0f; }
            _frostAt.Clear();
            _answerWait.Clear();
            if (_link != null) _link.Clear();
            for (int n = 0; n < _gateMoteDebt.Length; n++) _gateMoteDebt[n] = 0f;
            if (_bossShield != null) _bossShield.SetActive(false);   // kept: it is made once (BattleController.Boss.cs)
        }

        // After the camera has moved for this frame: write the live particles and the link ribbon into their meshes.
        void LateUpdate()
        {
#if DEVELOPMENT_BUILD
            // The frame count of the diagnostic watcher (MainThreadWatch); only read by it, and only with -bsWatch.
            MainThreadWatch.Now = Time.time;
            if (MainThreadWatch.On)
            {
                MainThreadWatch.Beat++;
                // Once the ribbon has run for some seconds: where its compiled methods begin (compiles nothing new).
                if (!MainThreadWatch.LinkLearned && Time.time > 5f) MainThreadWatch.LearnLink();
            }
#endif
            // Collections since the late update of the frame before: a slow traced frame can then be told for a
            // collection from one that is something else.
            int collections = System.GC.CollectionCount(0);
            int ran = _traceGcAt < 0 ? 0 : collections - _traceGcAt;
            _traceGcAt = collections;
            bool timed = _tracePending;
            long h0 = timed || _phases != null ? Now() : 0, h1 = 0;
            if (_link != null) _link.Build();
            if (timed || _phases != null) h1 = Now();
            if (_particles != null)
            {
                _particles.Build();
                if (_particles.Alive > _particlesMax) _particlesMax = _particles.Alive;
            }
            if (_light != null) _light.Build();     // the additive light of the weapons (2026-11-29)
            if (_light != null && _light.Alive > _lightMax) _lightMax = _light.Alive;
            if (_phases != null) StorePhases(h0, h1);
            if (timed)
            {
                _tracePending = false;
                // What the main thread did in the frame: keys, the simulation's steps, the events of the rules
                // (a redirect is handled there), the enemies, the rest of the views, the gates and the link, the
                // rings; then this late update (the link's ribbon, then the particles), and the interface of the
                // frame before (it runs after LateUpdate).
                Debug.Log("[TRACE] frame=" + _traceFrame + " update(keys steps events enemies views link fx) us=" + _traceUpdate +
                          " lateLink=" + Us(h1 - h0) + " lateParticles=" + Us(Now() - h1) + " gui of the frame before=" + _traceGui +
                          " collections between the last two late updates=" + ran + " since launch=" + collections);
                _traceGui = 0;
                _traceGuiLeft = 2;            // this frame's layout and repaint, counted for the next traced frame
            }
        }

        static long Now() => System.Diagnostics.Stopwatch.GetTimestamp();
        static string Us(long ticks) => (ticks * 1000000L / System.Diagnostics.Stopwatch.Frequency).ToString();
        int _traceFrames;
        bool _tracePending;
        int _traceFrame;
        string _traceUpdate = "";
        long _traceGui;
        int _traceGuiLeft;
        int _traceGcAt = -1;

        // ---------------- frame phases, recorded without logging ----------------
        // With -bsPerf every frame notes, in memory, how long each part of this script took and how many lines were
        // logged in it; the file (perf_phases.csv, microseconds) is written when the Player quits. Nothing is logged
        // while the run is going: a line logged costs more than the frames that are being looked for
        // (VERIFICATION_LOG 9.34, the first redirect). A frame's interval that is not inside these parts was spent
        // outside this script: in the engine, or in other scripts.
        const int PhaseRows = 170000;
        const int PanelCount = 16;
        const int PhaseCols = 14 + PanelCount + 2;
        static readonly string[] PanelNames = { "pFx", "pPreview", "pEnemyBars", "pGuardBars", "pLinkPreview", "pRiftLabels", "pTopBar", "pRiftStatus",
                                                "pInfoPanel", "pCards", "pActions", "pHintBar", "pToast", "pResultPause", "pUpgrade", "pClicks" };
        float[,] _phases;
        int _phaseRows, _logLines, _uLogs, _fontRebuilds, _fontRebuildsAt;
        readonly long[] _panelUs = new long[PanelCount];
        readonly List<float> _fontRebuildTimes = new List<float>(64);
        readonly List<string> _redirectStalls = new List<string>();
        long _u0, _u1, _u2, _u3, _u4, _u5, _u6, _u7, _guiUs;
        string _phaseFile;

        void OnLogLine(string text, string stack, LogType type) => _logLines++;

        // The interface's font drew its texture again: a glyph was asked for that was not in it.
        void OnFontRebuilt(Font font)
        {
            _fontRebuilds++;
            if (_fontRebuildTimes.Count < 60) _fontRebuildTimes.Add(Time.time);
        }

        static float UsF(long ticks) => ticks * 1000000f / System.Diagnostics.Stopwatch.Frequency;

        // Handlers of a redirect that took more than 3 ms, with where the time went: noted in every run that has a
        // shot folder and written to perf_link.txt when the Player quits, only if there was something. In a
        // development Player with -bsWatch, a second thread also notes every time the main thread stood still for
        // 6 ms or more after the opening seconds, with the instruction pointer it was suspended at, sampled about
        // every 0.35 ms, its processor cycles and the process's page faults (MainThreadWatch).
        bool _noteSlow;
        string _shotDir;
        static readonly long SlowTicks = System.Diagnostics.Stopwatch.Frequency * 3L / 1000L;

        void WriteStalls()
        {
            string[] watched = new string[0];
#if DEVELOPMENT_BUILD
            // The watcher is stopped first: it must not hold the main thread suspended while the Player quits.
            MainThreadWatch.StopAndJoin();
            lock (MainThreadWatch.Stalls) watched = MainThreadWatch.Stalls.ToArray();
#endif
            if (_redirectStalls.Count == 0 && watched.Length == 0) return;
            try
            {
                var slow = new System.Text.StringBuilder();
                foreach (var s in _redirectStalls) slow.Append("redirect handler ").Append(s).Append('\n');
#if DEVELOPMENT_BUILD
                slow.Append("the watcher looked ").Append(MainThreadWatch.Polls).Append(" times\n");
#endif
                foreach (var s in watched) slow.Append(s).Append('\n');
                System.IO.File.WriteAllText(System.IO.Path.Combine(_shotDir, "perf_link.txt"), slow.ToString());
            }
            catch (System.Exception e) { Debug.Log("[PERF] could not write the slow link builds: " + e.Message); }
        }

        // Called after each part of the interface was drawn in a frame: adds what it took to that part's frame total.
        void Panel(int part, ref long since)
        {
            if (_phases == null) return;
            long t = Now();
            _panelUs[part] += t - since;
            since = t;
        }

        void StorePhases(long h0, long h1)
        {
            if (_phaseRows >= PhaseRows) return;
            long h2 = Now();
            int r = _phaseRows++;
            var p = _phases;
            p[r, 0] = UsF(_u1 - _u0); p[r, 1] = UsF(_u2 - _u1); p[r, 2] = UsF(_u3 - _u2); p[r, 3] = UsF(_u4 - _u3);
            p[r, 4] = UsF(_u5 - _u4); p[r, 5] = UsF(_u6 - _u5); p[r, 6] = UsF(_u7 - _u6); p[r, 7] = UsF(_u7 - _u0);
            p[r, 8] = UsF(h1 - h0); p[r, 9] = UsF(h2 - h1); p[r, 10] = UsF(h2 - h0);
            p[r, 11] = _guiUs; _guiUs = 0;     // the interface of the frame before: it runs after LateUpdate
            p[r, 12] = _uLogs;
            p[r, 13] = Time.frameCount;
            for (int k = 0; k < PanelCount; k++) { p[r, 14 + k] = UsF(_panelUs[k]); _panelUs[k] = 0; }   // (Q80 and Q81 wrote clock ticks here)
            p[r, 14 + PanelCount] = _fontRebuilds - _fontRebuildsAt; _fontRebuildsAt = _fontRebuilds;
            p[r, 15 + PanelCount] = HudSkin.StyleCount;
        }

        void WritePhases()
        {
            if (_phases == null || _phaseRows < 1) return;
            try
            {                var sb = new System.Text.StringBuilder(_phaseRows * 110 + 512);
                sb.Append("row,frame,updKeysUs,updStepsUs,updEventsUs,updEnemiesUs,updViewsUs,updLinkUs,updFxUs,updTotalUs,lateLinkUs,lateParticlesUs,lateTotalUs,guiOfFrameBeforeUs,logsInFrame");
                foreach (var part in PanelNames) sb.Append(',').Append(part).Append("Us");
                sb.Append(",fontRebuilds,styles\n");
                var p = _phases;
                for (int r = 0; r < _phaseRows; r++)
                {
                    sb.Append(r).Append(',').Append((int)p[r, 13]);
                    for (int c = 0; c < PhaseCols; c++) if (c != 13) sb.Append(',').Append((int)p[r, c]);   // 13 is the frame, printed before
                    sb.Append('\n');
                }
                System.IO.File.WriteAllText(_phaseFile, sb.ToString());
                // When the font's texture was drawn again, and how many text sizes were prepared (HudSkin.Prepare).
                var notes = new System.Text.StringBuilder();
                notes.Append("font texture rebuilt ").Append(_fontRebuilds).Append(" times; the first ones at (seconds): ").
                      Append(string.Join(", ", _fontRebuildTimes)).Append('\n').
                      Append("text sizes asked for: ").Append(HudSkin.Prepared).Append("; sizes in use at the end: ").Append(HudSkin.StyleCount).
                      Append(" (").Append(HudSkin.SizeList).Append("); characters asked per size: ").Append(HudSkin.Ascii.Length + HudCharset.Source.Length).Append('\n');
                notes.Append("asking for every size when the font was made took ").Append(HudSkin.WarmMs.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).
                      Append(" ms; sizes first asked for after the first second: ").Append(HudSkin.LateSizes.Count == 0 ? "none" : string.Join(", ", HudSkin.LateSizes)).Append('\n');
                notes.Append("what each asking cost: ").Append(string.Join(", ", HudSkin.Costs)).Append('\n');
                // The result panel: drawn once invisibly in the opening frame, then for real when the run ends.
                notes.Append("result panel: the invisible first drawing in the opening frame took ").Append((long)_warmUs).Append(" us; the first real drawing ").
                      Append((long)_resultFirstUs).Append(" us, of which taking the finished count of the debrief ").Append((long)_debriefLiveUs).
                      Append(" us; counting the same debrief from the whole event log (the reference, 1.5 s after the result) ").Append((long)_debriefReferenceUs).
                      Append(" us; whether the two counts agree is the [DEBRIEF] line of the log\n");
                System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(_phaseFile, ".txt").Replace("perf_phases", "perf_notes"), notes.ToString());
            }
            catch (System.Exception e) { Debug.Log("[PERF] could not write the frame phases: " + e.Message); }
        }

        static float Num(string text, string key)
        {
            int i = text.IndexOf(key, System.StringComparison.Ordinal);
            if (i < 0) return -1f;
            i += key.Length;
            int j = i;
            while (j < text.Length && (char.IsDigit(text[j]) || text[j] == '.' || text[j] == '-')) j++;
            return float.TryParse(text.Substring(i, j - i), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : -1f;
        }

        static float ArgNum(string key, float fallback)
        {
            var v = ShotRunner.Arg(key);
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        GameObject PreviewPart(string name, Material mat, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(_root, false);
            go.transform.localScale = size;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.SetActive(false);
            return go;
        }

        static Material MakeGhost(Material src, Color c)
        {
            var m = new Material(src);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetColor(ColorId, c);
            return m;
        }

        // ---------------- commands ----------------

        // Commands that move a resource: their log line carries the balance right after the command.
        static bool MovesResource(CommandType t) =>
            t == CommandType.ConfirmPlacement || t == CommandType.MoveGuard || t == CommandType.UnlockSlot || t == CommandType.ActivateRift;

        bool Send(CommandType type, int a = 0, int b = 0)
        {
            var cmd = CommandFactory.Create(type, _state.RunId, _state.PhaseSerial, a, b);
            bool ok = _state.ApplyCommand(cmd);
            if (!ok) { Toast(Localize(_state.LastRejectReason), null, true); Snd("ui_reject"); _refusedAt = Time.time; }
            else if (type == CommandType.ConfirmPlacement) Snd("ui_place");
            else if (type != CommandType.BeginWave) Snd("ui_click");     // the wave has its own gong
            // The rules' event payload carries the delta ("bolt at slot 0 -40"), not the balance. This line is
            // where the balance after each individual command can be read: 150, 110, 70, 30 for three bolt towers.
            if (!ok || MovesResource(type))
                Debug.Log("[BATTLE] cmd " + type + (ok ? " ok" : " REJECTED: " + _state.LastRejectReason) +
                          " | crystal=" + _state.Crystals + " energy=" + _state.RiftEnergy);
            return ok;
        }

        // What the interface has to say for a moment. `near` (2026-11-30): the reason something was refused - it
        // stands by the cards it is about (DrawToast), not with the notices of the battle.
        void Toast(string text, Color? ink = null, bool near = false)
        {
            _toast = text;
            _toastUntil = Time.time + ToastS;
            _toastInk = ink;
            _toastNear = near;
        }
        bool _toastNear;
        // -bsToastOld: every toast just above the cards, as until Q192.
        static readonly bool ToastOld = ShotRunner.Has("-bsToastOld");
        // Evidence only (-bsRejectAt <seconds>, 2026-11-30): once, at that time of the run, the interface asks the rules
        // to confirm a placement that was never begun. The rules refuse it as they refuse anything (GameState: "no
        // placement preview", logged as CommandRejected), and what a player gets for a refusal - its word by the cards,
        // its sound - is on screen to be captured (gate "refused"). The scripted player never misplaces anything, so
        // there was no other way to see it. A run with it is not the standard game (one event more in the log).
        float _rejectAt = ArgNum("-bsRejectAt", -1f);
        float _refusedAt = -10f;           // Time.time of the last refusal

        // The tactical camera, taken again here (2026-11-30). The host adds this controller and makes the camera rig
        // right after it (BootEntry.Awake), so TacticalCamera.Live was still null in this controller's Awake - and
        // until Q194 the controller never had the rig. What that cost, found with the real mouse on Q194
        // (Evidence/Real06_Q194_skin: no "视角已移动 F 复位" after the camera had been moved): the hint never came up,
        // the camera was not held while a card was dragged or the settings were open, and no kick of the camera was
        // ever given - not when the core is struck, not when the Boss's blow lands, not when it falls (the bursts of
        // Q182_moments show no frame moved). Start runs after every Awake.
        void Start()
        {
            if (_camRig == null) _camRig = TacticalCamera.Live;
            if (_camRig != null) _camRig.Blocked = () => DragActive || _settings.IsOpen;
            Debug.Log("[CAMERA] the battle controller " + (_camRig != null ? "holds the tactical camera: kicks, the hold while a card is dragged or the settings are open, and the hint are on" : "has no tactical camera (none was made for this launch)"));
        }

        /// <summary>
        /// Gives the battle its camera and its camera rig (AR01, 2026-11-30). BootEntry calls it before the
        /// battle's first frame, so that the battle is never without a camera it should have had: until Q197 the
        /// controller looked for the rig in its Start and, the rig being made after it, held none for three days.
        /// A null camera is a launch that has none for it to draw through (a device build before the XR rig).
        /// </summary>
        public void Bind(Camera cam, TacticalCamera rig)
        {
            _cam = cam;
            _camRig = rig;
        }

        /// <summary>True when the battle has a camera to draw through (one was bound to it, or one was found).</summary>
        public bool HasCamera => _cam != null;

        /// <summary>The rules of this battle, for tests and diagnostics. Read only.</summary>
        public BeyondSight.Core.Rules.GameState State => _state;

        // ---------------- per frame ----------------

        void Update()
        {
            if (_state == null) return;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            // The actions of this frame (AR01, 2026-11-30): read once here from the source in use, keyboard or device.
            var actions = BattleInteractionService.Capture();
            // The beds (2026-11-29, BattleSound): the music follows the phase of the run; the core's hum swells while the
            // core charges and when it is hurt. Read from the rules every frame, cheap when nothing has changed.
            if (_sound != null)
            {
                _sound.Bed(_state.Result != RunResult.Running ? "end" : _state.BossActive ? "boss" : _state.Phase == RunPhase.Wave ? "wave" : "calm");
                _sound.Hum(0.35f + 0.45f * _state.CoreCharge01 + 0.20f * (1f - _state.CoreHpFraction));
            }
            // Every frame notes the time at the end of each part of it (eight readings of the clock, about 20 ns
            // each). The three frames after each of the first three redirects write them to the log, in LateUpdate:
            // the redirect itself is handled inside the frame, so the frame cannot know in advance to time itself.
            long a0 = Now(), a1 = 0, a2 = 0, a3 = 0, a4 = 0, a5 = 0, a6 = 0, a7 = 0;
            int logs0 = _logLines;
            // The settings panel holds the battle still like a pause does (2026-11-29).
            if (actions.Pause && _state.Result == RunResult.Running && !_upgrade.IsOpen && !_settings.IsOpen) _paused = !_paused;
            if (actions.Mute && _sound != null)
            {
                _sound.ToggleMute();
                Toast(_sound.Muted ? "已静音（再按 M 恢复声音）" : "声音已打开");
            }
            bool still = _paused || _settings.IsOpen;
            if (_sound != null) _sound.Paused = still;
            if (_settings.IsOpen) _settings.HandleKeys();   // modal: Esc belongs to the panel
            else if (_upgrade.IsOpen) _upgrade.HandleKeys();   // modal: Enter, digits and Space belong to the panel
            else HandleKeys(in actions);
            DragWatchdog();                // a drag whose release the interface never reported (BattleController.Drag.cs)
            a1 = Now();

            // Fixed-step simulation. The step used to be "this frame's delta time, capped at 0.1 s", so the step
            // size followed the frame rate and one seed played out differently on every build and machine (the
            // same seed ended at 169.9 s, 189.2 s and 196.2 s on 2026-11-25). The scripted player now decides on
            // the same step boundaries as the rules, so a seed gives the same event log whatever the frame rate.
            if (still || _state.Result != RunResult.Running)
            {
                // The shots of a run that has just ended are not updated any more: a kill still waiting for one
                // must fall now, or the last enemy of a won run would stand there for good. This runs before
                // the end-of-run line is written, so that line's counts add up.
                if (_state.Result != RunResult.Running && _heldDeath.Count > 0) ReleaseAllHeld();
                if (_autoPlay) AutoPlay();   // only end-of-run bookkeeping happens here
                // An evidence pause (-bsPauseAt) ends by itself once the "pause" capture exists.
                if (_evidencePause && ShotRunner.WasCaptured("pause")) { _evidencePause = false; _paused = false; }
            }
            else
            {
                // Evidence only: see _rejectAt.
                if (_rejectAt >= 0f && _state.Time >= _rejectAt) { _rejectAt = -1f; Send(CommandType.ConfirmPlacement); }
                _simDebt = Mathf.Min(_simDebt + Time.unscaledDeltaTime * Time.timeScale, FixedStep * MaxStepsPerFrame);
                int steps = 0;
                while (_simDebt >= FixedStep && _state.Result == RunResult.Running && steps < MaxStepsPerFrame)
                {
                    if (_autoPlay) AutoPlay();
                    _state.Tick(FixedStep);
                    _simDebt -= FixedStep;
                    steps++;
                }
            }
            RecordFrame();

            a2 = Now();
            ProcessEvents();
            FireLateHits();             // shots that waited for a carried unit to come out of the link (OnGuardHit)
            a3 = Now();
            SyncEnemies();
            UpdateFrostMarks();           // frost under and on the units that are slowed (BattleController.Weapons.cs)
            UpdateBossView();            // the rings of the Boss's slam and of its break, and its shield (BattleController.Boss.cs)
            a4 = Now();
            SyncTowers();
            UpdateCoreGhost(Time.unscaledDeltaTime);   // the core machine steps aside for the pad before it (BattleController.Pad.cs)
            UpdateGhost();
            UpdateShots();
            UpdateStuck();              // spears that have struck: they quiver, then go
            UpdatePending();
            UpdateDeaths();
            a5 = Now();
            UpdateGateLooks();
            UpdateRiftLink(Time.deltaTime);
            a6 = Now();
            // The ground rings go into one mesh each frame (BattleFx), submitted here: everything that asks for a
            // telegraph does so above, because one asked for from OnGUI would be a frame late.
            QueueTelegraphs();
            QueuePreviewRing();
            QueueWeaponOverlays();          // the ballista's string while it is drawn (BattleController.Weapons.cs)
            _fx.Flush(_cam, transform);
            a7 = Now();
            if (_phases != null)
            {
                // Kept for LateUpdate, which writes the whole frame's row (Update can return early below).
                _u0 = a0; _u1 = a1; _u2 = a2; _u3 = a3; _u4 = a4; _u5 = a5; _u6 = a6; _u7 = a7;
                _uLogs = _logLines - logs0;
            }
            if (_traceFrames > 0)
            {
                _traceUpdate = Us(a1 - a0) + " " + Us(a2 - a1) + " " + Us(a3 - a2) + " " + Us(a4 - a3) + " " + Us(a5 - a4) + " " + Us(a6 - a5) + " " + Us(a7 - a6);
                _traceFrame = Time.frameCount;
                _tracePending = true;          // this frame's phases are written by LateUpdate
                _traceFrames--;
            }
            // Evidence: -bsPauseAt <seconds> pauses the run once at that battle time (the pause panel on screen).
            if (_pauseAt >= 0f && _state.Time >= _pauseAt) { _pauseAt = -1f; _evidencePause = true; _paused = true; return; }
            // Evidence: -bsSettingsAt <seconds> opens the settings panel once at that battle time, until a capture
            // named "settings" exists (the panel on screen, in a given mode or size).
            if (_settingsAt >= 0f && _state.Time >= _settingsAt) { _settingsAt = -1f; _settingsEvidence = true; _settings.Open(_settingsTab); return; }
            if (_settingsEvidence && ShotRunner.WasCaptured("settings")) { _settingsEvidence = false; _settings.Close(); }
            // Evidence every 30 s of battle time, so a run that is cut short still leaves the numbers.
            if (_autoPlay && _state.Time - _feetLogAt >= 30f)
            {
                _feetLogAt = _state.Time;
                Debug.Log("[RIGFEET] t=" + _state.Time.ToString("0") + " speed=" + Time.timeScale.ToString("0.#") + " " + EnemyRig.FeetStats());
            }
        }

        // The keys act through the actions of the frame (BattleInteractionService): the keyboard is one way to
        // give them, a device source is another. The order and the conditions are those the method always had.
        void HandleKeys(in BattleActionFrame actions)
        {
            if (_state.Result != RunResult.Running) return;
            if (actions.SelectGuard0) Send(CommandType.SelectGuardType, 0);
            if (actions.SelectGuard1) Send(CommandType.SelectGuardType, 1);
            if (actions.SelectGuard2) Send(CommandType.SelectGuardType, 2);
            // A guard being dragged is let go first; Esc lets go of the rest only when nothing is being dragged.
            if (DragActive && actions.Cancel) { CancelDrag(); return; }
            if (_paused) return;
            if (actions.Cancel) Send(CommandType.CancelSelection);
            if (actions.Confirm && _state.PendingSlot >= 0) Send(CommandType.ConfirmPlacement);
            if (actions.BeginWave && _state.Phase == RunPhase.Prep) Send(CommandType.BeginWave);
            if (actions.ActivateRift && _state.Phase == RunPhase.Wave) TryActivateRift();
        }

        void TryActivateRift()
        {
            Send(_state.SealRiftBlockReason() == null ? CommandType.SealRift : CommandType.ActivateRift);
        }

        void ProcessEvents()
        {
            var ev = _state.Log.Events;
            if (_cursor >= ev.Count) return;
            int end = ev.Count;   // events appended meanwhile are read next frame
            bool logged = false;
            while (_cursor < end)
            {
                var e = ev[_cursor++];
            Tally(e);
                bool show;
                switch (e.type)
                {
                    case RuleEvent.GuardHit:
                        OnGuardHit(e.payload);
                        show = false;
                        break;
                    case RuleEvent.SpearTelegraph:
                        // The rules log the wind-up of EVERY minion attack under this (legacy) name.
                        OnWindup(e.payload);
                        show = false;
                        break;
                    case RuleEvent.SpearHitGuard:
                        OnStrike(e.payload);
                        show = false;
                        break;
                    case RuleEvent.EnemyKilled:
                        MarkDeath(e.payload, true);
                        show = false;
                        break;
                    case RuleEvent.CoreHit:
                        MarkDeath(e.payload, false);   // the unit reached the core: it sinks into it
                        SndAt("core_hit", _core != null ? _core.position : Vector3.zero);
                        CoreStruck();                  // the core itself answers (2026-11-30): a flare, rings, a kick of the camera
                        show = true;
                        break;
                    case RuleEvent.GuardDestroyed:
                        OnGuardLost(e.payload);
                        show = true;
                        break;
                        case RuleEvent.WaveCleared:
                        // After a cleared wave the choice between cards is opened (the rules have rolled the offers;
                        // UpgradePanel shows them and sends the command). Nothing is applied here.
                        _clearedWave = _state.WaveIndex;     // read here: the scripted player waits for it (AutoStep)
                        if (_upgrade.Enabled && _state.Result == RunResult.Running) _upgrade.Open(_state);
                        // The wave is held (2026-11-30): a stinger for it, heard as the choice of cards opens with the
                        // wave's numbers on it - three bells when nothing was lost in the wave, two when something was.
                        // Not for the Boss's wave: that one has the run's own stinger.
                        if (!_state.BossBattle)
                        {
                            var tally = UpgradePanel.TallyOfWave(_state, _state.WaveIndex);
                            Snd(tally.CoreLost == 0 && tally.GuardsLost == 0 ? "wave_held" : "wave_cost");
                        }
                        show = true;
                        break;
                    case RuleEvent.WaveStarted:
                        // The wave of 断界将 has its own stinger (when its rig appears: OnBossEntered), not the gong.
                        if (!_state.BossActive) Snd("wave_start");
                        // A wave may be started with the choice still open (the "开始潮汐" button is outside the
                        // panel): the card not taken has lapsed, and the panel must not stay over the field.
                        _upgrade.Reset();
                        show = true;
                        break;
                    case RuleEvent.Victory:
                        _victoryAt = Time.time;         // the result waits for 断界将's fall from this moment (the interface, OnGUI)
                        Snd("victory");
                        show = true;
                        break;
                    case RuleEvent.Defeat:
                        Snd("defeat");
                        show = true;
                        break;
                    case RuleEvent.GuardPlaced:
                        show = true;
                        break;
                    // The Boss fight (BattleController.Boss.cs). Its entrance is shown when its rig appears.
                    case RuleEvent.BossSpawned:
                        show = true;
                        break;
                    case RuleEvent.BossIncoming:
                    case RuleEvent.BossShield:
                    case RuleEvent.BossPhase2:
                    case RuleEvent.BossPhase3:
                    case RuleEvent.BossBreakTelegraph:
                    case RuleEvent.BossBroke:
                    case RuleEvent.BossReinforce:
                    case RuleEvent.BossSlamTelegraph:
                    case RuleEvent.BossSlamHit:
                    case RuleEvent.BossAtCore:
                    case RuleEvent.BossStrike:
                        OnBossEvent(e);
                        show = true;
                        break;
                    case RuleEvent.RiftActivated:
                        OnRiftActivated();
                        show = true;
                        break;
                    case RuleEvent.RiftRedirected:
                        OnRiftRedirected(e.payload);
                        show = true;
                        break;
                    case RuleEvent.RiftChart:
                        OnRiftChart(e.payload);   // the links of the next wave: the gates and the panel say so
                        show = true;
                        break;
                    case RuleEvent.CoreCharge:
                        OnCoreCharge(e.payload);  // the core has locked a unit: the charge is read from the rules each frame
                        show = false;
                        break;
                    case RuleEvent.CoreShot:
                        show = false;             // its GuardHit line (from "core") is what the view answers
                        break;
                    default:
                        show = false;
                        break;
                }
                if (!show) continue;
                logged = true;
                Debug.Log("[BATTLE] " + e.type + " t=" + e.time.ToString("0.00") + " " + e.payload);
            }
            // One status line per batch, read after the batch. It used to be appended to every event line, which
            // made three same-frame placements all print the final balance ("crystal=30" on each of them).
            if (logged) Debug.Log("[BATTLE] state | " + _state.StatusLine);
        }

        // The rules resolve a hit on the fire tick. The visual impact (flash, nudge) waits for the projectile to
        // arrive, so the enemy reacts when the shot lands. Rule state is never written from here.
        // A unit inside a link (2026-11-28) is hit when it has come out, not where it went in. The guards fire at the
        // rules' position, which is the exit from the step of the redirect on; the view still has the unit at the
        // entry. Until Q120 the bolt was spawned at once, flew at the unit as it stood at the entry, and a unit
        // killed on arrival fell there: nothing came out of the exit, and the comet arrived at an empty gate
        // (Evidence/Q120_burstn: the first unit of every run, the piercer on slot 1 having the left inner gate in
        // its reach). The hit is kept until the unit is due at the exit and well on its way out; if the rules
        // killed it, that fall is held too (GuardKill, ReleaseHeldDeaths) and SyncCarriedDead brings it out.
        void OnGuardHit(string payload)
        {
            int enemyId = Parse(payload, "enemy=");
            int slot = Parse(payload, "slot=");
            if (enemyId < 0) return;
            if (_transit.TryGetValue(enemyId, out var ride) && !ride.landed)
            {
                // Kept, and counted when it is fired (FireLateHits comes back here with the unit out).
                _lateHits.Add(new LateHit { payload = payload, at = ride.until + HitAfterArrivalS, enemy = enemyId });
                return;
            }
            _hits++;
            if (payload.StartsWith("core ->", System.StringComparison.Ordinal)) { SpawnCoreShot(enemyId); return; }   // the core's own bolt
            // A unit the first unit's bolt went on to, or a chill that spread: no shot of its own in the rules.
            bool onward = payload.StartsWith("pierce ", System.StringComparison.Ordinal) || payload.StartsWith("chill ", System.StringComparison.Ordinal);
            if (!WeaponsOld)
            {
                // Units hit by the same shot of the same guard in the same tick (2026-11-29, BattleController.Weapons.cs):
                // the splash of a shell, the units a bolt went on through, the chill that spread. They answer when that
                // shot lands (LandAlso) instead of each at once.
                Shot same = null;
                for (int i = 0; i < _shots.Count && same == null; i++)
                {
                    var x = _shots[i];
                    if (x.kind != null && x.slot == slot && x.frame == Time.frameCount) same = x;
                }
                if (same != null)
                {
                    float settled = ParseF(payload, "dmg=");
                    (same.also ?? (same.also = new List<(int, float)>())).Add((enemyId, settled));
                    if (payload.StartsWith("pierce ", System.StringComparison.Ordinal)) same.alsoPierce = true;
                    if (payload.StartsWith("chill ", System.StringComparison.Ordinal)) same.alsoChill = true;
                    return;
                }
            }
            if (onward) { Impact(enemyId); return; }        // nothing to belong to (a shot fired later, out of a link): it lands at once
            if (slot >= 0 && slot < _state.Guards.Length && _rigs.ContainsKey(enemyId))
            {
                // The rules name the guard by its type index ("guard=1"), not by its id. Until build Q28 the index
                // was compared with the ids, never matched, and every guard's shot took the bolt's look.
                int type = Parse(payload, "guard=");
                string guardId = type >= 0 && type < _state.Config.guards.Length ? _state.Config.guards[type].id : "bolt";
                Shot fired = WeaponsOld ? SpawnGuardShot_Q164(slot, enemyId, guardId) : SpawnGuardShot(slot, enemyId, guardId);
                if (fired != null) fired.dmg = ParseF(payload, "dmg=");
            }
            else Impact(enemyId);   // splash, chain and synergy hits carry no slot: they land at once
        }

        // The hits that waited for a unit to come out of a link (OnGuardHit), in the order the rules settled them.
        // The shot is fired at the unit where it now stands, in front of the exit gate, and lands on it there. A
        // kill held for that unit is timed from this moment like any other held kill (ReleaseHeldDeaths).
        void FireLateHits()
        {
            if (_lateHits.Count == 0) return;
            float now = Time.time;
            for (int i = 0; i < _lateHits.Count;)
            {
                if (now < _lateHits[i].at) { i++; continue; }
                var hit = _lateHits[i];
                _lateHits.RemoveAt(i);
                if (_heldDeath.ContainsKey(hit.enemy)) _heldDeath[hit.enemy] = now;
                OnGuardHit(hit.payload);
            }
        }

        // A hit lands on a unit: it flashes, and (since 2026-11-29) is shoved away from `from`, where the blow came
        // from - the muzzle of the guard that fired. Without an origin, and in the fire of Q164 (-bsWeapons0), the
        // old nudge: back along the unit's own facing.
        void Impact(int enemyId, Vector3? from = null)
        {
            FirstUse.Mark("impact");
            if (!_rigs.TryGetValue(enemyId, out var v)) return;
            v.Flash(Time.time);
            if (!WeaponsOld && from.HasValue) v.Punch(from.Value, 0.8f);
            else v.Nudge();
        }

        // A wind-up started. Its length is in the event; the rig's pose and ring follow the rule state's charge.
        void OnWindup(string payload)
        {
            _windups++;
            int enemyId = Parse(payload, "enemy=");
            if (_rigs.TryGetValue(enemyId, out var rig)) rig.windupTotal = Mathf.Max(0.05f, Num(payload, "charge="));
        }

        // A strike lands on the fire tick in the rules. The view shows the swing now and the guard's reaction
        // when the blow arrives: at once for a melee hit, after the spear's flight for a throw.
        void OnStrike(string payload)
        {
            int enemyId = Parse(payload, "enemy=");
            int slot = Parse(payload, "slot=");
            int dmg = Parse(payload, " -");
            if (slot < 0 || slot >= _state.Guards.Length) return;
            _guardHits++;
            Vector3 at = TowerPos(slot) + Vector3.up * 1.3f;
            if (_rigs.TryGetValue(enemyId, out var rig))
            {
                bool thrown = rig.HasSpear;
                rig.Strike(at, Time.time);
                SndAt("spear_throw", rig.Position);     // the arm swings: a breath of air (Q151)
                if (thrown)
                {
                    // The arm swings now; the spear leaves the hand when the swing points it forward (ReleaseSpear). The gate for
                    // the screenshot runner opens here, so a burst films the swing, the release and the flight.
                    _spears++;
                    float flight = Mathf.Clamp(Vector3.Distance(rig.SpearTip, at) / 20f, 0.24f, 0.5f);
                    var f = new SpearFlight { slot = slot, dmg = dmg, landAt = Time.time + ReleaseHold + flight };
                    _spearFlights.Add(f);
                    _pending.Add(new Pending { at = Time.time + ReleaseHold, run = () => ReleaseSpear(rig, at, f, () => GuardHit(slot, dmg)) });
                    OpenFxGate("fxspear", rig.SpearTip, at, ShotRunner.FxShot.Throw);
                    return;
                }
            }
            _pending.Add(new Pending { at = Time.time + 0.07f, run = () => GuardHit(slot, dmg) });
        }

        // The spear leaves the hand as the spear the figure holds (2026-11-28): a copy of that model flies from the hand to the
        // guard, head first, turning with its flight, with a faint gold trail; where it strikes it stays a moment and quivers
        // (Stick), and the guard reacts when the head arrives (onLand). The thrower's arm swings its spear a full turn
        // (EnemyRig: 165 to -95 degrees in 0.12 s): from hanging down it comes forward, level and a little up a third of the
        // way into the swing, and goes on up and back over the shoulder. The copy is taken from the hand where it points
        // forward (ReleaseHold after the rules' tick), so what flies is the spear as it left the hand.
        // Until Q133 a brown capsule flew dead straight in 0.16 s whatever the distance, pointing where it had left the hand.
        // -bsSpearCapsule flies the capsule again.
        const float ReleaseHold = 0.03f;
        void ReleaseSpear(EnemyRig rig, Vector3 at, SpearFlight f, System.Action onLand)
        {
            var spear = rig.SpearModel;
            if (spear == null || rig.DeathStarted)
            {
                // The thrower fell before it let go: no spear flies, and the hit the rules settled shows now.
                _spearFlights.Remove(f);
                onLand();
                return;
            }
            rig.HideSpear();
            Vector3 tip = rig.SpearTip, joint = spear.position;
            Quaternion rot0 = spear.rotation;
            float d = Vector3.Distance(tip, at);
            float flight = Mathf.Clamp(d / 20f, 0.24f, 0.5f);
            Vector3 head = tip - joint;
            float len = head.magnitude;
            Vector3 axis0 = len > 1e-4f ? head / len : (at - tip).normalized;
            // The throw goes the way the spear points as it leaves the hand. The path is the straight line from the hand to
            // the guard plus an arc, and the arc is set so that the path leaves at the spear's own angle: it rises, turns
            // over and comes down on the guard. (Until Q138 the arc was 0.15-0.6 m whatever the release, so a spear that
            // left the hand pointing 20 degrees up dropped its nose 40 degrees in the first two frames.) A spear that leaves
            // pointing down already flies nearly straight.
            float up0 = Mathf.Clamp(axis0.y, -0.95f, 0.95f);
            float chord = new Vector2(at.x - tip.x, at.z - tip.z).magnitude;
            float arc = Mathf.Clamp((chord * up0 / Mathf.Sqrt(1f - up0 * up0) - (at.y - tip.y)) / 4f, 0.05f, 1.6f);
            f.landAt = Time.time + flight;
            System.Action land = () => { _spearFlights.Remove(f); onLand(); };
            bool model = !ShotRunner.Has("-bsSpearCapsule");
            GameObject go = null;
            if (model)
            {
                // The copy takes the hand's pose from the spear itself. (Q134 made it with the two-argument Instantiate under
                // the battle root and took that for its world pose: it kept the spear's LOCAL pose instead, so the copy stood
                // metres from the hand, its "axis" and "length" were measured from there, and it flew standing on end, head
                // down, several metres behind its own path. Evidence/Q134_speara.)
                go = Object.Instantiate(spear.gameObject, _root);
                go.SetActive(true);
                go.transform.SetPositionAndRotation(joint, rot0);
            }
            Shot shot = new Shot { target = -1, from = tip, last = at, t0 = Time.time, dur = flight, onLand = land, nextTrail = Time.time, go = go, log = _spears == 1 };
            shot.arc = arc;
            if (model)
            {
                // The trail is what makes the throw readable from the battle camera, where the spear itself is a dark dash
                // about forty pixels long seen almost end-on (Evidence/Q137_speartaca): a short streak of orange dots, the
                // colour of "something is about to hit", 3.6 m long. Q134-Q137 left 0.13 m gold dots: not visible there.
                shot.trail = BattleFx.Warn; shot.trailEvery = 0.02f; shot.trailSize = 0.24f; shot.trailLife = 0.18f;
                shot.orient = true;
                shot.ownObject = true;
                shot.rot0 = rot0;
                shot.len = len;
                shot.axis0 = axis0;
                shot.axisLocal = Quaternion.Inverse(rot0) * axis0;
                _shots.Add(shot);
            }
            else
            {
                Shot capsuleShot = SpawnShot(_spearMat, tip, at, flight, -1, land, 0.07f, 1.8f);   // adds itself to the list
                capsuleShot.arc = arc;
            }
            if (shot.log)
                Debug.Log("[SPEAR] t=" + Time.time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " from=" + V3(tip) + " at=" + V3(at) +
                          " d=" + d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " flight=" + flight.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                          " arc=" + arc.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                          " leave=" + (Mathf.Atan2(up0, Mathf.Sqrt(1f - up0 * up0)) * Mathf.Rad2Deg).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "deg" +
                          " strike=" + (Mathf.Atan2((at.y - tip.y) - 4f * arc, Mathf.Max(0.01f, chord)) * Mathf.Rad2Deg).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "deg" +
                          " joint=" + V3(joint) + " len=" + len.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " axis0=" + V3(axis0) +
                          " scale=" + spear.lossyScale.ToString("0.00") + " spear=" + spear.name + " children=" + spear.childCount);
        }

        static string V3(Vector3 v) =>
            "(" + v.x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", " + v.y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
            ", " + v.z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")";

        // A spear that has struck stays where it is, head in the guard, and quivers about the head; after StuckLife it goes.
        // No more than StuckMax at a time: the oldest goes first.
        struct Stuck { public GameObject go; public Vector3 head, dir, axis; public Quaternion rot; public float len, began, until; }
        readonly List<Stuck> _stuck = new List<Stuck>(StuckMax);
        const int StuckMax = 8;
        const float StuckLife = 1.1f;
        const float StuckFade = 0.25f;                                  // the last of StuckLife, over which it shrinks into the point it struck (Q153)
        static readonly bool StuckPop = BeyondSight.Boot.ShotRunner.Has("-bsStuckPop");   // -bsStuckPop: it pops out of the picture after StuckLife, as before
        void Stick(GameObject go, Vector3 head, Vector3 dir, Quaternion rot, float len)
        {
            if (_stuck.Count >= StuckMax)
            {
                var old = _stuck[0];
                _stuck.RemoveAt(0);
                if (old.go != null) Destroy(old.go);
            }
            Vector3 axis = Vector3.Cross(dir, Vector3.up);
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.right;
            _stuck.Add(new Stuck { go = go, head = head, dir = dir, axis = axis.normalized, rot = rot, len = len, began = Time.time, until = Time.time + StuckLife });
        }

        void UpdateStuck()
        {
            for (int i = _stuck.Count - 1; i >= 0; i--)
            {
                var s = _stuck[i];
                if (Time.time >= s.until || s.go == null)
                {
                    if (s.go != null) Destroy(s.go);
                    _stuck.RemoveAt(i);
                    continue;
                }
                float age = Time.time - s.began;
                Quaternion q = Quaternion.AngleAxis(6f * Mathf.Exp(-age * 6f) * Mathf.Sin(age * 2f * Mathf.PI * 11f), s.axis);
                // Its last quarter second (Q153): it shrinks into the point it struck, instead of popping out of the
                // picture after 1.1 s. -bsStuckPop: the pop again.
                float left = s.until - Time.time;
                float k = !StuckPop && left < StuckFade ? Mathf.Max(0.01f, left / StuckFade) : 1f;
                s.go.transform.localScale = Vector3.one * k;
                s.go.transform.rotation = q * s.rot;
                s.go.transform.position = s.head - (q * s.dir) * (s.len * k);
            }
        }

        void GuardHit(int slot, int dmg)
        {
            Vector3 pad = TowerPos(slot);
            _fx.Burst(pad, 1.6f, BattleFx.Harm);
            _fx.Note(pad + Vector3.up * _towerTop[slot], dmg > 0 ? "-" + dmg : "受击", BattleFx.Harm);
            _guardHurtUntil[slot] = Time.time + GuardHurtS;
            _particles.GuardBlow(pad + Vector3.up * 1.3f);
            SndAt("guard_hurt", pad + Vector3.up * 1.3f);
            SndAt("spear_land", pad + Vector3.up * 1.3f);   // under it: the head biting in (only spears reach a guard; Q151)
        }

        void OnGuardLost(string payload)
        {
            int slot = Parse(payload, "slot=");
            if (slot < 0 || slot >= _state.Guards.Length) return;
            // A spear is still on its way to this guard: the guard stands until the last of them arrives, and falls then.
            float landAt = SpearLandsAt(slot);
            if (landAt >= 0f)
            {
                if (landAt > _guardKeptUntil[slot]) _guardKeptUntil[slot] = landAt;
                int sl = slot;
                _pending.Add(new Pending
                {
                    at = landAt + 0.03f,
                    // Skip it only if another guard has been built on the slot by then. (The rules drop the fallen guard from
                    // their table, so "a guard is there" means a new one. Q138 and Q139 tested the opposite, found the empty
                    // slot every time, and a guard felled by a spear fell without its burst, its note and its sound.)
                    gone = () => _state.Guards[sl] != null,
                    run = () => ShowGuardLost(sl)
                });
                Vector3 pad = TowerPos(slot);
                OpenFxGate("fxguardlost", pad, pad + Vector3.up * 1.3f, ShotRunner.FxShot.Weapon);   // the runner films it fall
                return;
            }
            ShowGuardLost(slot);
        }

        // When the last spear on its way to the guard in `slot` arrives; -1 when none is.
        float SpearLandsAt(int slot)
        {
            float landAt = -1f;
            foreach (var f in _spearFlights) if (f.slot == slot && f.landAt > landAt) landAt = f.landAt;
            return landAt;
        }

        // The life the spears on their way to the guard in `slot` are about to take: held back from its bar until they arrive.
        float SpearHeld(int slot)
        {
            float held = 0f;
            foreach (var f in _spearFlights) if (f.slot == slot) held += f.dmg;
            return held;
        }

        // The guard in `slot` is gone: the spears stuck in it go with it.
        void DropStuckAt(int slot)
        {
            if (_stuck.Count == 0) return;
            Vector3 pad = TowerPos(slot);
            for (int i = _stuck.Count - 1; i >= 0; i--)
            {
                Vector3 d = _stuck[i].head - pad;
                d.y = 0f;
                if (d.magnitude > 1.3f) continue;
                if (_stuck[i].go != null) Destroy(_stuck[i].go);
                _stuck.RemoveAt(i);
            }
        }

        void ShowGuardLost(int slot)
        {
            Vector3 pad = TowerPos(slot);
            _fx.Burst(pad, 2.4f, BattleFx.Harm, 0.6f);
            _fx.Burst(pad, 3.2f, new Color(1f, 0.52f, 0.24f, 0.72f), 0.9f, 5f);
            _fx.Note(pad + Vector3.up * 2.4f, "守卫损毁", BattleFx.Harm);
            _particles.GuardBlow(pad + Vector3.up * 1.0f, 1.6f);
            _particles.GuardBlow(pad + Vector3.up * 2.2f, 1.6f);
            for (int i = 0; i < 10; i++)
            {
                Vector3 side = WeaponFx.Scatter(Vector3.up, 1f);
                side.y = Mathf.Abs(side.y) + 0.35f;
                _particles.Emit(pad + Vector3.up * 1.0f, side * WeaponFx.Range(2.4f, 4.5f), WeaponFx.Chip,
                    0.16f, WeaponFx.Range(0.45f, 0.75f), 9f, 1.2f, 0.06f);
            }
            SndAt("guard_lost", pad + Vector3.up);
        }

        // ---------------- the rift link ----------------

        // The gates are found once, and again if the world was rebuilt (a new run) and the old ones are gone.
        void EnsureGates()
        {
            if (_gates == null || _gates.Length == 0 || _gates[0] == null) FindGates();
        }

        void FindGates()
        {
            _gates = FindObjectsOfType<RiftGateView>();
            for (int n = 0; n < _gateByNode.Length; n++) { _gateByNode[n] = null; _gateViewByNode[n] = null; }
            foreach (var v in _gates)
            {
                if (v == null || v.nodeIndex < 0 || v.nodeIndex >= _gateByNode.Length) continue;
                _gateByNode[v.nodeIndex] = v.transform;
                _gateViewByNode[v.nodeIndex] = v;
            }
        }

        Vector3 GateMouth(int node) =>
            _gateByNode[node] != null ? _gateByNode[node].position + Vector3.up * RiftLinkView.MouthHeight : WorldMap.LaneWorld(Battlefield.Nodes[node].lane, Battlefield.Nodes[node].s);
        Vector3 GateFoot(int node) => _gateByNode[node] != null ? _gateByNode[node].position : GateMouth(node);
        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }

        // The link opens: a ring on the ground under each of its two gates. The gate for the screenshot runner lets
        // -bsFxCam film the ribbon growing.
        void OnRiftActivated()
        {
            EnsureGates();
            int e = _state.ActiveEntry, x = _state.ActiveExit;
            if (e < 0 || x < 0 || e >= _gateByNode.Length || x >= _gateByNode.Length) return;
            _fx.Burst(GateFoot(e), 2.4f, BattleFx.Teal, 0.5f);
            _fx.Burst(GateFoot(x), 2.4f, BattleFx.Teal, 0.5f);
            OpenFxGate("fxlink", GateMouth(e), GateMouth(x), ShotRunner.FxShot.Link);
            _linkMouthA = GateMouth(e); _linkMouthB = GateMouth(x);
            _linkCarried = 0;                     // what this link lets out is counted from its opening (DrawRiftLabels)
            SndAt("rift_open", _linkMouthA);
        }
        Vector3 _linkMouthA, _linkMouthB;       // where the link that is open (or was) has its two mouths: its sounds come from there

        // A unit crossed the entry while the link was open. The rules have it on the exit lane from this step on.
        // With the ribbon, the view hides it here, sends a comet along the ribbon and shows it again at the exit when
        // the comet arrives (SyncEnemies); without the ribbon (-bsLink 0) it is at the exit at once, as before. Either
        // way it steps out of the opening with motes and a ring on the ground.
        void OnRiftRedirected(string payload)
        {
            // The first three redirects log how long each step took in microseconds. FirstUse found the moment (108.9 s
            // of every battle, the first redirect); this says which step carries it.
            bool timed = FirstUse.On && _redirectsTimed < 3;
            var sw = timed ? System.Diagnostics.Stopwatch.StartNew() : null;
            long a = 0, b = 0, c = 0, d = 0, e = 0;
            // The same five steps are noted in memory whenever a slow frame's handler is looked for without the
            // trace lines (-bsPerf: the frame phases), and written to perf_link.txt if the handler took over 3 ms.
            bool note = _noteSlow;
            long n0 = note ? Now() : 0, n1 = 0, n2 = 0, n3 = 0, n4 = 0;
            int enemyId = Parse(payload, "enemy=");
            if (enemyId < 0) return;
            int exit = _state.ActiveExit;
            EnsureGates();
            Vector3 entryMouth = GateMouth(_state.ActiveEntry), exitMouth = exit >= 0 && exit < _gateByNode.Length ? GateMouth(exit) : entryMouth;
            // Where the rules have put the unit on the exit lane, and which way that lane runs there. A unit that is
            // killed on arrival is no longer in the rules; it is still brought out from there (SyncCarriedDead).
            var exitNode = exit >= 0 && exit < Battlefield.Nodes.Length ? Battlefield.Nodes[exit] : null;
            Vector3 exitPos = exitNode != null ? WorldMap.LaneWorld(exitNode.lane, exitNode.s) : Vector3.zero;
            Vector3 exitDir = exitNode != null ? WorldMap.LaneWorld(exitNode.lane, exitNode.s + 0.2f) - exitPos : Vector3.forward;
            exitDir.y = 0f;
            float exitTravel = exitNode != null ? exitNode.s * WorldMap.S : 0f;
            if (timed) a = sw.ElapsedTicks;
            if (note) n1 = Now();
            OpenFxGate("fxredir", entryMouth, exitMouth, ShotRunner.FxShot.Link);
            var entryNode = _state.ActiveEntry >= 0 && _state.ActiveEntry < Battlefield.Nodes.Length ? Battlefield.Nodes[_state.ActiveEntry] : null;
            Vector3 entryDir = entryNode != null ? WorldMap.LaneWorld(entryNode.lane, entryNode.s + 0.2f) - WorldMap.LaneWorld(entryNode.lane, entryNode.s) : Vector3.forward;
            entryDir.y = 0f;
            OpenFxGate("fxswallow", entryMouth, entryMouth + entryDir.normalized, ShotRunner.FxShot.Swallow);   // the runner films it being drawn in
            if (timed) b = sw.ElapsedTicks;
            if (note) n2 = Now();
            SndAt("rift_carry", entryMouth);
            if (timed) c = sw.ElapsedTicks;
            if (note) n3 = Now();
            if (_link != null && _link.CanDraw && _rigs.TryGetValue(enemyId, out var rig))
            {
                _particles.RiftSwallow(rig.HitPoint, entryMouth);
                MouthRing(_state.ActiveEntry, true);
                if (timed) d = sw.ElapsedTicks;
                if (note) n4 = Now();
                // Out of sight as long as the comet takes: the comet is drawn on Time.time (the scaled clock) and
                // lasts cometS = TransitS on it. Until Q118 this was TransitS / Time.timeScale on that same clock, which is
                // right only at speed 1: at a quarter speed the unit stayed hidden for 3.5 real seconds and nothing could be
                // seen stepping out of the exit (Evidence/Q118_slowa); at 8x it stayed hidden long after the comet had gone.
                // Never less than about two frames of real time. The comet's own time is asked of the ribbon, so that
                // -bsRibbon1 (0.22 s) and a cometS tried with -bsLink keep the unit hidden exactly as long as it runs.
                float real = Mathf.Max(0.04f * Time.timeScale, _link != null ? _link.CometS : TransitS), nowT = Time.time;
                // Drawn in piece by piece (Q141): the unit takes SwallowS to go into the opening, and the comet that stands
                // for its ride leaves when it is in. Until Q140 the figure shrank whole in 0.45 of the comet's time and the
                // comet left at once; -bsCarry1 draws that again.
                bool pieces = !ShotRunner.Has("-bsCarry1");
                float suck = pieces ? SwallowS * (real / TransitS) : real * 0.45f;
                _link.Redirect(suck);
                _transit[enemyId] = new Transit
                {
                    began = nowT, swallowEnd = nowT + suck, until = pieces ? nowT + suck + real : nowT + real, exitNode = exit, mouth = entryMouth,
                    from = rig.Position, fromDir = rig.go != null ? Flat(rig.go.transform.forward) : Vector3.forward,
                    exitPos = exitPos, exitDir = exitDir, exitTravel = exitTravel,
                };
                if (_transitLog < 2)
                {
                    _transitLog++;
                    Debug.Log("[CARRY] t=" + nowT.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " enemy=" + enemyId + " entry=" + _state.ActiveEntry + " exit=" + exit +
                              " swallowS=" + suck.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " cometS=" + real.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                              " pieces=" + (pieces && rig.HasPieces) + " from=" + V3(rig.Position) + " mouth=" + V3(entryMouth));
                }
            }
            else _transit[enemyId] = new Transit { began = Time.time, swallowEnd = Time.time, until = Time.time, exitNode = exit, exitPos = exitPos, exitDir = exitDir, exitTravel = exitTravel };   // no comet: due at once
            if (note)
            {
                long n5 = Now();
                if (n5 - n0 > SlowTicks && _redirectStalls.Count < 40)
                    _redirectStalls.Add("frame=" + Time.frameCount + " t=" + Time.time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) +
                                        " parse+mouths=" + UsF(n1 - n0) + " fxgate=" + UsF(n2 - n1) + " sound=" + UsF(n3 - n2) + " swallow=" + UsF(n4 - n3) +
                                        " link+transit=" + UsF(n5 - n4) + " us");
            }
            if (timed)
            {
                e = sw.ElapsedTicks;
                Debug.Log("[REDIRECT] step microseconds: parse+mouths=" + Us(sw, 0, a) + " fxgate=" + Us(sw, a, b) + " sound=" + Us(sw, b, c) +
                          " swallow=" + Us(sw, c, d) + " link+transit=" + Us(sw, d, e) + " battleTime=" + _state.Time.ToString("0.00"));
                _redirectsTimed++;
                _traceFrames = 3;         // this frame and the two after it: each part of the frame is written to the log
                if (_link != null) _link.TraceBuilds(3);
            }
        }

        int _redirectsTimed;
        static long Us(System.Diagnostics.Stopwatch sw, long from, long to) => (to - from) * 1000000L / System.Diagnostics.Stopwatch.Frequency;

        // A ring of light round a gate's opening (Q148, 2026-11-28). At the entry it falls inwards while the unit is
        // drawn in; at the exit it grows outwards while the unit comes out. From the battle camera the parts of a unit
        // are too small to be told apart (a unit is about twenty pixels tall), and what could be seen of a transit was
        // a unit vanishing and a faint puff: a ring as wide as the mouth is something the eye can follow, and it says
        // which of the two gates takes and which gives. It stands where the throat's ring is (0.17 m in front of the
        // gate's middle plane), so it is never behind the gate's wall. -bsRiftRings0 leaves it out.
        void MouthRing(int node, bool inward)
        {
            if (ShotRunner.Has("-bsRiftRings0") || node < 0 || node >= _gateByNode.Length || _gateByNode[node] == null) return;
            Transform g = _gateByNode[node];
            _fx.MouthRing(GateMouth(node) + g.forward * 0.17f, g.forward, 1.25f, BattleFx.Teal, inward, inward ? SwallowS : EnemyRig.ReformLen);
        }

        void RiftArrival(EnemyRig v, int exitNode)
        {
            _carriedOut++;
            Vector3 mouth = exitNode >= 0 && exitNode < _gateByNode.Length ? GateMouth(exitNode) : v.Position + Vector3.up * RiftLinkView.MouthHeight;
            Vector3 foot = v.Position;
            _fx.Burst(foot, 1.5f, BattleFx.Teal, 0.45f);
            MouthRing(exitNode, false);
            _linkCarried++; _lastArriveAt = Time.time; _lastExit = exitNode;
            bool reverse = Battlefield.IsExit(_state.ActiveEntry);
            SndAt("rift_arrive", mouth, reverse ? .72f : 1f);
            if (Boot.LaunchContext.HasSpatialInput && _state.LinkActive)
                Toast(LinkAction(_state.ActiveEntry, exitNode) + " · 已转移 " + _linkCarried + (reverse ? " · 争取时间" : Battlefield.IsExit(exitNode) ? " · 出口定身" : " · 集中火力"));   // the carry's sound was at the entry; this is the way out (Q151)
            _particles.RiftArrive(mouth, v.HitPoint);
            // The runner films a unit coming out of the opening from here (FxShot.Reform stands in front of the exit).
            if (exitNode >= 0 && exitNode < Battlefield.Nodes.Length)
            {
                var n = Battlefield.Nodes[exitNode];
                Vector3 dir = WorldMap.LaneWorld(n.lane, n.s + 0.2f) - WorldMap.LaneWorld(n.lane, n.s);
                dir.y = 0f;
                OpenFxGate("fxreform", mouth, mouth + dir.normalized, ShotRunner.FxShot.Reform);
            }
        }

        // The ribbon of an open link. A pair that is only being picked is shown by the interface (DrawLinkPreview).
        // Reads rule state and writes appearance, nothing else.
        void UpdateRiftLink(float dt)
        {
            var s = _state;
            // A link that has just ended; and the bed of shimmer while one is open (BattleSound.Link). A link that
            // let three or more through says so when it closes (2026-11-30): that is the rift doing its work.
            if (_linkWasActive && !s.LinkActive)
            {
                SndAt("rift_close", _linkMouthA);
                if (_linkCarried >= 3) Toast("裂隙送走了 " + _linkCarried + " 个敌人", HudSkin.Good);
            }
            if (_linkWasActive != s.LinkActive && _sound != null) _sound.Link(s.LinkActive);
            _linkWasActive = s.LinkActive;
            int entry = -1, exit = -1;
            float remaining = 0f;
            if (s.LinkActive)
            {
                entry = s.ActiveEntry;
                exit = s.ActiveExit;
                remaining = s.LinkActiveUntil - s.Time;
            }
            if (_link != null) _link.Show(entry, exit, remaining, _gateByNode);
            EmitGateMotes(dt);
        }

        // Motes at each gate by its state. A few drift into every idle opening; a picked gate draws more, in amber;
        // the entry of an open link draws a stream in along its lane and the exit lets one out. Cooling: none.
        void EmitGateMotes(float dt)
        {
            var s = _state;
            for (int n = 0; n < _gateViewByNode.Length; n++)
            {
                var v = _gateViewByNode[n];
                if (v == null) continue;
                float rate;
                switch (v.State)
                {
                    case RiftGateView.Look.Open:    rate = Boot.LaunchContext.HasSpatialInput ? 15f : 26f; break;
                    case RiftGateView.Look.Preview: rate = 9f;  break;
                    case RiftGateView.Look.Cooling: rate = 0f;  break;
                    default:                        rate = 1.1f; break;
                }
                float debt = _gateMoteDebt[n] + rate * dt;
                if (debt < 1f) { _gateMoteDebt[n] = debt; continue; }
                if (debt > 8f) debt = 8f;   // after a pause or a hitch: no burst
                Vector3 mouth = GateMouth(n), lane = _gateByNode[n] != null ? Flat(_gateByNode[n].forward) : Vector3.forward;
                if (s.LinkActive && n == s.ActiveExit)
                {
                    while (debt >= 1f) { debt -= 1f; _particles.RiftFlowOut(mouth, lane); }
                }
                else
                {
                    bool open = v.State == RiftGateView.Look.Open, preview = v.State == RiftGateView.Look.Preview;
                    Color c = preview ? WeaponFx.RiftAmber : WeaponFx.Rift;
                    while (debt >= 1f)
                    {
                        debt -= 1f;
                        _particles.RiftDrawIn(mouth, lane, open ? 1.9f : 1.3f, open ? 0.42f : preview ? 0.6f : 1.0f, c,
                            open ? 0.17f : 0.09f, open ? 0.9f : preview ? 0.7f : 0.35f);
                    }
                }
                _gateMoteDebt[n] = debt;
            }
        }

        // A unit is gone from the rules. A guard's kill falls over; one that reached the core shrinks into it.
        // The rules settle the kill on the fire tick, so while the shot that killed it is still flying the fall is
        // held back: the enemy drops when the bolt lands (UpdateShots releases it), or after HeldDeathS at the latest.
        float _victoryAt = -100f;         // Time.time the rules said the run was won
        int _clearedWave = -1;            // the wave whose clearing has been read by the interface (ProcessEvents); the scripted player waits for it

        void MarkDeath(string payload, bool byGuard)
        {
            int enemyId = Parse(payload, "enemy=");
            if (enemyId < 0 || !_rigs.TryGetValue(enemyId, out var rig)) return;
            if (byGuard) GuardKill(enemyId, rig);
            else rig.BeginDeath(false, Time.time);
        }

        // Starts a guard's kill once, and only when no shot is still flying at that enemy.
        // A unit inside a link is not dropped where the view still has it, at the entry: the kill is held until it
        // has come out at the exit and the shot kept for it (OnGuardHit) has been fired (2026-11-28).
        void GuardKill(int enemyId, EnemyRig rig)
        {
            if (rig.Killed || _heldDeath.ContainsKey(enemyId)) return;
            if (_transit.ContainsKey(enemyId)) { _heldDeath[enemyId] = Time.time; _heldEver++; return; }
            if (ShotAimingAt(enemyId, rig)) { _heldDeath[enemyId] = Time.time; _heldEver++; return; }
            BeginGuardKill(rig);
        }

        void BeginGuardKill(EnemyRig rig)
        {
            FirstUse.Mark("kill:" + rig.look.id);
            rig.BeginDeath(true, Time.time);
            _fx.Burst(rig.Position, 1.2f, new Color(1f, 0.9f, 0.6f), 0.35f);
            SndAt("enemy_down", rig.Position, DownPitch(rig));     // when the unit starts to fall: after the shot that killed it has landed
            if (rig.look.boss) BossStruckDown(rig);                 // its fall is an occasion of its own (BattleController.Boss)
        }

        // One falling mechanism from another by its sound: a small runner higher, a heavy armoured unit lower.
        static float DownPitch(EnemyRig rig)
        {
            string id = rig != null && rig.look != null ? rig.look.id : null;
            return id == "runner" ? 1.15f : id == "armored" ? 0.85f : 1f;
        }

        // True while a shot is flying at this enemy, or while an area shot is about to land on it.
        bool ShotAimingAt(int enemyId, EnemyRig rig)
        {
            foreach (var s in _shots)
            {
                if (s.target == enemyId) return true;
                // Hit by the same shot (its extra hits, OnGuardHit): it falls with it too. The list is made only when a
                // shot has extras (until Q174 this line threw on every shot that had none: 2,217 exceptions in the log of
                // Evidence/Q173_ui_upga, the first of them at the first kill of the first wave).
                if (s.also != null) foreach (var hit in s.also) if (hit.enemy == enemyId) return true;
                if (s.splash && rig != null && Vector3.Distance(s.last, rig.HitPoint) <= s.splashR + 0.8f) return true;
            }
            return false;
        }

        // True while a hit on this enemy is kept until it has come out of a link (OnGuardHit, FireLateHits), or until
        // the shot that hit it has landed and its turn has come (LandAlso, 2026-11-29).
        bool WaitingHit(int enemyId)
        {
            for (int i = 0; i < _lateHits.Count; i++) if (_lateHits[i].enemy == enemyId) return true;
            return _answerWait.TryGetValue(enemyId, out float until) && Time.time < until;
        }

        // A held kill goes ahead once nothing is flying at the enemy any more, or after HeldDeathS.
        // Not yet while the unit is inside a link, or the shot kept for it has not been fired (OnGuardHit): a unit
        // killed on arrival falls at the exit, when its shot lands there (UpdateShots) or when nobody's shot does
        // (SyncCarriedDead).
        void ReleaseHeldDeaths()
        {
            if (_heldDeath.Count == 0) return;
            float now = Time.time;
            int release = -1;
            foreach (var kv in _heldDeath)
            {
                _rigs.TryGetValue(kv.Key, out var rig);
                if (_transit.ContainsKey(kv.Key) || WaitingHit(kv.Key)) continue;
                if (now - kv.Value >= HeldDeathS || !ShotAimingAt(kv.Key, rig)) { release = kv.Key; break; }
            }
            if (release < 0) return;
            _heldDeath.Remove(release);
            _heldByTimeout++;
            if (_rigs.TryGetValue(release, out var held) && !held.Killed) BeginGuardKill(held);
        }

        // The counters of the weapon fire, written to the log when a run ends. A kill held for its shot and
        // released when that shot landed is the intended case; one released at the end of the run was still
        // waiting when the run ended; one released without a shot had none left (restart) or waited too long.
        public string FxReport() => "heldKills=" + _heldEver + " fellWithTheirShot=" + _heldOnLanding + " fellAtRunEnd=" + _heldAtEnd + " releasedWithoutShot=" + _heldByTimeout +
                                   " carriedOut=" + _carriedOut + " particlesMax=" + _particlesMax + " particleShader=" + (ShotRunner.ParticleShader ?? "none") +
                                   (_light != null ? " lightMax=" + _lightMax + " lightShader=" + _light.ShaderName : "") +
                                   " " + _fx.MeshReport + " shotsMade=" + _shotsMade + " shotsReused=" + _shotsReused +
                                   " shotsLanded=" + _landed + " withLandingEffect=" + _landFx + " heldKillsFellWithShot=" + _heldOnLanding;

        /// <summary>
        /// Opens a named gate for a moment, so the screenshot runner starts filming at the next frame, and
        /// publishes where the shot was fired from and where it is going, so that the runner's evidence camera
        /// (-bsFxCam) can be set on the shot's path.
        /// </summary>
        void OpenFxGate(string gate, Vector3 from, Vector3 to, ShotRunner.FxShot kind = ShotRunner.FxShot.Weapon)
        {
            _fxGate[gate] = Time.time + 2f;
            ShotRunner.FxFrame(gate, kind, from, to);
        }

        void UpdatePending()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (Time.time < _pending[i].at) continue;
                var run = _pending[i].run;
                bool gone = _pending[i].gone != null && _pending[i].gone();
                _pending.RemoveAt(i);
                if (!gone) run();
            }
        }

        // Pulls the integer that follows `key` in a rules payload. Returns -1 when absent.
        static int Parse(string s, string key)
        {
            int i = s.IndexOf(key, System.StringComparison.Ordinal);
            if (i < 0) return -1;
            i += key.Length;
            int j = i;
            while (j < s.Length && (char.IsDigit(s[j]) || (j == i && s[j] == '-'))) j++;
            return int.TryParse(s.Substring(i, j - i), out var v) ? v : -1;
        }

        // The number that follows `key` in a rules payload, with its decimals ("dmg=26.4"). -1 when absent.
        static float ParseF(string s, string key)
        {
            int i = s.IndexOf(key, System.StringComparison.Ordinal);
            if (i < 0) return -1f;
            i += key.Length;
            int j = i;
            while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.' || s[j] == '-' || s[j] == '+')) j++;
            return float.TryParse(s.Substring(i, j - i), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : -1f;
        }

        // Pulls the word that follows `key` in a rules payload ("guard=bolt slot=2" -> "bolt"). Null when absent.
        static string Word(string s, string key)
        {
            int i = s.IndexOf(key, System.StringComparison.Ordinal);
            if (i < 0) return null;
            i += key.Length;
            int j = i;
            while (j < s.Length && !char.IsWhiteSpace(s[j])) j++;
            return s.Substring(i, j - i);
        }

        // ---------------- enemies ----------------

        void SyncEnemies()
        {
            var alive = new HashSet<int>();
            float now = Time.time, dt = Time.deltaTime;
            foreach (var e in _state.Enemies)
            {
                alive.Add(e.id);
                bool born = false;
                if (!_rigs.TryGetValue(e.id, out var v))
                {
                    v = EnemyRig.Spawn(e.id, _state.Config.enemies[e.type].id, _root, _standIn, _enemyScale);
                    v.lane = e.lane;
                    _rigs[e.id] = v;
                    born = e.id == _state.BossEnemyId;      // 断界将: shown ahead of the gate's frame, with a burst (after it is placed)
                }

                var def = _state.Config.enemies[e.type];
                v.hpFrac = def.hp > 0f ? Mathf.Clamp01(e.hp / def.hp) : 0f;

                Vector3 p = WorldMap.LaneWorld(e.lane, e.traveled);
                Vector3 ahead = WorldMap.LaneWorld(e.lane, e.traveled + 0.2f);
                Vector3 dir = ahead - p;
                dir.y = 0f;
                if (v.lane != e.lane)
                {
                    // A rift link carried the unit: the rules moved it in one step. The gait restarts on the new lane.
                    v.lane = e.lane;
                    v.ResetTravel();
                }
                v.slowed = e.slowFactor < 1f && _state.Time < e.slowUntil;
                v.windup = e.charging ? Mathf.Clamp01(1f - (e.chargeUntil - _state.Time) / v.windupTotal) : 0f;
                // The rules measure the lane in their own units; the gait counts metres. It also takes the rules'
                // speed directly (slowed or not): frame deltas of the lane distance would make the gait stutter.
                float eff = def.speed * (_state.Time < e.slowUntil ? e.slowFactor : 1f);
                if (e.id == _state.BossEnemyId)
                {
                    // 断界将: the wind-up of the blow it is about to deal, and its pace as the rules have it now (still
                    // while it breaks through a gate or stands at the forecourt, so that its feet stand in their stance).
                    v.windup = BossWindup;
                    v.phase = _bossPhase - 1;
                    if (_state.BossBreakTelegraph || _state.BossAtCore) eff = 0f;
                    else if (_state.BossPhase3) eff *= 1.5f;
                    // At the forecourt it stands at the core's side (EnemyRig.sideStep): off to the right of the screen
                    // for the middle and the right lane, off to the left for the left one.
                    v.sideStepOn = _state.BossAtCore;
                    var flat = new Vector3(dir.x, 0f, dir.z).normalized;
                    v.sideStep = (e.lane == 0 ? Vector3.Cross(Vector3.up, flat) : Vector3.Cross(flat, Vector3.up)) * BossSideM * _enemyScale;
                }
                v.March(e.traveled * WorldMap.S, !e.charging && eff > 0.0001f, dt, eff * WorldMap.S);
                if (e.id == _state.BossEnemyId && v.StepLanded()) BossStep(v);      // a foot of 断界将 comes down (BattleController.Boss.cs)
                // Through a link (2026-11-28). The rules have the unit on the exit lane from the step it crossed on.
                // 吸入: for a moment it is still drawn where it stood, pulled into the entry's opening (EnemyRig.Place);
                // then it is out of sight until its comet reaches the exit; 重组: it steps out of the exit's opening.
                bool carried = _transit.TryGetValue(e.id, out var ride);
                bool swallowing = carried && now < ride.swallowEnd;
                if (swallowing)
                {
                    v.swallow = Mathf.Clamp01((now - ride.began) / Mathf.Max(0.02f, ride.swallowEnd - ride.began));
                    v.swallowMouth = ride.mouth;
                    v.Place(ride.from, ride.fromDir, now, dt);
                    v.swallow = 0f;
                    if (now >= _suckMoteAt)                 // while it is being drawn in: a few motes leave it for the opening
                    {
                        _suckMoteAt = now + 0.03f;
                        _particles.RiftDraw(v.HitPoint, ride.mouth);
                    }
                }
                else v.Place(p, dir, now, dt);
                if (born) OnBossEntered(v);

                bool inLink = carried && now >= ride.swallowEnd && now < ride.until;
                v.SetVisible(!inLink);
                // The arrival runs once, when the unit is due: not while it is still being drawn into the entry.
                // (Until Q119 the condition was `carried && !inLink`, which also held during the swallow: the transit
                // was dropped on the frame of the redirect and the reform began while the unit was still at the entry.)
                if (carried && !inLink && !swallowing)
                {
                    _transit.Remove(e.id);
                    if (ride.until > ride.began)
                    {
                        // With the ribbon: out of the opening. This frame it was placed whole where the rules have it: that
                        // is one frame too soon (Q141's close-ups showed it whole at the exit for a frame), so it is not
                        // drawn this frame; the reform begins with the next.
                        v.ReformOut(ride.exitNode >= 0 && ride.exitNode < _gateByNode.Length ? GateMouth(ride.exitNode) : v.Position + Vector3.up * RiftLinkView.MouthHeight,
                                    ReformAheadM * v.scale);
                        v.SetVisible(false);
                    }
                    RiftArrival(v, ride.exitNode);
                }
            }

            // Gone from the rules without an EnemyKilled or CoreHit event: it fell to a guard. A kill whose shot is
            // still in the air is held back (see MarkDeath), so it must not be started here either. One that is
            // still inside a link is left to SyncCarriedDead: it is brought out first, and falls at the exit.
            foreach (var kv in _rigs)
                if (!alive.Contains(kv.Key) && !_transit.ContainsKey(kv.Key)) GuardKill(kv.Key, kv.Value);
            SyncCarriedDead(alive, now, dt);
        }

        // A unit the rules dropped while it was inside a link: killed on arrival. A guard with the exit in its reach
        // settles that in the step of the redirect, before the comet has left the entry (the piercer on slot 1 and
        // the left inner gate: the first unit of every run of the scripted player). The unit is not among the
        // enemies any more, so nothing places it; it still goes through the link as a living one does (drawn into
        // the entry, out of sight, out of the exit's opening) and stands in front of the exit until the shot kept
        // for it lands there (FireLateHits, UpdateShots) and it falls where it came out. Until Q120 such a unit
        // fell at the entry, the frame it was redirected, and nothing came out of the exit (Evidence/Q120_burstn).
        void SyncCarriedDead(HashSet<int> alive, float now, float dt)
        {
            if (_transit.Count == 0) return;
            // The ids are copied first: the loop writes back a transit (its landing), and in the Player's runtime that
            // ends an enumeration of the dictionary (build Q121 threw InvalidOperationException at every arrival).
            _transitIds.Clear();
            foreach (var kv in _transit) _transitIds.Add(kv.Key);
            List<int> done = null;
            for (int n = 0; n < _transitIds.Count; n++)
            {
                int id = _transitIds[n];
                if (alive.Contains(id) || !_transit.TryGetValue(id, out var ride)) continue;
                if (!_rigs.TryGetValue(id, out var v)) { (done ?? (done = new List<int>())).Add(id); continue; }
                bool swallowing = now < ride.swallowEnd;
                v.March(ride.exitTravel, false, dt, 0f);
                if (swallowing)
                {
                    v.swallow = Mathf.Clamp01((now - ride.began) / Mathf.Max(0.02f, ride.swallowEnd - ride.began));
                    v.swallowMouth = ride.mouth;
                    v.Place(ride.from, ride.fromDir, now, dt);
                    v.swallow = 0f;
                }
                else v.Place(ride.exitPos, ride.exitDir, now, dt);
                bool inLink = !swallowing && now < ride.until;
                v.SetVisible(!inLink);
                if (inLink || swallowing) continue;
                if (!ride.landed)
                {
                    ride.landed = true; ride.landedAt = now;
                    _transit[id] = ride;
                    if (ride.until > ride.began)      // with the ribbon: out of the opening; without it, where it stands
                    {
                        v.ReformOut(ride.exitNode >= 0 && ride.exitNode < _gateByNode.Length ? GateMouth(ride.exitNode) : v.Position + Vector3.up * RiftLinkView.MouthHeight,
                                    ReformAheadM * v.scale);
                        v.SetVisible(false);           // not whole for a frame before the reform begins (as in SyncEnemies)
                    }
                    RiftArrival(v, ride.exitNode);
                }
                // Over once its fall has begun. The shot kept for it is fired when it is well out of the opening and
                // lands up to 0.28 s later: the fall comes with it (DeadArrivalWaitS at the latest). The shot that
                // killed it was fired before it entered and landed at the entry: nothing is waiting, and it falls as
                // soon as it has come out.
                bool waiting = WaitingHit(id) || (ShotAimingAt(id, v) && now - ride.landedAt < DeadArrivalWaitS);
                if (v.DeathStarted || (!waiting && now - ride.landedAt >= EnemyRig.ReformLen + 0.05f)) (done ?? (done = new List<int>())).Add(id);
            }
            if (done == null) return;
            foreach (var id in done)
            {
                _transit.Remove(id);
                if (_rigs.TryGetValue(id, out var v) && !v.DeathStarted) { _heldDeath.Remove(id); BeginGuardKill(v); }
            }
        }

        void UpdateDeaths()
        {
            List<int> done = null;
            foreach (var kv in _rigs)
            {
                var dying = kv.Value;
                // The body comes down on the stone (2026-11-30): one puff of dust where it lands. For 断界将 a ring
                // under it too, and a kick of the camera (OnBodyLanded).
                if (dying.Killed && !_bodyDown.Contains(kv.Key) && dying.look != null && dying.DeathAge >= dying.look.landAt)
                {
                    _bodyDown.Add(kv.Key);
                    OnBodyLanded(dying);
                }
                if (!dying.StepDeath(Time.time, Time.deltaTime)) continue;
                if (done == null) done = new List<int>();
                done.Add(kv.Key);
            }
            if (done == null) return;
            foreach (var id in done)
            {
                if (_rigs[id].go != null) Destroy(_rigs[id].go);
                _rigs.Remove(id);
                _bodyDown.Remove(id);
            }
        }

        readonly HashSet<int> _bodyDown = new HashSet<int>();   // units whose fall has reached the ground (the dust is given once; _landed counts shots)

        // A body reaching the stone: dust thrown out and up from under it; for 断界将 a ring and a kick of the camera too.
        void OnBodyLanded(EnemyRig v)
        {
            if (v.go == null || _particles == null) return;
            FirstUse.Mark("land:" + v.look.id);
            bool boss = v.look.boss;
            float k = v.scale;
            Vector3 foot = v.Position;
            int n = boss ? 26 : 6;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = Flat(WeaponFx.Scatter(Vector3.up, 1f));
                _particles.Emit(foot + a * 0.4f * k + Vector3.up * 0.2f, a * WeaponFx.Range(1.5f, 3.5f) * k + Vector3.up * WeaponFx.Range(0.4f, 1.2f),
                    WeaponFx.Dust, WeaponFx.Range(0.6f, 1.1f) * k, WeaponFx.Range(0.5f, 0.9f), 0f, 2.5f, 0f, WeaponFx.Range(1.4f, 2.2f) * k);
            }
            if (boss)
            {
                _fx.Burst(foot, 4.6f, new Color(0.90f, 0.86f, 0.72f), 0.6f, 10f);
                if (_camRig != null) _camRig.Kick(20f, 0.45f);       // twenty reference pixels across, back in 0.45 s
            }
        }

        // ---------------- towers ----------------

        Vector3 TowerPos(int slot) =>
            WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot) + 0.12f);

        // A guard arrives on its pad (2026-11-30). Until now the model was simply there the frame after the drop, and
        // nothing on the field said so but the sound. Now it comes up with a spring (GuardArriveS: a little past its
        // size, and settled), a gold ring with a dark edge runs out from its foot, stone dust and chips jump, and a
        // point of light flashes at its base. Look only: the rules have placed the guard already. -bsWeapons0: none.
        const float GuardArriveS = 0.45f;
        const float GuardDeathS = 0.90f;
        const float TowerScale = 1.08f;
        void GuardArrives(int s)
        {
            _towerBornAt[s] = WeaponsOld ? 0f : Time.time;
            if (WeaponsOld) return;
            EnsureWeapons();
            Vector3 foot = TowerPos(s);
            _fx.Burst(foot, 1.9f, new Color(GoldLine.r, GoldLine.g, GoldLine.b, 0.95f), 0.45f, 7f);
            _fx.Burst(foot, 1.9f * 1.12f, new Color(0.30f, 0.24f, 0.16f, 0.55f), 0.45f, 12f);
            Flash(foot + Vector3.up * 0.5f, GoldBody, 1.2f, 0.16f, 0.5f);
            for (int i = 0; i < 14; i++)
            {
                Vector3 side = WeaponFx.Scatter(Vector3.up, 1.4f);
                side.y = Mathf.Abs(side.y);
                Vector3 at = foot + new Vector3(side.x, 0.15f, side.z).normalized * WeaponFx.Range(0.3f, 0.8f);
                bool chip = i % 3 == 0;
                _particles.Emit(at, side * WeaponFx.Range(1.5f, 3.5f) + Vector3.up * WeaponFx.Range(0.5f, 2f), chip ? WeaponFx.Chip : WeaponFx.Dust,
                    chip ? 0.14f : WeaponFx.Range(0.35f, 0.6f), WeaponFx.Range(0.4f, 0.8f), chip ? 9f : -0.2f, 2f, 0f, chip ? 0.04f : 1.0f);
            }
        }

        void SyncTowers()
        {
            for (int s = 0; s < _state.Guards.Length; s++)
            {
                var g = _state.Guards[s];
                bool want = g != null && g.alive;
                if (want && g != null && Time.time < _guardKeptUntil[s] && _towers.TryGetValue(s, out var stale))
                {
                    // Another guard was built on the slot while the old one stood waiting for the spear that felled it: the old
                    // model goes now and the new one is made below.
                    if (stale != null) Destroy(stale);
                    _towers.Remove(s);
                    _views[s] = null;
                    _guardKeptUntil[s] = 0f;
                    DropStuckAt(s);
                }
                // The rules drop a fallen guard from their table (GuardFell: Guards[slot] = null): a guard felled by a spear still
                // in the air stands on its own until the spear arrives. (Q137 asked for the guard itself here, found nothing, and
                // took the model at once: Evidence/Q137_losta.)
                if (!want && Time.time < _guardKeptUntil[s] && _towers.ContainsKey(s)) want = true;
                if (want && !_towers.ContainsKey(s))
                {
                    // The model follows the guard type's id, not its index in the table.
                    string kind = _state.Config.guards[g.type].id;
                    int model = kind == "piercer" ? 1 : kind == "frost" ? 2 : 0;
                    var prefab = _towerPrefabs[model] ?? _towerPrefabs[0];
                    if (prefab != null)
                    {
                        var t = Instantiate(prefab, TowerPos(s), Quaternion.identity, _root);
                        FirstUse.Mark("tower:" + kind);
                        t.name = "Tower_" + s;
                        _towers[s] = t;
                        t.transform.localScale = Vector3.one * TowerScale;
                        _towerDeathAt[s] = 0f;
                        _views[s] = t.AddComponent<TowerView>();
                        TowerView.Characterise(_views[s], kind);
                        FindTowerGlow(s, t.transform);   // its crystal, for the light of the wind-up (BattleController.Weapons.cs)
                        GuardArrives(s);                 // it comes up with a spring, dust and a ring (2026-11-30)
                        // Where the guard's life bar sits: just above the model, whatever its height.
                        var b = new Bounds(t.transform.position, Vector3.zero);
                        foreach (var r in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                        _towerTop[s] = Mathf.Max(1.5f, b.max.y - t.transform.position.y + 0.35f);
                    }
                }
                if (!want && _towers.TryGetValue(s, out var old))
                {
                    if (_towerDeathAt[s] <= 0f) _towerDeathAt[s] = Time.time;
                    float dying = Time.time - _towerDeathAt[s];
                    if (old != null && dying < GuardDeathS)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dying / GuardDeathS));
                        old.transform.localScale = Vector3.one * TowerScale * Mathf.Lerp(1f, 0.16f, k);
                        old.transform.position = TowerPos(s) + Vector3.up * (0.18f * k);
                        old.transform.rotation = Quaternion.Euler(-18f * k, 22f * k, -10f * k);
                        continue;
                    }
                    if (old != null) Destroy(old);
                    _towers.Remove(s);
                    _views[s] = null;
                    _towerDeathAt[s] = 0f;
                    _guardKeptUntil[s] = 0f;
                    DropStuckAt(s);             // the spears in it go with it
                    continue;
                }
                if (!want || !_towers.TryGetValue(s, out var tower) || tower == null || g == null) continue;
                // The spring of its arrival (GuardArrives): the model is a little past its size and settles in 0.45 s.
                if (_towerBornAt[s] > 0f)
                {
                    float a = (Time.time - _towerBornAt[s]) / GuardArriveS;
                    if (a >= 1f) { tower.transform.localScale = Vector3.one * TowerScale; _towerBornAt[s] = 0f; }
                    else
                    {
                        float u = a - 1f;
                        float e = 1f + 2.70158f * u * u * u + 1.70158f * u * u;        // ease out, back: a little past 1 and settled
                        tower.transform.localScale = Vector3.one * TowerScale * Mathf.LerpUnclamped(0.55f, 1f, e);
                    }
                }

                Vector3 aim = tower.transform.position + Vector3.forward;
                if (g.targetEnemyId >= 0 && _rigs.TryGetValue(g.targetEnemyId, out var tv) && !tv.DeathStarted)
                    aim = tv.HitPoint;
                // The head turns to the target; the base stays where it was placed.
                if (_views[s] != null) _views[s].Aim(aim, Time.deltaTime);
                else
                {
                    Vector3 d = aim - tower.transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f)
                        tower.transform.rotation = Quaternion.RotateTowards(tower.transform.rotation,
                            Quaternion.LookRotation(d), 240f * Time.deltaTime);
                }
                // And it winds up for its next shot by the rules' clock (2026-11-29, BattleController.Weapons.cs).
                UpdateWindup(s, _views[s], g, _state.Config.guards[g.type].id);
            }
            UpdateCoreView();             // the core's own attack and its state of health (BattleController.Core.cs)
        }

        // ---------------- projectiles (cosmetic: the rules settled the result on the fire tick) ----------------

        // Each guard's shot flies the way the guard fights, so that the three can be told apart in motion
        // (2026-11-26; before, all three were a small shape on a straight line for 0.04-0.12 s):
        //   bolt    a lobbed heavy shot, 0.20-0.28 s, on an arc, leaving a dotted trail; where it lands, stone dust,
        //           jade sparks and a ring of its splash radius, so the area it covers can be read from the shot
        //   piercer a straight bolt, the fastest, leaving a short gold streak; a sharp flash and sparks thrown back
        //   frost   a slow pulse that floats up a little, dropping ice motes; cold mist and shards where it lands
        // The fire as it was to Q164 (2026-11-26): kept whole for the side-by-side (-bsWeapons0, BattleController.Weapons.cs).
        // It gives back nothing: the old fire has no damage numbers.
        Shot SpawnGuardShot_Q164(int slot, int enemyId, string guardId)
        {
            var rig = _rigs[enemyId];
            // From the tower's own muzzle, in the direction its head is pointing; the head kicks as it fires.
            var view = _views[slot];
            Vector3 from = view != null ? view.Muzzle : TowerPos(slot) + Vector3.up * 1.4f;
            if (view != null) view.Fire();
            Vector3 to = rig.HitPoint;
            float d = Vector3.Distance(from, to);
            Vector3 dir = (to - from).normalized;
            Shot shot;
            // The screenshot runner films from the moment of firing, with its camera set on the shot's path.
            OpenFxGate(guardId == "piercer" ? "fxpierce" : guardId == "frost" ? "fxfrost" : "fxbolt", from, to);
            // The effects go where the shot really lands (the target walks on while it is in the air), not at the
            // point it was aiming at when it was fired.
            if (guardId == "piercer")
            {
                SndAt("pierce_fire", from);
                shot = SpawnShot(_pierceMat, from, to, Mathf.Clamp(d / 90f, 0.04f, 0.09f), enemyId, null, 0.09f, 0.75f);
                shot.trail = WeaponFx.Pierce; shot.trailEvery = 0.012f; shot.trailSize = 0.22f; shot.trailLife = 0.12f;
                shot.onLand = () => { _particles.PierceImpact(shot.last, dir); SndAt("hit_metal", shot.last); };
                _particles.Muzzle(from, dir, WeaponFx.Pierce);
            }
            else if (guardId == "frost")
            {
                SndAt("frost_fire", from);
                Vector3 ground = rig.Position;                // the frost ring lies on the pavement, not at body height
                shot = SpawnShot(_frostMat, from, to, Mathf.Clamp(d / 40f, 0.16f, 0.26f), enemyId, null, 0.17f);
                shot.arc = 0.22f;                              // floats up, then settles on the target
                shot.trail = WeaponFx.Frost; shot.trailEvery = 0.03f; shot.trailSize = 0.16f; shot.trailLife = 0.35f;
                shot.onLand = () => { _particles.FrostImpact(shot.last); _fx.Burst(ground, 1.2f, WeaponFx.Frost, 0.4f, 5f); SndAt("hit_ice", shot.last); };
                _particles.Muzzle(from, dir, WeaponFx.Frost);
            }
            else
            {
                SndAt("bolt_fire", from);
                int type = _state.Guards[slot] != null ? _state.Guards[slot].type : 0;
                float splash = _state.Config.guards[type].aoeRadius * WorldMap.S;
                Vector3 ground = rig.Position;                // the ring lies on the pavement, not at body height
                shot = SpawnShot(_shotMat, from, to, Mathf.Clamp(d / 30f, 0.20f, 0.28f), enemyId, null, 0.22f);
                shot.arc = Mathf.Clamp(d * 0.12f, 0.5f, 1.8f);    // a lob: higher over a longer distance
                shot.trail = WeaponFx.Bolt; shot.trailEvery = 0.02f; shot.trailSize = 0.20f; shot.trailLife = 0.24f;
                shot.splash = true; shot.splashR = splash;
                // A bolt's splash radius is drawn where it lands, so the area it covers can be read from the shot.
                shot.onLand = () =>
                {
                    if (splash > 0f) _fx.Burst(ground, splash, BattleFx.Teal, 0.35f, 6f);
                    _particles.BoltImpact(shot.last);
                    SndAt("hit_stone", shot.last);
                };
                _particles.Muzzle(from, dir, WeaponFx.Bolt);
            }
            return null;
        }

        // A sphere of diameter `size`, or with `length` > 0 a capsule of that length pointing at `to`. The object
        // comes from a pool; it is switched off and put back in UpdateShots when the shot lands.
        Shot SpawnShot(Material mat, Vector3 from, Vector3 to, float dur, int target, System.Action onLand, float size, float length = 0f)
        {
            bool capsule = length > 0f;
            FirstUse.Mark("shot:" + mat.name + (capsule ? ":capsule" : ":sphere"));
            var pool = capsule ? _capsulePool : _spherePool;
            GameObject go = null;
            // A pooled object can have been destroyed with the scene; a destroyed one is skipped, not reused.
            while (pool.Count > 0 && go == null) { go = pool.Pop(); _shotsReused++; }
            if (go == null)
            {
                _shotsMade++;
                go = GameObject.CreatePrimitive(capsule ? PrimitiveType.Capsule : PrimitiveType.Sphere);
                go.name = "Shot";
                go.transform.SetParent(_root, false);
                Destroy(go.GetComponent<Collider>());
            }
            else go.SetActive(true);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.transform.position = from;
            go.transform.localScale = length > 0f ? new Vector3(size, length * 0.5f, size) : Vector3.one * size;
            if (length > 0f)
            {
                Vector3 d = to - from;
                if (d.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(90f, 0f, 0f);
            }
            var shot = new Shot { go = go, target = target, from = from, last = to, t0 = Time.time, dur = dur, onLand = onLand, nextTrail = Time.time, capsule = capsule };
            shot.prevPos = from;
            // A hot centre of the fire of 2026-11-29 (BattleController.Weapons.CoreOf), if this pooled object has one, is
            // off unless that fire switches it on for this shot.
            var core = go.transform.Find("Core");
            if (core != null) core.gameObject.SetActive(false);
            _shots.Add(shot);
            return shot;
        }

        void UpdateShots()
        {
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                var s = _shots[i];
                if (s.target >= 0 && _rigs.TryGetValue(s.target, out var v) && !v.DeathStarted) s.last = v.HitPoint;
                float k = Mathf.Clamp01((Time.time - s.t0) / s.dur);
                Vector3 pos = Vector3.Lerp(s.from, s.last, k);
                if (s.arc > 0f) pos += Vector3.up * (s.arc * 4f * k * (1f - k));
                Vector3 dir = Vector3.zero;
                if (s.orient)
                {
                    // A spear: the path is its head's; the shaft turns with the flight (the way the path is going, not where
                    // it was aimed), so the head reaches the guard and the hand's place on the shaft trails behind it. It
                    // turns from how it left the hand to the flight in the first TurnS.
                    float age = Time.time - s.t0;
                    Vector3 vel = (s.last - s.from) + Vector3.up * (s.arc * 4f * (1f - 2f * k));
                    dir = vel.sqrMagnitude > 1e-10f ? vel.normalized : s.axis0;
                    const float TurnS = 0.06f;
                    Quaternion rot = Quaternion.FromToRotation(s.axis0, dir) * s.rot0;
                    if (age < TurnS)
                    {
                        rot = Quaternion.Slerp(s.rot0, rot, Mathf.Clamp01(age / TurnS));
                        dir = rot * s.axisLocal;
                    }
                    s.go.transform.rotation = rot;
                    pos -= dir * s.len;
                }
                s.go.transform.position = pos;
                if (s.kind != null) FlightFx(s, pos);     // the light and smoke a shot leaves (BattleController.Weapons.cs)
                if (s.log && k < 1f)
                    Debug.Log("[SPEARF] t=" + Time.time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " k=" + k.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) +
                              " head=" + V3(pos + dir * s.len) + " shaft=" + V3(pos) + " dir=" + V3(dir));
                if (s.trailEvery > 0f && Time.time >= s.nextTrail)
                {
                    s.nextTrail = Time.time + s.trailEvery;
                    _particles.TrailDot(pos, s.trail, s.trailSize, s.trailLife);
                }
                if (k < 1f) continue;
                // The landing callback is taken before the object is parked: ParkShot drops it (a pooled object carries
                // nothing of its last shot). Until 2026-11-29 the park came first and the callback after, so the callback
                // never ran: from the object pool of 2026-11-26 (Q63) to Q169 no guard shot and no shot of the core's
                // had an impact on screen or a landing sound - no ring, no sparks, no dust, no "hit_stone" (the sound
                // counts: Q48_main bolt_fire=191 hit_stone=191; Q154_sounda bolt_fire=144 and no hit sound at all).
                var land = s.onLand;
                if (s.orient) Stick(s.go, pos + dir * s.len, dir, s.go.transform.rotation, s.len);   // it stays where it struck
                else ParkShot(s);
                _shots.RemoveAt(i);
                _landed++;
                if (s.target >= 0) Impact(s.target, s.kind != null ? s.from : (Vector3?)null);   // flash and shove when the shot lands, not when it was fired
                // The damage the rules settled on it, as a number that rises from it (2026-11-29; REF04 has them).
                if (s.kind != null && s.target >= 0 && s.dmg > 0f) DamageNumber(s.target, s.dmg, s.kind);
                if (s.also != null) LandAlso(s);             // the units the same shot hit after the first (2026-11-29)
                if (land != null) { _landFx++; land(); }
                // The kills this shot caused now fall: the enemy drops with the impact. An area shot takes the
                // enemies it caught around where it landed; a single-target shot the one it was flying at.
                int fell = 0;
                if (s.target >= 0 && _heldDeath.Remove(s.target))
                {
                    fell++;
                    if (_rigs.TryGetValue(s.target, out var dead) && !dead.Killed) BeginGuardKill(dead);
                }
                if (s.splash) ReleaseHeldAround(s.last, s.splashR + 0.8f, ref fell);
                _heldOnLanding += fell;
            }
            ReleaseHeldDeaths();                        // held kills whose shot is gone: they go ahead
        }

        // A landed shot: switched off, its callback dropped, and put back with the ones of its shape. A thrown spear does not
        // come here: UpdateShots leaves it where it struck (Stick). `ownObject` marks that it is no pool object.
        // The callback is dropped HERE, so UpdateShots takes it before it calls this.
        void ParkShot(Shot s)
        {
            s.onLand = null;
            if (s.go == null) return;
            if (s.ownObject) { Destroy(s.go); s.go = null; return; }
            s.go.SetActive(false);
            (s.capsule ? _capsulePool : _spherePool).Push(s.go);
            s.go = null;
        }

        void ReleaseHeldAround(Vector3 at, float radius, ref int fell)
        {
            if (_heldDeath.Count == 0) return;
            List<int> release = null;
            foreach (var kv in _heldDeath)
                if (!_transit.ContainsKey(kv.Key) && _rigs.TryGetValue(kv.Key, out var r) && Vector3.Distance(at, r.HitPoint) <= radius)
                    (release ?? (release = new List<int>())).Add(kv.Key);
            if (release == null) return;
            foreach (int id in release)
            {
                if (!_heldDeath.Remove(id)) continue;
                fell++;
                if (_rigs.TryGetValue(id, out var r) && !r.Killed) BeginGuardKill(r);
            }
        }

        // The run is over: every kill still waiting for a shot falls now.
        void ReleaseAllHeld()
        {
            var ids = new List<int>(_heldDeath.Keys);
            _heldDeath.Clear();
            _heldAtEnd += ids.Count;
            foreach (int id in ids)
                if (_rigs.TryGetValue(id, out var rig) && !rig.Killed) BeginGuardKill(rig);
        }

        // ---------------- placement and rift pick ----------------

        int PickSlot(Vector2 screenBL, float radius)
        {
            int best = -1;
            float bestD = radius;
            for (int s = 0; s < Battlefield.Slots.Length; s++)
            {
                // By the point the pad can be seen at: the pad before the core is found where it is in sight (PickPoint).
                Vector3 sp = _cam.WorldToScreenPoint(PickPoint(s));
                if (sp.z < 0f) continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), screenBL);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        int PickNode(Vector2 screenBL, float radius)
        {
            int best = -1;
            float bestD = radius;
            for (int n = 0; n < Battlefield.Nodes.Length; n++)
            {
                Vector3 sp = _cam.WorldToScreenPoint(NodeWorld(n));
                if (sp.z < 0f) continue;
                float d = Vector2.Distance(new Vector2(sp.x, sp.y), screenBL);
                if (d < bestD) { bestD = d; best = n; }
            }
            return best;
        }

        // The point of a gate its label is centred on and clicks are measured from: 5 m above its foot, just over
        // the top of its frame. It was 1.4 m: with the lower camera of 2026-11-27 the labels of the inner gates then
        // lay across their openings (Evidence/Q104_base/overview.png, left inner gate), hiding the swirl.
        const float NodeLabelHeight = 5.0f;
        static Vector3 NodeWorld(int n) =>
            WorldMap.ToWorld(Battlefield.Nodes[n].pos, WorldLayoutData.NodeHeights[n] + NodeLabelHeight);

        // Preview of a deployment: the pad it would stand on, a placeholder body, and (drawn in OnGUI) the
        // guard's range ring and the shortfall when the crystals do not cover it. It shows what GameState holds;
        // nothing is reserved until the rules confirm.
        int _previewSlot = -1;
        bool _previewValid;

        void UpdateGhost()
        {
            if (DragActive) { if (_drag == DragPhase.Dragging) UpdateDrag(); return; }   // a guard is being dragged from its card (BattleController.Drag.cs)
            bool show = false;
            int slot = -1;
            bool valid = false;
            // CanBuild: a preparation, and a wave too since 2026-11-28 (RulesConfig.buildInWave).
            if (_state.Result == RunResult.Running && _state.CanBuild)
            {
                if (_state.PendingSlot >= 0)
                {
                    slot = _state.PendingSlot;
                    valid = true;
                    show = true;
                }
                else
                {
                    slot = PickSlot(new Vector2(BattleInput.mousePosition.x, BattleInput.mousePosition.y), PickPx(70f));
                    if (_hoverSlot >= 0 && _hoverSlot < Battlefield.Slots.Length) slot = _hoverSlot;   // -bsHoverSlot: held for a capture
                    // (2026-11-30) The pad a guard was just dropped on is left alone while the pointer stays on it: the card
                    // is still the chosen one, and what its hover would say is "这个塔位已有守卫" the moment the tower
                    // stands (Evidence/Real06_Q194_skin/05). Off that pad, the memory is gone.
                    if (slot == _droppedSlot) slot = -1; else _droppedSlot = -1;
                    if (slot >= 0)
                    {
                        show = true;
                        valid = _state.Guards[slot] == null && _state.SlotUnlocked[slot];
                    }
                }
            }
            _previewSlot = show ? slot : -1;
            _previewValid = valid;
            if (!show)
            {
                _pad.SetActive(false);
                _body.SetActive(false);
                return;
            }
            // Red when the slot cannot take a guard, and also when the crystals do not cover the selected guard.
            bool ok = valid && _state.Crystals >= _state.Config.guards[_state.SelectedGuardType].cost;
            Vector3 pos = WorldMap.ToWorld(Battlefield.Slots[slot].pos, WorldMap.SlotHeight(slot));
            // The disc is wider than the stone pad and sits just above it, so it reads as an opaque ring around the pad.
            _pad.SetActive(true);
            _pad.GetComponent<Renderer>().sharedMaterial = ok ? _padOk : _padBad;
            _pad.transform.position = pos + Vector3.up * 0.15f;
            _body.SetActive(valid);
            _body.GetComponent<Renderer>().sharedMaterial = ok ? _ghostOk : _ghostBad;
            _body.transform.position = pos + Vector3.up * 1.35f;
        }

        void DrawPreview()
        {
            if (_previewSlot < 0) return;
            // The guard being placed by the click way is the chosen type; by a drag, the one on its card.
            var g = _state.Config.guards[DragActive ? _dragType : _state.SelectedGuardType];
            Vector3 pos = WorldMap.ToWorld(Battlefield.Slots[_previewSlot].pos, WorldMap.SlotHeight(_previewSlot) + 0.08f);
            if (_previewValid) DrawLaneCoverage(_previewSlot);     // the stretches of the lanes its range covers
            bool affordable = _state.Crystals >= g.cost;
            bool ok = _previewValid && affordable;
            // The verdict on a placement in words: made again when the slot, the guard or the verdict changes.
            int mark = !_previewValid ? (_state.Guards[_previewSlot] != null ? 2 : 3) : affordable ? 0 : 1;
            int shortBy = affordable ? 0 : g.cost - _state.Crystals;
            if (_mPreview.Stale(_previewSlot, mark, shortBy, _state.SelectedGuardType))
                _mPreview.Text = mark == 0 ? g.name + "   晶石 " + g.cost + "   射程 " + g.range
                                    : mark == 1 ? "晶石不足，还差 " + shortBy
                                    : mark == 2 ? "这个塔位已有守卫" : "这个塔位还没有解锁";
            string label = _mPreview.Text;
            Color c = mark == 2 || mark == 3 ? BattleFx.Harm : mark == 1 ? BattleFx.Warn : BattleFx.Teal;
            Vector3 sp = _cam.WorldToScreenPoint(pos + Vector3.up * 2.9f);
            if (sp.z < 0f) return;
            // A glass plate with the colour of the verdict: jade for a valid placement, amber when short of
            // crystals, red when the slot cannot take a guard.
            float s = HudSkin.S;
            Color verdict = c == BattleFx.Harm ? HudSkin.Danger : c == BattleFx.Warn ? HudSkin.Amber : HudSkin.Jade;
            Vector2 ls = HudSkin.Size(label, _font, 14f);
            var lr = new Rect(sp.x - (ls.x + 24f * s) * 0.5f, Screen.height - sp.y - 14f * s, ls.x + 24f * s, 28f * s);
            HudSkin.Token(lr, HudSkin.GlassDeep, verdict);       // a seal: the panel's corner hooks would cover a line this low
            HudSkin.Label(lr, label, _font, 14f, c == BattleFx.Teal ? HudSkin.Ink : verdict, TextAnchor.MiddleCenter);
        }

        // ---------------- labels that depend on numbers ----------------
        // The text of a label with the numbers it was made from: made again only when one of them has changed.
        // Until 2026-11-26 the interface built every string again on each call, and OnGUI runs at least twice a
        // frame: that was most of the 4.3 kB a frame the game allocated (VERIFICATION_LOG 9.32), and in a
        // development build the collections it caused showed as a 8-13 ms frame every 1.1 s (9.34).
        struct Memo
        {
            long _a, _b, _c, _d;
            string _text;
            public bool Stale(long a, long b = 0, long c = 0, long d = 0)
            {
                if (_text != null && a == _a && b == _b && c == _c && d == _d) return false;
                _a = a; _b = b; _c = c; _d = d;
                return true;
            }
            public string Text { get { return _text; } set { _text = value; } }
        }
        Memo _mWave, _mRiftEnergy, _mCrystals, _mCore, _mGuards, _mLinkLine, _mPreview;
        // What the crystals just did (2026-11-29, Q161): a small "+9" or "−40" under the crystal plate, green for what
        // came in and amber for what was spent, fading out; the plate's value takes that colour meanwhile. A change
        // that comes within CrystalJoinS of the last one is added to what is being said, so that a run of kills says
        // "+9" once and not "+3" three times; a change the other way starts anew. Nothing is said when a run opens.
        int _crystalsSeen, _crystalDelta;
        float _crystalAt;
        Memo _mCrystalDelta;
        const float CrystalShowS = 1.2f, CrystalJoinS = 0.8f;
        static readonly bool NoCrystalNote = BeyondSight.Boot.ShotRunner.Has("-bsCrystalNote0");   // true: no note under the crystals, as before Q161
        Rect _lastResourceRect;      // the plate Resource() drew last: the note goes under the crystal plate
        // Per lane: enemies on it. Per node (Battlefield.Nodes): its label, with its role when it is picked.
        readonly Memo[] _mLanes = new Memo[3], _mTags = new Memo[Battlefield.Nodes.Length];
        readonly int[] _laneCount = new int[3];
        // The lanes' names are LaneTitles (BattleController.Rift.cs: 左路, 中路, 右路).
        // What the cards say about each guard does not change during a run: made once per run.
        string[] _cardKey, _cardCost, _cardStats, _cardRole;
        RulesConfig _cardsOf;

        void BuildCardTexts()
        {
            _cardsOf = _state.Config;
            var guards = _cardsOf.guards;
            int n = guards.Length;
            _cardKey = new string[n];
            _cardCost = new string[n];
            _cardStats = new string[n];
            _cardRole = new string[n];
            for (int i = 0; i < n; i++)
            {
                var g = guards[i];
                _cardKey[i] = (i + 1).ToString();
                _cardCost[i] = g.cost.ToString();
                _cardStats[i] = "伤害 " + g.damage + "    射程 " + g.range;
                _cardRole[i] = RoleOf(g);
            }
        }

        // ---------------- HUD ----------------

        void OnGUI()
        {
            if (_state == null || _cam == null) return;
            // -bsHud 0 draws no interface at all: for the performance probe, to see what the interface costs on its
            // own. Not a way to play: nothing can be clicked.
            if (ShotRunner.HudOff) return;
            // A spatial launch draws its interface in the room (Ar/ArBattleInterface.cs): the screen's is not drawn on a
            // device, where it only crowded the corner of the view over the passthrough (AR03-H2, 2026-12-01).
            if (Boot.LaunchContext.HasSpatialInput) return;
            ModalMouse();                     // while the settings or the pause panel is up, the mouse reaches nothing outside them
            DragEvents();                     // the drag of a guard reads the mouse before anything is drawn (BattleController.Drag.cs)
            bool timed = _traceGuiLeft > 0 || _phases != null;
            long g0 = timed ? Now() : 0, p0 = g0;
            EnsureStyles();
            // The first two times the interface is drawn (the layout pass and the repaint pass of the opening frame),
            // the result and the pause panel are drawn once more, several thousand pixels off the screen: everything
            // they draw is laid out and clipped away. (Setting the colour multipliers to nothing is not enough:
            // the drawing helpers set GUI.color themselves, and the opening frame showed the dimmed screen and the
            // panel's outline, Evidence/Q87_main/first_frame.png.) What a panel costs the first time it is drawn is
            // paid there instead of on the frame it opens with (about 5 ms for the result panel,
            // Docs/VERIFICATION_LOG.md 9.36). The finished count of the debrief is taken once too, for the same
            // reason: the first call of a method compiles it.
            if (_warmPasses < 2)
            {
                _warmPasses++;
                long w0 = _noteSlow ? Now() : 0;
                Matrix4x4 saved = GUI.matrix;
                GUI.matrix = Matrix4x4.TRS(new Vector3(-4000f, -4000f, 0f), Quaternion.identity, Vector3.one) * saved;
                DrawResult(true);
                DrawPause(true);
                _upgrade.Warm(_font, _state);   // every card's words, in the styles the choice is drawn with
                GUI.matrix = saved;
                LiveDebrief();
                if (w0 != 0) _warmUs += UsF(Now() - w0);
            }
            // Evidence: the opening frame, to see that nothing of that shows. One picture per run.
            if (_noteSlow && !_firstFrameKept && Event.current.type == UnityEngine.EventType.Repaint)
            {
                _firstFrameKept = true;
                try
                {
                    string png = System.IO.Path.Combine(_shotDir, "first_frame.png");
                    ScreenCapture.CaptureScreenshot(png);
                    System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(png, ".json"),
                        "{\n  \"shot\": \"first_frame\",\n  \"utc\": \"" + System.DateTime.UtcNow.ToString("O") + "\",\n  \"label\": \"AUTO\",\n" +
                        "  \"label_meaning\": \"the first frame the interface repainted, kept at its end; the result and pause panels were drawn in it off the screen, and nothing of them should show\",\n" +
                        "  \"build\": \"" + ShotRunner.Arg("-bsBuild") + "\",\n  \"frame\": " + Time.frameCount + ",\n  \"game_time_s\": " + Time.time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ",\n" +
                        "  \"capture_how\": \"ScreenCapture.CaptureScreenshot at the end of the frame\"\n}\n");
                }
                catch (System.Exception e) { Debug.Log("[BATTLE] could not keep the first frame: " + e.Message); }
            }
            // Over the scene, under the panels: damage numbers, life bars. The rings are drawn by BattleFx.Flush.
            // (Each part's time is added to its own total when the frame phases are being recorded.)
            _fx.Draw(_cam, _font);                 Panel(0, ref p0);
            DrawPreview();                         Panel(1, ref p0);
            DrawEnemyBars();                       Panel(2, ref p0);
            DrawGuardBars();                       Panel(3, ref p0);
            DrawCoreLock();                        // the core's lock on a unit (counted with the bars)
            DrawBossCallouts();                    // the line from the Boss to the gate it will come out of
            DrawLinkPreview();                     Panel(4, ref p0);
            DrawRiftLabels();                      Panel(5, ref p0);
            DrawTopBar();
            DrawBossBar();                         // with the top bar: the life of 断界将 while the fight is on
            Panel(6, ref p0);
            DrawRiftStatus();                      Panel(7, ref p0);
            DrawInfoPanel();                       Panel(8, ref p0);
            DrawCards();                           Panel(9, ref p0);
            DrawActions();                         Panel(10, ref p0);
            DrawHintBar();                         Panel(11, ref p0);
            DrawToast();                           Panel(12, ref p0);
            DrawTakenBanner();                     Panel(12, ref p0);   // the card just taken: drawn with the toast
            // 断界将 falls first (2026-11-28): the result waits until it is down (1.3 s to the ground, then a moment on
            // it), so that the fall is seen. Until then the result panel stood over it the frame it died.
            // (2026-11-30) It also waits when the killing shot is still on its way: the rules settle a hit when the
            // shot is fired, the view holds the fall until it lands (GuardKill), and for those few frames the Boss
            // stood there, not yet "killed" - and the result panel came up over it (Evidence/Q181_moments, fall).
            // It waits for that at most three seconds, so that it can never be kept waiting for good.
            var dying = BossRig;
            bool falling = dying != null && dying.go != null && (dying.Killed ? dying.DeathAge >= 0f && dying.DeathAge < 2.2f : Time.time - _victoryAt < 3f);
            bool bossStillFalling = _state.Result == RunResult.Victory && falling;
            if (_state.Result != RunResult.Running && !bossStillFalling) DrawResult();
            else if (_paused) DrawPause();         Panel(13, ref p0);
            if (_settings.IsOpen) _settings.Draw(_font, BeyondSight.Boot.DisplaySetup.Managing);   // modal: over the pause panel too
            if (_upgrade.IsOpen) _upgrade.Draw(_font, _state);   // modal: drawn last, on top of the HUD
            DrawOpeningCover();                // the opening frames, over everything (Q149)
            Panel(14, ref p0);
            HandleClicks();                        Panel(15, ref p0);
            HudSkin.EndEvent();                    // a release that no control took ends its press (HudSkin.Click)
            if (timed)
            {
                long g = Now() - g0;
                if (_traceGuiLeft > 0) { _traceGui += g; _traceGuiLeft--; }
                _guiUs += g * 1000000L / System.Diagnostics.Stopwatch.Frequency;
            }
        }

        // The opening frames are covered (Q149, 2026-11-28). The reflection probe that gives bronze and gold their light
        // is asked for in Host.Start, but it is first rendered with the frames after it: until then every metal in the
        // scene came out near-black — the towers, the gate frames — for the first two frames after the black of
        // loading (Evidence/Q148_hash1x/first_frame.png against Q147_thr_defb/idle.png). Three frames of black, on top
        // of the black the window already shows while the game assembles, cannot be seen; a flash of black towers can.
        // The interface is still drawn under the cover in those frames, so that what it costs the first time is paid
        // as before. -bsCover0 shows the frames as they were. A run's first_frame.png is black from Q149 on.
        void DrawOpeningCover()
        {
            if (!BeyondSight.Boot.Host.OpeningCovered || ShotRunner.Has("-bsCover0")) return;
            Color old = GUI.color;
            int depth = GUI.depth;
            GUI.color = Color.black;
            GUI.depth = -1000;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.depth = depth;
        }

        void EnsureStyles()
        {
            if (_text != null) return;
            EnsureFont();
            _text = new GUIStyle(GUI.skin.label) { font = _font, fontSize = 16 };
            _text.normal.textColor = new Color(0.92f, 0.96f, 0.93f);
            _button = new GUIStyle(GUI.skin.button) { font = _font, fontSize = 16 };
            _title = new GUIStyle(_text) { fontSize = 30, alignment = TextAnchor.MiddleCenter };
            _small = new GUIStyle(_text) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
        }

        // The interface's font is made once, before the first wave (Start), and every size the interface uses is
        // asked for at once (HudSkin.WarmAll). Asking for a size is work, and a size first asked for when a panel
        // opens made that panel's first frame slow: 31-48 ms for the result panel, the one frame of a battle that
        // lost a refresh with the display synchronisation on (Evidence/Sync01_Q81).
        void EnsureFont()
        {
            if (_font != null) return;
            _font = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" }, 16);
            // Every time the font draws its texture again is noted (frame phases, -bsPerf): a glyph the interface
            // had not asked for before was shown.
            Font.textureRebuilt += OnFontRebuilt;
            var installed = Font.GetOSInstalledFontNames();
            Debug.Log("[BATTLE] hud font: Microsoft YaHei UI installed=" +
                      (System.Array.IndexOf(installed, "Microsoft YaHei UI") >= 0));
            float began = Time.realtimeSinceStartup;
            HudSkin.WarmAll(_font);
            Debug.Log("[BATTLE] hud font ready: " + HudSkin.Prepared + " sizes asked for in " + HudSkin.WarmMs.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) +
                      " ms; real time since the Player started " + began.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " -> " +
                      Time.realtimeSinceStartup.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s; frame " + Time.frameCount);
        }

        // What the next wave sends (2026-11-26), drawn in the rift panel under the links of that wave
        // (DrawRiftStatus, BattleController.Rift.cs). It stood under the wave counter in the middle of the top bar
        // until 2026-11-27, when the middle of that bar was given back to the main hall. The composition is what a
        // plan depends on: the armoured soldier shrugs off small hits, the piercer goes through armour, the slow
        // tower is for the fast runner. An enemy type is marked the wave before it first appears. Read from the
        // rules' wave table; nothing estimated.
        void DrawNextWave(Rect row)
        {
            if (_state.Result != RunResult.Running) return;
            Font f = _font;
            var waves = _state.Config.waves;
            int next = _state.WaveIndex;                      // waves are counted from 1, so this is the next one's place
            if (_state.BossPending)
            {
                // The preparation before 断界将: what is coming is the Boss with its escorts (RulesConfig.boss), not a wave of the table.
                var b = _state.Config.boss;
                if (_mBossNext.Stale(b.escorts, Mathf.RoundToInt(b.hp), (long)(b.escortDelayS * 10f)))
                    _mBossNext.Text = "决战  " + b.name + " " + Mathf.RoundToInt(b.hp) + " 血 · 卫从 " + b.escorts + "（在，它就有护盾）";
                HudSkin.Label(row, _mBossNext.Text, f, 12.5f, HudSkin.Amber);
                return;
            }
            if (next < 0 || next >= waves.Length) return;     // the last wave is on: nothing to announce
            // The line depends on the run and the wave alone, so it is made when one of them changes: this used to
            // build two arrays and a StringBuilder on every call, twice a frame.
            if (next != _nextWaveFor || !ReferenceEquals(_state.Config, _nextWaveConfig)) { _nextWaveFor = next; _nextWaveConfig = _state.Config; _nextWaveText = NextWaveText(next); }
            HudSkin.Label(row, _nextWaveText, f, 12.5f, HudSkin.InkDim, TextAnchor.MiddleLeft);
        }

        int _nextWaveFor = -1;
        RulesConfig _nextWaveConfig;
        string _nextWaveText;
        Memo _mBossNext;                     // the line for the fight with 断界将 (DrawNextWave)

        string NextWaveText(int next)
        {
            var waves = _state.Config.waves;
            var w = waves[next];
            string[] ids = { "runner", "armored", "spearman" };
            int[] counts = { w.runner, w.armored, w.spearman };
            var text = new System.Text.StringBuilder("下一潮  ");
            bool any = false;
            for (int i = 0; i < ids.Length; i++)
            {
                if (counts[i] <= 0) continue;
                if (any) text.Append("   ");
                any = true;
                text.Append(EnemyName(ids[i])).Append(' ').Append(counts[i]);
                bool first = true;
                for (int k = 0; k < next && first; k++)
                    first = CountIn(waves[k], ids[i]) <= 0;
                if (first) text.Append("（新）");
            }
            text.Append("    奖励 +").Append(w.rewardCrystal);
            return text.ToString();
        }

        static int CountIn(WaveDef w, string id) => id == "runner" ? w.runner : id == "armored" ? w.armored : w.spearman;

        string EnemyName(string id)
        {
            foreach (var e in _state.Config.enemies) if (e.id == id) return e.name;
            return id;
        }

        // ---- HUD panels (HudSkin: ink-teal silk, bronze edges, gold hairlines and hooks, ivory words, gold numbers)
        // Laid out again on 2026-11-29 (the Polish Phase): the top of the frame is a soft band that fades into the
        // picture (HudSkin.TopBand), not two plates; the readouts stand on seals; the words are ivory.

        void DrawTopBar()
        {
            Font f = _font;
            float s = HudSkin.S;
            // The band along the top of the frame (2026-11-29). Until then two plates of glass stood here, 580 and 450
            // pixels wide, each a dark rectangle with three outlines: with the scene's pale stone and cloud they were
            // the darkest, hardest things in the picture. The band is the same ink teal at the top edge and thins out
            // over 76 pixels; the title, the wave and the readouts stand on it.
            HudSkin.TopBand(HudTop + 10f * s);

            // Phase: what this stretch of the run is called, and the one thing to do in it. The keys that work in
            // the phase are on this line too since the hint line under the core was taken out (DrawHintBar).
            bool linking = _state.Phase == RunPhase.Wave && !(_state.LinkActive) &&
                           (_state.RiftEntryPreview >= 0 || _state.RiftExitPreview >= 0);
            bool prep = _state.Phase == RunPhase.Prep, wave = _state.Phase == RunPhase.Wave;
            // The fight with 断界将 has a preparation of its own and is a wave of its own (BattleController.Boss.cs).
            bool bossPrep = prep && _state.BossPending, boss = wave && _state.BossActive;
            string title = _paused ? "已暂停" : prep ? (bossPrep ? "决战整备" : "整备部署") : wave ? (linking ? "裂隙联结" : boss ? "决战" : "战斗中") : "本局结束";
            // Guards may be placed during a wave since 2026-11-28 (RulesConfig.buildInWave): a pad a guard has
            // fallen from is free again, and the Boss's blows empty pads while the wave runs.
            string sub = _paused ? "按 P 继续"
                        : bossPrep ? "断界将带着卫从来袭：卫从在，它有护盾     Space 开始决战     P 暂停"
                        : prep ? (_state.PendingSlot >= 0 ? "按 Enter 确认部署，Esc 取消" : "把塔卡拖到空位上部署，或点空位再确认     右键 取消     P 暂停")
                        : boss ? (linking ? (_state.RiftExitPreview >= 0 ? "按 R 或再点一次那条通道，开启联结" : "再点一个门作为出口")
                                              : "卫从护盾：用裂隙送走卫从    重击落塔位，空位可拖塔补上     P 暂停")
                        : wave ? (linking ? (_state.RiftExitPreview >= 0 ? "按 R 或再点一次那条通道，开启联结" : "再点一个门作为出口")
                                          : "阻止敌人进入界核     点通道或门开启裂隙，空位可拖塔补塔     P 暂停")
                        : "";
            // The title in ivory with a gold diamond before it; the instruction under it in dim ivory.
            Vector2 ts = HudSkin.Size(title, f, 21f, FontStyle.Bold);
            HudSkin.Draw(HudSkin.Icon.Diamond, new Rect(14f * s, 15f * s, 12f * s, 12f * s), HudSkin.Gold);
            HudSkin.Label(new Rect(32f * s, 7f * s, ts.x + 6f * s, 28f * s), title, f, 21f, HudSkin.Ivory, TextAnchor.MiddleLeft, FontStyle.Bold);
            HudSkin.Label(new Rect(16f * s, 37f * s, 620f * s, 22f * s), sub, f, 13.5f, HudSkin.InkDim);
            // A run on a candidate number set (-bsCandidate) says so on the bar: it must not be mistaken for the
            // official numbers. At the right end of the instruction line, clear of the wave.
            if (_candidateMark != null)
            {
                Vector2 ms = HudSkin.Size(_candidateMark, f, 12.5f, FontStyle.Bold);
                var mr = new Rect(568f * s - ms.x - 24f * s, 37f * s, ms.x + 24f * s, 22f * s);
                HudSkin.Token(mr, HudSkin.Srgb(0.20f, 0.10f, 0.02f, 0.85f), HudSkin.Amber);
                HudSkin.Label(mr, _candidateMark, f, 12.5f, HudSkin.Amber, TextAnchor.MiddleCenter, FontStyle.Bold);
            }

            // The wave, a seal on the title's line after the title. What the next wave sends is in the rift panel
            // (DrawRiftStatus), under the links of that wave. The fight with 断界将 is not one of the table's waves:
            // its preparation and the fight are named.
            if (_mWave.Stale(Mathf.Max(1, _state.WaveIndex), _state.Config.waves.Length, _state.BossPending ? 1 : 0, _state.BossBattle ? 2 : _state.BossActive ? 1 : 0))
                _mWave.Text = _state.BossBattle ? "决战" : _state.BossPending ? "决战之前" : "第 " + Mathf.Max(1, _state.WaveIndex) + " / " + _state.Config.waves.Length + " 潮";
            string waveText = _mWave.Text;
            Vector2 ws = HudSkin.Size(waveText, f, 15f, FontStyle.Bold);
            var wr = new Rect(32f * s + ts.x + 16f * s, 10f * s, ws.x + 30f * s, 30f * s);
            HudSkin.Token(wr, HudSkin.GlassDeep, HudSkin.Gold);
            HudSkin.Label(wr, waveText, f, 15f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);

            // Pause, a square button at the right end of the bar (drawn only while the run is on).
            if (_state.Result == RunResult.Running)
            {
                _pauseRect = new Rect(Screen.width - 16f * s - PauseW, (HudTop - PauseW) * 0.5f, PauseW, PauseW);
                bool over = _pauseRect.Contains(Event.current.mousePosition);
                HudSkin.Token(_pauseRect, HudSkin.GlassDeep, over || _paused ? HudSkin.Gold : HudSkin.Bronze);
                float ic = PauseW - 22f * s;
                HudSkin.Draw(_paused ? HudSkin.Icon.Play : HudSkin.Icon.Pause, new Rect(_pauseRect.x + 11f * s, _pauseRect.y + 11f * s, ic, ic), HudSkin.Ivory);
                // (Not while the choice between cards is open: that panel is modal, and the P key is quiet then too.)
                if (!_upgrade.IsOpen && HudSkin.Click(_pauseRect)) _paused = !_paused;
            }
            else _pauseRect = new Rect();

            // Settings (2026-11-29): a gear beside the pause button. It opens the panel of the display, the volumes and
            // the keys; the battle stands still while the panel is up.
            _gearRect = new Rect();
            if (_state.Result == RunResult.Running && !_upgrade.IsOpen)
            {
                _gearRect = new Rect(_pauseRect.x - 8f * s - GearW, _pauseRect.y, GearW, GearW);
                bool overGear = _gearRect.Contains(Event.current.mousePosition);
                HudSkin.Token(_gearRect, HudSkin.GlassDeep, _settings.IsOpen || overGear ? HudSkin.Gold : HudSkin.Bronze);
                float gi = GearW - 22f * s;
                HudSkin.Draw(HudSkin.Icon.Gear, new Rect(_gearRect.x + 11f * s, _gearRect.y + 11f * s, gi, gi), HudSkin.Ivory);
                if (HudSkin.Click(_gearRect))
                {
                    if (_settings.IsOpen) _settings.Close(); else _settings.Open();
                    Snd("ui_click");
                }
            }

            // Resources, from the settings button (else the pause button) leftwards: a caption over a value, each with its icon.
            float x = _gearRect.width > 0f ? _gearRect.x - 12f * s : _pauseRect.width > 0f ? _pauseRect.x - 12f * s : Screen.width - 16f * s;
            if (_mRiftEnergy.Stale(_state.RiftEnergy, _state.Config.riftEnergyMax)) _mRiftEnergy.Text = _state.RiftEnergy + " / " + _state.Config.riftEnergyMax;
            if (_mCrystals.Stale(_state.Crystals)) _mCrystals.Text = _state.Crystals.ToString();
            if (_mCore.Stale(_state.CoreHp, _state.Config.coreHp)) _mCore.Text = _state.CoreHp + " / " + _state.Config.coreHp;
            x = Resource(x, HudSkin.Icon.Rift, "裂隙", _mRiftEnergy.Text, -1f);
            // A change of the crystals is noticed here, once (the readouts are drawn for every interface event of a
            // frame, and the second one sees the new balance as already seen). -bsCrystalNote0: no note, as before.
            int crystalChange = _state.Crystals - _crystalsSeen;
            _crystalsSeen = _state.Crystals;
            if (!NoCrystalNote && crystalChange != 0 && _state.Result == RunResult.Running)
            {
                if (crystalChange * _crystalDelta < 0 || Time.time - _crystalAt > CrystalJoinS) _crystalDelta = 0;
                _crystalDelta += crystalChange;
                _crystalAt = Time.time;
            }
            float crystalK = _crystalDelta == 0 ? 1f : Mathf.Clamp01((Time.time - _crystalAt) / CrystalShowS);
            if (crystalK >= 1f) _crystalDelta = 0;
            Color crystalInk = HudSkin.Gold;
            if (_crystalDelta != 0)
            {
                Color changeInk = _crystalDelta < 0 ? HudSkin.Amber : HudSkin.Good;
                crystalInk = Color.Lerp(HudSkin.Gold, changeInk, 0.8f * (1f - crystalK));
            }
            x = Resource(x, HudSkin.Icon.Crystal, "晶石", _mCrystals.Text, -1f, crystalInk);
            var crystalPlate = _lastResourceRect;
            if (_crystalDelta != 0)
            {
                // The note, on a small dark pill in the strip between the top bar and the battle information panel.
                Color ink = _crystalDelta < 0 ? HudSkin.Amber : HudSkin.Good;
                // Full for the first 40 per cent of its time, then fading: fading from the start made it hard to read
                // at 0.6 s already (Evidence/Q161_noteb).
                float a = 1f - Mathf.SmoothStep(0f, 1f, (crystalK - 0.4f) / 0.6f);
                if (_mCrystalDelta.Stale(_crystalDelta)) _mCrystalDelta.Text = (_crystalDelta > 0 ? "+" : "−") + Mathf.Abs(_crystalDelta);
                var note = new Rect(crystalPlate.x, crystalPlate.yMax + 2f * s - 3f * s * crystalK, crystalPlate.width, 17f * s);
                HudDraw.Fill(note, new Color(0.10f, 0.07f, 0.04f, 0.80f * a));
                HudDraw.Frame(note, new Color(ink.r, ink.g, ink.b, 0.9f * a), 1f);
                HudSkin.Label(note, _mCrystalDelta.Text, f, 15f, new Color(ink.r, ink.g, ink.b, a), TextAnchor.MiddleCenter, FontStyle.Bold);
            }
            Resource(x, HudSkin.Icon.Core, "界核", _mCore.Text, (float)_state.CoreHp / _state.Config.coreHp);
        }

        /// <summary>One readout, a seal ending at `right`: its icon in gold, a caption over a value. Returns where the
        /// next one to the left may end. `ink` is the colour of the value (the crystals' changes for a moment); a `bar`
        /// of 0 or more is a life under the value. The seal is kept in _lastResourceRect.</summary>
        float Resource(float right, HudSkin.Icon icon, string caption, string value, float bar, Color? ink = null)
        {
            Font f = _font;
            float s = HudSkin.S;
            float h = 44f * s;
            float w = Mathf.Max(HudSkin.Size(value, f, 17f, FontStyle.Bold).x, 46f * s) + 54f * s;
            var r = new Rect(right - w, (HudTop - h) * 0.5f + 2f * s, w, h);
            _lastResourceRect = r;
            bool low = bar >= 0f && bar < 0.35f;                  // the core's life under a third: the seal's rim says so
            HudSkin.Token(r, HudSkin.GlassDeep, low ? HudSkin.Danger : HudSkin.Bronze);
            HudSkin.Draw(icon, new Rect(r.x + 13f * s, r.y + (h - 24f * s) * 0.5f, 24f * s, 24f * s), HudSkin.Gold);
            var tr = new Rect(r.x + 42f * s, r.y + 4f * s, r.width - 48f * s, r.height - 8f * s);
            HudSkin.Label(tr, caption, f, 11f, HudSkin.InkDim, TextAnchor.UpperLeft);
            HudSkin.Label(new Rect(tr.x, tr.y, tr.width, tr.height - (bar >= 0f ? 8f * s : 0f)), value, f, 17f, ink ?? HudSkin.Gold, TextAnchor.LowerLeft, FontStyle.Bold);
            if (bar >= 0f)
            {
                var b = new Rect(tr.x, tr.yMax - 4f * s, tr.width - 6f * s, 4f * s);
                HudDraw.Fill(b, new Color(0f, 0f, 0f, 0.45f));
                HudDraw.Fill(new Rect(b.x, b.y, b.width * Mathf.Clamp01(bar), b.height), bar > 0.34f ? HudSkin.Good : HudSkin.Danger);
            }
            return r.x - 8f * s;
        }

        // (The rift panel, DrawRiftStatus, and the link lines and gate labels are in BattleController.Rift.cs since
        // 2026-11-27: one row a link of the wave's chart, in words, with what the link would do.)

        // The tower cards (laid out again on 2026-11-29, the Polish Phase; the card of Q164 is kept below as
        // DrawCards_Q164, -bsCards0). First what the card is for, then the rest on demand: the tower's picture on a
        // seal, its name in ivory, its price in gold, and the one line that says why to pick it (jade); the numbers
        // (damage, interval, range) are in a note above the card while the mouse is on it. A card comes up a little
        // under the mouse and when it is chosen (HudWidgets.Hover); one that cannot be paid for is greyed, with its
        // price red; the card whose guard is being dragged steps back (the hologram carries it).
        static readonly bool CardsOld = ShotRunner.Has("-bsCards0");
        string[] _cardTip;                   // the numbers of each card, for the note above it (made once a run)

        void DrawCards()
        {
            if (CardsOld) { DrawCards_Q164(); return; }
            Font f = _font;
            float s = HudSkin.S;
            var guards = _state.Config.guards;
            int n = guards.Length;
            if (_cardsOf != _state.Config) BuildCardTexts();
            if (_cardRects == null || _cardRects.Length != n) _cardRects = new Rect[n];
            if (_cardTip == null || _cardTip.Length != n)
            {
                _cardTip = new string[n];
                for (int i = 0; i < n; i++)
                    _cardTip[i] = "伤害 " + guards[i].damage + "    间隔 " + guards[i].attackIntervalS + " 秒    射程 " + guards[i].range;
            }
            float cw = 238f * s, ch = 100f * s, gap = 10f * s;
            float y = Screen.height - HudBottom + (HudBottom - ch) * 0.5f;
            float cardX = 14f * s;
            int hovered = -1;
            bool on = _state.Result == RunResult.Running;
            for (int i = 0; i < n; i++)
            {
                var g = guards[i];
                bool sel = i == _state.SelectedGuardType || (DragActive && _dragType == i);
                bool afford = _state.Crystals >= g.cost;
                bool draggingThis = DragActive && _drag == DragPhase.Dragging && _dragType == i;
                // Pressed but not yet dragged (2026-11-30): the card is held down - a touch lower than the lift of a
                // selected card, its glass a little darker - so that the press is felt before anything moves.
                bool pressed = DragActive && _drag == DragPhase.Pressed && _dragType == i;
                var r = new Rect(cardX, y, cw, ch);
                cardX += cw + gap;
                float hov = on && !DragActive ? HudWidgets.Hover("card" + i, r) : 0f;
                if (hov > 0.5f) hovered = i;
                // The tick of the pointer coming onto a card (2026-11-30): once each time it arrives on one.
                if (on && hov > 0.5f && _hoverCard != i) { Snd("ui_hover"); _hoverCard = i; }
                r.y -= (3f * hov + (sel ? 2f : 0f)) * s;
                if (pressed) r.y += 2.5f * s;
                _cardRects[i] = r;              // where a drag can start (BattleController.Drag.cs)
                float dim = draggingThis ? 0.45f : 1f;
                Color glass = afford ? HudSkin.Glass : HudSkin.GlassDeep;
                Color fill = Color.Lerp(glass, HudSkin.GlassLight, hov * 0.6f + (sel ? 0.3f : 0f));
                if (pressed) fill = Color.Lerp(fill, HudSkin.GlassDeep, 0.4f);
                HudSkin.Panel(r, Dim(fill, dim), sel ? Dim(HudSkin.Gold, dim) : (Color?)Dim(HudSkin.Bronze, dim));

                // The tower on a dark seal.
                var pic = new Rect(r.x + 13f * s, r.y + 15f * s, 70f * s, 70f * s);
                HudSkin.Token(new Rect(pic.x - 7f * s, pic.y - 1f * s, pic.width + 14f * s, pic.height + 6f * s), Dim(HudSkin.Srgb(0.05f, 0.12f, 0.14f, 0.50f), dim),
                    Dim(afford ? HudSkin.Bronze : HudSkin.InkMuted, dim));
                Texture2D picture = HudSkin.TowerPicture(g.id);
                if (picture != null)
                {
                    // Greyed when it cannot be paid for: the picture and the card's glass together say "not now".
                    Color was = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, dim) * (afford ? 1f : 0.55f);
                    if (!afford) GUI.color = new Color(0.62f, 0.66f, 0.70f, 0.80f * dim);
                    HudSkin.Picture(pic, picture);
                    GUI.color = was;
                }
                // The key that picks this card: a clasp on the frame's top left corner (it sat inside the corner,
                // under the frame's hook: Evidence/Q173_ui_idle).
                var k = new Rect(r.x - 8f * s, r.y - 8f * s, 22f * s, 22f * s);
                HudSkin.Token(k, Dim(sel ? HudSkin.Gold : HudSkin.GlassDeep, dim), Dim(sel ? HudSkin.Ivory : HudSkin.Bronze, dim));
                HudSkin.Label(k, _cardKey[i], f, 13f, Dim(sel ? HudSkin.Ink : HudSkin.Gold, dim), TextAnchor.MiddleCenter, FontStyle.Bold);
                // Name, price, and the line that says what it is for.
                Color ivory = Dim(afford ? HudSkin.Ivory : HudSkin.InkDim, dim);
                HudSkin.Label(new Rect(r.x + 96f * s, r.y + 7f * s, r.width - 168f * s, 26f * s), g.name, f, 17f, ivory, TextAnchor.MiddleLeft, FontStyle.Bold);
                Color price = afford ? HudSkin.Gold : HudSkin.Danger;
                HudSkin.Draw(HudSkin.Icon.Crystal, new Rect(r.xMax - 64f * s, r.y + 12f * s, 16f * s, 16f * s), Dim(price, dim));
                HudSkin.Label(new Rect(r.xMax - 46f * s, r.y + 7f * s, 40f * s, 26f * s), _cardCost[i], f, 17f, Dim(price, dim), TextAnchor.MiddleLeft, FontStyle.Bold);
                HudSkin.Label(new Rect(r.x + 96f * s, r.y + 37f * s, r.width - 110f * s, 22f * s), _cardRole[i], f, 13f, Dim(afford ? HudSkin.Jade : HudSkin.InkMuted, dim));
                HudSkin.Label(new Rect(r.x + 96f * s, r.y + 60f * s, r.width - 110f * s, 22f * s), "拖到空位部署", f, 12f, Dim(HudSkin.InkMuted, dim));
                if (on && HudSkin.Click(r)) Send(CommandType.SelectGuardType, i);
            }
            if (hovered < 0) _hoverCard = -1;
            if (hovered >= 0) DrawCardNote(hovered, _cardRects[hovered]);
        }
        int _hoverCard = -1;              // the card the pointer is on (its tick is played once per arrival)

        static Color Dim(Color c, float k) => new Color(c.r, c.g, c.b, c.a * k);

        // The numbers of a card, in a note above it while the mouse is on the card.
        void DrawCardNote(int i, Rect card)
        {
            Font f = _font;
            float s = HudSkin.S;
            var g = _state.Config.guards[i];
            string line1 = _cardTip[i], line2 = _cardRole[i];
            float w = Mathf.Max(HudSkin.Size(line1, f, 13f).x, HudSkin.Size(line2, f, 13f).x) + 28f * s;
            var r = new Rect(Mathf.Clamp(card.x, 8f * s, Screen.width - w - 8f * s), card.y - 68f * s, w, 60f * s);
            HudSkin.Token(r, HudSkin.GlassDeep, HudSkin.Bronze);
            HudSkin.Label(new Rect(r.x + 14f * s, r.y + 7f * s, r.width - 28f * s, 20f * s), line1, f, 13f, HudSkin.Ivory);
            HudSkin.Label(new Rect(r.x + 14f * s, r.y + 29f * s, r.width - 28f * s, 20f * s), line2, f, 13f, HudSkin.Jade);
        }

        void DrawCards_Q164()
        {
            Font f = _font;
            float s = HudSkin.S;
            // No band across the bottom since 2026-11-26. There used to be one strip of glass from edge to edge "so
            // the cards, the buttons and the hint sit on one surface, and the hint reads over pale stone"; it hid the
            // front of the plaza under the core, and REF04's bottom holds cards and buttons and nothing between them.
            // The cards and the buttons have panels of their own.
            float cw = 208f * s, ch = 96f * s, gap = 10f * s;
            float y = Screen.height - HudBottom + (HudBottom - ch) * 0.5f;
            // The tower's picture stands at the right end of the card, under the price, and the two lines of numbers
            // stop short of it. The card was 240 px with its picture (2026-11-26) and is 216 since 2026-11-27: the
            // three cards then end at x = 684, clear of the core's plinth, which begins at about x = 700 with the
            // camera of that day (Evidence/Cam11_Q104). Without a picture the card is the old 208 px one.
            float cardX = 16f * s;
            if (_cardsOf != _state.Config) BuildCardTexts();
            if (_cardRects == null || _cardRects.Length != _state.Config.guards.Length) _cardRects = new Rect[_state.Config.guards.Length];
            for (int i = 0; i < _state.Config.guards.Length; i++)
            {
                var g = _state.Config.guards[i];
                bool sel = i == _state.SelectedGuardType || (DragActive && _dragType == i), afford = _state.Crystals >= g.cost;
                Texture2D picture = HudSkin.TowerPicture(g.id);
                float width = picture != null ? 216f * s : cw;
                var r = new Rect(cardX, y, width, ch);
                _cardRects[i] = r;              // where a drag can start (BattleController.Drag.cs)
                cardX += width + gap;
                HudSkin.Panel(r, afford ? HudSkin.Glass : HudSkin.GlassDeep, sel ? HudSkin.Gold : (Color?)null);
                // The key that picks this card.
                var k = new Rect(r.x + 8f * s, r.y + 8f * s, 20f * s, 20f * s);
                HudSkin.Shape(k, sel ? HudSkin.Gold : HudSkin.GlassLight);
                HudSkin.Label(k, _cardKey[i], f, 13f, HudSkin.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                HudSkin.Label(new Rect(r.x + 34f * s, r.y + 6f * s, r.width - 140f * s, 24f * s), g.name, f, 17f, HudSkin.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                // The price; red says "you cannot afford this", the number says by how much.
                Color price = afford ? HudSkin.Gold : HudSkin.Danger;
                HudSkin.Draw(HudSkin.Icon.Crystal, new Rect(r.xMax - 66f * s, r.y + 10f * s, 16f * s, 16f * s), price);
                HudSkin.Label(new Rect(r.xMax - 48f * s, r.y + 6f * s, 42f * s, 24f * s), _cardCost[i], f, 17f, price, TextAnchor.MiddleLeft, FontStyle.Bold);
                float text = picture != null ? 140f * s : r.width - 24f * s;
                HudSkin.Label(new Rect(r.x + 12f * s, r.y + 36f * s, text, 22f * s), _cardStats[i], f, 13f, HudSkin.InkDim);
                HudSkin.Label(new Rect(r.x + 12f * s, r.y + 61f * s, text, 22f * s), _cardRole[i], f, 13f, HudSkin.Jade);
                if (picture != null)
                {
                    // A dimmed picture on a card the player cannot afford, as the card's glass is dimmed.
                    Color was = GUI.color;
                    GUI.color = afford ? Color.white : new Color(1f, 1f, 1f, 0.45f);
                    HudSkin.Picture(new Rect(r.xMax - 76f * s, r.y + 27f * s, 68f * s, 68f * s), picture);
                    GUI.color = was;
                }
                if (HudSkin.Click(r)) Send(CommandType.SelectGuardType, i);
            }
        }

        /// <summary>
        /// What a guard is for, in the rules' own numbers: the reason to pick it over the other two. One line that
        /// fits on the card beside the tower's picture (about ten full-width characters). Since 2026-11-27 it names
        /// what is new in each role: the piercer's bolt goes on through the next unit, the frost's chill spreads.
        /// </summary>
        string RoleOf(GuardDef g)
        {
            var c = _state.Config;
            if (g.aoeRadius > 0f) return "范围伤害，半径 " + g.aoeRadius;
            if (g.armorIgnoredFraction > 0f)
                return c.piercerPierce > 1
                    ? "贯穿 " + c.piercerPierce + " 人 · 破甲 " + Mathf.RoundToInt(g.armorIgnoredFraction * 100f) + "%"
                    : "无视 " + Mathf.RoundToInt(g.armorIgnoredFraction * 100f) + "% 护甲";
            if (g.slowFraction > 0f)
                return c.frostSplash > 0f
                    ? "一片减速 " + Mathf.RoundToInt((1f - g.slowFraction) * 100f) + "% · " + g.slowDurationS + " 秒"
                    : "减速 " + Mathf.RoundToInt((1f - g.slowFraction) * 100f) + "%，持续 " + g.slowDurationS + " 秒";
            return "";
        }

        void DrawActions()
        {
            if (_state.Result != RunResult.Running) return;
            Font f = _font;
            float s = HudSkin.S;
            float bw = 224f * s, bh = 38f * s;
            float x = Screen.width - 16f * s - bw, y = Screen.height - HudBottom + (HudBottom - bh) * 0.5f;
            bool placing = _state.Phase == RunPhase.Prep || (_state.CanBuild && _state.PendingSlot >= 0);
            if (placing)
            {
                // In a wave the same two buttons serve a placement that is waiting (a pad picked, a guard dragged and
                // let go on a pad that needs the confirm); otherwise a wave shows the rift's buttons.
                if (_state.PendingSlot >= 0)
                {
                    if (HudSkin.Button(new Rect(x - bw - 10f * s, y, bw, bh), "取消", f, 16f, false, true, "Esc")) Send(CommandType.CancelSelection);
                    if (HudSkin.Button(new Rect(x, y, bw, bh), "确认部署", f, 16f, true, true, "Enter")) Send(CommandType.ConfirmPlacement);
                }
                else if (_state.Phase == RunPhase.Prep)
                {
                    if (HudSkin.Button(new Rect(x, y, bw, bh), _state.BossPending ? "开始决战" : "开始潮汐", f, 16f, true, true, "Space")) Send(CommandType.BeginWave);
                }
            }
            if (!placing)
            {
                bool ready = _state.RiftEntryPreview >= 0 && _state.RiftExitPreview >= 0 &&
                             _state.IsLinkAllowed(_state.RiftEntryPreview, _state.RiftExitPreview) && !_state.LinkActive;
                bool seal = _state.SealRiftBlockReason() == null;
                if (HudSkin.Button(new Rect(x, y, bw, bh), seal ? "封门护核" : "开启裂隙", f, 16f, ready || seal, ready || seal, "R")) TryActivateRift();
                if (HudSkin.Button(new Rect(x - bw - 10f * s, y, bw, bh), "清除选择", f, 16f, false, true, "右键")) Send(CommandType.CancelSelection);
            }
        }

        // Under the top bar at the right (REF04's "战局信息"): how many enemies are on each lane, how many
        // guards stand, what the core is doing and what the link is doing. All counted from the rules' state, nothing
        // estimated. Drawn again on 2026-11-29 as a readout of the skin: a lane to a row, its colour as a thin bar and
        // its count in gold (red, on a red wash, while there is anything on it), a rule, and then a line each for the
        // guards, the core and the rift, with a small seal of their own. (Before: four flat lines on a plate.)
        void DrawInfoPanel()
        {
            _infoRect = new Rect();
            if (_state.Result != RunResult.Running) return;
            Font f = _font;
            float s = HudSkin.S;
            var laneEnemies = _laneCount;
            laneEnemies[0] = laneEnemies[1] = laneEnemies[2] = 0;
            foreach (var e in _state.Enemies) if (e.lane >= 0 && e.lane < 3) laneEnemies[e.lane]++;
            int guards = 0;
            foreach (var g in _state.Guards) if (g != null && g.alive) guards++;
            bool open = _state.LinkActive, ready = open || _state.Time >= _state.LinkReadyAt;
            int seconds = open ? Mathf.CeilToInt(Mathf.Max(0f, _state.LinkActiveUntil - _state.Time)) : Mathf.CeilToInt(Mathf.Max(0f, _state.LinkReadyAt - _state.Time));
            if (_mLinkLine.Stale(open ? 2 : ready ? 1 : 0, seconds))
                _mLinkLine.Text = open ? "开启 · 剩 " + seconds + " 秒" : ready ? "可以联结" : "冷却 " + seconds + " 秒";
            // The core's own attack: what it is doing right now (CoreStatus, BattleController.Core.cs). Its line
            // begins with the core's name, which the row says for it.
            CoreStatus();
            string coreLine = _mCoreLine.Text;
            int colon = coreLine.IndexOf('：');
            if (colon >= 0 && colon < coreLine.Length - 1) coreLine = coreLine.Substring(colon + 1);

            float w = 224f * s, h = 206f * s;
            var r = new Rect(Screen.width - 16f * s - w, HudTop + 12f * s, w, h);
            HudSkin.Panel(r, HudSkin.Glass);
            HudSkin.Label(new Rect(r.x + 14f * s, r.y + 9f * s, r.width - 28f * s, 22f * s), "战局", f, 15f, HudSkin.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            for (int l = 0; l < 3; l++)
            {
                int n = laneEnemies[l];
                var row = new Rect(r.x + 10f * s, r.y + (38f + l * 25f) * s, r.width - 20f * s, 22f * s);
                if (n > 0) HudSkin.Shape(row, new Color(HudSkin.Danger.r, HudSkin.Danger.g, HudSkin.Danger.b, 0.13f));
                // The lane's colour as a thin bar (flat: thinner than a shape).
                HudDraw.Fill(new Rect(row.x + 4f * s, row.y + 4f * s, 4f * s, row.height - 8f * s), LaneColor(l));
                HudSkin.Label(new Rect(row.x + 14f * s, row.y, 80f * s, row.height), LaneTitles[l], f, 14f, HudSkin.InkDim);
                HudSkin.Draw(HudSkin.Icon.Enemy, new Rect(row.xMax - 62f * s, row.y + 3f * s, 16f * s, 16f * s), n > 0 ? HudSkin.Danger : HudSkin.InkMuted);
                if (_mLanes[l].Stale(n)) _mLanes[l].Text = n.ToString();
                HudSkin.Label(new Rect(row.xMax - 44f * s, row.y, 44f * s, row.height), _mLanes[l].Text, f, 16f, n > 0 ? HudSkin.Danger : HudSkin.Ivory, TextAnchor.MiddleRight, FontStyle.Bold);
            }
            Color rule = new Color(HudSkin.Gold.r, HudSkin.Gold.g, HudSkin.Gold.b, 0.32f);
            HudDraw.Fill(new Rect(r.x + 14f * s, r.y + 116f * s, r.width - 28f * s, 1f * s), rule);
            if (_mGuards.Stale(guards, _state.Guards.Length)) _mGuards.Text = guards + " / " + _state.Guards.Length;
            InfoRow(new Rect(r.x + 10f * s, r.y + 124f * s, r.width - 20f * s, 24f * s), HudSkin.Icon.Guard, "守卫", _mGuards.Text, HudSkin.Gold, s, f);
            InfoRow(new Rect(r.x + 10f * s, r.y + 150f * s, r.width - 20f * s, 24f * s), HudSkin.Icon.Core, "界核", coreLine,
                _coreLineInk == HudSkin.InkDim ? HudSkin.Ivory : _coreLineInk, s, f);
            InfoRow(new Rect(r.x + 10f * s, r.y + 176f * s, r.width - 20f * s, 24f * s), HudSkin.Icon.Rift, "裂隙", _mLinkLine.Text,
                open ? HudSkin.Jade : ready ? HudSkin.Ivory : HudSkin.Amber, s, f);
            _infoRect = r;
        }

        // A line of the readout above: the thing's seal (its small picture) in the colour of what it says, its name in
        // dim ivory, and what it is doing at the right end in `ink`.
        static void InfoRow(Rect row, HudSkin.Icon icon, string name, string value, Color ink, float s, Font f)
        {
            Color seal = new Color(ink.r, ink.g, ink.b, 0.18f);
            HudSkin.Shape(new Rect(row.x + 2f * s, row.y + 3f * s, 18f * s, 18f * s), seal);
            HudSkin.Draw(icon, new Rect(row.x + 3f * s, row.y + 4f * s, 16f * s, 16f * s), ink);
            HudSkin.Label(new Rect(row.x + 26f * s, row.y, 52f * s, row.height), name, f, 14f, HudSkin.InkDim);
            HudSkin.Label(row, value, f, 14f, ink, TextAnchor.MiddleRight);
        }

        // The hint line between the cards and the buttons draws nothing since 2026-11-27. It stood on a plate in
        // the one stretch of the bottom that the cards and the buttons leave free, and that is exactly where the
        // core's plinth reaches the bottom edge with the camera of that day (Evidence/Cam10_Q103/cam2.png: the plate
        // on the plinth). What it said is on the title's second line now (DrawTopBar), and the keys are on the
        // buttons and the cards as before. The method and its panel number stay, so that the columns of the frame
        // phases (-bsPerf) keep their meaning.
        void DrawHintBar()
        {
            // Since 2026-11-29 it says one thing, at the right end of the free stretch (clear of the core's plinth, before
            // the buttons): how to get the default view back, while the camera is away from it (TacticalCamera).
            if (_camRig == null || _camRig.AtHome || _state.Result != RunResult.Running || _upgrade.IsOpen) return;
            Font f = _font;
            float s = HudSkin.S;
            const string text = "视角已移动   F 复位";
            Vector2 size = HudSkin.Size(text, f, 13f);
            float w = size.x + 30f * s, h = 30f * s;
            float right = Screen.width - 16f * s - 224f * s - 10f * s - 224f * s - 10f * s;   // left of the two buttons of the bottom right
            var r = new Rect(right - w, Screen.height - HudBottom + (HudBottom - h) * 0.5f, w, h);
            HudSkin.Token(r, HudSkin.Glass, HudSkin.Bronze);
            HudSkin.Label(r, text, f, 13f, HudSkin.InkDim, TextAnchor.MiddleCenter);
            if (HudSkin.Click(r)) _camRig.Reset();
        }

        // The ring under an attacking enemy fills up over its wind-up. The rules decide how long that is.
        void QueueTelegraphs()
        {
            foreach (var kv in _rigs)
            {
                var v = kv.Value;
                if (v.windup <= 0f || v.DeathStarted || v.Hidden || v.go == null) continue;
                _fx.Telegraph(v.Position, TelegraphR * _enemyScale, v.windup, BattleFx.Warn);
            }
            // The pad before the core while the core hides it (2026-11-29, BattleController.Pad.cs): a ring over the
            // core, so that the pad is seen to be there and free. While it is hovered its disc and range are shown instead.
            if (!XrayOff && PadHidden && CorePadFree && _previewSlot != CorePad)
                _fx.Telegraph(TowerPos(CorePad) + Vector3.up * 0.1f, 2.5f, 1f, new Color(BattleFx.Teal.r, BattleFx.Teal.g, BattleFx.Teal.b, 0.46f), 3f * HudSkin.S);
        }

        // The range ring of the guard being placed (Update: BattleFx draws rings once per frame).
        void QueuePreviewRing()
        {
            if (_previewSlot < 0) return;
            var g = _state.Config.guards[DragActive ? _dragType : _state.SelectedGuardType];
            Vector3 pos = WorldMap.ToWorld(Battlefield.Slots[_previewSlot].pos, WorldMap.SlotHeight(_previewSlot) + 0.08f);
            _fx.Telegraph(pos, g.range * WorldMap.S, 1f, _previewValid && _state.Crystals >= g.cost ? BattleFx.Teal : BattleFx.Harm);
        }

        void DrawEnemyBars()
        {
            foreach (var kv in _rigs)
            {
                var v = kv.Value;
                if (v.DeathStarted || v.Hidden || v.go == null) continue;
                Vector3 sp = _cam.WorldToScreenPoint(v.BarPoint);
                if (sp.z < 0f) continue;
                float gy = Screen.height - sp.y;
                // Life bar; while the unit is charging an attack its frame turns orange and a charge bar fills below.
                // 断界将's life is on the top bar (DrawBossBar): over the field it has the charge bar only, which
                // is where the eye is when a blow is coming (a wide bar of its own stood across the roads:
                // Evidence/Q113_bossb/bosscore.png).
                bool boss = v.look.boss;
                if (boss)
                {
                    if (v.windup > 0f)
                    {
                        HudDraw.Frame(new Rect(sp.x - 29f, gy - 6f, 58f, 14f), BattleFx.Warn, 2f);
                        HudDraw.Fill(new Rect(sp.x - 25f, gy + 6f, 50f * v.windup, 3f), BattleFx.Warn);
                    }
                    continue;
                }
                // A unit at full life that nobody has touched and that is not slowed shows no bar (2026-11-29): a bar over
                // every unit at every moment was a row of green dashes over the roads that told nothing. The bar comes
                // when there is something to read: life lost, a blow just taken, frost on it, a blow being wound up.
                if (!CardsOld && v.hpFrac >= 0.995f && v.windup <= 0f && !v.slowed && !v.HurtRecently) continue;
                float k = HudSkin.S;
                float hw = 24f * k, hh = 3f * k;
                var bar = new Rect(sp.x - hw, gy - 1.5f * k, 2f * hw, 2f * hh);
                if (v.windup > 0f) HudDraw.Frame(new Rect(bar.x - 4f * k, bar.y - 4f * k, bar.width + 8f * k, bar.height + 8f * k), BattleFx.Warn, 1.5f);
                // The backing is a rounded dark plate with a bronze hairline; the life is green to red, ice while slowed.
                HudSkin.Shape(new Rect(bar.x - 2f * k, bar.y - 2f * k, bar.width + 4f * k, bar.height + 4f * k), new Color(0.03f, 0.08f, 0.09f, 0.72f));
                Color life = Color.Lerp(BattleFx.Harm, BattleFx.Good, v.hpFrac);
                if (v.slowed) life = Color.Lerp(life, new Color(0.60f, 0.86f, 1f), 0.55f);
                HudDraw.Fill(bar, life);
                if (v.windup > 0f) HudDraw.Fill(new Rect(sp.x - hw, gy + 5f * k, (2f * hw) * v.windup, 3f * k), BattleFx.Warn);
            }
        }

        // A guard's life bar sits above its tower once it has been damaged; it flashes white when hit. A guard felled by a spear
        // still in the air is gone from the rules' table but stands: its bar shows the life it had the frame before (barFrac).
        void DrawGuardBars()
        {
            for (int s = 0; s < _state.Guards.Length; s++)
            {
                var g = _state.Guards[s];
                bool kept = Time.time < _guardKeptUntil[s];                     // lost in the rules, standing until the spear arrives
                if ((g == null || !g.alive) && !kept || !_towers.ContainsKey(s)) continue;
                float frac = g != null ? Mathf.Clamp01((g.hp + SpearHeld(s)) / (float)_state.Config.guardMaxHp) : _barFrac[s];
                if (g != null) _barFrac[s] = frac;
                if (frac >= 1f && Time.time > _guardHurtUntil[s]) continue;
                Vector3 sp = _cam.WorldToScreenPoint(TowerPos(s) + Vector3.up * _towerTop[s]);
                if (sp.z < 0f) continue;
                float gy = Screen.height - sp.y;
                if (Time.time < _guardHurtUntil[s] - GuardHurtS + 0.3f) HudDraw.Frame(new Rect(sp.x - 37f, gy - 6f, 74f, 13f), Color.white, 2f);
                HudDraw.Fill(new Rect(sp.x - 34f, gy - 4f, 68f, 8f), new Color(0f, 0f, 0f, 0.65f));
                HudDraw.Fill(new Rect(sp.x - 33f, gy - 3f, 66f * frac, 6f), Color.Lerp(BattleFx.Harm, BattleFx.Good, frac));
            }
        }

        // (The link lines of the wave's chart and the gates' labels are in BattleController.Rift.cs since 2026-11-27.)

        // Where a toast stands (2026-11-30). Until Q192 every toast stood just above the cards, over the core machine:
        // in the fight with 断界将 that is where it comes to, and for the whole time of "断界将狂暴" or "卫从护盾升起"
        // the core and its nearest guard were under the plate (Evidence/Q190_bosswarn/brage.png, Q192_steps/steps_b08.png).
        //   What the battle has to say (the Boss, the core, the rifts, the waves) now stands under the top band: a line
        //   under the life of the Boss while that is shown, over the far scenery and nothing that moves. Under the
        //   banner of a card just taken while that is on show.
        //   Why something was refused stands in the row of the cards, between them and the buttons: next to what the
        //   player is reaching for, over the foot of the plinth and no guard, no pad, no enemy. Where the cards and the
        //   buttons leave no room for it (a narrow window, the hint of the camera there too), it goes back above the cards.
        void DrawToast()
        {
            // (Not while the choice between cards is open: what it has to say ("下一潮的裂隙已重排") is for the
            // prep after it, and it stood over the panel's foot.)
            if (Time.time > _toastUntil || string.IsNullOrEmpty(_toast) || _upgrade.IsOpen) return;
            // Rejection reasons appear here ("晶石不足", "非法通道…"): a deep plate keeps them readable on any ground.
            Font f = _font;
            float s = HudSkin.S;
            Vector2 size = HudSkin.Size(_toast, f, 14f);
            float w = size.x + 32f * s, h = 32f * s;
            float x = Screen.width * 0.5f - w * 0.5f, y = Screen.height - HudBottom - 50f * s;
            if (!ToastOld)
            {
                if (_toastNear)
                {
                    // The right edge of the cards (DrawCards) and the left edge of the two buttons (DrawActions).
                    float left = (14f + _state.Config.guards.Length * 238f + (_state.Config.guards.Length - 1) * 10f) * s + 8f * s;
                    float right = Screen.width - (16f + 224f + 10f + 224f) * s - 8f * s;
                    bool hintThere = _camRig != null && !_camRig.AtHome && _state.Result == RunResult.Running;    // "视角已移动" (DrawHintBar)
                    if (!hintThere && w <= right - left)
                    {
                        x = (left + right) * 0.5f - w * 0.5f;
                        y = Screen.height - HudBottom + (HudBottom - h) * 0.5f;
                    }
                }
                else
                {
                    y = HudTop + 12f * s;
                    float since = Time.unscaledTime - _upgrade.LastTakenAt;                    // DrawTakenBanner
                    if (_upgrade.LastTaken != null && since >= 0f && since <= TakenShowS) y += 74f * s;
                }
            }
            var r = new Rect(x, y, w, h);
            Color toastInk = _toastInk ?? HudSkin.Amber;
            HudSkin.Token(r, HudSkin.GlassDeep, toastInk);
            HudSkin.Label(new Rect(r.x, r.y + 2f * s, r.width, r.height - 4f * s), _toast, f, 14f, toastInk, TextAnchor.MiddleCenter);
        }

        // The banner of a card taken (2026-11-29). The choice panel goes at once - the rules have the card, and nothing
        // of the interface holds them up - and what the player is left with is this: the card's seal, "已获得强化"
        // and its name, for TakenShowS seconds. It comes in from under the top band and fades at the end (only fades,
        // with "reduce motion"). Drawn after the toast - which stands under it while it is on show (DrawToast) - and
        // it takes no clicks; nothing else is laid out around it.
        const float TakenShowS = 2.6f;
        void OnUpgradeTaken() { Snd("upgrade_take"); }
        void DrawTakenBanner()
        {
            var card = _upgrade.LastTaken;
            if (card == null) return;
            float since = Time.unscaledTime - _upgrade.LastTakenAt;
            if (since < 0f || since > TakenShowS) return;
            bool still = DisplaySetup.Data != null && DisplaySetup.Data.reduceMotion;
            float into = still ? 1f : Mathf.Clamp01(since / 0.25f), outOf = Mathf.Clamp01((TakenShowS - since) / 0.45f);
            float a = Mathf.Min(into, outOf);
            if (a <= 0f) return;
            float s = HudSkin.S;
            Font f = _font;
            string school = GameState.UpgradeFamily(card.id);
            Color schoolColor = UpgradePanel.SchoolColor(school);
            float nw = HudSkin.Size(card.name, f, 21f, FontStyle.Bold).x, cw = HudSkin.Size("已获得强化", f, 11f).x;
            float sw = HudSkin.Size(school, f, 12.5f, FontStyle.Bold).x + 20f * s;
            float w = 76f * s + Mathf.Max(nw, cw + 8f * s + sw) + 30f * s, h = 66f * s;
            float x = Screen.width * 0.5f - w * 0.5f, y = HudTop + 12f * s - (1f - into) * 14f * s;
            var r = new Rect(x, y, w, h);
            float fadeWas = HudSkin.Fade;
            HudSkin.Fade = fadeWas * a;
            HudTheme.Stretch(HudTheme.Glow, new Rect(r.x - 20f * s, r.y - 20f * s, r.width + 40f * s, r.height + 40f * s),
                new Color(HudSkin.Gold.r, HudSkin.Gold.g, HudSkin.Gold.b, 0.16f * (still ? 1f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f))));
            HudSkin.Token(r, HudSkin.Glass, HudSkin.Gold);
            var m = new Rect(r.x + 10f * s, r.y + 8f * s, 50f * s, 50f * s);
            HudSkin.Token(m, Color.Lerp(HudSkin.GlassDeep, schoolColor, 0.20f), schoolColor);
            string[] keys = UpgradePanel.PicturesOf(card.id);
            // The pictures are laid out for a medallion of 100 (interface) pixels: the seal here is half of one.
            var cx = new Vector2(m.center.x, m.center.y);
            if (!UpgradePanel.MedallionPictures(new Rect(cx.x - 50f * s * 0.5f, cx.y - 50f * s * 0.5f, 100f * s * 0.5f, 100f * s * 0.5f), keys, s * 0.5f))
                HudSkin.Label(m, school.Substring(0, 1), f, 28f, schoolColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            float tx = r.x + 72f * s;
            HudSkin.Label(new Rect(tx, r.y + 9f * s, cw + 4f * s, 16f * s), "已获得强化", f, 11f, HudSkin.InkMuted);
            var chip = new Rect(tx + cw + 8f * s, r.y + 8f * s, sw, 18f * s);
            HudSkin.Shape(chip, new Color(schoolColor.r, schoolColor.g, schoolColor.b, 0.16f));
            HudSkin.Label(chip, school, f, 12.5f, schoolColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudSkin.Label(new Rect(tx - 2f * s, r.y + 25f * s, nw + 4f * s, 34f * s), card.name, f, 21f, HudSkin.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            HudSkin.Fade = fadeWas;
        }

        // A glass panel of the skin: the silk, the bronze edge, the gold hairline and its corner hooks (HudTheme).
        // (Until 2026-11-29 a deep plate with four gold diamonds set on its corners, on top of the frame.)
        static void Panel(Rect r)
        {
            HudSkin.Panel(r, HudSkin.Glass);
        }

        // The battle is still on the screen behind a result or a pause, but dimmed, as on REF05 (a shade towards teal,
        // so that the dim belongs to the skin's colours).
        static void Dim()
        {
            HudDraw.Fill(new Rect(0f, 0f, Screen.width, Screen.height), HudSkin.Srgb(0.02f, 0.05f, 0.06f, 0.50f));
        }

        // The result with the run's real numbers, all counted from the rules' event log. On the right, since
        // 2026-11-26, what those numbers say about the decisions in the run (Debrief): which guard did the damage,
        // what became of the units a rift carried, where the crystals went, which wave cost the most core.
        // `warm`: drawn once, invisibly, the first time the interface is drawn (OnGUI), with a sample debrief and
        // a button that cannot be pressed. What a panel costs the first time it is drawn used to land on the frame
        // it opened with: about 5 ms for this one (Docs/VERIFICATION_LOG.md 9.36).
        void DrawResult(bool warm = false)
        {
            Font f = _font;
            float s = HudSkin.S;
            bool win = warm || _state.Result == RunResult.Victory;
            long began = _noteSlow && !warm && _debrief == null ? Now() : 0;
            long t0 = began != 0 ? Now() : 0;
            Debrief d = warm ? SampleDebrief() : (_debrief ?? (_debrief = LiveDebrief()));
            if (began != 0) _debriefLiveUs = UsF(Now() - t0);
            string[] lines =
            {
                // A run that went on to the Boss did not stop at the table's last wave (GameState.CheckWaveSettle).
                _state.BossBattle ? "进行到" : "进行到的潮次", _state.BossBattle ? (_state.Result == RunResult.Victory ? "决战（断界将已击败）" : "决战") : _state.WaveIndex + " / " + _state.Config.waves.Length,
                "击败敌人", _state.Log.CountType(RuleEvent.EnemyKilled).ToString(),
                "其中界核亲手击杀", d.Kills[4].ToString(),
                "界核生命", _state.CoreHp + " / " + _state.Config.coreHp,
                "开启裂隙", d.Activations + " 次",
                "因此改道的敌人", d.Redirected.ToString(),
                "守卫损毁", d.GuardsLost.ToString(),
                "用时", _state.Time.ToString("0") + " 秒",
            };
            int rows = lines.Length / 2;
            float w = 900f * s, h = 470f * s;   // 470 since 2026-11-27: one line more, the cards taken
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            Dim();
            Panel(r);
            string title = win ? "守住了" : _state.Result == RunResult.Defeat ? "核心失守" : "已中止";
            HudSkin.Label(new Rect(r.x, r.y + 18f * s, r.width, 44f * s), title, f, 30f, win ? HudSkin.Good : HudSkin.Danger, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudSkin.Label(new Rect(r.x + 20f * s, r.y + 62f * s, r.width - 40f * s, 26f * s), Localize(warm ? "all waves" : _state.ResultReason), f, 14f, HudSkin.InkDim, TextAnchor.MiddleCenter);
            for (int i = 0; i < rows; i++)
            {
                var row = new Rect(r.x + 50f * s, r.y + (98f + i * 27f) * s, 370f * s, 24f * s);
                HudSkin.Label(row, lines[2 * i], f, 15f, HudSkin.InkDim);
                HudSkin.Label(row, lines[2 * i + 1], f, 16f, HudSkin.Gold, TextAnchor.MiddleRight, FontStyle.Bold);
            }

            // ---- what the decisions did
            float rx = r.x + 480f * s, rw = 400f * s;
            HudSkin.Label(new Rect(rx, r.y + 98f * s, rw, 24f * s), "伤害来自哪里", f, 14f, HudSkin.InkDim);
            // The three guards and, apart from them, the core's own bolts (row 4 of the count).
            float typed = d.Damage[0] + d.Damage[1] + d.Damage[2] + d.Damage[4];
            for (int g = 0; g < 4; g++)
            {
                // row 3 is the core's own bolts: the fifth figure of the count (the fourth is splash and chains)
                float damage = g == 3 ? d.Damage[4] : d.Damage[g];
                float share = typed > 0f ? damage / typed : 0f;
                float ly = r.y + (126f + g * 28f) * s;
                var bar = new Rect(rx + 86f * s, ly + 8f * s, 140f * s, 9f * s);
                // Each in its own colour, the one its shots are: the bolt jade, the piercer gold, the frost ice, the core green.
                Color ink = g == 0 ? HudSkin.Jade : g == 1 ? HudSkin.Gold : g == 2 ? HudSkin.Srgb(0.52f, 0.86f, 1f) : HudSkin.Srgb(0.62f, 0.96f, 0.60f);
                HudSkin.Shape(bar, HudSkin.Srgb(0f, 0f, 0f, 0.34f));
                HudSkin.Shape(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * share), bar.height), ink);
                HudSkin.Label(new Rect(rx, ly, 82f * s, 24f * s), g == 3 ? "界核" : _state.Config.guards[g].name, f, 15f, HudSkin.Ink);
                if (typed > 0f)
                    HudSkin.Label(new Rect(rx + 236f * s, ly, rw - 236f * s, 24f * s), Mathf.RoundToInt(100f * share) + "%  ·  击杀 " + d.Kills[g == 3 ? 4 : g], f, 14f, HudSkin.Gold, TextAnchor.MiddleRight);
            }
            int y0 = 126 + 4 * 28;
            if (typed <= 0f)
                HudSkin.Label(new Rect(rx, r.y + y0 * s, rw, 24f * s), "这一局没有守卫造成伤害", f, 14f, HudSkin.Danger);
            else if (d.Damage[3] > 0f)
                HudSkin.Label(new Rect(rx, r.y + y0 * s, rw, 24f * s),
                    "另有 " + Mathf.RoundToInt(100f * d.Damage[3] / (typed + d.Damage[3])) + "% 来自溅射和连锁", f, 13f, HudSkin.InkMuted);

            int y = y0 + 34;
            string rift = d.Activations == 0 ? "没有开过裂隙"
                : d.Redirected == 0 ? "裂隙开了 " + d.Activations + " 次，没有送走敌人"
                : "裂隙送走了 " + d.Redirected + " 个敌人：" + d.RedirectedKilled + " 个随后被击败，" + d.RedirectedLeaked + " 个走到了核心";
            HudSkin.Label(new Rect(rx, r.y + y * s, rw, 24f * s), rift, f, 14f, d.Redirected > 0 && d.RedirectedLeaked == 0 ? HudSkin.Good : HudSkin.Ink);
            y += 30;
            // By conservation: what came in is what is left plus what was spent, less what the run began with.
            string crystals = "晶石：收入 " + d.CrystalsEarned + "，花掉 " + d.CrystalsSpent + "，剩下 " + d.CrystalsEnd;
            HudSkin.Label(new Rect(rx, r.y + y * s, rw, 24f * s), crystals, f, 14f, HudSkin.Ink);
            y += 30;
            if (d.WorstLoss > 0)
                HudSkin.Label(new Rect(rx, r.y + y * s, rw, 24f * s), "核心掉得最多的是第 " + d.WorstWave + " 潮：−" + d.WorstLoss, f, 14f, HudSkin.Amber);
            y += 30;
            // what the run made of its choices between the waves (nothing when the number set has them off)
            if (_state.Config.upgradesEnabled)
                HudSkin.Label(new Rect(rx, r.y + y * s, rw, 24f * s), d.Upgrades, f, 14f, HudSkin.Ink);

            var b = new Rect(r.x + r.width * 0.5f - 130f * s, r.yMax - 56f * s, 260f * s, 40f * s);
            if (HudSkin.Button(b, "再来一局", f, 16f, true, !warm)) NewRun();
            if (began != 0)
            {
                _resultFirstUs = UsF(Now() - began);
                if (_noteSlow && !_debriefChecked) { _debriefChecked = true; Invoke("CheckDebrief", 1.5f); }   // off the frame being measured
            }
        }

        // ---------------- the debrief: counted as the events arrive ----------------
        // The figures of the result panel used to be counted from the whole event log when the panel was first
        // drawn. They are counted now as each event is read (Tally, called by ProcessEvents), and the panel takes the
        // finished count (LiveDebrief), which does no work of its own. BuildDebrief, the count from the whole log,
        // is kept as the reference: in a run with a shot folder the two are compared figure by figure 1.5 s after
        // the result (CheckDebrief) and the outcome is written to the log.
        Debrief _debrief;
        int _crystalsAtStart;   // the balance a run opens with: what came in during it is found from it
        Debrief _tally;         // the running count
        Dictionary<int, int> _lastHitBy = new Dictionary<int, int>();   // enemy -> the guard type that hit it last
        HashSet<int> _carried = new HashSet<int>();                     // enemies a rift has carried
        int _coreLeft;          // core life after the last CoreHit read
        bool _debriefChecked;
        int _warmPasses;                  // the two passes of the opening frame in which the panels were drawn invisibly
        bool _firstFrameKept;
        float _warmUs;                     // what that took (both passes of the opening frame)
        float _debriefLiveUs, _resultFirstUs, _debriefReferenceUs;   // for the notes of a measurement

        /// <summary>What the event log of a finished run says about the decisions in it. Presentation: rule state is only read.</summary>
        sealed class Debrief
        {
            // by what hit the unit: [0..2] the three guard types, [3] splash, synergy and chain hits, which name no
            // guard, [4] the core's own bolts (2026-11-27): the core's share is counted apart, never as a guard's
            public float[] Damage = new float[5];
            public int[] Kills = new int[5];          // credited to what hit the unit last
            public int Activations, Redirected, RedirectedKilled, RedirectedLeaked, GuardsLost;
            public int CrystalsEarned, CrystalsSpent, CrystalsEnd;
            public int[] CoreAtWaveStart = new int[16];
            public int WorstWave, WorstLoss;
            public string Upgrades;                 // the cards taken in the run (read from the state in both counts)
        }

        // The cards taken in the run, for the result panel. Read from the state, not from the events, in both counts
        // of the debrief: the same reading cannot disagree with itself.
        string UpgradesHeld()
        {
            var sb = new System.Text.StringBuilder("强化：");
            int n = 0;
            for (int id = 1; id < GameState.UpgradeNames.Length; id++)
                if (_state.HasUpgrade(id)) { if (n++ > 0) sb.Append('、'); sb.Append(GameState.UpgradeNames[id]); }
            if (n == 0) sb.Append("没有");
            return sb.ToString();
        }

        // Every name, for the invisible first drawing of the result panel: its glyphs are made there, not on the
        // frame the panel opens with.
        static readonly string SampleUpgrades = "强化：" + string.Join("、", System.Linq.Enumerable.Skip(GameState.UpgradeNames, 1));

        Debrief BuildDebrief()
        {
            var d = new Debrief();
            var lastHit = new Dictionary<int, int>();
            var carried = new HashSet<int>();
            int core = _state.Config.coreHp;
            var ev = _state.Log.Events;
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                string p = e.payload ?? "";
                switch (e.type)
                {
                    case RuleEvent.GuardHit:
                    {
                        int type = Parse(p, "guard=");
                        float dmg = Num(p, "dmg=");
                        if (dmg < 0f) break;
                        int by = p.StartsWith("core ->", System.StringComparison.Ordinal) ? 4 : type >= 0 && type < 3 ? type : 3;
                        d.Damage[by] += dmg;
                        int enemy = Parse(p, "enemy=");
                        if (enemy >= 0) lastHit[enemy] = by;
                        break;
                    }
                    case RuleEvent.EnemyKilled:
                    {
                        int enemy = Parse(p, "enemy=");
                        d.Kills[lastHit.TryGetValue(enemy, out var by) ? by : 3]++;
                        if (carried.Contains(enemy)) d.RedirectedKilled++;
                        break;
                    }
                    case RuleEvent.RiftActivated: d.Activations++; break;
                    case RuleEvent.RiftRedirected:
                    {
                        d.Redirected++;
                        int enemy = Parse(p, "enemy=");
                        if (enemy >= 0) carried.Add(enemy);
                        break;
                    }
                    case RuleEvent.CoreHit:
                    {
                        int enemy = Parse(p, "enemy=");
                        if (carried.Contains(enemy)) d.RedirectedLeaked++;
                        int left = Parse(p, "core=");
                        if (left >= 0) core = left;
                        break;
                    }
                    case RuleEvent.GuardDestroyed: d.GuardsLost++; break;
                    case RuleEvent.GuardPlaced: d.CrystalsSpent += Mathf.Max(0, Parse(p, " -")); break;
                    case RuleEvent.WaveStarted:
                    {
                        int wave = Parse(p, "wave ");
                        if (wave >= 0 && wave < d.CoreAtWaveStart.Length) d.CoreAtWaveStart[wave] = core;
                        break;
                    }
                }
            }
            // What came in is found by conservation, not by adding events: rewards, bounties and anything a later
            // rule adds all show up in the balance. (Adding the logged rewards gave 240 where 462 came in.)
            d.CrystalsEnd = _state.Crystals;
            d.CrystalsEarned = d.CrystalsEnd - _crystalsAtStart + d.CrystalsSpent;
            for (int w = 1; w < d.CoreAtWaveStart.Length && d.CoreAtWaveStart[w] > 0; w++)
            {
                int after = w + 1 < d.CoreAtWaveStart.Length && d.CoreAtWaveStart[w + 1] > 0 ? d.CoreAtWaveStart[w + 1] : _state.CoreHp;
                int loss = d.CoreAtWaveStart[w] - after;
                if (loss > d.WorstLoss) { d.WorstLoss = loss; d.WorstWave = w; }
            }
            d.Upgrades = UpgradesHeld();
            return d;
        }

        // ---- the running count: the same reading of the same events as BuildDebrief above ----
        void ResetTally()
        {
            _tally = new Debrief();
            _lastHitBy.Clear();
            _carried.Clear();
            _coreLeft = _state.Config.coreHp;
        }

        void Tally(GameEvent e)
        {
            string p = e.payload ?? "";
            switch (e.type)
            {
                case RuleEvent.GuardHit:
                {
                    int type = Parse(p, "guard=");
                    float dmg = Num(p, "dmg=");
                    if (dmg < 0f) break;
                    int by = p.StartsWith("core ->", System.StringComparison.Ordinal) ? 4 : type >= 0 && type < 3 ? type : 3;
                    _tally.Damage[by] += dmg;
                    int enemy = Parse(p, "enemy=");
                    if (enemy >= 0) _lastHitBy[enemy] = by;
                    break;
                }
                case RuleEvent.EnemyKilled:
                {
                    int enemy = Parse(p, "enemy=");
                    _tally.Kills[_lastHitBy.TryGetValue(enemy, out var by) ? by : 3]++;
                    if (_carried.Contains(enemy)) _tally.RedirectedKilled++;
                    break;
                }
                case RuleEvent.RiftActivated: _tally.Activations++; break;
                case RuleEvent.RiftRedirected:
                {
                    _tally.Redirected++;
                    int enemy = Parse(p, "enemy=");
                    if (enemy >= 0) _carried.Add(enemy);
                    break;
                }
                case RuleEvent.CoreHit:
                {
                    int enemy = Parse(p, "enemy=");
                    if (_carried.Contains(enemy)) _tally.RedirectedLeaked++;
                    int left = Parse(p, "core=");
                    if (left >= 0) _coreLeft = left;
                    break;
                }
                case RuleEvent.GuardDestroyed: _tally.GuardsLost++; break;
                case RuleEvent.GuardPlaced: _tally.CrystalsSpent += Mathf.Max(0, Parse(p, " -")); break;
                case RuleEvent.WaveStarted:
                {
                    int wave = Parse(p, "wave ");
                    if (wave >= 0 && wave < _tally.CoreAtWaveStart.Length) _tally.CoreAtWaveStart[wave] = _coreLeft;
                    break;
                }
            }
        }

        // The finished count for the panel: a copy of the running one, with the three figures that are only known
        // at the end, found exactly as BuildDebrief finds them.
        Debrief LiveDebrief()
        {
            var d = new Debrief
            {
                Damage = (float[])_tally.Damage.Clone(), Kills = (int[])_tally.Kills.Clone(), CoreAtWaveStart = (int[])_tally.CoreAtWaveStart.Clone(),
                Activations = _tally.Activations, Redirected = _tally.Redirected, RedirectedKilled = _tally.RedirectedKilled, RedirectedLeaked = _tally.RedirectedLeaked,
                GuardsLost = _tally.GuardsLost, CrystalsSpent = _tally.CrystalsSpent
            };
            d.CrystalsEnd = _state.Crystals;
            d.CrystalsEarned = d.CrystalsEnd - _crystalsAtStart + d.CrystalsSpent;
            for (int w = 1; w < d.CoreAtWaveStart.Length && d.CoreAtWaveStart[w] > 0; w++)
            {
                int after = w + 1 < d.CoreAtWaveStart.Length && d.CoreAtWaveStart[w + 1] > 0 ? d.CoreAtWaveStart[w + 1] : _state.CoreHp;
                int loss = d.CoreAtWaveStart[w] - after;
                if (loss > d.WorstLoss) { d.WorstLoss = loss; d.WorstWave = w; }
            }
            d.Upgrades = UpgradesHeld();
            return d;
        }

        // Figures with every line of the result panel taken, for the invisible first drawing of it.
        static Debrief SampleDebrief() => new Debrief
        {
            Damage = new[] { 48.5f, 12.25f, 9.6f, 3.4f, 2.1f }, Kills = new[] { 40, 20, 9, 1, 3 },
            Activations = 10, Redirected = 2, RedirectedKilled = 0, RedirectedLeaked = 2, GuardsLost = 1,
            CrystalsEarned = 462, CrystalsSpent = 240, CrystalsEnd = 372,
            CoreAtWaveStart = new[] { 0, 100, 94, 94, 90, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, WorstWave = 1, WorstLoss = 6,
            Upgrades = SampleUpgrades,
        };

        // Evidence (a run with a shot folder): 1.5 s after the result, count the debrief again from the whole log,
        // the way the panel used to, and compare every figure with what the panel shows.
        void CheckDebrief()
        {
            if (_debrief == null) return;
            long t0 = Now();
            var reference = BuildDebrief();
            _debriefReferenceUs = UsF(Now() - t0);
            var live = _debrief;
            var diffs = new List<string>();
            int figures = 0;
            for (int i = 0; i < 5; i++)     // the three guards, splash and chains, and the core's own bolts
            {
                figures += 2;
                if (live.Damage[i] != reference.Damage[i]) diffs.Add("damage[" + i + "] " + live.Damage[i] + " against " + reference.Damage[i]);
                if (live.Kills[i] != reference.Kills[i]) diffs.Add("kills[" + i + "] " + live.Kills[i] + " against " + reference.Kills[i]);
            }
            figures++;
            if (live.Activations != reference.Activations) diffs.Add("activations " + live.Activations + " against " + reference.Activations);
            figures++;
            if (live.Redirected != reference.Redirected) diffs.Add("redirected " + live.Redirected + " against " + reference.Redirected);
            figures++;
            if (live.RedirectedKilled != reference.RedirectedKilled) diffs.Add("redirected killed " + live.RedirectedKilled + " against " + reference.RedirectedKilled);
            figures++;
            if (live.RedirectedLeaked != reference.RedirectedLeaked) diffs.Add("redirected leaked " + live.RedirectedLeaked + " against " + reference.RedirectedLeaked);
            figures++;
            if (live.GuardsLost != reference.GuardsLost) diffs.Add("guards lost " + live.GuardsLost + " against " + reference.GuardsLost);
            figures++;
            if (live.CrystalsEarned != reference.CrystalsEarned) diffs.Add("crystals earned " + live.CrystalsEarned + " against " + reference.CrystalsEarned);
            figures++;
            if (live.CrystalsSpent != reference.CrystalsSpent) diffs.Add("crystals spent " + live.CrystalsSpent + " against " + reference.CrystalsSpent);
            figures++;
            if (live.CrystalsEnd != reference.CrystalsEnd) diffs.Add("crystals left " + live.CrystalsEnd + " against " + reference.CrystalsEnd);
            for (int w = 0; w < live.CoreAtWaveStart.Length; w++)
            {
                figures++;
                if (live.CoreAtWaveStart[w] != reference.CoreAtWaveStart[w]) diffs.Add("core at wave " + w + " " + live.CoreAtWaveStart[w] + " against " + reference.CoreAtWaveStart[w]);
            }
            figures += 2;
            if (live.WorstWave != reference.WorstWave) diffs.Add("worst wave " + live.WorstWave + " against " + reference.WorstWave);
            if (live.WorstLoss != reference.WorstLoss) diffs.Add("worst loss " + live.WorstLoss + " against " + reference.WorstLoss);
            figures++;
            if (live.Upgrades != reference.Upgrades) diffs.Add("upgrades '" + live.Upgrades + "' against '" + reference.Upgrades + "'");
            Debug.Log("[DEBRIEF] counted as the events came against counted from the whole log at the end: " +
                      (diffs.Count == 0 ? "the same, " + figures + " figures" : "DIFFERENT in " + diffs.Count + " of " + figures + ": " + string.Join("; ", diffs)) +
                      " | damage " + string.Join("/", live.Damage) + " kills " + string.Join("/", live.Kills) + " rifts " + live.Activations + " redirected " + live.Redirected +
                      " killed after " + live.RedirectedKilled + " leaked after " + live.RedirectedLeaked + " guards lost " + live.GuardsLost +
                      " crystals earned " + live.CrystalsEarned + " spent " + live.CrystalsSpent + " left " + live.CrystalsEnd +
                      " worst wave " + live.WorstWave + " loss " + live.WorstLoss + " | " + live.Upgrades +
                      " | the running count took " + (long)_debriefLiveUs + " us at the result, the whole log " + (long)_debriefReferenceUs + " us now");
        }

        // `warm`: the invisible first drawing (see DrawResult); its buttons cannot be pressed.
        void DrawPause(bool warm = false)
        {
            Font f = _font;
            float s = HudSkin.S;
            // 236 until 2026-11-26 (the sound line needs its own row); 316 since 2026-11-29 (the settings button).
            float w = 400f * s, h = 316f * s;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f - h * 0.5f, w, h);
            if (!warm) _pauseBox = r;       // while the panel is up, a click outside it reaches nothing (ModalMouse)
            Dim();
            Panel(r);
            HudSkin.Label(new Rect(r.x, r.y + 22f * s, r.width, 44f * s), "已暂停", f, 28f, HudSkin.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            HudSkin.Label(new Rect(r.x + 20f * s, r.y + 70f * s, r.width - 40f * s, 26f * s),
                "第 " + Mathf.Max(1, _state.WaveIndex) + " / " + _state.Config.waves.Length + " 潮    核心 " + _state.CoreHp + "    晶石 " + _state.Crystals,
                f, 14f, HudSkin.InkDim, TextAnchor.MiddleCenter);
            if (HudSkin.Button(new Rect(r.x + 50f * s, r.y + 104f * s, w - 100f * s, 42f * s), "继续", f, 16f, true, !warm, "P")) _paused = false;
            // Settings (2026-11-29): the panel opens over this one; closing it comes back here.
            if (HudSkin.Button(new Rect(r.x + 50f * s, r.y + 152f * s, w - 100f * s, 42f * s), "设置", f, 16f, false, !warm)) { _settings.Open(); Snd("ui_click"); }
            if (HudSkin.Button(new Rect(r.x + 50f * s, r.y + 200f * s, w - 100f * s, 42f * s), "重新开始", f, 16f, false, !warm)) NewRun();
            // Sound (2026-11-26): the key is named here and nowhere else on screen.
            HudSkin.Label(new Rect(r.x + 20f * s, r.y + 254f * s, w - 40f * s, 20f * s), _sound == null ? "这一局没有声音（-bsSound 0）" : "M 键：静音 / 恢复声音",
                f, 12f, HudSkin.InkMuted, TextAnchor.MiddleCenter);
        }
        Rect _pauseBox;

        // While the settings panel or the pause panel is up, a click outside it reaches nothing. Until 2026-11-29 the
        // panels behind (the cards, the buttons of the bottom right) stayed live under the dim: nothing was ever
        // clicked there by hand, but a click could select a card or start a wave under a panel. The pause button of
        // the top bar stays live, so that the game can be resumed from there as before.
        void ModalMouse()
        {
            var e = Event.current;
            if (e.type != UnityEngine.EventType.MouseDown && e.type != UnityEngine.EventType.MouseUp && e.type != UnityEngine.EventType.MouseDrag) return;
            bool settings = _settings.IsOpen, pause = _paused && !settings;
            if (!settings && !pause) return;
            Vector2 m = e.mousePosition;
            if (settings ? _settings.Box.Contains(m) : _pauseBox.Contains(m) || _pauseRect.Contains(m)) return;
            e.Use();
        }

        void HandleClicks()
        {
            var e = Event.current;
            // The right button belongs to the camera while it is held (a drag turns the view, TacticalCamera): whether
            // it was a click is known only when it is let go, and the camera says so then (TakeRightClick).
            bool rightUp = e.type == UnityEngine.EventType.MouseUp && e.button == 1 && _camRig != null;
            if (e.type != UnityEngine.EventType.MouseDown && !rightUp) return;
            if (e.mousePosition.y < HudTop || e.mousePosition.y > Screen.height - HudBottom) return;
            if (_state.Result != RunResult.Running || _paused || _settings.IsOpen) return;
            // A guard is being dragged from its card (BattleController.Drag.cs): the mouse belongs to the drag.
            if (DragActive) { if (e.button == 1) CancelDrag(); return; }
            // The upgrade panel is modal; a click that just hit the pause button, or that lands on one of the two
            // side panels, is not a world click.
            if (_upgrade.IsOpen || _pauseRect.Contains(e.mousePosition) || _riftRect.Contains(e.mousePosition) ||
                _infoRect.Contains(e.mousePosition)) return;

            Vector2 bl = new Vector2(e.mousePosition.x, Screen.height - e.mousePosition.y);
            if (e.button == 1)
            {
                if (_camRig == null || _camRig.TakeRightClick()) Send(CommandType.CancelSelection);
                e.Use();
                return;
            }
            if (e.button != 0) return;

            if (_state.Phase == RunPhase.Prep || _state.CanBuild)
            {
                int slot = PickSlot(bl, PickPx(70f));
                // In a wave a pad and a gate may lie under the same click: the one nearer takes it.
                int node = _state.Phase == RunPhase.Wave ? PickNode(bl, PickPx(70f)) : -1;
                if (node >= 0 && (slot < 0 || ScreenDistance(bl, NodeWorld(node)) <= ScreenDistance(bl, PickPoint(slot)))) slot = -1;
                if (slot >= 0)
                {
                    if (_state.Guards[slot] != null) Toast("该槽位已有守卫", null, true);
                    else Send(CommandType.PreviewPlacement, slot);
                    e.Use();
                    return;
                }
                if (_state.Phase == RunPhase.Prep) return;
            }
            if (_state.Phase == RunPhase.Wave)
            {
                int node = PickNode(bl, PickPx(70f));
                if (node < 0) return;
                if (_state.RiftEntryPreview < 0) Send(CommandType.SelectRiftEntry, node);
                else Send(CommandType.SelectRiftExit, node);
                e.Use();
            }
        }

        /// <summary>
        /// A distance in reference pixels of a 1600 x 900 frame (HudSkin.S) at the home camera, as screen pixels now:
        /// the interface scales with the screen's height, and everything on the field grows when the camera comes
        /// nearer (TacticalCamera). At the reference size and the home view it is the number given.
        /// </summary>
        float PickPx(float atReference) => atReference * HudSkin.S * (_camRig != null ? _camRig.DistanceScale : 1f);

        // A world point's distance from a click, in interface pixels (HandleClicks; both from the bottom left).
        float ScreenDistance(Vector2 bl, Vector3 world)
        {
            Vector3 sp = _cam.WorldToScreenPoint(world);
            return Vector2.Distance(bl, new Vector2(sp.x, sp.y));
        }

        // Short fingerprint of the whole event log: two runs of one seed with the same commands have the same hash.
        static string LogHash(EventLog log)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(log.ToText()));
                var sb = new System.Text.StringBuilder(12);
                for (int i = 0; i < 6; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }

        // ---------------- text ----------------

        // Rules reject reasons are English. Map the ones a player can hit; pass anything else through.
        static string Localize(string r)
        {
            if (string.IsNullOrEmpty(r)) return "";
            // The end of the fight with 断界将 (GameState.TickBoss). Before the lines below: its reasons for the core's
            // fall also contain "core depleted" and "core broken", and would have read as an ordinary wave's.
            if (r.Contains("defeated")) return "断界将已被击败，界核屹立";
            if (r.Contains("under the") && r.Contains("slam")) return "界核在断界将的重击下崩碎";
            if (r.Contains("core broken by the")) return "界核在断界将的戟下崩碎";
            if (r.Contains("occupied")) return "该塔位已有守卫";
            if (r.Contains("slot locked")) return "这个塔位还没有解锁";
            if (r.Contains("crystal")) return "晶石不足";
            if (r.Contains("no building")) return "潮汐中不能部署";
            if (r.Contains("battle")) return "裂隙只能在潮汐中使用";
            if (r.Contains("cooldown")) return "裂隙冷却中";
            if (r.Contains("rift energy")) return "裂能不足";
            if (r.Contains("not an entry gate")) return "联结从外圈的门开始，这是内圈的门";
            if (r.Contains("not an exit gate")) return "联结通到内圈的门，这是外圈的门";
            if (r.Contains("illegal")) return "这一潮没有这条通道";
            if (r.Contains("no placement preview")) return "先点一个塔位";
            if (r.Contains("select entry")) return "请先选择入口";
            if (r.Contains("incomplete")) return "请选择入口和出口";
            if (r.Contains("link already")) return "裂隙通道已开启";
            if (r.Contains("slot out of range")) return "没有这个塔位";
            if (r.Contains("out of range")) return "超出范围";
            if (r.Contains("wave already")) return "潮汐进行中";
            if (r.Contains("all waves")) return "四潮已全部守住";
            if (r.Contains("finished")) return "本局已结束";
            if (r.Contains("no live guard")) return "源塔位没有守卫";
            if (r.Contains("target slot")) return "目标塔位已有守卫";
            if (r.Contains("core depleted")) return "界核在潮汐中被攻破";
            if (r.Contains("all waves cleared")) return "四潮全部守住";
            return r;
        }

        // ---------------- scripted player (only with -bsAuto; every log line and capture is labelled [AUTO]) ----------------

        // The rift gates show what they are to the player right now: idle, picked as an entry or an exit, the ends
        // of a working link, or cooling after use. This reads rule state and writes appearance, nothing else.
        void UpdateGateLooks()
        {
            EnsureGates();
            if (_gates.Length == 0) return;
            bool open = _state.LinkActive, ready = open || _state.Time >= _state.LinkReadyAt;
            for (int i = 0; i < _gates.Length; i++)
            {
                var v = _gates[i];
                if (v == null) continue;
                int n = v.nodeIndex;
                var look = RiftGateView.Look.Idle;
                if (open && (_state.ActiveEntry == n || _state.ActiveExit == n)) look = RiftGateView.Look.Open;
                else if (_state.RiftEntryPreview == n || _state.RiftExitPreview == n) look = RiftGateView.Look.Preview;
                else if (!ready) look = RiftGateView.Look.Cooling;
                // Which way the light runs in the mouth (RiftGateView.Outward): out of the exit of a working link or
                // of a gate picked as an exit; into every other gate.
                bool outward = open ? _state.ActiveExit == n : _state.RiftExitPreview == n;
                v.Set(look, outward);
            }
        }

        void AutoPlay()
        {
            if (_state.Result != RunResult.Running)
            {
                if (_autoDone) return;
                _autoDone = true;
                Debug.Log("[AUTO] RESULT " + _state.Result + " reason=" + _state.ResultReason +
                          " core=" + _state.CoreHp + " waves=" + _state.WaveIndex +
                          " kills=" + _state.Log.CountType(RuleEvent.EnemyKilled) +
                          " hits=" + _hits + " redirects=" + _state.Log.CountType(RuleEvent.RiftRedirected) +
                          " enemyWindups=" + _windups + " enemyHitsOnGuards=" + _guardHits + " spears=" + _spears +
                          " guardsLost=" + _state.Log.CountType(RuleEvent.GuardDestroyed) +
                          " events=" + _state.Log.Count + " loghash=" + LogHash(_state.Log) +
                          " candidate=" + (_candidate ?? "official") +
                          " t=" + _state.Time.ToString("0.0"));
                Debug.Log("[RIGFEET] final speed=" + Time.timeScale.ToString("0.#") + " " + EnemyRig.FeetStats());
                Debug.Log("[BATTLE] fx " + FxReport());
                // Every shot fired in this run must have shown its landing (2026-11-29). An error line, so that the
                // check of a run's log for errors sees it: from Q63 to Q169 the landing effects were silently missing.
                // (Since 2026-11-30 the core's shots are counted too; a shot that is still flying is one with a kind or
                // with a landing effect of its own.)
                int inFlight = 0;
                foreach (var x in _shots) if (x.kind != null || x.onLand != null) inFlight++;
                if (_landFx + inFlight < _firedWeapon)
                    Debug.LogError("[BATTLE] LANDING EFFECTS MISSING: weapon shots fired=" + _firedWeapon + " landed with their effect=" + _landFx + " still in flight=" + inFlight);
                if (_sound != null) _sound.WriteEvents();     // the sounds of the run as a list (a launch with -bsSound dump)
                Debug.Log("[SOUND] " + (_sound != null ? _sound.Status : "off (-bsSound 0)"));
                if (_autoQuit) Application.Quit(0);
                return;
            }

            // Upgrade panel: with an "upgrade" capture scheduled, hold the panel until it exists, then take a card. (The
            // fourth card, before the Boss, is held for a capture of its own: "bosscard".) Since Q151 "upgrade" followed by
            // the number of the wave just cleared (upgrade1, upgrade2, ...) holds that one, so that every choice of a run
            // can be filmed; the gate is "upgrade" as before.
            if (_upgrade.IsOpen)
            {
                string byWave = "upgrade" + _state.WaveIndex;
                if (_shotScript && ((!_state.BossPending && ShotRunner.IsScheduled("upgrade") && !ShotRunner.WasCaptured("upgrade")) ||
                                    (ShotRunner.IsScheduled(byWave) && !ShotRunner.WasCaptured(byWave)))) return;
                if (_upgrade.Forced) { _upgrade.TakeNothing(); return; }   // -bsUpgOffers: the rules did not roll these cards, so none is asked for
                // -bsUpgHold (2026-11-29): the scripted player plays the waves and leaves every choice to the person at
                // the mouse (the real-mouse passes over the choice panel). A launch without a shot folder, so the cards
                // rise in as they do for a player.
                if (ShotRunner.Has("-bsUpgHold")) return;
                if (_shotScript && ShotRunner.IsScheduled("bosscard") && !ShotRunner.WasCaptured("bosscard") && _state.BossPending) return;
                _upgrade.AutoPick();
                return;
            }

            if (_state.Phase == RunPhase.Prep)
            {
                // (2026-11-30) Nothing in a preparation until the clearing of its wave has been READ. The events of a
                // frame are read after its steps (ProcessEvents), and the scripted player steps before each step: in
                // a long frame - a recording, a machine in use - a second step could begin the next wave before the
                // choice between cards had been opened, and the run then went on without one of them
                // (Q184_soundrec: the choice after wave 2 was never taken; the run ended at 251 s with another hash).
                // At the game's own pace this changes nothing: the player already waited for the open choice.
                if (_upgrade.Enabled && _state.WaveIndex >= 1 && _clearedWave != _state.WaveIndex) return;
                // Shot script, the preparation before the Boss: rebuild as the simulator's player does (one guard a
                // second), and hold the field until the "bossprep" capture exists.
                if (_shotScript && _state.BossPending && ShotRunner.IsScheduled("bossprep") && !ShotRunner.WasCaptured("bossprep"))
                {
                    if (_autoBuild != null && _state.PendingSlot < 0 && _state.Time >= _autoRebuildAt) AutoRebuild();
                    return;
                }
                // Shot script, opening prep: keep one placement preview (ghost, confirm and cancel buttons) on
                // screen until the "deployment" capture exists.
                if (_shotScript && ShotRunner.IsScheduled("deployment") && _state.WaveIndex == 0 && !ShotRunner.WasCaptured("deployment"))
                {
                    if (_state.PendingSlot < 0 && _state.Guards[2] == null)
                    {
                        Send(CommandType.SelectGuardType, 0);
                        Send(CommandType.PreviewPlacement, 2);
                    }
                    return;
                }
                // Shot script, opening prep: with a "short" capture scheduled, hold a preview the crystals do not
                // cover (three bolt towers leave 30 of 150; a fourth costs 40) until that capture exists.
                if (_shotScript && ShotRunner.IsScheduled("short") && _state.WaveIndex == 0 && !ShotRunner.WasCaptured("short") &&
                    _state.Guards[2] != null)
                {
                    if (_state.PendingSlot < 0) Send(CommandType.PreviewPlacement, 4);
                    return;
                }
                if (_state.PendingSlot >= 0 && _state.Crystals < _state.Config.guards[_state.SelectedGuardType].cost)
                    Send(CommandType.CancelSelection);   // the held preview after its capture: confirming would be rejected
                if (_noDeploy) { Send(CommandType.BeginWave); return; }   // Defeat path: nothing defends the core
                if (_autoBuild != null) { AutoBuild(); return; }         // -bsAutoBuild: a build written out slot by slot
                // -bsAutoMixed: the first three slots get the three guard types, so the three towers, their
                // kicks and their shots can be seen in one run. Evidence only. Without it the script is exactly
                // what it was (one type selection, then bolts): selecting a type is logged, and the event-log
                // hash of the base script has to stay the same.
                Send(CommandType.SelectGuardType, 0);
                // -bsAutoMixed: the first three guards of the RUN get the three types, so that the three towers, their
                // kicks and their shots can be seen in one run. Evidence only. Without it the script is exactly what it
                // was (one type selection, then bolts): selecting a type is logged, and the event-log hash of the base
                // script has to stay the same. The count is per run, not per prep: with 150 crystals the three were
                // placed in the first prep either way; with 90 (2026-11-27) only a bolt and a piercer are affordable
                // then, and a count per prep would have made every guard after them a bolt.
                for (int s = 0; s < _state.Guards.Length; s++)
                {
                    if (_state.Guards[s] != null || !_state.SlotUnlocked[s]) continue;
                    int type = _mixedTowers && _mixedPlaced < 3 ? _mixedOrder[_mixedPlaced] : 0;
                    if (_state.Crystals < _state.Config.guards[type].cost) break;
                    _mixedPlaced++;
                    if (_mixedTowers) Send(CommandType.SelectGuardType, type);
                    if (Send(CommandType.PreviewPlacement, s)) Send(CommandType.ConfirmPlacement);
                }
                Send(CommandType.BeginWave);
                return;
            }

            // Scripted player and the rift. Without -bsAutoRift it opens the first link the wave allows whenever the
            // rules let it (cooldown and energy permitting): until 2026-11-27 that was always L1 > M2. With
            // -bsAutoRift smart|best it picks the link as the simulator's policies do (PickAutoLink, in
            // BattleController.Rift.cs). Shot script, wave 2: with an "illegal" capture scheduled, show a rejected
            // pair and its reason first: an outer gate and an inner gate on another lane that this wave does not join.
            if (_shotScript && ShotRunner.IsScheduled("illegal") && _state.WaveIndex == 2 && !ShotRunner.WasCaptured("illegal"))
            {
                if (_state.RiftEntryPreview < 0) Send(CommandType.SelectRiftEntry, Battlefield.Entries[0]);
                if (_state.RiftExitPreview < 0)
                    foreach (int closed in Battlefield.Exits)
                        if (Battlefield.IsCrossLane(Battlefield.Entries[0], closed) && !_state.IsLinkAllowed(Battlefield.Entries[0], closed))
                        {
                            Send(CommandType.SelectRiftExit, closed);
                            break;
                        }
                return;
            }
            // During the fight with 断界将 the scripted player fills a pad that a blow emptied (guards may be placed
            // in a wave since 2026-11-28), as the simulator's strategies do (Tools\sim\Strategies.cs, Act): the first
            // free pad of its build, at most once a second of battle time. Only while that fight is on.
            if (_state.BossActive && _autoBuild != null && _state.CanBuild && _state.PendingSlot < 0 && _state.Time >= _autoRebuildAt)
                AutoRebuild();
            bool readyForLink = _state.Phase == RunPhase.Wave && !_state.LinkActive && _state.Time >= _state.LinkReadyAt &&
                                _state.RiftEnergy >= _state.Config.riftCost;
            if (!readyForLink) return;
            // 断界将's escorts first: they are its shield, and a link open at the gate they walk up to takes them
            // off whatever the fire there (LinkForEscorts). Otherwise the link with the largest gain.
            int pick = _autoRift == "smart" ? LinkForEscorts() : -1;
            if (pick < 0) pick = PickAutoLink();
            if (pick < 0) return;
            _state.GetLink(pick, out int linkEntry, out int linkExit);
            // Shot script, first wave: with a "rift" capture scheduled, show the selected link and hold it until
            // that capture exists.
            if (_shotScript && ShotRunner.IsScheduled("rift") && _state.WaveIndex == 1 && !ShotRunner.WasCaptured("rift"))
            {
                if (_state.RiftEntryPreview < 0) Send(CommandType.SelectRiftEntry, linkEntry);
                if (_state.RiftExitPreview < 0) Send(CommandType.SelectRiftExit, linkExit);
                return;
            }
            // Shot script with a capture waiting on the "fxredir" gate: do not open the link the moment it is
            // ready. Wait for a unit about to cross the entry, so that the capture films a unit being carried.
            if (_shotScript && ShotRunner.HasGate("fxredir") && !UnitNearsEntry(linkEntry)) return;
            if (Send(CommandType.SelectRiftEntry, linkEntry) && Send(CommandType.SelectRiftExit, linkExit))
                Send(_state.SealRiftBlockReason() == null ? CommandType.SealRift : CommandType.ActivateRift);
        }

        // -bsAutoBuild "<slot><type>...": the scripted player's build written out slot by slot, in the simulator's
        // notation for a build (Tools\sim\Strategies.cs, "at."): "1p5p2b3b0f4f" is a piercer on slot 1, a piercer on
        // 5, bolts on 2 and 3, frost on 0 and 4. As there, the first entry whose slot is free and whose guard the
        // crystals cover is placed, again until nothing is left; then the wave begins. A build the simulator ran
        // can so be played in the Player. Evidence only; the rules are untouched.
        void AutoBuild()
        {
            const string letters = "bpf";
            for (int n = 0; n < 8; n++)
            {
                bool placed = false;
                for (int i = 0; i + 1 < _autoBuild.Length; i += 2)
                {
                    int slot = _autoBuild[i] - '0', type = letters.IndexOf(_autoBuild[i + 1]);
                    if (slot < 0 || slot >= _state.Guards.Length || type < 0 || _state.Guards[slot] != null || !_state.SlotUnlocked[slot]) continue;
                    if (_state.Crystals < _state.Config.guards[type].cost) continue;
                    if (Send(CommandType.SelectGuardType, type) && Send(CommandType.PreviewPlacement, slot))
                        placed = Send(CommandType.ConfirmPlacement);
                    break;
                }
                if (!placed) { Send(CommandType.BeginWave); return; }
            }
        }

        // One placement out of -bsAutoBuild in the middle of a wave (the fight with 断界将): AutoBuild without its
        // loop and without beginning a wave.
        float _autoRebuildAt;
        void AutoRebuild()
        {
            _autoRebuildAt = _state.Time + 1f;
            const string letters = "bpf";
            for (int i = 0; i + 1 < _autoBuild.Length; i += 2)
            {
                int slot = _autoBuild[i] - '0', type = letters.IndexOf(_autoBuild[i + 1]);
                if (slot < 0 || slot >= _state.Guards.Length || type < 0 || _state.Guards[slot] != null || !_state.SlotUnlocked[slot]) continue;
                if (_state.Crystals < _state.Config.guards[type].cost) continue;
                if (Send(CommandType.SelectGuardType, type) && Send(CommandType.PreviewPlacement, slot)) Send(CommandType.ConfirmPlacement);
                break;
            }
        }

        // ---------------- continuous recording (-bsRecord <fps>, 2026-11-27)
        // From the moment the first wave begins to -bsRecordTail seconds (three by default) after the result, the game view
        // with its interface is kept as a JPEG every 1/fps seconds of real time in <shot dir>/frames/f000001.jpg, ... . It is
        // what the Player renders (ScreenCapture), so it does not depend on what stands in front of its window on the desktop.
        // frames.txt lists every picture kept with its real time and its game time; Tools\py\frames_to_video.py makes
        // a film of them at the real pace. Evidence only: each picture kept is a read-back of the frame.
        float _recordEvery, _recordNext, _recordEndAt, _recordT0 = -1f;
        float _recordScale = 0.5f;        // -bsRecordScale
        int _recordQuality = 70;          // -bsRecordQuality
        float _recordTail = 3f;           // -bsRecordTail
        bool _recordFromBoss;                // -bsRecordFrom boss
        int _recordKept, _recordSkipped;
        string _recordDir;
        bool _recordBegun, _recordDone;
        readonly System.Text.StringBuilder _recordIndex = new System.Text.StringBuilder();

        void RecordFrame()
        {
            if (_recordEvery <= 0f || _recordDone) return;
            float now = Time.realtimeSinceStartup;
            if (!_recordBegun)
            {
                // -bsRecordFrom boss: from the preparation before 断界将 instead of from the first wave.
                if (_recordFromBoss) { if (!_state.BossPending && !_state.BossActive) return; }
                else if (_state.Phase != RunPhase.Wave || _state.WaveIndex != 1) return;
                _recordBegun = true;
                _recordT0 = now;
                _recordNext = now;
                _recordIndex.Append("frame,real_s,game_s,wave,core,crystals,enemies,link\n");
            }
            if (_state.Result != RunResult.Running)
            {
                if (_recordEndAt <= 0f) _recordEndAt = now + _recordTail;
                if (now >= _recordEndAt)
                {
                    _recordDone = true;
                    WriteRecordIndex();
                    Debug.Log("[RECORD] kept " + _recordKept + " pictures in " + _recordDir + "; not kept because the call failed: " + _recordSkipped
                              + "; kept at " + Mathf.RoundToInt(100f * _recordScale) + " percent of the picture, JPEG quality " + _recordQuality);
                    return;
                }
            }
            if (now < _recordNext) return;
            _recordNext = now + _recordEvery;
            // Read at the end of this frame (the interface is drawn by then), brought to the kept size and written as a
            // real JPEG: about 70 KB a picture at the half and quality 70, about 700 KB at the whole picture and 82.
            // (The first recording, Video01_Q106, asked ScreenCapture for .jpg and got PNG data under that name: 1.7 MB
            // a picture, 2.1 GB for one run.)
            StartCoroutine(KeepFrame(_recordKept + 1, now));
        }

        System.Collections.IEnumerator KeepFrame(int index, float now)
        {
            yield return new WaitForEndOfFrame();
            Texture2D full = null, half = null;
            RenderTexture rt = null;
            RenderTexture was = null;
            try
            {
                full = ScreenCapture.CaptureScreenshotAsTexture();
                int w = Mathf.Max(2, Mathf.RoundToInt(full.width * _recordScale)), h = Mathf.Max(2, Mathf.RoundToInt(full.height * _recordScale));
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(full, rt);
                was = RenderTexture.active;
                RenderTexture.active = rt;
                half = new Texture2D(w, h, TextureFormat.RGB24, false);
                half.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                half.Apply();
                RenderTexture.active = was; was = null;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(_recordDir, "f" + index.ToString("D6") + ".jpg"), half.EncodeToJPG(_recordQuality));
                _recordKept++;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                _recordIndex.Append(_recordKept).Append(',').Append((now - _recordT0).ToString("0.###", ci)).Append(',').Append(_state.Time.ToString("0.##", ci))
                    .Append(',').Append(_state.WaveIndex).Append(',').Append(_state.CoreHp).Append(',').Append(_state.Crystals)
                    .Append(',').Append(_state.Enemies.Count).Append(',').Append(_state.LinkActive ? 1 : 0).Append('\n');
            }
            catch (System.Exception e) { _recordSkipped++; if (_recordSkipped == 1) Debug.Log("[BATTLE] recording: " + e.Message); }
            finally
            {
                if (was != null) RenderTexture.active = was;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (full != null) Destroy(full);
                if (half != null) Destroy(half);
            }
        }

        void WriteRecordIndex()
        {
            if (_recordDir == null || _recordKept == 0 || _recordIndex.Length == 0) return;
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(_recordDir, "frames.txt"), _recordIndex.ToString()); _recordIndex.Length = 0; }
            catch (System.Exception e) { Debug.Log("[BATTLE] recording index: " + e.Message); }
        }
    }
}
