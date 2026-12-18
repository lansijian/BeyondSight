// Authoritative game state and rule engine. Pure C#: no UnityEngine, no XR, no UI.
// All numbers from RulesConfig (GDD initial C-level). Deterministic under a fixed seed.
//
// Invariants enforced here (GDD §03/§05 + engineering ADR):
//  - command idempotency via (runId, phaseId, commandId)
//  - rift: a link follows the current chart (ambush, gather or one return per life) (IsLinkAllowed;
//    RulesConfig.riftChartMode: the Fixed table of GDD §03, or one chart per wave rolled from the seed, 2026-11-27),
//    default cost 2 (return 3), duration 8s, cooldown 18s from activation,
//    regen 1/12s battle-time only, top-up to >=3 at wave settle, one active link
//  - link_visit: same enemy passes the same link (serial) at most once
//  - wave reward paid once per wave (rewardsPaid set)
//  - RunResult Running -> Victory|Defeat exactly once; further combat effects are no-ops
//  - core attack (2026-11-27, RulesConfig.coreAttackEnabled): lock, charge, release; its hits are named "core"
using System;
using System.Collections.Generic;

namespace BeyondSight.Core.Rules
{
    public enum RunPhase { Prep, Wave, Finished }
    public enum RunResult { Running, Victory, Defeat, Aborted }

    public sealed class GuardState
    {
        public int slot;
        public int type;
        public float hp;
        public float nextShotAt;
        public bool alive;
        // V10 S23: sticky target (focus fire). Kept while the enemy is alive and inside
        // range; re-scan only when it dies/leaves range or after StickyRescanS. Kill-pace:
        // without stickiness 'furthest along' re-picked every shot spreads damage across
        // the wave and nothing ever dies (enemies reached core with hp>0).
        public int targetEnemyId = -1;
        public float targetLockAt = -1f;
        // U07 蓄势炮 (M6): idle tracking is per-guard; fresh state on placement resets it
        public float idleSince = -1f;   // Time when the current no-target idle began; -1 = engaged
        public bool chargeReady;        // one heavy shot (x2.2) armed, consumed by the next bolt shot
    }

    public sealed class EnemyState
    {
        public int id;                 // serial within run
        public int type;               // index into RulesConfig.enemies
        public int lane;
        public float traveled;         // arc length along lane path
        public float hp;
        public float slowFactor = 1f;  // multiplier while slowed
        public float slowUntil = -1f;
        public float exposedUntil = -1f;   // U23 余波: left a link; takes AfterwaveMul damage until this Time
        public bool escort;                // 卫从 of the Boss: it marches at the Boss's pace while the Boss is ahead of it
        public float pinnedUntil;
        public bool returned; // at most one inner-to-outer trip per life
        public int visitedLinkSerial = -1;  // link_visit: one pass per link
        public bool charging;          // spearman telegraph
        public int engagedSlot = -1;   // V10 S2'': live guard being attacked (-1 = marching)
        public float chargeUntil;
        public float nextSpearAt;
        public bool alive = true;
        public bool ambushConsumed;    // U04: first-hit bonus consumed
        public float armorEchoUntil = -1f; // U02: armor lowered until this time
        // U01 霜触导电 (M6): targets get a 4s chain cd. Since 2026-11-27 every piercer hit on a chilled unit can start
        // a chain (until then once a slow window, which a run hardly ever showed).
        // Fresh EnemyState per spawn (serial id) => death/reuse resets these automatically.
        public float frostChainCdUntil = -1f; // cannot be a chain target again before this Time
        // U11 破阵标记 (M6): piercer-hit counter lives on the enemy; once per enemy
        public int piercerStreak;            // direct piercer hits taken (other sources do not clear)
        public bool stunMarkConsumed;        // stun already triggered for this enemy
        public float stunUntil = -1f;        // movement frozen (still damageable) until this Time

        public Vec2 Pos(LanePath lanePath) => lanePath.PointAt(traveled);
    }

    public sealed class SpawnPlan
    {
        public int enemyType;
        public int lane;
        public float intervalAfterS;
    }

    public sealed class GameState
    {
        public readonly RulesConfig Config;
        public readonly string RunId;
        public readonly EventLog Log = new EventLog();

        // resources
        public int CoreHp;
        public int Crystals;
        public int RiftEnergy;

        // run state
        public RunPhase Phase;
        public int WaveIndex;                 // 0 = not started; 1..4
        public RunResult Result = RunResult.Running;
        public string ResultReason = "";
        public float Time;                    // authoritative battle clock (seconds)
        public int PhaseSerial = 0;           // increments each Prep<->Wave transition

        // rift link
        public int RiftEntryPreview = -1;
        public int RiftExitPreview = -1;
        public int ActiveEntry = -1;
        public int ActiveExit = -1;
        public int LinkSerial;                // increments per activation
        public bool LinkActive;
        public float LinkActiveUntil;
        public float LinkReadyAt = -999f;

        // ---- rift chart (2026-11-27): the links the wave allows ----
        // One exit per outer gate, rolled for one wave from the run's seed when the prep before it begins (and for
        // wave 1 when the run starts). In Prep it holds for the next wave, in Wave for the one running. All -1
        // while the mode is Fixed: the links are then Battlefield.PermittedPairs.
        public int ChartWave;                                  // the wave the chart was rolled for
        public readonly int[] ChartExit = { -1, -1, -1 };      // per entry L1, M1, R1: the inner gate it leads to

        // ---- core attack (2026-11-27): the last line of defence, when Config.coreAttackEnabled ----
        public int CoreTargetId = -1;                          // the enemy the core has locked, -1 = none
        public float CoreReleaseAt = -1f;                      // when the locked bolt is released
        public float CoreNextShotAt = -1f;                     // no new lock before this (counted from a release)
        public int CoreShotsFired;
        public bool CoreCharging => CoreTargetId >= 0;
        public float CoreCharge01 => CoreCharging ? System.Math.Min(1f, (Time - (CoreReleaseAt - Config.coreChargeS)) / System.Math.Max(0.01f, Config.coreChargeS)) : 0f;

        // placement
        public int SelectedGuardType;
        public int PendingSlot = -1;          // preview target, -1 = none
        // V10 S26 加满放塔位置: per-slot unlock state. Authoritative — presentation only
        // reads it (grey frame vs gold pulse) and never writes it. One entry per Battlefield.Slots (2026-11-27:
        // the count is no longer written as 6; the slots come from Tools/py/layout.py).
        public readonly bool[] SlotUnlocked = new bool[Battlefield.Slots.Length];

        // units
        public readonly GuardState[] Guards = new GuardState[Battlefield.Slots.Length]; // null = empty slot
        public readonly List<EnemyState> Enemies = new List<EnemyState>();
        private readonly Queue<SpawnPlan> _spawnQueue = new Queue<SpawnPlan>();
        public int SpawnQueueCount => _spawnQueue.Count;
        private float _nextSpawnAt;
        private float _nextRegenAt = -1f;
        private int _enemySerial;

        private readonly SeededRandom _rng;
        private readonly HashSet<string> _executedCommands = new HashSet<string>();
        private readonly HashSet<int> _rewardsPaid = new HashSet<int>();
        public string LastRejectReason = "";

        // ---- V2 roguelite upgrade hooks (GDD §08; additive, default OFF => P1 rules unchanged) ----
        // ===== The Boss fight (rewritten 2026-11-27, Docs/VERIFICATION_LOG.md 9.41; only with Config.bossBattleEnabled).
        // What each phase does is in RulesConfig above BossDef. Read by the view; written by the rules only. =====
        public bool BossBattle;            // its wave has begun
        public bool BossActive;            // ... and it stands on the field
        public bool BossPending;           // the prep before it has begun: the next BeginWave starts its wave
        public float BossHp;
        public float BossMaxHp;
        // The life at which its second and third phase begin, each rounded to a float ONCE. They used to be
        // compared as `BossHp <= BossMaxHp * fraction`, and on the Player's Mono (which keeps a wider intermediate
        // for a product than for a stored float) a life set to exactly that product did not count as reached
        // (BossTests, 2026-11-28). Rounded once, both sides are the same float.
        public float BossPhase2At;
        public float BossPhase3At;
        public bool BossPhase2;            // 断界: it has broken through a gate
        public bool BossPhase3;            // 狂暴
        public int BossEnemyId = -1;
        public int BossLane = 1;           // the lane it enters by: the middle one
        public bool BossShielded;          // an escort is near it: it takes a share of the damage only
        public bool BossSlamTelegraph;     // a slam is announced
        public float BossSlamTelegraphUntil;
        public int BossSlamSlot = -1;      // the pad it is announced on (-1: there is no guard, the core takes it)
        public float BossNextSlamAt;
        public float BossNextReinforceAt;
        public float BossEscortAt;         // when its escorts come out of the gate
        public bool BossBreakTelegraph;    // 断界 announced: it stands still until BossBreakUntil
        public float BossBreakUntil;
        public int BossBreakExit = -1;     // the inner gate it will come out of (node index)
        public bool BossAtCore;            // it has reached the forecourt and strikes the core
        public float BossNextMeleeAt;

        public bool IsBoss(EnemyState e) => e != null && e.id == BossEnemyId && BossActive;
        public EnemyState BossUnit
        {
            get { if (!BossActive) return null; foreach (var e in Enemies) if (e.id == BossEnemyId) return e; return null; }
        }

        public bool UpgradeAmbushEnabled;      // U04 门后伏击: the first hit after a link is AmbushMul times as hard, then consumed
        public bool UpgradeExitGuardEnabled;   // U10 要冲 (2026-11-27; was 裂隙回收): a guard near an exit gate hits harder
        public bool UpgradeArmorEchoEnabled;   // U02 破甲回声: hits lower armor by 15pts for 3s (min 0)

        // ---- M6-T1a: five more GDD §08 upgrades (additive, default OFF => P1 rules unchanged) ----
        public bool UpgradeFrostChainEnabled;   // U01 霜触导电: slowed target's first piercer hit chains <=3 (60/40/25%)
        public bool UpgradeChargeShotEnabled;   // U07 蓄势炮: bolt idle >=1.2s arms one x2.2 heavy shot
        public bool UpgradeFreeRelocateEnabled; // U08 守卫换防: first relocation of each prep is free (others cost 10)
        public bool UpgradeEmergencySealEnabled;// U09 紧急封门: seal a link with >=2s left -> 5s core shield, once per wave
        public bool UpgradeStunMarkEnabled;     // U11 破阵标记: 3rd piercer hit on an armored stuns it 1.5s, once per enemy

        // U09 state: temporal core shield (absorbs ALL core damage while active) + once-per-wave gate.
        // PhaseSerial keys the wave (increments on every Prep<->Wave transition incl. boss start).
        public float CoreShieldUntil = -1f;
        public bool CoreShieldActive => Time < CoreShieldUntil;
        private int _sealUsedPhaseSerial = -1;
        // U08 state: first-move-free flag, reset on EVERY prep entry (GDD §04)
        private bool _freeMoveUsed;
        public bool FreeMoveReady => UpgradeFreeRelocateEnabled && !_freeMoveUsed;

        // M6 C-level constants (GDD §08 initial values; not balance-final)
        private const float FrostChainRadius = 3.0f;   // GDD未定值: chain search radius, logic units
        private const float FrostChainCdS = 4f;        // GDD §08: per-target chain cooldown
        private const float ChargeIdleS = 1.2f;        // task/GDD C-level: idle threshold
        private const float ChargeShotMul = 2.2f;      // task C-level: heavy shot multiplier
        private const float SealMinRemainingS = 2f;    // GDD §08: link must have >=2s left
        private const float SealShieldS = 5f;          // GDD §08: temp core shield duration
        private const float StunMarkS = 1.5f;          // GDD §08: stun duration
        private const int StunMarkHits = 3;            // GDD §08: piercer hits to trigger
        // ---- M6-T3: final four GDD §08 upgrades (additive, default OFF) ----
        public bool UpgradeColdBurstEnabled;       // U03 寒震 (2026-11-27; was 折返弹道): a bolt's blast is wider on a chilled unit
        public bool UpgradeFrostTrailEnabled;      // U05 凝霜余径: rift exit leaves 3s slowing trail
        public bool UpgradeChainAftermathEnabled;  // U06 落雷余波: 3rd chain target emits small AoE (no self-retrigger)
        public bool UpgradeSynergyEnabled;         // U12 共鸣接力: adjacent different guards same target -> bonus, 3s cd
        private const float TrailLifeS = 4f;       // U05 凝霜余径: trail zone lifetime (3 until 2026-11-27)
        private const float TrailHalfLen = 2f;     // U05: zone half length along lane (1.5 until 2026-11-27)
        private const float AftermathRadius = 1.5f;// U06 C-level: aftermath AoE radius
        private const float AftermathFrac = 0.3f;  // U06 C-level: fraction of weapon base damage
        private const float SynergyRateMul = 0.85f;   // U12 共鸣接力 (since 2026-11-27): a guard loads this fast while another kind stands on its lane
        // Target stickiness (V10 S23, kill-pace) is data: RulesConfig.guardStickyRescanS.
        // ---- what cards change since 2026-11-27 (Docs/VERIFICATION_LOG.md 9.40), after measuring each card in the
        // simulator: the value of one card to a build that wins half its runs
        private const float ExitGuardMul = 1.2f;    // U10 要冲: a guard behind an exit gate ... hits 20 % harder (it was
                                                    // "within 8 units of a gate", which is every pad, at 30 %: +36 points of
                                                    // wins, twice the next card)
        private const float ColdBurstRadius = 1.5f;// U03 寒震: the bolt's blast is this much wider on a chilled unit
        private const float AfterwaveS = 5f;       // U23 余波: a unit leaving a link takes more for this long ...
        private const float AfterwaveMul = 1.5f;   // ... 50 % more, from every guard and the core
        private const float LinkInhaleRange = 4f;  // U22 长联: at the opening, units this close before the entry go through at once
        private const float AmbushMul = 3f;        // U04 门后伏击: the first hit after a link (1.5 until 2026-11-27)
        public sealed class TrailZone { public int lane; public float s; public float until; }
        private readonly List<TrailZone> _trails = new List<TrailZone>();

        // ---- choosing an upgrade (2026-11-27). The prep after each cleared wave holds up to
        // RulesConfig.upgradeChoices upgrades the player does not hold (UpgradeOffers, 0 = no card), rolled from
        // the run's seed and the number of the wave to come, on a stream of their own: the spawn plan of a wave
        // is still drawn from the run's own stream, so a run plays the same enemies whatever is chosen. One may be
        // taken (ChooseUpgrade) or none; the first prep of a run has no offer.
        public bool UpgradeChoiceOpen;                         // a card on offer may be taken now
        public readonly int[] UpgradeOffers;
        public int UpgradesTaken;
        /// <summary>The GDD §08 names for 1-12; the names of the fourteen of 2026-11-27 for 13-26 (RulesConfig, above
        /// upgradeChoices). Index = upgrade id (0 unused). For logs and for whoever shows a card.</summary>
        public static readonly string[] UpgradeNames =
        {
            "", "霜触导电", "破甲回声", "寒震", "门后伏击", "凝霜余径", "落雷余波",
            "蓄势炮", "守卫换防", "紧急封门", "要冲", "破阵标记", "共鸣接力",
            "碎甲", "连发", "扩震", "连穿", "重箭", "远瞄", "霜刃", "霜野", "冻伤", "长联", "余波", "怒击", "护罩", "固基",
        };
        public const int UpgradeCount = 26;

        // ---- what the upgrades 13-26 change (Docs/VERIFICATION_LOG.md 9.40): numbers, written in place where the
        // rules read them (the three guard definitions, the core's, the rift's and the guards' life). They are put back
        // to the copies RulesConfig keeps and taken through every upgrade held whenever one is taken or comes back
        // from a save (RefreshUpgradeNumbers), so nothing is applied twice and a save needs only the ids.
        // Two of the fourteen are a rule and not a number: 余波 (23) marks a unit that leaves a link, 固基 (26) also
        // heals the guards on the field when it is taken (the command, never the loading of a save).
        readonly bool[] _numberUpgrade = new bool[UpgradeCount + 1];   // upgrades 13-26, index = id
        public bool UpgradeAfterwave => _numberUpgrade[23];
        public float FrostbiteMul = 1f;      // 冻伤: damage a slowed unit takes, from every guard and the core
        public int CoreShieldsPerWave;       // 护罩: blows the core does not feel in a wave
        int _coreShieldCharges;

        /// <summary>Once per config, by the first state built on it, after the difficulty: the numbers as they are
        /// before any upgrade. A config belongs to one run; a second state on the same config (a replay) is put back
        /// to these before it starts.</summary>
        static void TakeUpgradeBase(RulesConfig c)
        {
            if (c.upgradeBaseSet) return;
            c.upgradeBaseGuards = new GuardDef[c.guards.Length];
            for (int i = 0; i < c.guards.Length; i++)
            {
                var g = c.guards[i];
                c.upgradeBaseGuards[i] = new GuardDef
                {
                    id = g.id, name = g.name, cost = g.cost, damage = g.damage, attackIntervalS = g.attackIntervalS, range = g.range,
                    aoeRadius = g.aoeRadius, armorIgnoredFraction = g.armorIgnoredFraction, slowFraction = g.slowFraction, slowDurationS = g.slowDurationS,
                };
            }
            c.upgradeBaseCoreDamage = c.coreDamage;
            c.upgradeBaseCoreIntervalS = c.coreAttackIntervalS;
            c.upgradeBaseRiftDurationS = c.riftDurationS;
            c.upgradeBaseChill = c.frostSplash;
            c.upgradeBasePierce = c.piercerPierce;
            c.upgradeBaseGuardHp = c.guardMaxHp;
            c.upgradeBaseSet = true;
        }

        void RefreshUpgradeNumbers()
        {
            var b = Config.upgradeBaseGuards;
            if (b == null) return;
            for (int i = 0; i < Config.guards.Length && i < b.Length; i++)
            {
                var g = Config.guards[i];
                var o = b[i];
                g.damage = o.damage; g.attackIntervalS = o.attackIntervalS; g.range = o.range; g.aoeRadius = o.aoeRadius;
                g.armorIgnoredFraction = o.armorIgnoredFraction; g.slowFraction = o.slowFraction; g.slowDurationS = o.slowDurationS;
            }
            Config.coreDamage = Config.upgradeBaseCoreDamage;
            Config.coreAttackIntervalS = Config.upgradeBaseCoreIntervalS;
            Config.riftDurationS = Config.upgradeBaseRiftDurationS;
            Config.frostSplash = Config.upgradeBaseChill;
            Config.piercerPierce = Config.upgradeBasePierce;
            Config.guardMaxHp = Config.upgradeBaseGuardHp;
            FrostbiteMul = 1f;
            CoreShieldsPerWave = 0;
            for (int id = 13; id <= UpgradeCount; id++) if (_numberUpgrade[id]) ApplyUpgradeNumbers(id);
        }

        void ApplyUpgradeNumbers(int id)
        {
            int bolt = Config.GuardIndex("bolt"), piercer = Config.GuardIndex("piercer"), frost = Config.GuardIndex("frost");
            switch (id)
            {
                case 13: if (bolt >= 0) Config.guards[bolt].armorIgnoredFraction += 0.35f; break;       // 碎甲: the bolt's shot ignores 35 % of armour
                case 14: if (bolt >= 0) Config.guards[bolt].attackIntervalS *= 0.82f; break;           // 连发: a bolt's shot every 1.23 s (1.5)
                case 15: if (bolt >= 0) Config.guards[bolt].aoeRadius += 0.6f; break;                  // 扩震: the bolt's area 1.9 (1.3)
                case 16: Config.piercerPierce += 1; break;                                             // 连穿: the piercer's bolt goes on through one more unit
                case 17: if (piercer >= 0) Config.guards[piercer].damage *= 1.4f; break;               // 重箭
                case 18: if (piercer >= 0) Config.guards[piercer].range += 1.5f; break;                // 远瞄: 8.5 (7.0)
                case 19: if (frost >= 0) Config.guards[frost].damage *= 1.8f; break;                      // 霜刃: the frost tower's own hit 18 (10), and so the chill it spreads
                case 20: Config.frostSplash += 1.6f; break;                                            // 霜野: the chill spreads 3.2 units (1.6)
                case 21: FrostbiteMul = 1.3f; break;                                                   // 冻伤: a slowed unit takes 30 % more
                case 22: Config.riftDurationS += 2f; break;                                            // 长联: a link stays open 10 s (8), and draws in what walks up to it
                                                                                                      // 23 余波 is a rule (EnemyState.exposedUntil), no number
                case 24: Config.coreDamage += 8f; Config.coreAttackIntervalS *= 0.8f; break;           // 怒击: the core's bolt 22 (14) every 1.76 s (2.2)
                case 25: CoreShieldsPerWave = 1; break;                                                // 护罩
                case 26: Config.guardMaxHp = (int)System.Math.Round(Config.guardMaxHp * 1.5f); break;  // 固基: a guard's life 390 (260)
                default: break;                                                                        // 1-12 change no number here (their own rules read their flags)
            }
        }

        /// <summary>
        /// 要冲 (U10): a guard that stands between an exit gate and the core, on that gate's lane, hits ExitGuardMul times
        /// as hard: the pads behind the inner gates of the side lanes and the one before the core. (The centre's inner
        /// pad is before its gate: the exits were moved outward on 2026-11-27.) Read from the map: on the pad's lane
        /// (the pad's number names it, as everywhere in these rules; the pad before the core lies by the nearest road)
        /// the pad is nearer to the road a unit's step past the gate than a step before it. (By distance alone every
        /// pad is "near" a gate: 4.2 to 5.2 units from the nearest exit, 7.2 for the one before the core.)
        /// </summary>
        public float GuardDamageMul(GuardState g) => GuardDamageMulAt(g.slot);

        /// <summary>What 要冲 (U10) does to a guard on pad `slot`: ExitGuardMul behind an exit gate, 1 otherwise. A query; the tests read it pad by pad.</summary>
        public float GuardDamageMulAt(int slot)
        {
            if (!UpgradeExitGuardEnabled) return 1f;
            Vec2 pos = Battlefield.Slots[slot].pos;
            int lane = slot / 2 < Battlefield.Lanes.Length ? slot / 2 : NearestLane(pos);
            var road = Battlefield.Lanes[lane];
            for (int n = 0; n < Battlefield.Nodes.Length; n++)
            {
                var gate = Battlefield.Nodes[n];
                if (!Battlefield.IsExit(n) || gate.lane != lane) continue;
                if (Vec2.Distance(pos, road.PointAt(gate.s + 1f)) < Vec2.Distance(pos, road.PointAt(gate.s - 1f))) return ExitGuardMul;
            }
            return 1f;
        }

        /// <summary>The lane whose road passes nearest to a point (the pad before the core lies by it).</summary>
        static int NearestLane(Vec2 pos)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var pts = Battlefield.Lanes[l].points;
                for (int i = 1; i < pts.Length; i++)
                {
                    var a = pts[i - 1];
                    var b = pts[i];
                    float dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
                    float t = len2 <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((pos.x - a.x) * dx + (pos.y - a.y) * dy) / len2));
                    float ex = a.x + dx * t - pos.x, ey = a.y + dy * t - pos.y;
                    float d = ex * ex + ey * ey;
                    if (d < bestD) { bestD = d; best = l; }
                }
            }
            return best;
        }

        public GameState(RulesConfig config, int seed, string runId)
        {
            ApplyDifficulty(config);   // V11 Balance Pass: runtime scaling, baseline untouched
            Config = config;
            TakeUpgradeBase(config);
            RefreshUpgradeNumbers();   // a config another state (a replay) left with upgrades goes back to the base
            UpgradeOffers = new int[Math.Max(1, Math.Min(12, Config.upgradeChoices))];
            RunId = runId;
            CoreHp = config.coreHp;
            Crystals = config.crystalsStart;
            RiftEnergy = config.riftEnergyMax;
            _rng = new SeededRandom(seed);
            // V10 S26: boot unlock state comes from config (default = every pad open)
            for (int s = 0; s < SlotUnlocked.Length; s++) SlotUnlocked[s] = config.SlotUnlockedAtBoot(s);
            var exitProblem = Battlefield.ValidateExits();
            if (exitProblem != null)
                Log.Add(0, EventType.CommandRejected, "BATTLEFIELD_INVALID: " + exitProblem);
            RollChart(1);   // the first wave's links are known from the first prep on
        }

        // ------------------------------------------------------------------ rift chart

        /// <summary>The position of an outer gate among the entries (L1 0, M1 1, R1 2); -1 for any other node.</summary>
        public static int EntryOrdinal(int node) => node == 0 ? 0 : node == 2 ? 1 : node == 4 ? 2 : -1;

        /// <summary>
        /// A 32-bit mix (the finaliser of MurmurHash3): two seeds a stone's throw apart give two streams a stone's
        /// throw apart. The random generator's own seeding is linear in the seed, and seeds that differed by
        /// a constant from wave to wave (seed * 7919 + wave * 104729, the first try) gave charts that followed each
        /// other: 10,000 runs held 512 sequences of four charts where 4,096 were possible; with the mix 3,721,
        /// which is what 10,000 draws from 4,096 equally likely sequences give (Docs/VERIFICATION_LOG.md 9.38).
        /// </summary>
        static uint Mix(uint x)
        {
            x ^= x >> 16; x *= 0x7EB5386Du;
            x ^= x >> 13; x *= 0x2C1B3C6Du;
            x ^= x >> 16;
            return x;
        }

        /// <summary>
        /// Rolls the links one wave allows. A function of the run's seed and the wave number alone, so a wave
        /// gets the same chart whatever happened before it (a chart is not saved: a prep save re-rolls it).
        /// The chart has a random stream of its own: the spawn plan of a wave is what it was.
        /// </summary>
        private void RollChart(int wave)
        {
            ChartWave = wave;
            ChartExit[0] = -1; ChartExit[1] = -1; ChartExit[2] = -1;
            var mode = Config.riftChartMode;
            if (mode == RiftChartMode.Fixed) return;
            var rng = new SeededRandom((int)(Mix(unchecked((uint)_rng.Seed * 0x9E3779B9u ^ (uint)wave * 0x85EBCA77u)) & 0x7FFFFFFFu));
            var exits = Battlefield.Exits;
            switch (mode)
            {
                case RiftChartMode.Permutation:
                case RiftChartMode.Cycle:
                {
                    // laneOf[k]: the lane whose inner gate entry k leads to
                    int[] laneOf = mode == RiftChartMode.Cycle
                        ? (rng.NextInt(0, 2) == 0 ? new[] { 1, 2, 0 } : new[] { 2, 0, 1 })   // the two 3-cycles
                        : new[] { 0, 1, 2 };
                    if (mode == RiftChartMode.Permutation)
                        for (int i = 2; i > 0; i--) { int j = rng.NextInt(0, i + 1); int t = laneOf[i]; laneOf[i] = laneOf[j]; laneOf[j] = t; }
                    for (int k = 0; k < 3; k++) ChartExit[k] = exits[laneOf[k]];
                    break;
                }
                case RiftChartMode.Gather:
                case RiftChartMode.Tactical:
                case RiftChartMode.CrossLane:
                    for (int k = 0; k < 3; k++) ChartExit[k] = exits[(k + 1 + rng.NextInt(0, 2)) % 3];
                    break;
                case RiftChartMode.AnyLane:
                    for (int k = 0; k < 3; k++) ChartExit[k] = exits[rng.NextInt(0, 3)];
                    break;
            }
            Log.Add(Time, EventType.RiftChart, "wave " + wave + " " + ChartText());
        }

        /// <summary>The chart as "L1>M2 M1>L2 R1>M2"; empty while the mode is Fixed.</summary>
        public string ChartText()
        {
            if (Config.riftChartMode == RiftChartMode.Fixed) return "";
            string text = "";
            for (int k = 0; k < 3; k++)
            {
                if (k > 0) text += " ";
                text += Battlefield.Nodes[Battlefield.Entries[k]].name + ">" + (ChartExit[k] >= 0 ? Battlefield.Nodes[ChartExit[k]].name : "-");
            }
            return text;
        }

        bool Returns => Config.riftChartMode == RiftChartMode.Tactical;
        bool Gathers => Returns || Config.riftChartMode == RiftChartMode.Gather;
        public int LinkCost(int entry) => Config.riftCost + (Returns && Battlefield.IsExit(entry) ? 1 : 0);
        public bool CanTravel(EnemyState e, int entry) =>
            e.alive && !IsBoss(e) && !(e.returned && Battlefield.IsExit(entry));
        public bool IsLinkAllowed(int entry, int exit)
        {
            if (entry < 0 || exit < 0 || entry >= Battlefield.Nodes.Length || exit >= Battlefield.Nodes.Length) return false;
            if (Config.riftChartMode == RiftChartMode.Fixed) return Battlefield.IsPermittedPair(entry, exit);
            int k = EntryOrdinal(entry);
            if (k < 0) return Returns && exit == entry - 1;
            return ChartExit[k] == exit || (Gathers && ChartExit[k] == exit + 1);
        }

        /// <summary>The number of links the wave allows.</summary>
        public int LinkCount
        {
            get
            {
                if (Config.riftChartMode == RiftChartMode.Fixed) return Battlefield.PermittedPairs.GetLength(0);
                int n = Returns ? 6 : Gathers ? 3 : 0;
                for (int k = 0; k < 3; k++) if (ChartExit[k] >= 0) n++;
                return n;
            }
        }

        /// <summary>Link i of the wave (0 .. LinkCount-1) as its entry and exit gates, in a stable order.</summary>
        public void GetLink(int i, out int entry, out int exit)
        {
            entry = -1; exit = -1;
            if (Config.riftChartMode == RiftChartMode.Fixed)
            {
                if (i < 0 || i >= Battlefield.PermittedPairs.GetLength(0)) return;
                entry = Battlefield.PermittedPairs[i, 0]; exit = Battlefield.PermittedPairs[i, 1];
                return;
            }
            if (i < 0 || i >= LinkCount) return;
            int lane = i % 3;
            entry = Battlefield.Entries[lane];
            exit = ChartExit[lane];
            if (i >= 6) { exit = entry; entry++; }
            else if (i >= 3) exit--;
        }

        // V11 Balance Pass: the difficulty scales the baseline numbers at run time. The factors are data
        // (RulesConfig.difficultyScale, moved there 2026-11-25 with the values unchanged).
        // PRODUCTION PATCH P1: RulesConfig.difficulty (Easy | Standard | Challenge) replaces the
        // BS_DIFFICULTY environment variable, and a config is scaled once (difficultyApplied),
        // so constructing a second GameState from the same config no longer double-scales.
        static void ApplyDifficulty(RulesConfig c)
        {
            if (c.difficultyApplied) return;
            c.difficultyApplied = true;
            DifficultyScale s = c.Scaling;
            c.crystalsStart = s.startCrystals;
            c.guardMaxHp = s.guardHp;
            foreach (var w in c.waves)
            {
                w.runner = System.Math.Max(1, (int)System.Math.Round(w.runner * s.countFactor));
                w.armored = (int)System.Math.Round(w.armored * s.countFactor);
                w.spearman = (int)System.Math.Round(w.spearman * s.countFactor);
                // V11 player-experience: +10% wave reward so upgrades/extra towers come
                // sooner (progression feel).
                w.rewardCrystal = (int)System.Math.Round(w.rewardCrystal * s.rewardFactor);
            }
            foreach (var e in c.enemies) e.speed *= s.speedFactor;
            foreach (var g in c.guards) g.damage *= s.damageFactor;
        }

        public float CoreHpFraction => (float)CoreHp / Config.coreHp;
        /// <summary>Whether a guard may be placed now: in a prep, and since 2026-11-27 while a wave runs too (RulesConfig.buildInWave). The view reads it (the cards, the pads and the buttons of a wave).</summary>
        public bool CanBuild => Phase == RunPhase.Prep || (Phase == RunPhase.Wave && Config.buildInWave);
        public string StatusLine => "core=" + CoreHp + " crystal=" + Crystals + " rift=" + RiftEnergy +
            " wave=" + WaveIndex + "/4 phase=" + Phase + " result=" + Result;

        // ------------------------------------------------------------------ commands

        public bool ApplyCommand(GameCommand cmd)
        {
            string key = cmd.runId + "|" + cmd.phaseId + "|" + cmd.commandId;
            if (_executedCommands.Contains(key))
            {
                Log.Add(Time, EventType.CommandDuplicate, key);
                return true; // accepted as duplicate no-op: never charges twice
            }
            _executedCommands.Add(key);

            switch (cmd.type)
            {
                case CommandType.SelectGuardType: return CmdSelectGuardType(cmd);
                case CommandType.PreviewPlacement: return CmdPreviewPlacement(cmd);
                case CommandType.ConfirmPlacement: return CmdConfirmPlacement(cmd);
                case CommandType.MoveGuard: return CmdMoveGuard(cmd);
                case CommandType.UnlockSlot: return CmdUnlockSlot(cmd);
                case CommandType.CancelSelection: return CmdCancelSelection(cmd);
                case CommandType.SelectRiftEntry: return CmdSelectRiftEntry(cmd);
                case CommandType.SelectRiftExit: return CmdSelectRiftExit(cmd);
                case CommandType.SealRift: return SealRift(out _);
                case CommandType.ActivateRift: return CmdActivateRift(cmd);
                case CommandType.BeginWave: return CmdBeginWave(cmd);
                case CommandType.ChooseUpgrade: return CmdChooseUpgrade(cmd);
                case CommandType.Recenter:
                    Log.Add(Time, EventType.Recenter, "run=" + RunId);
                    return true;
                default:
                    return Reject("unknown command " + cmd.type);
            }
        }

        private bool Reject(string reason)
        {
            LastRejectReason = reason;
            Log.Add(Time, EventType.CommandRejected, reason);
            return false;
        }

        private bool CmdSelectGuardType(GameCommand cmd)
        {
            if (cmd.payloadA < 0 || cmd.payloadA >= Config.guards.Length)
                return Reject("guard type out of range");
            SelectedGuardType = cmd.payloadA;
            Log.Add(Time, EventType.GuardTypeSelected, Config.guards[SelectedGuardType].id);
            return true;
        }

        private bool CmdPreviewPlacement(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (!CanBuild) return Reject("no building during a wave");
            if (cmd.payloadA < 0 || cmd.payloadA >= Battlefield.Slots.Length) return Reject("slot out of range");
            if (Guards[cmd.payloadA] != null) return Reject("slot occupied");
            if (!SlotUnlocked[cmd.payloadA]) return Reject("slot locked: " + cmd.payloadA);
            PendingSlot = cmd.payloadA;
            var g = Config.guards[SelectedGuardType];
            Log.Add(Time, EventType.PlacementPreview, g.id + " -> slot " + cmd.payloadA + " cost " + g.cost);
            return true;
        }

        private bool CmdConfirmPlacement(GameCommand cmd)
        {
            if (PendingSlot < 0) return Reject("no placement preview");
            if (Result != RunResult.Running) return Reject("run finished");
            if (!CanBuild) return Reject("no building during a wave");
            int slot = PendingSlot;
            if (Guards[slot] != null) { PendingSlot = -1; return Reject("slot occupied (stale preview)"); }
            if (!SlotUnlocked[slot]) { PendingSlot = -1; return Reject("slot locked (stale preview)"); }
            var g = Config.guards[SelectedGuardType];
            if (Crystals < g.cost) return Reject("not enough crystals: need " + g.cost + " have " + Crystals);
            Crystals -= g.cost;
            Guards[slot] = new GuardState { slot = slot, type = SelectedGuardType, hp = Config.guardMaxHp, alive = true, nextShotAt = Time };
            PendingSlot = -1;
            Log.Add(Time, EventType.GuardPlaced, g.id + " at slot " + slot + " -" + g.cost);
            return true;
        }

        private bool CmdCancelSelection(GameCommand cmd)
        {
            PendingSlot = -1;
            RiftEntryPreview = -1;
            RiftExitPreview = -1;
            Log.Add(Time, EventType.SelectionCanceled, "no resources spent");
            return true;
        }

        // M6 U08 守卫换防 (GDD §04): relocation happens ONLY in prep, base cost 10 crystals.
        // With U08 the FIRST relocation of each prep is free; the flag resets on every prep
        // entry (CheckWaveSettle). Idempotency comes from the shared command-key gate above.
        private bool CmdMoveGuard(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Prep) return Reject("relocation only during prep");
            int from = cmd.payloadA, to = cmd.payloadB;
            if (from < 0 || from >= Battlefield.Slots.Length || to < 0 || to >= Battlefield.Slots.Length) return Reject("slot out of range");
            if (from == to) return Reject("same slot");
            var g = Guards[from];
            if (g == null || !g.alive) return Reject("no live guard at source slot " + from);
            if (Guards[to] != null) return Reject("target slot occupied");
            bool free = UpgradeFreeRelocateEnabled && !_freeMoveUsed;
            int cost = free ? 0 : Config.moveCostCrystals;
            if (Crystals < cost) return Reject("not enough crystals: need " + cost + " have " + Crystals);
            Crystals -= cost;
            Guards[from] = null;
            g.slot = to;
            Guards[to] = g;               // keeps hp/type/cooldown; view layer re-seats the tower
            if (free) _freeMoveUsed = true;
            PendingSlot = -1;
            Log.Add(Time, EventType.GuardMoved,
                "slot " + from + "->" + to + " cost=" + cost + (free ? " (U08 first-free)" : "") + " crystals=" + Crystals);
            return true;
        }

        // V10 S26 加满放塔位置 (user 2026-11-18): buy a locked pad open during prep. Economy,
        // phase gate and wave requirement all live here — the panel only issues the command.
        private bool CmdUnlockSlot(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Prep) return Reject("slot unlock only during prep");
            int slot = cmd.payloadA;
            if (slot < 0 || slot >= SlotUnlocked.Length) return Reject("slot out of range");
            if (!Config.slotUnlockEnabled) return Reject("slot unlocking disabled");
            if (SlotUnlocked[slot]) return Reject("slot already unlocked: " + slot);
            int needWave = Config.SlotUnlockWave(slot);
            if (WaveIndex < needWave) return Reject("slot " + slot + " needs wave " + needWave + " cleared (at " + WaveIndex + ")");
            int cost = Config.SlotUnlockCost(slot);
            if (Crystals < cost) return Reject("not enough crystals: need " + cost + " have " + Crystals);
            Crystals -= cost;
            SlotUnlocked[slot] = true;
            PendingSlot = -1;                       // a purchase invalidates any stale preview
            Log.Add(Time, EventType.SlotUnlocked,
                "slot " + slot + " cost=" + cost + " crystals=" + Crystals);
            return true;
        }

        private bool CmdSelectRiftEntry(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Wave) return Reject("rift usable only during battle");
            if (cmd.payloadA < 0 || cmd.payloadA >= Battlefield.Nodes.Length) return Reject("node out of range");
            if (!Returns && !Battlefield.IsEntry(cmd.payloadA)) return Reject("not an entry gate: " + Battlefield.Nodes[cmd.payloadA].name);
            if (LinkActive) return Reject("link already active");
            RiftEntryPreview = cmd.payloadA;
            RiftExitPreview = -1;
            Log.Add(Time, EventType.RiftEntrySelected, Battlefield.Nodes[cmd.payloadA].name);
            return true;
        }

        private bool CmdSelectRiftExit(GameCommand cmd)
        {
            if (RiftEntryPreview < 0) return Reject("select entry first");
            if (LinkActive) return Reject("link already active");
            if (cmd.payloadA < 0 || cmd.payloadA >= Battlefield.Nodes.Length) return Reject("node out of range");
            if (!Battlefield.IsExit(cmd.payloadA) && !IsLinkAllowed(RiftEntryPreview, cmd.payloadA)) return Reject("not an exit gate: " + Battlefield.Nodes[cmd.payloadA].name);
            RiftExitPreview = cmd.payloadA;
            bool legal = IsLinkAllowed(RiftEntryPreview, cmd.payloadA);
            Log.Add(Time, EventType.RiftExitSelected,
                Battlefield.Nodes[RiftEntryPreview].name + ">" + Battlefield.Nodes[cmd.payloadA].name +
                (legal ? " (legal)" : " (ILLEGAL pair)"));
            return true;
        }

        private bool CmdActivateRift(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Wave) return Reject("rift usable only during battle");
            if (RiftEntryPreview < 0 || RiftExitPreview < 0) return Reject("incomplete link selection");
            if (!IsLinkAllowed(RiftEntryPreview, RiftExitPreview))
                return Reject("illegal directed pair " + Battlefield.Nodes[RiftEntryPreview].name + ">" + Battlefield.Nodes[RiftExitPreview].name);
            if (LinkActive) return Reject("link already active");
            if (Time < LinkReadyAt) return Reject("rift on cooldown");
            int cost = LinkCost(RiftEntryPreview);
            if (RiftEnergy < cost) return Reject("not enough rift energy");
            RiftEnergy -= cost;
            ActiveEntry = RiftEntryPreview;
            ActiveExit = RiftExitPreview;
            LinkSerial++;
            LinkActive = true;
            LinkActiveUntil = Time + Config.riftDurationS;
            LinkReadyAt = Time + Config.riftCooldownS;
            RiftEntryPreview = -1;
            RiftExitPreview = -1;
            Log.Add(Time, EventType.RiftActivated,
                Battlefield.Nodes[ActiveEntry].name + ">" + Battlefield.Nodes[ActiveExit].name +
                " serial=" + LinkSerial + " -" + cost + " energy, " + Config.riftDurationS + "s, cd " + Config.riftCooldownS + "s");
            // 长联 (U22, since 2026-11-27): the link draws in at once the units walking up to its entry, this close to
            // it; the rest walk through while it stays open.
            if (HasUpgrade(22))
                for (int i = Enemies.Count - 1; i >= 0; i--)
                {
                    var e = Enemies[i];
                    if (!CanTravel(e, ActiveEntry) || e.visitedLinkSerial == LinkSerial) continue;
                    var entry = Battlefield.Nodes[ActiveEntry];
                    if (e.lane == entry.lane && e.traveled <= entry.s && e.traveled >= entry.s - LinkInhaleRange)
                        Carry(e, ActiveEntry, ActiveExit, LinkSerial);
                }
            return true;
        }

        /// <summary>
        /// A unit goes through the open link `serial`, from `entryIndex` to `exitIndex`: it keeps its life and its marks,
        /// comes out at the exit, passes this link once and (余波, U23) takes more for a while.
        /// </summary>
        void Carry(EnemyState e, int entryIndex, int exitIndex, int serial)
        {
            var entry = Battlefield.Nodes[entryIndex];
            var exit = Battlefield.Nodes[exitIndex];
            e.lane = exit.lane;
            if (Battlefield.IsExit(entryIndex)) e.returned = true;
            else if (Gathers && Battlefield.IsExit(exitIndex)) e.pinnedUntil = Time + Config.ambushHoldS;
            float overflow = Gathers ? Math.Max(0f, e.traveled - entry.s) : 0f;
            e.traveled = exit.s + overflow;
            e.visitedLinkSerial = serial;
            if (UpgradeAfterwave) e.exposedUntil = Time + AfterwaveS;   // U23 余波: takes more from now on
            // U05 凝霜余径 (M6-T3): exiting enemy leaves a trail zone on the EXIT lane; followers passing it get
            // slowed (strongest-only via ApplySlow).
            if (UpgradeFrostTrailEnabled)
            {
                _trails.Add(new TrailZone { lane = e.lane, s = e.traveled, until = Time + TrailLifeS });
                Log.Add(Time, EventType.FrostTrail,
                    "enemy=" + e.id + " lane=" + e.lane + " s=" + e.traveled.ToString("0.##") + " life=" + TrailLifeS + "s");
            }
            Log.Add(Time, EventType.RiftRedirected,
                "enemy=" + e.id + " via " + entry.name + ">" + exit.name + " (visit locked serial=" + serial + ")");
        }

        private bool CmdBeginWave(GameCommand cmd)
        {
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Prep) return Reject("wave already running");
            if (BossPending)
            {
                // The Boss's wave: no spawn queue, the Boss and then its escorts and reinforcements.
                PhaseSerial++;
                Phase = RunPhase.Wave;
                PendingSlot = -1;
                _coreShieldCharges = CoreShieldsPerWave;
                _nextRegenAt = Time + Config.riftRegenIntervalS;
                StartBossBattle();
                OpenWaveRift(BossLane);
                Log.Add(Time, EventType.WaveStarted, "the " + Config.boss.name + "'s wave");
                return true;
            }
            if (WaveIndex >= Config.waves.Length) return Reject("all waves cleared");
            WaveIndex++;
            PhaseSerial++;
            Phase = RunPhase.Wave;
            PendingSlot = -1;
            _coreShieldCharges = CoreShieldsPerWave;
            BuildSpawnQueue(Config.waves[WaveIndex - 1]);
            _nextSpawnAt = Time + Config.firstSpawnDelayS;
            _nextRegenAt = Time + Config.riftRegenIntervalS;
            OpenWaveRift(BusiestSpawnLane());
            Log.Add(Time, EventType.WaveStarted, "wave " + WaveIndex + " enemies=" + _spawnQueue.Count);
            return true;
        }

        /// <summary>Each tide begins with a free, short rift opening so enemy transport is part of the first encounter.</summary>
        void OpenWaveRift(int lane)
        {
            if (lane < 0) return;
            int entry = Battlefield.Entries[lane % Battlefield.Entries.Length];
            int exit = -1;
            for (int i = 0; i < LinkCount; i++)
            {
                GetLink(i, out int candidateEntry, out int candidateExit);
                if (candidateEntry == entry && candidateExit >= 0 && IsLinkAllowed(candidateEntry, candidateExit))
                { exit = candidateExit; break; }
            }
            if (exit < 0) return;
            ActiveEntry = entry;
            ActiveExit = exit;
            LinkSerial++;
            LinkActive = true;
            LinkActiveUntil = Time + Config.riftDurationS;
            LinkReadyAt = Time + Config.riftCooldownS;
            RiftEntryPreview = RiftExitPreview = -1;
            Log.Add(Time, EventType.RiftActivated,
                Battlefield.Nodes[entry].name + ">" + Battlefield.Nodes[exit].name +
                " serial=" + LinkSerial + " wave opening, no energy cost, " + Config.riftDurationS + "s");
        }

        int BusiestSpawnLane()
        {
            int[] counts = new int[Battlefield.Entries.Length];
            foreach (SpawnPlan plan in _spawnQueue) counts[plan.lane]++;
            int lane = -1;
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] > 0 && (lane < 0 || counts[i] > counts[lane])) lane = i;
            return lane;
        }

        // ------------------------------------------------------------------ choosing an upgrade (2026-11-27)

        private bool CmdChooseUpgrade(GameCommand cmd)
        {
            if (!Config.upgradesEnabled) return Reject("upgrades are off");
            if (Result != RunResult.Running) return Reject("run finished");
            if (Phase != RunPhase.Prep) return Reject("an upgrade is chosen between waves");
            if (!UpgradeChoiceOpen) return Reject("no upgrade is on offer");
            int id = cmd.payloadA;
            if (Array.IndexOf(UpgradeOffers, id) < 0) return Reject("upgrade " + id + " is not on offer");
            if (!SetUpgrade(id, true)) return Reject("unknown upgrade " + id);
            if (id == 26)
                // 固基: every guard on the field gains half its old life, up to the new
                foreach (var g in Guards)
                    if (g != null && g.alive) g.hp = Math.Min(Config.guardMaxHp, g.hp + (Config.guardMaxHp - Config.upgradeBaseGuardHp));
            UpgradeChoiceOpen = false;
            UpgradesTaken++;
            Log.Add(Time, EventType.UpgradeChosen, "upgrade=" + id + " " + UpgradeNames[id] + " after wave " + WaveIndex);
            return true;
        }

        public bool HasUpgrade(int id)
        {
            switch (id)
            {
                case 1: return UpgradeFrostChainEnabled;
                case 2: return UpgradeArmorEchoEnabled;
                case 3: return UpgradeColdBurstEnabled;
                case 4: return UpgradeAmbushEnabled;
                case 5: return UpgradeFrostTrailEnabled;
                case 6: return UpgradeChainAftermathEnabled;
                case 7: return UpgradeChargeShotEnabled;
                case 8: return UpgradeFreeRelocateEnabled;
                case 9: return UpgradeEmergencySealEnabled;
                case 10: return UpgradeExitGuardEnabled;
                case 11: return UpgradeStunMarkEnabled;
                case 12: return UpgradeSynergyEnabled;
                default: return id >= 13 && id <= UpgradeCount && _numberUpgrade[id];
            }
        }

        bool SetUpgrade(int id, bool on)
        {
            switch (id)
            {
                case 1: UpgradeFrostChainEnabled = on; return true;
                case 2: UpgradeArmorEchoEnabled = on; return true;
                case 3: UpgradeColdBurstEnabled = on; return true;
                case 4: UpgradeAmbushEnabled = on; return true;
                case 5: UpgradeFrostTrailEnabled = on; return true;
                case 6: UpgradeChainAftermathEnabled = on; return true;
                case 7: UpgradeChargeShotEnabled = on; return true;
                case 8: UpgradeFreeRelocateEnabled = on; return true;
                case 9: UpgradeEmergencySealEnabled = on; return true;
                case 10: UpgradeExitGuardEnabled = on; return true;
                case 11: UpgradeStunMarkEnabled = on; return true;
                case 12: UpgradeSynergyEnabled = on; return true;
                default:
                    if (id < 13 || id > UpgradeCount) return false;
                    _numberUpgrade[id] = on;
                    RefreshUpgradeNumbers();   // from the base, through every upgrade held: taken once, never twice
                    return true;
            }
        }

        bool GuardTypeDeployed(int type)
        {
            if (type < 0) return false;
            foreach (var g in Guards) if (g != null && g.alive && g.type == type) return true;
            return false;
        }

        /// <summary>
        /// Whether an upgrade may be offered (GDD §04: filtered by the units the player has). The conditions are
        /// those the upgrade panel's catalogue assumed on 2026-11-26, moved into the rules so that the offer and
        /// what a card needs cannot disagree: 霜触导电 needs a frost and a piercer guard, 破甲回声 and 破阵标记 a
        /// piercer, 寒震 a bolt and a frost (since 2026-11-27; it was 折返弹道, a piercer or a frost), 落雷余波 霜触导电
        /// itself, 蓄势炮 a bolt, 共鸣接力 two kinds of guard.
        /// 13-26 (2026-11-27): the three cards of a tower need that tower on the field; the rift's, the core's and
        /// 固基 need nothing.
        /// </summary>
        bool UpgradeEligible(int id)
        {
            bool frost = GuardTypeDeployed(Config.GuardIndex("frost"));
            bool piercer = GuardTypeDeployed(Config.GuardIndex("piercer"));
            bool bolt = GuardTypeDeployed(Config.GuardIndex("bolt"));
            switch (id)
            {
                case 1: return frost && piercer;
                case 2:
                case 11: return piercer;
                case 3: return bolt && frost;
                case 6: return UpgradeFrostChainEnabled;
                case 7: return bolt;
                case 13:
                case 14:
                case 15: return bolt;
                case 16:
                case 17:
                case 18: return piercer;
                case 19:
                case 20:
                case 21: return frost;
                case 12:
                    int first = -1;
                    foreach (var g in Guards)
                    {
                        if (g == null || !g.alive) continue;
                        if (first < 0) first = g.type;
                        else if (g.type != first) return true;
                    }
                    return false;
                default: return true;       // 门后伏击, 凝霜余径, 守卫换防, 紧急封门, 要冲, 长联, 余波, 怒击, 护罩, 固基
            }
        }

        /// <summary>The offers of the prep before `wave` (the number of the wave to come).</summary>
        void RollUpgradeOffers(int wave)
        {
            for (int i = 0; i < UpgradeOffers.Length; i++) UpgradeOffers[i] = 0;
            UpgradeChoiceOpen = false;
            if (!Config.upgradesEnabled || wave < 2) return;   // the first prep of a run has no card, loaded or new
            var pool = new List<int>();
            for (int id = 1; id < UpgradeNames.Length; id++) if (!HasUpgrade(id) && UpgradeEligible(id)) pool.Add(id);
            var rng = new SeededRandom((int)((Mix(unchecked((uint)Seed * 0x27D4EB2Du ^ (uint)wave * 0x165667B1u)) + 0x9E3779B9u) & 0x7FFFFFFFu));
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.NextInt(0, i + 1), t = pool[i];
                pool[i] = pool[j]; pool[j] = t;
            }
            // One card a direction first (UpgradeFamily), then what is left in the shuffled order: three cards for
            // one tower are one choice written three times.
            int n = 0;
            var directions = new List<string>();
            for (int pass = 0; pass < 2 && n < UpgradeOffers.Length; pass++)
                for (int i = 0; i < pool.Count && n < UpgradeOffers.Length; i++)
                {
                    int id = pool[i];
                    if (Array.IndexOf(UpgradeOffers, id) >= 0) continue;
                    string direction = UpgradeFamily(id);
                    bool used = directions.Contains(direction);
                    if (used != (pass == 1)) continue;
                    directions.Add(direction);
                    UpgradeOffers[n++] = id;
                }
            UpgradeChoiceOpen = pool.Count > 0;
            if (UpgradeChoiceOpen) Log.Add(Time, EventType.UpgradeOffers, "wave " + wave + " offers=" + string.Join<int>(",", UpgradeOffers));
        }

        /// <summary>
        /// The direction a card belongs to. The cards on offer after a wave come from three different directions
        /// (2026-11-27): what they need decides it for the GDD's twelve (a card for two towers is 配合, one about
        /// leaving a link is 裂隙), and the fourteen of the same day belong to the tower or the thing they change.
        /// </summary>
        public static string UpgradeFamily(int id)
        {
            switch (id)
            {
                case 7: case 13: case 14: case 15: return "震弩";
                case 2: case 11: case 16: case 17: case 18: return "贯甲弩";
                case 19: case 20: case 21: return "掌霜仪";
                case 1: case 3: case 6: case 12: return "配合";
                case 4: case 5: case 10: case 22: case 23: return "裂隙";
                case 9: case 24: case 25: return "界核";
                default: return "守卫";     // 8 守卫换防, 26 固基
            }
        }

        // ------------------------------------------------------------------ wave spawn plan (seeded)

        private void BuildSpawnQueue(WaveDef wave)
        {
            int total = wave.runner + wave.armored + wave.spearman;
            if (total <= 0) return;
            int tRunner = Config.EnemyIndex("runner");
            int tArmored = Config.EnemyIndex("armored");
            int tSpear = Config.EnemyIndex("spearman");

            // Fill runners, then overwrite the tail with specials so threats reveal progressively.
            var types = new int[total];
            for (int i = 0; i < total; i++) types[i] = tRunner;
            int cursor = total - 1;
            for (int i = 0; i < wave.spearman && cursor >= 0; i++, cursor--) types[cursor] = tSpear;
            for (int i = 0; i < wave.armored && cursor >= 0; i++, cursor--) types[cursor] = tArmored;

            // Spawns are spread over RulesConfig.spawnWindowFraction of the wave duration, never closer than
            // spawnMinIntervalS, each jittered by the seed (GDD §07).
            float baseInterval = wave.durationS * Config.spawnWindowFraction / total;
            for (int i = 0; i < total; i++)
            {
                _spawnQueue.Enqueue(new SpawnPlan
                {
                    enemyType = types[i],
                    lane = _rng.NextInt(0, 3),
                    intervalAfterS = Math.Max(Config.spawnMinIntervalS, _rng.Jitter(baseInterval, Config.spawnJitter))
                });
            }
        }

        // ------------------------------------------------------------------ simulation tick

        public void Tick(float dt)
        {
            if (Result != RunResult.Running && Phase == RunPhase.Finished) return;
            Time += dt;

            // rift expiry
            if (LinkActive && Time >= LinkActiveUntil)
            {
                LinkActive = false;
                ActiveEntry = -1;
                ActiveExit = -1;
                Log.Add(Time, EventType.RiftClosed, "serial=" + LinkSerial);
            }

            // rift energy regen: battle time only, paused/prep does not accumulate (GDD §05)
            if (Phase == RunPhase.Wave && _nextRegenAt >= 0f && Time >= _nextRegenAt)
            {
                if (RiftEnergy < Config.riftEnergyMax) RiftEnergy++;
                _nextRegenAt += Config.riftRegenIntervalS;
            }

            // spawns
            if (Phase == RunPhase.Wave && _spawnQueue.Count > 0 && Time >= _nextSpawnAt)
            {
                SpawnPlan plan = _spawnQueue.Dequeue();
                var e = new EnemyState
                {
                    id = _enemySerial++,
                    type = plan.enemyType,
                    lane = plan.lane,
                    traveled = 0f,
                    hp = Config.enemies[plan.enemyType].hp,
                    nextSpearAt = 0f
                };
                Enemies.Add(e);
                _nextSpawnAt = Time + plan.intervalAfterS;
                Log.Add(Time, EventType.EnemySpawned, Config.enemies[e.type].id + " lane=" + e.lane + " id=" + e.id);
            }

            TickEnemies(dt);
            TickBoss(dt);                 // after the others have moved: its escorts keep its pace of the step before
            if (Result == RunResult.Running) TickGuards();
            if (Result == RunResult.Running) TickCore();
            CheckWaveSettle();
        }

        // ------------------------------------------------------------------ core attack

        /// <summary>How far an enemy is from the core (logic units; the core stands where the three lanes meet).</summary>
        private static float FromCore(EnemyState e) =>
            Vec2.Distance(Battlefield.CorePos, Battlefield.Lanes[e.lane].PointAt(e.traveled));

        /// <summary>The enemy nearest to the core inside its range (ties: the smaller id); null when there is none.</summary>
        private EnemyState PickCoreTarget()
        {
            EnemyState best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (!e.alive) continue;
                float d = FromCore(e);
                if (d > Config.coreRange) continue;
                if (d < bestD || (d == bestD && best != null && e.id < best.id)) { bestD = d; best = e; }
            }
            return best;
        }

        /// <summary>
        /// Lock, charge, release. The lock is logged when it begins and the bolt lands coreChargeS later on the
        /// enemy then nearest to the core inside the range (the locked one if it is still there), so a bolt is never
        /// seen to land on nothing and never follows an enemy out of the range. Nothing is spent when there is no
        /// target at the release. Damage goes through DamageEnemy like every other hit: armour, the kill bounty and
        /// the kill log are the same; the hit is named "core" so that the core's share is counted on its own.
        /// </summary>
        private void TickCore()
        {
            if (!Config.coreAttackEnabled || Phase != RunPhase.Wave) return;
            if (CoreCharging)
            {
                if (Time < CoreReleaseAt) return;
                var locked = Enemies.Find(e => e.id == CoreTargetId);
                EnemyState target = locked != null && locked.alive && FromCore(locked) <= Config.coreRange ? locked : PickCoreTarget();
                CoreTargetId = -1;
                if (target == null) return;
                CoreShotsFired++;
                CoreNextShotAt = Time + Config.coreAttackIntervalS;
                DamageEnemy(target, Config.coreDamage, Config.coreArmorIgnoredFraction, "core");
                Log.Add(Time, EventType.CoreShot, "enemy=" + target.id + " dmg=" + Config.coreDamage.ToString("0.##") +
                    (ReferenceEquals(target, locked) ? " locked" : " reacquired"));
                return;
            }
            if (Time < CoreNextShotAt) return;
            var pick = PickCoreTarget();
            if (pick == null) return;
            CoreTargetId = pick.id;
            CoreReleaseAt = Time + Config.coreChargeS;
            Log.Add(Time, EventType.CoreCharge, "enemy=" + pick.id + " type=" + pick.type + " release=" + Config.coreChargeS + "s");
        }

        private void TickEnemies(float dt)
        {
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var e = Enemies[i];
                if (!e.alive) { Enemies.RemoveAt(i); continue; }
                var def = Config.enemies[e.type];

                // Spearman keeps its GDD §06 authored values. The other minion types stop-and-attack live guards
                // (legacy V10 S2'') only while Config.minionMeleeEnabled is on and the type is one that stops
                // (Config.MeleeStops: every type until 2026-11-27). TEMPORARY BASELINE: on.
                float atkRange, atkDmg, atkInterval, atkCharge;
                var melee = !IsBoss(e) && Config.minionMeleeEnabled && Config.MeleeStops(e.type) ? Config.MeleeFor(e.type) : null;
                if (e.type == Config.EnemyIndex("spearman") && def.spearRange > 0f)
                {
                    atkRange = def.spearRange; atkDmg = def.spearDamage;
                    atkInterval = def.spearIntervalS; atkCharge = def.spearChargeS;
                }
                else if (melee != null)
                {
                    // the numbers themselves (legacy V10 S3) live in RulesConfig.minionMelee
                    atkRange = Config.minionMeleeRange;
                    atkDmg = melee.damage;
                    atkInterval = melee.intervalS;
                    atkCharge = Config.minionMeleeChargeS;
                }
                else { atkRange = 0f; atkDmg = 0f; atkInterval = 1f; atkCharge = 0.3f; }
                if (atkRange > 0f)
                {
                    var lanePos = Battlefield.Lanes[e.lane].PointAt(e.traveled);
                    int guardSlot = -1;
                    // V10 S23 hysteresis: keep the current engagement while that slot is
                    // alive and within 1.25x range; boundary flipping between fight/resume
                    // was why sustained dps never landed and minions walked on with hp>0.
                    if (e.engagedSlot >= 0 && e.engagedSlot < Guards.Length)
                    {
                        var cg = Guards[e.engagedSlot];
                        if (cg != null && cg.alive
                            && Vec2.Distance(Battlefield.Slots[e.engagedSlot].pos, lanePos) <= atkRange * Config.minionEngageHysteresis)
                            guardSlot = e.engagedSlot;
                    }
                    if (guardSlot < 0) guardSlot = FindNearestGuardSlot(lanePos, atkRange);
                    var g = guardSlot >= 0 ? Guards[guardSlot] : null;
                    bool liveGuard = g != null && g.alive;
                    e.engagedSlot = liveGuard ? guardSlot : -1;   // V10 S2'': persistent engage state
                    if (liveGuard)
                    {
                        if (!e.charging && Time >= e.nextSpearAt)
                        {
                            e.charging = true;
                            e.chargeUntil = Time + atkCharge;
                            Log.Add(Time, EventType.SpearTelegraph, "enemy=" + e.id + " type=" + e.type + " slot=" + guardSlot + " charge=" + atkCharge + "s");
                        }
                        else if (e.charging && Time >= e.chargeUntil)
                        {
                            e.charging = false;
                            e.nextSpearAt = Time + atkInterval;
                            g.hp -= atkDmg;
                            Log.Add(Time, EventType.SpearHitGuard, "enemy=" + e.id + " type=" + e.type + " slot=" + guardSlot + " -" + atkDmg);
                            if (g.hp <= 0f)
                            {
                                GuardFell(guardSlot);
                            }
                        }
                        continue; // holds position ONLY while actually engaging a live deployed guard
                    }
                    if (e.charging) e.charging = false; // no live target: cancel, resume march
                }

                if (IsBoss(e)) continue;   // Boss 位移与重击由 TickBossInternal 独占驱动；本循环递减遍历，continue 即跳到 i-1

                // U11 破阵标记: movement frozen while stunned (still damageable — DamageEnemy
                // runs in the guard pipeline, independent of this loop). No travel => no rift
                // crossing and no core arrival during the freeze.
                if (Time < e.stunUntil) continue;

                // U05 凝霜余径 (M6-T3): followers crossing a live trail zone get slowed.
                // Only re-arm on a NEW slow window (ApplySlow strongest-only; avoids log spam).
                if (UpgradeFrostTrailEnabled && Time >= e.slowUntil)
                {
                    for (int z = _trails.Count - 1; z >= 0; z--)
                    {
                        var tr = _trails[z];
                        if (Time >= tr.until) { _trails.RemoveAt(z); continue; }
                        if (tr.lane == e.lane && System.Math.Abs(e.traveled - tr.s) <= TrailHalfLen)
                        {
                            ApplySlow(e, Config.guards[2]);
                            break;
                        }
                    }
                }
                // movement with slow (strongest only, no stacking to zero)
                float eff = def.speed;
                if (Time < e.slowUntil) eff *= e.slowFactor;
                // An escort of the Boss keeps its pace while it marches behind it: it is the Boss's shield
                if (e.escort) eff = Math.Min(eff, EscortPace(e));
                if (Time < e.pinnedUntil) continue;
                float prevTraveled = e.traveled;
                e.traveled += eff * dt;

                // rift crossing -> redirect (keeps hp/status; one pass per link serial)
                if (LinkActive && e.visitedLinkSerial != LinkSerial && CanTravel(e, ActiveEntry))
                {
                    var entry = Battlefield.Nodes[ActiveEntry];
                    if (e.lane == entry.lane && prevTraveled <= entry.s && e.traveled >= entry.s)
                        Carry(e, ActiveEntry, ActiveExit, LinkSerial);
                }

                // core arrival (U09 shield absorbs first — see DamageCore)
                if (e.traveled >= Battlefield.Lanes[e.lane].totalLength)
                {
                    Enemies.RemoveAt(i);
                    DamageCore(def.coreDamage, "enemy=" + e.id, "core depleted at wave " + WaveIndex);
                    continue;
                }
            }
        }

        private int FindNearestGuardSlot(Vec2 pos, float range)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int s = 0; s < Guards.Length; s++)
            {
                var g = Guards[s];
                if (g == null || !g.alive) continue;
                float d = Vec2.Distance(pos, Battlefield.Slots[s].pos);
                if (d <= range && d < bestDist) { bestDist = d; best = s; }
            }
            return best;
        }

        private void TickGuards()
        {
            for (int s = 0; s < Guards.Length; s++)
            {
                var g = Guards[s];
                if (g == null || !g.alive) continue;
                var gdef = Config.guards[g.type];
                Vec2 gpos = Battlefield.Slots[s].pos;

                // V10 S23 sticky targeting: keep focus while the target lives, stays in
                // range and the lock is fresh; only then re-scan (GDD preference: enemy
                // furthest along its path). Focus fire is what makes towers actually kill.
                EnemyState target = null;
                if (g.targetEnemyId >= 0)
                {
                    for (int i = 0; i < Enemies.Count; i++)
                    {
                        var e = Enemies[i];
                        if (!e.alive || e.id != g.targetEnemyId) continue;
                        float d = Vec2.Distance(gpos, Battlefield.Lanes[e.lane].PointAt(e.traveled));
                        if (d <= gdef.range && Time - g.targetLockAt <= Config.guardStickyRescanS) target = e;
                        break;
                    }
                }
                if (target == null)
                {
                    float bestTraveled = float.MinValue;
                    for (int i = 0; i < Enemies.Count; i++)
                    {
                        var e = Enemies[i];
                        if (!e.alive) continue;
                        float d = Vec2.Distance(gpos, Battlefield.Lanes[e.lane].PointAt(e.traveled));
                        if (d <= gdef.range && e.traveled > bestTraveled) { bestTraveled = e.traveled; target = e; }
                    }
                    if (target != null) { g.targetEnemyId = target.id; g.targetLockAt = Time; }
                }

                // U07 蓄势炮 (M6): idle (no target) >= 1.2s arms ONE heavy shot (x2.2),
                // released by the next bolt shot once a target enters range. Continuous
                // fire never charges. Tracked every tick, independent of the shot cooldown;
                // pure GameState.Time arithmetic, no RNG => determinism unchanged.
                if (UpgradeChargeShotEnabled && gdef.id == "bolt")
                {
                    if (target == null)
                    {
                        if (g.idleSince < 0f) g.idleSince = Time;
                        if (!g.chargeReady && Time - g.idleSince >= ChargeIdleS)
                        {
                            g.chargeReady = true;
                            Log.Add(Time, EventType.ChargeShotReady, "slot=" + s + " idle>=" + ChargeIdleS + "s next shot x" + ChargeShotMul);
                        }
                    }
                    else g.idleSince = -1f;   // engaged: no accumulation during continuous fire
                }

                if (Time < g.nextShotAt) continue;
                if (target == null) continue;
                g.nextShotAt = Time + gdef.attackIntervalS * GuardRateMul(g);

                ApplyGuardShot(g, gdef, target);
            }
        }

        /// <summary>
        /// 共鸣接力 (U12, since 2026-11-27): a guard loads faster while a guard of another kind stands on its lane,
        /// on the pad in front of it or behind it. Until that day the card was a strike when two guards on
        /// neighbouring pad numbers hit one unit within a second, and the pad next to a guard sits on another lane or
        /// ten units away along its own: a run showed nothing of it. The pad before the core is on no lane.
        /// </summary>
        float GuardRateMul(GuardState g)
        {
            if (!UpgradeSynergyEnabled) return 1f;
            for (int s = 0; s < Guards.Length; s++)
            {
                var o = Guards[s];
                if (o == null || !o.alive || o.type == g.type || s == g.slot) continue;
                if (s / 2 == g.slot / 2) return SynergyRateMul;
            }
            return 1f;
        }

        private void ApplyGuardShot(GuardState g, GuardDef gdef, EnemyState primary)
        {
            // U07 蓄势炮 (M6): an armed heavy shot boosts THIS bolt shot (x2.2, one charge
            // consumed; the bolt's AoE carries the boosted damage to everyone it hits).
            float shotDamage = gdef.damage * GuardDamageMul(g);   // 要冲 (U10): 1, or 1.2 for a guard near an exit gate
            if (UpgradeChargeShotEnabled && gdef.id == "bolt" && g.chargeReady)
            {
                shotDamage = gdef.damage * GuardDamageMul(g) * ChargeShotMul;
                g.chargeReady = false;
                Log.Add(Time, EventType.ChargeShotFired,
                    "slot=" + g.slot + " x" + ChargeShotMul + " base=" + gdef.damage + " dmg=" + shotDamage.ToString("0.##"));
            }

            // Guided-shot settlement model (M6-T3): while a link is active, a single-target guard shot on the
            // ENTRY lane whose target already passed the entry is "guided" — it exits at the exit lane and settles
            // ONCE there on the unit nearest the exit (the original target takes no damage from this shot: no
            // duplication, GDD §05). Until 2026-11-27 the card then called 折返弹道 made it prefer a marked unit.
            if (gdef.aoeRadius <= 0f && LinkActive && ActiveEntry >= 0 && ActiveExit >= 0)
            {
                var entryN = Battlefield.Nodes[ActiveEntry];
                var exitN = Battlefield.Nodes[ActiveExit];
                if (entryN.lane != exitN.lane && g.slot / 2 == entryN.lane && primary.traveled > entryN.s)
                {
                    EnemyState chosen = null;
                    float best = float.MaxValue;
                    for (int i = 0; i < Enemies.Count; i++)
                    {
                        var e = Enemies[i];
                        if (!e.alive || e.lane != exitN.lane) continue;
                        float d = System.Math.Abs(e.traveled - exitN.s);
                        if (d < best) { best = d; chosen = e; }
                    }
                    if (chosen != null && !ReferenceEquals(chosen, primary))
                    {
                        DamageEnemy(chosen, shotDamage, gdef.armorIgnoredFraction,
                            "guided guard=" + g.type + " slot=" + g.slot, 1, -1);
                        Log.Add(Time, EventType.ProjectileReturn,
                            "guard=" + g.type + " slot=" + g.slot + " exit=" + exitN.name + " target=" + chosen.id);
                        if (gdef.slowFraction > 0f) ApplySlow(chosen, gdef);
                        return;   // settled once at the exit; no duplicate damage
                    }
                }
            }

            if (gdef.aoeRadius > 0f)
            {
                // bolt AoE: full damage to primary and everyone near it (impact = primary position). 寒震 (U03):
                // on a unit that is chilled the blast is ColdBurstRadius wider.
                float radius = gdef.aoeRadius + (UpgradeColdBurstEnabled && Time < primary.slowUntil ? ColdBurstRadius : 0f);
                Vec2 impact = Battlefield.Lanes[primary.lane].PointAt(primary.traveled);
                for (int i = Enemies.Count - 1; i >= 0; i--)
                {
                    var e = Enemies[i];
                    if (!e.alive) continue;
                    float d = Vec2.Distance(impact, Battlefield.Lanes[e.lane].PointAt(e.traveled));
                    if (d <= radius) DamageEnemy(e, shotDamage, gdef.armorIgnoredFraction, "guard=" + g.type + " slot=" + g.slot);
                }
            }
            else
            {
                var hit = DamageEnemy(primary, shotDamage, gdef.armorIgnoredFraction, "guard=" + g.type + " slot=" + g.slot);
                if (gdef.slowFraction > 0f) ApplySlow(primary, gdef);
                // Candidate rules of 2026-11-27, off unless their number is set (RulesConfig.piercerPierce, frostSplash).
                if (gdef.armorIgnoredFraction > 0f && Config.piercerPierce > 1) PierceThrough(g, gdef, primary, shotDamage);
                if (gdef.slowFraction > 0f && Config.frostSplash > 0f) ChillAround(g, gdef, primary, shotDamage);
                // U01 霜触导电 (M6): a piercer hit on a chilled unit chains to <=3 nearby targets. Only depth-0
                // guard shots start chains; chain hits (depth=1) never re-chain — the chain_depth guard against
                // infinite chains (GDD §08).
                if (UpgradeFrostChainEnabled && hit != null && gdef.armorIgnoredFraction >= 0.5f && Time < primary.slowUntil)
                    FrostChain(primary, gdef, hit.eventId);
            }
        }

        // A piercer bolt that goes on (Config.piercerPierce > 1): the units behind the one it was aimed at, along
        // the guard's line of fire, the nearest first, up to the count. They take the shot's damage, armour resolved
        // as for the first. Their hit is logged as "pierce" with the guard named and no flight: the view does not
        // send a bolt at them. How far either side of the line counts as on it: Config.piercerPierceWidth.
        private void PierceThrough(GuardState g, GuardDef gdef, EnemyState primary, float shotDamage)
        {
            Vec2 from = Battlefield.Slots[g.slot].pos;
            Vec2 at = Battlefield.Lanes[primary.lane].PointAt(primary.traveled);
            float dx = at.x - from.x, dy = at.y - from.y;
            float len = (float)System.Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-4f) return;
            dx /= len; dy /= len;
            float corridor = Config.piercerPierceWidth;
            var cands = new List<(EnemyState e, float d)>();
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (!e.alive || ReferenceEquals(e, primary)) continue;
                Vec2 p = Battlefield.Lanes[e.lane].PointAt(e.traveled);
                float px = p.x - at.x, py = p.y - at.y;
                float along = px * dx + py * dy, side = System.Math.Abs(-px * dy + py * dx);
                if (along < 0.05f || side > corridor) continue;
                cands.Add((e, along));
            }
            // deterministic order: along the line asc, id asc as tie-break (List.Sort is unstable)
            cands.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.e.id.CompareTo(b.e.id));
            int n = Math.Min(Config.piercerPierce - 1, cands.Count);
            for (int i = 0; i < n; i++)
                DamageEnemy(cands[i].e, shotDamage, gdef.armorIgnoredFraction, "pierce guard=" + g.type + " slot=" + g.slot);
        }

        // The frost tower's chill spreading (Config.frostSplash > 0): the units near the one that was hit take the
        // hit's damage and, if they stand, its slow. Logged as "chill" with the guard named and no flight.
        private void ChillAround(GuardState g, GuardDef gdef, EnemyState primary, float shotDamage)
        {
            Vec2 at = Battlefield.Lanes[primary.lane].PointAt(primary.traveled);
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var e = Enemies[i];
                if (!e.alive || ReferenceEquals(e, primary)) continue;
                if (Vec2.Distance(at, Battlefield.Lanes[e.lane].PointAt(e.traveled)) > Config.frostSplash) continue;
                DamageEnemy(e, shotDamage, gdef.armorIgnoredFraction, "chill guard=" + g.type + " slot=" + g.slot);
                if (e.alive) ApplySlow(e, gdef);
            }
        }

        // U01 霜触导电 (M6, GDD §08): chain damage = 80%/55%/35% of the original hit's weapon damage (60/40/25 until
        // 2026-11-27), nearest-first, each target on a 4s cooldown. Derived hits carry chainDepth=1 +
        // originEventId and resolve armor like the parent piercer shot.
        private void FrostChain(EnemyState origin, GuardDef gdef, int originEventId)
        {
            // every piercer hit on a chilled unit may start a chain (since 2026-11-27); the targets' cooldown keeps
            // a unit from being chained to twice in four seconds
            Vec2 pos = Battlefield.Lanes[origin.lane].PointAt(origin.traveled);
            // snapshot candidates first: DamageEnemy may remove kills from Enemies mid-loop
            var cands = new List<(EnemyState e, float d)>();
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (!e.alive || ReferenceEquals(e, origin)) continue;
                if (Time < e.frostChainCdUntil) continue;          // per-target 4s cooldown
                float d = Vec2.Distance(pos, Battlefield.Lanes[e.lane].PointAt(e.traveled));
                if (d <= FrostChainRadius) cands.Add((e, d));
            }
            // deterministic order: distance asc, id asc as tie-break (List.Sort is unstable)
            cands.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.e.id.CompareTo(b.e.id));
            int n = Math.Min(3, cands.Count);
            float[] frac = { 0.8f, 0.55f, 0.35f };
            for (int i = 0; i < n; i++)
            {
                var t = cands[i].e;
                t.frostChainCdUntil = Time + FrostChainCdS;
                DamageEnemy(t, gdef.damage * frac[i], gdef.armorIgnoredFraction,
                    "frostchain origin=" + origin.id + " frac=" + frac[i].ToString("0.##"),
                    chainDepth: 1, originEventId: originEventId);
                // U06 落雷余波 (M6-T3): the THIRD chain target emits a small AoE.
                // depth=2 so neither U01 (depth-0 gate) nor U06 (i==2 gate) re-triggers.
                if (i == 2 && UpgradeChainAftermathEnabled)
                {
                    Vec2 ap = Battlefield.Lanes[t.lane].PointAt(t.traveled);
                    int hits = 0;
                    for (int k = Enemies.Count - 1; k >= 0; k--)
                    {
                        var e2 = Enemies[k];
                        if (!e2.alive || ReferenceEquals(e2, t)) continue;
                        if (Vec2.Distance(ap, Battlefield.Lanes[e2.lane].PointAt(e2.traveled)) > AftermathRadius) continue;
                        DamageEnemy(e2, gdef.damage * AftermathFrac, gdef.armorIgnoredFraction,
                            "aftermath origin=" + t.id, chainDepth: 2, originEventId: originEventId);
                        hits++;
                    }
                    Log.Add(Time, EventType.ChainAftermath,
                        "origin=" + t.id + " radius=" + AftermathRadius + " frac=" + AftermathFrac + " hits=" + hits,
                        chainDepth: 2, originEventId: originEventId);
                }
            }
            Log.Add(Time, EventType.FrostChain,
                "origin=" + origin.id + " targets=" + n + " fracs=60/40/25 radius=" + FrostChainRadius + " cd=" + FrostChainCdS + "s",
                chainDepth: 1, originEventId: originEventId);
        }

        /// <summary>final = max(1, dmg * (1 - effectiveArmor)); piercer ignores half armor (GDD §06).
        /// M6: derived (chain) hits pass chainDepth/originEventId; returns the GuardHit event
        /// (null when the hit was a no-op) so U01 can link its chain to the origin event.</summary>
        private GameEvent DamageEnemy(EnemyState e, float damage, float armorIgnoredFraction, string source,
            int chainDepth = 0, int originEventId = -1)
        {
            if (!e.alive || Result != RunResult.Running) return null;
            var def = Config.enemies[e.type];
            float effArmor = def.armor * (1f - armorIgnoredFraction);
            if (UpgradeArmorEchoEnabled && Time < e.armorEchoUntil)
                effArmor = Math.Max(0f, effArmor - 0.15f); // U02 破甲回声
            float dmg = damage;
            if (IsBoss(e) && BossShielded) dmg *= Config.boss.escortShield;   // the shield of its escorts
            if (Time < e.slowUntil) dmg *= FrostbiteMul;            // 冻伤 (U21): a chilled unit takes more
            if (UpgradeAfterwave && Time < e.exposedUntil) dmg *= AfterwaveMul;   // 余波 (U23): so does one that just left a link
            if (UpgradeAmbushEnabled && e.visitedLinkSerial >= 0 && !e.ambushConsumed)
            {
                dmg *= AmbushMul;                       // U04 门后伏击 首击强化
                e.ambushConsumed = true;
            }
            float final = Math.Max(1f, dmg * (1f - effArmor));
            e.hp -= final;
            if (UpgradeArmorEchoEnabled && Time >= e.armorEchoUntil)
                e.armorEchoUntil = Time + 3f; // U02: refresh 3s armor break mark (non-stacking refresh)
            var hitEvent = Log.Add(Time, EventType.GuardHit,
                source + " -> enemy=" + e.id + " dmg=" + final.ToString("0.##") + " hp=" + Math.Max(0, e.hp).ToString("0.##") + " chainDepth=" + chainDepth,
                chainDepth, originEventId);
                if (IsBoss(e))
                {
                    BossHp = Math.Max(0f, BossHp - final);
                    if (BossHp <= 0) e.hp = 0;   // 走统一死亡结算
                }
            // U11 破阵标记 (M6, GDD §08): direct piercer hits on an armored (甲卒) accumulate;
            // the 3rd stuns it for 1.5s — once per enemy. Chain hits (depth>0) do not count;
            // other damage sources do not clear the counter (C-level: cumulative piercer pressure).
            // Counter lives on EnemyState; a fresh state per spawn => death/reuse resets it.
            if (UpgradeStunMarkEnabled && chainDepth == 0 && armorIgnoredFraction >= 0.5f
                && e.type == Config.EnemyIndex("armored") && !e.stunMarkConsumed && e.hp > 0f)
            {
                e.piercerStreak++;
                if (e.piercerStreak >= StunMarkHits)
                {
                    e.stunMarkConsumed = true;
                    e.stunUntil = Time + StunMarkS;
                    Log.Add(Time, EventType.StunMark,
                        "enemy=" + e.id + " piercerHits=" + e.piercerStreak + " stun=" + StunMarkS + "s (once per enemy)");
                }
            }
            if (e.hp <= 0f)
            {
                e.alive = false;
                Enemies.Remove(e);
                // per-kill bounty (RulesConfig.killBounty; the GDD pays nothing for a kill)
                Crystals += Config.killBounty;
                Log.Add(Time, EventType.EnemyKilled, "enemy=" + e.id + " (" + def.id + ")");
            }
            return hitEvent;
        }

        private void ApplySlow(EnemyState e, GuardDef gdef)
        {
            float factor = 1f - gdef.slowFraction;
            if (Time < e.slowUntil) e.slowFactor = Math.Min(e.slowFactor, factor); // strongest only
            else e.slowFactor = factor;
            e.slowUntil = Math.Max(e.slowUntil, Time + gdef.slowDurationS);
            Log.Add(Time, EventType.EnemySlowed, "enemy=" + e.id + " x" + e.slowFactor.ToString("0.##") + " " + gdef.slowDurationS + "s");
        }

        // ------------------------------------------------------------------ M6 U09 紧急封门
        // Active skill (GDD §08): early-close the active link when >=2s remain; the core
        // gains a 5s temporal shield that absorbs ALL core damage; once per wave.
        // Returns success + a short reason on refusal (phase/resource/cooldown gates).
        public string SealRiftBlockReason()
        {
            if (!UpgradeEmergencySealEnabled) return "U09 not owned";
            if (Result != RunResult.Running) return "run finished";
            if (Phase != RunPhase.Wave) return "battle phase only";
            if (!LinkActive) return "no active link";
            if (LinkActiveUntil - Time < SealMinRemainingS) return "link remaining < 2s";
            if (_sealUsedPhaseSerial == PhaseSerial) return "already used this wave";
            return null;   // null = ready
        }

        public bool SealRift(out string reason)
        {
            reason = SealRiftBlockReason();
            if (reason != null) { LastRejectReason = reason; return false; }
            float remaining = LinkActiveUntil - Time;
            LinkActive = false;
            ActiveEntry = -1;
            ActiveExit = -1;
            CoreShieldUntil = Time + SealShieldS;
            _sealUsedPhaseSerial = PhaseSerial;   // PhaseSerial is unique per wave (incl. boss wave)
            Log.Add(Time, EventType.RiftSealed,
                "serial=" + LinkSerial + " remaining=" + remaining.ToString("0.##") + "s shield=" + SealShieldS + "s wave=" + WaveIndex);
            reason = "ok";
            return true;
        }

        // Single core-damage settlement point (M6): U09 shield absorbs BEFORE core hp.
        // Normal-hit payload format is preserved verbatim for the existing probe contract.
        private void DamageCore(int amount, string source, string defeatReason)
        {
            if (Result != RunResult.Running) return;
            if (Time < CoreShieldUntil)
            {
                Log.Add(Time, EventType.CoreShieldAbsorbed,
                    source + " absorbed=" + amount + " shieldLeft=" + (CoreShieldUntil - Time).ToString("0.##") + "s");
                return;
            }
            if (_coreShieldCharges > 0)   // 护罩 (U25): one blow a wave the core does not feel
            {
                _coreShieldCharges--;
                Log.Add(Time, EventType.CoreShieldAbsorbed,
                    source + " absorbed=" + amount + " shieldLeft=" + _coreShieldCharges + " charge");
                return;
            }
            CoreHp = Math.Max(0, CoreHp - amount);
            Log.Add(Time, EventType.CoreHit, source + " -" + amount + " core=" + CoreHp);
            if (CoreHp <= 0) EndRun(RunResult.Defeat, defeatReason);
        }

        // ===== The Boss fight (2026-11-27). RulesConfig above BossDef says what each part does. =====
        private void StartBossBattle()
        {
            var b = Config.boss;
            int type = Config.EnemyIndex(b.id);
            var entry = Battlefield.Nodes[Battlefield.Entries[BossLane]];
            BossBattle = true;
            BossActive = true;
            BossPending = false;
            BossMaxHp = b.hp;
            BossHp = b.hp;
            BossPhase2At = b.hp * b.phase2HpFraction;
            BossPhase3At = b.hp * b.phase3HpFraction;
            BossPhase2 = BossPhase3 = false;
            BossShielded = BossSlamTelegraph = BossBreakTelegraph = BossAtCore = false;
            BossSlamSlot = -1;
            BossBreakExit = -1;
            var boss = new EnemyState
            {
                id = _enemySerial++,
                type = type,
                lane = BossLane,
                traveled = entry.s,          // it comes out of the outer gate of its lane; a link never carries it
                hp = b.hp,
                alive = true,
            };
            BossEnemyId = boss.id;
            Enemies.Add(boss);
            Log.Add(Time, EventType.EnemySpawned, Config.enemies[type].id + " lane=" + boss.lane + " id=" + boss.id);
            BossNextSlamAt = Time + b.firstSlamS;
            BossNextReinforceAt = Time + b.firstSlamS + 4f;
            BossEscortAt = Time + b.escortDelayS;
            Log.Add(Time, EventType.BossSpawned,
                b.id + " hp=" + BossHp + " through " + entry.name + " escorts=" + b.escorts + " in " + b.escortDelayS + "s");
        }

        /// <summary>The pace of the Boss now: its speed, half faster in 狂暴, by its chill; still while it breaks through a gate or stands at the forecourt.</summary>
        float BossSpeed(EnemyState boss)
        {
            if (BossBreakTelegraph || BossAtCore) return 0f;
            float v = Config.enemies[boss.type].speed * (BossPhase3 ? 1.5f : 1f);
            if (Time < boss.slowUntil) v *= boss.slowFactor;
            return v;
        }

        /// <summary>
        /// The pace an escort keeps: the Boss's while the Boss is alive on its lane, ahead of it by less than
        /// EscortKeep; otherwise its own. They march behind it, so a link opened at the gate in time takes them all.
        /// </summary>
        const float EscortKeep = 8f;
        float EscortPace(EnemyState escort)
        {
            var boss = BossUnit;
            if (boss == null || boss.lane != escort.lane) return float.MaxValue;
            float gap = boss.traveled - escort.traveled;
            if (gap < 0f || gap > EscortKeep) return float.MaxValue;
            return BossSpeed(boss);
        }

        /// <summary>How many living guards reach the stretch of `lane` from `fromS` to the core: what the Boss looks at when it breaks through a gate.</summary>
        public int GuardsCovering(int lane, float fromS)
        {
            int n = 0;
            var path = Battlefield.Lanes[lane];
            for (int s = 0; s < Guards.Length; s++)
            {
                var g = Guards[s];
                if (g == null || !g.alive) continue;
                float range = Config.guards[g.type].range;
                Vec2 pos = Battlefield.Slots[s].pos;
                for (float a = fromS; ; a += 0.5f)
                {
                    float at = Math.Min(a, path.totalLength);
                    if (Vec2.Distance(pos, path.PointAt(at)) <= range) { n++; break; }
                    if (at >= path.totalLength) break;
                }
            }
            return n;
        }

        /// <summary>
        /// 断界: the inner gate it will come out of, that of the side lane (any lane but its own) whose stretch to the
        /// core the fewest guards reach. Ties are drawn from the run's stream, so the same run breaks the same way.
        /// </summary>
        int WeakestExit(int bossLane)
        {
            var choices = new List<int>();
            int best = int.MaxValue;
            for (int n = 0; n < Battlefield.Nodes.Length; n++)
            {
                var gate = Battlefield.Nodes[n];
                if (!Battlefield.IsExit(n) || gate.lane == bossLane) continue;
                int cover = GuardsCovering(gate.lane, gate.s);
                if (cover < best) { best = cover; choices.Clear(); }
                if (cover == best) choices.Add(n);
            }
            return choices.Count == 0 ? -1 : choices[_rng.NextInt(0, choices.Count)];
        }

        private void TickBoss(float dt)
        {
            if (!BossBattle || !BossActive) return;
            var b = Config.boss;
            var boss = BossUnit;
            // It dies in the step of whoever dealt the last blow: DamageEnemy settles the kill as any kill (the view
            // lets it fall) and takes it off the field. The step after, its men stop coming and the run is won.
            if (boss == null)
            {
                if (BossHp <= 0f)
                {
                    BossActive = false;
                    BossShielded = BossSlamTelegraph = BossBreakTelegraph = false;
                    EndRun(RunResult.Victory, b.name + " defeated; core standing");
                }
                return;
            }
            if (BossHp <= 0f) return;

            // ---- phases, by its life (the thresholds are rounded once: BossPhase2At, BossPhase3At)
            if (!BossPhase2 && BossHp <= BossPhase2At)
            {
                BossPhase2 = true;
                BossBreakTelegraph = true;
                BossBreakUntil = Time + b.telegraphS;
                BossBreakExit = WeakestExit(boss.lane);
                var gate = Battlefield.Nodes[BossBreakExit];
                Log.Add(Time, EventType.BossPhase2, b.id + " breaks through a gate");
                Log.Add(Time, EventType.BossBreakTelegraph,
                    "exit=" + gate.name + " lane=" + gate.lane + " cover=" + GuardsCovering(gate.lane, gate.s) + " until=" + BossBreakUntil.ToString("0.##"));
            }
            if (!BossPhase3 && BossHp <= BossPhase3At)
            {
                BossPhase3 = true;
                Log.Add(Time, EventType.BossPhase3, b.id + " enraged");
            }

            // ---- the shield of its escorts
            bool shield = false;
            for (int i = 0; i < Enemies.Count && !shield; i++)
            {
                var e = Enemies[i];
                if (e.alive && e.escort && e.lane == boss.lane && Math.Abs(e.traveled - boss.traveled) <= b.escortRange) shield = true;
            }
            if (shield != BossShielded)
            {
                BossShielded = shield;
                Log.Add(Time, EventType.BossShield, shield ? "up" : "down");
            }

            // ---- where it is
            if (BossBreakTelegraph)
            {
                if (Time >= BossBreakUntil)
                {
                    BossBreakTelegraph = false;
                    int from = boss.lane;
                    var gate = Battlefield.Nodes[BossBreakExit];
                    boss.lane = gate.lane;
                    boss.traveled = gate.s;
                    BossAtCore = false;
                    Log.Add(Time, EventType.BossBroke, "from=" + from + " to=" + gate.name);
                }
            }
            else
            {
                var lane = Battlefield.Lanes[boss.lane];
                float stopAt = lane.totalLength - b.forecourt;
                if (boss.traveled < stopAt)
                {
                    boss.traveled = Math.Min(stopAt, boss.traveled + BossSpeed(boss) * dt);
                    if (boss.traveled >= stopAt && !BossAtCore)
                    {
                        BossAtCore = true;
                        BossNextMeleeAt = Time + 1f;
                        Log.Add(Time, EventType.BossAtCore, b.id + " stands at the forecourt");
                    }
                }
            }
            if (BossAtCore && Result == RunResult.Running && Time >= BossNextMeleeAt)
            {
                BossNextMeleeAt = Time + b.meleeIntervalS;
                Log.Add(Time, EventType.BossStrike, "core -" + b.meleeCoreDamage);
                DamageCore(b.meleeCoreDamage, "boss strike", "core broken by the " + b.id);
            }

            // ---- the slam: announced on the pad of a living guard (the core when no guard is left)
            if (BossSlamTelegraph)
            {
                if (Time >= BossSlamTelegraphUntil)
                {
                    BossSlamTelegraph = false;
                    int slot = BossSlamSlot;
                    BossSlamSlot = -1;
                    var g = slot >= 0 ? Guards[slot] : null;
                    if (g != null && g.alive)
                    {
                        g.hp -= b.slamGuardDamage;
                        Log.Add(Time, EventType.BossSlamHit, "slot=" + slot + " guard -" + b.slamGuardDamage + " hp=" + Math.Max(0f, g.hp).ToString("0.##"));
                        if (g.hp <= 0f) GuardFell(slot);
                    }
                    else
                    {
                        Log.Add(Time, EventType.BossSlamHit, "slot=" + slot + " core -" + b.slamCoreDamage);
                        DamageCore(b.slamCoreDamage, "boss slam slot=" + slot, "core depleted under the " + b.id + "'s slam");
                    }
                }
            }
            else if (Time >= BossNextSlamAt)
            {
                var pads = new List<int>();
                for (int s = 0; s < Guards.Length; s++) if (Guards[s] != null && Guards[s].alive) pads.Add(s);
                BossSlamSlot = pads.Count == 0 ? -1 : pads[_rng.NextInt(0, pads.Count)];
                BossSlamTelegraph = true;
                BossSlamTelegraphUntil = Time + b.telegraphS;
                BossNextSlamAt = Time + b.slamIntervalS * (BossPhase3 ? 0.6f : 1f);
                Log.Add(Time, EventType.BossSlamTelegraph,
                    "slot=" + BossSlamSlot + (BossSlamSlot < 0 ? " (no guard: the core)" : "") + " until=" + BossSlamTelegraphUntil.ToString("0.##") + " phase3=" + BossPhase3);
            }

            // ---- its escorts come out of the gate behind it
            if (BossEscortAt >= 0f && Time >= BossEscortAt)
            {
                BossEscortAt = -1f;
                int armoured = Config.EnemyIndex("armored");
                var entry = Battlefield.Nodes[Battlefield.Entries[BossLane]];
                for (int i = 0; i < b.escorts && Enemies.Count < 64; i++)
                {
                    var escort = new EnemyState
                    {
                        id = _enemySerial++, type = armoured, lane = BossLane,
                        traveled = Math.Max(0.2f, entry.s - 0.5f * (b.escorts - i)), hp = Config.enemies[armoured].hp, alive = true, escort = true,
                    };
                    Enemies.Add(escort);
                    Log.Add(Time, EventType.EnemySpawned, Config.enemies[armoured].id + " lane=" + escort.lane + " id=" + escort.id + " escort");
                }
            }

            // ---- its reinforcements: ordinary soldiers out of an outer gate
            if (Time >= BossNextReinforceAt)
            {
                BossNextReinforceAt = Time + b.reinforceIntervalS * (BossPhase3 ? 0.5f : BossPhase2 ? 0.75f : 1f);
                int lane = _rng.NextInt(0, Battlefield.Lanes.Length);
                int runners = 2, armoured = 1, spearmen = BossPhase2 ? 1 : 0;
                SpawnGroup(lane, Config.EnemyIndex("runner"), runners);
                SpawnGroup(lane, Config.EnemyIndex("armored"), armoured);
                SpawnGroup(lane, Config.EnemyIndex("spearman"), spearmen);
                Log.Add(Time, EventType.BossReinforce, "lane=" + lane + " runner=" + runners + " armoured=" + armoured + " spearman=" + spearmen);
            }
        }

        /// <summary>
        /// A guard is destroyed: its pad is empty again, and a guard may be placed there as on any empty pad (the
        /// crystals for it, during a wave since 2026-11-27). Until that day the dead guard stayed on its pad as long
        /// as the run lasted, and the pad answered "slot occupied" to the end of the run.
        /// </summary>
        void GuardFell(int slot)
        {
            var g = Guards[slot];
            if (g != null) g.alive = false;
            Guards[slot] = null;
            Log.Add(Time, EventType.GuardDestroyed, "slot=" + slot);
        }

        /// <summary>`n` soldiers of a type come out of the outer gate of `lane`, a step apart.</summary>
        void SpawnGroup(int lane, int type, int n)
        {
            var entry = Battlefield.Nodes[Battlefield.Entries[lane]];
            for (int i = 0; i < n && Enemies.Count < 64; i++)
            {
                var e = new EnemyState
                {
                    id = _enemySerial++, type = type, lane = lane,
                    traveled = Math.Max(0.2f, entry.s - 0.5f * (n - i)), hp = Config.enemies[type].hp, alive = true,
                };
                Enemies.Add(e);
                Log.Add(Time, EventType.EnemySpawned, Config.enemies[type].id + " lane=" + lane + " id=" + e.id);
            }
        }

        private void CheckWaveSettle()
        {
            if (Phase != RunPhase.Wave) return;
            if (_spawnQueue.Count > 0 || Enemies.Count > 0) return;
            if (Result != RunResult.Running) return;

            // reward exactly once per wave (idempotent set)
            if (!_rewardsPaid.Contains(WaveIndex))
            {
                int reward = Config.waves[WaveIndex - 1].rewardCrystal;
                _rewardsPaid.Add(WaveIndex);
                Crystals += reward;
                Log.Add(Time, EventType.WaveRewardPaid, "wave " + WaveIndex + " +" + reward + " crystals=" + Crystals);
            }

            // rift energy top-up: to at least 3, keep 4, cap 4 (GDD §04)
            RiftEnergy = Math.Min(Config.riftEnergyMax, Math.Max(RiftEnergy, Config.riftEnergyPerWaveMin));

            if (WaveIndex >= Config.waves.Length)
            {
                if (Config.bossBattleEnabled && !BossBattle)
                {
                    // The prep before the Boss (2026-11-27): a fourth card, the reward of the fourth wave to spend,
                    // and the links of its fight. The next BeginWave starts it.
                    PhaseSerial++;
                    Phase = RunPhase.Prep;
                    _freeMoveUsed = false;
                    CoreTargetId = -1;
                    BossPending = true;
                    RollChart(WaveIndex + 1);
                    RollUpgradeOffers(WaveIndex + 1);
                    Log.Add(Time, EventType.BossIncoming, "the " + Config.boss.name + " comes when the next wave is begun");
                    Log.Add(Time, EventType.WaveCleared, "wave " + WaveIndex + " settled; the prep before the " + Config.boss.name);
                }
                else
                {
                    // (With the Boss on, the run is won the moment it falls: by TickBoss the step after, or here in
                    // the same step when nothing else stands on the field. The fight is over either way, so its
                    // marks are cleared here too: the view must not go on drawing a Boss that is down.)
                    if (BossBattle)
                    {
                        BossActive = false;
                        BossShielded = BossSlamTelegraph = BossBreakTelegraph = BossAtCore = false;
                        BossSlamSlot = -1;
                    }
                    EndRun(RunResult.Victory, BossBattle ? Config.boss.name + " defeated; core standing" : "all waves cleared");
                }
            }
            else
            {
                PhaseSerial++;
                Phase = RunPhase.Prep;
                _freeMoveUsed = false;   // U08: first relocation of THIS prep is free again
                CoreTargetId = -1;       // no bolt is pending across a wave
                RollChart(WaveIndex + 1);   // the next wave's links are known from now on
                RollUpgradeOffers(WaveIndex + 1);   // and the upgrades on offer in this prep (none when they are off)
                Log.Add(Time, EventType.WaveCleared, "wave " + WaveIndex + " settled; prep for " + (WaveIndex + 1));
            }
        }

        private void EndRun(RunResult result, string reason)
        {
            if (Result != RunResult.Running) return; // single transition only
            Result = result;
            ResultReason = reason;
            Phase = RunPhase.Finished;
            Log.Add(Time, result == RunResult.Victory ? EventType.Victory : EventType.Defeat, reason);
        }

        // ------------------------------------------------------------------ M6-T2 save support (GDD §13)
        // Additive only: no existing mechanics touched. Snapshot/Validate live in SaveOps
        // (SaveData.cs); ApplyPrepSnapshot needs private-field access so it lives here.
        // Disk IO is Battle.SaveBridge's job — the rules core stays pure C#.

        /// <summary>Authoritative run seed passed to the ctor (read-only view of _rng.Seed;
        /// the save DTO requires the seed and _rng is private). No mechanics change.</summary>
        public int Seed => _rng.Seed;

        /// <summary>Capture the current state as a prep-safe-point DTO (see SaveOps.Snapshot;
        /// SaveBridge gates the Prep/Running safe-point condition before writing).</summary>
        public SaveData Snapshot() => SaveOps.Snapshot(this);

        /// <summary>Restore a validated prep safe point (GDD §13: in-flight projectiles and
        /// live enemies are never saved and never restored). Returns null on success,
        /// otherwise the refusal reason — on refusal the state is left completely untouched.
        /// On success the run resumes at Phase=Prep, Result=Running with Time=0 (a fresh
        /// battle segment); RunId keeps its current value (the save's runId is metadata).</summary>
        public string ApplyPrepSnapshot(SaveData d)
        {
            string problem = SaveOps.Validate(d);
            if (problem != null) return problem;
            // Config-range gates (SaveOps.Validate is config-independent)
            if (d.waveIndex >= Config.waves.Length)
                return "waveIndex beyond last prep point: " + d.waveIndex + " >= " + Config.waves.Length;
            if (d.coreHp <= 0 || d.coreHp > Config.coreHp)
                return "coreHp out of range: " + d.coreHp;
            if (d.riftEnergy > Config.riftEnergyMax)
                return "riftEnergy above max: " + d.riftEnergy;
            for (int i = 0; i < d.guardTypes.Length; i++)
                if (d.guardTypes[i] >= Config.guards.Length)
                    return "guard type out of range: " + d.guardTypes[i];

            // ---- economy / run position ----
            WaveIndex = d.waveIndex;
            PhaseSerial = d.phaseSerial;
            CoreHp = d.coreHp;
            Crystals = d.crystals;
            RiftEnergy = d.riftEnergy;
            Time = 0f;                       // new segment clock
            Phase = RunPhase.Prep;
            Result = RunResult.Running;
            ResultReason = "";

            // ---- guards: rebuild occupied slots at full hp (prep safe point) ----
            for (int s = 0; s < Guards.Length; s++) Guards[s] = null;
            // V10 S26: placement economy travels with the save (a bought pad never re-locks).
            // With unlocking disabled the config still dictates every pad open.
            for (int s = 0; s < SlotUnlocked.Length; s++)
                SlotUnlocked[s] = !Config.slotUnlockEnabled || (d.slotUnlockMask & (1 << s)) != 0;
            for (int i = 0; i < d.guardSlots.Length; i++)
            {
                int slot = d.guardSlots[i];
                Guards[slot] = new GuardState
                {
                    slot = slot,
                    type = d.guardTypes[i],
                    hp = Config.guardMaxHp,
                    alive = true,
                    nextShotAt = 0f,
                    // idleSince/chargeReady keep their fresh defaults (-1 / false)
                };
            }

            // ---- upgrade set (id -> flag): all twelve since 2026-11-27. Until then 3, 5, 6 and 12 were not restored
            // and a save made after choosing one of them lost it; the fourteen of the same evening are ids whose
            // numbers SetUpgrade recomputes. The offers of this prep are rolled again; if the save says the choice
            // was already made, no card may be taken. ----
            for (int id = 1; id < UpgradeNames.Length; id++) SetUpgrade(id, id < d.upgrades.Length && d.upgrades[id]);
            UpgradesTaken = 0;
            for (int id = 1; id < d.upgrades.Length && id < UpgradeNames.Length; id++) if (d.upgrades[id]) UpgradesTaken++;
            for (int s = 0; s < Guards.Length; s++) if (Guards[s] != null) Guards[s].hp = Config.guardMaxHp;   // 固基 raises a guard's life: whole again at a prep
            RollUpgradeOffers(d.waveIndex + 1);
            if (d.upgradeTaken) UpgradeChoiceOpen = false;

            // ---- battle residue: a prep save never carries combat forward ----
            Enemies.Clear();
            _spawnQueue.Clear();
            _nextSpawnAt = 0f;
            _nextRegenAt = -1f;              // regen re-arms on BeginWave (battle time only)
            LinkActive = false;
            ActiveEntry = -1;
            ActiveExit = -1;
            LinkActiveUntil = 0f;
            LinkReadyAt = -999f;             // cooldown cleared with the new segment
            RiftEntryPreview = -1;
            RiftExitPreview = -1;
            PendingSlot = -1;
            CoreShieldUntil = -1f;           // U09 shield never spans a prep
            CoreTargetId = -1;               // the core's bolt never spans a prep
            CoreReleaseAt = -1f;
            CoreNextShotAt = -1f;
            RollChart(d.waveIndex + 1);      // the chart is a function of the seed and the wave: the same links come back
            _sealUsedPhaseSerial = -1;
            _freeMoveUsed = false;           // U08: first relocation of this prep is free
            _executedCommands.Clear();       // fresh segment => fresh command-idempotency space
            _rewardsPaid.Clear();
            for (int w = 1; w <= WaveIndex; w++) _rewardsPaid.Add(w); // paid before the save
            // Boss: prep safe points never occur mid-boss (the boss wave starts from the prep before it, and no
            // save is taken after that prep began: Validate refuses a waveIndex beyond the last wave); reset to
            // dormant defaults for a clean re-entry.
            BossBattle = false;
            BossActive = false;
            BossPending = false;
            BossHp = 0f;
            BossMaxHp = 0f;
            BossPhase2At = 0f;
            BossPhase3At = 0f;
            BossPhase2 = false;
            BossPhase3 = false;
            BossEnemyId = -1;
            BossNextSlamAt = 0f;
            BossNextReinforceAt = 0f;
            BossEscortAt = 0f;
            BossSlamTelegraph = false;
            BossSlamTelegraphUntil = 0f;
            BossSlamSlot = -1;
            BossBreakTelegraph = false;
            BossBreakUntil = 0f;
            BossBreakExit = -1;
            BossAtCore = false;
            BossNextMeleeAt = 0f;
            BossShielded = false;

            Log.Add(0f, EventType.CommandAccepted,
                "PREP_SNAPSHOT_APPLIED run=" + RunId + " saveRun=" + d.runId +
                " wave=" + WaveIndex + " serial=" + PhaseSerial +
                " core=" + CoreHp + " crystals=" + Crystals + " rift=" + RiftEnergy);
            return null;
        }

        // ===== M7-T1 hero slice settlement (GDD §15: shared rules, not a new combat) =====
        // AoE strike around a world-space point; reuses the authoritative DamageEnemy
        // pipeline (armor/ambush/echo/stun/bounty all apply). chainDepth=0 (direct hit).
        public GameEvent HeroStrike(Vec2 pos, float radius, float damage, string source)
        {
            GameEvent first = null;
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var e = Enemies[i];
                if (!e.alive) continue;
                var ep = Battlefield.Lanes[e.lane].PointAt(e.traveled);
                if (Vec2.Distance(ep, pos) > radius) continue;
                var ev = DamageEnemy(e, damage, 0f, source);
                if (first == null) first = ev;
            }
            return first;
        }
    }
}
