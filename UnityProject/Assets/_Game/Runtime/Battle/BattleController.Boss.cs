// The Boss fight on screen (2026-11-28): 断界将. What the rules decide is GameState.TickBoss with
// RulesConfig.boss (BossDef); this reads them and writes appearance only.
//
//   entrance   it comes out of the middle outer gate. The rig stands a little ahead of the gate's frame for a
//              moment (EnemyRig.Emerge: a model twice the height of the lintel is not shown through the lintel).
//   life       a bar of its own at the top of the screen, with the marks of its two changes at 70% and 35%.
//   shield     while an escort is within reach (BossShielded) a bubble of rift light and a ring stand round it.
//              The escorts are ordinary soldiers: a link carries them off like any other.
//   重击       BossSlamTelegraph: for two seconds a red ring closes on the pad it will strike, and the halberd goes
//              up with it. On BossSlamHit the blow leaves as a bolt of rift light and lands where the rules put it
//              (a guard's pad, or the core when no guard is left).
//   断界       BossBreakTelegraph: the inner gate it will come out of lights up, with a line from the Boss to it.
//              On BossBroke it is there.
//   狂暴       BossPhase3: the core and the cracks in its armour burn and pulse (EnemyRig.phase).
//   援军       BossReinforce: a horn and a burst at the outer gate they come out of.
//   界核前     BossAtCore: it strikes the core every three seconds; the swing is wound up on the rules' clock.
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using UnityEngine;
using RuleEvent = BeyondSight.Core.Rules.EventType;

namespace BeyondSight.Battle
{
    public sealed partial class BattleController
    {
        const float BossMeleeWindS = 1.1f;     // seconds of wind-up shown before each of its strikes on the core
        const float BossSlamRadius = 2.6f;     // metres: the ring of a slam round a pad
        const float BossShieldY = 3.1f;        // metres: the centre of its shield
        // How far it stands from the lane at the forecourt, at the core's side (EnemyRig.sideStep): clear of the core
        // machine's base (about 9.5 m across) by its own half-width.
        const float BossSideM = 6.8f;
        static readonly Color BossInk = new Color(0.15f, 0.90f, 0.95f);       // the rift's jade
        GameObject _bossShield;
        Renderer _bossShieldR;
        Material _bossShieldMat;
        float _shieldBreakAt = -10f;               // Time.time the shield was broken: for ShieldBreakS it swells and pales out
        const float ShieldBreakS = 0.45f;
        Rect _bossRect;
        Memo _mBossTitle, _mBossHp;

        EnemyRig BossRig => _state != null && _state.BossEnemyId >= 0 && _rigs.TryGetValue(_state.BossEnemyId, out var r) ? r : null;

        static int NodeByName(string name)
        {
            for (int n = 0; n < Battlefield.Nodes.Length; n++) if (Battlefield.Nodes[n].name == name) return n;
            return -1;
        }

        // The ground under the core machine (the foot of the pad before it when the machine has not been found).
        // A gate's foot is GateFoot (BattleController.cs: the gate's own position).
        Vector3 CoreGround => _core != null ? _core.position : WorldMap.ToWorld(Battlefield.CorePos, WorldMap.SlotHeight(6));

        int _bossPhase => _state.BossPhase3 ? 3 : _state.BossPhase2 ? 2 : 1;

        /// <summary>The wind-up of the blow the Boss is about to deal, read from the rules: its slam while one is announced, else its next strike on the core once it stands there.</summary>
        float BossWindup
        {
            get
            {
                var s = _state;
                if (s.BossSlamTelegraph) return 1f - Mathf.Clamp01((s.BossSlamTelegraphUntil - s.Time) / Mathf.Max(0.05f, s.Config.boss.telegraphS));
                if (s.BossAtCore) return 1f - Mathf.Clamp01((s.BossNextMeleeAt - s.Time) / BossMeleeWindS);
                return 0f;
            }
        }

        // Jade motes thrown out of a point: what is seen when the Boss comes through a gate.
        void BossMotes(Vector3 at, int n, float spread)
        {
            for (int i = 0; i < n; i++)
            {
                Vector3 side = WeaponFx.Scatter(Vector3.up, 1f);
                side.y = Mathf.Abs(side.y) * 0.3f;
                _particles.Emit(at + side * 0.3f, side * spread + Vector3.up * WeaponFx.Range(1.5f, 4f),
                    new Color(BossInk.r, BossInk.g, BossInk.b, 0.9f), WeaponFx.Range(0.16f, 0.30f), WeaponFx.Range(0.5f, 0.9f), 4f, 1f, 0.06f, 0.05f);
            }
        }

        /// <summary>
        /// Its rig has appeared. It is shown ahead of the gate's frame, with a flash and a burst, and the sounds of
        /// a run that has reached its end are asked for here (the BossSpawned line is logged by the rules).
        /// </summary>
        void OnBossEntered(EnemyRig v)
        {
            FirstUse.Mark("boss:entered");
            float now = Time.time;
            v.Emerge(now);
            Vector3 foot = v.Position;
            _fx.Burst(foot, 4.4f, BattleFx.Teal, 0.7f, 9f);
            BossMotes(foot + Vector3.up * 2.8f, 40, 5f);
            EnsureBossShield();             // made here, with everything else the fight uses for the first time
            SndAt("boss_come", foot);
            // Evidence only: -bsSlowAtBoss <scale> slows the whole fight from this moment (for a slow-motion
            // recording with -bsRecord). The rules step on unscaled time, so nothing else changes.
            if (_slowAtBoss > 0f) Time.timeScale = _slowAtBoss;
        }
        readonly float _slowAtBoss = ArgNum("-bsSlowAtBoss", 0f);

        // The shield of its escorts: the skin of a bubble of rift light (BeyondSight/Shield, 2026-11-30), and a ring on
        // the ground that is plain from the camera. -bsShieldOld: the tinted sphere of Q192 and before.
        static readonly bool ShieldOld = ShotRunner.Has("-bsShieldOld");
        static readonly int BreakId = Shader.PropertyToID("_Break");
        static readonly int TintId = Shader.PropertyToID("_Color");      // (ColorId is the Lit material's _BaseColor)
        bool _shieldShell;
        void EnsureBossShield()
        {
            if (_bossShield != null) return;
            FirstUse.Mark("boss:shield made");
            _bossShield = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _bossShield.name = "BossShield";
            Destroy(_bossShield.GetComponent<Collider>());
            _bossShield.transform.SetParent(_root, false);
            _bossShieldR = _bossShield.GetComponent<Renderer>();
            Shader shell = ShieldOld ? null : Shader.Find("BeyondSight/Shield");
            // (Until Q192: a sphere of the ghost material, 0.20-0.28 of alpha - 0.10-0.16 until Q116, when the bubble
            // could not be made out in the stills (Q115_bossa/boss.png). From the battle camera it was a tinted ball
            // over the Boss and its escorts: Evidence/Q192_steps, steps_b04-b11.)
            if (shell != null)
            {
                _bossShieldMat = new Material(shell);
                _bossShieldMat.SetColor(TintId, new Color(BossInk.r, BossInk.g, BossInk.b, 1f));
                _shieldShell = true;
            }
            else _bossShieldMat = MakeGhost(_standIn, new Color(BossInk.r, BossInk.g, BossInk.b, 0.22f));
            _bossShieldR.sharedMaterial = _bossShieldMat;
            _bossShieldR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bossShield.SetActive(false);
        }

        // The events of the fight, as the rules log them (ProcessEvents).
        void OnBossEvent(GameEvent e)
        {
            var s = _state;
            float now = Time.time;
            int slot = (int)Num(e.payload, "slot=");
            switch (e.type)
            {
                case RuleEvent.BossIncoming:
                    Toast("断界将将至：这一次整备之后就是决战");
                    Snd("boss_come");
                    break;
                case RuleEvent.BossShield:
                    if (e.payload == "up")
                    {
                        Toast("卫从护盾升起：断界将受击减轻，用裂隙把它的卫从送走");
                        SndAt("shield_up", BossRig != null ? BossRig.Position : Vector3.zero);   // its own sound since 2026-11-29 (was the rift's)
                    }
                    else
                    {
                        Toast("卫从护盾已破：断界将吃满伤害");
                        SndAt("shield_down", BossRig != null ? BossRig.Position : Vector3.zero);
                        var rig0 = BossRig;
                        if (rig0 != null && _bossShield != null) _fx.Burst(_bossShield.transform.position - Vector3.up * BossShieldY * rig0.scale, 3.4f, BattleFx.Teal, 0.5f, 8f);
                        // The bubble does not just vanish (2026-11-30): for ShieldBreakS it swells and pales out while
                        // its light flies off it as shards.
                        _shieldBreakAt = now;
                        ShieldShatter(rig0);
                    }
                    break;
                case RuleEvent.BossPhase2:
                    Toast("断界将蓄势：它要从守卫最少的那一路内门冲出");
                    Snd("boss_break");
                    break;
                case RuleEvent.BossBroke:
                    {
                        var rig = BossRig;
                        int to = NodeByName(Word(e.payload, "to="));
                        if (rig != null) BossMotes(rig.HitPoint, 30, 4f);          // where it stood: it is gone from there
                        if (to >= 0) { _fx.Burst(GateFoot(to), 3.6f, BattleFx.Teal, 0.5f, 8f); BossMotes(GateFoot(to) + Vector3.up * 2.4f, 40, 5f); }
                        SndAt("rift_carry", to >= 0 ? GateFoot(to) + Vector3.up * 2f : rig != null ? rig.Position : Vector3.zero);
                        break;
                    }
                case RuleEvent.BossPhase3:
                    Toast("断界将狂暴：走得更快，出手更急");
                    SndAt("boss_rage", BossRig != null ? BossRig.Position : Vector3.zero);   // its own sound since 2026-11-29 (was the coming bell)
                    break;
                case RuleEvent.BossReinforce:
                    {
                        int lane = (int)Num(e.payload, "lane=");
                        if (lane < 0 || lane > 2) break;
                        Toast("断界将的援军从" + LaneTitles[lane] + "的外门来袭");
                        int gate = Battlefield.Entries[lane];
                        _fx.Burst(GateFoot(gate), 3.0f, BattleFx.Harm, 0.5f, 7f);
                        SndAt("boss_horn", GateFoot(gate) + Vector3.up * 2f);
                        break;
                    }
                case RuleEvent.BossSlamTelegraph:
                    Toast(slot >= 0 ? "断界将举戟：红圈里的守卫将受重击" : "断界将举戟：没有守卫可打，这一击落在界核上");
                    Snd("boss_break");
                    break;
                case RuleEvent.BossSlamHit:
                    {
                        // The halberd comes down now; the blow reaches the pad as the blade does (a moment later).
                        bool onCore = slot < 0 || e.payload.IndexOf("core", System.StringComparison.Ordinal) >= 0;
                        int dmg = (int)Num(e.payload, onCore ? "core -" : "guard -");
                        var rig = BossRig;
                        if (rig != null) rig.Strike(onCore ? CoreGround : TowerPos(slot), now);
                        Vector3 from = rig != null ? rig.HitPoint + Vector3.up * 1.2f : CoreGround;
                        Vector3 to = onCore ? CoreGround + Vector3.up * 1.6f : TowerPos(slot) + Vector3.up * 0.3f;
                        if (_coreMat != null)
                            SpawnShot(_coreMat, from, to, 0.2f, -1, () => BossSlamLand(slot, onCore, dmg), 1.1f);
                        else _pending.Add(new Pending { at = now + 0.2f, run = () => BossSlamLand(slot, onCore, dmg) });
                        break;
                    }
                case RuleEvent.BossAtCore:
                    Toast("断界将站到了界核前");
                    Snd("boss_horn");
                    break;
                case RuleEvent.BossStrike:
                    {
                        var rig = BossRig;
                        if (rig != null) rig.Strike(CoreGround, now);
                        _pending.Add(new Pending { at = now + 0.2f, run = () => BossStrikeLand((int)Num(e.payload, "core -")) });
                        break;
                    }
            }
        }

        void BossSlamLand(int slot, bool onCore, int dmg)
        {
            Vector3 at = onCore ? CoreGround : TowerPos(slot);
            _fx.Burst(at, BossSlamRadius, BattleFx.Harm, 0.55f, 10f);
            _fx.Note(at + Vector3.up * 3.4f, "-" + dmg, BattleFx.Harm);
            _particles.GuardBlow(at + Vector3.up * 0.6f, 2.2f);
            BossMotes(at + Vector3.up * 1.2f, 18, 6f);
            if (!onCore && slot >= 0 && slot < _guardHurtUntil.Length) _guardHurtUntil[slot] = Time.time + GuardHurtS;
            SndAt("boss_slam", at);
            if (_camRig != null) _camRig.Kick(16f, 0.40f);        // the blow lands: the ground under the camera moves (2026-11-30; sixteen reference pixels across)
            OpenFxGate("fxboss", at + Vector3.up * 3f, at, ShotRunner.FxShot.Weapon);
        }

        void BossStrikeLand(int dmg)
        {
            Vector3 at = CoreGround;
            _fx.Burst(at, 2.8f, BattleFx.Harm, 0.45f, 8f);
            _fx.Note(at + Vector3.up * 3.4f, "-" + dmg, BattleFx.Harm);
            SndAt("boss_slam", at);
            if (_camRig != null) _camRig.Kick(16f, 0.40f);
        }

        /// <summary>
        /// Once a frame, after the enemies are placed: the ring of a slam that is announced, the ring on the gate it
        /// will break through, and its shield. (The rings are queued here because BattleFx draws them once a frame,
        /// in Update, not from the interface. The rig's pose is set in SyncEnemies, before it is placed.)
        /// </summary>
        void UpdateBossView()
        {
            var s = _state;
            var rig = BossRig;
            float w = HudSkin.S;            // widths in pixels at 1600x900, scaled with the interface
            // (2026-11-30) The warnings made to be read from the battle camera. Until Q188 each was one ring of the
            // default width - a thin line (Evidence/Q188_bossaudit: the red ring of a slam on a pad at the lower right
            // of the frame, three pixels wide on brown stone, while 断界将 stood at the far left). Now each is:
            //   a veil of its colour over the ground it will strike, thickening as the moment comes;
            //   the rim, thick, with the charged part bright (the timer);
            //   a ring that closes in from well outside to the rim (how long is left, seen at a glance);
            //   a thread of light standing on the place, so that it is found wherever it is in the frame;
            //   a line from the Boss to the place, so that it is known who threatens it.
            // Everything here is held for one frame at a time (BattleFx.HoldRing/HoldDisc/Hold).
            if (s.BossSlamTelegraph)
            {
                bool onCore = s.BossSlamSlot < 0;
                float left = Mathf.Max(0f, s.BossSlamTelegraphUntil - s.Time);
                float p = 1f - left / Mathf.Max(0.05f, s.Config.boss.telegraphS);
                BossWarn(onCore ? CoreGround : TowerPos(s.BossSlamSlot), BossSlamRadius, p, BattleFx.Harm, rig);
            }
            if (s.BossBreakTelegraph && s.BossBreakExit >= 0)
            {
                float left = Mathf.Max(0f, s.BossBreakUntil - s.Time);
                float p = 1f - left / Mathf.Max(0.05f, s.Config.boss.telegraphS);
                // The gate it will come out of (jade: a rift's light, not a blow) - the veil is lighter, there is no thread.
                Vector3 foot = GateFoot(s.BossBreakExit);
                _fx.HoldDisc(foot, 3.2f, new Color(BattleFx.Teal.r, BattleFx.Teal.g, BattleFx.Teal.b, 0.16f + 0.12f * p));
                _fx.Telegraph(foot, 3.2f, p, BattleFx.Teal, 7f * w);
                _fx.HoldRing(foot, 3.2f * (1.8f - 0.8f * p), BattleFx.Teal, 4f * w);
                if (rig != null && rig.go != null) _fx.Hold(rig.HitPoint + Vector3.up * 3.2f * rig.scale, foot + Vector3.up * 2.4f, new Color(BattleFx.Teal.r, BattleFx.Teal.g, BattleFx.Teal.b, 0.45f + 0.30f * p), 2.2f * w);
            }
            // Its blows on the core (every few seconds once it stands there): the halberd is wound up for BossMeleeWindS
            // (EnemyRig reads BossWindup); the last 0.8 s of that are also marked on the core itself.
            if (s.BossAtCore && s.Result == RunResult.Running)
            {
                float wind = 1f - Mathf.Clamp01((s.BossNextMeleeAt - s.Time) / BossMeleeWindS);
                if (wind > 0.25f && wind <= 1f)
                {
                    float p = (wind - 0.25f) / 0.75f;
                    _fx.HoldDisc(CoreGround, 2.8f, new Color(BattleFx.Harm.r, BattleFx.Harm.g, BattleFx.Harm.b, 0.10f + 0.20f * p));
                    _fx.HoldRing(CoreGround, 2.8f * (1.8f - 0.8f * p), BattleFx.Harm, 4f * w);
                }
            }

            // The shield of its escorts: a bubble of rift light, and a ring on the ground that is plain from the camera.
            bool on = s.Result == RunResult.Running && s.BossShielded && rig != null && !rig.Hidden && !rig.DeathStarted && rig.go != null;
            if (on) EnsureBossShield();
            if (_bossShield != null)
            {
                // Just broken (2026-11-30): for ShieldBreakS it is still there, swelling and paling out.
                float broke = (Time.time - _shieldBreakAt) / ShieldBreakS;
                bool breaking = !on && broke >= 0f && broke < 1f && rig != null && rig.go != null && !rig.DeathStarted && s.Result == RunResult.Running;
                _bossShield.SetActive(on || breaking);
                if (on)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                    float k = rig.scale;
                    _bossShield.transform.position = rig.Position + Vector3.up * BossShieldY * k;
                    _bossShield.transform.localScale = new Vector3(5.6f + 0.25f * pulse, 7.2f + 0.25f * pulse, 5.6f + 0.25f * pulse) * k;
                    if (_shieldShell)
                    {
                        // The skin breathes in its brightness, not in its cover: what stands inside stays clear.
                        _bossShieldMat.SetColor(TintId, new Color(BossInk.r, BossInk.g, BossInk.b, 0.86f + 0.14f * pulse));
                        _bossShieldMat.SetFloat(BreakId, 0f);
                    }
                    else _bossShieldMat.color = new Color(BossInk.r, BossInk.g, BossInk.b, 0.20f + 0.08f * pulse);
                    _fx.Telegraph(rig.Position, 3.0f * k, 1f, BattleFx.Teal);
                }
                else if (breaking)
                {
                    float k = rig.scale, g = 1f + 0.7f * broke;
                    _bossShield.transform.position = rig.Position + Vector3.up * BossShieldY * k;
                    _bossShield.transform.localScale = new Vector3(5.6f * g, 7.2f * g, 5.6f * g) * k;
                    if (_shieldShell)
                    {
                        _bossShieldMat.SetColor(TintId, new Color(BossInk.r, BossInk.g, BossInk.b, 0.9f * (1f - broke) * (1f - broke)));
                        _bossShieldMat.SetFloat(BreakId, broke);
                    }
                    else _bossShieldMat.color = new Color(BossInk.r, BossInk.g, BossInk.b, 0.55f * (1f - broke) * (1f - broke));
                }
            }
        }

        // A foot of 断界将 comes down while it walks (2026-11-30): the thud from where it lands, a little dust and a
        // small ring under it. It walks at 0.56 m/s with a stride of 2 m, so this is every 1.8 s (EnemyRig: StepLanded);
        // counted in the standard game (Evidence/Q192_steps/Sound/events.txt): 15 in the fight - every 2.0 s while it
        // comes down from the gate, every 3.0 s on the stretch after its break-through, every 1.3 s once it rages.
        // Nothing of the slam: that is the blow, this is the weight. No kick of the camera - every second and a half
        // would be a rocking boat.
        void BossStep(EnemyRig rig)
        {
            if (rig == null || rig.Hidden || rig.DeathStarted) return;
            Vector3 foot = rig.Position;
            SndAt("boss_step", foot);
            if (WeaponsOld) return;
            _fx.Burst(foot, 1.6f * rig.scale, new Color(0.62f, 0.55f, 0.46f, 0.55f), 0.5f, 6f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 side = WeaponFx.Scatter(Vector3.up, 1.6f);
                side.y = Mathf.Abs(side.y) * 0.5f;
                Vector3 at = foot + new Vector3(side.x, 0.1f, side.z).normalized * WeaponFx.Range(0.4f, 1.2f) * rig.scale;
                _particles.Emit(at, side * WeaponFx.Range(1.0f, 2.2f), WeaponFx.Dust, WeaponFx.Range(0.5f, 0.9f) * rig.scale,
                    WeaponFx.Range(0.5f, 0.9f), -0.1f, 2.5f, 0f, 1.4f);
            }
        }

        // The warning of a blow (2026-11-30): see UpdateBossView. `p` is how far the wait has gone, 0 to 1.
        void BossWarn(Vector3 at, float radius, float p, Color c, EnemyRig from)
        {
            float w = HudSkin.S;
            _fx.HoldDisc(at, radius, new Color(c.r, c.g, c.b, 0.20f + 0.14f * p));
            _fx.Telegraph(at, radius, p, c, 7f * w);
            _fx.HoldRing(at, radius * (1.9f - 0.9f * p), c, 4f * w);
            _fx.Hold(at + Vector3.up * 0.6f, at + Vector3.up * 9.5f, new Color(c.r, c.g, c.b, 0.30f + 0.40f * p), 3f * w);
            if (from != null && from.go != null) _fx.Hold(from.HitPoint + Vector3.up * 3.2f * from.scale, at + Vector3.up * 0.6f, new Color(c.r, c.g, c.b, 0.45f + 0.30f * p), 2.2f * w);
        }

        // The light of the shield let go: shards from the bubble's skin, outward and a little up, falling; a bright
        // point inside every third of them; a flash of it all from the middle.
        void ShieldShatter(EnemyRig rig)
        {
            if (rig == null || _particles == null) return;
            FirstUse.Mark("boss:shield broken");
            Vector3 centre = rig.Position + Vector3.up * BossShieldY * rig.scale;
            float k = rig.scale;
            for (int i = 0; i < 44; i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f - 0.2f;
                Vector3 at = centre + new Vector3(dir.x * 2.8f, dir.y * 3.6f, dir.z * 2.8f) * k;
                Vector3 vel = dir * UnityEngine.Random.Range(5f, 11f);
                _particles.Emit(at, vel, BattleFx.Teal, UnityEngine.Random.Range(0.18f, 0.34f), UnityEngine.Random.Range(0.5f, 0.9f), 9.8f, 1.2f, 0.25f, 0.05f);
                if (i % 3 == 0 && _light != null) _light.Emit(at, vel * 0.6f, White, 0.30f, 0.25f);
            }
            _fx.Burst(centre, 4.2f, BattleFx.Teal, 0.5f, 10f);
        }

        // 断界将 is struck down (2026-11-30). The fall itself was there (1.3 s to the ground, then a moment on it,
        // and the result waits for it); what is added is what makes the moment land: its body goes white for a
        // third of a second; for HitStopS real seconds everything visual stands almost still (Time.timeScale - the
        // rules run on their own clock and are not held); three breaths of jade light leave it while it falls; and
        // where it comes down there is the dust, the ring and the kick of the camera (BattleController.OnBodyLanded).
        const float HitStopS = 0.38f;
        void BossStruckDown(EnemyRig rig)
        {
            if (rig == null || rig.go == null) return;
            rig.FlashFor(0.33f);
            if (!_noHitStop) StartCoroutine(HitStop());
            for (int i = 0; i < 3; i++) StartCoroutine(MotesLater(rig, 0.22f * i));
        }

        readonly bool _noHitStop = DisplaySetup.Data != null && DisplaySetup.Data.reduceMotion || ShotRunner.Has("-bsHitStop0");   // -bsHitStop0: no still moment

        System.Collections.IEnumerator HitStop()
        {
            float before = Time.timeScale;
            Time.timeScale = 0.22f;
            yield return new WaitForSecondsRealtime(HitStopS);
            Time.timeScale = before;
        }

        System.Collections.IEnumerator MotesLater(EnemyRig rig, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (rig == null || rig.go == null || !rig.Killed) yield break;
            BossMotes(rig.Position + Vector3.up * 2.6f * rig.scale, 26, 4.5f);
        }

        // The line from the Boss to the gate it will come out of, while that is announced (断界).
        void DrawBossCallouts()
        {
            var s = _state;
            if (s.Result != RunResult.Running || !s.BossBreakTelegraph || s.BossBreakExit < 0) return;
            var rig = BossRig;
            if (rig == null || rig.Hidden || rig.DeathStarted) return;
            Vector3 a = _cam.WorldToScreenPoint(rig.BarPoint), b = _cam.WorldToScreenPoint(GateFoot(s.BossBreakExit) + Vector3.up * 2.5f);
            if (a.z < 0f || b.z < 0f) return;
            var from = new Vector2(a.x, Screen.height - a.y);
            var to = new Vector2(b.x, Screen.height - b.y);
            Vector2 d = to - from;
            float len = d.magnitude;
            if (len < 40f) return;
            d /= len;
            float t = Time.time * 160f;                                     // dashes running toward the gate
            Color c = new Color(HudSkin.Jade.r, HudSkin.Jade.g, HudSkin.Jade.b, 0.95f);
            for (float x = 26f + t % 34f; x < len - 30f; x += 34f)
                HudDraw.ScreenLine(from + d * x, from + d * Mathf.Min(x + 18f, len - 30f), 5f, c);
        }

        // Its life, at the top of the screen between the top bar's two plates: the name and what phase it is in,
        // and under it the bar with the marks of its changes (70%: 断界, 35%: 狂暴). Drawn with the top bar.
        void DrawBossBar()
        {
            _bossRect = new Rect();
            var s = _state;
            if (s.Result != RunResult.Running || !s.BossActive || s.BossHp <= 0f) return;
            Font f = _font;
            float k = HudSkin.S;
            float w = 420f * k;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, 0f, w, HudTop);
            HudDraw.Fill(r, HudSkin.Glass);
            HudDraw.Fill(new Rect(r.x, HudTop, r.width, 1.5f), HudSkin.Bronze);
            HudDraw.Fill(new Rect(r.x, HudTop + 1.5f, r.width, 1f), HudSkin.Gold);
            HudDraw.Fill(new Rect(r.x, HudTop + 2.5f, r.width, 8f * k), new Color(0f, 0f, 0f, 0.10f));

            int phase = _bossPhase;
            if (_mBossTitle.Stale(phase, s.BossShielded ? 1 : 0))
                _mBossTitle.Text = s.Config.boss.name + "    " + (phase == 3 ? "狂暴" : phase == 2 ? "断界" : "卫从相随") +
                                   (s.BossShielded ? "  ·  护盾" : "");
            HudSkin.Label(new Rect(r.x + 16f * k, 6f * k, 240f * k, 26f * k), _mBossTitle.Text, f, 16f,
                phase == 3 ? HudSkin.Danger : HudSkin.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (_mBossHp.Stale(Mathf.CeilToInt(s.BossHp), Mathf.RoundToInt(s.BossMaxHp)))
                _mBossHp.Text = Mathf.CeilToInt(s.BossHp) + " / " + Mathf.RoundToInt(s.BossMaxHp);
            HudSkin.Label(new Rect(r.xMax - 150f * k, 6f * k, 134f * k, 26f * k), _mBossHp.Text, f, 15f, HudSkin.Ink, TextAnchor.MiddleRight, FontStyle.Bold);

            var bar = new Rect(r.x + 16f * k, 38f * k, w - 32f * k, 10f * k);
            float frac = Mathf.Clamp01(s.BossHp / Mathf.Max(1f, s.BossMaxHp));
            HudDraw.Fill(bar, new Color(0f, 0f, 0f, 0.6f));
            HudDraw.Fill(new Rect(bar.x, bar.y, bar.width * frac, bar.height), Color.Lerp(BattleFx.Harm, HudSkin.Good, frac));
            var b = s.Config.boss;
            HudDraw.Fill(new Rect(bar.x + bar.width * b.phase2HpFraction - 1f, bar.y - 2f, 2f, bar.height + 4f), HudSkin.Ink);
            HudDraw.Fill(new Rect(bar.x + bar.width * b.phase3HpFraction - 1f, bar.y - 2f, 2f, bar.height + 4f), HudSkin.Ink);
            HudDraw.Frame(bar, HudSkin.Bronze, 1f);
            _bossRect = r;
        }
    }
}
