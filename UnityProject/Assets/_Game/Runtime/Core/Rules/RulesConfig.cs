// Authoritative rules config: every number the rules play with lives in this one file (guards, enemies, waves,
// economy, rift, difficulty scaling, minion melee, wave pacing). Read or tune numbers here, nowhere else.
//
// TEMPORARY BASELINE (2026-11-25) - NOT A DECISION, of the three number sets the user has to pick from
// (Docs/OPEN_DECISIONS.md, item 6):
//   A. the GDD tables (§04, §06, §07)        - has never been played in a build
//   B. these defaults, unscaled              - has never been played in a build either
//   C. these defaults x difficulty scaling   - what runs today (GameState.ApplyDifficulty)
// A simulator comparison of the three is in Evidence/Balance/ (Docs/VERIFICATION_LOG.md, section 8).
// 2026-11-27: within set C the user let this day's work change the numbers of the rift, the layout, the core's
// attack and the towers, enemies and waves (Docs/VERIFICATION_LOG.md 9.38 and 9.39). Each change says so where it
// stands, and NumberSets has the earlier numbers as the sets "q102" and "q104" to measure against and to play.
// An earlier version of this header pointed at Content/data/rules.baseline.json and a drift test.
// Neither exists in this repository.
using System;

namespace BeyondSight.Core.Rules
{
    [Serializable]
    public sealed class GuardDef
    {
        public string id;
        public string name;
        public int cost;
        public float damage;
        public float attackIntervalS;
        public float range;
        public float aoeRadius;              // bolt only
        public float armorIgnoredFraction;   // piercer: 0.5
        public float slowFraction;           // frost: 0.35
        public float slowDurationS;          // frost: 2
    }

    [Serializable]
    public sealed class EnemyDef
    {
        public string id;
        public string name;
        public float hp;
        public float speed;
        public float armor;
        public int coreDamage;
        public float spearRange;      // C-level candidate, GDD未定值: 3.0
        public float spearDamage;     // GDD §06: 12
        public float spearChargeS;    // GDD §06: 1.2
        public float spearIntervalS;  // GDD §06: 3
    }

    [Serializable]
    public sealed class WaveDef
    {
        public int durationS;
        public int rewardCrystal;
        public int runner;
        public int armored;
        public int spearman;
    }

    /// <summary>
    /// 断界将, the Boss of the last wave (2026-11-27, Docs/VERIFICATION_LOG.md 9.41). It comes when the four waves are
    /// cleared, after a prep of its own, and its fight is three phases, each one answered on the field:
    ///   卫从  four armoured soldiers come out of the gate behind it (escortDelayS) and march behind it at its pace;
    ///         while one is within escortRange of it, it takes only escortShield of the damage. They are ordinary
    ///         soldiers: a rift link open at that gate as they come through carries them off, and the shield goes down.
    ///   断界  at phase2HpFraction of its life it stands still for telegraphS and breaks through a rift gate: it comes
    ///         out of the inner gate of the side lane whose stretch to the core has the fewest guards in reach.
    ///   狂暴  at phase3HpFraction: slams and reinforcements come faster and it walks half faster.
    ///   重击  every slamIntervalS (telegraphS of warning, a ring on the pad) it slams the pad of a living guard: the
    ///         guard takes slamGuardDamage and is destroyed when its life is gone (the pad is empty again, and a
    ///         guard may be placed there during the wave since the same day); an empty pad at the moment of the slam,
    ///         or no guard left, costs the core slamCoreDamage.
    ///   援军  every reinforceIntervalS two runners and an armoured soldier come out of an outer gate (a spearman too
    ///         from the second phase on): ordinary enemies, a rift carries them.
    ///   At the forecourt it stops and strikes the core every meleeIntervalS for meleeCoreDamage.
    /// The first five fields are the GDD's; the rest were added on 2026-11-27. allowedToTeleport is not read.
    /// The numbers are the simulator's (9.41): with them the scripted sensible build wins three runs in five of the
    /// fight, and four in five when it rifts the escorts away.
    /// </summary>
    [Serializable]
    public sealed class BossDef
    {
        public string id;
        public string name;
        public float hp;
        public float phase2HpFraction;
        public float telegraphS;
        public bool allowedToTeleport;
        public float phase3HpFraction = 0.35f;
        public int escorts = 4;
        public float escortDelayS = 6f;           // they come out of the gate this long after the Boss
        public float escortShield = 0.35f;        // the share of damage the Boss takes while an escort is near
        public float escortRange = 5f;            // ... "near": this close to it on its lane (logic units)
        public float slamGuardDamage = 120f;      // a slam on a pad: the guard there takes this (a whole guard of 260 stands two)
        public int slamCoreDamage = 6;            // ... an empty pad: the core takes this
        public float firstSlamS = 8f;
        public float slamIntervalS = 12f;         // phase 1 and 2; 狂暴: 0.6 of it
        public float reinforceIntervalS = 12f;    // phase 1; 断界 0.75; 狂暴 0.5
        public float meleeIntervalS = 3f;         // at the forecourt it strikes the core
        public int meleeCoreDamage = 5;
        public float forecourt = 2.5f;            // logic units from the end of the lane where it stops
    }

    /// <summary>Melee attack of a minion that is not throwing a spear: damage per hit and time between hits.</summary>
    [Serializable]
    public sealed class MeleeDef
    {
        public string enemy;      // enemy id
        public float damage;
        public float intervalS;
    }

    /// <summary>How one difficulty scales the baseline numbers. Applied once, in GameState.ApplyDifficulty.</summary>
    [Serializable]
    public sealed class DifficultyScale
    {
        public float countFactor;    // enemy count multiplier
        public float speedFactor;   // enemy speed multiplier
        public float damageFactor;  // guard damage multiplier
        public int startCrystals;
        public int guardHp;
        public float rewardFactor;  // wave reward multiplier
    }

    // PRODUCTION PATCH P1 (see Docs/RULES_PROVENANCE.md): explicit difficulty replaces the
    // legacy BS_DIFFICULTY environment variable (hidden switch).
    public enum Difficulty { Easy, Standard, Challenge }

    /// <summary>
    /// Which links one wave allows (2026-11-27). The outer gates L1, M1, R1 are the entries of a link, the inner
    /// gates L2, M2, R2 its exits. Fixed plays the four directed pairs of GDD §03 (Battlefield.PermittedPairs),
    /// the same in every wave. Every other mode rolls one chart per wave from the run's seed, and the chart is
    /// known during the prep before the wave, so a player can lay the defence out for it:
    ///   Permutation  every entry leads to one exit and no exit is fed twice (6 charts; same-lane links included)
    ///   Cycle         a Permutation without same-lane links (2 charts)
    ///   CrossLane     every entry leads to one exit on another lane; two entries may share an exit (8 charts)
    ///   AnyLane       every entry leads to any inner gate (27 charts)
    /// A link never leads away from the core: an enemy always comes out of the exit nearer to it than it went in.
    /// </summary>
    public enum RiftChartMode { Fixed, Permutation, Cycle, CrossLane, AnyLane, Gather, Tactical }

    public sealed class RulesConfig
    {
        public const string ContentVersion = "rules.baseline.json@2026-11-09 / GDD_initial_C_not_balanced";

        // PRODUCTION PATCH P1: difficulty is data, and a config is scaled at most once.
        public Difficulty difficulty = Difficulty.Standard;
        public bool difficultyApplied;

        public int coreHp = 100;
        public int crystalsStart = 90;
        public int riftEnergyMax = 4;
        public int riftCost = 2;
        public float riftDurationS = 8f;        // 6 until 2026-11-27 (9.38: 8 s carries 2.0 units per opening against 1.7)
        public float riftCooldownS = 18f;      // counted from activation
        public float riftRegenIntervalS = 12f; // battle time only
        public int riftEnergyPerWaveMin = 3;   // top up to at least this at wave settle
        public int moveCostCrystals = 10;      // P3 feature, reserved

        // Which links each wave allows (RiftChartMode). The chart of a wave is a function of the run's seed and
        // the wave number (GameState.RollChart), so a wave always gets the same chart in the same run.
        // 2026-11-27 (Docs/VERIFICATION_LOG.md 9.38): CrossLane. In the simulator, under the economy below, the
        // links a wave allows used well were worth per run, in core life kept against the same build without the
        // rift, for four builds (six guards, four guards, a piercer before the core, a mixed build): the fixed pairs
        // +11.2 / +18.0 / +6.8 / +7.1, a random Permutation (same-lane links included) +6.8 / +9.9 / +6.1 / +2.8,
        // the two Cycles +10.3 / +14.2 / +7.5 / +4.1, CrossLane +10.2 / +15.2 / +7.0 / +3.9, AnyLane +6.8 / +10.3 /
        // +6.4 / +2.7. Used blindly or wrongly every mode lost 2 to 19. The modes with same-lane links are the
        // weakest: a link that stays on a lane only shortens the walk. Cycle and CrossLane are worth the same;
        // CrossLane has eight charts to Cycle's two.
        public RiftChartMode riftChartMode = RiftChartMode.Tactical;
        public float ambushHoldS = 2.8f;

        // The core defends itself (2026-11-27): it locks the enemy nearest to it inside coreRange, charges for
        // coreChargeS, and releases one jade bolt. It never fires between two releases sooner than
        // coreAttackIntervalS. It is the last line, not a seventh guard: in the simulator (same economy, 200 seeds)
        // these numbers kept per run 6 core life for a six-guard build that lost 25 without them, 10 for a
        // four-guard build that lost 37, and 1 to 2 for builds that lost little; with no guard at all the core still
        // fell. The core dealt 1 to 4 % of all damage. More damage changed nothing; what limits it is one bolt at a
        // time (Docs/VERIFICATION_LOG.md 9.38).
        public bool coreAttackEnabled = true;
        public float coreRange = 5.2f;                 // slightly wider last line: 8.3 m in the world
        public float coreDamage = 16f;                 // a modest increase so the wider last line matters
        public float coreAttackIntervalS = 0.52f;      // 2.5x release cadence including the 0.6s charge
        public float coreChargeS = 0.6f;               // lock to release; the target may die meanwhile
        public float coreArmorIgnoredFraction = 0f;

        // Upgrades between waves (2026-11-27). After each cleared wave, upgradeChoices upgrades the player does not
        // hold are on offer during the prep that follows, three from three different directions (GameState.UpgradeFamily);
        // one may be taken with the ChooseUpgrade command, or none. The first prep of a run has no card.
        //   1-12  the GDD §08 twelve, filtered by the guards on the field (GDD §04). Their effects are rules that were
        //         already here, none reachable before 2026-11-27: nothing could set their flags. That evening four of
        //         them were given another effect and one another number, after measuring every card in the simulator
        //         (Docs/VERIFICATION_LOG.md 9.40): 折返弹道 -> 寒震 (U03), 裂隙回收 -> 要冲 (U10), 共鸣接力 (U12) 12 -> 30.
        //   13-26 the fourteen of the same evening: three for each tower, two for the rift, one for the core's bolt,
        //         the core's shield and the guards' life. Most change numbers, written in place into this config and
        //         recomputed from the copies below (GameState.RefreshUpgradeNumbers).
        // Off: no offer, the command refused: the runs of Docs/VERIFICATION_LOG.md 9.39 ("-bsCandidate runtime+upgrades=off").
        public bool upgradesEnabled = true;
        public int upgradeChoices = 3;

        // The numbers as they are before any upgrade. GameState.TakeUpgradeBase fills them once per config, by the
        // first state built on it, after the difficulty has been applied; nothing else writes them. Not data.
        [NonSerialized] public GuardDef[] upgradeBaseGuards;
        [NonSerialized] public float upgradeBaseCoreDamage, upgradeBaseCoreIntervalS, upgradeBaseRiftDurationS, upgradeBaseChill;
        [NonSerialized] public int upgradeBasePierce, upgradeBaseGuardHp;
        [NonSerialized] public bool upgradeBaseSet;

        // Ranges are the legacy "real lane coverage" values (V10 S22), not the GDD's 4.5 / 6.0 / 4.0.
        //
        // The three roles (2026-11-27, Docs/VERIFICATION_LOG.md 9.39). Until that day the three towers were three
        // rates of one shot: in the simulator any build won, a random one included, and a bolt on every slot did as
        // well as any mixture. Now each tower is for one enemy and poor against another:
        //   bolt     area shot: for the packs of runners. 22 on the unit hit and on every unit within 1.3 of it.
        //            Against an armoured soldier (armour 0.6) one hit takes 8.8 life, 10.6 on Standard: bolts alone
        //            do not get through.
        //   piercer  one heavy bolt in 2.2 s that goes through the unit it hits and on through the next one behind
        //            it on its line (piercerPierce), half the armour ignored: for armoured columns and for spearmen,
        //            whom it outranges. Alone it loses half its runs to the runners it cannot bring down fast enough.
        //   frost    a chill that spreads to the units round the one hit (frostSplash) and slows them to 35 % for
        //            2 s; its own damage is next to nothing. Slowed units walk in a bunch: the bolt's area shot and
        //            the piercer's line both find more behind the first.
        // In the simulator, 150 seeds, Standard as scaled below: a sensible build with all three wins every run with
        // 42 to 60 core life left, a bolt on every slot wins 4 %, a piercer on every slot 47 %, a frost on every
        // slot never, a random build 53 % (Evidence/TowerRoles07).
        public GuardDef[] guards =
        {
            new GuardDef { id="bolt",    name="震弩",   cost=40, damage=22f, attackIntervalS=1.5f, range=5.5f, aoeRadius=1.3f, armorIgnoredFraction=0f,  slowFraction=0f,    slowDurationS=0f },
            new GuardDef { id="piercer", name="贯甲弩", cost=50, damage=55f, attackIntervalS=2.2f, range=7.0f, aoeRadius=0f,   armorIgnoredFraction=0.5f, slowFraction=0f,    slowDurationS=0f },
            new GuardDef { id="frost",   name="掌霜仪", cost=35, damage=10f,  attackIntervalS=1.2f, range=5.5f, aoeRadius=0f,   armorIgnoredFraction=0f,  slowFraction=0.35f, slowDurationS=2f },
        };

        // 2026-11-27: an armoured soldier has 200 life behind armour 0.6 (160 behind 0.45), a runner costs the core
        // 2 when it gets through (1), and the spearman throws from 5.5 units (3). The lanes pass 5.0 to 6.1 units
        // from the pads, so with 3 the spearman never had a guard in reach and never threw in any run; with 5.5 it
        // stops in front of a tower and wears it down (about 80 throws a run, one to two towers lost), which is what
        // it is for. Its other numbers are the GDD's.
        // 断界将 (the Boss, 2026-11-27): 700 life behind armour 0.5, walking 0.35 units a second: a piercer's bolt
        // takes 49.7 off it, a bolt's shot 13.2. It is slow on purpose: it can be chilled.
        public EnemyDef[] enemies =
        {
            new EnemyDef { id="runner",   name="疾影",   hp=50f,  speed=1.6f,  armor=0f,    coreDamage=2, spearRange=0f,  spearDamage=0f,  spearChargeS=0f,   spearIntervalS=0f },
            new EnemyDef { id="armored",  name="甲卒",   hp=200f, speed=0.85f, armor=0.6f,  coreDamage=3, spearRange=0f,  spearDamage=0f,  spearChargeS=0f,   spearIntervalS=0f },
            new EnemyDef { id="spearman", name="掷矛者", hp=90f,  speed=1.0f,  armor=0.1f,  coreDamage=2, spearRange=5.5f, spearDamage=12f, spearChargeS=1.2f, spearIntervalS=3f },
            new EnemyDef { id="break_general", name="断界将", hp=700f, speed=0.35f, armor=0.5f, coreDamage=0, spearRange=0f, spearDamage=0f,  spearChargeS=0f,   spearIntervalS=0f },
        };

        // G5 density pass (user verdict 2026-11-15: 同屏 15+ 形成塔防压强, per
        // concept-04 enemy wall): counts ~2.4x, spawn interval auto-shortens
        // (durationS*0.55/total) -> W3/W4 hold 15-20 concurrent walkers.
        // These are the unscaled sizes (set B). The GDD §07 has 8 / 8+3 / 7+4+3 / 10+4+4 in 30/45/55/65 s.
        public WaveDef[] waves =
        {
            new WaveDef { durationS=40, rewardCrystal=52, runner=18, armored=0,  spearman=0 },
            new WaveDef { durationS=45, rewardCrystal=55, runner=16, armored=8,  spearman=0 },
            new WaveDef { durationS=50, rewardCrystal=58, runner=18, armored=10, spearman=8 },
            new WaveDef { durationS=55, rewardCrystal=64, runner=22, armored=12, spearman=10 },
        };

        // 2026-11-27 (Docs/VERIFICATION_LOG.md 9.41): a guard may be placed while a wave runs, as in any tower
        // defence. Until then placement was a prep command only, so a guard the Boss's slam destroyed could not be
        // replaced until the run was over; now the crystals a player keeps are what they rebuild with. The scripted
        // players place in the prep as before. Off: "no building during a wave", as before
        // ("-bsCandidate "runtime+buildInWave=off"").
        public bool buildInWave = true;

        // On since 2026-11-27 (Docs/VERIFICATION_LOG.md 9.41; it was off from the first build, and the fight it had
        // was never shown): the four waves cleared, there is a prep for the 断界将 (a fourth card, the wave's
        // reward, the rift chart of the fight), then its wave. Victory is its defeat; off: the run is won when the
        // fourth wave settles, as before ("-bsCandidate "runtime+boss=off"").
        public bool bossBattleEnabled = true;

        public BossDef boss = new BossDef
        {
            id = "break_general", name = "断界将", hp = 700f,
            phase2HpFraction = 0.7f, telegraphS = 2f, allowedToTeleport = false
        };

        // V10 S22: all three towers out-range the 4.5 melee engage ring (bolt 5.5 / piercer 7.0 / frost 5.5).
        // Guard durability: user feedback "两下就被小兵打爆" -> 100 HP died in ~2 minion
        // volleys under a clustered wave; raised to 260 (same GDD durability class, just a
        // survivable number) so towers get to play their fire cycle. The GDD §06 says 100.
        public int guardMaxHp = 260;

        // ---- V10 S26 放塔位置解锁 (user 2026-11-18: "加满放塔的位置", GDD §04) ----
        // A slot whose cost and wave requirement are both 0 is UNLOCKED at boot. Defaults are
        // all-zero on purpose: P1 placement rules stay bit-identical, so the D5 sim diff is 0
        // and the unlock economy is opt-in (evidence/design levers below set real prices).
        public bool slotUnlockEnabled = true;
        public int[] slotUnlockCost = { 0, 0, 0, 0, 0, 0 };   // crystals to unlock; 0 = free at boot
        public int[] slotUnlockWave = { 0, 0, 0, 0, 0, 0 };   // waves that must be cleared first

        // ======================= moved here from GameState.cs on 2026-11-25 (values unchanged) =======================
        // All of it is TEMPORARY BASELINE (see the file header).

        /// <summary>
        /// Crystals per enemy killed. The GDD §04 pays nothing for a kill ("击杀不额外叠加奖励"); legacy G5 balance
        /// paid 3. 2026-11-27: 0, as the GDD says (Docs/VERIFICATION_LOG.md 9.38). With 3 a run earned about 630
        /// crystals and ended with 330 to 410 unspent: every pad could be filled and the choice of what to build
        /// where went away. A wave's reward is the income now.
        /// </summary>
        public int killBounty = 2;

        /// <summary>How long a guard keeps its target before re-scanning (focus fire; kill pace). Legacy V10 S23.</summary>
        public float guardStickyRescanS = 2.5f;

        // Wave pacing: spawns are spread over this share of the wave duration, never closer than the minimum
        // interval, each jittered by the seed. The GDD §07 only asks for a seed-bound, readable rhythm.
        public float spawnWindowFraction = 0.55f;
        public float spawnMinIntervalS = 0.6f;
        public float spawnJitter = 0.2f;
        public float firstSpawnDelayS = 0.5f;

        // Whether minions other than the spearman stop and attack guards (legacy V10 S2''): minionMeleeEnabled is
        // the switch, and minionMeleeRunner / minionMeleeArmoured below say which types do.
        public bool minionMeleeEnabled = true;
        public float minionMeleeRange = 4.5f;
        public float minionMeleeChargeS = 0.35f;      // wind-up before a melee hit
        public float minionEngageHysteresis = 1.25f;  // keeps attacking while the guard is within range x this

        // ---- candidate studies of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.39); adopted the same day.
        // Which minion types stop to fight a live guard they come within range of. Until 2026-11-27 every type did:
        // the first guard on a lane held the whole wave on its engage ring, so nothing behind that guard ever fired
        // (Evidence/Q104_mixed2: the piercer on the second pad of a lane did not hit once in four waves while the
        // guard on the first pad stood), the units stood in a bunch where the bolt's area shot was best and the
        // piercer's single bolt worst, and a unit that stands still gains nothing from being slowed. One reason the
        // bolt alone held the field. Now only the spearman stops to fight, as the GDD §06 says (OPEN_DECISIONS
        // item 6): runners and armoured soldiers walk on past the towers to the core. A number set can have the old
        // rule back with "+meleeRunner=on+meleeArmoured=on" (NumberSets).
        public bool minionMeleeRunner = false;
        public bool minionMeleeArmoured = false;
        /// <summary>How many units one piercer bolt passes through: the one aimed at, then the next behind it on the bolt's line, the nearest first (1: the target alone, as before 2026-11-27).</summary>
        public int piercerPierce = 2;
        /// <summary>Radius (logic units) round a unit hit by the frost tower in which other units are chilled too: the hit's damage and its slow (0: the target alone, as before 2026-11-27).</summary>
        public float frostSplash = 1.6f;
        /// <summary>Half-width (logic units) of the corridor a piercing bolt goes on through, either side of its line (with piercerPierce).</summary>
        public float piercerPierceWidth = 0.8f;
        public MeleeDef[] minionMelee =
        {
            new MeleeDef { enemy = "armored",  damage = 5f, intervalS = 1.9f },
            new MeleeDef { enemy = "spearman", damage = 4f, intervalS = 2.2f },   // only used if its spearRange were 0
            new MeleeDef { enemy = "runner",   damage = 3f, intervalS = 1.5f },   // also the fallback for other types
        };

        // Difficulty scaling, applied once per config by GameState.ApplyDifficulty. Order: Easy, Standard, Challenge.
        // 2026-11-27: startCrystals 160 / 150 / 130 -> 120 / 90 / 70 with the kill bounty at 0. A run on Standard now
        // earns 90 + 252 in wave rewards, about six guards, for seven pads: which six, and of what, is the build.
        // (GDD §04: 开局90.) The other factors are unchanged.
        // Later the same day (9.39), with the three roles above: the wave sizes of the table as written are what
        // Standard plays (countFactor 1.0; it was 0.65), Easy has what Standard had (0.65), Challenge 1.2, and the
        // reward factor is 1.0 on Standard and Challenge (1.1). On Standard a run then earns 90 + 229, five to six
        // guards. In the simulator (150 seeds): Easy, every build wins, a random one included; Standard, a sensible
        // build wins every run with 42 to 60 core life left, a random build 53 %, a bolt on every slot 4 %;
        // Challenge, a sensible build wins 76 to 91 % (Evidence/TowerRoles07). The speeds, the guard damage factors
        // and the guards' life are as before.
        public DifficultyScale[] difficultyScale =
        {
            new DifficultyScale { countFactor = 0.65f, speedFactor = 0.8f, damageFactor = 1.35f, startCrystals = 120, guardHp = 320, rewardFactor = 1.1f },
            new DifficultyScale { countFactor = 1.0f,  speedFactor = 0.9f, damageFactor = 1.2f,  startCrystals = 90,  guardHp = 260, rewardFactor = 1.0f },
            new DifficultyScale { countFactor = 1.2f,  speedFactor = 1.0f, damageFactor = 1.25f, startCrystals = 90,  guardHp = 300, rewardFactor = 1.0f },
        };

        /// <summary>The scaling row of the config's difficulty (Easy 0, Standard 1, Challenge 2).</summary>
        public DifficultyScale Scaling
        {
            get
            {
                switch (difficulty)
                {
                    case Difficulty.Easy: return difficultyScale[0];
                    case Difficulty.Challenge: return difficultyScale[2];
                    default: return difficultyScale[1];   // Standard
                }
            }
        }

        /// <summary>Melee numbers for an enemy type. The runner row is the fallback; null when the table is empty.</summary>
        public MeleeDef MeleeFor(int enemyType)
        {
            if (minionMelee == null || minionMelee.Length == 0) return null;
            string id = enemyType >= 0 && enemyType < enemies.Length ? enemies[enemyType].id : null;
            MeleeDef fallback = null;
            foreach (var m in minionMelee)
            {
                if (m == null) continue;
                if (m.enemy == "runner") fallback = m;
                if (m.enemy == id) return m;
            }
            return fallback;
        }

        /// <summary>Whether a minion of this type stops to fight a guard it comes within range of (the two flags above; an unknown type is treated as the runner).</summary>
        public bool MeleeStops(int enemyType)
        {
            string id = enemyType >= 0 && enemyType < enemies.Length ? enemies[enemyType].id : "runner";
            if (id == "runner") return minionMeleeRunner;
            if (id == "armored") return minionMeleeArmoured;
            return true;
        }

        /// <summary>Boot state of a slot: cost>0 or wave>0 means it starts LOCKED.</summary>
        public bool SlotUnlockedAtBoot(int slot)
        {
            if (!slotUnlockEnabled) return true;
            int cost = slotUnlockCost != null && slot < slotUnlockCost.Length ? slotUnlockCost[slot] : 0;
            int wave = slotUnlockWave != null && slot < slotUnlockWave.Length ? slotUnlockWave[slot] : 0;
            return cost <= 0 && wave <= 0;
        }

        public int SlotUnlockCost(int slot) =>
            slotUnlockCost != null && slot >= 0 && slot < slotUnlockCost.Length ? slotUnlockCost[slot] : 0;

        public int SlotUnlockWave(int slot) =>
            slotUnlockWave != null && slot >= 0 && slot < slotUnlockWave.Length ? slotUnlockWave[slot] : 0;

        public static RulesConfig Default() => new RulesConfig();

        public int GuardIndex(string id)
        {
            for (int i = 0; i < guards.Length; i++) if (guards[i].id == id) return i;
            return -1;
        }

        public int EnemyIndex(string id)
        {
            for (int i = 0; i < enemies.Length; i++) if (enemies[i].id == id) return i;
            return -1;
        }
    }
}
