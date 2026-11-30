// Tests for the numbers that moved from GameState.cs into RulesConfig.cs on 2026-11-25, and for who stops to fight
// a guard. They pin what the game plays so that nothing changes silently; a number moves only as a recorded
// decision (2026-11-27: Docs/VERIFICATION_LOG.md 9.38 and 9.39). They do not say which numbers are right: that is
// the user's call (Docs/OPEN_DECISIONS.md, item 6). Upgrades and the Boss are off in every test here.
using BeyondSight.Core.Rules;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class RulesConfigTests
    {
        const float Dt = 0.05f;

        // No difficulty scaling and no scheduled spawns: the test injects its own enemies.
        static RulesConfig Quiet(bool minionMelee)
        {
            var c = new RulesConfig { difficultyApplied = true, minionMeleeEnabled = minionMelee };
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

        static void PlaceBolt(GameState gs, int slot)
        {
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("bolt")));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, slot));
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
        }

        /// <summary>A wave already running, one bolt guard on slot 0, and one enemy of `enemyId` standing on
        /// lane 0 where the lane passes closest to that slot. Nothing else is on the field.</summary>
        static GameState EnemyAtGuard(string enemyId, float hp, bool minionMelee)
        {
            var gs = new GameState(Quiet(minionMelee), 5, "melee-test");
            PlaceBolt(gs, 0);
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            var path = Battlefield.Lanes[0];
            float s = 0f, best = float.MaxValue;
            for (float x = 0f; x <= path.totalLength; x += 0.05f)
            {
                float d = Vec2.Distance(path.PointAt(x), Battlefield.Slots[0].pos);
                if (d < best) { best = d; s = x; }
            }
            Assert.Less(best, 4.5f, "slot 0 must be inside melee range of lane 0 for this test to mean anything");
            gs.Enemies.Add(new EnemyState { id = 9000, type = gs.Config.EnemyIndex(enemyId), lane = 0, traveled = s, hp = hp });
            return gs;
        }

        // ---------------------------------------------------------------- who stops to fight a guard

        [Test]
        public void Walkers_ByDefaultAnArmouredSoldierMarchesPastALiveGuard()
        {
            // 2026-11-27 (Docs/VERIFICATION_LOG.md 9.39): only the spearman stops to fight, as the GDD §06 says.
            // Until then every type did, and the first guard on a lane held the whole wave there.
            GameState gs = EnemyAtGuard("armored", 200f, true);
            Assert.IsTrue(gs.Config.minionMeleeEnabled, "the switch is on: it lets the spearman attack");
            Assert.IsFalse(gs.Config.MeleeStops(gs.Config.EnemyIndex("armored")));
            Assert.IsFalse(gs.Config.MeleeStops(gs.Config.EnemyIndex("runner")));
            float before = gs.Guards[0].hp, traveled = gs.Enemies[0].traveled;
            TickFor(gs, 1.0f);
            Assert.AreEqual(before, gs.Guards[0].hp, 0.001f, "an armoured soldier does not damage a guard");
            Assert.AreEqual(0, gs.Log.CountType(EventType.SpearTelegraph));
            Assert.Greater(gs.Enemies[0].traveled, traveled + 0.5f, "it keeps marching");
        }

        [Test]
        public void Melee_WithTheOldRuleAnArmoredStopsAndDamagesAGuard()
        {
            // The rule until 2026-11-27, kept for a number set ("+meleeArmoured=on", NumberSets): an armored that
            // comes within 4.5 of a live guard stops and hits it for 5 after a 0.35 s wind-up, then waits 1.9 s.
            GameState gs = EnemyAtGuard("armored", 200f, true);
            gs.Config.minionMeleeArmoured = true;
            float before = gs.Guards[0].hp;
            TickFor(gs, 1.0f);
            Assert.AreEqual(before - 5f, gs.Guards[0].hp, 0.001f, "exactly one melee hit in the first second");
        }

        [Test]
        public void Melee_Off_MinionsMarchPastLiveGuards()
        {
            GameState gs = EnemyAtGuard("armored", 200f, false);
            float before = gs.Guards[0].hp, traveled = gs.Enemies[0].traveled;
            TickFor(gs, 1.0f);
            Assert.AreEqual(before, gs.Guards[0].hp, 0.001f, "with melee off an armored never damages a guard");
            Assert.AreEqual(0, gs.Log.CountType(EventType.SpearTelegraph));
            Assert.Greater(gs.Enemies[0].traveled, traveled + 0.5f, "it keeps marching instead of stopping");
        }

        [Test]
        public void Melee_Off_SpearmanStillAttacksWithItsOwnValues()
        {
            // GDD §06: the spearman is the one enemy that attacks guards, whatever the melee switch says. Its range
            // is 5.5 since 2026-11-27; at 3.0 no pad was within reach of a lane and it never threw in any run.
            GameState gs = EnemyAtGuard("spearman", 90f, false);
            Assert.AreEqual(5.5f, gs.Config.enemies[gs.Config.EnemyIndex("spearman")].spearRange, 0.001f, "the default reaches a pad from the lane");
            float before = gs.Guards[0].hp;
            TickFor(gs, 1.0f);
            Assert.AreEqual(before, gs.Guards[0].hp, 0.001f, "nothing lands before the 1.2 s wind-up is over");
            Assert.AreEqual(1, gs.Log.CountType(EventType.SpearTelegraph), "the wind-up is announced in the log");
            TickFor(gs, 0.3f);
            Assert.AreEqual(before - 12f, gs.Guards[0].hp, 0.001f, "one spear hit for the GDD's 12");
        }

        // ---------------------------------------------------------------- kill bounty

        [TestCase(0, 50)]
        [TestCase(3, 53)]
        public void Economy_KillBountyComesFromConfig(int bounty, int expectedCrystals)
        {
            // 90 start - 40 for the bolt guard = 50; the kill adds exactly RulesConfig.killBounty
            var cfg = Quiet(true);
            cfg.killBounty = bounty;
            var gs = new GameState(cfg, 5, "bounty-test");
            PlaceBolt(gs, 0);
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            gs.Enemies.Add(new EnemyState { id = 9001, type = cfg.EnemyIndex("runner"), lane = 0, traveled = 0f, hp = 1f });
            // put the runner inside the guard's range: walk it to where the lane is closest to slot 0
            var path = Battlefield.Lanes[0];
            float s = 0f, best = float.MaxValue;
            for (float x = 0f; x <= path.totalLength; x += 0.05f)
            {
                float d = Vec2.Distance(path.PointAt(x), Battlefield.Slots[0].pos);
                if (d < best) { best = d; s = x; }
            }
            gs.Enemies[0].traveled = s;
            TickFor(gs, 0.2f);
            Assert.AreEqual(1, gs.Log.CountType(EventType.EnemyKilled));
            Assert.AreEqual(expectedCrystals, gs.Crystals);
        }

        // ---------------------------------------------------------------- what the game plays, pinned

        [Test]
        public void Config_WhatTheGamePlays_IsPinned()
        {
            // Standard difficulty = RulesConfig defaults x the Standard row. If any of these numbers changes, this
            // test fails on purpose: the change then has to be a recorded decision, not an accident.
            // 2026-11-27 (Docs/VERIFICATION_LOG.md 9.38): start crystals 150 -> 90 and the kill bounty 3 -> 0,
            // the GDD's economy (§04). Later that day (9.39): the three roles, the armoured soldier, the spearman's
            // reach, who stops to fight, and the wave sizes of the table as what Standard plays.
            var cfg = new RulesConfig();
            var gs = new GameState(cfg, 1, "baseline");
            Assert.AreEqual(90, gs.Crystals, "start crystals");
            Assert.AreEqual(260, cfg.guardMaxHp, "guard durability");
            Assert.AreEqual(100, cfg.coreHp, "core life");
            Assert.AreEqual(0, cfg.killBounty, "crystals per kill (the GDD pays 0; 3 until 2026-11-27)");
            float[] damage = { 26.4f, 66f, 3.6f };                    // 22, 55, 3 in RulesConfig, x the Standard row
            float[] interval = { 1.5f, 2.2f, 1.2f };
            for (int i = 0; i < cfg.guards.Length; i++)
            {
                Assert.AreEqual(damage[i], cfg.guards[i].damage, 0.001f, cfg.guards[i].id + " damage");
                Assert.AreEqual(new[] { 40, 50, 35 }[i], cfg.guards[i].cost, cfg.guards[i].id + " cost");
                Assert.AreEqual(new[] { 5.5f, 7.0f, 5.5f }[i], cfg.guards[i].range, 0.001f, cfg.guards[i].id + " range");
                Assert.AreEqual(interval[i], cfg.guards[i].attackIntervalS, 0.001f, cfg.guards[i].id + " interval");
            }
            Assert.AreEqual(1.3f, cfg.guards[0].aoeRadius, 0.001f, "the bolt's area");
            Assert.AreEqual(2, cfg.piercerPierce, "the piercer's bolt goes through the unit behind the one aimed at");
            Assert.AreEqual(1.6f, cfg.frostSplash, 0.001f, "the frost's chill spreads this far");
            float[] speed = { 1.44f, 0.765f, 0.9f };
            for (int i = 0; i < 3; i++) Assert.AreEqual(speed[i], cfg.enemies[i].speed, 0.001f, cfg.enemies[i].id + " speed");
            Assert.AreEqual(200f, cfg.enemies[1].hp, 0.001f, "the armoured soldier's life");
            Assert.AreEqual(0.6f, cfg.enemies[1].armor, 0.001f, "its armour");
            Assert.AreEqual(2, cfg.enemies[0].coreDamage, "a runner costs the core this when it gets through");
            Assert.AreEqual(5.5f, cfg.enemies[2].spearRange, 0.001f, "the spearman's reach");
            // the table as written: the Standard row scales the counts by 1.0 and the rewards by 1.0
            int[] runner = { 18, 16, 18, 22 }, armored = { 0, 8, 10, 12 }, spearman = { 0, 0, 8, 10 }, reward = { 52, 55, 58, 64 };
            for (int w = 0; w < 4; w++)
            {
                Assert.AreEqual(runner[w], cfg.waves[w].runner, "wave " + (w + 1) + " runners");
                Assert.AreEqual(armored[w], cfg.waves[w].armored, "wave " + (w + 1) + " armored");
                Assert.AreEqual(spearman[w], cfg.waves[w].spearman, "wave " + (w + 1) + " spearmen");
                Assert.AreEqual(reward[w], cfg.waves[w].rewardCrystal, "wave " + (w + 1) + " reward");
            }
            // melee numbers as the game plays them (unscaled: difficulty does not touch them)
            Assert.IsTrue(cfg.minionMeleeEnabled);
            Assert.IsFalse(cfg.minionMeleeRunner && cfg.minionMeleeArmoured, "only the spearman stops to fight (2026-11-27)");
            Assert.AreEqual(4.5f, cfg.minionMeleeRange, 0.001f);
            Assert.AreEqual(0.35f, cfg.minionMeleeChargeS, 0.001f);
            Assert.AreEqual(5f, cfg.MeleeFor(cfg.EnemyIndex("armored")).damage, 0.001f);
            Assert.AreEqual(3f, cfg.MeleeFor(cfg.EnemyIndex("runner")).damage, 0.001f);
        }

        [Test]
        public void Config_MeleeForFallsBackToTheRunnerRow()
        {
            var cfg = new RulesConfig { difficultyApplied = true };
            Assert.AreEqual("runner", cfg.MeleeFor(-1).enemy, "an unknown type gets the runner's numbers");
            Assert.AreEqual("runner", cfg.MeleeFor(999).enemy);
            Assert.AreEqual("spearman", cfg.MeleeFor(cfg.EnemyIndex("spearman")).enemy);
            cfg.minionMelee = null;
            Assert.IsNull(cfg.MeleeFor(cfg.EnemyIndex("armored")), "an empty table means no melee at all");
        }
    }
}
