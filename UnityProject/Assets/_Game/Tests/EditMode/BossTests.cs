// The Boss fight of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.41): the prep before it, its escorts and their shield, the
// break through a rift gate, its slam, its reinforcements, what defeats it and what it does to the core. What is
// checked here is the shape of the rules; how hard the fight is, is the simulator's to say (Evidence/Boss01-06).
using System.Collections.Generic;
using BeyondSight.Core.Rules;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class BossTests
    {
        const float Dt = 0.05f;

        /// <summary>Empty waves, no difficulty scaling, 400 crystals so that a test can place what it needs.</summary>
        static RulesConfig Quiet(bool boss)
        {
            var c = new RulesConfig { riftChartMode = RiftChartMode.CrossLane, difficultyApplied = true, bossBattleEnabled = boss, crystalsStart = 400 };
            for (int i = 0; i < c.waves.Length; i++)
                c.waves[i] = new WaveDef { durationS = 40, rewardCrystal = 0, runner = 0, armored = 0, spearman = 0 };
            return c;
        }

        static bool Do(GameState gs, CommandType t, int a = 0) =>
            gs.ApplyCommand(CommandFactory.Create(t, gs.RunId, gs.PhaseSerial, a));

        static void TickFor(GameState gs, float seconds)
        {
            int n = (int)(seconds / Dt + 0.5f);
            for (int i = 0; i < n; i++) gs.Tick(Dt);
        }

        static void Place(GameState gs, string guardId, int slot)
        {
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex(guardId)), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, slot), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
        }

        static int Count(GameState gs, EventType type, string payload = null)
        {
            int n = 0;
            foreach (var e in gs.Log.Events) if (e.type == type && (payload == null || e.payload == payload)) n++;
            return n;
        }

        /// <summary>The link of the fight that leads out of the middle outer gate (M1): its entry and exit, or -1.</summary>
        static void MiddleLink(GameState gs, out int entry, out int exit)
        {
            entry = exit = -1;
            for (int i = 0; i < gs.LinkCount; i++) { gs.GetLink(i, out int a, out int b); if (a == 2) { entry = a; exit = b; } }
        }

        /// <summary>Plays the four empty waves. With the Boss on, the state then stands in the prep before it.</summary>
        static GameState ToTheBossPrep(int seed, bool boss)
        {
            var gs = new GameState(Quiet(boss), seed, "boss-" + seed);
            for (int w = 1; w <= 4; w++)
            {
                Assert.AreEqual(RunPhase.Prep, gs.Phase, "prep before wave " + w);
                Assert.IsTrue(Do(gs, CommandType.BeginWave), gs.LastRejectReason);
                for (int n = 0; gs.Phase != RunPhase.Prep && gs.Result == RunResult.Running && n < 400; n++) gs.Tick(Dt);
            }
            return gs;
        }

        /// <summary>The prep before the Boss, guards placed as `setup` wants, and the Boss's wave begun.</summary>
        static GameState BossWave(int seed, System.Action<GameState> setup = null)
        {
            var gs = ToTheBossPrep(seed, true);
            setup?.Invoke(gs);
            Assert.IsTrue(Do(gs, CommandType.BeginWave), gs.LastRejectReason);
            Assert.IsTrue(gs.BossBattle && gs.BossActive, "the Boss stands on the field");
            return gs;
        }

        [Test]
        public void Boss_Off_TheRunIsWonWhenTheFourthWaveSettles()
        {
            GameState gs = ToTheBossPrep(3, false);
            Assert.AreEqual(RunResult.Victory, gs.Result);
            Assert.AreEqual(0, Count(gs, EventType.BossIncoming));
        }

        [Test]
        public void Boss_On_TheFourthWaveIsFollowedByAPrepOfItsOwn_WithAFourthCard()
        {
            GameState gs = ToTheBossPrep(5, true);
            Assert.AreEqual(RunResult.Running, gs.Result, "the run is not won yet");
            Assert.AreEqual(RunPhase.Prep, gs.Phase);
            Assert.IsTrue(gs.BossPending);
            Assert.IsFalse(gs.BossBattle);
            Assert.AreEqual(1, Count(gs, EventType.BossIncoming));
            Assert.IsTrue(gs.UpgradeChoiceOpen, "a fourth card is on offer before the Boss");
            var ids = new HashSet<int>();
            foreach (int id in gs.UpgradeOffers) Assert.IsTrue(ids.Add(id), "three different cards: " + string.Join<int>(",", gs.UpgradeOffers));
            Assert.AreEqual(3, ids.Count);
            Assert.IsFalse(string.IsNullOrEmpty(gs.ChartText()), "the fight has its links: the rift can be used in it");
            Assert.IsFalse(Do(gs, CommandType.SelectRiftEntry, 2), "but not yet: the rift opens in a wave only");

            Assert.IsTrue(Do(gs, CommandType.BeginWave), gs.LastRejectReason);
            Assert.IsTrue(gs.BossBattle && gs.BossActive && !gs.BossPending);
            Assert.AreEqual(RunPhase.Wave, gs.Phase);
            Assert.AreEqual(1, Count(gs, EventType.BossSpawned));
            Assert.AreEqual(5, Count(gs, EventType.WaveStarted), "four waves and the Boss's");
        }

        [Test]
        public void Boss_ItComesOutOfTheMiddleOuterGate_AndIsNeverCarriedByALink()
        {
            GameState gs = BossWave(3);
            var boss = gs.BossUnit;
            Assert.IsNotNull(boss);
            Assert.AreEqual(gs.BossLane, boss.lane);
            Assert.AreEqual(Battlefield.Nodes[2].s, boss.traveled, 0.001f, "at the middle outer gate");
            Assert.AreEqual(gs.Config.boss.hp, gs.BossHp);
            Assert.AreEqual(gs.Config.boss.hp, gs.BossMaxHp);
            Assert.IsTrue(gs.IsBoss(boss));
            Assert.AreEqual(1, gs.Enemies.Count, "alone at first: its escorts come later");

            // A link open at that gate carries everything that walks through it but the Boss.
            MiddleLink(gs, out int entry, out int exit);
            Assert.IsTrue(entry >= 0, "the chart links the middle outer gate to an inner gate");
            Assert.IsTrue(Do(gs, CommandType.SelectRiftEntry, entry));
            Assert.IsTrue(Do(gs, CommandType.SelectRiftExit, exit));
            Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
            float before = boss.traveled;
            TickFor(gs, 4f);
            Assert.AreEqual(gs.BossLane, boss.lane, "still on its own lane");
            Assert.Greater(boss.traveled, before, "and walking");
            Assert.AreEqual(0, Count(gs, EventType.RiftRedirected));
        }

        [Test]
        public void Boss_Escorts_MarchBehindItAtItsPace_AndAreItsShield()
        {
            GameState gs = BossWave(7);
            var cfg = gs.Config.boss;
            TickFor(gs, cfg.escortDelayS + 0.3f);
            int escorts = 0;
            foreach (var e in gs.Enemies) if (e.escort) escorts++;
            Assert.AreEqual(cfg.escorts, escorts, "its escorts came out of the gate behind it");
            Assert.IsTrue(gs.BossShielded, "an escort near it: the shield is up");
            Assert.AreEqual(1, Count(gs, EventType.BossShield));
            var boss = gs.BossUnit;
            TickFor(gs, 5f);
            foreach (var e in gs.Enemies)
                if (e.escort)
                {
                    Assert.AreEqual(boss.lane, e.lane);
                    Assert.Less(e.traveled, boss.traveled, "they march behind it");
                    Assert.LessOrEqual(boss.traveled - e.traveled, cfg.escortRange + 0.01f, "and keep close: still inside the shield's reach");
                }
            Assert.IsTrue(gs.BossShielded);
        }

        [Test]
        public void Boss_TheShieldTakesTheEdgeOffEveryHit()
        {
            // The same guard, the same shot: with its escorts near the Boss the shot does escortShield of its damage.
            // Real escorts, out of the gate behind it as the rules bring them, moved along with it.
            System.Func<bool, GameState> shot = withEscorts =>
            {
                GameState gs = BossWave(3, g => { Place(g, "piercer", 6); });     // a piercer on the pad before the core
                var cfg = gs.Config.boss;
                TickFor(gs, cfg.escortDelayS + 0.3f);
                var boss = gs.BossUnit;
                Assert.AreEqual(cfg.hp, gs.BossHp, 0.001f, "nothing has reached it yet");
                boss.traveled = Battlefield.Lanes[boss.lane].totalLength - 2f;   // right in front of the piercer
                foreach (var e in gs.Enemies) if (e.escort) e.traveled = boss.traveled - 1.5f;
                if (!withEscorts) gs.Enemies.RemoveAll(e => e.escort);
                try { gs.Tick(Dt); }
                catch (System.IndexOutOfRangeException x)
                {
                    // The first version of this test threw here in EditMode (rules_Q113c); say what stood on the field.
                    var sb = new System.Text.StringBuilder("TickEnemies threw '" + x.Message + "'; enemies.Length=" + gs.Config.enemies.Length);
                    foreach (var e in gs.Enemies) sb.Append(" [id=").Append(e.id).Append(" type=").Append(e.type).Append(" lane=").Append(e.lane).Append(" escort=").Append(e.escort).Append(']');
                    Assert.Fail(sb.ToString());
                }
                return gs;
            };
            GameState bare = shot(false), shielded = shot(true);
            float plain = bare.BossMaxHp - bare.BossHp;
            Assert.Greater(plain, 0f, "the guard hit it");
            Assert.IsTrue(shielded.BossShielded, "the escorts are its shield");
            Assert.AreEqual(plain * bare.Config.boss.escortShield, shielded.BossMaxHp - shielded.BossHp, 0.01f, "with the shield: the share the config names");
        }

        [Test]
        public void Boss_ALinkOpenAtTheGateCarriesTheEscortsOff_AndTheShieldGoesDown()
        {
            GameState gs = BossWave(7);
            var cfg = gs.Config.boss;
            // opened the moment they come out of the gate, as a player who knows the rule does
            TickFor(gs, cfg.escortDelayS + 0.2f);
            Assert.IsTrue(gs.BossShielded);
            gs.BossNextReinforceAt = gs.Time + 100f;   // no reinforcements while the link is open: they would be carried too
            MiddleLink(gs, out int entry, out int exit);
            Assert.IsTrue(Do(gs, CommandType.SelectRiftEntry, entry));
            Assert.IsTrue(Do(gs, CommandType.SelectRiftExit, exit));
            Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
            TickFor(gs, 8f);
            var boss = gs.BossUnit;
            int carried = 0;
            foreach (var e in gs.Enemies) if (e.escort && e.lane != boss.lane) carried++;
            Assert.AreEqual(cfg.escorts, carried, "every escort went through the link");
            Assert.AreEqual(cfg.escorts, Count(gs, EventType.RiftRedirected));
            Assert.IsFalse(gs.BossShielded, "and the shield is down");
            Assert.AreEqual(1, Count(gs, EventType.BossShield, "down"));
        }

        [Test]
        public void Boss_AtTheBreakItComesOutOfTheInnerGateOfTheSideWithFewerGuards()
        {
            // a piercer on the right inner pad and nothing on the left: the left stretch to the core is the weaker
            GameState gs = BossWave(3, g => { Place(g, "piercer", 5); });
            Assert.AreEqual(0, gs.GuardsCovering(0, Battlefield.Nodes[1].s), "left: no guard reaches it");
            Assert.AreEqual(1, gs.GuardsCovering(2, Battlefield.Nodes[5].s), "right: the piercer does");
            Assert.IsFalse(gs.BossPhase2);
            gs.BossHp = gs.BossMaxHp * 0.701f;
            gs.Tick(Dt);
            Assert.IsFalse(gs.BossPhase2, "above the share: nothing yet");
            gs.BossHp = gs.BossPhase2At;               // exactly on the threshold: reached (the threshold is rounded once)
            var boss = gs.BossUnit;
            float where = boss.traveled;
            gs.Tick(Dt);
            Assert.IsTrue(gs.BossPhase2 && gs.BossBreakTelegraph);
            Assert.AreEqual(0, Battlefield.Nodes[gs.BossBreakExit].lane, "it will come out of the left inner gate");
            Assert.AreEqual(1, Count(gs, EventType.BossBreakTelegraph));
            TickFor(gs, gs.Config.boss.telegraphS * 0.5f);
            Assert.AreEqual(where, boss.traveled, 0.001f, "it stands still while it breaks through");
            Assert.AreEqual(gs.BossLane, boss.lane);
            // The step it comes out of the gate: until then it has not moved (the clock's float steps run a step late).
            for (int n = 0; gs.BossBreakTelegraph && n < 80; n++) gs.Tick(Dt);
            Assert.IsFalse(gs.BossBreakTelegraph);
            Assert.AreEqual(0, boss.lane);
            Assert.AreEqual(Battlefield.Nodes[1].s, boss.traveled, 0.001f, "out of the left inner gate");
            Assert.AreEqual(1, Count(gs, EventType.BossBroke));
        }

        [Test]
        public void Boss_ItsSlamIsAnnouncedOnAPad_TheGuardThereTakesIt_AndAFallenGuardLeavesItsPadEmpty()
        {
            GameState gs = BossWave(3, g => { Place(g, "bolt", 6); Place(g, "bolt", 2); });
            var cfg = gs.Config.boss;
            gs.BossNextSlamAt = gs.Time;                 // the first slam now
            gs.Tick(Dt);
            Assert.IsTrue(gs.BossSlamTelegraph);
            Assert.IsTrue(gs.BossSlamSlot == 6 || gs.BossSlamSlot == 2, "announced on the pad of a living guard: " + gs.BossSlamSlot);
            int slot = gs.BossSlamSlot;
            float before = gs.Guards[slot].hp;
            float core = gs.CoreHp;
            gs.Tick(Dt);
            Assert.AreEqual(before, gs.Guards[slot].hp, 0.01f, "announced, not landed");
            TickFor(gs, cfg.telegraphS);
            Assert.IsFalse(gs.BossSlamTelegraph);
            Assert.IsNotNull(gs.Guards[slot], "a whole guard stands one slam");
            Assert.AreEqual(before - cfg.slamGuardDamage, gs.Guards[slot].hp, 0.01f, "the guard took it");
            Assert.AreEqual(core, gs.CoreHp, "and the core nothing");
            Assert.AreEqual(1, Count(gs, EventType.BossSlamHit));

            // A guard whose life is gone falls, and its pad may take a guard again, during the wave
            gs.Guards[slot == 6 ? 2 : 6] = null;        // only the guard that was hit is left
            gs.Guards[slot].hp = cfg.slamGuardDamage - 10f;
            gs.BossNextSlamAt = gs.Time;
            gs.Tick(Dt);
            Assert.AreEqual(slot, gs.BossSlamSlot);
            TickFor(gs, cfg.telegraphS + 0.1f);        // a margin for the clock's float steps
            Assert.IsNull(gs.Guards[slot], "the guard fell: the pad is empty");
            Assert.AreEqual(1, Count(gs, EventType.GuardDestroyed));
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("bolt")));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, slot), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
            Assert.IsNotNull(gs.Guards[slot], "a guard stands there again, in the middle of the wave");
        }

        [Test]
        public void Boss_ASlamOnAnEmptyPadCostsTheCore()
        {
            GameState gs = BossWave(3, g => { Place(g, "bolt", 2); });
            var cfg = gs.Config.boss;
            gs.BossNextSlamAt = gs.Time;
            gs.Tick(Dt);
            Assert.AreEqual(2, gs.BossSlamSlot);
            int core = gs.CoreHp;
            gs.Guards[2] = null;                        // the guard is gone when the slam lands
            gs.Tick(Dt);
            TickFor(gs, cfg.telegraphS);
            Assert.AreEqual(core - cfg.slamCoreDamage, gs.CoreHp);
        }

        [Test]
        public void Boss_WithNoGuardLeft_TheSlamGoesForTheCore()
        {
            GameState gs = BossWave(3);
            gs.BossNextSlamAt = gs.Time;
            gs.Tick(Dt);
            Assert.AreEqual(-1, gs.BossSlamSlot, "no guard: the core");
            int core = gs.CoreHp;
            // The rules' clock adds steps of 0.05 in floats, so "two seconds" is reached one step late: a margin.
            TickFor(gs, gs.Config.boss.telegraphS + 0.1f);
            Assert.AreEqual(core - gs.Config.boss.slamCoreDamage, gs.CoreHp);
        }

        [Test]
        public void Boss_GuardsMayBePlacedWhileItsWaveRuns_UnlessTheConfigSaysNot()
        {
            GameState gs = BossWave(3, g => { Place(g, "bolt", 6); });
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("frost")));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, 2), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
            Assert.IsNotNull(gs.Guards[2]);

            GameState old = BossWave(3, g => g.Config.buildInWave = false);
            Assert.IsTrue(Do(old, CommandType.SelectGuardType, old.Config.GuardIndex("frost")));
            Assert.IsFalse(Do(old, CommandType.PreviewPlacement, 2));
            Assert.AreEqual("no building during a wave", old.LastRejectReason);
        }

        [Test]
        public void Boss_ReinforcementsComeOutOfOneOuterGate_AndTheThirdPhaseMakesItWalkFaster()
        {
            GameState gs = BossWave(3);
            var cfg = gs.Config.boss;
            int before = gs.Enemies.Count;
            gs.BossNextReinforceAt = gs.Time;
            gs.Tick(Dt);
            Assert.AreEqual(before + 3, gs.Enemies.Count, "two runners and an armoured soldier");
            Assert.AreEqual(1, Count(gs, EventType.BossReinforce));
            int lane = gs.Enemies[gs.Enemies.Count - 1].lane;
            foreach (var e in gs.Enemies) if (!gs.IsBoss(e)) Assert.AreEqual(lane, e.lane, "all out of one outer gate");

            Assert.IsFalse(gs.BossPhase3);
            gs.BossHp = gs.BossPhase3At;
            gs.Tick(Dt);
            Assert.IsTrue(gs.BossPhase3 && gs.BossPhase2, "the third phase, and the break it had not made yet");
            TickFor(gs, cfg.telegraphS + 0.2f);        // the break, then it walks on
            var boss = gs.BossUnit;
            float a = boss.traveled;
            TickFor(gs, 1f);
            float first = boss.traveled - a;
            a = boss.traveled;
            TickFor(gs, 1f);
            Assert.AreEqual(first, boss.traveled - a, 0.01f, "at a steady pace");
            Assert.GreaterOrEqual(first, gs.Config.enemies[boss.type].speed * 1.5f * 0.9f, "half faster in the third phase");
        }

        [Test]
        public void Boss_AtTheForecourtItStrikesTheCore()
        {
            GameState gs = BossWave(3);
            var cfg = gs.Config.boss;
            var boss = gs.BossUnit;
            boss.traveled = Battlefield.Lanes[boss.lane].totalLength - cfg.forecourt - 0.01f;
            TickFor(gs, 0.2f);
            Assert.IsTrue(gs.BossAtCore, "it has arrived");
            Assert.AreEqual(1, Count(gs, EventType.BossAtCore));
            Assert.Greater(gs.BossNextMeleeAt, gs.Time, "the first strike a moment later");
            int core = gs.CoreHp;
            TickFor(gs, 2f);                            // one strike, not two (they come every meleeIntervalS)
            Assert.AreEqual(cfg.meleeCoreDamage, core - gs.CoreHp, "once, for meleeCoreDamage");
            Assert.AreEqual(1, Count(gs, EventType.BossStrike));
        }

        [Test]
        public void Boss_WhenItsLifeIsGone_ItFallsAndTheRunIsWon()
        {
            GameState gs = BossWave(3, g => { Place(g, "piercer", 6); });
            var boss = gs.BossUnit;
            boss.traveled = Battlefield.Lanes[boss.lane].totalLength - 2f;
            gs.BossHp = 1f;
            for (int n = 0; n < 20 && gs.Result == RunResult.Running; n++) gs.Tick(Dt);
            Assert.AreEqual(RunResult.Victory, gs.Result);
            Assert.AreEqual(gs.Config.boss.name + " defeated; core standing", gs.ResultReason);
            Assert.IsFalse(gs.BossActive);
            Assert.IsNull(gs.BossUnit, "off the field");
            Assert.IsFalse(boss.alive);
            int logged = 0;
            foreach (var e in gs.Log.Events) if (e.type == EventType.EnemyKilled && e.payload.Contains("enemy=" + boss.id + " ")) logged++;
            Assert.AreEqual(1, logged, "its kill is logged as any kill: the view lets it fall");
        }

        [Test]
        public void Boss_WithNothingAgainstIt_TheCoreFalls_AndTheRunIsLost()
        {
            GameState gs = BossWave(3);
            for (int n = 0; n < (int)(400f / Dt) && gs.Result == RunResult.Running; n++) gs.Tick(Dt);
            Assert.AreEqual(RunResult.Defeat, gs.Result, "no guard: the Boss and its men take the core");
        }

        [Test]
        public void Boss_WhatTheGamePlays_IsPinned()
        {
            // The numbers of the fight as the simulator chose them (Evidence/Boss05, Boss06; Docs/VERIFICATION_LOG.md
            // 9.41). If any of these changes, this fails on purpose: the change has to be a recorded decision.
            var cfg = new RulesConfig();
            Assert.IsTrue(cfg.bossBattleEnabled, "the Boss comes after the fourth wave");
            Assert.IsTrue(cfg.buildInWave, "a guard may be placed during a wave");
            var b = cfg.boss;
            Assert.AreEqual("break_general", b.id);
            Assert.AreEqual(700f, b.hp, 0.001f);
            Assert.AreEqual(0.7f, b.phase2HpFraction, 0.001f);
            Assert.AreEqual(2f, b.telegraphS, 0.001f);
            Assert.AreEqual(0.35f, b.phase3HpFraction, 0.001f);
            Assert.AreEqual(4, b.escorts);
            Assert.AreEqual(6f, b.escortDelayS, 0.001f);
            Assert.AreEqual(0.35f, b.escortShield, 0.001f);
            Assert.AreEqual(5f, b.escortRange, 0.001f);
            Assert.AreEqual(120f, b.slamGuardDamage, 0.001f);
            Assert.AreEqual(6, b.slamCoreDamage);
            Assert.AreEqual(8f, b.firstSlamS, 0.001f);
            Assert.AreEqual(12f, b.slamIntervalS, 0.001f);
            Assert.AreEqual(12f, b.reinforceIntervalS, 0.001f);
            Assert.AreEqual(3f, b.meleeIntervalS, 0.001f);
            Assert.AreEqual(5, b.meleeCoreDamage);
            Assert.AreEqual(2.5f, b.forecourt, 0.001f);
            int type = cfg.EnemyIndex(b.id);
            Assert.AreEqual(700f, cfg.enemies[type].hp, 0.001f, "its life in the enemies' table is the BossDef's");
            Assert.AreEqual(0.35f, cfg.enemies[type].speed, 0.001f);
            Assert.AreEqual(0.5f, cfg.enemies[type].armor, 0.001f);
        }

        [Test]
        public void Boss_AWholeFightIsTheSameForTheSameSeed()
        {
            System.Func<string> play = () =>
            {
                var gs = BossWave(11, g => { Place(g, "piercer", 1); Place(g, "piercer", 5); Place(g, "bolt", 6); Place(g, "bolt", 2); });
                for (int n = 0; n < (int)(300f / Dt) && gs.Result == RunResult.Running; n++) gs.Tick(Dt);
                return gs.Result + " " + gs.CoreHp + " " + gs.BossHp.ToString("0.##") + " " + gs.Time.ToString("0.##") + " " + gs.BossBreakExit + " " + gs.Log.ToText().Length;
            };
            string a = play();
            Assert.AreNotEqual("", a);
            Assert.AreEqual(a, play());
        }
    }
}
