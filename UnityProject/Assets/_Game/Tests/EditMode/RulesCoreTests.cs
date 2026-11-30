// EditMode tests for the migrated rules core (BeyondSight.Core.Rules).
// Purpose: the core came from legacy code, so nothing in it is trusted until these pass.
// They check GDD invariants (command idempotency, cancel is free, rift pair legality,
// cost/cooldown, one pass per link, single settlement), not balance.
using System.Collections.Generic;
using BeyondSight.Core.Rules;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class RulesCoreTests
    {
        const float Dt = 0.05f;

        // These tests state the invariants of the GDD's rift table (the Fixed chart, the four directed pairs), so
        // they play that mode whatever the game's default is (CrossLane since 2026-11-27; CorePlayTests covers it).
        static GameState NewState(int seed = 7, Difficulty d = Difficulty.Standard, bool boss = false, RiftChartMode chart = RiftChartMode.Fixed)
        {
            var cfg = new RulesConfig { difficulty = d, bossBattleEnabled = boss, riftChartMode = chart };
            return new GameState(cfg, seed, "test-run");
        }

        static GameCommand Make(GameState gs, CommandType t, int a = 0, int b = 0) =>
            CommandFactory.Create(t, gs.RunId, gs.PhaseSerial, a, b);

        static bool Do(GameState gs, CommandType t, int a = 0, int b = 0) =>
            gs.ApplyCommand(Make(gs, t, a, b));

        static void TickFor(GameState gs, float seconds)
        {
            int n = (int)(seconds / Dt + 0.5f);
            for (int i = 0; i < n; i++) gs.Tick(Dt);
        }

        static void Place(GameState gs, int guardType, int slot)
        {
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, guardType));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, slot));
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
        }

        // ---------------------------------------------------------------- geometry

        [Test]
        public void Battlefield_ExitsAreValid()
        {
            Assert.IsNull(Battlefield.ValidateExits());
        }

        [Test]
        public void Battlefield_GuardSlotsDoNotOverlapRiftNodes()
        {
            foreach (var slot in Battlefield.Slots)
                foreach (var node in Battlefield.Nodes)
                    Assert.Greater(Vec2.Distance(slot.pos, node.pos), 1.5f,
                        "slot " + slot.index + " too close to node " + node.name);
        }

        [Test]
        public void Battlefield_AllLanesEndAtCore()
        {
            foreach (var lane in Battlefield.Lanes)
                Assert.Less(Vec2.Distance(lane.PointAt(lane.totalLength), Battlefield.CorePos), 0.001f);
        }

        [Test]
        public void Battlefield_OnlyFourDirectedPairsAreLegal()
        {
            int legal = 0;
            for (int a = 0; a < 6; a++)
                for (int b = 0; b < 6; b++)
                    if (Battlefield.IsPermittedPair(a, b)) legal++;
            Assert.AreEqual(4, legal);
            Assert.IsTrue(Battlefield.IsPermittedPair(0, 3));   // L1 -> M2
            Assert.IsTrue(Battlefield.IsPermittedPair(2, 1));   // M1 -> L2
            Assert.IsFalse(Battlefield.IsPermittedPair(3, 0));  // reverse direction is not legal
        }

        // ---------------------------------------------------------------- deploy transaction

        [Test]
        public void Deploy_ConfirmChargesOnceAndOccupiesSlot()
        {
            var gs = NewState();
            int start = gs.Crystals;
            Place(gs, 0, 2);
            Assert.AreEqual(start - gs.Config.guards[0].cost, gs.Crystals);
            Assert.IsNotNull(gs.Guards[2]);
            Assert.IsFalse(Do(gs, CommandType.PreviewPlacement, 2));
            StringAssert.Contains("occupied", gs.LastRejectReason);
        }

        [Test]
        public void Deploy_DuplicateConfirmDoesNotChargeTwice()
        {
            var gs = NewState();
            int start = gs.Crystals;
            Do(gs, CommandType.SelectGuardType, 0);
            Do(gs, CommandType.PreviewPlacement, 3);
            var confirm = Make(gs, CommandType.ConfirmPlacement);
            Assert.IsTrue(gs.ApplyCommand(confirm));
            Assert.IsTrue(gs.ApplyCommand(confirm));
            Assert.AreEqual(start - gs.Config.guards[0].cost, gs.Crystals);
            Assert.AreEqual(1, gs.Log.CountType(EventType.CommandDuplicate));
        }

        [Test]
        public void Deploy_CancelCostsNothing()
        {
            var gs = NewState();
            int start = gs.Crystals;
            Do(gs, CommandType.SelectGuardType, 1);
            Do(gs, CommandType.PreviewPlacement, 1);
            Assert.AreEqual(1, gs.PendingSlot);
            Do(gs, CommandType.CancelSelection);
            Assert.AreEqual(-1, gs.PendingSlot);
            Assert.AreEqual(start, gs.Crystals);
            Assert.IsNull(gs.Guards[1]);
        }

        [Test]
        public void Deploy_RejectedWhenCrystalsShort()
        {
            var gs = NewState();
            gs.Crystals = 10;
            Do(gs, CommandType.SelectGuardType, 1);
            Do(gs, CommandType.PreviewPlacement, 5);
            Assert.IsFalse(Do(gs, CommandType.ConfirmPlacement));
            StringAssert.Contains("not enough crystals", gs.LastRejectReason);
            Assert.AreEqual(10, gs.Crystals);
            Assert.IsNull(gs.Guards[5]);
        }

        [Test]
        public void Deploy_RejectedDuringWave()
        {
            // Until 2026-11-27 no guard could be placed while a wave ran. Since then the rules have the switch
            // (RulesConfig.buildInWave, on in the game: a pad a guard has fallen from is free again, and the Boss's
            // blows empty pads while the wave runs; BossTests.Boss_GuardsMayBePlacedWhileItsWaveRuns). A number set
            // that turns it off has the old rule, which is what is checked here.
            var gs = NewState();
            gs.Config.buildInWave = false;
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            Do(gs, CommandType.SelectGuardType, 0);
            Assert.IsFalse(Do(gs, CommandType.PreviewPlacement, 2));
            StringAssert.Contains("wave", gs.LastRejectReason);
        }

        // ---------------------------------------------------------------- rift link

        [Test]
        public void Rift_RejectedOutsideBattle()
        {
            var gs = NewState();
            Assert.IsFalse(Do(gs, CommandType.SelectRiftEntry, 0));
        }

        [Test]
        public void Rift_IllegalPairIsRejectedAndCostsNothing()
        {
            var gs = NewState();
            Do(gs, CommandType.BeginWave);
            int energy = gs.RiftEnergy;
            Do(gs, CommandType.SelectRiftEntry, 0);   // L1
            Do(gs, CommandType.SelectRiftExit, 5);    // R2: not a permitted pair
            Assert.IsFalse(Do(gs, CommandType.ActivateRift));
            StringAssert.Contains("illegal directed pair", gs.LastRejectReason);
            Assert.AreEqual(energy, gs.RiftEnergy);
            Assert.IsFalse(gs.LinkActive);
        }

        [Test]
        public void Rift_ActivationCostsTwoAndRespectsCooldown()
        {
            var gs = NewState();
            Do(gs, CommandType.BeginWave);
            Assert.AreEqual(4, gs.RiftEnergy);
            Do(gs, CommandType.SelectRiftEntry, 0);   // L1
            Do(gs, CommandType.SelectRiftExit, 3);    // M2
            Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
            Assert.AreEqual(2, gs.RiftEnergy);
            Assert.IsTrue(gs.LinkActive);

            // while a link is active, a second one cannot be selected
            Assert.IsFalse(Do(gs, CommandType.SelectRiftEntry, 2));

            TickFor(gs, gs.Config.riftDurationS + 0.5f);   // the link lasts riftDurationS (8 s since 2026-11-27, 6 before)
            Assert.IsFalse(gs.LinkActive);

            // closed but still inside the cooldown, which counts from activation
            Do(gs, CommandType.SelectRiftEntry, 2);   // M1
            Do(gs, CommandType.SelectRiftExit, 1);    // L2
            Assert.IsFalse(Do(gs, CommandType.ActivateRift));
            StringAssert.Contains("cooldown", gs.LastRejectReason);

            TickFor(gs, gs.Config.riftCooldownS - gs.Time + 0.5f);   // half a second past the cooldown; one regen tick at 12 s
            Assert.AreEqual(3, gs.RiftEnergy);
            Do(gs, CommandType.SelectRiftEntry, 2);
            Do(gs, CommandType.SelectRiftExit, 1);
            Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
            Assert.AreEqual(1, gs.RiftEnergy);
        }

        [Test]
        public void Rift_EnemyPassesOncePerLinkAndKeepsHp()
        {
            var gs = NewState();
            Do(gs, CommandType.BeginWave);
            Do(gs, CommandType.SelectRiftEntry, 0);   // L1 at s=5
            Do(gs, CommandType.SelectRiftExit, 3);    // M2 at s=14.5
            Assert.IsTrue(Do(gs, CommandType.ActivateRift));

            var entryS = Battlefield.Nodes[0].s; var exitS = Battlefield.Nodes[3].s;
            var e = new EnemyState { id = 9000, type = gs.Config.EnemyIndex("runner"), lane = 0, traveled = entryS - 0.05f, hp = 31f };
            gs.Enemies.Add(e);
            gs.Tick(Dt);
            Assert.AreEqual(1, e.lane, "should have been moved to the M lane");
            Assert.AreEqual(exitS, e.traveled, 0.001f);
            Assert.AreEqual(31f, e.hp, "HP must survive the crossing");
            Assert.AreEqual(gs.LinkSerial, e.visitedLinkSerial);

            // force the same enemy back in front of the entry: it must not be redirected again
            e.lane = 0;
            e.traveled = entryS - 0.05f;
            gs.Tick(Dt);
            Assert.AreEqual(0, e.lane, "one pass per link serial");
        }

        [Test]
        public void Rift_EnemiesArrivingAfterCloseAreNotRedirected()
        {
            var gs = NewState();
            Do(gs, CommandType.BeginWave);
            Do(gs, CommandType.SelectRiftEntry, 0);
            Do(gs, CommandType.SelectRiftExit, 3);
            Do(gs, CommandType.ActivateRift);
            TickFor(gs, gs.Config.riftDurationS + 0.5f);
            Assert.IsFalse(gs.LinkActive);

            var late = new EnemyState { id = 9001, type = gs.Config.EnemyIndex("runner"), lane = 0, traveled = Battlefield.Nodes[0].s - 0.05f, hp = 50f };
            gs.Enemies.Add(late);
            gs.Tick(Dt);
            Assert.AreEqual(0, late.lane);
        }

        // ---------------------------------------------------------------- run settlement

        [Test]
        public void Settlement_WaveRewardPaidExactlyOnce()
        {
            var gs = NewState();
            int start = gs.Crystals;
            Do(gs, CommandType.BeginWave);
            for (int i = 0; i < 6000 && gs.Phase == RunPhase.Wave; i++) gs.Tick(Dt);
            Assert.AreEqual(RunPhase.Prep, gs.Phase);
            Assert.AreEqual(1, gs.WaveIndex);
            Assert.AreEqual(1, gs.Log.CountType(EventType.WaveRewardPaid));
            Assert.AreEqual(start + gs.Config.waves[0].rewardCrystal, gs.Crystals);
            Assert.GreaterOrEqual(gs.RiftEnergy, gs.Config.riftEnergyPerWaveMin);
        }

        [Test]
        public void Settlement_DefeatHappensOnceAndFreezesTheRun()
        {
            var gs = NewState();
            Do(gs, CommandType.BeginWave);
            gs.CoreHp = 1;
            int runner = gs.Config.EnemyIndex("runner");
            float end = Battlefield.Lanes[1].totalLength;
            gs.Enemies.Add(new EnemyState { id = 9100, type = runner, lane = 1, traveled = end - 0.01f, hp = 50f });
            gs.Enemies.Add(new EnemyState { id = 9101, type = runner, lane = 1, traveled = end - 0.01f, hp = 50f });
            gs.Tick(Dt);
            Assert.AreEqual(RunResult.Defeat, gs.Result);
            Assert.AreEqual(RunPhase.Finished, gs.Phase);
            Assert.AreEqual(0, gs.CoreHp);
            Assert.AreEqual(1, gs.Log.CountType(EventType.Defeat));
            float t = gs.Time;
            gs.Tick(Dt);
            Assert.AreEqual(t, gs.Time, "a finished run does not advance");
            Assert.IsFalse(Do(gs, CommandType.BeginWave));
        }

        // ---------------------------------------------------------------- config hygiene (patch P1)

        [Test]
        public void Config_DifficultyScalingAppliesOncePerConfig()
        {
            var cfg = new RulesConfig();
            new GameState(cfg, 1, "a");
            int runners = cfg.waves[0].runner;
            int reward = cfg.waves[0].rewardCrystal;
            float speed = cfg.enemies[0].speed;
            new GameState(cfg, 1, "b");
            Assert.AreEqual(runners, cfg.waves[0].runner);
            Assert.AreEqual(reward, cfg.waves[0].rewardCrystal);
            Assert.AreEqual(speed, cfg.enemies[0].speed, 1e-6f);
        }

        [Test]
        public void Config_DifficultyIsAnExplicitField()
        {
            // 120 / 90 / 90 since 2026-11-27 (RulesConfig.difficultyScale): 90 and no kill bounty in 9.38, and in 9.39
            // Challenge keeps 90 because its waves are the table's x 1.2. 120 / 90 / 70 between the two; 160 / 150 / 130 before.
            Assert.AreEqual(120, NewState(1, Difficulty.Easy).Crystals);
            Assert.AreEqual(90, NewState(1, Difficulty.Standard).Crystals);
            Assert.AreEqual(90, NewState(1, Difficulty.Challenge).Crystals);
        }

        // ---------------------------------------------------------------- whole-run behavior

        // Simple scripted player: place what it can afford, start the wave, run to the end.
        static GameState PlayScripted(int seed, bool boss, float maxSimSeconds)
        {
            var gs = NewState(seed, Difficulty.Standard, boss);
            var plan = new[] { new[] { 0, 2 }, new[] { 0, 3 }, new[] { 2, 0 }, new[] { 2, 4 }, new[] { 1, 1 }, new[] { 1, 5 } };
            int ticks = (int)(maxSimSeconds / Dt);
            for (int i = 0; i < ticks && gs.Result == RunResult.Running; i++)
            {
                if (gs.Phase == RunPhase.Prep)
                {
                    foreach (var p in plan)
                    {
                        if (gs.Guards[p[1]] != null) continue;
                        if (gs.Crystals < gs.Config.guards[p[0]].cost) continue;
                        Do(gs, CommandType.SelectGuardType, p[0]);
                        Do(gs, CommandType.PreviewPlacement, p[1]);
                        Do(gs, CommandType.ConfirmPlacement);
                    }
                    Do(gs, CommandType.BeginWave);
                }
                gs.Tick(Dt);
            }
            return gs;
        }

        [Test]
        public void Run_SameSeedProducesIdenticalLog()
        {
            var a = PlayScripted(11, false, 900f);
            var b = PlayScripted(11, false, 900f);
            Assert.AreEqual(a.Log.ToText(), b.Log.ToText());
            Assert.AreEqual(a.Result, b.Result);
        }

        [Test]
        public void Run_DifferentSeedsDiverge()
        {
            var a = PlayScripted(11, false, 900f);
            var b = PlayScripted(12, false, 900f);
            Assert.AreNotEqual(a.Log.ToText(), b.Log.ToText());
        }

        [Test]
        public void Run_EndsWithExactlyOneResult()
        {
            var gs = PlayScripted(3, false, 900f);
            Assert.AreNotEqual(RunResult.Running, gs.Result, "run did not finish in 900 simulated seconds");
            Assert.AreEqual(1, gs.Log.CountType(EventType.Victory) + gs.Log.CountType(EventType.Defeat));
        }

        [Test]
        public void Run_BossBattleTerminatesWithOneResult()
        {
            var gs = PlayScripted(3, true, 1500f);
            TestContext.WriteLine("boss run: result=" + gs.Result + " reason=" + gs.ResultReason +
                                  " t=" + gs.Time.ToString("0.0") + " core=" + gs.CoreHp + " bossHp=" + gs.BossHp);
            Assert.AreNotEqual(RunResult.Running, gs.Result, "boss run did not finish in 1500 simulated seconds");
            Assert.AreEqual(1, gs.Log.CountType(EventType.Victory) + gs.Log.CountType(EventType.Defeat));
        }
    }
}
